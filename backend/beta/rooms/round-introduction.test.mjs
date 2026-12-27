import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {MatchSQLiteStore} from './persistent-match-sqlite.mjs';
import {PersistentMatchCoordinator} from './persistent-match-coordinator.mjs';
import {persistentMatchHandler} from './persistent-match-http.mjs';
import {RegionCoordinator} from './cloudflare-worker.mjs';
import {CONTRACT} from './match-lifecycle.mjs';
const versions={protocol:'mp-2026-12-10-v26-round-intro',content:'a'.repeat(64),rules:'ranked-1'};
const hash=async value=>Buffer.from(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(JSON.stringify(value)))).toString('hex');
function fixture(t,{durable=false,reverse=false,limits={},afterVerified}={}){
  let now=100000,store,engine,healthy=true;
  const users=reverse?['ugs:Bob','ugs:Alice']:['ugs:Alice','ugs:Bob'];
  const reservation={matchId:'a'.repeat(32),epoch:'epoch-1',users,...versions,seed:42};
  const dir=durable?mkdtempSync(join(tmpdir(),'round-intro-')):null,path=dir?join(dir,'match.sqlite'):':memory:';
  const verifiedInputs=[];
  const providers={
    health:async({reservation:r})=>{if(!healthy)throw Error('health_down');return {...r,contract:CONTRACT,checkedAt:now,auth:true,coordinator:true,transport:true,simulation:true,ledger:true};},
    verifyReservation:async({reservation:r})=>({...r,allocationId:'allocation-'+r.matchId,relayCode:'ABC123',checkedAt:now}),
    loadPreparation:async()=>({schema:1,loadouts:users.map(userId=>({userId,monsterId:'nipo',whelpIds:['w1','w2'],abilityAccess:{unrestricted:false,entries:[]}})),mechanicsVersion:'test-only',catalogueSha256:versions.content,abilitySignature:'verified',clockPolicy:'server-10ms-v1'}),
    sealJournal:async({journal})=>({...journal,clockPolicy:'server-10ms-v1'}),
    verify:async input=>{verifiedInputs.push(structuredClone(input));return {schema:1,matchId:reservation.matchId,epoch:reservation.epoch,inputId:input.inputId,round:input.round,
      blueWins:input.round,redWins:0,roundWinner:'blue',winner:input.round===3?'blue':null,terminal:input.round===3,reason:'test_double',receiptHash:'b'.repeat(64),combatTicks:10,resultTicks:20};}
  };
  const create=()=>new PersistentMatchCoordinator(store,{now:()=>now,versions,providers,limits:{heartbeatMs:20000,reconnectMs:15000,loadMs:30000,observerGapMs:60000,...limits},afterVerified});
  store=new MatchSQLiteStore(path);engine=create();
  for(const userId of users)engine.importCanonicalAccount({userId,trophies:600,earthkens:100,sunkens:200,revision:9,sourceReceipt:'receipt-'+userId.slice(4),source:'verified-canonical-backup'});
  const principal=id=>({id,expiresAt:now+3600000}),state=()=>store.get('matches',reservation.matchId),prep=()=>store.get('preparation',reservation.matchId);
  const ctx=(id,extra={})=>({matchId:reservation.matchId,epoch:reservation.epoch,seq:state().seats.find(s=>s.userId===id).seq+1,...extra});
  const call=(id,action,extra={})=>engine.run(principal(id),action,ctx(id,extra));
  const status=id=>engine.run(principal(id),'status',{matchId:reservation.matchId,epoch:reservation.epoch});
  const start=async()=>{engine.life.reserve(reservation);await engine.prepare(reservation.matchId);for(const id of users)engine.life.transportConnected(reservation.matchId,id,1);
    for(const id of users)await call(id,'ready',versions);for(const id of users)await call(id,'ack',{startToken:state().startToken});};
  const round=async()=>{for(const id of users)await call(id,'journal',{round:prep().round,commands:[]});};
  const ready=id=>call(id,'round-ready',{round:prep().round});
  const pulses=(ids=users)=>engine.transportPulses(ids.map(id=>({id,matchId:reservation.matchId,epoch:reservation.epoch,generation:state().seats.find(s=>s.userId===id).transportGeneration,expiresAt:now+1000,at:now})));
  const at=time=>{assert.ok(time>=now);now=time;};
  const restart=()=>{assert.ok(durable);store.close();store=new MatchSQLiteStore(path);engine=create();};
  const reconnect=async()=>{for(const id of users){const seat=state().seats.find(s=>s.userId===id);engine.life.transportConnected(reservation.matchId,id,seat.transportGeneration+1);await call(id,'reconnect');}};
  t.after(()=>{store.close();if(dir)rmSync(dir,{recursive:true});});
  return {get engine(){return engine;},get store(){return store;},get now(){return now;},users,reservation,providers,verifiedInputs,principal,state,prep,ctx,call,status,start,round,ready,pulses,at,restart,reconnect,health:value=>healthy=value};
}
const snapshot=f=>JSON.stringify(['matches','preparation','commands','journals','accounts','receipts','verification'].map(table=>f.store.entries(table)));
const accounts=f=>f.users.map(id=>f.store.get('accounts',id));
const pending=async f=>{await f.start();await f.round();assert.equal(f.prep().roundOpenedAt,null);};
const completeIntro=async f=>{for(const id of f.users)await f.ready(id);f.at(Math.max(f.now,f.prep().roundOpenedAt));};

for(const reverse of [false,true])test('two early acknowledgements bind reservation order and preserve 40 seconds; reverse='+reverse,async t=>{
  const f=fixture(t,{reverse});await pending(f);const earliest=f.now+2840,before=accounts(f);
  assert.deepEqual(f.prep().roundIntroduction,{epoch:f.reservation.epoch,round:2,earliestAt:earliest,deadlineAt:earliest+30000,acks:[null,null]});
  const first=await f.ready(f.users[1]);assert.equal(first.roundOpenedAt,null);assert.equal(first.lastTiming.opensAt,earliest);
  assert.equal(JSON.stringify(first).includes('roundIntroduction'),false);
  const second=await f.ready(f.users[0]);assert.equal(second.roundOpenedAt,earliest);assert.equal(second.lastTiming.opensAt,earliest);
  await assert.rejects(()=>f.call(f.users[0],'command',{round:2,command:{kind:'buy'}}),/preparation_not_open/);
  f.at(earliest);assert.equal((await f.call(f.users[0],'command',{round:2,command:{kind:'buy'}})).tick,0);
  f.at(earliest+39990);f.pulses();assert.equal((await f.call(f.users[0],'command',{round:2,command:{kind:'buy'}})).tick,3999);
  f.at(earliest+40000);await assert.rejects(()=>f.call(f.users[0],'command',{round:2,command:{kind:'buy'}}),/preparation_commands_closed/);
  assert.deepEqual(accounts(f),before);
});

test('two late acknowledgements open at now with no elapsed preparation ticks',async t=>{
  const f=fixture(t);await pending(f);f.at(f.prep().roundIntroduction.earliestAt+1000);
  await f.ready(f.users[0]);assert.equal(f.prep().roundOpenedAt,null);await f.ready(f.users[1]);
  assert.equal(f.prep().roundOpenedAt,f.now);assert.equal(f.prep().lastTiming.opensAt,f.now);
  assert.equal((await f.call(f.users[1],'command',{round:2,command:{kind:'buy'}})).tick,0);
});

test('status/resume/heartbeat/reconnect/timer never open without both acknowledgements',async t=>{
  const f=fixture(t);await pending(f);await f.ready(f.users[0]);f.at(f.prep().roundIntroduction.earliestAt+1);
  await f.status(f.users[0]);await f.engine.run(f.principal(f.users[1]),'resume',{});
  await f.call(f.users[0],'heartbeat');await f.call(f.users[1],'reconnect');await f.engine.recover();
  assert.equal(f.prep().roundOpenedAt,null);assert.equal(f.prep().roundIntroduction.acks[1],null);
});

test('closed draft is readable at zero ticks and command/journal/winner payloads cannot mutate it',async t=>{
  const f=fixture(t);await pending(f);const draft=await f.engine.run(f.principal(f.users[0]),'draft',{matchId:f.reservation.matchId,epoch:f.reservation.epoch,round:2});
  assert.deepEqual(draft.commands,[]);assert.equal(draft.roundOpenedAt,null);assert.equal(draft.preparationTicks,null);
  const before=snapshot(f);
  await assert.rejects(()=>f.call(f.users[0],'command',{round:2,command:{kind:'buy'}}),/preparation_not_open/);
  await assert.rejects(()=>f.call(f.users[0],'journal',{round:2,commands:[]}),/preparation_not_open/);
  await assert.rejects(()=>f.call(f.users[0],'round-ready',{round:2,winner:f.users[0]}),/invalid_fields/);
  await assert.rejects(()=>f.call(f.users[0],'journal',{round:2,commands:[],winner:f.users[0]}),/invalid_fields/);
  assert.equal(snapshot(f),before);
});

test('exact lost-response retry remains coherent after later sequences without renewing presence or reopening',async t=>{
  const f=fixture(t);await pending(f);const body=f.ctx(f.users[0],{round:2});await f.engine.run(f.principal(f.users[0]),'round-ready',body);
  await f.ready(f.users[1]);f.at(f.now+1);await f.call(f.users[0],'heartbeat');f.at(f.now+9);const before=snapshot(f);
  const reply=await f.engine.run(f.principal(f.users[0]),'round-ready',structuredClone(body));
  assert.equal(reply.roundOpenedAt,f.prep().roundIntroduction.earliestAt);assert.equal(snapshot(f),before);
  await assert.rejects(()=>f.ready(f.users[0]),/round_already_ready/);assert.equal(snapshot(f),before);
});

test('partial ack and duplicate survive SQLite restart; new ack requires explicit recovery',async t=>{
  const f=fixture(t,{durable:true});await pending(f);const body=f.ctx(f.users[0],{round:2});await f.engine.run(f.principal(f.users[0]),'round-ready',body);
  const intro=f.prep().roundIntroduction;f.restart();assert.deepEqual(f.prep().roundIntroduction,intro);assert.equal(f.state().phase,'recovering');
  const before=snapshot(f);const reply=await f.engine.run(f.principal(f.users[0]),'round-ready',body);assert.equal(reply.phase,'recovering');assert.equal(snapshot(f),before);
  await assert.rejects(()=>f.ready(f.users[1]),/active_match_required/);await f.reconnect();await f.ready(f.users[1]);
  const opens=f.prep().roundOpenedAt;f.restart();await f.reconnect();assert.equal(f.prep().roundOpenedAt,opens);
});

test('stale round, epoch, stranger, gaps, missing/extra fields reject before persistent mutations',async t=>{
  const f=fixture(t);await pending(f);const before=snapshot(f),body=f.ctx(f.users[0],{round:2});
  for(const [principal,change,error]of [
    [f.principal(f.users[0]),{round:1},/invalid_round/],[f.principal(f.users[0]),{round:3},/stale_round/],
    [f.principal(f.users[0]),{round:65},/invalid_round/],[f.principal(f.users[0]),{epoch:'stale'},/stale_epoch/],
    [f.principal('ugs:Third'),{},/match_not_found/],[f.principal(f.users[0]),{seq:body.seq-1},/stale_sequence/],
    [f.principal(f.users[0]),{seq:body.seq+1},/sequence_gap/],[f.principal(f.users[0]),{seq:1.5},/stale_sequence/],
    [f.principal(f.users[0]),{seq:undefined},/stale_sequence/],[f.principal(f.users[0]),{round:undefined},/invalid_round/],
    [f.principal(f.users[0]),{at:f.now},/invalid_fields/],[{id:f.users[0],expiresAt:f.now},{},/unauthorized/]
  ]){await assert.rejects(()=>f.engine.run(principal,'round-ready',{...body,...change}),error);assert.equal(snapshot(f),before);}
  await f.ready(f.users[0]);await assert.rejects(()=>f.ready(f.users[0]),/round_already_ready/);
});

test('an old exact acknowledgement cannot affect the next introduction',async t=>{
  const f=fixture(t);await pending(f);const old=f.ctx(f.users[0],{round:2});await f.engine.run(f.principal(f.users[0]),'round-ready',old);await f.ready(f.users[1]);
  f.at(f.prep().roundOpenedAt);await f.round();assert.equal(f.prep().round,3);const before=snapshot(f);
  await assert.rejects(()=>f.engine.run(f.principal(f.users[0]),'round-ready',old),/stale_round/);assert.equal(snapshot(f),before);
});

for(const survivorIndex of [0,1])test('one ack and fresh healthy survivor forfeits once after deadline; seat='+survivorIndex,async t=>{
  const f=fixture(t,{durable:true});await pending(f);const survivor=f.users[survivorIndex];await f.ready(survivor);
  f.at(f.prep().roundIntroduction.deadlineAt);f.pulses();await f.call(survivor,'heartbeat');
  assert.equal(f.state().result.reason,'round_introduction_abandonment');assert.equal(f.state().result.winnerId,survivor);
  assert.equal(f.store.get('accounts',survivor).earthkens,120);const before=accounts(f),receipt=f.state().result;
  await f.engine.recover();f.restart();await f.engine.recover();assert.deepEqual(accounts(f),before);assert.deepEqual(f.state().result,receipt);
});

test('deadline cannot be bypassed by delivering the missing ack after it expired',async t=>{
  const f=fixture(t);await pending(f);await f.ready(f.users[0]);f.at(f.prep().roundIntroduction.deadlineAt);f.pulses();
  await f.ready(f.users[1]);assert.equal(f.prep().roundOpenedAt,null);assert.equal(f.state().result.winnerId,f.users[0]);
});

test('deadline with zero acks and both authenticated present is no_contest',async t=>{
  const f=fixture(t);await pending(f);const before=accounts(f);f.at(f.prep().roundIntroduction.deadlineAt);f.pulses();await f.engine.recover();
  assert.equal(f.state().result.reason,'round_introduction_timeout');assert.equal(f.state().result.winnerId,null);assert.deepEqual(accounts(f),before);
});

test('both absent and zero acks wait full reconnect grace then no_contest',async t=>{
  const f=fixture(t);await pending(f);const before=accounts(f),deadline=f.prep().roundIntroduction.deadlineAt;
  f.at(deadline);await f.engine.recover();assert.equal(f.state().phase,'active');assert.equal(f.prep().roundOpenedAt,null);
  f.at(135000);await f.engine.recover();assert.equal(f.state().result.winnerId,null);assert.deepEqual(accounts(f),before);
});

test('ordinary absence cannot grant a win to a present seat that never acknowledged',async t=>{
  const f=fixture(t);await pending(f);const before=accounts(f);f.engine.life.transportLost(f.reservation.matchId,f.users[0],1);
  f.at(115000);await f.call(f.users[1],'heartbeat');assert.equal(f.state().phase,'active');
  f.at(f.prep().roundIntroduction.deadlineAt);await f.call(f.users[1],'heartbeat');assert.equal(f.state().result.winnerId,null);assert.deepEqual(accounts(f),before);
});

test('single ack by an absent seat cannot award its unacknowledged rival',async t=>{
  const f=fixture(t);await pending(f);await f.ready(f.users[0]);f.engine.life.transportLost(f.reservation.matchId,f.users[0],1);
  f.at(f.prep().roundIntroduction.deadlineAt);await f.call(f.users[1],'heartbeat');assert.equal(f.state().result.winnerId,null);
});

test('pending intro respects transport grace after deadline and requires survivor proof after full expiry',async t=>{
  const f=fixture(t);await pending(f);await f.ready(f.users[0]);const deadline=f.prep().roundIntroduction.deadlineAt;
  f.at(deadline-1000);f.pulses();f.engine.life.transportLost(f.reservation.matchId,f.users[1],1);
  f.at(deadline);await f.call(f.users[0],'heartbeat');assert.equal(f.state().phase,'active');
  f.at(deadline+14000);await f.status(f.users[0]);assert.equal(f.state().phase,'active');
  await f.call(f.users[0],'heartbeat');assert.equal(f.state().result.winnerId,f.users[0]);
});

test('health failure enters existing recovery and eventually no_contest without rewards',async t=>{
  const f=fixture(t);await pending(f);await f.ready(f.users[0]);const before=accounts(f);f.health(false);
  f.at(f.prep().roundIntroduction.deadlineAt);f.pulses();await f.engine.recover();assert.equal(f.state().phase,'recovering');
  f.at(f.now+30000);await f.engine.recover();assert.equal(f.state().result.reason,'server_interruption');assert.equal(f.state().result.winnerId,null);assert.deepEqual(accounts(f),before);
});

test('observer gap invalidates absence and recovery precedes intro expiry',async t=>{
  const f=fixture(t,{limits:{observerGapMs:10000}});await pending(f);await f.ready(f.users[0]);const before=accounts(f);
  f.at(f.prep().roundIntroduction.deadlineAt);f.pulses();await f.engine.recover();assert.equal(f.state().phase,'recovering');assert.equal(f.state().result,null);
  f.at(f.now+30000);await f.engine.recover();assert.equal(f.state().result.winnerId,null);assert.deepEqual(accounts(f),before);
});

test('server rejects new ready while transport is disconnected or health refresh fails',async t=>{
  const f=fixture(t);await pending(f);f.engine.life.transportLost(f.reservation.matchId,f.users[0],1);const before=snapshot(f);
  await assert.rejects(()=>f.ready(f.users[0]),/authenticated_transport_required/);assert.equal(snapshot(f),before);
  f.engine.life.transportConnected(f.reservation.matchId,f.users[0],2);f.at(130000);f.health(false);
  await assert.rejects(()=>f.ready(f.users[0]),/health_down/);assert.equal(f.prep().roundIntroduction.acks[0],null);
});

test('round 1 and historical state without a new record keep prior timing semantics',async t=>{
  const f=fixture(t);await f.start();assert.equal(f.prep().round,1);assert.equal(f.prep().roundOpenedAt,100000);assert.equal(f.prep().roundIntroduction,undefined);
  await f.round();const prep=f.prep();delete prep.roundIntroduction;prep.roundOpenedAt=123456;f.store.set('preparation',f.reservation.matchId,prep);
  await f.status(f.users[0]);await f.engine.recover();assert.equal(f.prep().roundOpenedAt,123456);assert.equal(f.prep().roundIntroduction,undefined);
  prep.roundOpenedAt=null;f.store.set('preparation',f.reservation.matchId,prep);await f.status(f.users[0]);assert.equal(f.prep().roundOpenedAt,f.now);
});

test('terminal has no introduction, retains presentation visibility, hashes and existing rewards',async t=>{
  const f=fixture(t);await f.start();const reservation=structuredClone(f.state().reservation),input=structuredClone(f.prep().input);
  for(let i=0;i<3;i++){if(i)await completeIntro(f);await f.round();}
  assert.equal(f.prep().roundIntroduction,undefined);assert.equal(f.state().result.reason,'completed');assert.equal(f.state().resultVisibleAt,f.now+300);
  assert.deepEqual(f.state().reservation,reservation);assert.deepEqual(f.prep().input,input);
  for(const verified of f.verifiedInputs){const {inputId,...binding}=verified;assert.equal(await hash(binding),inputId);assert.equal(JSON.stringify(verified).includes('roundIntroduction'),false);}
  assert.deepEqual(accounts(f),[{trophies:630,earthkens:120,sunkens:220,revision:10},{trophies:590,earthkens:100,sunkens:200,revision:10}]);
});

test('unapplied nonterminal proof recovers exactly one private introduction',async t=>{
  let crash=true;const f=fixture(t,{durable:true,afterVerified:()=>{if(crash)throw Error('injected_loss');}});await f.start();
  await assert.rejects(()=>f.round(),/injected_loss/);assert.equal(f.store.get('verification',f.reservation.matchId).applied,false);
  crash=false;f.restart();assert.equal(f.prep().round,2);const intro=f.prep().roundIntroduction;await f.engine.recover();assert.deepEqual(f.prep().roundIntroduction,intro);assert.equal(f.verifiedInputs.length,1);
});

test('concurrent exact retries and opposite seats persist one opening without lost acknowledgements',async t=>{
  const f=fixture(t);await pending(f);const body=f.ctx(f.users[0],{round:2});
  const results=await Promise.all([f.engine.run(f.principal(f.users[0]),'round-ready',body),f.engine.run(f.principal(f.users[0]),'round-ready',structuredClone(body)),f.ready(f.users[1])]);
  assert.equal(results.length,3);assert.deepEqual(f.prep().roundIntroduction.acks.map(a=>a.seq),[body.seq,body.seq]);
  assert.equal(f.prep().roundOpenedAt,f.prep().roundIntroduction.earliestAt);assert.equal(f.state().seats[0].seq,body.seq);
});

test('failed ack persistence rolls back both the sequence and opening before exact retry',async t=>{
  const f=fixture(t);await pending(f);await f.ready(f.users[0]);const body=f.ctx(f.users[1],{round:2}),before=snapshot(f),set=f.store.set.bind(f.store);
  f.store.set=(table,id,value)=>{if(table==='preparation'&&value.roundOpenedAt!==null)throw Error('injected_write_failure');return set(table,id,value);};
  await assert.rejects(()=>f.engine.run(f.principal(f.users[1]),'round-ready',body),/injected_write_failure/);assert.equal(snapshot(f),before);
  f.store.set=set;await f.engine.run(f.principal(f.users[1]),'round-ready',body);assert.equal(f.prep().roundOpenedAt,f.prep().roundIntroduction.earliestAt);
});

test('expired identity cannot supply survivor proof after deadline',async t=>{
  const f=fixture(t);await pending(f);await f.ready(f.users[0]);f.at(f.prep().roundIntroduction.deadlineAt);const before=snapshot(f);
  await assert.rejects(()=>f.engine.run({id:f.users[0],expiresAt:f.now},'heartbeat',f.ctx(f.users[0])),/unauthorized/);assert.equal(snapshot(f),before);assert.equal(f.state().result,null);
});

test('SQL cost is bounded and an exact retry writes no rows or budget',async t=>{
  const f=fixture(t);await pending(f);const body=f.ctx(f.users[0],{round:2}),driver=f.store.driver;
  let statements=0,rowsRead=0,transactions=0;
  const rows=driver.rows.bind(driver),exec=driver.exec.bind(driver),atomic=driver.atomic.bind(driver);
  driver.rows=(...args)=>{statements++;const result=rows(...args);rowsRead+=result.length;return result;};
  driver.exec=(...args)=>{statements++;return exec(...args);};driver.atomic=fn=>{transactions++;return atomic(fn);};
  const measure=async action=>{statements=rowsRead=transactions=0;const before=f.store.db.prepare('SELECT total_changes() AS n').get().n,start=performance.now();await action();return {statements,rowsRead,rowsWritten:f.store.db.prepare('SELECT total_changes() AS n').get().n-before,transactions,ms:+(performance.now()-start).toFixed(3)};};
  const first=await measure(()=>f.engine.run(f.principal(f.users[0]),'round-ready',body));
  const second=await measure(()=>f.ready(f.users[1]));const duplicate=await measure(()=>f.engine.run(f.principal(f.users[0]),'round-ready',body));
  assert.equal(duplicate.rowsWritten,0);assert.equal(duplicate.transactions,0);
  const bytes=Buffer.byteLength(JSON.stringify(f.prep().roundIntroduction));assert.ok(bytes<1024);
  console.log('ROUND_INTRO_COST '+JSON.stringify({first,second,duplicate,privateRecordBytes:bytes,stateBytes:f.store.usage().bytes,stateRows:f.store.usage().rows}));
});

function transport(f,attachments){
  const sockets=attachments.map(a=>({attachment:a,sent:[],deserializeAttachment(){return this.attachment;},send(value){this.sent.push(JSON.parse(value));},close(){}}));
  const region=Object.create(RegionCoordinator.prototype);region.engine=f.engine;region.store=f.store;region.ctx={getWebSockets:()=>sockets};region.armAlarm=async()=>{};
  return {region,sockets};
}
const attachment=(f,id,extra={})=>({...f.principal(id),matchId:f.reservation.matchId,epoch:f.reservation.epoch,generation:1,...extra});

test('HTTP/WSS share sequence and both status views without unsolicited frames',async t=>{
  const f=fixture(t);await pending(f);
  const {region,sockets}=transport(f,[...f.users.map(id=>attachment(f,id)),attachment(f,'ugs:Third'),attachment(f,f.users[0],{expiresAt:f.now}),attachment(f,f.users[0],{generation:0}),attachment(f,f.users[0],{epoch:'stale'})]);
  const handler=persistentMatchHandler({coordinator:f.engine,verify:async()=>f.principal(f.users[0])});
  const response=await handler(new Request('https://fixture.invalid/v2/match/round-ready',{method:'POST',headers:{Authorization:'Bearer fixture','Content-Type':'application/json'},body:JSON.stringify(f.ctx(f.users[0],{round:2}))}));
  assert.equal(response.status,200);assert.equal((await response.json()).roundOpenedAt,null);
  for(const socket of sockets)assert.equal(socket.sent.length,0);
  await region.webSocketMessage(sockets[1],JSON.stringify({action:'round-ready',body:f.ctx(f.users[1],{round:2})}));
  assert.equal(sockets[0].sent.length,0);assert.equal(sockets[1].sent.length,1);
  for(let i=0;i<2;i++){
    const count=sockets[i].sent.length;
    await region.webSocketMessage(sockets[i],JSON.stringify({action:'status',body:{matchId:f.reservation.matchId,epoch:f.reservation.epoch}}));
    const reply=sockets[i].sent.at(-1);assert.equal(sockets[i].sent.length,count+1);assert.equal(reply.ok,true);assert.equal(reply.result.localSeat,i);assert.equal(reply.result.roundOpenedAt,f.prep().roundIntroduction.earliestAt);assert.equal(JSON.stringify(reply).includes('roundIntroduction'),false);
  }
  for(const socket of sockets.slice(2))assert.equal(socket.sent.length,0);
});

test('HTTP round-ready rejects unauthenticated, extra winner, stale and malformed requests',async t=>{
  const f=fixture(t);await pending(f);const before=snapshot(f),handler=persistentMatchHandler({coordinator:f.engine,verify:async()=>f.principal(f.users[0])});
  const post=(body,headers={Authorization:'Bearer fixture'})=>handler(new Request('https://fixture.invalid/v2/match/round-ready',{method:'POST',headers:{...headers,'Content-Type':'application/json'},body:JSON.stringify(body)}));
  assert.equal((await post(f.ctx(f.users[0],{round:2}),{})).status,401);
  assert.equal((await post(f.ctx(f.users[0],{round:2,winner:'blue'}))).status,400);
  assert.equal((await post(f.ctx(f.users[0],{round:3}))).status,409);
  assert.equal(snapshot(f),before);
});

test('WSS rejects retired generation and extra fields without acknowledgement or sequence',async t=>{
  const f=fixture(t);await pending(f);const {region,sockets}=transport(f,[attachment(f,f.users[0],{generation:0}),attachment(f,f.users[1])]);const before=snapshot(f);
  await region.webSocketMessage(sockets[0],JSON.stringify({action:'round-ready',body:f.ctx(f.users[0],{round:2})}));assert.equal(sockets[0].sent.at(-1).error,'retired_transport');
  await region.webSocketMessage(sockets[1],JSON.stringify({action:'round-ready',body:f.ctx(f.users[1],{round:2,winner:'red'})}));assert.equal(sockets[1].sent.at(-1).error,'invalid_fields');assert.equal(snapshot(f),before);
});

test('alarm sends no unsolicited frame; both status views read timeout with own awards',async t=>{
  const f=fixture(t);await pending(f);await f.ready(f.users[0]);f.at(f.prep().roundIntroduction.deadlineAt);f.pulses();
  const {region,sockets}=transport(f,f.users.map(id=>attachment(f,id)));region.ctx.getWebSocketAutoResponseTimestamp=()=>null;
  await region.alarm();for(let i=0;i<2;i++){
    assert.equal(sockets[i].sent.length,0);
    await region.webSocketMessage(sockets[i],JSON.stringify({action:'status',body:{matchId:f.reservation.matchId,epoch:f.reservation.epoch}}));
    const view=sockets[i].sent.at(-1).result;assert.equal(view.phase,'finished');assert.deepEqual(view.result.awards.map(a=>a.userId),[f.users[i]]);
  }
});
