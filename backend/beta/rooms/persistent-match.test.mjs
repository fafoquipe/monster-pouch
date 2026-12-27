import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {DatabaseSync} from 'node:sqlite';
import {MatchSQLiteStore} from './persistent-match-sqlite.mjs';
import {PersistentMatchCoordinator} from './persistent-match-coordinator.mjs';
import {persistentMatchHandler} from './persistent-match-http.mjs';
import {CONTRACT} from './match-lifecycle.mjs';
const versions={protocol:'mp-2026-12-02-v24-covered-rounds',content:'a'.repeat(64),rules:'ranked-1'};
const users=['ugs:Alice','ugs:Bob'];
const reservation={matchId:'a'.repeat(32),epoch:'epoch-1',users,...versions,seed:42};
export function fixture(t,{durable=false,limits={},afterVerified,providers={}}={}) {
  let now=100000,verifyCalls=0,failProvider=false;
  const dir=durable?mkdtempSync(join(tmpdir(),'moe-persist-')):null,path=dir?join(dir,'test.sqlite'):':memory:';
  let store=new MatchSQLiteStore(path),engine;
  const p={
    health:async({reservation:r})=>({...r,contract:CONTRACT,checkedAt:now,auth:true,coordinator:true,transport:true,simulation:true,ledger:true}),
    verifyReservation:async({reservation:r})=>({...r,allocationId:`allocation-${r.matchId}`,relayCode:r.matchId===reservation.matchId?'ABC123':r.matchId.slice(0,6).toUpperCase(),checkedAt:now}),
    loadPreparation:async({reservation:r})=>({schema:1,loadouts:r.users.map(userId=>({userId,hero:'trusted',whelps:['first','second'],abilityAccess:[]})),mechanicsVersion:'eronya-20261203-shared-combat-math-1.16',catalogueSha256:r.content,abilitySignature:'verified',clockPolicy:'server-10ms-v1'}),
    sealJournal:async({journal})=>({...journal,clockPolicy:'server-10ms-v1'}),
    verify:async input=>{
      verifyCalls++;if(failProvider)throw Error('provider_down');
      // Explicit DOUBLE: does not execute C# or certify simulation/hosting.
      return {schema:1,matchId:input.reservation.matchId,epoch:input.reservation.epoch,inputId:input.inputId,round:input.round,
        blueWins:Math.min(input.round,3),redWins:0,roundWinner:'blue',winner:input.round>=3?'blue':null,terminal:input.round>=3,reason:'simulated_in_test_only',receiptHash:'b'.repeat(64),combatTicks:10,resultTicks:20};
    },...providers
  };
  const create=()=>new PersistentMatchCoordinator(store,{now:()=>now,versions,providers:p,limits,afterVerified});engine=create();
  for(const userId of users)engine.importCanonicalAccount({userId,trophies:600,earthkens:100,sunkens:200,revision:9,sourceReceipt:`receipt-${userId.slice(4)}`,source:'verified-canonical-backup'});
  const principal=id=>({id,expiresAt:now+3600000});
  const state=()=>store.get('matches',reservation.matchId);
  const ctx=(id,extra={})=>({matchId:reservation.matchId,epoch:reservation.epoch,seq:state().seats.find(s=>s.userId===id).seq+1,...extra});
  const call=(id,action,extra={})=>engine.run(principal(id),action,ctx(id,extra));
  const reserve=async()=>{engine.life.reserve(reservation);await engine.prepare(reservation.matchId);};
  const start=async()=>{
    await reserve();for(const id of users)engine.life.transportConnected(reservation.matchId,id,1);
    for(const id of users)await call(id,'ready',versions);
    const startToken=state().startToken;for(const id of users)await call(id,'ack',{startToken});assert.equal(state().phase,'active');
  };
  const introduce=async()=>{
    const prep=store.get('preparation',reservation.matchId);
    if(prep.roundIntroduction&&prep.roundOpenedAt===null)for(const id of users)await call(id,'round-ready',{round:prep.round});
    now=Math.max(now,store.get('preparation',reservation.matchId).roundOpenedAt);
  };
  const round=async(commands=[])=>{
    await introduce();
    const r=store.get('preparation',reservation.matchId).round;
    for(const id of users)for(const command of commands)await call(id,'command',{round:r,command});
    for(const id of users)await call(id,'journal',{round:r,commands});
  };
  const restart=()=>{store.close();store=new MatchSQLiteStore(path);engine=create();};
  t.after(()=>{store.close();if(dir)rmSync(dir,{recursive:true});});
  return {get store(){return store;},get engine(){return engine;},p,principal,ctx,call,start,round,introduce,reserve,state,restart,get verifyCalls(){return verifyCalls;},advance:ms=>now+=ms,get now(){return now;},providerDown:value=>failProvider=value};
}
test('missing providers/config/migration fail closed without creating zero balances',async t=>{
  const f=fixture(t);f.engine.p={};await assert.rejects(()=>f.engine.run(f.principal(users[0]),'queue/challenge',{}),/trusted_providers_required/);
  f.engine.p=f.p;await assert.rejects(()=>f.engine.run(f.principal('ugs:Unmigrated'),'queue/challenge',{}),/canonical_migration_required/);
  assert.equal(f.store.get('accounts','ugs:Unmigrated'),null);
  assert.throws(()=>new PersistentMatchCoordinator(f.store,{}),/explicit_current_versions_required/);
});
test('migration is private, preserves exact balances/revision and cannot reset or import local totals',t=>{
  const f=fixture(t),before=f.store.get('accounts',users[0]);
  assert.throws(()=>f.engine.importCanonicalAccount({userId:'ugs:Local',trophies:10000,earthkens:0,sunkens:0,revision:0,source:'client',sourceReceipt:'r'}),/verified_migration_required/);
  assert.throws(()=>f.engine.importCanonicalAccount({userId:users[0],trophies:0,earthkens:0,sunkens:0,revision:0,source:'verified-canonical-backup',sourceReceipt:'new'}),/migration_conflict/);
  assert.deepEqual(f.store.get('accounts',users[0]),before);
});
test('atomic queue reserves both canonical users and double Partida recovers same match',async t=>{
  const f=fixture(t);let queued;
  for(const id of users){const ch=await f.engine.run(f.principal(id),'queue/challenge',{});
    const a=await f.engine.run(f.principal(id),'queue/activate',{requestId:'activate-1',nonce:ch.nonce});
    queued=await f.engine.run(f.principal(id),'queue/queue',{activationId:a.activationId,requestId:'queue-1',seq:1,mode:'ranked',region:'beta-fixed',latencyMs:20,...versions});
  }
  assert.equal(queued.state,'reserved');assert.equal(f.store.entries('matches').length,1);
  for(const id of users){const again=await f.engine.run(f.principal(id),'queue/activate',{});assert.equal(again.matchId,queued.matchId);}
  assert.equal(Object.keys(f.store.get('queue','current').sessions).length,0);
});
test('wrong Relay seats cannot bind and public self-grant/finish is absent',async t=>{
  const f=fixture(t,{providers:{verifyReservation:async()=>({...reservation,users:['ugs:Intruder',users[1]],allocationId:'allocation',relayCode:'ABC123',checkedAt:100000})}});
  f.engine.life.reserve(reservation);await assert.rejects(()=>f.engine.prepare(reservation.matchId),/verified_relay_seats_required/);assert.equal(f.store.get('bindings',reservation.matchId),null);
  for(const action of ['bindRelay','finish','reserve','provision','result'])await assert.rejects(()=>f.engine.run(f.principal(users[0]),action,{}),/not_found/);
});
test('own seat/epoch/sequence required for every command; timestamps cannot be supplied',async t=>{
  const f=fixture(t);await f.start();const body=f.ctx(users[0],{round:1,command:{kind:'buy',unit:'whelp'}});
  await assert.rejects(()=>f.engine.run(f.principal('ugs:Intruder'),'command',body),/match_not_found/);
  await assert.rejects(()=>f.engine.run(f.principal(users[0]),'command',{...body,epoch:'old'}),/stale_epoch/);
  await assert.rejects(()=>f.engine.run(f.principal(users[0]),'command',{...body,commandTicks:[0]}),/invalid_fields/);
  await assert.rejects(()=>f.engine.run(f.principal(users[0]),'command',{...body,seq:100}),/sequence_gap/);
  await f.engine.run(f.principal(users[0]),'command',body);
  assert.deepEqual(await f.engine.run(f.principal(users[0]),'command',body),{accepted:true,seq:body.seq,tick:0});
  await assert.rejects(()=>f.engine.run(f.principal(users[0]),'command',{...body,command:{kind:'sell'}}),/command_conflict/);
});
test('journals are immutable, timing is recorded at command receipt and unreceived orders fail',async t=>{
  const f=fixture(t);await f.start();f.advance(120);
  await f.call(users[0],'command',{round:1,command:{kind:'buy'}});f.advance(180);
  const body=f.ctx(users[0],{round:1,commands:[{kind:'buy'}]});await f.engine.run(f.principal(users[0]),'journal',body);
  const j=f.store.entries('journals')[0][1];assert.deepEqual(j.sealed.commandTicks,[12]);assert.equal(j.sealed.preparationTicks,30);
  await f.engine.run(f.principal(users[0]),'journal',body);
  await assert.rejects(()=>f.engine.run(f.principal(users[0]),'journal',{...body,commands:[]}),/journal_conflict/);
  await assert.rejects(()=>f.call(users[1],'journal',{round:1,commands:[{kind:'buy'}]}),/unreceived_commands/);
});
test('three trusted rounds, double final submission and repeated finish credit once in real SQLite',async t=>{
  const f=fixture(t,{durable:true});await f.start();await f.round();await f.round();
  await f.introduce();
  const lastA=f.ctx(users[0],{round:3,commands:[]});await f.engine.run(f.principal(users[0]),'journal',lastA);
  const lastB=f.ctx(users[1],{round:3,commands:[]});await f.engine.run(f.principal(users[1]),'journal',lastB);
  const receipt=f.store.get('receipts',reservation.matchId);assert.equal(receipt.winnerId,users[0]);assert.equal(f.verifyCalls,3);
  assert.deepEqual(f.store.get('accounts',users[0]),{trophies:630,earthkens:120,sunkens:220,revision:10});
  assert.deepEqual(f.store.get('accounts',users[1]),{trophies:590,earthkens:100,sunkens:200,revision:10});
  await f.engine.run(f.principal(users[1]),'journal',lastB);
  f.engine.life.completeFromSimulation(reservation.matchId,reservation.epoch,users[0]);f.restart();assert.deepEqual(f.store.get('receipts',reservation.matchId),receipt);
  assert.equal(f.store.get('accounts',users[0]).earthkens,120);
});
test('crash after trusted result before ledger drains on restart without a second verification',async t=>{
  let crash=true;
  const f=fixture(t,{durable:true,afterVerified:v=>{if(v.result.terminal&&crash)throw Error('injected_process_loss');}});
  await f.start();await f.round();await f.round();await assert.rejects(()=>f.round(),/injected_process_loss/);
  assert.equal(f.store.get('verification',reservation.matchId).applied,false);assert.equal(f.store.get('accounts',users[0]).trophies,600);
  crash=false;f.restart();assert.equal(f.store.get('accounts',users[0]).trophies,630);assert.equal(f.store.get('verification',reservation.matchId).applied,true);
  assert.equal(f.verifyCalls,3);await f.engine.recover();assert.equal(f.store.get('accounts',users[0]).earthkens,120);
});
test('storage failure halfway through ledger rolls back BOTH accounts and receipt, retry applies once',async t=>{
  const f=fixture(t);await f.start();await f.round();await f.round();
  let original=f.store.set.bind(f.store),armed=true;
  f.store.set=(table,id,value)=>{if(armed&&table==='accounts'&&id===users[1])throw Error('injected_disk_failure');return original(table,id,value);};
  await assert.rejects(()=>f.round(),/injected_disk_failure/);
  assert.equal(f.store.get('accounts',users[0]).earthkens,100);assert.equal(f.store.get('receipts',reservation.matchId),null);
  assert.equal(f.store.get('verification',reservation.matchId).applied,false);
  armed=false;f.engine.applyVerified(reservation.matchId);f.engine.applyVerified(reservation.matchId);
  assert.equal(f.store.get('accounts',users[0]).earthkens,120);
});
test('restart/reconnect invalidates old absence; fresh confirmed abandonment awards once',async t=>{
  const f=fixture(t,{durable:true,limits:{heartbeatMs:20000,reconnectMs:45000,observerGapMs:60000}});await f.start();f.restart();assert.equal(f.state().phase,'recovering');
  for(const id of users){f.engine.life.transportConnected(reservation.matchId,id,2);await f.call(id,'reconnect');}
  assert.equal(f.state().phase,'active');f.engine.life.transportLost(reservation.matchId,users[0],1);assert.equal(f.state().seats[0].disconnectedAt,undefined);
  f.engine.life.transportLost(reservation.matchId,users[0],2);f.advance(46000);await f.call(users[1],'heartbeat');
  const result=f.state().result;assert.equal(result.reason,'abandonment');assert.equal(result.winnerId,users[1]);
  assert.equal(f.store.get('accounts',users[0]).trophies,590);assert.equal(f.store.get('accounts',users[1]).trophies,630);
  assert.equal(f.store.get('accounts',users[1]).earthkens,120);assert.equal(f.store.get('accounts',users[1]).sunkens,220);
  assert.equal(f.verifyCalls,0);const before=users.map(id=>f.store.get('accounts',id));
  f.restart();await f.call(users[1],'heartbeat');await f.engine.recover();
  assert.deepEqual(f.store.get('receipts',reservation.matchId),result);assert.deepEqual(users.map(id=>f.store.get('accounts',id)),before);
});
test('hibernation construction preserves active generation instead of fabricating a restart',async t=>{
  const f=fixture(t);await f.start();const engine=new PersistentMatchCoordinator(f.store,{now:()=>f.now,versions,providers:f.p,recoverOnConstruction:false});
  assert.equal(engine.active(users[0]).phase,'active');
});
test('retention deletes technical rows, keeps ledger and receipt tombstone, blocks reused match IDs',async t=>{
  const f=fixture(t);await f.start();await f.round();await f.round();await f.round();const receipt=f.store.get('receipts',reservation.matchId);
  f.advance(86400001);f.store.prune(f.now);assert.equal(f.store.entries('matches').length,0);assert.equal(f.store.entries('journals').length,0);
  assert.equal((await f.engine.run(f.principal(users[0]),'resume',{})).result.matchId,reservation.matchId);
  assert.deepEqual(f.store.get('receipts',reservation.matchId),receipt);assert.throws(()=>f.engine.life.reserve(reservation),/retired_match_id/);
  assert.deepEqual(f.engine.life.completeFromSimulation(reservation.matchId,reservation.epoch,users[0]),receipt);
});
test('real historical JSON migrates atomically with policy/receipts/currency untouched and no replay',t=>{
  const dir=mkdtempSync(join(tmpdir(),'moe-legacy-')),path=join(dir,'ledger.sqlite');t.after(()=>rmSync(dir,{recursive:true}));
  const db=new DatabaseSync(path),legacy={schema:1,accounts:{'ugs:Old':{trophies:888,earthkens:54,sunkens:77,revision:3}},matches:{},observedAt:123,nextOrder:7};
  db.exec('CREATE TABLE match_lifecycle(id INTEGER PRIMARY KEY,value TEXT)');db.prepare('INSERT INTO match_lifecycle VALUES(1,?)').run(JSON.stringify(legacy));db.close();
  let store=new MatchSQLiteStore(path);assert.deepEqual(store.get('accounts','ugs:Old'),legacy.accounts['ugs:Old']);store.close();
  store=new MatchSQLiteStore(path);assert.deepEqual(store.get('accounts','ugs:Old'),legacy.accounts['ugs:Old']);assert.equal(store.get('meta','lifecycle').nextOrder,7);store.close();
});
test('saturation/rate/oversized journal reject without increasing sequence or changing ledger',async t=>{
  const f=fixture(t,{limits:{maxCommands:1}});await f.start();await f.call(users[0],'command',{round:1,command:{kind:'buy'}});
  const before=f.state();await assert.rejects(()=>f.call(users[0],'command',{round:1,command:{kind:'sell'}}),/command_capacity/);assert.deepEqual(f.state(),before);
  await assert.rejects(()=>f.call(users[1],'journal',{round:1,commands:Array(257).fill({})}),/invalid_journal/);
  const count=f.store.usage().rows;f.store.maxRows=count;assert.throws(()=>f.store.set('accounts','ugs:new',{trophies:1}),/durable_storage_capacity/);
  f.engine.c.maxRequestsPerMinute=1;await assert.rejects(()=>f.call(users[0],'status'),/rate_limited/);
});
test('HTTP verifies each operation, rejects foreign seats, malformed bodies, huge payloads and public callbacks',async t=>{
  const f=fixture(t);await f.start();let authCalls=0;
  const handler=persistentMatchHandler({coordinator:f.engine,verify:async token=>{authCalls++;return token==='Bearer good'?f.principal(users[0]):token==='Bearer foreign'?f.principal('ugs:Intruder'):null;}});
  const post=(action,body,token='good')=>handler(new Request(`https://test/v2/match/${action}`,{method:'POST',headers:{Authorization:`Bearer ${token}`,'Content-Type':'application/json'},body:JSON.stringify(body)}));
  assert.equal((await post('status',{matchId:reservation.matchId,epoch:reservation.epoch})).status,200);
  assert.equal((await post('status',{matchId:reservation.matchId,epoch:reservation.epoch},'foreign')).status,404);
  assert.equal((await post('status',{},'bad')).status,401);
  assert.equal((await post('finish',{winner:users[0]})).status,404);
  assert.equal((await post('journal',{padding:'x'.repeat(40000)})).status,413);assert.equal(authCalls,4);
});
test('trusted runtime pings are batched; expired identities and stale socket generations cannot renew presence',async t=>{
  const f=fixture(t);await f.start();f.advance(60000);const proof={id:users[0],matchId:reservation.matchId,epoch:reservation.epoch,generation:1,expiresAt:f.now+10000,at:f.now};
  const before=f.state().seats[0].lastSeen;
  f.engine.transportPulses([{...proof,generation:0},{...proof,expiresAt:f.now}]);assert.equal(f.state().seats[0].lastSeen,before);
  f.engine.transportPulses([proof]);assert.equal(f.state().seats[0].lastSeen,f.now);
  await assert.rejects(()=>f.engine.run(f.principal(users[0]),'transportPulses',{proofs:[proof]}),/not_found/);
});
test('pending verified result cannot be overwritten by timeout before ledger retry',async t=>{
  const f=fixture(t,{afterVerified:v=>{if(v.result.terminal)throw Error('crash');}});await f.start();await f.round();await f.round();await assert.rejects(()=>f.round(),/crash/);
  f.advance(1000000);f.engine.life.tick();assert.equal(f.state().phase,'active');assert.equal(f.state().result,null);
  f.engine.applyVerified(reservation.matchId);assert.equal(f.state().result.reason,'completed');assert.equal(f.store.get('accounts',users[0]).trophies,630);
});
test('draws permit more than five rounds; incorrect scores and premature terminal verifier output fail closed',async t=>{
  const f=fixture(t,{providers:{verify:async input=>({schema:1,matchId:input.reservation.matchId,epoch:input.reservation.epoch,inputId:input.inputId,round:input.round,blueWins:Math.max(0,input.round-5),redWins:0,roundWinner:input.round<=5?null:'blue',winner:input.round===8?'blue':null,terminal:input.round===8,reason:'draw_test',receiptHash:'c'.repeat(64),combatTicks:1,resultTicks:0})}});
  await f.start();for(let i=0;i<8;i++)await f.round();assert.equal(f.state().result.winnerId,users[0]);assert.equal(f.store.get('preparation',reservation.matchId).round,8);
  const other=fixture(t,{providers:{verify:async input=>({schema:1,matchId:input.reservation.matchId,epoch:input.reservation.epoch,inputId:input.inputId,round:1,blueWins:3,redWins:0,roundWinner:'blue',winner:'blue',terminal:true,reason:'forged_score',receiptHash:'c'.repeat(64),combatTicks:1,resultTicks:0})}});
  await other.start();await assert.rejects(()=>other.round(),/invalid_trusted_result/);assert.equal(other.store.get('receipts',reservation.matchId),null);
});
test('daily SQL write budget rejects new growth and keeps saved progress intact',t=>{
  const f=fixture(t),before=f.store.get('accounts',users[0]);f.store.maxDailyRowsWritten=1;f.store.writeBudget=null;
  assert.throws(()=>f.store.atomic(()=>f.store.set('accounts','ugs:New',{trophies:10})),/daily_sql_write_budget/);
  assert.deepEqual(f.store.get('accounts',users[0]),before);assert.equal(f.store.get('accounts','ugs:New'),null);
});
test('simultaneous arrivals create one duel and one wait; capacity failure rolls back both seats',async t=>{
  const f=fixture(t,{limits:{maxActive:1}});
  for(const id of ['ugs:Third','ugs:Fourth'])f.engine.importCanonicalAccount({userId:id,trophies:600,earthkens:0,sunkens:0,revision:0,sourceReceipt:`receipt-${id.slice(4)}`,source:'verified-canonical-backup'});
  const enqueue=async id=>{const ch=await f.engine.run(f.principal(id),'queue/challenge',{}),a=await f.engine.run(f.principal(id),'queue/activate',{requestId:'a',nonce:ch.nonce});return f.engine.run(f.principal(id),'queue/queue',{activationId:a.activationId,requestId:'q',seq:1,mode:'ranked',region:'beta-fixed',latencyMs:10,...versions});};
  await Promise.all([...users,'ugs:Third'].map(enqueue));assert.equal(f.store.entries('matches').length,1);const state=f.store.get('queue','current');assert.equal(Object.values(state.tickets).filter(t=>t.state==='waiting').length,1);
  await assert.rejects(()=>enqueue('ugs:Fourth'),/durable_history_capacity/);assert.equal(f.store.entries('matches').length,1);assert.equal(f.engine.active('ugs:Third'),undefined);
});
test('slow health or broken clock provider cannot arm or seal a match',async t=>{
  const f=fixture(t);await f.start();f.advance(30000);f.engine.p.health=async()=>({contract:CONTRACT,checkedAt:f.now,simulation:false});
  await assert.rejects(()=>f.call(users[0],'command',{round:1,command:{kind:'buy'}}),/dependencies_unavailable/);
  f.engine.p.health=async({reservation:r})=>({...r,contract:CONTRACT,checkedAt:f.now,auth:true,coordinator:true,transport:true,simulation:true,ledger:true});
  f.engine.p.sealJournal=async({journal})=>({...journal,preparationTicks:0,clockPolicy:'server-10ms-v1'});
  await assert.rejects(()=>f.call(users[0],'journal',{round:1,commands:[]}),/trusted_clock_required/);assert.equal(f.store.entries('journals').length,0);
});
test('authoritative combat presentation schedules future preparation across SQLite restart, rejecting early orders without consuming sequence',async t=>{
  const f=fixture(t,{durable:true});await f.start();await f.round();const prep=f.store.get('preparation',reservation.matchId),opens=prep.roundIntroduction.earliestAt;
  assert.equal(prep.roundOpenedAt,null);assert.equal(opens,f.now+2840);const seq=f.ctx(users[0]).seq;
  await assert.rejects(()=>f.call(users[0],'command',{round:2,command:{kind:'buy'}}),/preparation_not_open/);assert.equal(f.ctx(users[0]).seq,seq);
  f.restart();for(const id of users){f.engine.life.transportConnected(reservation.matchId,id,2);await f.call(id,'reconnect');}
  assert.equal(f.store.get('preparation',reservation.matchId).roundOpenedAt,null);
  for(const id of users)await f.call(id,'round-ready',{round:2});
  assert.equal(f.store.get('preparation',reservation.matchId).roundOpenedAt,opens);f.advance(2839);
  const before=f.ctx(users[0]).seq;await assert.rejects(()=>f.call(users[0],'journal',{round:2,commands:[]}),/preparation_not_open/);assert.equal(f.ctx(users[0]).seq,before);
  f.advance(1);assert.equal((await f.call(users[0],'command',{round:2,command:{kind:'buy'}})).tick,0);
});
test('slow verifier leaves a full preparation window after result arrival and preserves frozen combat start',async t=>{
  const f=fixture(t);await f.start();const original=f.p.verify,started=f.now;
  f.p.verify=async input=>{f.advance(5000);return original(input);};await f.round();const prep=f.store.get('preparation',reservation.matchId);
  assert.equal(prep.lastTiming.combatStartedAt,started);assert.equal(prep.lastTiming.presentationEndsAt,started+300);assert.equal(prep.roundOpenedAt,null);
  assert.equal(prep.roundIntroduction.earliestAt,f.now+2540);
  for(const id of users)await f.call(id,'round-ready',{round:2});f.advance(2540);
  assert.equal((await f.call(users[0],'command',{round:2,command:{kind:'buy'}})).tick,0);
});
test('restart with temporarily unavailable ledger remains readable and retries pending settlement',async t=>{
  const f=fixture(t,{afterVerified:v=>{if(v.result.terminal)throw Error('crash');}});await f.start();await f.round();await f.round();await assert.rejects(()=>f.round(),/crash/);
  const set=f.store.set.bind(f.store);f.store.set=(table,id,value)=>{if(table==='accounts'&&id===users[1])throw Error('disk_unavailable');return set(table,id,value);};
  const restarted=new PersistentMatchCoordinator(f.store,{now:()=>f.now,versions,providers:f.p});assert.equal(restarted.recoveryErrors.length,1);
  const status=await restarted.run(f.principal(users[0]),'status',{matchId:reservation.matchId,epoch:reservation.epoch});assert.equal(status.settlementPending,true);assert.equal(status.available,false);assert.equal(f.store.get('accounts',users[0]).earthkens,100);
  f.store.set=set;await restarted.recover();assert.equal(f.store.get('accounts',users[0]).earthkens,120);assert.equal(f.store.get('verification',reservation.matchId).applied,true);
});
test('alarm expansion reserves compatible waiting users atomically without a client ready command',async t=>{
  const f=fixture(t);f.store.transaction(s=>{s.accounts[users[1]].trophies=900;});
  for(const id of users){const ch=await f.engine.run(f.principal(id),'queue/challenge',{}),a=await f.engine.run(f.principal(id),'queue/activate',{requestId:'a',nonce:ch.nonce});await f.engine.run(f.principal(id),'queue/queue',{activationId:a.activationId,requestId:'q',seq:1,mode:'ranked',region:'beta-fixed',latencyMs:10,...versions});}
  assert.equal(f.store.entries('matches').length,0);f.advance(10000);await f.engine.recover();assert.equal(f.store.entries('matches').length,1);assert.equal(Object.keys(f.store.get('queue','current').sessions).length,0);
});
test('preparation and verification have finite deadlines even if authenticated sockets keep pinging',async t=>{
  const f=fixture(t);await f.start();f.advance(120001);f.engine.transportPulses(users.map(id=>({id,matchId:reservation.matchId,epoch:reservation.epoch,generation:1,expiresAt:f.now+1000,at:f.now})));await f.engine.recover();
  assert.equal(f.state().result.reason,'preparation_timeout');assert.equal(f.state().result.winnerId,null);assert.equal(f.store.get('accounts',users[0]).earthkens,100);
  const g=fixture(t);await g.start();g.providerDown(true);await assert.rejects(()=>g.round(),/provider_down/);g.advance(120001);await g.engine.recover();assert.equal(g.state().result.reason,'verification_timeout');assert.equal(g.state().result.winnerId,null);
});

test('server confirms either absent seat and awards only its authenticated survivor',async t=>{
  const f=fixture(t,{limits:{heartbeatMs:20000,reconnectMs:45000,observerGapMs:60000}});await f.start();
  f.engine.life.transportLost(reservation.matchId,users[1],1);f.advance(46000);await f.call(users[0],'heartbeat');
  assert.equal(f.state().result.winnerId,users[0]);assert.equal(f.store.get('accounts',users[0]).earthkens,120);assert.equal(f.store.get('accounts',users[0]).sunkens,220);
  assert.equal(f.store.get('accounts',users[1]).trophies,590);
});
test('both absent never produce trophies or currency rewards',async t=>{
  const f=fixture(t,{limits:{heartbeatMs:20000,reconnectMs:45000,observerGapMs:60000}});await f.start();const before=users.map(id=>f.store.get('accounts',id));
  for(const id of users)f.engine.life.transportLost(reservation.matchId,id,1);
  f.advance(46000);await f.engine.recover();
  assert.equal(f.state().result.reason,'both_absent');assert.equal(f.state().result.winnerId,null);assert.deepEqual(users.map(id=>f.store.get('accounts',id)),before);
});
test('server dependency outage invalidates unilateral absence evidence',async t=>{
  const f=fixture(t,{limits:{heartbeatMs:20000,reconnectMs:45000,observerGapMs:60000}});await f.start();const before=users.map(id=>f.store.get('accounts',id));
  f.engine.life.transportLost(reservation.matchId,users[0],1);
  const health=f.p.health;f.p.health=async input=>({...await health(input),simulation:false});
  f.advance(46000);await assert.rejects(()=>f.call(users[1],'heartbeat'),/dependencies_unavailable/);await f.engine.recover();assert.equal(f.state().phase,'recovering');
  f.advance(120001);await f.engine.recover();
  assert.equal(f.state().result.reason,'server_interruption');assert.equal(f.state().result.winnerId,null);assert.deepEqual(users.map(id=>f.store.get('accounts',id)),before);
});
test('restart cannot reinterpret one survivor reconnect as a verified forfeit',async t=>{
  const f=fixture(t,{durable:true,limits:{heartbeatMs:20000,reconnectMs:45000,observerGapMs:60000}});await f.start();const before=users.map(id=>f.store.get('accounts',id));
  f.engine.life.transportLost(reservation.matchId,users[0],1);f.restart();
  f.engine.life.transportConnected(reservation.matchId,users[1],2);await f.call(users[1],'reconnect');
  f.advance(120001);await f.engine.recover();
  assert.equal(f.state().result.reason,'server_interruption');assert.equal(f.state().result.winnerId,null);assert.deepEqual(users.map(id=>f.store.get('accounts',id)),before);
});
test('preparation deadline never truncates silent-disconnect grace; fresh survivor then wins',async t=>{
  const f=fixture(t,{limits:{heartbeatMs:20000,reconnectMs:105000,observerGapMs:60000}});await f.start();
  for(let i=0;i<4;i++){f.advance(30000);await f.call(users[1],'heartbeat');await f.engine.recover();}
  f.advance(1001);await f.call(users[1],'heartbeat');await f.engine.recover();assert.equal(f.state().phase,'active');
  f.advance(4000);await f.call(users[1],'heartbeat');assert.equal(f.state().result.reason,'abandonment');assert.equal(f.state().result.winnerId,users[1]);
  assert.equal(f.store.get('accounts',users[1]).earthkens,120);assert.equal(f.store.get('accounts',users[1]).sunkens,220);
});
test('expired authentication cannot supply the post-deadline survivor proof',async t=>{
  const f=fixture(t,{limits:{heartbeatMs:20000,reconnectMs:45000,observerGapMs:60000}});await f.start();
  f.engine.life.transportLost(reservation.matchId,users[0],1);f.advance(46000);
  await assert.rejects(()=>f.engine.run({id:users[1],expiresAt:f.now-1},'heartbeat',f.ctx(users[1])),/unauthorized/);
  await f.engine.recover();assert.equal(f.state().result,null);assert.equal(f.store.get('accounts',users[1]).earthkens,100);
});

test('malformed commands are rejected without consuming sequence or poisoning journal',async t=>{
 const f=fixture(t);await f.start();
 for(const command of [{kind:'not-a-command'},{kind:'buy',damage:999},{kind:'buy',slot:0.5},{kind:'place',x:2147483648},{kind:'store',bench:'true'},{kind:'choose',unit:[]},{}]){
   const before=f.state();await assert.rejects(()=>f.call(users[0],'command',{round:1,command}),/invalid_command/);assert.deepEqual(f.state(),before);assert.equal(f.store.entries('commands').length,0);
 }
 await f.call(users[0],'command',{round:1,command:{kind:'buy',slot:0}});
 assert.equal(f.store.entries('commands')[0][1].commands.length,1);
});
test('accepted command masks cannot name unreceived commands',async t=>{
 const f=fixture(t,{providers:{verify:async input=>({schema:1,matchId:input.reservation.matchId,epoch:input.reservation.epoch,inputId:input.inputId,round:1,
 blueWins:1,redWins:0,terminal:false,winner:null,roundWinner:'blue',reason:'explicit_test_double',receiptHash:'b'.repeat(64),combatTicks:1,resultTicks:1,acceptedBlue:[0],acceptedRed:[]})}});
 await f.start();await f.call(users[0],'journal',{round:1,commands:[]});await assert.rejects(()=>f.call(users[1],'journal',{round:1,commands:[]}),/invalid_trusted_result/);
 assert.equal(f.store.get('verification',reservation.matchId),null);assert.equal(f.store.get('accounts',users[0]).earthkens,100);
});

const roundReadPreparation={schema:1,loadouts:users.map(userId=>({userId,monsterId:'bugaloo',whelpIds:['blotan'],abilityAccess:{unrestricted:false,entries:[]}})),mechanicsVersion:'eronya-20261203-shared-combat-math-1.17',catalogueSha256:versions.content,abilitySignature:'a'.repeat(64),clockPolicy:'server-10ms-v1'};
const roundRead=(f,id,round)=>f.engine.run(f.principal(id),'round',{matchId:reservation.matchId,epoch:reservation.epoch,round});
test('canonical round is member-only, sealed and verified before reveal, with no presence mutation',async t=>{
 const f=fixture(t,{providers:{loadPreparation:async()=>roundReadPreparation}});await f.start();
 await assert.rejects(()=>roundRead(f,'ugs:Intruder',1),/match_not_found/);
 await assert.rejects(()=>roundRead(f,users[0],1),/round_not_verified/);
 await f.call(users[0],'command',{round:1,command:{kind:'buy',slot:0}});
 await f.call(users[0],'journal',{round:1,commands:[{kind:'buy',slot:0}]});await assert.rejects(()=>roundRead(f,users[1],1),/round_not_verified/);
 await f.call(users[1],'journal',{round:1,commands:[]});const before=f.state();
 const view=await roundRead(f,users[0],1);assert.deepEqual(f.state(),before);assert.deepEqual(view.blue.commands,[{kind:'buy',slot:0}]);assert.deepEqual(view.red.commands,[]);
 assert.equal(view.inputId,f.store.get('verification',reservation.matchId).inputId);assert.equal(view.roundResult.round,1);assert.deepEqual(view.preparation,roundReadPreparation);
 view.preparation.loadouts[0].whelpIds[0]='tampered';assert.deepEqual(f.store.get('preparation',reservation.matchId).input,roundReadPreparation);
 await assert.rejects(()=>roundRead(f,users[0],2),/round_not_verified/);
});
test('prior immutable rounds remain readable and HTTP exposes only exact authorized context',async t=>{
 const f=fixture(t,{providers:{loadPreparation:async()=>roundReadPreparation}});await f.start();
 for(let round=1;round<=2;round++){await f.introduce();for(const id of users)await f.call(id,'journal',{round,commands:[]});}
 const prior=await roundRead(f,users[0],1),latest=await roundRead(f,users[0],2);assert.equal(prior.roundResult,null);assert.equal(latest.roundResult.round,2);assert.notEqual(prior.inputId,latest.inputId);
 const handler=persistentMatchHandler({coordinator:f.engine,verify:async()=>f.principal(users[0])});
 const response=await handler(new Request('https://fixture.invalid/v2/match/round',{method:'POST',headers:{Authorization:'Bearer fixture','Content-Type':'application/json'},body:JSON.stringify({matchId:reservation.matchId,epoch:reservation.epoch,round:2})}));
 assert.equal(response.status,200);assert.deepEqual(await response.json(),latest);
 await assert.rejects(()=>f.engine.run(f.principal(users[0]),'round',{matchId:reservation.matchId,epoch:reservation.epoch,round:2,seq:123}),/invalid_fields/);
});
test('private provider fields never leak through canonical round projection',async t=>{
 const f=fixture(t,{providers:{loadPreparation:async()=>({...roundReadPreparation,privateProviderMetadata:'fixture-private'})}});await f.start();
 for(const id of users)await f.call(id,'journal',{round:1,commands:[]});
 await assert.rejects(()=>roundRead(f,users[0],1),/private_preparation_projection_unavailable/);
});

const draftRead=(f,id,round=1)=>f.engine.run(f.principal(id),'draft',{matchId:reservation.matchId,epoch:reservation.epoch,round});
test('own draft recovers only authenticated commands and sequence without consuming presence',async t=>{
 const f=fixture(t);await f.start();
 const own={kind:'buy',slot:0},rival={kind:'reroll',bench:true};
 const ack=await f.call(users[0],'command',{round:1,command:own});f.advance(17);await f.call(users[1],'command',{round:1,command:rival});
 await f.call(users[0],'heartbeat');const before=f.state(),view=await draftRead(f,users[0]);
 assert.deepEqual(f.state(),before);assert.deepEqual(view.commands,[own]);assert.deepEqual(view.sequences,[ack.seq]);assert.deepEqual(view.commandTicks,[ack.tick]);
 assert.equal(view.lastSequence,before.seats[0].seq);assert.equal(view.side,0);assert.equal(view.sealed,false);assert.equal(view.journalSeq,null);assert.equal(view.inputId,null);assert.equal(view.preparationTicks,null);
 view.commands[0].slot=99;assert.deepEqual((await draftRead(f,users[0])).commands,[own]);assert.deepEqual((await draftRead(f,users[1])).commands,[rival]);
 await assert.rejects(()=>draftRead(f,'ugs:Intruder'),/match_not_found/);await assert.rejects(()=>draftRead(f,users[0],2),/stale_round/);
 await assert.rejects(()=>f.engine.run(f.principal(users[0]),'draft',{matchId:reservation.matchId,epoch:reservation.epoch,round:1,userId:users[1]}),/invalid_fields/);
 await assert.rejects(()=>f.engine.run(f.principal(users[0]),'draft',{matchId:reservation.matchId,epoch:'old',round:1}),/stale_epoch/);
});
test('sealed own draft survives SQLite restart and recovers exact idempotent journal retry',async t=>{
 const f=fixture(t,{durable:true});await f.start();await f.call(users[0],'command',{round:1,command:{kind:'buy',slot:0}});
 const payload=f.ctx(users[0],{round:1,commands:[{kind:'buy',slot:0}]});const ack=await f.engine.run(f.principal(users[0]),'journal',payload);
 const before=await draftRead(f,users[0]);assert.equal(before.sealed,true);assert.equal(before.journalSeq,payload.seq);assert.equal(before.inputId,ack.inputId);assert.equal(before.preparationTicks,0);
 f.restart();const restored=await draftRead(f,users[0]);assert.deepEqual(restored,before);assert.equal(f.state().phase,'recovering');
 const retry=await f.engine.run(f.principal(users[0]),'journal',{matchId:restored.matchId,epoch:restored.epoch,round:restored.round,seq:restored.journalSeq,commands:restored.commands});assert.deepEqual(retry,ack);
 assert.equal(f.store.entries('journals').length,1);assert.equal(f.state().phase,'recovering');
});
test('draft HTTP is bounded own projection and completed prior round remains available',async t=>{
 const f=fixture(t);await f.start();await f.round([{kind:'reroll',bench:true}]);
 const handler=persistentMatchHandler({coordinator:f.engine,verify:async()=>f.principal(users[1])});
 const response=await handler(new Request('https://fixture.invalid/v2/match/draft',{method:'POST',headers:{Authorization:'Bearer fixture','Content-Type':'application/json'},body:JSON.stringify({matchId:reservation.matchId,epoch:reservation.epoch,round:1})}));
 assert.equal(response.status,200);assert.equal(response.headers.get('Cache-Control'),'no-store');const value=await response.json();assert.equal(value.side,1);assert.equal(value.roundOpenedAt,null);assert.equal(value.sealed,true);
 const current=await draftRead(f,users[0],2);assert.deepEqual(current.commands,[]);assert.equal(current.sealed,false);assert.equal(current.roundOpenedAt,null);
});

test('canonical bootstrap is available before ready without changing presence or revealing account data',async t=>{
 const f=fixture(t,{providers:{loadPreparation:async()=>roundReadPreparation}});await f.reserve();
 const before=f.state(),body={matchId:reservation.matchId,epoch:reservation.epoch};
 const value=await f.engine.run(f.principal(users[0]),'bootstrap',body);assert.deepEqual(f.state(),before);assert.equal(f.verifyCalls,0);
 assert.deepEqual(Object.keys(value),['schema','matchId','epoch','reservation','preparation']);assert.deepEqual(value.reservation,reservation);assert.deepEqual(value.preparation,roundReadPreparation);
 value.preparation.loadouts[0].monsterId='changed';assert.equal(f.store.get('preparation',reservation.matchId).input.loadouts[0].monsterId,'bugaloo');
 await assert.rejects(()=>f.engine.run(f.principal('ugs:Other'),'bootstrap',body),/match_not_found/);
 await assert.rejects(()=>f.engine.run(f.principal(users[0]),'bootstrap',{...body,seq:1}),/invalid_fields/);
 await assert.rejects(()=>f.engine.run(f.principal(users[0]),'bootstrap',{...body,epoch:'foreign'}),/stale_epoch/);
});
test('bootstrap HTTP is no-store and private provider metadata fails closed',async t=>{
 const f=fixture(t,{providers:{loadPreparation:async()=>roundReadPreparation}});await f.reserve();
 const handler=persistentMatchHandler({coordinator:f.engine,verify:async()=>f.principal(users[1])});
 const response=await handler(new Request('https://fixture.invalid/v2/match/bootstrap',{method:'POST',headers:{Authorization:'Bearer fixture','Content-Type':'application/json'},body:JSON.stringify({matchId:reservation.matchId,epoch:reservation.epoch})}));
 assert.equal(response.status,200);assert.equal(response.headers.get('Cache-Control'),'no-store');assert.equal((await response.json()).schema,1);
 const privatePrep=f.store.get('preparation',reservation.matchId);privatePrep.input.privateMetadata='fixture-private';f.store.atomic(()=>f.store.set('preparation',reservation.matchId,privatePrep));
 await assert.rejects(()=>f.engine.run(f.principal(users[0]),'bootstrap',{matchId:reservation.matchId,epoch:reservation.epoch}),/private_preparation_projection_unavailable/);
});

for(const survivor of users)test('a single withheld journal cannot annul a healthy duel: '+survivor,async t=>{
  const f=fixture(t,{durable:true});await f.start();await f.round();await f.round();
  await f.introduce();const prep=f.store.get('preparation',reservation.matchId);
  await f.call(survivor,'journal',{round:prep.round,commands:[]});
  f.advance(120001);f.engine.transportPulses(users.map(id=>({id,matchId:reservation.matchId,epoch:reservation.epoch,generation:1,expiresAt:f.now+1000,at:f.now})));
  await f.engine.recover();assert.equal(f.state().result.reason,'preparation_abandonment');assert.equal(f.state().result.winnerId,survivor);
  assert.equal(f.store.get('accounts',survivor).earthkens,120);assert.equal(f.store.get('accounts',survivor).sunkens,220);
  assert.equal(f.store.get('accounts',users.find(id=>id!==survivor)).trophies,590);
  const accounts=users.map(id=>f.store.get('accounts',id));await f.engine.recover();f.restart();await f.engine.recover();
  assert.deepEqual(users.map(id=>f.store.get('accounts',id)),accounts);
});
test('a single sealed journal never creates a winner during a server interruption',async t=>{
  const f=fixture(t);await f.start();await f.call(users[0],'journal',{round:1,commands:[]});
  const before=users.map(id=>f.store.get('accounts',id));f.p.health=async()=>{throw Error('health_down');};
  f.advance(120001);f.engine.transportPulses(users.map(id=>({id,matchId:reservation.matchId,epoch:reservation.epoch,generation:1,expiresAt:f.now+1000,at:f.now})));await f.engine.recover();
  assert.equal(f.state().phase,'recovering');f.advance(120001);await f.engine.recover();
  assert.equal(f.state().result.winnerId,null);assert.deepEqual(users.map(id=>f.store.get('accounts',id)),before);
});
