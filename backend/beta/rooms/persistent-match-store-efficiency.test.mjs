import test from 'node:test';
import assert from 'node:assert/strict';
import {DatabaseSync} from 'node:sqlite';

// Optional override compares the unchanged production base with this same suite.
const {PersistentMatchStore}=await import(process.env.PM_STORE_MODULE??'./persistent-match-store.mjs');
const baseline=process.env.PM_STORE_EXPECT_BASELINE==='1';
const tables=['meta','accounts','matches','receipts','queue','preparation','bindings','commands','journals','verification','migration','quota'];
function fixture(t,options={}){
  const db=new DatabaseSync(':memory:');t.after(()=>db.close());
  const calls=[];
  const driver={rows(sql,...args){const rows=db.prepare(sql).all(...args);calls.push({sql,args,rows:rows.length,write:false});return rows;},
    exec(sql,...args){const result=db.prepare(sql).run(...args);calls.push({sql,args,rows:Number(result.changes),write:true});return result;},
    atomic(fn){db.exec('BEGIN');try{const result=fn();db.exec('COMMIT');return result;}catch(error){db.exec('ROLLBACK');throw error;}}};
  const store=new PersistentMatchStore(driver,{now:()=>100000,...options});
  const reset=()=>{calls.length=0;};
  const metrics=()=>({statements:calls.length,selects:calls.filter(c=>!c.write).length,returnedRows:calls.filter(c=>!c.write).reduce((n,c)=>n+c.rows,0),writes:calls.filter(c=>c.write).length});
  const snapshot=()=>Object.fromEntries(tables.map(table=>[table,db.prepare(`SELECT id,value FROM pm_${table} ORDER BY id`).all()]));
  return {store,db,calls,reset,metrics,snapshot};
}

test('normal repeated set/update/delete use one lookup, preserve JSON null and exact no-op writes',t=>{
  const f=fixture(t),s=f.store;
  s.atomic(()=>s.set('preparation','nullable',null));
  const budgetBefore={...s.writeBudget};
  f.reset();s.atomic(()=>s.set('preparation','nullable',null));
  const noop=f.metrics();assert.equal(noop.selects,baseline?2:1);assert.equal(noop.writes,0);assert.deepEqual(s.writeBudget,budgetBefore);
  assert.equal(s.has('preparation','nullable'),true);assert.equal(s.get('preparation','nullable'),null);
  f.reset();s.atomic(()=>s.set('preparation','nullable',{round:2,label:'á'}));
  const update=f.metrics();assert.equal(update.selects,baseline?2:1);assert.equal(update.writes,1);
  assert.deepEqual(s.get('preparation','nullable'),{round:2,label:'á'});
  f.reset();s.atomic(()=>s.delete('preparation','nullable'));
  const deletion=f.metrics();assert.equal(deletion.selects,baseline?2:1);assert.equal(deletion.writes,1);
  assert.equal(s.has('preparation','nullable'),false);
  f.reset();s.atomic(()=>s.delete('preparation','nullable'));assert.deepEqual(f.metrics(),{statements:1,selects:1,returnedRows:0,writes:0});
  const actual=f.db.prepare('SELECT coalesce(sum(length(CAST(value AS BLOB))),0) AS bytes,count(*) AS rows FROM pm_meta').get();
  assert.deepEqual(s.usage(),{bytes:Number(actual.bytes),rows:Number(actual.rows)});
  console.log('store-normal-metrics',JSON.stringify({mode:baseline?'base':'final',noop,update,deletion}));
});

test('immutable receipts and migration rows retain idempotency, including stored JSON null',t=>{
  const f=fixture(t),s=f.store;
  for(const table of ['receipts','migration']){
    s.atomic(()=>s.set(table,'same',{receipt:'server-owned'}));
    const before=f.snapshot(),budget={...s.writeBudget};f.reset();
    s.atomic(()=>s.set(table,'same',{receipt:'server-owned'}));assert.equal(f.metrics().writes,0);assert.deepEqual(s.writeBudget,budget);
    assert.throws(()=>s.atomic(()=>s.set(table,'same',{receipt:'changed'})),e=>e.status===503&&e.code==='immutable_record_conflict');
    assert.deepEqual(f.snapshot(),before);
    s.atomic(()=>s.set(table,'null',null));
    assert.throws(()=>s.atomic(()=>s.set(table,'null',{})),e=>e.code==='immutable_record_conflict');
    assert.equal(s.has(table,'null'),true);
  }
});

test('rollback and storage/write guards leave durable records and cached accounting coherent',t=>{
  const f=fixture(t),s=f.store;
  s.atomic(()=>s.set('preparation','a',{round:1}));const before=f.snapshot(),usage=s.usage();
  assert.throws(()=>s.atomic(()=>{s.set('preparation','a',{round:2});s.delete('meta','lifecycle');throw Error('rollback_fixture');}),/rollback_fixture/);
  assert.deepEqual(f.snapshot(),before);assert.equal(s.writeBudget,null);assert.equal(s.sizeCache,null);assert.deepEqual(s.usage(),usage);
  s.atomic(()=>s.set('preparation','a',{round:2}));assert.deepEqual(s.get('preparation','a'),{round:2});
  s.maxRows=s.usage().rows;const full=f.snapshot();assert.throws(()=>s.atomic(()=>s.set('preparation','b',null)),e=>e.code==='durable_storage_capacity');assert.deepEqual(f.snapshot(),full);
  s.maxBytes=s.usage().bytes;assert.throws(()=>s.atomic(()=>s.set('preparation','a',{round:2,extra:'larger'})),e=>e.code==='durable_storage_capacity');assert.deepEqual(f.snapshot(),full);
  s.maxBytes=4*1024*1024;s.writeBudget=null;s.maxDailyRowsWritten=65;
  assert.throws(()=>s.atomic(()=>s.set('preparation','a',{round:3})),e=>e.code==='daily_sql_write_budget');assert.deepEqual(f.snapshot(),full);
});

test('retention reads one receipt per match per sweep, preserves missing/recent data and refreshes next sweep',t=>{
  const f=fixture(t),s=f.store,ids=['expired','recent','active'];
  s.atomic(()=>{
    for(const id of ids){
      const finishedAt=id==='expired'?0:99999;
      s.set('matches',id,id==='active'?{phase:'active'}:{phase:'finished',result:{finishedAt}});
      if(id!=='active')s.set('receipts',id,{finishedAt,users:['ugs:Alice','ugs:Bob']});
      for(const table of ['commands','journals'])for(let round=1;round<=3;round++)for(const side of ['blue','red'])s.set(table,`${id}:${round}:${side}`,{matchId:id,round,side});
      for(const table of ['preparation','bindings','verification'])s.set(table,id,{matchId:id});
    }
  });
  f.reset();assert.equal(s.prune(100000,{technicalMs:1000,recentMs:100}),16);
  const metric=f.metrics(),receiptQueries=f.calls.filter(c=>c.sql==='SELECT value FROM pm_receipts WHERE id=?');
  assert.equal(receiptQueries.length,baseline?45:3);
  assert.equal(receiptQueries.reduce((n,c)=>n+c.rows,0),baseline?30:2);
  for(const id of ids)assert.equal(s.has('matches',id),id!=='expired');
  for(const table of ['commands','journals','preparation','bindings','verification']){
    assert.equal(s.entries(table).some(([,value])=>value.matchId==='expired'),false);
    for(const id of ['recent','active'])assert.equal(s.entries(table).some(([,value])=>value.matchId===id),true);
  }
  assert.equal(s.entries('receipts').length,2);
  console.log('store-retention-metrics',JSON.stringify({mode:baseline?'base':'final',matches:3,technicalRows:45,receiptQueries:receiptQueries.length,receiptRowsRead:receiptQueries.reduce((n,c)=>n+c.rows,0),...metric}));
  const before=f.snapshot();assert.equal(s.prune(100000,{technicalMs:1000,recentMs:100}),0);assert.deepEqual(f.snapshot(),before);
  // A missing receipt may appear between sweeps; a persistent negative cache
  // would retain this technical history incorrectly.
  s.atomic(()=>s.set('receipts','active',{finishedAt:0,users:['ugs:Alice','ugs:Bob']}));
  assert.equal(s.prune(100000,{technicalMs:1000,recentMs:100}),15);
  assert.equal(s.has('matches','active'),true);assert.equal(s.entries('receipts').length,3);
});
