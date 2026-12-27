import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {MatchSQLiteStore} from './persistent-match-sqlite.mjs';

function fixture(t,path=':memory:') {
  const store=new MatchSQLiteStore(path);
  t.after(()=>store.close());
  let prepares=0;
  const prepare=store.db.prepare.bind(store.db);
  store.db.prepare=sql=>{prepares++;return prepare(sql);};
  return {store,prepares:()=>prepares,reset:()=>{prepares=0;}};
}

test('reused statements bind fresh IDs/JSON, see updates and remain usable after rollback',t=>{
  const f=fixture(t),s=f.store;
  s.atomic(()=>{s.set('preparation','one',{round:1});s.set('preparation','two',null);});
  assert.deepEqual(s.get('preparation','one'),{round:1});
  assert.equal(s.get('preparation','two'),null);
  assert.equal(s.has('preparation','two'),true);
  f.reset();
  for(let i=2;i<=20;i++) {
    s.atomic(()=>s.set('preparation','one',{round:i,label:'á'}));
    assert.deepEqual(s.get('preparation','one'),{round:i,label:'á'});
    assert.equal(s.get('preparation','missing'),null);
  }
  assert.equal(f.prepares(),0);
  const before=s.entries('preparation'),usage=s.usage();
  assert.throws(()=>s.atomic(()=>{
    s.set('preparation','one',{round:99});
    s.delete('preparation','two');
    throw Error('rollback_fixture');
  }),/rollback_fixture/);
  assert.deepEqual(s.entries('preparation'),before);
  assert.deepEqual(s.usage(),usage);
  s.atomic(()=>s.set('preparation','one',{round:21}));
  assert.deepEqual(s.get('preparation','one'),{round:21});
  // A SQLite failure must reset the cached statement as well.
  assert.throws(()=>s.atomic(()=>s.driver.exec('INSERT INTO pm_preparation(id,value) VALUES(?,?)','one','{}')));
  s.atomic(()=>s.driver.exec('INSERT INTO pm_preparation(id,value) VALUES(?,?)','three','null'));
  assert.equal(s.has('preparation','three'),true);
});

test('cached reads see another connection commit and survive close/reopen',t=>{
  const dir=mkdtempSync(join(tmpdir(),'moe-sql-cache-')),path=join(dir,'store.sqlite');
  t.after(()=>rmSync(dir,{recursive:true}));
  const a=new MatchSQLiteStore(path),b=new MatchSQLiteStore(path);
  try {
    a.atomic(()=>a.set('preparation','shared',{round:1}));
    assert.deepEqual(b.get('preparation','shared'),{round:1});
    a.atomic(()=>a.set('preparation','shared',{round:2}));
    assert.deepEqual(b.get('preparation','shared'),{round:2});
    b.atomic(()=>b.set('preparation','shared',{round:3}));
    assert.deepEqual(a.get('preparation','shared'),{round:3});
  } finally {a.close();b.close();}
  const reopened=new MatchSQLiteStore(path);
  try {assert.deepEqual(reopened.get('preparation','shared'),{round:3});}
  finally {reopened.close();}
});

test('distinct SQL is bounded and eviction preserves results and error handling',t=>{
  const f=fixture(t),s=f.store;
  for(let i=0;i<160;i++)assert.equal(s.driver.rows(`SELECT ? AS value /* ${i} */`,i)[0].value,i);
  f.reset();
  assert.equal(s.driver.rows('SELECT ? AS value /* 159 */','fresh')[0].value,'fresh');
  assert.equal(f.prepares(),0);
  assert.equal(s.driver.rows('SELECT ? AS value /* 0 */','evicted')[0].value,'evicted');
  assert.equal(f.prepares(),1);
  assert.throws(()=>s.driver.rows('SELECT FROM invalid_sql'));
  assert.equal(s.driver.rows('SELECT ? AS value /* 159 */','after-error')[0].value,'after-error');
});

test('local repeated-store comparison preserves rows/writes while reducing SQL compilations',t=>{
  const measure=uncached=>{
    const f=fixture(t),s=f.store;
    // The pre-change driver prepared every call. Keep this comparison local;
    // it shares the same store logic, SQL and SQLite settings as production.
    if(uncached) {
      s.driver.rows=(sql,...args)=>s.db.prepare(sql).all(...args);
      s.driver.exec=(sql,...args)=>s.db.prepare(sql).run(...args);
    }
    s.atomic(()=>s.set('preparation','hot',{round:0}));
    s.get('preparation','hot');f.reset();
    const writesBefore=s.db.prepare('SELECT total_changes() AS n').get().n;
    f.reset();
    const cpuBefore=process.cpuUsage(),start=performance.now();
    for(let i=1;i<=2000;i++) {
      s.atomic(()=>s.set('preparation','hot',{round:i}));
      assert.equal(s.get('preparation','hot').round,i);
      assert.equal(s.get('preparation','absent'),null);
    }
    const ms=performance.now()-start,cpu=process.cpuUsage(cpuBefore),prepares=f.prepares();
    const writes=s.db.prepare('SELECT total_changes() AS n').get().n-writesBefore;
    return {prepares,writes,ms:+ms.toFixed(3),cpuMs:+((cpu.user+cpu.system)/1000).toFixed(3),rows:s.entries('preparation')};
  };
  const baseline=measure(true),cached=measure(false);
  assert.deepEqual(cached.rows,baseline.rows);
  assert.equal(cached.writes,baseline.writes);
  assert.ok(baseline.prepares>=8000);
  assert.ok(cached.prepares<baseline.prepares/100);
  console.log('SQLITE_COMPILE_COMPARISON '+JSON.stringify({iterations:2000,baseline,cached}));
});
