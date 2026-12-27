import test from 'node:test';import assert from 'node:assert/strict';
import {createHash} from 'node:crypto';import {mkdtempSync,rmSync} from 'node:fs';import {tmpdir} from 'node:os';import {join} from 'node:path';
import {CanonicalProfiles,legacyProposalHash} from './canonical-profile.mjs';
import {legacyNativeTypes,parseLegacyJson} from './legacy-recognized-state.mjs';
import {canonicalCatalogue as catalogue} from './canonical-catalogue.mjs';
import {MatchSQLiteStore} from '../rooms/persistent-match-sqlite.mjs';
import {persistentMatchHandler} from '../rooms/persistent-match-http.mjs';
import {MatchLifecycle} from '../rooms/match-lifecycle.mjs';
// Synthetic structural fixtures only. No phone archive, real identity or inferred
// verified result. Native/Unity semantic replay is not executed by this suite.
const stamp='2026-12-10T12:34:56.1234567Z',ticks='639009668961234567',sha=v=>createHash('sha256').update(v).digest('hex');
const clone=structuredClone,enc=v=>new TextEncoder().encode(v),serialize=JSON.stringify;
function empty(type){if(type.endsWith('[]')||type.startsWith('List<'))return [];if(type==='string')return '';if(type==='bool')return false;
  if(legacyNativeTypes[type])return Object.fromEntries(legacyNativeTypes[type].map(([k,t])=>[k,legacyNativeTypes[t]?null:k.endsWith('UtcTicks')?'0':empty(t)]));return 0;}
const record=(type,values)=>({...empty(type),...values});
function envelope(v){const Payload=typeof v==='string'?v:serialize(v);return serialize({Version:1,Payload,Sha256:sha(Payload).toUpperCase()});}
function nativeSerialize(v){return serialize(v).replace(/("[A-Za-z]*UtcTicks":)"(\d+)"/g,'$1$2');}
function baseState(n=1){
  const profileId=n.toString(16).padStart(32,'0'),g=empty('LocalGuestProfile');
  Object.assign(g,{Version:17,ProfileKind:'local-guest',ProfileId:profileId,Revision:83,CollectionMode:1,EconomyConfigVersion:1,
    StarterSelections:[{ReceiptId:'starter:v2',TimestampUtc:stamp,Deck:{Monster:'bugaloo',Whelps:['atori','bugui','blotan']}}],OnboardingStage:0});
  for(const c of ['flo','kayon','popow'])g.CharacterUnlocks.push({ReceiptId:'synthetic:unlock:'+c,CharacterId:c,TimestampUtc:stamp,Source:0});
  const ability=catalogue.units.find(u=>u.id==='bugaloo').abilityIds[0];
  g.AbilityUnlocks=[{ReceiptId:'synthetic:ability',CharacterId:'bugaloo',AbilityId:ability,TimestampUtc:stamp,Source:0}];
  const wallet=(Id,Kind,Amounts,extra={})=>record('GuestWalletEvent',{Id,SourceId:'synthetic:earned',TimestampUtc:stamp,Kind,Amounts,...extra});
  g.WalletEvents=[wallet('synthetic:credit',0,[{Currency:0,Amount:1000},{Currency:1,Amount:2000},{Currency:2,Amount:300}]),
    wallet('map-buy:synthetic',4,[{Currency:2,Amount:-20}],{SourceId:'approved-premium-maps-2026-11-24',MapId:'lounge'}),
    wallet('skin-buy:synthetic_request_0001',7,[{Currency:2,Amount:-40}],{SourceId:'approved-character-skins-v2-2026-12-10',CharacterId:'bugaloo',SkinId:'skin:bugrum-santa-claus',SkinProfileId:profileId}),
    wallet('daily-gift:2026-12-09',0,[{Currency:0,Amount:20}],{SourceId:'daily-gift:synthetic-daily'})];
  g.TrophyLadder=record('TrophyLadderState',{Version:3,PlayerId:profileId,PolicySignature:'A'.repeat(64),Revision:1,CurrentTrophies:600,HighestTrophies:900,
    Matches:[{Receipt:record('TrophyMatchReceipt',{PlayerId:profileId,OpponentPlayerId:'synthetic:bot',MatchId:'synthetic:local-match',EligibilityEvidenceId:'synthetic:local-evidence',SourceModeId:'local-bot',Outcome:1,Eligibility:3}),DifferenceBandIndex:0,StageId:'synthetic:stage',AppliedDelta:0,TrophiesAfter:600}]});
  const config=record('GuestPouchRoomConfiguration',{Version:1,ApprovalId:'synthetic:old-pouch',ResourceTableId:'synthetic:resources',Resources:[{Currency:0,Amount:20,Chances:10000}]});
  const pouch=(Id,SlotIndex,extra={})=>record('GuestPouchInstance',{Id,MatchId:'synthetic:victory:'+Id,Day:'2026-12-10',SlotIndex,Kind:1,CharacterRoll:-1,ResourceRoll:1500,EronyaWeight:3,LegacyWeight:1,Configuration:clone(config),...extra});
  g.PouchRoomDay='2026-12-10';g.PouchRoomLastMutationUtc=stamp;
  // Acquisition ordinals 15/16 are legal after resets, and are not visible slots.
  g.Pouches=[pouch('synthetic:pouch:closed',15),pouch('synthetic:pouch:opened',16)];
  g.PouchRoomActiveIds=g.Pouches.map(p=>p.Id);
  g.PouchVictories=g.Pouches.map(p=>record('GuestPouchVictoryReceipt',{MatchId:p.MatchId,SourceModeId:'local-bot',CompletedUtc:stamp,RecordedUtc:stamp,Day:p.Day,PouchId:p.Id,Status:1}));
  g.PouchOpenings=[record('GuestPouchOpenReceipt',{RequestId:'synthetic:open',PouchId:g.Pouches[1].Id,TimestampUtc:stamp,RewardKind:0,Amounts:[{Currency:0,Amount:20}]})];
  g.PouchRoomResetPreparations=[{RequestId:'synthetic:reset',PreparedUtc:stamp,OpenedPouchIds:[g.Pouches[1].Id]}];
  g.PouchRoomResets=[{RequestId:'synthetic:reset',ProviderId:'synthetic-provider',RewardReceiptId:'synthetic:ad',TimestampUtc:stamp,RemovedPouchIds:[g.Pouches[1].Id]}];
  g.PouchRoomActiveIds=[g.Pouches[0].Id];
  g.ProgressionClaims=[record('GuestProgressionClaim',{MilestoneId:'road-v1-0050',TimestampUtc:stamp,PouchId:'synthetic:road-pouch',RewardVersion:1})];
  g.ProgressionPouches=[record('GuestProgressionPouch',{Id:'synthetic:road-pouch',MilestoneId:'road-v1-0050',WorldId:'naturalis',ClaimedUtc:stamp,Kind:1,CharacterRoll:1200,ResourceRoll:1000,EronyaWeight:3,LegacyWeight:1,Configuration:clone(config)})];
  g.TutorialPouches=[record('GuestTutorialPouch',{Id:'synthetic:tutorial-pouch',ClaimedUtc:stamp,OpenedUtc:stamp,CharacterId:'flo',ResourceRoll:0,Configuration:clone(config)})];
  g.TutorialMenuVisits=['synthetic:menu'];g.TutorialMachineReceiptId='synthetic:tutorial-machine';g.ProgressionTutorialVisitedUtc=stamp;
  const table=record('GuestEconomyTable',{Id:'general',Weights:[1000,1000,1000,1000,3000,3000,0],AmountWeights:[2500,2500,2500,2500],SoftAmounts:[10,20,30,40],SaturnAmounts:[0,0,0,0],SaturnCost:10,EarthCost:2000,SunCost:2000,Machine:false,ForSale:true});
  const closed=pouch('synthetic:economy-pouch',0,{CharacterRoll:5000,CharacterOrder:['flo']});
  g.EconomyPouches=[{SourceId:'synthetic:reward-source',AcquiredUtc:stamp,Instance:closed,Table:table,Pool:[{Id:'flo',Category:0}]}];
  g.EconomyRewardReceipts=[{SourceId:'synthetic:reward-source',Signature:'b'.repeat(64),TimestampUtc:stamp,ConfigSignature:'c'.repeat(64),ConfigVersion:1,Amounts:[],PouchIds:[closed.Id]}];
  g.DailyGiftPlans=[{Ordinal:1,ProductId:'faction',WorldId:'naturalis',PreparedUtc:stamp}];
  g.DailyGiftReceipts=[record('GuestDailyGiftReceipt',{Ordinal:1,RewardVersion:2,TimestampUtc:stamp,EconomyRewardId:'synthetic:reward-source',ProductId:'faction',WorldId:'naturalis',ReachedWorldIds:['naturalis']})];
  g.Challenges=[{StartsUtcTicks:ticks,Progress:{ChallengeId:'synthetic:challenge',ProfileId:profileId,LastMutationUtcTicks:ticks,Attempts:[{EntryId:'synthetic:entry',Payment:0,EnteredUtcTicks:ticks,Matches:[{Id:'synthetic:challenge-match',Won:true,StartedUtcTicks:ticks,CompletedUtcTicks:ticks}]}],ClaimedWins:[1]},
    Admissions:[{EntryId:'synthetic:entry',FailedEntryId:'',ProviderId:'',RewardReceiptId:'',Kind:0}],AdPreparations:[{RequestId:'synthetic:ad-prep',ChallengeId:'synthetic:challenge',FailedEntryId:'synthetic:entry',PreparedUtcTicks:ticks}]}];
  const machineId='synthetic:machine',definition={MachineId:machineId,CharacterId:'bugaloo',CatalogVersion:1,Rewards:[{RewardId:'character',Kind:0,AbilityId:''},
    ...catalogue.units.find(u=>u.id==='bugaloo').abilityIds.map((AbilityId,i)=>({RewardId:'ability:'+i,Kind:1,AbilityId})),...Array.from({length:10},(_,i)=>({RewardId:'resource:'+i,Kind:2,AbilityId:''}))]};
  g.VendingMachines=[{Configuration:{ApprovalId:'synthetic:machine-policy',EnabledForLocalPlay:true,Cost:{Currency:0,Amount:20},Definition:definition,
    Policy:{PolicyId:'synthetic:machine-policy',Version:1,CharacterChanceByDraw:Array(14).fill(0.1),RewardWeights:definition.Rewards.map(r=>({RewardId:r.RewardId,Weight:1}))},
    Packages:Array.from({length:10},(_,i)=>({RewardId:'resource:'+i,Amounts:[{Currency:0,Amount:i+1}]}))},
    State:{MachineId:machineId,CatalogSignature:'d'.repeat(64),CatalogVersion:1,Revision:0,DrawCount:0,CharacterAcquiredAtDraw:0,ClaimedRewardIds:['character'],Receipts:[]}}];
  const deck={Monster:'bugaloo',Whelps:['blotan','atori','bugui',null,null,null,null]};
  return {schema:1,guest:g,dailyGifts:{Version:1,Kind:'local-player-daily-gifts',ProfileId:profileId,Receipts:[{Day:'2026-12-09',TableId:'synthetic-daily',Currency:0,Amount:20}]},
    progressRecord:{Version:1,Revision:9,ProgressJson:serialize({Version:1,Level:4,Experience:55,Unlocks:['synthetic:unlock'],CompletedMatches:['synthetic:local-match']}),OriginalLegacyJson:'{}'},
    deckRecord:{Version:4,Revision:12,DecksJson:serialize({Active:2,Decks:[clone(deck),clone(deck),clone(deck),{Monster:'',Whelps:[]},{Monster:'',Whelps:[]}]}),OriginalLegacyJson:'{}',OriginalLegacyMonster:'bugaloo',OriginalLegacyWhelps:['atori','bugui','blotan'],
      StarterApplications:[{ProfileId:profileId,ReceiptId:'starter:v2',MonsterId:'bugaloo',WhelpIds:['atori','bugui','blotan'],Revision:1}],InventoryProfileId:profileId},
    preferences:[{Key:'monster-pouch.map-skin',Value:'casino-night'},{Key:'monster-pouch.lobby-style',Value:'synthetic:style'}]};
}
function baseline(state){const g=state.guest,s=g.StarterSelections[0],owned=[...new Set([s.Deck.Monster,...s.Deck.Whelps,...g.CharacterUnlocks.map(r=>r.CharacterId)])].sort(),access=new Map(),b=[0,0,0];
  for(const w of g.WalletEvents)for(const a of w.Amounts)b[a.Currency]+=a.Amount;
  for(const r of g.AbilityUnlocks){if(!access.has(r.CharacterId))access.set(r.CharacterId,[]);access.get(r.CharacterId).push(r.AbilityId);}
  const p=JSON.parse(state.progressRecord.ProgressJson);return {trophies:g.TrophyLadder.CurrentTrophies,highestTrophies:g.TrophyLadder.HighestTrophies,earthkens:b[0],sunkens:b[1],earnedSaturnkens:b[2],revision:g.Revision,
    inventory:{characterIds:owned,abilityAccess:{unrestricted:false,entries:[...access].sort().map(([characterId,abilityIds])=>({characterId,abilityIds:abilityIds.sort()}))}},progress:{level:p.Level,experience:p.Experience,unlocks:p.Unlocks,completedMatches:p.CompletedMatches}};}
async function pack(state=baseState(),n=1,{backupMutate,outerMutate}={}){
  const user='SyntheticUser'+n,play='SyntheticPlay'+n,profileId=state.guest.ProfileId;
  const makeFile=(Path,Payload)=>{const Text=envelope(Payload);return {Path,Text,Sha256:sha(Text).toUpperCase()};};
  const backup={Version:1,Kind:'eronya-untrusted-offline-backup',UgsPlayerId:user,PlayGamesPlayerId:play,LocalProfileId:profileId,CreatedUtc:stamp,
    Files:[makeFile('GuestProfile/guest-profile.json',nativeSerialize(state.guest)),makeFile('PlayerProgress/progress.json',state.progressRecord),makeFile('PlayerDecks/decks.json',state.deckRecord)],Preferences:state.preferences};
  if(state.dailyGifts)backup.Files.push(makeFile('PlayerDailyGifts/'+profileId+'.json',state.dailyGifts));
  backupMutate?.(backup);let raw=envelope(backup);if(outerMutate)raw=outerMutate(raw);const archive=enc(raw);
  const p={schema:2,source:'owner-approved-legacy',userId:'ugs:'+user,profileId,sourceRevision:state.guest.Revision,archiveSha256:sha(archive),archiveBytes:archive.length,catalogueSha256:catalogue.catalogueSha256,baseline:baseline(state),legacyState:clone(state)};
  const a={id:'synthetic:approval:'+n,policy:'eronya-legacy-recognition-v2',proposalSha256:await legacyProposalHash(p)};
  return {p,a,e:{archive,verifiedUgsPlayerId:user,verifiedPlayGamesPlayerId:play}};
}
function setup(t,{durable=false,options={}}={}){let now=100000;const dir=durable?mkdtempSync(join(tmpdir(),'eronya-full-state-')):null,file=dir?join(dir,'state.sqlite'):':memory:';let store=new MatchSQLiteStore(file,options),profiles=new CanonicalProfiles(store,{now:()=>now});
  t.after(()=>{store.close();if(dir)rmSync(dir,{recursive:true});});return {get store(){return store;},get profiles(){return profiles;},p:id=>({id,expiresAt:now+999999}),now:()=>now,restart(){store.close();store=new MatchSQLiteStore(file,options);profiles=new CanonicalProfiles(store,{now:()=>now});}};}
const importOne=(f,b)=>f.profiles.importApprovedLegacy(b.p,b.a,b.e);
const reapprove=async b=>{b.a.proposalSha256=await legacyProposalHash(b.p);return b;};

test('full structural archive preserves each economic section, source ordinals, exact ticks and separate selections',async t=>{
  const f=setup(t),b=await pack();await importOne(f,b);const out=f.profiles.read(f.p(b.p.userId),{}),r=out.legacyRecognition.rights;
  assert.equal(out.schema,2);assert.equal(f.store.get('accounts',b.p.userId).canonicalProfileSchema,1);assert.equal(out.selectedLoadout,null);
  assert.deepEqual(r.machines,b.p.legacyState.guest.VendingMachines);assert.deepEqual(r.economy.pouches,b.p.legacyState.guest.EconomyPouches);
  assert.deepEqual(r.progression.claims,b.p.legacyState.guest.ProgressionClaims);assert.deepEqual(r.gifts.receipts,b.p.legacyState.guest.DailyGiftReceipts);
  assert.deepEqual(r.pouchRoom.resetPreparations,b.p.legacyState.guest.PouchRoomResetPreparations);assert.equal(r.pouchRoom.pouches[0].SlotIndex,15);
  assert.equal(r.challenges[0].StartsUtcTicks,ticks);assert.equal(r.challenges[0].Progress.Attempts[0].Matches[0].CompletedUtcTicks,ticks);
  assert.deepEqual(r.premiumMapIds,['lounge']);assert.deepEqual(r.characterSkinIds,['skin:bugrum-santa-claus']);
  assert.equal(out.legacyRecognition.selections.preferences[0].Value,'casino-night');assert.equal(out.legacyRecognition.competitiveHistoryVerified,false);
  assert.equal(f.store.entries('matches').length,0);assert.equal(f.store.entries('receipts').length,0);
  // Recognition never creates a COMMITTED entitlement in the skin commerce namespace.
  assert.equal(f.store.entries('migration').length,1);assert.equal(f.store.get('accounts',b.p.userId).earnedSaturnkens,240);
  assert.deepEqual(JSON.parse(out.legacyRecognition.selections.deckRecord.DecksJson).Decks[0].Whelps,['blotan','atori','bugui',null,null,null,null]);
  out.legacyRecognition.rights.machines.length=0;assert.equal(f.profiles.read(f.p(b.p.userId),{}).legacyRecognition.rights.machines.length,1);
});
test('SQLite restart and exact reimport preserve subsequent balance/revision and recognized starting rights',async t=>{
  const f=setup(t,{durable:true}),b=await pack();const first=await importOne(f,b);const a=f.store.get('accounts',b.p.userId);a.earthkens-=100;a.revision++;f.store.set('accounts',b.p.userId,a);f.restart();
  assert.deepEqual(await importOne(f,b),first);assert.deepEqual(f.store.get('accounts',b.p.userId),a);
  assert.equal(f.profiles.read(f.p(b.p.userId),{}).legacyRecognition.rights.economy.pouches.length,1);
  const altered=clone(b);altered.p.legacyState.preferences[0].Value='lounge';await reapprove(altered);
  await assert.rejects(importOne(f,altered),/legacy_archive_state_mismatch/);
});
test('exact approval covers rights, identity, archive and policy; missing evidence never defaults to v1',async t=>{
  const f=setup(t);
  for(const change of [b=>b.a.proposalSha256='0'.repeat(64),b=>b.a.policy='eronya-legacy-recognition-v1',b=>b.a.extra=true,b=>b.e.verifiedUgsPlayerId='AnotherUser',b=>b.e.verifiedPlayGamesPlayerId='AnotherPlay',b=>b.e.archive[0]^=1,b=>b.p.archiveBytes++,b=>b.p.archiveSha256='a'.repeat(64),b=>b.p.legacyState.guest.PouchRoomActiveIds=[],b=>b.p.legacyState.guest.Pouches[0].ResourceRoll=2000]){
    const b=await pack();change(b);await assert.rejects(importOne(f,b));assert.equal(f.store.get('accounts',b.p.userId),null);assert.equal(f.store.entries('migration').length,0);}
  const b=await pack();await assert.rejects(f.profiles.importApprovedLegacy(b.p,b.a),/private_legacy_evidence_required/);
});
test('strict shapes, unsupported versions, unknown fields, unsafe values and duplicate economic records fail closed',async t=>{
  const f=setup(t);
  const mutations=[s=>s.guest.Copies=8,s=>delete s.guest.EconomyPouches,s=>s.guest.Version=18,s=>s.guest.DevelopmentMode=1,s=>s.guest.CharacterUnlocks[0].Source=4,
    s=>s.guest.VendingMachines[0].State.Unknown=true,s=>s.guest.WalletEvents.push(clone(s.guest.WalletEvents[0])),s=>s.guest.Pouches.push(clone(s.guest.Pouches[0])),
    s=>s.guest.PouchRoomActiveIds.push(s.guest.PouchRoomActiveIds[0]),s=>s.guest.PouchRoomActiveIds=['unknown:pouch'],s=>s.guest.EconomyPouches[0].Pool[0].Id='unknown-character',
    s=>s.guest.ProgressionClaims.push(clone(s.guest.ProgressionClaims[0])),s=>s.guest.Challenges[0].Progress.ProfileId='f'.repeat(32),s=>s.guest.Challenges[0].StartsUtcTicks='6390096689612345680',
    s=>s.guest.Challenges[0].Progress.Attempts[0].Matches.push(clone(s.guest.Challenges[0].Progress.Attempts[0].Matches[0])),s=>s.guest.Pouches[0].CharacterRoll=10000];
  for(const mutate of mutations){const s=baseState();mutate(s);const b=await pack(s);await assert.rejects(importOne(f,b));assert.equal(f.store.entries('accounts').length,0);assert.equal(f.store.entries('migration').length,0);}
  const unsafe=await pack();unsafe.p.baseline.earthkens=Number.MAX_SAFE_INTEGER+1;
  await assert.rejects(reapprove(unsafe),/legacy_number_not_js_safe/);await assert.rejects(importOne(f,unsafe));
  assert.equal(f.store.entries('accounts').length,0);assert.equal(f.store.entries('migration').length,0);
  for(const mutate of [p=>p.baseline.earnedSaturnkens++,p=>p.sourceRevision++,p=>p.legacyState.schema=2,p=>p.legacyState.preferences[0].Value='x'.repeat(4097)]){
    const b=await pack();mutate(b.p);await reapprove(b);await assert.rejects(importOne(f,b));}
});
test('public preference cannot grant map/skin, receipts need debit+profile and gifts need wallet sync',async t=>{
  const f=setup(t);
  for(const mutate of [s=>s.guest.WalletEvents[1].Amounts=[{Currency:0,Amount:-20}],s=>s.guest.WalletEvents[2].SkinProfileId='f'.repeat(32),
    s=>s.guest.WalletEvents[2].Amounts=[{Currency:2,Amount:-39}],s=>s.dailyGifts.Receipts[0].Amount++,s=>s.guest.EconomyRewardReceipts[0].PouchIds=['unarchived:pouch']]){
    const s=baseState();mutate(s);const b=await pack(s);await assert.rejects(importOne(f,b));}
  const s=baseState();s.guest.WalletEvents=s.guest.WalletEvents.filter(w=>![4,7].includes(w.Kind));const b=await pack(s);await importOne(f,b);
  assert.deepEqual(f.profiles.read(f.p(b.p.userId),{}).legacyRecognition.rights.premiumMapIds,[]);
  assert.deepEqual(f.profiles.read(f.p(b.p.userId),{}).legacyRecognition.rights.characterSkinIds,[]);
});
test('duplicate source/profile/archive cannot mint a second canonical account; existing account also rejects',async t=>{
  const f=setup(t),b=await pack();await importOne(f,b);
  const sameProfile=await pack(clone(b.p.legacyState),2);await assert.rejects(importOne(f,sameProfile),/legacy_source_already_claimed/);
  const sameArchive=await pack(baseState(2),2);sameArchive.p.archiveSha256=b.p.archiveSha256;await reapprove(sameArchive);await assert.rejects(importOne(f,sameArchive),/legacy_archive_hash_mismatch/);
  const c=await pack(baseState(3),3);f.store.set('accounts',c.p.userId,{revision:1});await assert.rejects(importOne(f,c),/account_exists/);
  assert.equal(f.store.get('accounts','ugs:SyntheticUser2'),null);
});
test('same proposal is idempotent but different approved archive or approval id conflicts',async t=>{
  const f=setup(t),b=await pack();await importOne(f,b);const c=await pack();c.a.id='another:approval';await assert.rejects(importOne(f,c),/migration_conflict/);
  const reordered=clone(b);reordered.a={proposalSha256:b.a.proposalSha256,policy:b.a.policy,id:b.a.id};assert.deepEqual(await importOne(f,reordered),f.store.get('migration',b.p.userId));
  const s=baseState();s.preferences[0].Value='lounge';const d=await pack(s);await assert.rejects(importOne(f,d),/migration_conflict/);
});
test('rollback is atomic on second write fault, storage capacity and write-budget failures',async t=>{
  const f=setup(t),b=await pack();const real=f.store.set.bind(f.store);let writes=0;
  f.store.set=(table,id,v)=>{if(++writes===2)throw Error('injected_second_write');return real(table,id,v);};
  await assert.rejects(importOne(f,b),/injected_second_write/);assert.equal(f.store.entries('accounts').length,0);assert.equal(f.store.entries('migration').length,0);
  f.store.set=real;await importOne(f,b);assert.equal(f.store.entries('accounts').length,1);
  for(const options of [{maxBytes:1000},{maxDailyRowsWritten:1}]){const g=setup(t);Object.assign(g.store,options);g.store.writeBudget=null;await assert.rejects(importOne(g,await pack(baseState(2),2)));assert.equal(g.store.entries('accounts').length,0);assert.equal(g.store.entries('migration').length,0);}
});
test('v1 compatibility preserves exact old read wire and does not invent any missing rights',async t=>{
  const f=setup(t),b=await pack();b.p.schema=1;delete b.p.legacyState;b.a.policy='eronya-legacy-recognition-v1';await reapprove(b);
  await f.profiles.importApprovedLegacy(b.p,b.a);const view=f.profiles.read(f.p(b.p.userId),{});
  assert.equal(view.schema,1);assert.equal(Object.hasOwn(view,'legacyRecognition'),false);assert.equal(Object.hasOwn(f.store.get('accounts',b.p.userId),'legacyRecognitionSchema'),false);
  await assert.rejects(importOne(f,await pack()),/migration_conflict/);
});
test('read is authenticated and owner scoped; no HTTP import/recognition route or public grant exists',async t=>{
  const f=setup(t),b=await pack();await importOne(f,b);
  const coordinator={now:f.now,run:async(p,action,body)=>{if(action==='progress')return f.profiles.read(p,body);throw Error('unexpected');}};
  const handler=persistentMatchHandler({coordinator,verify:async()=>f.p(b.p.userId)});
  const call=(route,body={})=>handler(new Request('https://synthetic.invalid/v2/match/'+route,{method:'POST',headers:{Authorization:'Bearer synthetic','Content-Type':'application/json'},body:serialize(body)}));
  assert.equal((await call('progress')).status,200);assert.equal((await call('progress',{userId:'ugs:AnotherUser'})).status,400);
  for(const route of ['importApprovedLegacy','legacy/import','legacy-recognition','progress/import'])assert.equal((await call(route,b.p)).status,404);
  assert.throws(()=>f.profiles.read(f.p('ugs:AnotherUser'),{}),/canonical_profile_migration_required/);assert.throws(()=>f.profiles.read({id:b.p.userId,expiresAt:0},{}),/unauthorized/);
  assert.equal(f.store.entries('accounts').length,1);assert.equal(f.store.entries('receipts').length,0);
});
test('archive parser rejects duplicates, unknown files/traversal, checksum corruption and exact state omissions',async t=>{
  const f=setup(t);
  for(const backupMutate of [b=>b.Files[0].Path='../GuestProfile/guest-profile.json',b=>b.Files.push(clone(b.Files[0])),b=>b.Files[0].Sha256='A'.repeat(64),b=>b.Files[0].Text+=' ',b=>b.Files.splice(0,1),b=>b.extra=true]){
    const b=await pack(baseState(),1,{backupMutate});await assert.rejects(importOne(f,b));}
  const b=await pack(baseState(),1,{outerMutate:raw=>raw.replace('"Version":1','"Version":1,"Version":1')});await assert.rejects(importOne(f,b),/duplicate_or_unsafe_legacy_key/);
  assert.throws(()=>parseLegacyJson('{"x":{"a":1,"a":2}}'),/duplicate_or_unsafe_legacy_key/);
  assert.throws(()=>parseLegacyJson('{"__proto__":{}}'),/duplicate_or_unsafe_legacy_key/);
  assert.throws(()=>parseLegacyJson('{"x":1e400}'),/invalid_legacy_number/);
  assert.equal(parseLegacyJson('{"n":639009668961234567}').n,ticks);
});
test('absence of gift file and release DevelopmentMode is explicit, while marker/account mismatch fails',async t=>{
  const f=setup(t),s=baseState();s.dailyGifts=null;delete s.guest.DevelopmentMode;const b=await pack(s);await importOne(f,b);
  assert.equal(f.profiles.read(f.p(b.p.userId),{}).legacyRecognition.rights.gifts.legacyDaily,null);
  const a=f.store.get('accounts',b.p.userId);a.legacyMigration='0'.repeat(64);f.store.set('accounts',b.p.userId,a);assert.throws(()=>f.profiles.read(f.p(b.p.userId),{}),/legacy_recognition_corrupt/);
});
test('a present gift file with null Payload cannot masquerade as an absent gift store',async t=>{
  const f=setup(t),s=baseState();s.dailyGifts=null;
  const b=await pack(s,1,{backupMutate:backup=>{const Text=envelope('null');backup.Files.push({Path:'PlayerDailyGifts/'+backup.LocalProfileId+'.json',Text,Sha256:sha(Text).toUpperCase()});}});
  await assert.rejects(importOne(f,b),/legacy_gifts_binding/);assert.equal(f.store.entries('accounts').length,0);
});
test('first-week map requires the complete receipt sequence and selections cannot supply a missing day',async t=>{
  const f=setup(t),s=baseState();
  for(let day=1;day<=7;day++)s.guest.WalletEvents.push(record('GuestWalletEvent',{Id:'first-week:v1:day:'+day,SourceId:'first-week:v3',TimestampUtc:stamp,Kind:6,Amounts:[],MapId:day===7?'classic':''}));
  const b=await pack(s);await importOne(f,b);assert.deepEqual(f.profiles.read(f.p(b.p.userId),{}).legacyRecognition.rights.firstWeek,{claimedDays:7,classicMapOwned:true});
  const other=baseState(2);other.guest.WalletEvents.push(record('GuestWalletEvent',{Id:'first-week:v1:day:7',SourceId:'first-week:v3',TimestampUtc:stamp,Kind:6,Amounts:[],MapId:'classic'}));
  await assert.rejects(importOne(f,await pack(other,2)),/legacy_first_week_binding/);
});
test('economic unsafe Int64 cannot be converted into a tick string; exact DateTime ticks include zero and MaxValue',async t=>{
  const f=setup(t),s=baseState();s.guest.Challenges[0].StartsUtcTicks='3155378975999999999';s.guest.Challenges[0].Progress.LastMutationUtcTicks='0';
  const b=await pack(s);await importOne(f,b);assert.equal(f.profiles.read(f.p(b.p.userId),{}).legacyRecognition.rights.challenges[0].StartsUtcTicks,'3155378975999999999');
  const c=await pack(baseState(2),2);c.p.legacyState.guest.WalletEvents[0].Amounts[0].Amount='9007199254740992';await reapprove(c);await assert.rejects(importOne(f,c),/unsafe_legacy_number/);
});
test('missing recognition marker fails instead of silently projecting a v2 account as v1',async t=>{
  const f=setup(t),b=await pack();await importOne(f,b);const account=f.store.get('accounts',b.p.userId);delete account.legacyRecognitionSchema;f.store.set('accounts',b.p.userId,account);
  assert.throws(()=>f.profiles.read(f.p(b.p.userId),{}),/legacy_recognition_corrupt/);
});
test('proposal/evidence mutation during await cannot alter committed account or approval',async t=>{
  const f=setup(t),b=await pack();const task=importOne(f,b);b.p.baseline.earthkens=999999;b.p.userId='ugs:Attacker';b.a.id='changed';b.e.archive.fill(0);
  const stored=await task;assert.equal(stored.userId,'ugs:SyntheticUser1');assert.equal(stored.baseline.earthkens,1020);assert.equal(stored.approval.id,'synthetic:approval:1');
});
test('existing server settlement updates v2 maximum trophies and current balances without altering recognized rights',async t=>{
  const f=setup(t),a=await pack(),b=await pack(baseState(2),2);await importOne(f,a);await importOne(f,b);
  const life=new MatchLifecycle(f.store,{now:f.now}),reservation={matchId:'a'.repeat(32),epoch:'synthetic-epoch',users:[a.p.userId,b.p.userId],protocol:'synthetic-v26',content:catalogue.catalogueSha256,rules:'ranked-v5',seed:17};
  life.reserve(reservation);f.store.transaction(s=>{s.matches[reservation.matchId].startedAt=f.now();s.matches[reservation.matchId].phase='active';s.accounts[a.p.userId].trophies=895;});
  f.store.transaction(s=>life.finish(s,s.matches[reservation.matchId],'completed',a.p.userId,f.now()));
  const after=f.profiles.read(f.p(a.p.userId),{});assert.equal(after.highestTrophies,925);assert.equal(after.earthkens,1040);assert.equal(after.earnedSaturnkens,240);
  assert.equal(after.legacyRecognition.rights.localTrophyState.CurrentTrophies,600);assert.equal(after.legacyRecognition.rights.walletReceipts[0].Amounts[0].Amount,1000);
  await importOne(f,a);assert.equal(f.profiles.read(f.p(a.p.userId),{}).highestTrophies,925);
});

// R2: proposal domain is Unicode scalar text, while the binary encoder remains
// unit-preserving. These are real importer transactions against synthetic SQLite.
function unicodeNoRows(f){for(const table of ['accounts','migration','matches','receipts'])assert.equal(f.store.entries(table).length,0,table);}
async function unicodeReject(f,b,pattern=/invalid_legacy_unicode/){
  const original=new Uint8Array(b.e.archive),proposal=serialize(b.p),approval=serialize(b.a);
  await assert.rejects(importOne(f,b),pattern);unicodeNoRows(f);
  assert.deepEqual(b.e.archive,original);assert.equal(serialize(b.p),proposal);assert.equal(serialize(b.a),approval);
}
function unicodeSource(layer,value){
  const options={backupMutate:backup=>{
    const changeFile=(path,recordChange,envelopeChange=()=>{},fileChange=()=>{})=>{
      const file=backup.Files.find(f=>f.Path===path),env=JSON.parse(file.Text),record=JSON.parse(env.Payload);
      recordChange(record);env.Payload=serialize(record);env.Sha256=sha(env.Payload).toUpperCase();envelopeChange(env);
      file.Text=serialize(env);file.Sha256=sha(file.Text).toUpperCase();fileChange(file);
    };
    switch(layer){
      case 'backup-key':backup[value]=true;break;
      case 'backup-value':backup.UnicodeProbe=value;break;
      case 'preference':backup.Preferences[0].Value=value;break;
      case 'preference-key':backup.Preferences[0].Key=value;break;
      case 'file-key':changeFile('PlayerDecks/decks.json',()=>{},()=>{},f=>f[value]=true);break;
      case 'file-value':changeFile('PlayerDecks/decks.json',()=>{},()=>{},f=>f.UnicodeProbe=value);break;
      case 'envelope-key':changeFile('PlayerDecks/decks.json',()=>{},e=>e[value]=true);break;
      case 'envelope-value':changeFile('PlayerDecks/decks.json',()=>{},e=>e.UnicodeProbe=value);break;
      case 'guest':changeFile('GuestProfile/guest-profile.json',r=>r.PouchRoomDay=value);break;
      case 'guest-key':changeFile('GuestProfile/guest-profile.json',r=>r[value]=true);break;
      case 'deck':changeFile('PlayerDecks/decks.json',r=>r.OriginalLegacyMonster=value);break;
      case 'whelps':changeFile('PlayerDecks/decks.json',r=>r.OriginalLegacyWhelps=[value]);break;
      case 'progress-record':changeFile('PlayerProgress/progress.json',r=>r.OriginalLegacyJson=value);break;
      case 'progress-json':case 'progress-key':changeFile('PlayerProgress/progress.json',r=>{const p=JSON.parse(r.ProgressJson);p[layer==='progress-key'?value:'UnicodeProbe']=layer==='progress-key'?true:value;r.ProgressJson=serialize(p);});break;
      case 'decks-json':case 'decks-key':changeFile('PlayerDecks/decks.json',r=>{const p=JSON.parse(r.DecksJson);p[layer==='decks-key'?value:'UnicodeProbe']=layer==='decks-key'?true:value;r.DecksJson=serialize(p);});break;
      case 'gift':changeFile('PlayerDailyGifts/'+backup.LocalProfileId+'.json',r=>r.UnicodeProbe=value);break;
      case 'gift-key':changeFile('PlayerDailyGifts/'+backup.LocalProfileId+'.json',r=>r[value]=true);break;
      case 'outer-key':case 'outer-value':break;
      default:throw Error(layer);
    }
  }};
  if(layer.startsWith('outer-'))options.outerMutate=raw=>{const out=JSON.parse(raw);out[layer==='outer-key'?value:'UnicodeProbe']=layer==='outer-key'?true:value;return serialize(out);};
  return options;
}
test('R2 source layers reject isolated high/low and malformed combinations with coherent checksums, zero rows and original intact',async t=>{
  const f=setup(t),layers=['outer-key','outer-value','backup-key','backup-value','preference','preference-key','file-key','file-value','envelope-key','envelope-value','guest','guest-key','deck','whelps','progress-record','progress-json','progress-key','decks-json','decks-key','gift','gift-key'];
  let rejected=0;
  for(const bad of ['\ud800','\udc00','\ud800X\udc00','\ud800\ud800','\udc00\ud800'])for(const layer of layers){
    const b=await pack(baseState(),1,unicodeSource(layer,bad));
    // All checksum strings are recomputed by the fixture writer. No malformed
    // Unicode is silently normalized in source, approval or proposal.
    const outer=JSON.parse(new TextDecoder().decode(b.e.archive)),backup=JSON.parse(outer.Payload);
    assert.equal(sha(outer.Payload).toUpperCase(),outer.Sha256);
    for(const file of backup.Files){assert.equal(sha(file.Text).toUpperCase(),file.Sha256);const e=JSON.parse(file.Text);assert.equal(sha(e.Payload).toUpperCase(),e.Sha256);}
    await unicodeReject(f,b);rejected++;
  }
  assert.equal(rejected,105);
});
test('R2 malformed proposal strings, keys and embedded JSON reject before commit with exact synthetic approval',async t=>{
  const f=setup(t);let rejected=0;
  for(const bad of ['\ud800','\udc00','\ud800X\udc00','\ud800\ud800','\udc00\ud800'])for(const change of [
    s=>s.deckRecord.OriginalLegacyMonster=bad,s=>s.deckRecord.OriginalLegacyWhelps=[null,bad],s=>s.preferences[0].Value=bad,
    s=>s.guest.PouchRoomDay=bad,s=>s.guest[bad]=true,s=>s.preferences[0][bad]=true,
    s=>{const d=JSON.parse(s.deckRecord.DecksJson);d[bad]=true;s.deckRecord.DecksJson=serialize(d);},
    s=>{const p=JSON.parse(s.progressRecord.ProgressJson);p.UnicodeProbe=bad;s.progressRecord.ProgressJson=serialize(p);},
    s=>s.dailyGifts[bad]=true]){
    const b=await pack();change(b.p.legacyState);await reapprove(b);await unicodeReject(f,b);rejected++;
  }
  assert.equal(rejected,45);
});
test('R2 parser validates decoded values and keys without rejecting paired emoji, literal U+FFFD, accents, null or backslash-u text',()=>{
  for(const bad of ['\ud800','\udc00','\ud800X\udc00','\udc00\ud800']){
    assert.throws(()=>parseLegacyJson(serialize({value:bad})),/invalid_legacy_unicode/);
    assert.throws(()=>parseLegacyJson(serialize({[bad]:null})),/invalid_legacy_unicode/);
  }
  for(const value of ['\ud83d\ude00','\ufffd','Eroñya e\u0301','\\uD800','\\uDC00',null]){
    assert.deepEqual(parseLegacyJson(serialize({value})),{value});
    if(value!==null)assert.equal(parseLegacyJson(serialize({[value]:true}))[value],true);
  }
  assert.equal(parseLegacyJson('{"v":"\\uD83D\\uDE00"}').v,'😀');
  assert.equal(parseLegacyJson('{"v":"\\\\uD800"}').v,'\\uD800');
});
test('R2 complete valid Unicode source and proposal import/read exact text, nulls and historical literal JSON without converting backslashes',async t=>{
  for(const [n,value] of ['😀','literal �','Eroñya e\u0301','literal \\uD800 and \\uDC00'].entries()){
    const f=setup(t),s=baseState(n+1);s.deckRecord.OriginalLegacyMonster=value;s.deckRecord.OriginalLegacyWhelps=[null,value];
    s.deckRecord.OriginalLegacyJson='{"historical":"\\uD800"}';s.preferences[0].Value=value;
    const b=await pack(s,n+1),original=new Uint8Array(b.e.archive);await importOne(f,b);const dto=f.profiles.read(f.p(b.p.userId),{});
    assert.equal(dto.legacyRecognition.selections.deckRecord.OriginalLegacyMonster,value);
    assert.deepEqual(dto.legacyRecognition.selections.deckRecord.OriginalLegacyWhelps,[null,value]);
    assert.equal(dto.legacyRecognition.selections.deckRecord.OriginalLegacyJson,s.deckRecord.OriginalLegacyJson);
    assert.equal(dto.legacyRecognition.selections.preferences[0].Value,value);assert.deepEqual(b.e.archive,original);
  }
});
test('R2 transport rejects UTF8 encoding of a raw isolated surrogate with zero rows',async t=>{
  const f=setup(t),b=await pack();b.e.archive=new Uint8Array([0x7b,0x22,0x76,0x22,0x3a,0x22,0xed,0xa0,0x80,0x22,0x7d]);
  b.p.archiveBytes=b.e.archive.length;b.p.archiveSha256=sha(b.e.archive);await reapprove(b);
  await unicodeReject(f,b,/invalid_legacy_utf8/);
});
