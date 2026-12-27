import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {Worker} from 'node:worker_threads';
import {CanonicalProfiles,legacyProposalHash} from './canonical-profile.mjs';
import {canonicalCatalogue} from './canonical-catalogue.mjs';
import {MatchSQLiteStore} from '../rooms/persistent-match-sqlite.mjs';
import {CharacterSkinCommerce,CHARACTER_SKIN_POLICY as policy,CHARACTER_SKIN_NAMESPACE as ns} from './character-skin-commerce.mjs';

const req=(index=1,id=policy.skins[3].entitlementId)=>({requestId:`skin_request_${String(index).padStart(4,'0')}`,entitlementId:id,currency:'Saturnkens'});
const throws=(fn,code)=>assert.throws(fn,e=>e.code===code);
function setup(t) {
  const dir=mkdtempSync(join(tmpdir(),'eronya-skin-')),file=join(dir,'store.sqlite');
  let now=100000,store,profiles,service;
  function open(){store=new MatchSQLiteStore(file);profiles=new CanonicalProfiles(store,{now:()=>now});service=new CharacterSkinCommerce(store,{profiles});}
  open();
  t.after(()=>{store.close();rmSync(dir,{recursive:true});});
  return {file,get store(){return store;},get profiles(){return profiles;},get service(){return service;},
    p:(n=1)=>({id:`ugs:Skin${n}`,expiresAt:now+3600000}),expire:()=>now+=3600001,
    restart(){store.close();open();},account(n=1){return store.get('accounts',`ugs:Skin${n}`);},
    edit(update,n=1){store.atomic(()=>{const a=this.account(n);update(a);store.set('accounts',`ugs:Skin${n}`,a);});},
    async seed({n=1,balance=200,highest=1800,characters=policy.skins.map(s=>s.characterId)}={}) {
      // Explicit private owner-recognition fixture, never a client-import or minting endpoint.
      const p={schema:1,source:'owner-approved-legacy',userId:`ugs:Skin${n}`,profileId:`skin-fixture-${n}`,sourceRevision:10,
        archiveSha256:String(n).padStart(64,'0'),archiveBytes:10000,catalogueSha256:canonicalCatalogue.catalogueSha256,
        baseline:{trophies:Math.min(highest,300),highestTrophies:highest,earthkens:99,sunkens:101,earnedSaturnkens:balance,revision:10,
          inventory:{characterIds:[...characters].sort(),abilityAccess:{unrestricted:false,entries:[]}},
          progress:{level:1,experience:0,unlocks:[],completedMatches:[]}}};
      await profiles.importApprovedLegacy(p,{id:`skin-fixture-approval-${n}`,policy:'eronya-legacy-recognition-v1',proposalSha256:await legacyProposalHash(p)});
    }};
}
const state=f=>JSON.stringify({accounts:f.store.entries('accounts'),migration:f.store.entries('migration')});
test('closed policy has five exact stable entitlements, 60 for Pombu/Wudo and 40 for the others and server milestone 1800',()=>{
  assert.deepEqual(policy.skins.map(s=>s.price),[60,40,40,40,60]);assert.equal(policy.currency,'Saturnkens');assert.equal(policy.finalTrophies,1800);
  assert.deepEqual(policy.skins.map(s=>[s.entitlementId,s.characterId]),[
    ['skin:pombu-dragon','popow'],['skin:bugrum-santa-claus','bugaloo'],['skin:floru-christmas-tree','flo'],['skin:brol-decorated','arboreo'],['skin:wudo-nutcracker','kayon']]);
  assert.ok(Object.isFrozen(policy)&&Object.isFrozen(policy.skins)&&policy.skins.every(Object.isFrozen));
});
test('composition rejects a different canonical account store or a fabricated profile adapter',t=>{
  const f=setup(t),g=setup(t);
  assert.throws(()=>new CharacterSkinCommerce(f.store,{profiles:g.profiles}),/same_canonical_profile_store_required/);
  assert.throws(()=>new CharacterSkinCommerce(f.store,{profiles:{store:f.store}}),/same_canonical_profile_store_required/);
});
test('real SQLite debit, entitlement and immutable receipt survive restart, lost response and changed account',async t=>{
  const f=setup(t);await f.seed();await f.seed({n:2});
  const before=f.account(),first=f.service.purchase(f.p(),req());
  assert.equal(first.status,'COMMITTED');assert.equal(first.earnedSaturnkens,160);assert.equal(first.revision,11);
  assert.equal(first.receipt.debitedSaturnkens,40);assert.deepEqual(first.entitlements,[{id:req().entitlementId,characterId:'arboreo',active:true}]);
  const expected={...before,earnedSaturnkens:160,revision:11};assert.deepEqual(f.account(),expected);
  const saved=state(f);f.restart();
  const replay=f.service.purchase(f.p(),req());assert.equal(replay.status,'ALREADY_APPLIED');assert.deepEqual(replay.receipt,first.receipt);assert.equal(state(f),saved);
  assert.deepEqual(f.service.read(f.p(2),{}).entitlements,[]);assert.equal(f.account(2).earnedSaturnkens,200);
  assert.equal(f.service.purchase(f.p(2),req()).status,'COMMITTED');assert.equal(f.account(2).earnedSaturnkens,160);
  assert.equal(f.account().earnedSaturnkens,160);
});
test('all five purchases debit exactly 240 and do not change canonical inventory wire or paid wallet fields',async t=>{
  const f=setup(t);await f.seed({balance:240});const inventory=structuredClone(f.account().inventory);
  for(const [i,s]of policy.skins.entries())assert.equal(f.service.purchase(f.p(),req(i,s.entitlementId)).receipt.debitedSaturnkens,s.price);
  const result=f.service.read(f.p(),{});assert.equal(result.entitlements.length,5);assert.equal(result.earnedSaturnkens,0);assert.equal(result.revision,15);
  assert.deepEqual(f.account().inventory,inventory);assert.equal(Object.hasOwn(f.account(),'paidSaturnkens'),false);
  const before=state(f);f.service.read(f.p(),{});assert.equal(state(f),before);
});
test('same request conflicts on another item; already-owned new request binds without a second debit',async t=>{
  const f=setup(t);await f.seed();f.service.purchase(f.p(),req());
  const saved=state(f);throws(()=>f.service.purchase(f.p(),req(1,policy.skins[2].entitlementId)),'skin_purchase_conflict');assert.equal(state(f),saved);
  const owned=f.service.purchase(f.p(),req(2));assert.equal(owned.status,'ALREADY_OWNED');assert.equal(owned.receipt.debitedSaturnkens,0);assert.equal(owned.revision,11);
  assert.equal(f.service.purchase(f.p(),req(2)).status,'ALREADY_APPLIED');assert.equal(f.account().earnedSaturnkens,160);
  throws(()=>f.service.purchase(f.p(),req(2,policy.skins[2].entitlementId)),'skin_purchase_conflict');
});
test('exact body rejects caller balance, trophies, target user, price, arrays, unknown items and wrong currency without mutation',async t=>{
  const f=setup(t);await f.seed();const before=state(f);
  for(const body of [null,[],{}, {...req(),price:1},{...req(),earnedSaturnkens:5000},{...req(),highestTrophies:1800},
    {...req(),userId:'ugs:Skin2'},{...req(),requestId:'short'},{...req(),requestId:'x'.repeat(101)},
    {...req(),requestId:'not permitted space'},{...req(),entitlementId:'skin:invented'},
    {...req(),currency:'Earthkens'},{...req(),currency:'Sunkens'},{...req(),currency:2},
    {...req(),currency:'paidSaturnkens'},{requestId:req().requestId,entitlementId:req().entitlementId}]) {
    throws(()=>f.service.purchase(f.p(),body),'invalid_skin_purchase');assert.equal(state(f),before);
  }
  throws(()=>f.service.read(f.p(),{userId:'ugs:Skin2'}),'invalid_skin_fields');assert.equal(state(f),before);
});
test('character, historical milestone and canonical balance are enforced; preview never grants ownership',async t=>{
  const f=setup(t);await f.seed({balance:39,highest:1799});
  const before=state(f);assert.deepEqual(f.service.read(f.p(),{}).entitlements,[]);assert.equal(state(f),before);
  throws(()=>f.service.purchase(f.p(),req(1,policy.skins[0].entitlementId)),'skin_trophy_milestone_required');
  throws(()=>f.service.purchase(f.p(),req()),'skin_insufficient_funds');assert.equal(state(f),before);
  f.edit(a=>{a.earnedSaturnkens=60;a.highestTrophies=1800;a.trophies=1200;});
  assert.equal(f.service.purchase(f.p(),req(1,policy.skins[0].entitlementId)).status,'COMMITTED');
  f.edit(a=>a.trophies=0);assert.equal(f.service.read(f.p(),{}).entitlements[0].id,'skin:pombu-dragon');
  f.restart();assert.equal(f.service.purchase(f.p(),req(1,policy.skins[0].entitlementId)).status,'ALREADY_APPLIED');
  await f.seed({n:2,characters:['flo']});throws(()=>f.service.purchase(f.p(2),req()),'skin_character_required');assert.equal(f.account(2).earnedSaturnkens,200);
});
test('unrecognized or expired principals fail closed and cannot create an account',async t=>{
  const f=setup(t);await f.seed();const before=state(f);
  for(const p of [null,{id:'ugs:Skin1',expiresAt:100000},{id:'other',expiresAt:999999},{id:'ugs:Skin1',expiresAt:Infinity}])
    throws(()=>f.service.purchase(p,req()),'unauthorized');
  throws(()=>f.service.purchase(f.p(9),req()),'canonical_profile_migration_required');assert.equal(state(f),before);
});
test('revision overflow and unsafe canonical values fail with no debit, entitlement or receipt',async t=>{
  const f=setup(t);await f.seed();f.edit(a=>a.revision=Number.MAX_SAFE_INTEGER);let before=state(f);
  throws(()=>f.service.purchase(f.p(),req()),'ledger_overflow');assert.equal(state(f),before);
  f.edit(a=>{a.revision=10;a.earnedSaturnkens=Number.MAX_SAFE_INTEGER+1;});before=state(f);
  throws(()=>f.service.purchase(f.p(),req()),'invalid_legacy_baseline');assert.equal(state(f),before);
});
test('store capacity exhaustion cannot leave a partial purchase',async t=>{
  const f=setup(t);await f.seed();const before=state(f);
  f.store.maxRows=f.store.usage().rows+1;
  throws(()=>f.service.purchase(f.p(),req()),'durable_storage_capacity');assert.equal(state(f),before);
  f.store.maxRows=10000;assert.equal(f.service.purchase(f.p(),req()).status,'COMMITTED');assert.equal(f.account().earnedSaturnkens,160);
});
test('per-account permanent cap survives restart, reserves five purchases and always resolves existing retries',async t=>{
  const f=setup(t);await f.seed({balance:240});await f.seed({n:2});
  assert.equal(policy.maxRequestsPerAccount,65);assert.equal(policy.maxAlreadyOwnedRequests,60);
  f.service.purchase(f.p(),req());
  for(let i=0;i<60;i++)assert.equal(f.service.purchase(f.p(),req(100+i)).status,'ALREADY_OWNED');
  let before=state(f);throws(()=>f.service.purchase(f.p(),req(999)),'skin_request_limit');assert.equal(state(f),before);
  // The historical 60 no-op allowance remains; the fifth item gets an additional reserved slot.
  for(const [i,skin]of policy.skins.entries())if(i!==3)assert.equal(f.service.purchase(f.p(),req(200+i,skin.entitlementId)).status,'COMMITTED');
  const count=()=>f.store.entries('migration').filter(([k])=>k.startsWith(ns+'request:ugs:Skin1:')).length;
  assert.equal(count(),65);assert.equal(f.account().earnedSaturnkens,0);f.restart();before=state(f);
  for(let i=0;i<20;i++)throws(()=>f.service.purchase(f.p(),req(1000+i)),'skin_request_limit');
  assert.equal(count(),65);assert.equal(state(f),before);
  assert.equal(f.service.purchase(f.p(),req()).status,'ALREADY_APPLIED');
  assert.equal(f.service.purchase(f.p(),req(100)).status,'ALREADY_APPLIED');
  assert.equal(f.service.purchase(f.p(),req(200,policy.skins[0].entitlementId)).status,'ALREADY_APPLIED');
  assert.equal(state(f),before);throws(()=>f.service.purchase(f.p(),req(100,policy.skins[0].entitlementId)),'skin_purchase_conflict');
  assert.equal(f.service.purchase(f.p(2),req()).status,'COMMITTED');assert.equal(count(),65);
});
for(const failure of ['receipt','debit','entitlement'])test(`SQLite abort at ${failure} rolls back the whole purchase and retry commits once`,async t=>{
  const f=setup(t);await f.seed();const before=state(f);
  const table=failure==='debit'?'pm_accounts':'pm_migration';
  const condition=failure==='debit'?"NEW.id='ugs:Skin1' AND json_extract(NEW.value,'$.revision')=11":
    `NEW.id LIKE '${ns}${failure==='receipt'?'request':'entitlement'}:%'`;
  // Actual SQLite trigger, not an in-memory store/atomicity double.
  f.store.db.exec(`CREATE TRIGGER injected_abort BEFORE ${failure==='debit'?'UPDATE':'INSERT'} ON ${table} WHEN ${condition} BEGIN SELECT RAISE(ABORT,'injected_disk_failure'); END;`);
  assert.throws(()=>f.service.purchase(f.p(),req()),/injected_disk_failure/);assert.equal(state(f),before);
  f.store.db.exec('DROP TRIGGER injected_abort');f.restart();
  assert.equal(f.service.purchase(f.p(),req()).status,'COMMITTED');assert.equal(f.service.purchase(f.p(),req()).status,'ALREADY_APPLIED');
  assert.equal(f.account().earnedSaturnkens,160);assert.equal(f.service.read(f.p(),{}).entitlements.length,1);
});
test('two independent SQLite connections serialize duplicate and competing purchases',async t=>{
  const f=setup(t);await f.seed({balance:40});const second=new MatchSQLiteStore(f.file);
  // Sequential independent connections complement the overlapping worker race below.
  try {
    const other=new CharacterSkinCommerce(second,{profiles:new CanonicalProfiles(second,{now:()=>100000})});
    assert.equal(f.service.purchase(f.p(),req()).status,'COMMITTED');assert.equal(other.purchase(f.p(),req()).status,'ALREADY_APPLIED');
    throws(()=>other.purchase(f.p(),req(2,policy.skins[2].entitlementId)),'skin_insufficient_funds');assert.equal(f.account().earnedSaturnkens,0);
  } finally {second.close();}
});
async function race(file,bodies) {
  const signal=new SharedArrayBuffer(4),workers=[];
  try {
    const pending=bodies.map(body=>{
      let ready;
      const readyPromise=new Promise(resolve=>ready=resolve);
      const worker=new Worker(`
        const {workerData:d,parentPort}=require('node:worker_threads');
        (async()=>{
          const {MatchSQLiteStore}=await import(d.storeUrl),{CanonicalProfiles}=await import(d.profilesUrl),{CharacterSkinCommerce}=await import(d.serviceUrl);
          const store=new MatchSQLiteStore(d.file);
          try {
            const service=new CharacterSkinCommerce(store,{profiles:new CanonicalProfiles(store,{now:()=>100000})});
            parentPort.postMessage({ready:true});Atomics.wait(new Int32Array(d.signal),0,0);
            try {parentPort.postMessage({result:service.purchase({id:'ugs:Skin1',expiresAt:999999},d.body)});}
            catch(e){parentPort.postMessage({fault:e.code??e.message});}
          } finally {store.close();}
        })().catch(e=>{throw e;});`,{eval:true,workerData:{file,body,signal,
          storeUrl:new URL('../rooms/persistent-match-sqlite.mjs',import.meta.url).href,
          profilesUrl:new URL('./canonical-profile.mjs',import.meta.url).href,
          serviceUrl:new URL('./character-skin-commerce.mjs',import.meta.url).href}});
      workers.push(worker);
      let message;
      const done=new Promise((resolve,reject)=>{
        worker.on('message',m=>{if(m.ready)ready();else message=m;});
        worker.on('error',e=>{ready();reject(e);});
        worker.on('exit',code=>{ready();if(code||!message)reject(Error('race_worker_failed'));else resolve(message);});
      });
      return {readyPromise,done};
    });
    await Promise.all(pending.map(p=>p.readyPromise));Atomics.store(new Int32Array(signal),0,1);Atomics.notify(new Int32Array(signal),0);
    return await Promise.all(pending.map(p=>p.done));
  } finally {await Promise.all(workers.map(w=>w.terminate()));}
}
test('overlapping real SQLite worker retries debit once and competing items cannot overdraw',async t=>{
  const f=setup(t);await f.seed({balance:40});
  const duplicate=await race(f.file,[req(),req()]);
  assert.deepEqual(duplicate.map(r=>r.result?.status).sort(),['ALREADY_APPLIED','COMMITTED']);
  assert.equal(f.account().earnedSaturnkens,0);assert.equal(f.service.read(f.p(),{}).entitlements.length,1);
  // Separate account store for the distinct-item race so no spent balance is restored.
  const g=setup(t);await g.seed({balance:40});
  const competing=await race(g.file,[req(),req(2,policy.skins[2].entitlementId)]);
  assert.equal(competing.filter(r=>r.result?.status==='COMMITTED').length,1);
  assert.equal(competing.filter(r=>r.fault==='skin_insufficient_funds').length,1);
  assert.equal(g.account().earnedSaturnkens,0);assert.equal(g.service.read(g.p(),{}).entitlements.length,1);
});
test('technical pruning retains skin namespace; immutable receipts cannot be rewritten',async t=>{
  const f=setup(t);await f.seed();f.service.purchase(f.p(),req());
  const pair=f.store.entries('migration').find(([k])=>k.startsWith(ns+'entitlement:'));
  throws(()=>f.store.set('migration',pair[0],{...pair[1],debitedSaturnkens:0}),'immutable_record_conflict');
  f.store.prune(10**12);f.restart();assert.equal(f.service.read(f.p(),{}).entitlements.length,1);
});
test('detached ownership receipt corruption is detected instead of granting free use',async t=>{
  const f=setup(t);await f.seed();f.service.purchase(f.p(),req());
  // Deliberate disk-corruption fixture bypasses the immutable API.
  const pair=f.store.entries('migration').find(([k])=>k.startsWith(ns+'request:'));
  f.store.db.prepare('DELETE FROM pm_migration WHERE id=?').run(pair[0]);
  throws(()=>f.service.read(f.p(),{}),'skin_ledger_corrupt');
});


for(const index of [0,4])test(`premium skin ${index} requires exactly 60 and retries never debit again`,async t=>{
  const f=setup(t);await f.seed({balance:59});const skin=policy.skins[index],request=req(400+index,skin.entitlementId),before=state(f);
  throws(()=>f.service.purchase(f.p(),request),'skin_insufficient_funds');assert.equal(state(f),before);
  f.edit(a=>a.earnedSaturnkens=60);const result=f.service.purchase(f.p(),request);
  assert.equal(result.receipt.policy,policy.id);assert.equal(result.receipt.debitedSaturnkens,60);assert.equal(result.earnedSaturnkens,0);
  throws(()=>f.service.validateReceipt({...result.receipt,debitedSaturnkens:40},f.p().id),'skin_ledger_corrupt');
  f.restart();const saved=state(f);assert.equal(f.service.purchase(f.p(),request).status,'ALREADY_APPLIED');assert.equal(state(f),saved);
});
for(const index of [0,4])test(`historical premium skin ${index} receipt stays 40 without rewriting or surcharge`,async t=>{
  const f=setup(t);await f.seed({balance:100});const skin=policy.skins[index],request=req(500+index,skin.entitlementId),user=f.p().id;
  const receipt={schema:1,policy:policy.legacyId,userId:user,requestId:request.requestId,entitlementId:skin.entitlementId,
    characterId:skin.characterId,currency:'Saturnkens',debitedSaturnkens:40,profileRevision:11,earnedSaturnkensAfter:60,
    highestTrophiesAtPurchase:1800,createdAt:100000,status:'COMMITTED'};
  f.store.atomic(()=>{const a=f.account();a.revision=11;a.earnedSaturnkens=60;f.store.set('accounts',user,a);
    f.store.set('migration',ns+'request:'+user+':'+request.requestId,receipt);
    f.store.set('migration',ns+'entitlement:'+user+':'+skin.entitlementId,receipt);});
  f.restart();const before=state(f);const replay=f.service.purchase(f.p(),request);
  assert.equal(replay.status,'ALREADY_APPLIED');assert.deepEqual(replay.receipt,receipt);assert.equal(state(f),before);
  const owned=f.service.purchase(f.p(),req(600+index,skin.entitlementId));
  assert.equal(owned.status,'ALREADY_OWNED');assert.equal(owned.receipt.debitedSaturnkens,0);assert.equal(f.account().earnedSaturnkens,60);
});
