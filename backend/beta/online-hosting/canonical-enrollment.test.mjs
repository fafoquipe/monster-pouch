import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdirSync,rmSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import {DatabaseSync} from 'node:sqlite';
import {CanonicalProfiles,legacyProposalHash} from './canonical-profile.mjs';
import {canonicalCatalogue as catalogue} from './canonical-catalogue.mjs';
import {coordinatorMatchProviders} from './coordinator-match-providers.mjs';
import {MatchSQLiteStore} from '../rooms/persistent-match-sqlite.mjs';
import {PersistentMatchStore,durableDriver} from '../rooms/persistent-match-store.mjs';
import {PersistentMatchCoordinator} from '../rooms/persistent-match-coordinator.mjs';
import {persistentMatchHandler} from '../rooms/persistent-match-http.mjs';
const versions={protocol:'mp-2026-12-02-v24-covered-rounds',content:catalogue.catalogueSha256,rules:'ranked-v5'};
const pins={...versions,...catalogue,clockPolicy:'bo5-clock-10ms-v1'};
const body=(requestId='enrollment_request_0001')=>({requestId,catalogueSha256:catalogue.catalogueSha256,starterId:'cael'});
const ids=['arboreo','cael','guarda-veterano'];
let sequence=0;
function setup(t,{durable=false,limits={},adapter='sqlite'}={}){
 const dir=fileURLToPath(new URL(`../../../../.test-tmp/enrollment-${++sequence}/`,import.meta.url));
 if(durable)mkdirSync(dir,{recursive:true});
 const file=durable?dir+'/state.sqlite':':memory:';let now=100000,store,profiles,e,handler;
 const principal=id=>({id,expiresAt:now+3600000});
 let verified=principal('ugs:New1'),verifyCalls=0,verifyGate=null;
 function start(){
  if(adapter==='durable-driver'){
   // Synthetic transactionSync + SQL cursor, exercising the deployed adapter
   // contract locally. This is not a remote Durable Object validation.
   const db=new DatabaseSync(':memory:');
   const storage={sql:{exec(sql,...args){const stmt=db.prepare(sql);let rows,writes=0;
    if(stmt.columns().length)rows=stmt.all(...args);else{writes=Number(stmt.run(...args).changes);rows=[];}
    return Object.assign(rows,{rowsRead:rows.length,rowsWritten:writes});
   }},transactionSync(fn){db.exec('BEGIN IMMEDIATE');try{const v=fn();db.exec('COMMIT');return v;}catch(e){db.exec('ROLLBACK');throw e;}}};
   store=new PersistentMatchStore(durableDriver(storage),{now:()=>now});store.db=db;store.close=()=>db.close();
  }else store=new MatchSQLiteStore(file,{now:()=>now});
  profiles=new CanonicalProfiles(store,{now:()=>now});
  e=new PersistentMatchCoordinator(store,{now:()=>now,versions,limits,providers:coordinatorMatchProviders(store,pins,{now:()=>now})});
  handler=persistentMatchHandler({coordinator:e,verify:async token=>{verifyCalls++;assert.equal(token,'Bearer fixture');if(verifyGate)await verifyGate;return verified;}});
 }
 start();t.after(()=>{store.close();if(durable)rmSync(dir,{recursive:true});});
 const f={get store(){return store;},get profiles(){return profiles;},get e(){return e;},get calls(){return verifyCalls;},p:principal,
  now:()=>now,advance:ms=>now+=ms,as:id=>{verified=principal(id);},verify:p=>{verified=p;},gate:p=>{verifyGate=p;},
  restart(){store.close();start();},
  async request(action='enroll',input=body(),options={}){
   const {headers={},method='POST',raw,query=''}=options;
   return handler(new Request('https://fixture.invalid/v2/match/'+action+query,{method,headers:{authorization:'Bearer fixture','content-type':'application/json',...headers},...(method==='GET'?{}:{body:raw??JSON.stringify(input)})}));
  },
  async enroll(input=body()){const r=await this.request('enroll',input);assert.equal(r.status,200);return r.json();}
 };
 return f;
}
const snapshot=f=>JSON.stringify(['accounts','migration','receipts','matches','quota'].map(table=>f.store.entries(table)));
function legacy(userId='ugs:New1'){
 return {schema:1,source:'owner-approved-legacy',userId,profileId:'synthetic-'+userId,sourceRevision:19,archiveSha256:'e'.repeat(64),archiveBytes:2500,catalogueSha256:catalogue.catalogueSha256,
 baseline:{trophies:600,highestTrophies:900,earthkens:137,sunkens:249,earnedSaturnkens:11,revision:19,
 inventory:{characterIds:ids,abilityAccess:{unrestricted:false,entries:[]}},progress:{level:4,experience:55,unlocks:['old-unlock'],completedMatches:['old-match']}}};
}
const approval=async p=>({id:'synthetic-owner-approval',policy:'eronya-legacy-recognition-v1',proposalSha256:await legacyProposalHash(p)});
const selection=(f,id,revision=1)=>f.profiles.select(f.p(id),{revision,catalogueSha256:catalogue.catalogueSha256,monsterId:'cael',whelpIds:['arboreo','guarda-veterano']});
function finish(f,users,winner=users[0]){
 const reservation={matchId:'a'.repeat(32),epoch:'new-profile-epoch',users,...versions,seed:17};
 f.e.life.reserve(reservation);
 f.store.transaction(s=>{const m=s.matches[reservation.matchId];m.startedAt=f.now();m.phase='active';f.e.life.finish(s,m,'completed',winner,f.now());});
 return reservation;
}
test('real HTTP enroll creates only the current quick starter, three Tricks, no currency or invented history',async t=>{
 const f=setup(t),p=await f.enroll();assert.equal(f.calls,1);assert.equal(p.schema,3);assert.equal(p.userId,'ugs:New1');
 assert.deepEqual(p.origin,{schema:1,source:'server-created',...body(),policyId:'starter:v3-naturalis',createdAt:f.now()});
 assert.equal(p.migration,undefined);assert.equal(p.legacyRecognition,undefined);assert.equal(f.store.get('migration',p.userId),null);
 assert.equal(f.store.get('accounts',p.userId).legacyMigration,undefined);
 assert.deepEqual(p.inventory.characterIds,ids);assert.equal(p.inventory.abilityAccess.unrestricted,false);
 assert.deepEqual(p.inventory.abilityAccess.entries,ids.map(id=>({characterId:id,abilityIds:[...catalogue.units.find(u=>u.id===id).abilityIds].sort()})));
 for(const k of ['trophies','highestTrophies','earthkens','sunkens','earnedSaturnkens'])assert.equal(p[k],0);
 assert.equal(p.revision,1);assert.deepEqual(p.progress,{level:1,experience:0,unlocks:[],completedMatches:[]});assert.equal(p.receipt,null);
 assert.deepEqual(p.selectedLoadout,{sourceRevision:0,selection:{monsterId:'cael',whelpIds:['arboreo','guarda-veterano'],catalogueSha256:catalogue.catalogueSha256}});
 assert.deepEqual(f.profiles.loadout(p.userId),{userId:p.userId,monsterId:'cael',whelpIds:['arboreo','guarda-veterano'],abilityAccess:p.inventory.abilityAccess});
});
test('initial starter passes real admission and providers without requiring a legacy migration',async t=>{
 const f=setup(t);await f.enroll();f.as('ugs:New2');await f.enroll();
 const r={matchId:'b'.repeat(32),epoch:'starter-epoch',users:['ugs:New1','ugs:New2'],...versions,seed:17};f.e.life.reserve(r);
 assert.deepEqual((await f.e.p.loadPreparation({reservation:r})).loadouts.map(l=>l.monsterId),['cael','cael']);
 assert.equal(f.e.p.assertAdmission('ugs:New1'),undefined);
});
test('new origin supports real skins eligibility, inventory, purchase replay and canonical selection without a migration dependency',async t=>{
 const f=setup(t),fresh=await f.enroll(),buy={requestId:'new_player_skin_0001',entitlementId:'skin:brol-decorated',currency:'Saturnkens'};
 const inventory=await f.request('skins/inventory',{});assert.equal(inventory.status,200);
 assert.deepEqual(await inventory.json(),{schema:1,userId:'ugs:New1',authority:'canonical-earned-saturnkens',revision:1,earnedSaturnkens:0,entitlements:[]});
 const before=snapshot(f),denied=await f.request('skins/purchase',buy);assert.equal(denied.status,409);assert.deepEqual(await denied.json(),{error:'skin_insufficient_funds'});assert.equal(snapshot(f),before);
 const unowned=await f.request('skins/purchase',{...buy,entitlementId:'skin:pombu-dragon'});assert.equal(unowned.status,409);assert.deepEqual(await unowned.json(),{error:'skin_character_required'});assert.equal(snapshot(f),before);
 const deck={revision:1,catalogueSha256:catalogue.catalogueSha256,monsterId:'cael',whelpIds:['guarda-veterano','arboreo']};
 const selected=await f.request('loadout',deck);assert.equal(selected.status,200);const p=await selected.json();assert.equal(p.schema,3);assert.equal(p.revision,2);assert.deepEqual(p.origin,fresh.origin);assert.deepEqual(p.selectedLoadout.selection.whelpIds,deck.whelpIds);
 const state=snapshot(f);assert.deepEqual(await (await f.request('loadout',deck)).json(),p);assert.equal(snapshot(f),state);
 const skins=[{characterId:'arboreo',skinId:'brol-decorated'}];
 const notOwned=await f.request('loadout',{...deck,revision:2,skins});assert.equal(notOwned.status,409);assert.deepEqual(await notOwned.json(),{error:'skin_not_owned'});assert.equal(snapshot(f),state);
 // Synthetic fixture funding only, not a new grant path or a change in policy.
 const a=f.store.get('accounts','ugs:New1');a.earnedSaturnkens=40;a.revision=3;f.store.set('accounts','ugs:New1',a);
 const bought=await f.request('skins/purchase',buy);assert.equal(bought.status,200);const purchase=await bought.json();assert.equal(purchase.status,'COMMITTED');assert.equal(purchase.receipt.debitedSaturnkens,40);assert.equal(purchase.earnedSaturnkens,0);assert.equal(purchase.revision,4);
 const after=snapshot(f),retry=await (await f.request('skins/purchase',buy)).json();assert.equal(retry.status,'ALREADY_APPLIED');assert.equal(retry.earnedSaturnkens,0);assert.equal(snapshot(f),after);
 const skinDeck=await f.request('loadout',{...deck,revision:4,skins});assert.equal(skinDeck.status,200);const chosen=await skinDeck.json();assert.equal(chosen.schema,3);assert.equal(chosen.revision,5);assert.deepEqual(chosen.selectedLoadout.selection.skins,skins);assert.deepEqual(chosen.origin,fresh.origin);
 const current=snapshot(f);const replay=await f.enroll();assert.equal(replay.earnedSaturnkens,0);assert.equal(replay.revision,5);assert.equal(replay.migration,undefined);assert.equal(f.store.get('migration','ugs:New1'),null);assert.equal(snapshot(f),current);
 const read=await (await f.request('skins/inventory',{})).json();assert.equal(read.entitlements[0].id,'skin:brol-decorated');assert.equal(read.earnedSaturnkens,0);
});
test('lost response replay and restart return current state without writes or starter regrant',async t=>{
 const f=setup(t,{durable:true}),first=await f.enroll();
 const a=f.store.get('accounts','ugs:New1');a.earthkens=7;a.sunkens=8;a.revision=2;f.store.set('accounts','ugs:New1',a);
 f.restart();const before=snapshot(f),writes=f.store.db.prepare('SELECT total_changes() AS n').get().n;
 const p=await f.enroll();assert.equal(p.earthkens,7);assert.equal(p.sunkens,8);assert.equal(p.revision,2);assert.deepEqual(p.origin,first.origin);
 assert.equal(snapshot(f),before);assert.equal(f.store.db.prepare('SELECT total_changes() AS n').get().n,writes);
});
test('same principal with a different requestId conflicts and cannot reset account',async t=>{
 const f=setup(t);await f.enroll();const before=snapshot(f);
 const r=await f.request('enroll',body('enrollment_request_0002'));assert.equal(r.status,409);assert.deepEqual(await r.json(),{error:'enrollment_conflict'});assert.equal(snapshot(f),before);
});
test('existing legacy account and orphan migrations always prevail',async t=>{
 const f=setup(t),p=legacy();await f.profiles.importApprovedLegacy(p,await approval(p));const before=snapshot(f);
 assert.equal((await f.request()).status,409);assert.equal(snapshot(f),before);assert.equal(f.profiles.read(f.p(p.userId),{}).schema,1);
 f.as('ugs:Orphan');f.store.set('migration','ugs:Orphan',{source:'verified-canonical-backup',sourceReceipt:'synthetic'});
 const next=snapshot(f);assert.equal((await f.request()).status,409);assert.equal(snapshot(f),next);assert.equal(f.store.get('accounts','ugs:Orphan'),null);
});
test('unmarked or corrupt existing accounts are never overwritten',async t=>{
 const f=setup(t);f.store.set('accounts','ugs:New1',{trophies:42});const before=snapshot(f);
 assert.equal((await f.request()).status,409);assert.equal(snapshot(f),before);
 f.as('ugs:New2');await f.enroll();const a=f.store.get('accounts','ugs:New2');a.serverEnrollment.source='owner-approved-legacy';f.store.set('accounts','ugs:New2',a);
 const next=snapshot(f);assert.equal((await f.request()).status,503);assert.equal(snapshot(f),next);
});
test('double enrollment is atomic with one account and stable receipt',async t=>{
 const f=setup(t),responses=await Promise.all([f.request(),f.request()]);assert.deepEqual(responses.map(r=>r.status),[200,200]);
 assert.deepEqual(await responses[0].json(),await responses[1].json());assert.equal(f.store.entries('accounts').length,1);
 const g=setup(t),other=await Promise.all([g.request(),g.request('enroll',body('enrollment_request_0002'))]);assert.deepEqual(other.map(r=>r.status),[200,409]);assert.equal(g.store.entries('accounts').length,1);
});
test('create/import races serialize both ways without partial records',async t=>{
 const f=setup(t),p=legacy(),a=await approval(p);
 let release;f.gate(new Promise(resolve=>{release=resolve;}));const response=f.request();
 await f.profiles.importApprovedLegacy(p,a);release();assert.equal((await response).status,409);
 assert.equal(f.profiles.read(f.p(p.userId),{}).schema,1);
 const g=setup(t);const importPending=g.profiles.importApprovedLegacy(p,a);g.profiles.enroll(g.p(p.userId),body());await assert.rejects(importPending,/account_exists/);
 assert.equal(g.store.get('migration',p.userId),null);assert.equal(g.profiles.read(g.p(p.userId),{}).schema,3);
});
test('different principals bind only their own accounts; identity is never accepted from request body',async t=>{
 const f=setup(t);await f.enroll();f.as('ugs:Other');const before=snapshot(f);
 assert.equal((await f.request('enroll',{...body(),userId:'ugs:New1'})).status,400);assert.equal(snapshot(f),before);
 assert.equal((await f.request('progress',{})).status,503);assert.equal(f.store.get('accounts','ugs:Other'),null);
 const p=await f.enroll();assert.equal(p.userId,'ugs:Other');assert.equal(p.origin.requestId,body().requestId);assert.equal(f.store.entries('accounts').length,2);
});
test('client balances, baseline, source, approvals, inventories and extra fields are rejected atomically',async t=>{
 const f=setup(t),before=snapshot(f);
 for(const [k,v]of Object.entries({baseline:legacy().baseline,trophies:99,earthkens:1,sunkens:1,earnedSaturnkens:1,inventory:{},progress:{},revision:1,source:'server-created',origin:{source:'server-created'},migration:{},legacyMigration:'a'.repeat(64),approval:{},legacyState:{},schema:3,__proto__:null})){
  const r=await f.request('enroll',{...body(),[k]:v});assert.equal(r.status,400,k);assert.equal(snapshot(f),before,k);
 }
 assert.equal((await f.request('enroll',{}, {raw:JSON.stringify({...body(),['__proto__']:{source:'server-created'}})})).status,400);
});
test('request types, IDs, sizes, catalogues and starter selection fail closed',async t=>{
 const f=setup(t),before=snapshot(f);
 const mutations=[b=>delete b.requestId,b=>b.requestId='',b=>b.requestId='x'.repeat(15),b=>b.requestId='x'.repeat(101),b=>b.requestId=123,b=>b.requestId={},b=>b.requestId='é'.repeat(20),b=>b.requestId='a'.repeat(16)+'\n',b=>b.requestId='a'.repeat(16)+'.',b=>b.catalogueSha256='f'.repeat(64),b=>b.catalogueSha256=123,b=>b.starterId='bugaloo',b=>b.starterId='starter:v3-naturalis',b=>b.starterId=['cael']];
 for(const change of mutations){const b=body();change(b);assert.equal((await f.request('enroll',b)).status,400);assert.equal(snapshot(f),before);}
 assert.equal((await f.request('enroll',{}, {raw:' '.repeat(4096)+'{}'})).status,413);assert.equal(snapshot(f),before);
 for(const raw of ['null','[]','true','{"requestId":','{}{}'])assert.equal((await f.request('enroll',{}, {raw})).status,400);
});
test('HTTP reuses bearer verification and rejects expired/malformed principals before any writes',async t=>{
 const f=setup(t),before=snapshot(f);
 for(const principal of [null,{id:'fake',expiresAt:f.now()+1},{id:123,expiresAt:f.now()+1},{id:'ugs:New1',expiresAt:f.now()},{id:'ugs:New1',expiresAt:'999999'}]){
  f.verify(principal);assert.equal((await f.request()).status,401);assert.equal(snapshot(f),before);
 }
 f.as('ugs:New1');const calls=f.calls;
 for(const token of ['', 'Basic fake','Bearer invalid token'])assert.equal((await f.request('enroll',body(),{headers:{authorization:token}})).status,401);
 assert.equal(f.calls,calls);assert.equal(snapshot(f),before);
});
test('HTTP exposes only narrow POST enroll; import and result routes remain absent',async t=>{
 const f=setup(t);
 assert.equal((await f.request('enroll',body(),{method:'GET'})).status,405);
 assert.equal((await f.request('enroll',body(),{query:'?userId=ugs:Other'})).status,404);
 assert.equal((await f.request('enroll',body(),{headers:{'content-type':'text/plain'}})).status,415);
 for(const action of ['import','importApprovedLegacy','recognize','completeFromSimulation','enroll/extra'])assert.equal((await f.request(action,body())).status,404);
 assert.equal(f.store.entries('accounts').length,0);
});
test('enrollment consumes existing rate limit without bypass by request changes',async t=>{
 const f=setup(t,{limits:{maxRequestsPerMinute:2}});await f.enroll();await f.enroll();const before=snapshot(f);
 const r=await f.request('enroll',body('enrollment_request_0002'));assert.equal(r.status,429);assert.deepEqual(await r.json(),{error:'rate_limited'});assert.equal(snapshot(f),before);
 f.advance(60000);assert.equal((await f.request()).status,200);
});
test('row, byte and daily write budgets reject enrollment with no partial account',async t=>{
 for(const kind of ['rows','bytes','daily']){const f=setup(t);if(kind==='rows')f.store.maxRows=f.store.usage().rows;
  if(kind==='bytes')f.store.maxBytes=f.store.usage().bytes+50;
  if(kind==='daily'){f.store.writeBudget=null;f.store.maxDailyRowsWritten=0;}
  const before=snapshot(f);assert.equal((await f.request()).status,503,kind);assert.equal(snapshot(f),before,kind);
 }
});
test('commit failure rolls back SQLite account and allows exact retry',async t=>{
 const f=setup(t),atomic=f.store.driver.atomic,before=snapshot(f);
 f.store.driver.atomic=fn=>atomic(()=>{fn();throw Error('synthetic_commit_failure');});
 assert.equal((await f.request()).status,503);assert.equal(snapshot(f),before);
 f.store.driver.atomic=atomic;assert.equal((await f.request()).status,200);assert.equal(f.store.entries('accounts').length,1);
});
test('a policy catalogue lacking starter roles or three Tricks creates no account',t=>{
 for(const change of [c=>c.units.find(u=>u.id==='cael').isMonster=false,c=>c.units.find(u=>u.id==='arboreo').id='missing-arboreo',c=>c.units.find(u=>u.id==='cael').abilityIds.pop()]){
  const f=setup(t),c=structuredClone(catalogue);change(c);const profiles=new CanonicalProfiles(f.store,{catalogue:c,now:f.now});
  assert.throws(()=>profiles.enroll(f.p('ugs:New1'),body()),/enrollment_policy_unavailable/);assert.equal(f.store.get('accounts','ugs:New1'),null);
 }
});
test('new versus legacy settlement retains authoritative ledger, highest, +20/+20 and exact receipt replay',async t=>{
 const f=setup(t);await f.enroll();const p=legacy('ugs:Legacy1');await f.profiles.importApprovedLegacy(p,await approval(p));selection(f,p.userId,19);
 const users=['ugs:New1',p.userId],r=finish(f,users),after=snapshot(f);
 const a=f.profiles.read(f.p(users[0]),{matchId:r.matchId,epoch:r.epoch}),b=f.profiles.read(f.p(users[1]),{});
 assert.equal(a.schema,3);assert.equal(a.trophies,30);assert.equal(a.highestTrophies,30);assert.equal(a.earthkens,20);assert.equal(a.sunkens,20);assert.equal(a.revision,2);assert.equal(a.earnedSaturnkens,0);
 assert.equal(b.schema,1);assert.equal(b.highestTrophies,900);assert.equal(b.earthkens,137);assert.equal(b.sunkens,249);
 assert.equal(a.receipt.awards.length,1);assert.equal(a.receipt.awards[0].userId,users[0]);
 f.store.transaction(s=>f.e.life.finish(s,s.matches[r.matchId],'completed',users[0],f.now()));assert.equal(snapshot(f),after);
 const replay=await f.enroll();assert.equal(replay.revision,2);assert.equal(replay.earthkens,20);assert.equal(snapshot(f),after);
});
test('new accounts settle each other and zero loser stays nonnegative',async t=>{
 const f=setup(t);await f.enroll();f.as('ugs:New2');await f.enroll();const r=finish(f,['ugs:New1','ugs:New2']);
 const loser=f.profiles.read(f.p('ugs:New2'),{matchId:r.matchId,epoch:r.epoch});assert.equal(loser.schema,3);assert.equal(loser.trophies,0);assert.equal(loser.receipt.awards[0].delta,0);assert.equal(loser.earthkens,0);
});
test('currency or revision exhaustion rolls back both origins and receipt; replay cannot reset exhaustion',async t=>{
 for(const field of ['revision','earthkens','sunkens']){const f=setup(t);await f.enroll();f.as('ugs:New2');await f.enroll();const a=f.store.get('accounts','ugs:New1');a.revision=2;a[field]=Number.MAX_SAFE_INTEGER;f.store.set('accounts','ugs:New1',a);
  const before=JSON.stringify(f.store.entries('accounts'));assert.throws(()=>finish(f,['ugs:New1','ugs:New2']),/ledger_overflow/);
  assert.equal(JSON.stringify(f.store.entries('accounts')),before);assert.equal(f.store.archivedReceipt('a'.repeat(32)),null);
  f.as('ugs:New1');assert.equal((await f.enroll())[field],Number.MAX_SAFE_INTEGER);assert.equal(JSON.stringify(f.store.entries('accounts')),before);
 }
});

const changes=f=>Number(f.store.db.prepare('SELECT total_changes() AS n').get().n);
const sqlSnapshot=f=>JSON.stringify(f.store.rows("SELECT name FROM sqlite_master WHERE type='table' AND name LIKE 'pm_%' ORDER BY name")
 .map(({name})=>[name,f.store.rows(`SELECT * FROM ${name} ORDER BY id`)]));

for(const adapter of ['sqlite','durable-driver']){
 test(`R1 ${adapter}: has distinguishes absent, null and all JSON values without decoding or writes`,t=>{
  const f=setup(t,{adapter});
  for(const table of ['accounts','migration']){
   assert.equal(f.store.has(table,'ugs:Absent'),false);
   for(const [i,value] of [null,false,0,'',{},[],{valid:true}].entries()){
    const id='ugs:Has'+i;f.store.set(table,id,value);const before=changes(f);
    assert.equal(f.store.has(table,id),true);assert.deepEqual(f.store.get(table,id),value);assert.equal(changes(f),before);
   }
   f.store.exec(`INSERT INTO pm_${table}(id,value) VALUES(?,?)`,'ugs:Malformed','{');
   assert.equal(f.store.has(table,'ugs:Malformed'),true);
  }
  assert.throws(()=>f.store.has('accounts WHERE 1=1 --','ugs:Absent'),/invalid_table/);
  assert.throws(()=>f.store.atomic(()=>{f.store.set('accounts','ugs:RolledBack',null);assert.equal(f.store.has('accounts','ugs:RolledBack'),true);throw Error('rollback');}),/rollback/);
  assert.equal(f.store.has('accounts','ugs:RolledBack'),false);
 });
 for(const table of ['accounts','migration'])for(const value of [null,false,0,'']){
  test(`R1 ${adapter}: persisted ${table} ${JSON.stringify(value)} blocks enroll with zero SQL writes`,async t=>{
   const f=setup(t,{adapter});f.store.set(table,'ugs:New1',value);
   assert.equal(f.store.has(table,'ugs:New1'),true);const before=sqlSnapshot(f),writes=changes(f),has=f.store.has.bind(f.store),checked=[];
   f.store.has=(table,id)=>{assert.ok(f.store.depth>0,'existence check must share enrollment transaction');checked.push(table);return has(table,id);};
   const r=await f.request();assert.equal(r.status,409);assert.deepEqual(await r.json(),{error:'account_exists'});
   assert.ok(checked.includes(table));assert.equal(sqlSnapshot(f),before);assert.equal(changes(f),writes);
   assert.deepEqual(f.store.get(table,'ugs:New1'),value);
   if(table==='migration')assert.equal(f.store.get('accounts','ugs:New1'),null);
  });
 }
 for(const table of ['accounts','migration'])test(`R1 ${adapter}: malformed JSON ${table} cannot be overwritten`,async t=>{
  const f=setup(t,{adapter});f.store.exec(`INSERT INTO pm_${table}(id,value) VALUES(?,?)`,'ugs:New1','{');
  const before=sqlSnapshot(f),writes=changes(f),r=await f.request();
  assert.equal(r.status,table==='migration'?409:503);assert.equal(sqlSnapshot(f),before);assert.equal(changes(f),writes);
 });
 for(const table of ['accounts','migration'])for(const value of [null,false,0,''])test(`R1 ${adapter}: private import preserves existing ${table} ${JSON.stringify(value)} without SQL writes`,async t=>{
  const f=setup(t,{adapter}),p=legacy(),approved=await approval(p);f.store.set(table,p.userId,value);
  const before=sqlSnapshot(f),writes=changes(f),has=f.store.has.bind(f.store),checked=[];
  f.store.has=(table,id)=>{assert.ok(f.store.depth>0,'private import existence check must share its transaction');checked.push(table);return has(table,id);};
  const expected=table==='migration'?'migration_conflict':'account_exists';
  await assert.rejects(f.profiles.importApprovedLegacy(p,approved),e=>e.status===409&&e.code===expected);
  assert.ok(checked.includes(table));assert.deepEqual(f.store.get(table,p.userId),value);assert.equal(sqlSnapshot(f),before);assert.equal(changes(f),writes);
  if(table==='migration')assert.equal(f.store.get('accounts',p.userId),null);
 });
}

async function assertCorruptionRejected(f){
 const before=sqlSnapshot(f),writes=changes(f);
 for(const [action,input] of [['enroll',body()],['progress',{}],['loadout',{revision:1,catalogueSha256:catalogue.catalogueSha256,monsterId:'cael',whelpIds:['arboreo','guarda-veterano']}]] ){
  const r=await f.request(action,input);assert.equal(r.status,503,action);assert.deepEqual(await r.json(),{error:'server_enrollment_corrupt'},action);
 }
 for(const call of [()=>f.e.p.assertAdmission('ugs:New1'),()=>f.profiles.loadout('ugs:New1')])
  assert.throws(call,e=>e.status===503&&e.code==='server_enrollment_corrupt');
 assert.equal(sqlSnapshot(f),before,'no repair, regrant or other write');assert.equal(changes(f),writes,'zero SQL writes');
}

const corruptGenesis=[
 ...['trophies','highestTrophies','earthkens','sunkens','earnedSaturnkens'].map(k=>[k,a=>{a[k]=20;if(k==='trophies')a.highestTrophies=20;}]),
 ['level',a=>{a.progress.level=2;}],['experience',a=>{a.progress.experience=1;}],
 ['unlocks',a=>{a.progress.unlocks=['synthetic-unlock'];}],['completedMatches',a=>{a.progress.completedMatches=['synthetic-match'];}],
 ['extra-character',a=>{a.inventory.characterIds.push('bugaloo');a.inventory.characterIds.sort();}],
 ['selection-null',a=>{a.selectedLoadout=null;}],['selection-source-equal',a=>{a.selectedLoadout.sourceRevision=1;}],
 ['selection-order',a=>{a.selectedLoadout.selection.whelpIds.reverse();}],
 ['selected-skin',a=>{a.selectedLoadout.selection.skins=[{characterId:'arboreo',skinId:'brol-decorated'}];}],
 ['revision-zero',a=>{a.revision=0;}],['invalid-baseline',a=>{a.progress.level=0;}]
];
for(const [name,mutate] of corruptGenesis)test(`R2: corrupt genesis ${name} rejects replay, progress, selection and admission without writes`,async t=>{
 const f=setup(t);await f.enroll();const a=f.store.get('accounts','ugs:New1');mutate(a);f.store.set('accounts','ugs:New1',a);await assertCorruptionRejected(f);
});

for(const id of ids){
 test(`R2: revision 2 cannot lose starter character ${id}`,async t=>{
  const f=setup(t);await f.enroll();const a=f.store.get('accounts','ugs:New1');a.revision=2;
  a.inventory.characterIds=a.inventory.characterIds.filter(x=>x!==id);a.inventory.abilityAccess.entries=a.inventory.abilityAccess.entries.filter(e=>e.characterId!==id);
  f.store.set('accounts','ugs:New1',a);await assertCorruptionRejected(f);
 });
 for(let ability=0;ability<3;ability++)test(`R2: revision 2 cannot lose starter ${id} Trick ${ability+1}`,async t=>{
  const f=setup(t);await f.enroll();const a=f.store.get('accounts','ugs:New1');a.revision=2;
  a.inventory.abilityAccess.entries.find(e=>e.characterId===id).abilityIds.splice(ability,1);
  f.store.set('accounts','ugs:New1',a);await assertCorruptionRejected(f);
 });
}
test('R2: revision 2 with no starter Trick entries rejects the independent repro',async t=>{
 const f=setup(t);await f.enroll();const a=f.store.get('accounts','ugs:New1');a.revision=2;a.inventory.abilityAccess.entries=[];
 f.store.set('accounts','ugs:New1',a);await assertCorruptionRejected(f);
});
for(const source of [-1,2,3,2.5,'0',null])test(`R2: revision 2 rejects invalid selected sourceRevision ${JSON.stringify(source)}`,async t=>{
 const f=setup(t);await f.enroll();const a=f.store.get('accounts','ugs:New1');a.revision=2;a.selectedLoadout.sourceRevision=source;
 f.store.set('accounts','ugs:New1',a);await assertCorruptionRejected(f);
});
for(const value of [null,false,0,''])test(`R1/R2: server-created account with falsy migration ${JSON.stringify(value)} fails closed`,async t=>{
 const f=setup(t);await f.enroll();f.store.set('migration','ugs:New1',value);const before=sqlSnapshot(f),writes=changes(f);
 assert.equal((await f.request()).status,409);assert.equal((await f.request('progress',{})).status,503);
 assert.throws(()=>f.e.p.assertAdmission('ugs:New1'),e=>e.status===503&&e.code==='server_enrollment_corrupt');
 assert.equal(sqlSnapshot(f),before);assert.equal(changes(f),writes);
});

test('R2: later genuine synthetic settlement awards remain readable, replayable and admissible without reset',async t=>{
 const f=setup(t),initial=await f.enroll();f.as('ugs:New2');await f.enroll();finish(f,['ugs:New1','ugs:New2']);f.as('ugs:New1');
 const before=sqlSnapshot(f),writes=changes(f),p=await f.enroll(),read=await (await f.request('progress',{})).json();
 assert.equal(p.revision,2);assert.equal(p.trophies,30);assert.equal(p.highestTrophies,30);assert.equal(p.earthkens,20);assert.equal(p.sunkens,20);
 assert.deepEqual(p.origin,initial.origin);assert.deepEqual(p.inventory,initial.inventory);assert.deepEqual(read,p);
 assert.doesNotThrow(()=>f.e.p.assertAdmission('ugs:New1'));assert.deepEqual(f.profiles.loadout('ugs:New1').abilityAccess,initial.inventory.abilityAccess);
 assert.equal(sqlSnapshot(f),before);assert.equal(changes(f),writes);
});
test('R2: later progression and selection changes are preserved, and zero genesis skins may be explicit',async t=>{
 const f=setup(t);await f.enroll();const a=f.store.get('accounts','ugs:New1');a.selectedLoadout.selection.skins=[];f.store.set('accounts','ugs:New1',a);
 assert.equal((await f.request()).status,200);
 a.revision=4;a.trophies=100;a.highestTrophies=1800;a.earthkens=70;a.sunkens=80;a.earnedSaturnkens=40;
 a.progress={level:2,experience:7,unlocks:['synthetic-unlock'],completedMatches:['synthetic-match']};
 a.selectedLoadout={sourceRevision:3,selection:{monsterId:'cael',whelpIds:['guarda-veterano','arboreo'],catalogueSha256:catalogue.catalogueSha256}};
 f.store.set('accounts','ugs:New1',a);const before=sqlSnapshot(f),writes=changes(f),p=await f.enroll();
 assert.equal(p.earnedSaturnkens,40);assert.deepEqual(p.progress,a.progress);assert.deepEqual(p.selectedLoadout,a.selectedLoadout);
 assert.doesNotThrow(()=>f.e.p.assertAdmission('ugs:New1'));assert.equal(sqlSnapshot(f),before);assert.equal(changes(f),writes);
});

function growCollectionFixture(f,{invalidateSelection}){
 const a=f.store.get('accounts','ugs:New1'),u=catalogue.units.find(u=>!u.isMonster&&!a.inventory.characterIds.includes(u.id)&&u.abilityIds.length===3);
 a.revision=2;a.inventory.characterIds.push(u.id);a.inventory.characterIds.sort();
 a.inventory.abilityAccess.entries.push({characterId:u.id,abilityIds:[...u.abilityIds].sort()});
 a.inventory.abilityAccess.entries.sort((a,b)=>a.characterId<b.characterId?-1:1);
 if(invalidateSelection)a.selectedLoadout=null;
 // Synthetic future-writer fixture only; no new production grant path.
 f.store.set('accounts','ugs:New1',a);return u.id;
}
test('R2: revision 2 collection growth with null selection permits read, replay and then complete selection',async t=>{
 const f=setup(t),initial=await f.enroll(),newId=growCollectionFixture(f,{invalidateSelection:true});
 const before=sqlSnapshot(f),writes=changes(f),replay=await f.enroll(),readResponse=await f.request('progress',{});
 assert.equal(readResponse.status,200);const read=await readResponse.json();assert.deepEqual(read,replay);
 assert.equal(read.revision,2);assert.equal(read.selectedLoadout,null);assert.equal(read.inventory.characterIds.length,4);assert.equal(read.inventory.abilityAccess.entries.length,4);
 assert.deepEqual(read.origin,initial.origin);assert.throws(()=>f.e.p.assertAdmission('ugs:New1'),e=>e.status===503&&e.code==='canonical_loadout_required');
 assert.equal(sqlSnapshot(f),before);assert.equal(changes(f),writes);
 const deck={revision:2,catalogueSha256:catalogue.catalogueSha256,monsterId:'cael',whelpIds:['arboreo','guarda-veterano',newId]};
 const selectedResponse=await f.request('loadout',deck);assert.equal(selectedResponse.status,200);const selected=await selectedResponse.json();
 assert.equal(selected.revision,3);assert.equal(selected.selectedLoadout.sourceRevision,2);assert.deepEqual(selected.selectedLoadout.selection.whelpIds,deck.whelpIds);
 assert.deepEqual(selected.inventory,read.inventory);assert.doesNotThrow(()=>f.e.p.assertAdmission('ugs:New1'));
 const after=sqlSnapshot(f),changesAfter=changes(f),retry=await f.request('loadout',deck);assert.equal(retry.status,200);assert.deepEqual(await retry.json(),selected);
 assert.deepEqual(await f.enroll(),selected);assert.equal(sqlSnapshot(f),after);assert.equal(changes(f),changesAfter);
});
test('R2: collection growth retaining an incomplete old selection is incoherent and cannot silently repair',async t=>{
 const f=setup(t);await f.enroll();const newId=growCollectionFixture(f,{invalidateSelection:false});
 await assertCorruptionRejected(f);const before=sqlSnapshot(f),writes=changes(f);
 const r=await f.request('loadout',{revision:2,catalogueSha256:catalogue.catalogueSha256,monsterId:'cael',whelpIds:['arboreo','guarda-veterano',newId]});
 assert.equal(r.status,503);assert.equal(sqlSnapshot(f),before);assert.equal(changes(f),writes);
});
