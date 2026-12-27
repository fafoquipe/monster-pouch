import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtemp,rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { startServer,testAuthenticator } from './server.mjs';
import { RoomClient } from './client.mjs';
import { Coordinator } from './fixture-protocol.mjs';
import worker,{DurableSQLiteStore,RegionCoordinator} from './cloudflare-worker.mjs';

async function fixture(t,profiles=[1000,1040,1060],options={}) {
  let time=1_000_000;
  const tokens=new Map(profiles.map((trophies,i)=>[`token-${i}`,{id:`player-${i}`,trophies}]));
  const directory=await mkdtemp(join(tmpdir(),'sal-01-'));
  const config={path:join(directory,'rooms.sqlite'),verify:testAuthenticator(tokens),options:{now:()=>time,...options},tickMs:60_000};
  let server=await startServer(config);
  const clients=profiles.map((_,i)=>new RoomClient(server.url,`token-${i}`));
  t.after(async()=>{await server.close();await rm(directory,{recursive:true,force:true});});
  await Promise.all(clients.map(c=>c.activate(`activation-${c.token}`)));
  return {clients,get server(){return server;},advance(ms){time+=ms;server.coordinator.tick();},async restart(){await server.close();server=await startServer(config);for(const c of clients)c.url=server.url;}};
}
async function pair(f) {const [a,b]=f.clients;await Promise.all([a.queue(),b.queue()]);return Promise.all([a.status(),b.status()]);}
async function active(f) {const states=await pair(f);await Promise.all(f.clients.slice(0,2).map((c,i)=>c.ready(states[i])));return Promise.all(f.clients.slice(0,2).map(c=>c.status()));}

test('two real HTTP clients reserve once and require BOTH ready before activation',async t=>{
  const f=await fixture(t);const [a,b]=f.clients;const states=await pair(f);
  assert.equal(states[0].room.id,states[1].room.id);assert.equal(states[0].state,'preparing');
  assert.equal((await a.ready(states[0],'ready-a')).state,'preparing');
  assert.equal((await b.ready(states[1],'ready-b')).state,'active');
  assert.equal((await a.status()).state,'active');assert.equal(f.server.store.inspect().metrics.reservations,1);
});
test('three simultaneous HTTP searches produce one atomic pair and one waiter',async t=>{
  const f=await fixture(t);await Promise.all(f.clients.map(c=>c.queue()));
  const states=await Promise.all(f.clients.map(c=>c.status()));
  assert.equal(states.filter(s=>s.state==='preparing').length,2);assert.equal(states.filter(s=>s.state==='waiting').length,1);
  assert.equal(Object.keys(f.server.store.inspect().rooms).length,1);
});
test('double click, concurrent activation and idempotency payload conflict are fenced',async t=>{
  const f=await fixture(t);const [a]=f.clients;
  const before=await a.status();assert.equal((await a.activate(`activation-${a.token}`)).activationId,before.activationId);
  assert.equal((await a.activate('second-device')).activationId,before.activationId);
  const results=await Promise.all([a.queue({},'same-operation'),a.queue({},'same-operation')]);assert.deepEqual(results[0],results[1]);
  assert.equal(Object.keys(f.server.store.inspect().tickets).length,1);
  await assert.rejects(a.queue({latencyMs:31},'same-operation'),/idempotency_conflict/);
  await assert.rejects(a.queue({},'another-click'),/already_queued_or_reserved/);
});
test('simultaneous different-device activations for one account allow exactly one session',async t=>{
  const f=await fixture(t);const [a]=f.clients;await a.call('leave');
  const another=new RoomClient(f.server.url,a.token);
  const results=await Promise.allSettled([a.activate('device-a'),another.activate('device-b')]);
  assert.ok(results.some(r=>r.status==='fulfilled'));assert.ok(results.every(r=>r.status==='fulfilled'||['session_exists','stale_challenge'].includes(r.reason.message)));assert.equal(new Set(results.filter(r=>r.status==='fulfilled').map(r=>r.value.activationId)).size,1);
  assert.equal(Object.values(f.server.store.inspect().sessions).filter(s=>s.userId==='player-0').length,1);
});
test('successful terminal leave is idempotent and cannot invalidate a new activation',async t=>{
  const f=await fixture(t);const [a]=f.clients;const old=a.activationId;
  assert.deepEqual(await a.call('leave',{},'terminal-leave'),{state:'left'});
  assert.deepEqual(await a.call('leave',{},'terminal-leave'),{state:'left'});
  const fresh=await a.activate('new-device');
  assert.deepEqual(await a.request('leave',{activationId:old,requestId:'terminal-leave',seq:a.commands.get('terminal-leave').seq}),{state:'left'});
  assert.equal((await a.status()).activationId,fresh.activationId);
});
test('range and latency expand between existing waiters, without a new entrant',async t=>{
  const f=await fixture(t,[1000,1250]);await Promise.all(f.clients.map(c=>c.queue({latencyMs:150})));
  assert.equal((await f.clients[0].status()).state,'waiting');f.advance(5000);assert.equal((await f.clients[0].status()).state,'waiting');
  f.advance(5000);const states=await Promise.all(f.clients.map(c=>c.status()));assert.equal(states[0].state,'preparing');assert.equal(states[0].room.id,states[1].room.id);
});
test('expansion respects BOTH player waits and maximum range/latency',async t=>{
  const f=await fixture(t,[1000,1300,5000]);const [a,b,c]=f.clients;
  await a.queue();f.advance(10_000);await b.queue();assert.equal((await a.status()).state,'waiting');
  f.advance(10_000);assert.equal((await a.status()).state,'preparing');
  await assert.rejects(c.queue({latencyMs:201}),/invalid_latency/);await c.queue();f.advance(20_000);assert.equal((await c.status()).state,'waiting');
});
test('all compatibility fields and authority override are rejected; trophies come from auth',async t=>{
  const f=await fixture(t);const [a]=f.clients;
  for(const key of ['region','mode','protocol','content','rules']) await assert.rejects(a.queue({[key]:'foreign'}),new RegExp(`unsupported_${key}`));
  await assert.rejects(a.queue({trophies:0}),/invalid_fields/);await assert.rejects(a.queue({userId:'player-1'}),/invalid_fields/);
  const state=await a.queue();assert.equal(f.server.store.inspect().tickets[state.ticketId].trophies,1000);
});
test('persisted waiters from another content generation never pair after coordinator update',async t=>{
  const f=await fixture(t);const [a,b]=f.clients;await a.queue();
  f.server.coordinator.c.content='beta-2';await b.queue({content:'beta-2'});
  f.advance(20_000);assert.equal((await a.status()).state,'waiting');assert.equal((await b.status()).state,'waiting');
  assert.equal(f.server.store.inspect().metrics.reservations,0);
});
test('cancel before reservation, stale ticket, queue replay and late reservation cancel',async t=>{
  const f=await fixture(t);const [a,b]=f.clients;
  const old=await a.queue({},'queue-old');await a.call('cancel',{ticketId:old.ticketId},'cancel-old');
  const current=await a.queue({},'queue-new');assert.notEqual(current.ticketId,old.ticketId);
  await assert.rejects(a.call('cancel',{ticketId:old.ticketId}),/stale_ticket/);
  assert.equal((await a.queue({},'queue-old')).ticketId,old.ticketId);assert.equal((await a.status()).ticketId,current.ticketId);
  await b.queue();await assert.rejects(a.call('cancel',{ticketId:current.ticketId}),/stale_reservation/);
  const reserved=await a.status();await a.call('cancel',{ticketId:reserved.ticketId,roomId:reserved.room.id});assert.equal((await b.status()).state,'waiting');
});
test('broken prepare rotates peer ticket, preserves age and rejects old ready/cancel',async t=>{
  const f=await fixture(t);const [a,b,c]=f.clients;const [sa,sb]=await pair(f);
  await a.call('cancel',{ticketId:sa.ticketId,roomId:sa.room.id});const waiting=await b.status();assert.notEqual(waiting.ticketId,sb.ticketId);
  assert.equal(f.server.store.inspect().tickets[waiting.ticketId].queuedAt,1_000_000);
  await c.queue();await assert.rejects(b.ready(sb),/stale_reservation/);
  await assert.rejects(b.call('cancel',{ticketId:sb.ticketId,roomId:sb.room.id}),/stale_ticket/);
  assert.equal((await b.status()).state,'preparing');
});
test('prepare timeout releases reservation and ready peer can re-match',async t=>{
  const f=await fixture(t);const [a,b,c]=f.clients;const states=await pair(f);await a.ready(states[0]);
  f.advance(10_001);assert.equal((await a.status()).state,'waiting');assert.equal((await b.status()).state,'idle');
  await assert.rejects(b.ready(states[1]),/stale_reservation/);await c.queue();assert.equal((await a.status()).state,'preparing');
});
test('active room cannot be cancelled by a delayed search request; explicit leave closes it',async t=>{
  const f=await fixture(t);const [a,b]=f.clients;const states=await active(f);
  await assert.rejects(a.call('cancel',{ticketId:states[0].ticketId,roomId:states[0].room.id}),/room_already_active/);
  await a.call('leave');assert.equal((await b.status()).state,'idle');await assert.rejects(a.status(),/stale_activation/);
});
test('disconnect reconnects inside grace; after grace old room cannot revive',async t=>{
  const f=await fixture(t);const [a,b]=f.clients;const states=await active(f);
  await a.call('disconnect');f.advance(14_000);await b.call('heartbeat');await a.call('heartbeat');assert.equal((await a.status()).room.id,states[0].room.id);
  await a.call('disconnect');f.advance(15_001);assert.equal((await b.status()).state,'idle');
  assert.equal((await a.call('heartbeat')).room,null);await assert.rejects(a.ready(states[0]),/stale_reservation/);
});
test('silent abandonment closes active room after heartbeat+grace',async t=>{
  const f=await fixture(t);await active(f);f.advance(25_001);
  assert.ok((await Promise.all(f.clients.slice(0,2).map(c=>c.status()))).every(s=>s.state==='idle'));
});
test('expired activation is retired, late commands cannot mutate a new activation',async t=>{
  const f=await fixture(t);const [a]=f.clients;const old=await a.queue();f.advance(60_001);
  await assert.rejects(a.activate(`activation-${a.token}`),/retired_activation/);
  const fresh=await a.activate('new-activation');assert.notEqual(fresh.activationId,old.activationId);
  await assert.rejects(a.request('cancel',{activationId:old.activationId,requestId:'late-cancel',ticketId:old.ticketId}),/stale_activation/);
  assert.equal((await a.status()).state,'idle');
});
test('SQLite restart retains reservations, idempotency and active recovery deadlines',async t=>{
  const f=await fixture(t);const [a,b]=f.clients;const states=await pair(f);await a.ready(states[0],'ready-a');
  await f.restart();assert.equal((await a.status()).room.id,states[0].room.id);
  assert.equal((await a.ready(states[0],'ready-a')).state,'preparing');await b.ready(states[1]);
  await a.call('disconnect');await f.restart();f.advance(15_001);assert.equal((await b.status()).state,'idle');
  assert.equal(f.server.store.inspect().metrics.reservations,1);
});
test('access controls: missing auth, foreign activation, malformed payload and public test-auth bind',async t=>{
  const f=await fixture(t);const [a,b]=f.clients;
  await assert.rejects(new RoomClient(f.server.url,'bad-token').activate(),e=>e.status===401);
  await assert.rejects(b.request('status',{activationId:a.activationId}),/stale_activation/);
  await assert.rejects(a.request('activate',{requestId:'spoof',userId:'player-1',trophies:99999}),/invalid_fields/);
  await assert.rejects(a.request('admin',{}),e=>e.status===404);
  const malformed=await fetch(`${f.server.url}/v1/activate`,{method:'POST',headers:{Authorization:'Bearer token-0','Content-Type':'application/json'},body:'{'});assert.equal(malformed.status,400);
  const huge=await fetch(`${f.server.url}/v1/activate`,{method:'POST',headers:{Authorization:'Bearer token-0','Content-Type':'application/json'},body:JSON.stringify({requestId:'a'.repeat(5000)})});assert.equal(huge.status,413);
  await assert.rejects(startServer({host:'0.0.0.0',verify:testAuthenticator(new Map())}),/loopback_only/);
  await assert.rejects(startServer({}),/authenticated_verifier_required/);
  await assert.rejects(testAuthenticator(new Map())({headers:{}},'192.0.2.1'),/test_auth_loopback_only/);
});
test('transaction failure rolls back partial mutation and SQLite restart remains consistent',async t=>{
  const f=await fixture(t);const before=f.server.store.inspect();
  assert.throws(()=>f.server.store.transaction(s=>{s.sessions={};throw new Error('injected-write-failure');}),/injected-write-failure/);
  assert.deepEqual(f.server.store.inspect(),before);await f.restart();assert.deepEqual(f.server.store.inspect(),before);
});
test('Durable SQLite adapter executes real SQLite transactions; edge router fixes authority',async()=>{
  const db=new DatabaseSync(':memory:');let alarm=null;
  const storage={sql:{exec(query,...args){const statement=db.prepare(query);return statement.columns().length?statement.all(...args):(statement.run(...args),[]);}},transactionSync(fn){db.exec('BEGIN IMMEDIATE');try{const r=fn();db.exec('COMMIT');return r;}catch(e){db.exec('ROLLBACK');throw e;}},async getAlarm(){return alarm;},async setAlarm(value){alarm=value;}};
  try {
    const store=new DurableSQLiteStore(storage),coordinator=new Coordinator(store);const user={id:'real-service-user',trophies:1500};
    const session=coordinator.run(user,'activate',{requestId:'do-activation'});assert.equal(coordinator.run(user,'status',{activationId:session.activationId}).state,'idle');
    const object=new RegionCoordinator({storage,getWebSockets:()=>[]},{});const denied=await object.fetch(new Request('https://example/v1/activate',{method:'POST'}));assert.equal(denied.status,503);
    object.env.AUTH_SERVICE={fetch:async()=>Response.json({id:'service-user-2',trophies:1800})};
    const challenge=await (await object.fetch(new Request('https://example/v1/challenge',{method:'POST',headers:{'Content-Type':'application/json',Authorization:'Bearer real-token-placeholder'},body:'{}'}))).json();
    const accepted=await object.fetch(new Request('https://example/v1/activate',{method:'POST',headers:{'Content-Type':'application/json',Authorization:'Bearer real-token-placeholder'},body:JSON.stringify({requestId:'verified',nonce:challenge.nonce})}));assert.equal(accepted.status,503);assert.equal(alarm,null);
    let authority;await worker.fetch(new Request('https://example/v1/status'),{ROOMS:{idFromName(name){authority=name;return name;},get(){return {fetch:async()=>new Response('forwarded')};}}});assert.equal(authority,'beta-fixed-v1');
  } finally {db.close();}
});
