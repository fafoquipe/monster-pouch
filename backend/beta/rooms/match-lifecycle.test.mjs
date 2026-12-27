import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {MatchLifecycle,CONTRACT,POLICY} from './match-lifecycle.mjs';
import {MatchSQLiteStore} from './match-lifecycle-sqlite.mjs';
import {matchLifecycleHandler} from './match-lifecycle-http.mjs';
const reservation={matchId:'00000000000000000000000000000001',epoch:'epoch1',users:['alice','bob'],protocol:'p1',content:'c1',rules:'r1',seed:42};
function fixture(t,{a=300,b=600,durable=false}={}) {
  let time=100000,healthy=true;
  const dir=durable?mkdtempSync(join(tmpdir(),'eronya-admission-')):null;
  const path=dir?join(dir,'ledger.sqlite'):':memory:';
  let store=new MatchSQLiteStore(path),engine;
  const dependencies=r=>healthy?{...r,contract:CONTRACT,checkedAt:time,auth:true,coordinator:true,transport:true,simulation:true,ledger:true}:null;
  const create=()=>new MatchLifecycle(store,{now:()=>time,dependencies});engine=create();
  engine.provisionAccount('alice',a);engine.provisionAccount('bob',b);engine.reserve(reservation);engine.transportConnected('00000000000000000000000000000001','alice',1);engine.transportConnected('00000000000000000000000000000001','bob',1);
  const principal=id=>({id,expiresAt:time+60000});
  const status=id=>engine.run(principal(id),'status',{matchId:'00000000000000000000000000000001',epoch:'epoch1'});
  const call=(id,action,extra={})=>engine.run(principal(id),action,{matchId:'00000000000000000000000000000001',epoch:'epoch1',seq:status(id).nextSequence,...extra});
  const step=(duration,pulse=[])=>{for(let i=0;i<duration;i+=1000){time+=Math.min(1000,duration-i);engine.tick();for(const u of pulse)if(!status(u).result)call(u,'heartbeat');}};
  const start=()=>{
    call('alice','ready',{protocol:'p1',content:'c1',rules:'r1'});
    assert.equal(status('alice').phase,'loading');
    call('bob','ready',{protocol:'p1',content:'c1',rules:'r1'});
    assert.equal(status('alice').phase,'armed');
    const startToken=status('alice').startToken;
    call('alice','ack',{startToken});assert.equal(status('alice').phase,'armed');
    call('bob','ack',{startToken});assert.equal(status('alice').phase,'active');
  };
  t.after(()=>{store.close();if(dir)rmSync(dir,{recursive:true});});
  return {get engine(){return engine;},get store(){return store;},get now(){return time;},principal,status,call,step,start,
    healthy:v=>healthy=v,jump:n=>time+=n,restart:()=>{store.close();store=new MatchSQLiteStore(path);engine=create();engine.recoverAfterRestart();}};
}
test('both loaded, compatible and acked before durable start; one ready is insufficient',t=>{
  const f=fixture(t);f.start();assert.ok(f.status('alice').startedAt);assert.equal(f.status('bob').seed,42);
});
test('server reservation preserves Unity GUID-N match IDs and signed int32 seeds',t=>{
  const f=fixture(t);
  for(const seed of [0,2147483648,-2147483649,4294967296])assert.throws(()=>f.engine.reserve({...reservation,seed}),/invalid_reservation/);
  assert.throws(()=>f.engine.reserve({...reservation,matchId:'peer-made-id'}),/invalid_reservation/);
});
test('lost final ack response is an uncertain start; status reconciles without duplicate awards',t=>{
  const f=fixture(t);
  for(const id of ['alice','bob'])f.call(id,'ready',{protocol:'p1',content:'c1',rules:'r1'});
  const startToken=f.status('alice').startToken;f.call('alice','ack',{startToken});
  f.call('bob','ack',{startToken}); // response intentionally discarded
  assert.equal(f.status('bob').phase,'active');
  f.call('bob','reconnect');f.step(5000,['alice','bob']);assert.equal(f.status('bob').result,null);
  f.step(21000,['alice']);const r=f.status('bob').result;assert.equal(r.winnerId,'alice');
  assert.deepEqual(f.status('bob').result,r);
});
test('load failure and one ack never produce a defeat or cups',t=>{
  const f=fixture(t);f.call('alice','ready',{protocol:'p1',content:'c1',rules:'r1'});f.step(31000,['alice']);
  const r=f.status('bob').result;assert.equal(r.reason,'load_failed');assert.equal(r.winnerId,null);assert.deepEqual(r.awards.map(a=>a.delta),[0,0]);
});
for(const absent of ['alice','bob'])test(`confirmed transport loss by ${absent}: one immutable win/loss`,t=>{
  const f=fixture(t);f.start();const survivor=absent==='alice'?'bob':'alice';
  f.engine.transportLost('00000000000000000000000000000001',absent,1);f.step(16000,[survivor]);
  const r=f.status(absent).result;assert.equal(r.reason,'abandonment');assert.equal(r.winnerId,survivor);
  assert.equal(r.awards.find(a=>a.userId===survivor).delta,30);
  assert.equal(r.awards.find(a=>a.userId===absent).delta,absent==='alice'?-5:-10);
  for(let i=0;i<5;i++)f.engine.tick();assert.deepEqual(f.status(absent).result,r);
});
test('app kill without a disconnect packet is detected by full silence timeout',t=>{
  const f=fixture(t);f.start();f.step(19000,['alice']);assert.equal(f.status('alice').result,null);
  f.step(2000,['alice']);assert.equal(f.status('bob').result.winnerId,'alice');
});
test('lost packet and reconnect within grace do not forfeit',t=>{
  const f=fixture(t);f.start();f.step(6000,['alice']);f.call('bob','heartbeat');
  f.engine.transportLost('00000000000000000000000000000001','bob',1);f.step(10000,['alice']);f.engine.transportConnected('00000000000000000000000000000001','bob',2);f.call('bob','reconnect');f.step(10000,['alice','bob']);
  assert.equal(f.status('bob').phase,'active');assert.equal(f.status('bob').result,null);
});
test('two simultaneous closes produce no contest independent of seat order',t=>{
  const f=fixture(t);f.start();f.engine.transportLost('00000000000000000000000000000001','bob',1);f.engine.transportLost('00000000000000000000000000000001','alice',1);f.step(16000);
  assert.equal(f.status('alice').result.reason,'both_absent');assert.deepEqual(f.status('alice').result.awards.map(a=>a.delta),[0,0]);
});
test('server outage cannot reward the only client to return; both recover or no contest',t=>{
  const f=fixture(t);f.start();f.jump(25000);f.engine.tick();assert.equal(f.status('alice').phase,'recovering');
  f.call('alice','reconnect');f.step(31000,['alice']);assert.equal(f.status('alice').result.reason,'server_interruption');
});
test('failed dependencies suspend absence evidence and require both reconnects',t=>{
  const f=fixture(t);f.start();f.healthy(false);f.step(1000);f.healthy(true);
  f.call('alice','reconnect');assert.equal(f.status('alice').phase,'recovering');f.call('bob','reconnect');
  assert.equal(f.status('alice').phase,'active');assert.equal(f.status('alice').result,null);
});
test('recovery cannot erase confirmed transport loss; replaced socket close is fenced',t=>{
  const f=fixture(t);f.start();f.healthy(false);f.step(1000);f.healthy(true);
  f.call('alice','reconnect');f.engine.transportLost('00000000000000000000000000000001','alice',1);f.call('bob','reconnect');
  assert.equal(f.status('bob').phase,'recovering');f.call('alice','heartbeat');
  assert.equal(f.status('bob').phase,'recovering');
  f.engine.transportConnected('00000000000000000000000000000001','alice',2);f.engine.transportLost('00000000000000000000000000000001','alice',1);
  f.call('alice','reconnect');assert.equal(f.status('bob').phase,'active');
});
test('default gate closed; HTTP 200, wrong version, stale or missing dependency insufficient',t=>{
  const f=fixture(t);
  for(const dependencies of [()=>null,r=>({...r,contract:CONTRACT,checkedAt:f.now,auth:true,coordinator:true,transport:true,ledger:true}),
    r=>({...r,protocol:'old',contract:CONTRACT,checkedAt:f.now,auth:true,coordinator:true,transport:true,simulation:true,ledger:true}),
    r=>({...r,contract:CONTRACT,checkedAt:f.now-10000,auth:true,coordinator:true,transport:true,simulation:true,ledger:true})]) {
    const e=new MatchLifecycle(f.store,{now:()=>f.now,dependencies});assert.equal(e.run(f.principal('alice'),'status',{matchId:'00000000000000000000000000000001',epoch:'epoch1'}).available,false);
  }
});
test('forged winner, third party, wrong epoch, old sequence, old version rejected',t=>{
  const f=fixture(t);const b={matchId:'00000000000000000000000000000001',epoch:'epoch1'};
  assert.throws(()=>f.engine.run(f.principal('alice'),'finish',{...b,winner:'alice'}),/not_found/);
  assert.throws(()=>f.engine.run(f.principal('alice'),'heartbeat',{...b,seq:1,winnerId:'alice'}),/invalid_fields/);
  assert.throws(()=>f.engine.run(f.principal('mallory'),'status',b),/match_not_found/);
  assert.throws(()=>f.engine.run(f.principal('bob'),'status',{...b,epoch:'old'}),/stale_epoch/);
  assert.throws(()=>f.call('alice','ready',{protocol:'old',content:'c1',rules:'r1'}),/incompatible_version/);
  f.call('alice','heartbeat');assert.throws(()=>f.engine.run(f.principal('alice'),'heartbeat',{...b,seq:1}),/stale_sequence/);
  assert.throws(()=>f.engine.run({id:'alice',expiresAt:f.now},'status',b),/unauthorized/);
});
test('restart retains receipt and both ledger updates; absence before restart is invalid',t=>{
  const f=fixture(t,{durable:true});f.start();f.restart();assert.equal(f.status('alice').phase,'recovering');
  f.call('alice','reconnect');f.call('bob','reconnect');f.step(21000,['alice']);const receipt=f.status('bob').result;
  f.restart();assert.deepEqual(f.status('bob').result,receipt);
  for(let i=0;i<3;i++){f.call('bob','reconnect');f.engine.reserve(reservation);}
  assert.deepEqual(f.status('bob').result,receipt);
  assert.deepEqual(f.store.transaction(s=>Object.values(s.accounts).map(a=>[a.trophies,a.revision])),[[330,1],[590,1]]);
});
test('all current trophy floors, clamp and +30 preserved without modifying guest profiles',t=>{
  assert.equal(POLICY.id,'local-online.ladder.2026-10-25');assert.equal(POLICY.version,5);
  for(const [before,loss] of [[0,0],[3,0],[299,0],[300,5],[599,5],[600,10],[899,10],[900,15],[1199,15],[1200,20],[1500,30]]) {
    const f=fixture(t,{b:before});f.start();f.step(21000,['alice']);const r=f.status('bob').result;
    assert.equal(r.awards[1].delta,loss===0?0:-loss);assert.equal(r.awards[1].after,before-loss);assert.equal(r.awards[0].delta,30);
  }
});
test('receipt + two accounts roll back together if durable write fails',t=>{
  const f=fixture(t);f.start();const before=f.store.transaction(s=>structuredClone(s.accounts));
  f.store.maxBytes=1;
  assert.throws(()=>f.step(21000,['alice']),/ledger_capacity/);
  assert.deepEqual(f.store.transaction(s=>s.accounts),before);
  f.store.maxBytes=4*1024*1024;f.jump(5000);f.engine.tick();assert.equal(f.status('alice').phase,'recovering');
});
test('absent account recovers persisted result without keeping client match ID',t=>{
  const f=fixture(t,{durable:true});f.start();f.step(21000,['alice']);const r=f.status('bob').result;
  f.restart();assert.deepEqual(f.engine.run(f.principal('bob'),'resume',{}).result,r);
  assert.throws(()=>f.engine.run(f.principal('mallory'),'resume',{}),/match_not_found/);
});
test('resume prioritizes the live match and durable order when timestamps tie',t=>{
  const f=fixture(t,{durable:true});f.start();f.engine.completeFromSimulation(reservation.matchId,'epoch1','alice');
  const next={...reservation,matchId:'00000000000000000000000000000002',epoch:'epoch2'};f.engine.reserve(next);
  assert.equal(f.engine.run(f.principal('alice'),'resume',{}).matchId,next.matchId);
  const send=(u,action,fields={})=>{
    const state=f.engine.run(f.principal(u),'status',{matchId:next.matchId,epoch:next.epoch});
    return f.engine.run(f.principal(u),action,{matchId:next.matchId,epoch:next.epoch,seq:state.nextSequence,...fields});
  };
  for(const u of next.users){f.engine.transportConnected(next.matchId,u,1);send(u,'ready',{protocol:'p1',content:'c1',rules:'r1'});}
  const state=f.engine.run(f.principal('alice'),'resume',{});
  for(const u of next.users)send(u,'ack',{startToken:state.startToken});
  f.engine.completeFromSimulation(next.matchId,next.epoch,'bob');f.restart();
  assert.equal(f.engine.run(f.principal('alice'),'resume',{}).matchId,next.matchId);
  const matches=f.store.transaction(s=>Object.values(s.matches));
  assert.equal(matches[0].createdAt,matches[1].createdAt);assert.ok(matches[1].order>matches[0].order);
});
test('failed real-view preparation sends no ready or ACK and cannot become a defeat',t=>{
  const f=fixture(t); // Alice successfully built her board; Bob's board construction failed.
  f.call('alice','ready',{protocol:'p1',content:'c1',rules:'r1'});f.step(31000,['alice']);
  const r=f.status('bob').result;assert.equal(r.reason,'load_failed');assert.equal(r.winnerId,null);
  assert.deepEqual(r.awards.map(a=>[a.delta,a.revision]),[[0,0],[0,0]]);
});
test('trusted normal completion and abandonment share one immutable ledger result',t=>{
  const f=fixture(t);f.start();const r=f.engine.completeFromSimulation('00000000000000000000000000000001','epoch1','bob');
  assert.equal(r.reason,'completed');assert.deepEqual(r.awards.map(a=>a.delta),[-5,30]);
  f.engine.transportLost('00000000000000000000000000000001','bob',1);f.step(21000,['alice']);
  assert.deepEqual(f.status('bob').result,r);assert.deepEqual(f.engine.completeFromSimulation('00000000000000000000000000000001','epoch1','bob'),r);
  assert.throws(()=>f.engine.completeFromSimulation('00000000000000000000000000000001','epoch1','alice'),/result_conflict/);
});
test('HTTP adapter authenticates every call and never exposes administrative authority',async t=>{
  const f=fixture(t);let verified=0;
  const handle=matchLifecycleHandler({lifecycle:f.engine,verify:async bearer=>{verified++;return bearer==='Bearer real'?f.principal('alice'):null;},limiter:{take(){}}});
  const request=(action,body,token='real')=>handle(new Request('https://fixture.invalid/v2/match/'+action,{method:'POST',headers:{Authorization:'Bearer '+token,'Content-Type':'application/json'},body:JSON.stringify(body)}));
  assert.equal((await request('status',{matchId:'00000000000000000000000000000001',epoch:'epoch1'})).status,200);
  assert.equal((await request('status',{matchId:'00000000000000000000000000000001',epoch:'epoch1'},'forged')).status,401);
  assert.equal((await request('reserve',reservation)).status,404);
  assert.equal((await request('status',{matchId:'00000000000000000000000000000001',epoch:'epoch1',winner:'alice'})).status,400);
  assert.equal((await request('status',{matchId:'00000000000000000000000000000001',epoch:'epoch1',padding:'x'.repeat(3000)})).status,413);
  f.healthy(false);assert.equal((await request('status',{matchId:'00000000000000000000000000000001',epoch:'epoch1'})).status,503);assert.equal(verified,5);
});
