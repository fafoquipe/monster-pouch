import test from 'node:test';
import assert from 'node:assert/strict';
import { pathToFileURL } from 'node:url';
import { DatabaseSync } from 'node:sqlite';
import http from 'node:http';
import {mkdtemp,rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
const source=process.env.ROOM_TEST_BASE ? pathToFileURL(process.env.ROOM_TEST_BASE.replace(/\\/g,'/')+'/') : new URL('./',import.meta.url);
const {Coordinator}=await import('./fixture-protocol.mjs');
const {SQLiteStore}=await import(new URL('sqlite.mjs',source));
const {RegionCoordinator,DurableSQLiteStore}=await import(new URL('cloudflare-worker.mjs',source));
const {startServer,testAuthenticator}=await import(new URL('server.mjs',source));
const {boundedText,RequestLimiter}=await import('./http-guards.mjs');
const queue={region:'beta-fixed',mode:'casual',protocol:'1',content:'beta-1',rules:'casual-1',latencyMs:30};
function fixture(t,options={}) {
  const store=new SQLiteStore();t.after(()=>store.close());let time=100_000;
  const coordinator=new Coordinator(store,{now:()=>time,...options});
  const users=(options.names??['alice','bob','charlie']).map(id=>({id,trophies:1000}));
  const sessions=users.map(user=>coordinator.run(user,'activate',{requestId:'activation'}));
  const call=(i,action,fields={},requestId=crypto.randomUUID())=>coordinator.run(users[i],action,{activationId:sessions[i].activationId,...(action==='status'?{}:{requestId}),...fields});
  return {store,coordinator,users,sessions,call,advance(ms){time+=ms;coordinator.tick();}};
}
test('canonical IDs matching object properties reserve and need both actual ready',t=>{
  const f=fixture(t,{names:['__proto__','constructor','toString']});f.call(0,'queue',queue);f.call(1,'queue',queue);
  const a=f.call(0,'status'),b=f.call(1,'status');
  assert.equal(a.room.id,b.room.id);assert.deepEqual(a.room.ready,{});
  assert.equal(f.call(0,'ready',{ticketId:a.ticketId,roomId:a.room.id}).state,'preparing');
  assert.equal(f.call(1,'ready',{ticketId:b.ticketId,roomId:b.room.id}).state,'active');
  f.call(2,'queue',queue);assert.equal(f.call(2,'status').state,'waiting');
  f.call(0,'disconnect');f.advance(14_000);f.call(1,'heartbeat');f.call(0,'heartbeat');
  assert.equal(f.call(0,'status').room.id,a.room.id);
});
test('repeated disconnect cannot extend an existing reconnection deadline',t=>{
  const f=fixture(t);f.call(0,'queue',queue);f.call(1,'queue',queue);
  for(const i of [0,1]) {const s=f.call(i,'status');f.call(i,'ready',{ticketId:s.ticketId,roomId:s.room.id});}
  f.call(0,'disconnect');f.advance(10_000);f.call(0,'disconnect');f.call(1,'heartbeat');f.advance(5001);
  assert.equal(f.call(1,'status').room,null);
});
test('capacity rejects new sessions but retains reconnect, replay and exit',t=>{
  const f=fixture(t,{maxSessions:3});const fourth={id:'fourth',trophies:1000};
  assert.throws(()=>f.coordinator.run(fourth,'activate',{requestId:'new'}),e=>e.status===503&&e.code==='capacity_reached');
  assert.equal(f.coordinator.run(f.users[0],'activate',{requestId:'activation'}).activationId,f.sessions[0].activationId);
  f.call(0,'heartbeat');f.call(0,'leave');assert.equal(f.coordinator.run(fourth,'activate',{requestId:'new'}).state,'idle');
});
test('all JSON primitives and fabricated rewards are rejected without mutations',t=>{
  const f=fixture(t);const before=f.store.inspect();
  for(const body of [null,[],1,true,'x']) assert.throws(()=>f.coordinator.run(f.users[0],'activate',body),e=>e.status===400);
  for(const action of ['result','reward','finish','admin']) assert.throws(()=>f.call(0,action,{winner:'__proto__',coins:99999}),e=>e.status===404);
  assert.deepEqual(f.store.inspect(),before);
});
test('idle status/ticks do not issue SQLite UPDATEs',t=>{
  const f=fixture(t);const changes=()=>f.store.db.prepare('SELECT total_changes() AS n').get().n;
  const before=changes();for(let i=0;i<10;i++) {f.call(0,'status');f.coordinator.tick();}
  assert.equal(changes(),before);
});
test('local and Durable SQLite snapshot limits reject growth atomically and permit cleanup',()=>{
  for(const backend of ['local','durable']) {
    const db=backend==='durable'?new DatabaseSync(':memory:'):null;
    const storage=db?{sql:{exec(q,...args){const statement=db.prepare(q);return statement.columns().length?statement.all(...args):(statement.run(...args),[]);}},transactionSync(fn){db.exec('BEGIN');try{const r=fn();db.exec('COMMIT');return r;}catch(e){db.exec('ROLLBACK');throw e;}}}:null;
    const store=db?new DurableSQLiteStore(storage,{maxStateBytes:4096}):new SQLiteStore(':memory:',{maxStateBytes:4096});
    const inspect=()=>store.transaction(s=>structuredClone(s));let now=100_000;
    const coordinator=new Coordinator(store,{now:()=>now}),user={id:'bounded',trophies:1000};
    try {
      const activation=coordinator.run(user,'activate',{requestId:'one'});let blocked=false;
      for(let i=0;i<100;i++) {
        const before=inspect();
        try {coordinator.run(user,'heartbeat',{activationId:activation.activationId,requestId:'heartbeat-'+i});}
        catch(error){assert.equal(error.code,'state_capacity_reached');assert.equal(error.status,503);assert.deepEqual(inspect(),before);blocked=true;break;}
      }
      assert.equal(blocked,true,backend);assert.ok(Buffer.byteLength(JSON.stringify(inspect()))<=4096);
      assert.equal(coordinator.run(user,'status',{activationId:activation.activationId}).state,'idle');
      now+=60_001;coordinator.tick();assert.equal(Object.keys(inspect().sessions).length,0);
      assert.throws(()=>coordinator.run(user,'activate',{requestId:'one'}),e=>e.code==='retired_activation');
    } finally {if(db)db.close();else store.close();}
  }
});
test('SQLite export restores a separate coordinator with room and replay fencing intact',async t=>{
  const f=fixture(t);f.call(0,'queue',queue);f.call(1,'queue',queue);
  const a=f.call(0,'status'),b=f.call(1,'status');
  f.call(0,'ready',{ticketId:a.ticketId,roomId:a.room.id},'ready-export');
  f.call(1,'ready',{ticketId:b.ticketId,roomId:b.room.id});
  const dir=await mkdtemp(join(tmpdir(),'eronya-export-')),backup=join(dir,'export.sqlite');
  t.after(()=>rm(dir,{recursive:true,force:true}));
  f.store.db.prepare('VACUUM INTO ?').run(backup);
  const restored=new SQLiteStore(backup);
  try {
    assert.deepEqual(restored.inspect(),f.store.inspect());
    const coordinator=new Coordinator(restored,{now:()=>100_000});
    const replay=coordinator.run(f.users[0],'ready',{activationId:f.sessions[0].activationId,requestId:'ready-export',ticketId:a.ticketId,roomId:a.room.id});
    assert.equal(replay.state,'preparing');
    assert.equal(coordinator.run(f.users[0],'status',{activationId:f.sessions[0].activationId}).state,'active');
    f.call(1,'leave');assert.equal(coordinator.run(f.users[0],'status',{activationId:f.sessions[0].activationId}).room.id,a.room.id);
  } finally {restored.close();}
});
test('stream size limit cancels before consuming arbitrary trailing chunks',async()=>{
  let pulls=0,cancelled=false;
  const stream=new ReadableStream({pull(controller){pulls++;controller.enqueue(new Uint8Array(4097));},cancel(){cancelled=true;}},{highWaterMark:0});
  await assert.rejects(boundedText(stream,4096),e=>e.status===413);assert.equal(pulls,1);assert.equal(cancelled,true);
  assert.equal(await boundedText(new Response('é').body,2),'é');
});
test('request limiter is bounded, isolates accounts and recovers after window',()=>{
  let now=0;const limiter=new RequestLimiter({now:()=>now,limit:2,maxKeys:2,windowMs:100});
  limiter.take('alice');limiter.take('alice');assert.throws(()=>limiter.take('alice'),e=>e.status===429);
  limiter.take('bob');assert.throws(()=>limiter.take('charlie'),e=>e.code==='rate_limit_capacity');
  now=100;limiter.take('charlie');assert.equal(limiter.entries.size,1);
});
test('local HTTP preserves split UTF-8 idempotency keys and rejects invalid bytes',async t=>{
  const server=await startServer({verify:testAuthenticator(new Map([['token',{id:'utf8-user',trophies:1000}]]))});t.after(()=>server.close());
  const send=chunks=>new Promise((resolve,reject)=>{
    const req=http.request(server.url+'/v1/activate',{method:'POST',headers:{Authorization:'Bearer token','Content-Type':'application/json'}},res=>{
      let raw='';res.on('data',chunk=>raw+=chunk);res.on('end',()=>resolve({status:res.statusCode,body:JSON.parse(raw)}));
    });req.on('error',reject);
    (async()=>{for(const chunk of chunks){req.write(chunk);await new Promise(r=>setImmediate(r));}req.end();})().catch(reject);
  });
  const challenge=await (await fetch(server.url+'/v1/challenge',{method:'POST',headers:{Authorization:'Bearer token','Content-Type':'application/json'},body:'{}'})).json();
  const bytes=Buffer.from(JSON.stringify({requestId:'café',nonce:challenge.nonce})),cut=bytes.indexOf(0xc3)+1;
  const split=await send([bytes.subarray(0,cut),bytes.subarray(cut)]),retry=await send([bytes]);
  assert.equal(split.status,200);assert.equal(retry.status,200);assert.equal(split.body.activationId,retry.body.activationId);
  const invalid=await send([Buffer.from('{"requestId":"'),Buffer.from([0xff]),Buffer.from('"}')]);
  assert.equal(invalid.status,400);assert.equal(invalid.body.error,'invalid_utf8');
});
test('Durable Object legacy admission cannot bypass canonical migration and version gate',async t=>{
  const db=new DatabaseSync(':memory:');t.after(()=>db.close());let updates=0;
  const storage={sql:{exec(q,...args){if(q.startsWith('UPDATE'))updates++;const stmt=db.prepare(q);return stmt.columns().length?stmt.all(...args):(stmt.run(...args),[]);}},transactionSync(fn){db.exec('BEGIN');try{const r=fn();db.exec('COMMIT');return r;}catch(e){db.exec('ROLLBACK');throw e;}},async getAlarm(){return 1;},async setAlarm(){}};
  let verified=0;const env={AUTH_SERVICE:{fetch:async()=>{verified++;return Response.json({id:'service-user',trophies:1000});}}};
  const object=new RegionCoordinator({storage,getWebSockets:()=>[]},env);
  const request=body=>new Request('https://local.test/v1/activate',{method:'POST',headers:{'Content-Type':'application/json',Authorization:'Bearer fixture'},body});
  // Legacy wire can never bypass the canonical migration gate, even with auth.
  assert.equal((await object.fetch(request('x'.repeat(4097)))).status,503);assert.equal(verified,0);
  // The v2 handler's bounded body/auth/account limiter is covered with real SQLite
  // in persistent-match.test.mjs and the local workerd WebSocket harness.
  assert.equal((await object.fetch(request('{}'))).status,503);assert.equal(verified,0);
});
