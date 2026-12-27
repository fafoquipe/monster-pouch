import {createHash} from 'node:crypto';
import {legacyNativeTypes} from './legacy-recognized-state.mjs';
import {legacyProposalHash} from './canonical-profile.mjs';
import {canonicalCatalogue as catalogue} from './canonical-catalogue.mjs';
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

export {baseState,pack,catalogue};
