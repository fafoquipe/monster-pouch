import test from 'node:test';
import assert from 'node:assert/strict';
import {MatchLifecycle,CONTRACT,POLICY} from './match-lifecycle.mjs';
import {MatchSQLiteStore} from './match-lifecycle-sqlite.mjs';
import {matchLifecycleHandler} from './match-lifecycle-http.mjs';
const id='00000000000000000000000000000001';
const users=['ugs:Alice123','ugs:Bob123'];
const reservation={matchId:id,epoch:'e1',users,protocol:'mp-2026-12-02-v24-covered-rounds',content:'abcd1234',rules:'casual-1',seed:42};
function setup(t){
 const store=new MatchSQLiteStore(':memory:');let healthy=true;
 const engine=new MatchLifecycle(store,{now:()=>100000,dependencies:r=>healthy?{...r,contract:CONTRACT,checkedAt:100000,auth:true,coordinator:true,transport:true,simulation:true,ledger:true}:null});
 t.after(()=>store.close());for(const u of users)engine.provisionAccount(u,300);engine.reserve(reservation);
 const principal={id:users[0],expiresAt:200000};
 const body={relayCode:'ABC123',protocol:reservation.protocol,content:reservation.content};
 return {engine,store,principal,body,resolve:()=>engine.run(principal,'resolve',body),health:v=>healthy=v};
}
test('resolver requires private server binding and returns exact account context without presence mutation',t=>{
 const f=setup(t);assert.throws(f.resolve,/match_not_found/);f.engine.bindRelay(id,'e1','ABC123');
 const before=f.store.transaction(s=>structuredClone(s));
 assert.deepEqual(f.resolve(),{contract:CONTRACT,matchId:id,epoch:'e1',protocol:reservation.protocol,content:reservation.content,rules:reservation.rules,userId:users[0]});
 assert.deepEqual(f.store.transaction(s=>s),before);
});
test('known Relay code does not disclose another user match',t=>{
 const f=setup(t);f.engine.bindRelay(id,'e1','ABC123');f.principal.id='ugs:Stranger';assert.throws(f.resolve,/match_not_found/);
});
test('identity namespace applies only to account IDs, never match/rule identifiers',t=>{
 const f=setup(t);assert.throws(()=>f.engine.reserve({...reservation,epoch:'ugs:bad'}),/invalid_reservation/);
 for(const bad of ['ugs:','ugs:../x','email:a@b.com','ugs:a:more']){f.principal.id=bad;assert.throws(f.resolve,/unauthorized/);}
});
test('bindings are immutable and cannot be installed through public commands',t=>{
 const f=setup(t);f.engine.bindRelay(id,'e1','ABC123');f.engine.bindRelay(id,'e1','ABC123');
 assert.throws(()=>f.engine.bindRelay(id,'e1','ABC124'),/relay_already_bound/);
 assert.throws(()=>f.engine.run(f.principal,'bindRelay',f.body),/not_found/);
 assert.throws(()=>f.engine.bindRelay(id,'old','ABC123'),/match_not_found/);
});
test('resolve fails closed on incompatible client or unavailable dependencies',t=>{
 const f=setup(t);f.engine.bindRelay(id,'e1','ABC123');f.body.content='old';assert.throws(f.resolve,/incompatible_version/);
 f.body.content=reservation.content;f.health(false);assert.throws(f.resolve,/dependencies_unavailable/);
});
test('resolve rejects malformed bodies, expired identity and extra client claims',t=>{
 const f=setup(t);f.engine.bindRelay(id,'e1','ABC123');
 for(const body of [null,[],{}, {...f.body,winnerId:users[0]}, {...f.body,relayCode:'abc123'}, {...f.body,content:null}])assert.throws(()=>f.engine.run(f.principal,'resolve',body),/invalid_fields/);
 f.principal.expiresAt=100000;assert.throws(f.resolve,/unauthorized/);
});
test('HTTP resolve is authenticated, read-only and never cached; no binding API',async t=>{
 const f=setup(t);f.engine.bindRelay(id,'e1','ABC123');
 const handler=matchLifecycleHandler({lifecycle:f.engine,verify:async token=>token==='Bearer verified'?f.principal:null,limiter:{take(){}}});
 const request=(path,token='verified')=>new Request('https://example.invalid/v2/match/'+path,{method:'POST',headers:{'content-type':'application/json',authorization:'Bearer '+token},body:JSON.stringify(f.body)});
 let res=await handler(request('resolve'));assert.equal(res.status,200);assert.equal(res.headers.get('cache-control'),'no-store');assert.equal((await res.json()).userId,users[0]);
 assert.equal((await handler(request('resolve','forged'))).status,401);assert.equal((await handler(request('bindRelay'))).status,404);
});
test('current policy is fixed on new reservation; unversioned historical reservations retain original losses',t=>{
 const f=setup(t);assert.deepEqual(f.store.transaction(s=>s.matches[id].policy),POLICY);
 f.store.transaction(s=>{const m=s.matches[id];delete m.policy;m.phase='active';m.startedAt=99000;});
 const old=f.engine.completeFromSimulation(id,'e1',users[0]);assert.equal(old.policyVersion,3);assert.equal(old.awards[1].delta,-10);
 assert.deepEqual(f.engine.completeFromSimulation(id,'e1',users[0]),old);
});
