import test from 'node:test';
import assert from 'node:assert/strict';
import {MatchLifecycle,CONTRACT} from './match-lifecycle.mjs';
import {MatchSQLiteStore} from './match-lifecycle-sqlite.mjs';
import {matchLifecycleHandler} from './match-lifecycle-http.mjs';

const reservation={matchId:'00000000000000000000000000000001',epoch:'epoch1',users:['alice','bob'],protocol:'p1',content:'c1',rules:'r1',seed:42};
function fixture(t){
  const time=100000,store=new MatchSQLiteStore(':memory:');
  const engine=new MatchLifecycle(store,{now:()=>time,dependencies:r=>({...r,contract:CONTRACT,checkedAt:time,auth:true,coordinator:true,transport:true,simulation:true,ledger:true})});
  for(const id of reservation.users)engine.provisionAccount(id,0);engine.reserve(reservation);
  const principal=id=>({id,expiresAt:time+60000});
  const status=id=>engine.run(principal(id),'status',{matchId:reservation.matchId,epoch:'epoch1'});
  const call=(id,action,extra={})=>engine.run(principal(id),action,{matchId:reservation.matchId,epoch:'epoch1',seq:status(id).nextSequence,...extra});
  for(const id of reservation.users){engine.transportConnected(reservation.matchId,id,1);call(id,'ready',{protocol:'p1',content:'c1',rules:'r1'});}
  const startToken=status('alice').startToken;for(const id of reservation.users)call(id,'ack',{startToken});
  const balances=()=>store.transaction(s=>structuredClone(s.accounts));
  const http=matchLifecycleHandler({lifecycle:engine,verify:async token=>principal(token.substring(7)),limiter:{take(){}}});
  const post=(user,action,body)=>http(new Request('https://fixture.invalid/v2/match/'+action,{method:'POST',headers:{Authorization:'Bearer '+user,'Content-Type':'application/json'},body:JSON.stringify(body)}));
  t.after(()=>store.close());return {engine,status,balances,post};
}
test('both agreeing peer reports and disagreeing reports are rejected at the public authority boundary',async t=>{
  const f=fixture(t),before=f.balances();
  for(const winner of ['alice','bob'])for(const user of ['alice','bob']){
    const r=await f.post(user,'result',{...reservation,winnerId:winner,digest:'A'.repeat(64)});
    assert.equal(r.status,404);
  }
  assert.deepEqual(f.balances(),before);assert.equal(f.status('alice').result,null);
});
test('a third account cannot read, inject, or replay an unrelated match',async t=>{
  const f=fixture(t),before=f.balances(),body={matchId:reservation.matchId,epoch:'epoch1'};
  assert.equal((await f.post('eve','status',body)).status,404);
  assert.equal((await f.post('eve','heartbeat',{...body,seq:1})).status,404);
  assert.equal((await f.post('eve','complete',{...body,winnerId:'eve'})).status,404);
  assert.deepEqual(f.balances(),before);assert.equal(f.status('alice').result,null);
});
test('one server result is immutable across double completion, contradictory completion and public replay',async t=>{
  const f=fixture(t),receipt=f.engine.completeFromSimulation(reservation.matchId,'epoch1','alice'),before=f.balances();
  assert.deepEqual(f.engine.completeFromSimulation(reservation.matchId,'epoch1','alice'),receipt);
  assert.throws(()=>f.engine.completeFromSimulation(reservation.matchId,'epoch1','bob'),/result_conflict/);
  assert.equal((await f.post('alice','result',{matchId:reservation.matchId,epoch:'epoch1',winnerId:'alice'})).status,404);
  assert.equal((await f.post('alice','heartbeat',{matchId:reservation.matchId,epoch:'old',seq:3})).status,409);
  assert.deepEqual(f.balances(),before);assert.equal(before.alice.earthkens,20);assert.equal(before.alice.sunkens,20);
});
