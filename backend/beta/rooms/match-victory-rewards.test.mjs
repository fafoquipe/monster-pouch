import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {MatchLifecycle,CONTRACT,VICTORY_REWARD} from './match-lifecycle.mjs';
import {MatchSQLiteStore} from './match-lifecycle-sqlite.mjs';
const reservation={matchId:'00000000000000000000000000000001',epoch:'epoch1',users:['alice','bob'],protocol:'p1',content:'c1',rules:'r1',seed:42};
function fixture(t) {
  let time=100000;
  const dir=mkdtempSync(join(tmpdir(),'eronya-victory-'));const path=join(dir,'ledger.sqlite');
  let store=new MatchSQLiteStore(path),engine;
  const create=()=>new MatchLifecycle(store,{now:()=>time,dependencies:r=>({...r,contract:CONTRACT,checkedAt:time,auth:true,coordinator:true,transport:true,simulation:true,ledger:true})});
  engine=create();engine.provisionAccount('alice',300);engine.provisionAccount('bob',600);engine.reserve(reservation);
  const principal=id=>({id,expiresAt:time+60000});
  const status=id=>engine.run(principal(id),'status',{matchId:reservation.matchId,epoch:reservation.epoch});
  const call=(id,action,extra={})=>engine.run(principal(id),action,{matchId:reservation.matchId,epoch:reservation.epoch,seq:status(id).nextSequence,...extra});
  const start=()=>{for(const id of reservation.users){engine.transportConnected(reservation.matchId,id,1);call(id,'ready',{protocol:'p1',content:'c1',rules:'r1'});}
    const startToken=status('alice').startToken;for(const id of reservation.users)call(id,'ack',{startToken});};
  t.after(()=>{store.close();rmSync(dir,{recursive:true});});
  return {get engine(){return engine;},get store(){return store;},principal,status,call,start,
    step:(n,survivor)=>{for(let i=0;i<n;i++){time+=1000;engine.tick();if(survivor&&!status(survivor).result)call(survivor,'heartbeat');}},
    restart:()=>{store.close();store=new MatchSQLiteStore(path);engine=create();},
    balances:()=>store.transaction(s=>structuredClone(s.accounts))};
}
test('confirmed simulation victory atomically awards exactly20/20 to winner only, across repeat and restart',t=>{
  const f=fixture(t);f.start();const receipt=f.engine.completeFromSimulation(reservation.matchId,'epoch1','alice');
  assert.equal(receipt.rewardPolicyId,VICTORY_REWARD.id);
  assert.deepEqual(receipt.awards.map(a=>[a.earthkensDelta,a.sunkensDelta]),[[20,20],[0,0]]);
  const expected=f.balances();assert.equal(expected.alice.earthkens,20);assert.equal(expected.alice.sunkens,20);
  assert.equal(expected.bob.earthkens,0);assert.equal(expected.bob.sunkens,0);assert.equal(expected.alice.trophies,330);
  for(let i=0;i<3;i++)assert.deepEqual(f.engine.completeFromSimulation(reservation.matchId,'epoch1','alice'),receipt);
  f.restart();assert.deepEqual(f.status('bob').result,receipt);assert.deepEqual(f.balances(),expected);
});
test('server-confirmed opponent abandonment rewards the survivor, never the abandoning seat',t=>{
  const f=fixture(t);f.start();f.engine.transportLost(reservation.matchId,'bob',1);f.step(16,'alice');
  const r=f.status('bob').result;assert.equal(r.reason,'abandonment');assert.equal(r.winnerId,'alice');
  assert.deepEqual(r.awards.map(a=>[a.earthkensDelta,a.sunkensDelta]),[[20,20],[0,0]]);
  assert.equal(f.balances().alice.earthkens,20);assert.equal(f.balances().bob.sunkens,0);
});
test('no contest and incomplete loads never award either currency',t=>{
  const f=fixture(t);f.step(31);const receipt=f.status('alice').result;assert.equal(receipt.winnerId,null);
  assert.deepEqual(receipt.awards.map(a=>[a.earthkensDelta,a.sunkensDelta]),[[0,0],[0,0]]);
  assert.deepEqual(Object.values(f.balances()).map(a=>[a.earthkens,a.sunkens]),[[0,0],[0,0]]);
});
test('clients cannot submit or replay a claimed winner; accounts stay unchanged',t=>{
  const f=fixture(t);f.start();const before=f.balances();
  assert.throws(()=>f.engine.run(f.principal('alice'),'complete',{matchId:reservation.matchId,epoch:'epoch1',winnerId:'alice'}),/not_found/);
  assert.throws(()=>f.call('alice','heartbeat',{winnerId:'alice'}),/invalid_fields/);
  assert.throws(()=>f.engine.completeFromSimulation(reservation.matchId,'foreign','alice'),/invalid_simulation_result/);
  assert.deepEqual(f.balances(),before);
});
test('failed durable save rolls back both currencies and trophies, retry credits once',t=>{
  const f=fixture(t);f.start();const before=f.balances();f.store.maxBytes=1;
  assert.throws(()=>f.engine.completeFromSimulation(reservation.matchId,'epoch1','alice'),/ledger_capacity/);
  assert.deepEqual(f.balances(),before);assert.equal(f.status('alice').result,null);
  f.store.maxBytes=4*1024*1024;f.engine.completeFromSimulation(reservation.matchId,'epoch1','alice');
  assert.equal(f.balances().alice.earthkens,20);assert.equal(f.balances().alice.sunkens,20);
});
test('historical results are immutable and accounts do not gain retroactive currency',t=>{
  const f=fixture(t);f.start();f.engine.completeFromSimulation(reservation.matchId,'epoch1','alice');
  f.store.transaction(s=>{for(const a of Object.values(s.accounts)){delete a.earthkens;delete a.sunkens;}
    delete s.matches[reservation.matchId].result.rewardPolicyId;
    for(const a of s.matches[reservation.matchId].result.awards){delete a.earthkensDelta;delete a.sunkensDelta;delete a.earthkensAfter;delete a.sunkensAfter;}});
  const before=f.balances();f.restart();f.engine.completeFromSimulation(reservation.matchId,'epoch1','alice');
  assert.deepEqual(f.balances(),before);assert.equal(f.status('alice').result.rewardPolicyId,undefined);
});
