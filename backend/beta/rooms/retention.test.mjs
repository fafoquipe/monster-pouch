import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtemp,rm} from 'node:fs/promises';
import {join} from 'node:path';
import {tmpdir} from 'node:os';
import {Coordinator,RETENTION_CONTRACT} from './coordinator.mjs';
import {SQLiteStore} from './sqlite.mjs';
import {startServer,testAuthenticator} from './server.mjs';
import {RoomClient} from './client.mjs';
import {DatabaseSync} from 'node:sqlite';
import {RegionCoordinator} from './cloudflare-worker.mjs';
const queue={region:'beta-fixed',mode:'casual',protocol:'1',content:'beta-1',rules:'casual-1',latencyMs:20};
function fixture(t,options={},path=':memory:'){
 let now=100000;let store=new SQLiteStore(path),coordinator=new Coordinator(store,{now:()=>now,...options});
 t.after(()=>store.close());const users=['alice','bob','carol'].map(id=>({id,trophies:1000}));
 const activate=(user,requestId=crypto.randomUUID())=>{const challenge=coordinator.run(user,'challenge');assert.equal(challenge.contract,RETENTION_CONTRACT);const body={requestId,nonce:challenge.nonce};return {body,view:coordinator.run(user,'activate',body)};};
 const command=(user,view,action,fields={},requestId=crypto.randomUUID())=>({activationId:view.activationId,requestId,seq:coordinator.run(user,'status',{activationId:view.activationId}).nextSequence,...fields});
 return {users,activate,command,get store(){return store;},get c(){return coordinator;},get now(){return now;},advance(ms){now+=ms;coordinator.tick();},restart(){store.close();store=new SQLiteStore(path);coordinator=new Coordinator(store,{now:()=>now,...options});}};
}
function emptyHistory(snapshot){for(const key of ['sessions','tickets','rooms','challenges','activations','operations'])assert.equal(Object.keys(snapshot[key]).length,0,key);}

test('nonce expires by server time and consumed activation can never replay after all tombstones are purged',t=>{
 const f=fixture(t,{challengeMs:30,historyMs:120,operationWindowMs:120}),user=f.users[0];
 const expired=f.c.run(user,'challenge');f.advance(30);
 assert.throws(()=>f.c.run(user,'activate',{requestId:'expired',nonce:expired.nonce}),e=>e.code==='stale_challenge');
 const {body,view}=f.activate(user,'original');assert.equal(f.c.run(user,'activate',body).activationId,view.activationId);
 const leave=f.command(user,view,'leave');f.c.run(user,'leave',leave);f.advance(121);emptyHistory(f.store.inspect());
 const fresh=f.c.run(user,'challenge'),before=f.store.inspect();assert.notEqual(fresh.nonce,body.nonce);
 assert.throws(()=>f.c.run(user,'activate',body),e=>e.code==='stale_challenge');assert.deepEqual(f.store.inspect(),before);
 const newSession=f.c.run(user,'activate',{requestId:'new',nonce:fresh.nonce});assert.notEqual(newSession.activationId,view.activationId);
});

test('sequence fencing survives receipt purge and real SQLite restart; missing/gap/replayed mutations never advance highwater',async t=>{
 const dir=await mkdtemp(join(tmpdir(),'eronya-retention-seq-'));const f=fixture(t,{operationWindowMs:100},join(dir,'rooms.sqlite'));t.after(()=>rm(dir,{recursive:true,force:true}));const user=f.users[0],{view}=f.activate(user);
 const body=f.command(user,view,'heartbeat',{},'fixed');const result=f.c.run(user,'heartbeat',body);assert.deepEqual(f.c.run(user,'heartbeat',body),result);
 f.restart();assert.deepEqual(f.c.run(user,'heartbeat',body),result);
 for(const seq of [undefined,0,-1,1.5,3])assert.throws(()=>f.c.run(user,'heartbeat',{...body,requestId:'bad-'+seq,seq}),e=>['invalid_sequence','sequence_gap','stale_sequence'].includes(e.code));
 f.advance(101);assert.equal(Object.keys(f.store.inspect().operations).length,0);const before=f.store.inspect();
 assert.throws(()=>f.c.run(user,'heartbeat',body),e=>e.code==='stale_sequence');assert.deepEqual(f.store.inspect(),before);
 const next=f.command(user,view,'heartbeat');assert.equal(next.seq,2);assert.equal(f.c.run(user,'heartbeat',next).nextSequence,3);
});

test('receipt window has controlled admission without early eviction; retries remain exact and terminal leave cannot affect new activation',t=>{
 const f=fixture(t,{maxOperations:2,operationWindowMs:100,historyMs:100}),user=f.users[0],{view}=f.activate(user);
 const first=f.command(user,view,'heartbeat',{},'first');f.c.run(user,'heartbeat',first);
 const second=f.command(user,view,'heartbeat',{},'second');f.c.run(user,'heartbeat',second);
 const blocked=f.command(user,view,'leave',{},'leave');assert.throws(()=>f.c.run(user,'leave',blocked),e=>e.code==='operation_window_full');assert.equal(f.c.run(user,'status',{activationId:view.activationId}).nextSequence,3);
 assert.equal(f.c.run(user,'heartbeat',first).nextSequence,2);f.advance(101);
 f.c.run(user,'leave',blocked);const {view:fresh}=f.activate(user);assert.deepEqual(f.c.run(user,'leave',blocked),{state:'left'});
 assert.equal(f.c.run(user,'status',{activationId:fresh.activationId}).state,'idle');f.advance(101);
 assert.throws(()=>f.c.run(user,'leave',blocked),e=>e.code==='stale_activation');
});

test('capacity rollback preserves unconsumed nonce, sequence and receipt so identical retry can commit safely',t=>{
 const f=fixture(t),user=f.users[0],challenge=f.c.run(user,'challenge'),body={requestId:'atomic',nonce:challenge.nonce};
 const before=f.store.inspect();f.store.maxStateBytes=Buffer.byteLength(JSON.stringify(before));
 assert.throws(()=>f.c.run(user,'activate',body),e=>e.code==='state_capacity_reached');assert.deepEqual(f.store.inspect(),before);
 f.store.maxStateBytes=1048576;const view=f.c.run(user,'activate',body),heartbeat=f.command(user,view,'heartbeat');const prior=f.store.inspect();
 f.store.maxStateBytes=Buffer.byteLength(JSON.stringify(prior));assert.throws(()=>f.c.run(user,'heartbeat',heartbeat),e=>e.code==='state_capacity_reached');assert.deepEqual(f.store.inspect(),prior);
 f.store.maxStateBytes=1048576;const result=f.c.run(user,'heartbeat',heartbeat);assert.equal(result.nextSequence,2);assert.deepEqual(f.c.run(user,'heartbeat',heartbeat),result);
});

test('purged old heartbeat/disconnect cannot revive or clear disconnect in a later room of the same activation',t=>{
 const f=fixture(t,{operationWindowMs:100,historyMs:100}),[a,b,c]=f.users,va=f.activate(a).view,vb=f.activate(b).view,vc=f.activate(c).view;
 const run=(u,v,action,fields={})=>{const body=f.command(u,v,action,fields);return {body,result:f.c.run(u,action,body)};};
 run(a,va,'queue',queue);run(b,vb,'queue',queue);
 for(const [u,v] of [[a,va],[b,vb]]){const s=f.c.run(u,'status',{activationId:v.activationId});run(u,v,'ready',{roomId:s.room.id,ticketId:s.ticketId});}
 const oldDisconnect=run(a,va,'disconnect').body,oldHeartbeat=run(a,va,'heartbeat').body;
 run(b,vb,'leave');run(c,vc,'queue',queue);run(a,va,'queue',queue);run(a,va,'disconnect');f.advance(101);
 const before=f.store.inspect();for(const [action,body] of [['heartbeat',oldHeartbeat],['disconnect',oldDisconnect]])assert.throws(()=>f.c.run(a,action,body),e=>e.code==='stale_sequence');
 assert.deepEqual(f.store.inspect(),before);const current=f.c.run(a,'status',{activationId:va.activationId});assert.equal(Object.hasOwn(f.store.inspect().rooms[current.room.id].disconnected,a.id),true);
});

test('100 completed cycles with 24h advances and restart return to bounded empty history, then admit new accounts',async t=>{
 const dir=await mkdtemp(join(tmpdir(),'eronya-retention-cycles-'));const f=fixture(t,{},join(dir,'rooms.sqlite'));t.after(()=>rm(dir,{recursive:true,force:true}));let oldActivation,oldCommand,maxBytes=0;
 for(let cycle=0;cycle<100;cycle++){
   const records=f.users.slice(0,2).map(user=>({user,...f.activate(user)}));
   for(const record of records)f.c.run(record.user,'queue',f.command(record.user,record.view,'queue',queue));
   for(const record of records){const s=f.c.run(record.user,'status',{activationId:record.view.activationId});f.c.run(record.user,'ready',f.command(record.user,record.view,'ready',{ticketId:s.ticketId,roomId:s.room.id}));}
   const first=records[0],second=records[1];oldActivation=first.body;oldCommand=f.command(first.user,first.view,'leave');f.c.run(first.user,'leave',oldCommand);f.c.run(second.user,'leave',f.command(second.user,second.view,'leave'));
   maxBytes=Math.max(maxBytes,Buffer.byteLength(JSON.stringify(f.store.inspect())));f.advance(86400000);if(cycle%10===0)f.restart();emptyHistory(f.store.inspect());
 }
 const before=f.store.inspect();assert.throws(()=>f.c.run(f.users[0],'activate',oldActivation),e=>e.code==='stale_challenge');assert.throws(()=>f.c.run(f.users[0],'leave',oldCommand),e=>e.code==='stale_activation');assert.deepEqual(f.store.inspect(),before);
 const newAccount={id:'new-after-100-cycles',trophies:1000};assert.equal(f.activate(newAccount).view.state,'idle');
 console.log('retention-cycles',JSON.stringify({cycles:100,restarts:10,maxBytes,emptyBytes:Buffer.byteLength(JSON.stringify(before)),newAdmission:true}));
});

test('live waiting ticket age and active room survive expiry of unrelated history',t=>{
 const f=fixture(t,{operationWindowMs:100,historyMs:100}),[a,b,c]=f.users,va=f.activate(a).view,vb=f.activate(b).view,vc=f.activate(c).view;
 for(const [u,v] of [[a,va],[b,vb],[c,vc]])f.c.run(u,'queue',f.command(u,v,'queue',queue));
 for(const [u,v] of [[a,va],[b,vb]]){const s=f.c.run(u,'status',{activationId:v.activationId});f.c.run(u,'ready',f.command(u,v,'ready',{roomId:s.room.id,ticketId:s.ticketId}));}
 const original=f.store.inspect(),waiting=f.c.run(c,'status',{activationId:vc.activationId});f.advance(101);const after=f.store.inspect();
 assert.equal(Object.keys(after.operations).length,0);assert.equal(after.tickets[waiting.ticketId].queuedAt,original.tickets[waiting.ticketId].queuedAt);assert.equal(f.c.run(a,'status',{activationId:va.activationId}).state,'active');assert.equal(Object.keys(after.activations).length,3);
});

test('representative 50-client heartbeat cadence stays below 1MiB and retention drains after exit',{timeout:60000},t=>{
 const f=fixture(t),records=Array.from({length:50},(_,i)=>{const user={id:'player-'+i,trophies:1000};return {user,...f.activate(user)};});
 for(const r of records)f.c.run(r.user,'queue',f.command(r.user,r.view,'queue',queue));
 for(const r of records){const s=f.c.run(r.user,'status',{activationId:r.view.activationId});f.c.run(r.user,'ready',f.command(r.user,r.view,'ready',{ticketId:s.ticketId,roomId:s.room.id}));}
 let peak=0;for(let cycle=0;cycle<24;cycle++){f.advance(5000);for(const r of records)f.c.run(r.user,'heartbeat',f.command(r.user,r.view,'heartbeat'));peak=Math.max(peak,Buffer.byteLength(JSON.stringify(f.store.inspect())));}
 assert.ok(peak<1048576);assert.equal(Object.values(f.store.inspect().rooms).filter(r=>r.state==='active').length,25);
 for(const r of records)f.c.run(r.user,'leave',f.command(r.user,r.view,'leave'));f.advance(120001);emptyHistory(f.store.inspect());
 console.log('retention-50',JSON.stringify({clients:50,logicalHeartbeatSeconds:120,heartbeatCadenceSeconds:5,activeRooms:25,peakSnapshotBytes:peak,wallClockLoad:false}));
});

test('RoomClient retries ambiguous response with original seq and recovers highwater in another device',async t=>{
 const user={id:'client-recovery',trophies:1000},server=await startServer({verify:testAuthenticator(new Map([['token',user]]))});t.after(()=>server.close());
 const client=new RoomClient(server.url,'token');await client.activate();const original=client.request.bind(client);let lost=false;
 client.request=async(action,body)=>{const result=await original(action,body);if(action==='heartbeat'&&!lost){lost=true;throw new Error('response_lost_after_commit');}return result;};
 await assert.rejects(client.call('heartbeat',{},'ambiguous'),/response_lost/);const retry=await client.call('heartbeat',{},'ambiguous');assert.equal(retry.nextSequence,2);
 const recovered=new RoomClient(server.url,'token');const session=await recovered.activate('other-device');assert.equal(session.activationId,client.activationId);assert.equal(session.nextSequence,2);
 assert.equal((await recovered.call('heartbeat')).nextSequence,3);assert.equal((await client.status()).nextSequence,3);
});


test('challenge admission is bounded and retries or rejected requests never extend expiry',t=>{
 const f=fixture(t,{maxChallenges:2,challengeMs:30}),[a,b,c]=f.users,first=f.c.run(a,'challenge');f.c.run(b,'challenge');
 assert.throws(()=>f.c.run(c,'challenge'),e=>e.code==='challenge_capacity');f.advance(10);assert.deepEqual(f.c.run(a,'challenge'),first);
 const before=f.store.inspect();assert.throws(()=>f.c.run(a,'activate',{requestId:'wrong',nonce:'wrong'}),e=>e.code==='stale_challenge');assert.deepEqual(f.store.inspect(),before);
 f.advance(21);assert.equal(Object.keys(f.store.inspect().challenges).length,0);assert.ok(f.c.run(c,'challenge').nonce);
});

test('Durable Object alarm retains cleanup after last session leaves and stops after terminal TTL',async t=>{
 const db=new DatabaseSync(':memory:');t.after(()=>db.close());let now=100000,alarms=0;
 const storage={sql:{exec(q,...args){const stmt=db.prepare(q);return stmt.columns().length?stmt.all(...args):(stmt.run(...args),[]);}},transactionSync(fn){db.exec('BEGIN');try{const result=fn();db.exec('COMMIT');return result;}catch(e){db.exec('ROLLBACK');throw e;}},async getAlarm(){return null;},async setAlarm(){alarms++;}};
 const object=new RegionCoordinator({storage,getWebSockets:()=>[]},{MATCH_PROTOCOL:'mp-fixture',MATCH_CONTENT:'a'.repeat(64),MATCH_RULES:'ranked-1'}),c=object.engine.queue;object.engine.now=()=>now;c.now=()=>now;c.c.historyMs=c.c.operationWindowMs=100;
 const user={id:'alarm-user',trophies:1000},challenge=c.run(user,'challenge'),view=c.run(user,'activate',{requestId:'one',nonce:challenge.nonce});
 c.run(user,'leave',{activationId:view.activationId,requestId:'exit',seq:1});await object.alarm();assert.equal(alarms,1);
 now+=101;await object.alarm();assert.equal(alarms,1);assert.equal(c.store.transaction(s=>c.hasMaintenance(s)),false);
});

test('legacy active snapshot recovers with v2 highwater and legacy wire activation fails closed after retention',t=>{
 const f=fixture(t,{historyMs:100,operationWindowMs:100}),user=f.users[0],{view}=f.activate(user,'legacy');
 f.store.transaction(s=>{delete s.challenges;delete s.sessions[user.id].seq;delete s.sessions[user.id].activationRequest;s.activations={[user.id+':legacy']:view.activationId};s.operations.old={signature:'legacy',response:{state:'idle'}};});
 assert.throws(()=>f.c.run(user,'activate',{requestId:'legacy'}),e=>e.status===400);
 const recovered=f.c.run(user,'challenge');assert.equal(recovered.session.activationId,view.activationId);assert.equal(recovered.session.nextSequence,1);
 assert.equal(Object.keys(f.store.inspect().operations).length,0);assert.equal(Object.keys(f.store.inspect().activations).length,0);
 f.c.run(user,'heartbeat',{activationId:view.activationId,requestId:'new-heartbeat',seq:1});
 f.c.run(user,'leave',{activationId:view.activationId,requestId:'exit',seq:2});f.advance(101);emptyHistory(f.store.inspect());
 assert.throws(()=>f.c.run(user,'activate',{requestId:'legacy'}),e=>e.status===400);
 assert.throws(()=>f.c.run(user,'activate',{requestId:'legacy',nonce:'invented-old-nonce'}),e=>e.code==='stale_challenge');emptyHistory(f.store.inspect());
});
