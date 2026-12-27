import test from 'node:test';import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';import {tmpdir} from 'node:os';import {join} from 'node:path';
import {CanonicalProfiles,legacyProposalHash} from './canonical-profile.mjs';
import {canonicalCatalogue as catalogue} from './canonical-catalogue.mjs';
import {coordinatorMatchProviders} from './coordinator-match-providers.mjs';
import {MatchSQLiteStore} from '../rooms/persistent-match-sqlite.mjs';
import {PersistentMatchCoordinator} from '../rooms/persistent-match-coordinator.mjs';
import {persistentMatchHandler} from '../rooms/persistent-match-http.mjs';
const versions={protocol:'mp-2026-12-02-v24-covered-rounds',content:catalogue.catalogueSha256,rules:'ranked-v5'};
const pins={...versions,...catalogue,clockPolicy:'bo5-clock-10ms-v1'};
const hero=catalogue.units.find(u=>u.isMonster),whelps=catalogue.units.filter(u=>!u.isMonster).slice(0,3).map(u=>u.id);
function proposal(n=1){const characterIds=[hero.id,...whelps].sort(),entries=characterIds.map(id=>({characterId:id,abilityIds:catalogue.units.find(u=>u.id===id).abilityIds.slice(0,1)})).filter(e=>e.abilityIds.length);
 return {schema:1,source:'owner-approved-legacy',userId:'ugs:Legacy'+n,profileId:'legacy-fixture-'+n,sourceRevision:19,archiveSha256:String(n).padStart(64,'0'),archiveBytes:25000,catalogueSha256:catalogue.catalogueSha256,
 baseline:{trophies:600,highestTrophies:900,earthkens:137,sunkens:249,earnedSaturnkens:11,revision:19,inventory:{characterIds,abilityAccess:{unrestricted:false,entries}},progress:{level:4,experience:55,unlocks:['legacy.unlock'],completedMatches:['legacy.match']}}};}
async function approval(p){return {id:'approved-fixture-'+p.userId,policy:'eronya-legacy-recognition-v1',proposalSha256:await legacyProposalHash(p)};}
function setup(t,{durable=false}={}){
 const dir=durable?mkdtempSync(join(tmpdir(),'eronya-profile-')):null,file=dir?join(dir,'profile.sqlite'):':memory:';
 let now=100000,store=new MatchSQLiteStore(file),profiles=new CanonicalProfiles(store,{now:()=>now});
 t.after(()=>{store.close();if(dir)rmSync(dir,{recursive:true});});
 return {get store(){return store;},get profiles(){return profiles;},now:()=>now,advance:ms=>now+=ms,p:id=>({id,expiresAt:now+3600000}),
 restart(){store.close();store=new MatchSQLiteStore(file);profiles=new CanonicalProfiles(store,{now:()=>now});}};
}
async function migrate(f,n=1){const p=proposal(n),a=await approval(p);await f.profiles.importApprovedLegacy(p,a);return {p,a};}
function select(f,id='ugs:Legacy1',revision=19,ids=whelps){return f.profiles.select(f.p(id),{revision,catalogueSha256:catalogue.catalogueSha256,monsterId:hero.id,whelpIds:ids});}
function providers(f){return {...coordinatorMatchProviders(f.store,pins,{now:f.now}),
 sealJournal:async({journal})=>({...journal,clockPolicy:'bo5-clock-10ms-v1'}),
 // Explicit double, never proof of hosted/native simulation.
 verify:async()=>{throw Error('simulation_not_exercised_in_profile_tests');}};}
function engine(f){return new PersistentMatchCoordinator(f.store,{now:f.now,versions,providers:providers(f)});}
const reserve={matchId:'a'.repeat(32),epoch:'profile-epoch',users:['ugs:Legacy1','ugs:Legacy2'],...versions,seed:17};

test('private legacy recognition requires approval of exact proposal and never labels client data verified',async t=>{
 const f=setup(t),p=proposal(),a=await approval(p);
 await assert.rejects(f.profiles.importApprovedLegacy(p,{...a,proposalSha256:'b'.repeat(64)}),/exact_legacy_approval_required/);
 await assert.rejects(f.profiles.importApprovedLegacy({...p,source:'verified-canonical-backup'},a),/legacy_proposal_required/);
 assert.equal(f.store.get('accounts',p.userId),null);
 const receipt=await f.profiles.importApprovedLegacy(p,a);assert.equal(receipt.source,'owner-approved-legacy');assert.equal(receipt.archiveSha256,p.archiveSha256);
 assert.deepEqual(f.profiles.read(f.p(p.userId),{}).progress,p.baseline.progress);
});
test('same import after a reward and SQLite restart preserves current balances and original recognition',async t=>{
 const f=setup(t,{durable:true}),{p,a}=await migrate(f);
 const account=f.store.get('accounts',p.userId);account.earthkens+=20;account.sunkens+=20;account.trophies+=30;account.revision++;
 f.store.set('accounts',p.userId,account);f.restart();
 const again=await f.profiles.importApprovedLegacy(p,a);assert.equal(again.baseline.earthkens,137);
 assert.deepEqual(f.store.get('accounts',p.userId),account);
 const changed=structuredClone(p);changed.baseline.earthkens=999;
 await assert.rejects(f.profiles.importApprovedLegacy(changed,await approval(changed)),/migration_conflict/);
});
test('same archive or original profile cannot create another canonical account',async t=>{
 const f=setup(t);await migrate(f);
 for(const key of ['profileId','archiveSha256']){const p=proposal(2);p[key]=proposal()[key];await assert.rejects(f.profiles.importApprovedLegacy(p,await approval(p)),/legacy_source_already_claimed/);}
 assert.equal(f.store.get('accounts','ugs:Legacy2'),null);
});
test('missing balances, unsafe Int64 and legacy unrestricted grants fail without defaults',async t=>{
 const f=setup(t);
 for(const mutate of [p=>delete p.baseline.sunkens,p=>p.baseline.earthkens=Number.MAX_SAFE_INTEGER+1,p=>p.baseline.inventory.abilityAccess.unrestricted=true,p=>p.baseline.highestTrophies=100]){
 const p=proposal();mutate(p);await assert.rejects(f.profiles.importApprovedLegacy(p,await approval(p)));assert.equal(f.store.get('accounts',p.userId),null);}
});
test('unknown, duplicate or unowned permanent abilities cannot enter the canonical inventory',async t=>{
 const f=setup(t);
 for(const mutate of [p=>p.baseline.inventory.characterIds.push('invented'),p=>p.baseline.inventory.characterIds.push(hero.id),p=>p.baseline.inventory.abilityAccess.entries=[{characterId:hero.id,abilityIds:['invented']}],p=>p.baseline.inventory.abilityAccess.entries=[{characterId:catalogue.units.find(u=>!p.baseline.inventory.characterIds.includes(u.id)).id,abilityIds:['invented']}]]){
 const p=proposal();mutate(p);await assert.rejects(f.profiles.importApprovedLegacy(p,await approval(p)),/invalid_canonical_inventory/);}
});
test('owned loadout preserves whelp order, requires all available slots and idempotently retries',async t=>{
 const f=setup(t);await migrate(f);const order=[...whelps].reverse(),first=select(f,undefined,19,order);
 assert.deepEqual(first.selectedLoadout.selection.whelpIds,order);assert.equal(first.revision,20);
 assert.deepEqual(select(f,undefined,19,order),first);
 assert.throws(()=>select(f,undefined,19,whelps),/profile_revision_conflict/);
 assert.throws(()=>select(f,undefined,20,[whelps[0]]),/incomplete_loadout/);
 assert.throws(()=>select(f,undefined,20,[whelps[0],whelps[0],whelps[1]]),/unowned_or_invalid_loadout/);
 assert.equal(f.profiles.read(f.p('ugs:Legacy1'),{}).earnedSaturnkens,11);
});
test('loadout cannot change after entering queue or reserving a duel',async t=>{
 const f=setup(t);await migrate(f);await migrate(f,2);select(f);select(f,'ugs:Legacy2');const e=engine(f);
 const c=await e.run(f.p('ugs:Legacy1'),'queue/challenge',{});await e.run(f.p('ugs:Legacy1'),'queue/activate',{requestId:'a',nonce:c.nonce});
 assert.throws(()=>select(f,undefined,20,[...whelps].reverse()),/loadout_locked/);
 e.life.reserve(reserve);await e.prepare(reserve.matchId);
 assert.throws(()=>select(f,'ugs:Legacy2',20,[...whelps].reverse()),/loadout_locked/);
});
test('queue uses same canonical inventory, server reservation and actual WSS binding with no invented Relay code',async t=>{
 const f=setup(t);await migrate(f);await migrate(f,2);select(f);select(f,'ugs:Legacy2');const e=engine(f);let result;
 for(const id of reserve.users){const c=await e.run(f.p(id),'queue/challenge',{}),a=await e.run(f.p(id),'queue/activate',{requestId:'a',nonce:c.nonce});
 result=await e.run(f.p(id),'queue/queue',{activationId:a.activationId,requestId:'q',seq:1,mode:'ranked',region:'beta-fixed',latencyMs:20,...versions});}
 assert.equal(result.state,'reserved');const m=f.store.get('matches',result.matchId),b=f.store.get('bindings',result.matchId);
 assert.equal(b.transport,'coordinator-wss');assert.equal(b.relayCode,undefined);assert.equal(m.relayCode,undefined);
 const boot=await e.run(f.p('ugs:Legacy1'),'bootstrap',{matchId:result.matchId,epoch:result.epoch});
 assert.deepEqual(boot.preparation.loadouts.find(l=>l.userId==='ugs:Legacy1'),f.profiles.loadout('ugs:Legacy1'));assert.equal(boot.preparation.loadouts[0].abilityAccess.unrestricted,false);
 const saved=f.store.get('accounts','ugs:Legacy1');saved.inventory.abilityAccess.entries=[];f.store.set('accounts','ugs:Legacy1',saved);
 assert.deepEqual((await e.run(f.p('ugs:Legacy1'),'bootstrap',{matchId:result.matchId,epoch:result.epoch})).preparation,boot.preparation);
});
test('unselected or unrecognized accounts cannot enter ranked and no zero profile is created',async t=>{
 const f=setup(t);await migrate(f);const e=engine(f);
 const c=await e.run(f.p('ugs:Legacy1'),'queue/challenge',{});
 await assert.rejects(e.run(f.p('ugs:Legacy1'),'queue/activate',{requestId:'a',nonce:c.nonce}),/canonical_loadout_required/);
 assert.throws(()=>f.profiles.read(f.p('ugs:Missing'),{}),/canonical_profile_migration_required/);assert.equal(f.store.get('accounts','ugs:Missing'),null);
});
test('forged transport cannot replace WSS binding and catalogue pins fail closed',async t=>{
 const f=setup(t);await migrate(f);await migrate(f,2);select(f);select(f,'ugs:Legacy2');const e=engine(f);e.life.reserve(reserve);
 e.p.verifyReservation=async()=>({...reserve,transport:'coordinator-wss',allocationId:'coordinator-'+reserve.matchId,relayCode:'ABC123',checkedAt:f.now()});
 await assert.rejects(e.prepare(reserve.matchId),/verified_relay_seats_required/);assert.equal(f.store.get('bindings',reserve.matchId),null);
 assert.throws(()=>coordinatorMatchProviders(f.store,{...pins,catalogueSha256:'f'.repeat(64)}),/canonical_catalogue_pin_mismatch/);
});
test('progress is owner only, no public import exists and reads do not mutate presence or revision',async t=>{
 const f=setup(t);await migrate(f);await migrate(f,2);const e=engine(f),handler=persistentMatchHandler({coordinator:e,verify:async()=>f.p('ugs:Legacy1')});
 const request=(action,body)=>handler(new Request('https://fixture.invalid/v2/match/'+action,{method:'POST',headers:{Authorization:'Bearer fixture','Content-Type':'application/json'},body:JSON.stringify(body)}));
 const before=JSON.stringify(f.store.entries('accounts'));const response=await request('progress',{});assert.equal(response.status,200);assert.equal((await response.json()).userId,'ugs:Legacy1');
 assert.equal((await request('progress',{userId:'ugs:Legacy2'})).status,400);
 assert.equal((await request('importApprovedLegacy',proposal())).status,404);assert.equal(JSON.stringify(f.store.entries('accounts')),before);
 assert.throws(()=>f.profiles.read({id:'ugs:Legacy1',expiresAt:f.now()},{}),/unauthorized/);
});
test('canonical settlement retains maximum trophies and free Saturnkens; receipt projection reveals own award only',async t=>{
 const f=setup(t);await migrate(f);await migrate(f,2);select(f);select(f,'ugs:Legacy2');const e=engine(f);e.life.reserve(reserve);await e.prepare(reserve.matchId);
 f.store.transaction(s=>{s.matches[reserve.matchId].startedAt=f.now();s.matches[reserve.matchId].phase='active';s.accounts['ugs:Legacy1'].trophies=895;});
 f.store.transaction(s=>e.life.finish(s,s.matches[reserve.matchId],'completed','ugs:Legacy1',f.now()));
 const a=f.profiles.read(f.p('ugs:Legacy1'),{matchId:reserve.matchId,epoch:reserve.epoch}),b=f.profiles.read(f.p('ugs:Legacy2'),{});
 assert.equal(a.trophies,925);assert.equal(a.highestTrophies,925);assert.equal(a.earthkens,157);assert.equal(a.sunkens,269);assert.equal(a.earnedSaturnkens,11);
 assert.equal(b.highestTrophies,900);assert.equal(b.earthkens,137);assert.equal(a.receipt.awards.length,1);assert.equal(a.receipt.awards[0].userId,a.userId);
 assert.throws(()=>f.profiles.read(f.p('ugs:Third'),{matchId:reserve.matchId,epoch:reserve.epoch}),/receipt_not_found/);
 const before=f.store.get('accounts',a.userId);f.store.transaction(s=>e.life.finish(s,s.matches[reserve.matchId],'completed','ugs:Legacy1',f.now()));assert.deepEqual(f.store.get('accounts',a.userId),before);
});
test('revision exhaustion rolls back both accounts and settlement atomically',async t=>{
 const f=setup(t);await migrate(f);await migrate(f,2);select(f);select(f,'ugs:Legacy2');const e=engine(f);e.life.reserve(reserve);
 f.store.transaction(s=>{s.matches[reserve.matchId].startedAt=f.now();s.accounts['ugs:Legacy2'].revision=Number.MAX_SAFE_INTEGER;});
 const before=JSON.stringify(f.store.entries('accounts'));
 assert.throws(()=>f.store.transaction(s=>e.life.finish(s,s.matches[reserve.matchId],'completed','ugs:Legacy1',f.now())),/ledger_overflow/);
 assert.equal(JSON.stringify(f.store.entries('accounts')),before);assert.equal(f.store.archivedReceipt(reserve.matchId),null);
});
