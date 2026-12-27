import {MatchFault} from '../rooms/match-lifecycle.mjs';
// Private migration schema, pinned to the serialized v17 guest and current backup.
// Source-native names/records retain acquisition policies and replay guards. This
// is owner recognition, never a verified historical server result or paid ledger.
const types = /* NATIVE_TYPES: v17 explicit source fields */ {
  "LocalGuestProfile":[["DevelopmentMode","DevelopmentAccountMode"],["DailyGiftReceipts","List<GuestDailyGiftReceipt>"],["EconomyConfigVersion","int"],["EconomyPouches","List<GuestEconomyPouch>"],["EconomyOpenings","List<GuestPouchOpenReceipt>"],["EconomyRewardReceipts","List<GuestEconomyRewardReceipt>"],["DailyGiftPlans","List<GuestDailyGiftPlan>"],["AbilityUnlocks","List<GuestAbilityUnlockReceipt>"],["Challenges","List<GuestChallengeCycle>"],["CollectionMode","GuestCollectionMode"],["CharacterUnlocks","List<GuestCharacterUnlockReceipt>"],["Version","int"],["ProfileKind","string"],["ProfileId","string"],["Revision","long"],["HasLegacyAccess","bool"],["StarterSelections","List<StarterSelection>"],["OnboardingStage","GuestOnboardingStage"],["CompletedTutorialModules","List<string>"],["QuickTutorialRewardOrder","List<string>"],["CompletedMiniTutorialModules","List<string>"],["PouchRoomDay","string"],["PouchVictories","List<GuestPouchVictoryReceipt>"],["Pouches","List<GuestPouchInstance>"],["PouchOpenings","List<GuestPouchOpenReceipt>"],["PouchRoomLastMutationUtc","string"],["PouchRoomActiveIds","List<string>"],["PouchRoomLegacyPendingIds","List<string>"],["PouchRoomResetPreparations","List<GuestPouchResetPreparation>"],["PouchRoomResets","List<GuestPouchResetReceipt>"],["ProgressionClaims","List<GuestProgressionClaim>"],["ProgressionPouches","List<GuestProgressionPouch>"],["ProgressionOpenings","List<GuestProgressionOpening>"],["ProgressionTutorialVisitedUtc","string"],["TrophyLadder","TrophyLadderState"],["TutorialPouches","List<GuestTutorialPouch>"],["TutorialMenuVisits","List<string>"],["TutorialMachineReceiptId","string"],["WalletEvents","List<GuestWalletEvent>"],["VendingMachines","List<GuestVendingMachine>"],["LegacySaturnMigration","GuestLegacySaturnMigration"]],
  "GuestDailyGiftReceipt":[["Ordinal","int"],["RewardVersion","int"],["TimestampUtc","string"],["EconomyRewardId","string"],["ProductId","string"],["WorldId","string"],["Amounts","PlayerMachineAmount[]"],["ReachedWorldIds","string[]"],["Pouch","GuestPouchInstance"],["OpenReceipt","GuestPouchOpenReceipt"]],
  "PlayerMachineAmount":[["Currency","PermanentCurrency"],["Amount","long"]],
  "GuestPouchInstance":[["Id","string"],["MatchId","string"],["Day","string"],["CharacterId","string"],["SlotIndex","int"],["Kind","GuestPouchKind"],["CharacterRoll","int"],["ResourceRoll","int"],["WorldId","string"],["BasicWorldIds","string[]"],["CharacterOrder","string[]"],["EconomyPool","GuestEconomyCharacter[]"],["GroupRoll","int"],["EronyaWeight","int"],["LegacyWeight","int"],["Configuration","GuestPouchRoomConfiguration"]],
  "GuestEconomyCharacter":[["Id","string"],["Category","int"]],
  "GuestPouchRoomConfiguration":[["EconomyTable","GuestEconomyTable"],["Version","int"],["BasicCharacterChanceBasisPoints","int"],["ApprovalId","string"],["ResourceTableId","string"],["Resources","GuestPouchResourceReward[]"]],
  "GuestEconomyTable":[["Id","string"],["Weights","int[]"],["AmountWeights","int[]"],["SoftAmounts","long[]"],["SaturnAmounts","long[]"],["SaturnCost","long"],["EarthCost","long"],["SunCost","long"],["Machine","bool"],["ForSale","bool"]],
  "GuestPouchResourceReward":[["Currency","PermanentCurrency"],["Amount","long"],["Chances","int"]],
  "GuestPouchOpenReceipt":[["RequestId","string"],["PouchId","string"],["TimestampUtc","string"],["CharacterId","string"],["RewardRulesVersion","int"],["RewardKind","GuestPouchRewardKind"],["CharacterOwnedBefore","bool"],["EligibleCharacterIds","string[]"],["Amounts","PlayerMachineAmount[]"]],
  "GuestEconomyPouch":[["SourceId","string"],["AcquiredUtc","string"],["Instance","GuestPouchInstance"],["Table","GuestEconomyTable"],["Pool","GuestEconomyCharacter[]"]],
  "GuestEconomyRewardReceipt":[["SourceId","string"],["Signature","string"],["TimestampUtc","string"],["ConfigSignature","string"],["ConfigVersion","int"],["Amounts","PlayerMachineAmount[]"],["PouchIds","string[]"]],
  "GuestDailyGiftPlan":[["Ordinal","int"],["ProductId","string"],["WorldId","string"],["PreparedUtc","string"]],
  "GuestAbilityUnlockReceipt":[["ReceiptId","string"],["CharacterId","string"],["AbilityId","string"],["TimestampUtc","string"],["Source","GuestUnlockSource"]],
  "GuestChallengeCycle":[["StartsUtcTicks","long"],["Progress","ChallengeProgress"],["Admissions","List<GuestChallengeAdmission>"],["AdPreparations","List<GuestChallengeAdPreparation>"]],
  "ChallengeProgress":[["ChallengeId","string"],["ProfileId","string"],["LastMutationUtcTicks","long"],["Attempts","List<ChallengeAttempt>"],["ClaimedWins","List<int>"]],
  "ChallengeAttempt":[["EntryId","string"],["Payment","ChallengeCurrency"],["EnteredUtcTicks","long"],["Matches","List<ChallengeMatchReceipt>"]],
  "ChallengeMatchReceipt":[["Id","string"],["Won","bool"],["StartedUtcTicks","long"],["CompletedUtcTicks","long"]],
  "GuestChallengeAdmission":[["EntryId","string"],["FailedEntryId","string"],["ProviderId","string"],["RewardReceiptId","string"],["Kind","GuestChallengeAdmissionKind"]],
  "GuestChallengeAdPreparation":[["RequestId","string"],["ChallengeId","string"],["FailedEntryId","string"],["PreparedUtcTicks","long"]],
  "GuestCharacterUnlockReceipt":[["ReceiptId","string"],["CharacterId","string"],["TimestampUtc","string"],["Source","GuestUnlockSource"]],
  "StarterSelection":[["ReceiptId","string"],["TimestampUtc","string"],["Deck","SavedDeck"]],
  "SavedDeck":[["Monster","string"],["Whelps","string[]"]],
  "GuestPouchVictoryReceipt":[["MatchId","string"],["SourceModeId","string"],["CompletedUtc","string"],["RecordedUtc","string"],["Day","string"],["PouchId","string"],["Status","GuestPouchRoomStatus"]],
  "GuestPouchResetPreparation":[["RequestId","string"],["PreparedUtc","string"],["OpenedPouchIds","string[]"]],
  "GuestPouchResetReceipt":[["RequestId","string"],["ProviderId","string"],["RewardReceiptId","string"],["TimestampUtc","string"],["RemovedPouchIds","string[]"]],
  "GuestProgressionClaim":[["MilestoneId","string"],["TimestampUtc","string"],["PouchId","string"],["RewardVersion","int"],["EconomyRewardId","string"],["RewardAmounts","PlayerMachineAmount[]"]],
  "GuestProgressionPouch":[["Id","string"],["MilestoneId","string"],["WorldId","string"],["ClaimedUtc","string"],["Kind","GuestRoadRewardKind"],["CharacterRoll","int"],["ResourceRoll","int"],["GroupRoll","int"],["EronyaWeight","int"],["LegacyWeight","int"],["CharacterOrder","string[]"],["BasicWorldIds","string[]"],["Configuration","GuestPouchRoomConfiguration"]],
  "GuestProgressionOpening":[["PouchId","string"],["TimestampUtc","string"],["CharacterId","string"],["RewardKind","GuestPouchRewardKind"],["EligibleCharacterIds","string[]"],["Amounts","PlayerMachineAmount[]"]],
  "TrophyLadderState":[["Version","int"],["PlayerId","string"],["PolicySignature","string"],["HistoricalPolicySignature","string"],["HistoricalMatchCount","long"],["HistoricalSegments","TrophyPolicySegment[]"],["Revision","long"],["CurrentTrophies","long"],["HighestTrophies","long"],["Matches","TrophyRecordedMatch[]"]],
  "TrophyPolicySegment":[["PolicySignature","string"],["EndMatchIndex","long"]],
  "TrophyRecordedMatch":[["Receipt","TrophyMatchReceipt"],["DifferenceBandIndex","int"],["StageId","string"],["AppliedDelta","long"],["TrophiesAfter","long"]],
  "TrophyMatchReceipt":[["PlayerId","string"],["OpponentPlayerId","string"],["MatchId","string"],["EligibilityEvidenceId","string"],["SourceModeId","string"],["PlayerTrophiesBefore","long"],["OpponentTrophiesBefore","long"],["Outcome","TrophyMatchOutcome"],["Eligibility","TrophyMatchEligibility"]],
  "GuestTutorialPouch":[["Id","string"],["ClaimedUtc","string"],["OpenedUtc","string"],["CharacterId","string"],["ResourceRoll","int"],["Configuration","GuestPouchRoomConfiguration"]],
  "GuestWalletEvent":[["Id","string"],["SourceId","string"],["TimestampUtc","string"],["Kind","GuestWalletEventKind"],["Amounts","PlayerMachineAmount[]"],["MachineId","string"],["MapId","string"],["SkinId","string"],["SkinProfileId","string"],["CharacterId","string"],["AbilityId","string"],["PermanentPolicyVersion","int"],["OwnershipBefore","MachineOwnership"],["Draw","MachineDrawReceipt"],["ShopReceipt","GuestShopReceipt"]],
  "MachineOwnership":[["CharacterOwned","bool"],["AbilityIds","string[]"]],
  "MachineDrawReceipt":[["RequestId","string"],["RewardId","string"],["MachineId","string"],["PolicyId","string"],["CatalogSignature","string"],["PolicySignature","string"],["CatalogVersion","int"],["PolicyVersion","int"],["DrawNumber","int"],["ExpectedRevision","long"],["Guarantee","MachineGuarantee"]],
  "GuestShopReceipt":[["Request","GuestShopRequest"],["Offer","GuestShopOffer"],["OfferSignature","string"],["EligibleCharacterIds","string[]"],["CharacterRoll","int"],["SelectionIndex","int"],["CharacterId","string"],["RewardAmounts","PlayerMachineAmount[]"],["RulesVersion","int"],["MachineAttemptInCycle","int"],["EconomyTypeRoll","int"],["GuaranteedCharacter","bool"],["Case","GuestPouchInstance"],["CaseOpening","GuestPouchOpenReceipt"]],
  "GuestShopRequest":[["RequestId","string"],["ProfileId","string"],["OfferId","string"],["CatalogueSignature","string"],["CaseRewardSignature","string"],["CatalogueVersion","int"],["ExpectedRevision","long"],["Payment","GuestShopPayment"]],
  "GuestShopOffer":[["Id","string"],["NameEs","string"],["NameEn","string"],["WorldId","string"],["Kind","GuestShopOfferKind"],["RequiredTrophies","int"],["CharacterChanceBasisPoints","int"],["MaximumCharacterPool","int"],["ProposedPityAfterAttempts","int"],["PityEnabled","bool"],["EarthCost","long"],["SunCost","long"],["SaturnCost","long"],["CharacterIds","string[]"],["CharacterCategories","int[]"],["EconomyTable","GuestEconomyTable"],["Resources","GuestShopResource[]"]],
  "GuestShopResource":[["Currency","PermanentCurrency"],["Amount","long"],["Weight","int"]],
  "GuestVendingMachine":[["Configuration","PlayerMachineConfiguration"],["State","MachineState"]],
  "PlayerMachineConfiguration":[["ApprovalId","string"],["EnabledForLocalPlay","bool"],["Cost","PlayerMachineAmount"],["Definition","MachineDefinition"],["Policy","MachinePolicy"],["Packages","PlayerMachinePackage[]"]],
  "MachineDefinition":[["MachineId","string"],["CharacterId","string"],["CatalogVersion","int"],["Rewards","MachineReward[]"]],
  "MachineReward":[["RewardId","string"],["Kind","MachineRewardKind"],["AbilityId","string"]],
  "MachinePolicy":[["PolicyId","string"],["Version","int"],["CharacterChanceByDraw","double[]"],["RewardWeights","MachineWeight[]"]],
  "MachineWeight":[["RewardId","string"],["Weight","double"]],
  "PlayerMachinePackage":[["RewardId","string"],["Amounts","PlayerMachineAmount[]"]],
  "MachineState":[["MachineId","string"],["CatalogSignature","string"],["CatalogVersion","int"],["Revision","long"],["DrawCount","int"],["CharacterAcquiredAtDraw","int"],["ClaimedRewardIds","List<string>"],["Receipts","List<MachineDrawReceipt>"]],
  "GuestLegacySaturnMigration":[["Initialized","bool"],["PolicyId","string"],["ProfileId","string"],["TimestampUtc","string"],["Snapshot","GuestLegacyDailySaturn[]"]],
  "GuestLegacyDailySaturn":[["Day","string"],["TableId","string"],["Amount","long"]],
  "DailyGiftAccount":[["Version","int"],["Kind","string"],["ProfileId","string"],["Receipts","List<DailyGiftReceipt>"]],
  "DailyGiftReceipt":[["Day","string"],["TableId","string"],["Currency","DailyGiftCurrency"],["Amount","int"]],
  "PlayerProgress":[["Version","int"],["Level","int"],["Experience","int"],["Unlocks","List<string>"],["CompletedMatches","List<string>"]]
};
const enums={PermanentCurrency:[0,1,2],DailyGiftCurrency:[0,1,2],DevelopmentAccountMode:[0],GuestCollectionMode:[1],
  GuestOnboardingStage:[0,1,2,3],GuestUnlockSource:[0,1,2,3,5,6],GuestWalletEventKind:[0,1,2,3,4,5,6,7],
  GuestPouchKind:[0,1,2,3,4],GuestPouchRewardKind:[0,1],GuestPouchRoomStatus:Array.from({length:22},(_,i)=>i),
  GuestRoadRewardKind:[0,1,2,3],GuestShopOfferKind:[0,1,2],GuestShopPayment:[0,1,2,3],
  MachineRewardKind:[0,1,2],MachineGuarantee:[0,1,2],ChallengeCurrency:[0,1,2],GuestChallengeAdmissionKind:[0,1,2],
  TrophyMatchOutcome:[0,1,2,3,4],TrophyMatchEligibility:[0,1,2,3]};
const fail=(code='invalid_legacy_state',status=400)=>{throw new MatchFault(status,code);};
const need=(ok,code)=>{if(!ok)fail(code);};
const bytes=v=>new TextEncoder().encode(v),json=JSON.stringify,copy=structuredClone;
const safe=v=>Number.isSafeInteger(v)&&v>=0;
const id=v=>typeof v==='string'&&/^[A-Za-z0-9_.:-]{1,160}$/.test(v)&&v!=='.'&&v!=='..';
const hash=v=>typeof v==='string'&&/^[a-f0-9]{64}$/.test(v);
export const LEGACY_STATE_MAX_BYTES=196608;
export const legacyNativeTypes=Object.freeze(copy(types));
export function legacyShape(v,keys){return !!v&&typeof v==='object'&&!Array.isArray(v)&&
  (Object.getPrototypeOf(v)===Object.prototype||Object.getPrototypeOf(v)===null)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));}
function equal(a,b){return json(stable(a))===json(stable(b));}
function stable(v){if(Array.isArray(v))return v.map(stable);if(v&&typeof v==='object')return Object.fromEntries(Object.keys(v).sort().map(k=>[k,stable(v[k])]));return v;}
async function digest(v){return [...new Uint8Array(await crypto.subtle.digest('SHA-256',v))].map(b=>b.toString(16).padStart(2,'0')).join('');}

// JSON.parse would silently round real .NET UTC ticks and hide duplicate keys.
// Unsafe integral tokens remain decimal strings; only the named *UtcTicks fields
// below accept those strings. Currency/revision Int64s must remain JS-safe.
// Schema2 only. Reject before any UTF8 encoder could replace an isolated unit.
function unicodeString(text){
  for(let i=0;i<text.length;i++){
    const c=text.charCodeAt(i);
    if(c>=0xd800&&c<=0xdbff){const low=text.charCodeAt(++i);need(low>=0xdc00&&low<=0xdfff,'invalid_legacy_unicode');}
    else need(c<0xdc00||c>0xdfff,'invalid_legacy_unicode');
  }
}
function unicodeTree(value,depth=0,budget={nodes:0}){
  need(depth<=64&&++budget.nodes<=100000,'legacy_json_capacity');
  if(typeof value==='string')unicodeString(value);
  else if(Array.isArray(value))for(const item of value)unicodeTree(item,depth+1,budget);
  else if(value&&typeof value==='object')for(const [key,item] of Object.entries(value)){unicodeString(key);unicodeTree(item,depth+1,budget);}
}
export function parseLegacyJson(text){
  need(typeof text==='string'&&bytes(text).length<=2097152,'legacy_json_capacity');
  let i=0,nodes=0;
  const ws=()=>{while(/[\x20\t\r\n]/.test(text[i]??'!'))i++;};
  function value(depth){
    need(depth<=64&&++nodes<=100000,'legacy_json_capacity');ws();const ch=text[i];
    if(ch==='"'){
      const start=i++;while(i<text.length){if(text[i]==='\\'){i+=2;continue;}if(text[i++]==='"'){
        let v;try{v=JSON.parse(text.slice(start,i));}catch{fail('invalid_legacy_json');}unicodeString(v);return v;}}
      fail('invalid_legacy_json');
    }
    if(ch==='{'||ch==='['){const object=ch==='{',end=object?'}':']',out=object?{}:[];i++;ws();if(text[i]===end){i++;return out;}
      while(true){ws();if(object){need(text[i]==='"','invalid_legacy_json');const key=value(depth+1);
          need(typeof key==='string'&&!['__proto__','prototype','constructor'].includes(key)&&!Object.hasOwn(out,key),'duplicate_or_unsafe_legacy_key');
          ws();need(text[i++]===':','invalid_legacy_json');out[key]=value(depth+1);
        }else out.push(value(depth+1));
        ws();if(text[i]===end){i++;return out;}need(text[i++]===',','invalid_legacy_json');}
    }
    for(const [word,v] of [['true',true],['false',false],['null',null]])if(text.startsWith(word,i)){i+=word.length;return v;}
    const token=text.slice(i).match(/^-?(?:0|[1-9]\d*)(?:\.\d+)?(?:[eE][+-]?\d+)?/);need(!!token,'invalid_legacy_json');i+=token[0].length;
    const number=Number(token[0]);need(Number.isFinite(number),'invalid_legacy_number');
    if(/^-?\d+$/.test(token[0])&&!Number.isSafeInteger(number))return token[0];
    need(!Number.isInteger(number)||Number.isSafeInteger(number),'unsafe_legacy_number');return number;
  }
  const result=value(0);ws();need(i===text.length,'invalid_legacy_json');return result;
}

function native(type,v,field='',depth=0){
  need(depth<=40,'legacy_state_depth');
  const array=type.endsWith('[]')?type.slice(0,-2):type.startsWith('List<')?type.slice(5,-1):null;
  if(array){if(v===null)return;need(Array.isArray(v)&&v.length<=2000,'legacy_list_capacity');for(const x of v)native(array,x,field,depth+1);
    if(array==='PlayerMachineAmount'){need(v.length<=3);unique(v,x=>x?.Currency);}return;}
  if(type==='string'){
    need(v===null||typeof v==='string'&&v.length<=4096&&!/[\u0000-\u001f\u007f]/.test(v),'invalid_legacy_string');
    if(v&&/(?:Id|Signature)$/.test(field)&&!['EligibilityEvidenceId'].includes(field))need(id(v),'invalid_legacy_identifier');return;
  }
  if(type==='bool'){need(typeof v==='boolean');return;}
  if(type==='int'){const min=['CharacterRoll','CharacterAcquiredAtDraw','SelectionIndex','DifferenceBandIndex'].includes(field)?-1:0;
    const max=['CharacterRoll','ResourceRoll','GroupRoll','EconomyTypeRoll'].includes(field)?9999:
      ['CharacterChanceBasisPoints','BasicCharacterChanceBasisPoints','Chances'].includes(field)?10000:2147483647;
    need(Number.isInteger(v)&&v>=min&&v<=max,'invalid_legacy_integer');return;}
  if(type==='long'){
    if(field.endsWith('UtcTicks')){need(typeof v==='string'&&/^(0|[1-9]\d{0,18})$/.test(v)&&BigInt(v)<=3155378975999999999n,'invalid_legacy_ticks');return;}
    need(Number.isSafeInteger(v)&&(field==='Amount'||field==='AppliedDelta'||v>=0),'unsafe_legacy_number');return;
  }
  if(type==='double'){need(typeof v==='number'&&Number.isFinite(v)&&v>=0&&v<=1000000000);return;}
  if(enums[type]){need(enums[type].includes(v),'invalid_legacy_enum');return;}
  const schema=types[type];need(!!schema,'unsupported_legacy_native_type');
  if(v===null)return;
  let fields=schema;
  // DevelopmentMode exists only in editor/development binaries. Its absence is
  // explicitly supported; a present override must be None (zero), never dropped.
  if(type==='LocalGuestProfile'&&!Object.hasOwn(v,'DevelopmentMode'))fields=schema.filter(([k])=>k!=='DevelopmentMode');
  need(legacyShape(v,fields.map(([k])=>k)),'legacy_native_fields');
  for(const [key,t] of fields)native(t,v[key],key,depth+1);
}
function list(v){need(Array.isArray(v),'legacy_required_list');return v;}
function unique(v,key=x=>x){need(list(v).every(x=>x!==null&&x!==undefined),'invalid_legacy_record');const values=v.map(key);need(new Set(values).size===values.length,'duplicate_legacy_record');}
function ids(v,max=2000){need(list(v).length<=max&&v.every(id),'invalid_legacy_identifier');unique(v);}
function timestamp(v){need(typeof v==='string'&&/^\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d(?:\.\d{1,7})?(?:Z|\+00:00)$/.test(v)&&Number.isFinite(Date.parse(v)),'invalid_legacy_timestamp');}
function amounts(a,{positive=false}={}){need(list(a).length<=3);unique(a,x=>x.Currency);for(const x of a)need(Number.isSafeInteger(x.Amount)&&(!positive||x.Amount>0));}
function knownCharacter(idValue,units){need(units.has(idValue),'unknown_legacy_character');}
function knownAbility(c,a,units){knownCharacter(c,units);need(units.get(c).abilityIds.includes(a),'unknown_legacy_ability');}

export function validateLegacyState(s,proposal,catalogue){
  unicodeTree(proposal);unicodeTree(s);
  need(legacyShape(s,['schema','guest','dailyGifts','progressRecord','deckRecord','preferences'])&&s.schema===1,'legacy_state_required');
  need(bytes(json(s)).length<=LEGACY_STATE_MAX_BYTES,'legacy_state_capacity');
  native('LocalGuestProfile',s.guest);const g=s.guest,units=new Map(catalogue.units.map(u=>[u.id,u]));
  need(g&&g.Version===17&&g.ProfileKind==='local-guest'&&/^[a-f0-9]{32}$/.test(g.ProfileId)&&g.ProfileId===proposal.profileId&&
    g.Revision===proposal.sourceRevision&&g.CollectionMode===1&&g.HasLegacyAccess===false,'legacy_guest_binding');
  for(const [key,type] of types.LocalGuestProfile)if(type.startsWith('List<'))list(g[key]);
  need(g.EconomyConfigVersion===1,'unsupported_legacy_economy_version');
  need(list(g.StarterSelections).length===1,'legacy_starter_required');const starter=g.StarterSelections[0];
  need(starter?.Deck&&units.get(starter.Deck.Monster)?.isMonster===true,'legacy_starter_required');timestamp(starter.TimestampUtc);
  ids(starter.Deck.Whelps,7);for(const c of starter.Deck.Whelps)need(units.get(c)?.isMonster===false,'invalid_legacy_starter');
  unique(g.CharacterUnlocks,r=>r.ReceiptId);unique(g.CharacterUnlocks,r=>r.CharacterId);unique(g.AbilityUnlocks,r=>r.ReceiptId);unique(g.AbilityUnlocks,r=>r.CharacterId+':'+r.AbilityId);
  unique([...g.CharacterUnlocks,...g.AbilityUnlocks],r=>r.ReceiptId);
  const characters=new Set([starter.Deck.Monster,...starter.Deck.Whelps]);
  for(const r of g.CharacterUnlocks){need(id(r.ReceiptId));knownCharacter(r.CharacterId,units);timestamp(r.TimestampUtc);characters.add(r.CharacterId);}
  const access=new Map();for(const r of g.AbilityUnlocks){need(id(r.ReceiptId)&&characters.has(r.CharacterId));knownAbility(r.CharacterId,r.AbilityId,units);timestamp(r.TimestampUtc);
    if(!access.has(r.CharacterId))access.set(r.CharacterId,[]);access.get(r.CharacterId).push(r.AbilityId);}
  const inventory={characterIds:[...characters].sort(),abilityAccess:{unrestricted:false,entries:[...access].sort(([a],[b])=>a<b?-1:1).map(([characterId,abilityIds])=>({characterId,abilityIds:abilityIds.sort()}))}};
  need(equal(inventory,proposal.baseline.inventory),'legacy_inventory_mismatch');
  unique(g.WalletEvents,r=>r.Id);let balances=[0,0,0];const mapIds=[],skinIds=[];
  for(const r of g.WalletEvents){need(id(r.Id)&&id(r.SourceId));timestamp(r.TimestampUtc);amounts(r.Amounts);
    need(r.Amounts.length>0||r.Kind===6,'invalid_legacy_wallet');
    for(const a of r.Amounts){balances[a.Currency]+=a.Amount;need(safe(balances[a.Currency]),'legacy_wallet_overflow');}
    if(r.Kind===0)need(r.Amounts.every(a=>a.Amount>0),'invalid_legacy_wallet');
    if(r.Kind===4){need(['lounge','casino-night'].includes(r.MapId)&&r.Id.startsWith('map-buy:')&&r.SourceId==='approved-premium-maps-2026-11-24'&&
        equal(r.Amounts,[{Currency:2,Amount:-20}]),'invalid_legacy_map_receipt');mapIds.push(r.MapId);}
    else if(r.Kind!==6)need(!r.MapId,'invalid_legacy_map_receipt');
    if(r.Kind===7){const skins={'skin:pombu-dragon':['popow',60,true],'skin:bugrum-santa-claus':['bugaloo',40,false],
      'skin:floru-christmas-tree':['flo',40,false],'skin:brol-decorated':['arboreo',40,false],'skin:wudo-nutcracker':['kayon',60,false]},skin=skins[r.SkinId];
      need(skin&&characters.has(skin[0])&&r.CharacterId===skin[0]&&r.SkinProfileId===g.ProfileId&&/^skin-buy:[A-Za-z0-9_-]{16,100}$/.test(r.Id)&&
        ['approved-character-skins-v1-2026-12-10','approved-character-skins-v2-2026-12-10'].includes(r.SourceId)&&
        equal(r.Amounts,[{Currency:2,Amount:-(r.SourceId.includes('-v1-')?40:skin[1])}])&&(!skin[2]||proposal.baseline.highestTrophies>=1800),'invalid_legacy_skin_receipt');skinIds.push(r.SkinId);
    }else need(!r.SkinId&&!r.SkinProfileId,'invalid_legacy_skin_receipt');
    if(r.Kind===2)need(g.AbilityUnlocks.some(a=>a.ReceiptId===r.Id&&a.CharacterId===r.CharacterId&&a.AbilityId===r.AbilityId),'legacy_ability_receipt_missing');
    if(r.Kind===3)need(r.ShopReceipt?.Request?.ProfileId===g.ProfileId&&r.ShopReceipt.Request.ExpectedRevision<g.Revision,'legacy_shop_binding');
    if(r.Kind===1)need(r.Draw?.RequestId===r.Id&&g.VendingMachines.some(m=>m.Configuration?.Definition?.MachineId===r.MachineId),'legacy_machine_binding');
  }
  unique(mapIds);unique(skinIds);
  const firstWeek=g.WalletEvents.filter(r=>r.Kind===6);need(firstWeek.length<=7,'legacy_first_week_binding');
  for(const [i,r] of firstWeek.entries()){
    const day=i+1;need(r.Id==='first-week:v1:day:'+day&&['first-week:v1','first-week:v2','first-week:v3'].includes(r.SourceId)&&
      (day===7?r.MapId==='classic':!r.MapId),'legacy_first_week_binding');
    if(r.SourceId==='first-week:v3')need(r.Amounts.length===0,'legacy_first_week_binding');
    else {const legacy=r.SourceId==='first-week:v1',amounts=day===1?[{Currency:0,Amount:legacy?100:500}]:day===2?[{Currency:1,Amount:legacy?100:500}]:
      day===3?[{Currency:0,Amount:legacy?100:1000},{Currency:1,Amount:legacy?100:1000}]:day===4?[{Currency:0,Amount:legacy?150:1500}]:
      day===5?[{Currency:1,Amount:legacy?150:1500}]:day===6?[{Currency:2,Amount:5}]:[];need(equal(r.Amounts,amounts),'legacy_first_week_binding');}
  }
  need(equal(balances,[proposal.baseline.earthkens,proposal.baseline.sunkens,proposal.baseline.earnedSaturnkens]),'legacy_wallet_mismatch');
  need(g.TrophyLadder&&g.TrophyLadder.PlayerId===g.ProfileId&&g.TrophyLadder.CurrentTrophies===proposal.baseline.trophies&&g.TrophyLadder.HighestTrophies===proposal.baseline.highestTrophies,'legacy_trophy_binding');
  unique(g.TrophyLadder.Matches,r=>r.Receipt?.MatchId);for(const m of g.TrophyLadder.Matches)need(m.Receipt?.PlayerId===g.ProfileId,'legacy_trophy_binding');
  for(const k of ['CompletedTutorialModules','QuickTutorialRewardOrder','CompletedMiniTutorialModules','TutorialMenuVisits','PouchRoomActiveIds','PouchRoomLegacyPendingIds'])ids(g[k]);
  unique(g.VendingMachines,m=>m.Configuration?.Definition?.MachineId);
  for(const m of g.VendingMachines){const c=m.Configuration,q=m.State;need(c?.EnabledForLocalPlay===true&&q&&q.MachineId===c.Definition?.MachineId&&q.CatalogVersion===c.Definition.CatalogVersion,'legacy_machine_binding');
    knownCharacter(c.Definition.CharacterId,units);unique(c.Definition.Rewards,r=>r.RewardId);ids(q.ClaimedRewardIds);unique(q.Receipts,r=>r.RequestId);
    need(q.DrawCount>=0&&q.DrawCount<=14&&q.DrawCount===q.Receipts.length&&q.Revision===q.Receipts.length&&q.ClaimedRewardIds.every(id=>c.Definition.Rewards.some(r=>r.RewardId===id)),'legacy_machine_state');
    unique(q.Receipts,r=>r.RewardId);
    for(const [i,r] of q.Receipts.entries())need(r.ExpectedRevision===i&&r.DrawNumber===i+1&&q.ClaimedRewardIds.includes(r.RewardId)&&r.MachineId===q.MachineId&&r.CatalogVersion===q.CatalogVersion&&r.CatalogSignature===q.CatalogSignature&&
      g.WalletEvents.some(w=>w.Kind===1&&w.Id===r.RequestId&&equal(w.Draw,r)),'legacy_machine_receipt_missing');}
  for(const [a,key] of [['Pouches','Id'],['PouchOpenings','PouchId'],['PouchVictories','MatchId'],['PouchRoomResetPreparations','RequestId'],['PouchRoomResets','RequestId'],
    ['ProgressionClaims','MilestoneId'],['ProgressionPouches','Id'],['ProgressionOpenings','PouchId'],['TutorialPouches','Id'],['EconomyPouches','Instance'],
    ['EconomyOpenings','PouchId'],['EconomyRewardReceipts','SourceId'],['DailyGiftReceipts','Ordinal'],['DailyGiftPlans','Ordinal']])unique(g[a],r=>key==='Instance'?r.Instance?.Id:r[key]);
  const pouchIds=g.Pouches.map(p=>p.Id);need(g.PouchRoomActiveIds.length<=5,'legacy_pouch_slots');
  for(const p of [...g.PouchRoomActiveIds,...g.PouchRoomLegacyPendingIds])need(pouchIds.includes(p),'legacy_pouch_binding');
  need(!g.PouchRoomActiveIds.some(p=>g.PouchRoomLegacyPendingIds.includes(p)),'legacy_pouch_binding');
  // SlotIndex is the acquisition ordinal for its day (can exceed five after
  // resets). Current visible positions are the ordered ActiveIds, not this field.
  for(const p of g.Pouches){need(id(p.Id)&&p.SlotIndex>=0&&p.Configuration,'legacy_pouch_binding');if(p.CharacterId)knownCharacter(p.CharacterId,units);}
  for(const [openings,items,key] of [[g.PouchOpenings,g.Pouches,'Id'],[g.ProgressionOpenings,g.ProgressionPouches,'Id'],[g.EconomyOpenings,g.EconomyPouches,'Instance']])
    for(const r of openings){need(items.some(p=>(key==='Instance'?p.Instance?.Id:p[key])===r.PouchId),'legacy_opening_binding');if(r.CharacterId)need(characters.has(r.CharacterId),'legacy_opening_binding');}
  unique(g.Challenges,c=>c.Progress?.ChallengeId);
  for(const c of g.Challenges){need(c.Progress?.ProfileId===g.ProfileId,'legacy_challenge_binding');unique(c.Progress.Attempts,a=>a.EntryId);unique(c.Progress.ClaimedWins);
    unique(c.Admissions,a=>a.EntryId);unique(c.AdPreparations,a=>a.RequestId);for(const a of c.Progress.Attempts)unique(a.Matches,m=>m.Id);}
  for(const e of g.EconomyRewardReceipts){timestamp(e.TimestampUtc);amounts(e.Amounts,{positive:true});ids(e.PouchIds);
    need(e.ConfigVersion===1&&(e.Amounts.length>0||e.PouchIds.length>0),'legacy_economy_binding');
    if(e.Amounts.length)need(g.WalletEvents.some(w=>w.Id==='economy-v1:'+e.SourceId&&w.Kind===0&&w.TimestampUtc===e.TimestampUtc&&equal(w.Amounts,e.Amounts)),'legacy_economy_binding');
    for(const p of e.PouchIds)need(g.EconomyPouches.some(x=>x.Instance?.Id===p&&x.SourceId===e.SourceId&&x.AcquiredUtc===e.TimestampUtc),'legacy_economy_binding');}
  unique(g.EconomyRewardReceipts.flatMap(e=>e.PouchIds));
  for(const p of g.EconomyPouches){need(p.Instance&&p.Table&&!p.Table.Machine&&list(p.Pool).length>0&&g.EconomyRewardReceipts.some(e=>e.SourceId===p.SourceId&&e.PouchIds.includes(p.Instance.Id)),'legacy_economy_binding');
    unique(p.Pool,x=>x.Id);for(const c of p.Pool){knownCharacter(c.Id,units);need(c.Category>=0&&c.Category<=3,'legacy_economy_binding');}}
  for(const p of [...g.Pouches,...g.EconomyPouches.map(e=>e.Instance)]){need(p.CharacterRoll>=-1&&p.CharacterRoll<10000&&p.ResourceRoll>=0&&p.ResourceRoll<10000&&p.GroupRoll>=0&&p.GroupRoll<10000,'legacy_pouch_roll');ids(p.CharacterOrder,44);ids(p.BasicWorldIds,20);}
  if(g.LegacySaturnMigration?.Initialized)need(g.LegacySaturnMigration.ProfileId===g.ProfileId,'legacy_saturn_binding');
  validateSupplement(s,proposal,units);
  return {premiumMapIds:mapIds.sort(),characterSkinIds:skinIds.sort(),firstWeek:{claimedDays:firstWeek.length,classicMapOwned:firstWeek.length===7}};
}

function validateSupplement(s,p,units){
  const r=s.progressRecord;need(legacyShape(r,['Version','Revision','ProgressJson','OriginalLegacyJson'])&&r.Version===1&&safe(r.Revision)&&typeof r.OriginalLegacyJson==='string','legacy_progress_record');
  const progress=parseLegacyJson(r.ProgressJson);native('PlayerProgress',progress);
  need(progress?.Version===1&&equal({level:progress.Level,experience:progress.Experience,unlocks:progress.Unlocks,completedMatches:progress.CompletedMatches},p.baseline.progress),'legacy_progress_mismatch');
  const d=s.deckRecord;need(legacyShape(d,['Version','Revision','DecksJson','OriginalLegacyJson','OriginalLegacyMonster','OriginalLegacyWhelps','StarterApplications','InventoryProfileId'])&&d.Version===4&&safe(d.Revision)&&d.InventoryProfileId===p.profileId&&
    typeof d.OriginalLegacyJson==='string','legacy_deck_record');
  // Match the native reader: UTF16 string cap, nulls, list cap and C0/DEL controls.
  native('string',d.OriginalLegacyMonster,'OriginalLegacyMonster');
  native('List<string>',d.OriginalLegacyWhelps,'OriginalLegacyWhelps');
  const decks=parseLegacyJson(d.DecksJson);need(legacyShape(decks,['Active','Decks'])&&Number.isInteger(decks.Active)&&decks.Active>=0&&decks.Active<5&&list(decks.Decks).length===5,'legacy_deck_record');
  for(const deck of decks.Decks){native('SavedDeck',deck);need(deck&&list(deck.Whelps).length<=7,'legacy_deck_record');
    const filled=deck.Whelps.filter(x=>x!==null&&x!=='');unique(filled);for(const c of filled)need(units.get(c)?.isMonster===false,'legacy_deck_record');
    if(deck.Monster)need(units.get(deck.Monster)?.isMonster===true,'legacy_deck_record');}
  need(list(d.StarterApplications).length<=1,'legacy_deck_record');
  for(const a of d.StarterApplications){need(legacyShape(a,['ProfileId','ReceiptId','MonsterId','WhelpIds','Revision'])&&a.ProfileId===p.profileId&&id(a.ReceiptId)&&safe(a.Revision),'legacy_deck_binding');ids(a.WhelpIds,7);knownCharacter(a.MonsterId,units);}
  need(list(s.preferences).length<=5,'legacy_preferences');unique(s.preferences,r=>r.Key);
  for(const r of s.preferences)need(legacyShape(r,['Key','Value'])&&['monster-pouch.monster','monster-pouch.whelps','monster-pouch.player-name','monster-pouch.map-skin','monster-pouch.lobby-style'].includes(r.Key)&&typeof r.Value==='string'&&r.Value.length<=4096,'legacy_preferences');
  if(s.dailyGifts!==null){native('DailyGiftAccount',s.dailyGifts);const gifts=s.dailyGifts;
    need(gifts?.Version===1&&gifts.Kind==='local-player-daily-gifts'&&gifts.ProfileId===p.profileId,'legacy_gifts_binding');unique(gifts.Receipts,r=>r.Day);
    for(const r of gifts.Receipts){need(/^\d{4}-\d\d-\d\d$/.test(r.Day)&&r.Amount>0&&id(r.TableId),'legacy_gifts_binding');
      need(s.guest.WalletEvents.some(w=>w.Id==='daily-gift:'+r.Day&&w.Kind===0&&w.SourceId==='daily-gift:'+r.TableId&&equal(w.Amounts,[{Currency:r.Currency,Amount:r.Amount}])),'legacy_gifts_wallet_sync_required');}}
}

export async function verifyLegacyArchive(proposal,evidence,catalogue){
  need(legacyShape(evidence,['archive','verifiedUgsPlayerId','verifiedPlayGamesPlayerId'])&&evidence.archive instanceof Uint8Array&&
    /^[A-Za-z0-9_-]{1,96}$/.test(evidence.verifiedUgsPlayerId??'')&&typeof evidence.verifiedPlayGamesPlayerId==='string'&&evidence.verifiedPlayGamesPlayerId.length>0&&evidence.verifiedPlayGamesPlayerId.length<=256,'private_legacy_evidence_required');
  const archive=new Uint8Array(evidence.archive),ugs=evidence.verifiedUgsPlayerId,play=evidence.verifiedPlayGamesPlayerId;
  need(archive.length>0&&archive.length<=2097152&&archive.length===proposal.archiveBytes&&await digest(archive)===proposal.archiveSha256,'legacy_archive_hash_mismatch');
  let text;try{text=new TextDecoder('utf-8',{fatal:true,ignoreBOM:true}).decode(archive);}catch{fail('invalid_legacy_utf8');}
  const outer=parseLegacyJson(text);need(legacyShape(outer,['Version','Payload','Sha256'])&&outer.Version===1&&typeof outer.Payload==='string'&&typeof outer.Sha256==='string'&&await digest(bytes(outer.Payload))===outer.Sha256.toLowerCase(),'legacy_archive_checksum');
  const backup=parseLegacyJson(outer.Payload);need(legacyShape(backup,['Version','Kind','UgsPlayerId','PlayGamesPlayerId','LocalProfileId','CreatedUtc','Files','Preferences'])&&backup.Version===1&&backup.Kind==='eronya-untrusted-offline-backup'&&
    proposal.userId==='ugs:'+ugs&&backup.UgsPlayerId===ugs&&backup.PlayGamesPlayerId===play&&backup.LocalProfileId===proposal.profileId,'legacy_archive_identity');timestamp(backup.CreatedUtc);
  const paths=['GuestProfile/guest-profile.json','PlayerProgress/progress.json','PlayerDecks/decks.json'],gift='PlayerDailyGifts/'+proposal.profileId+'.json';
  need(list(backup.Files).length>=3&&backup.Files.length<=4,'legacy_archive_files');unique(backup.Files,f=>f.Path);const records={};
  for(const f of backup.Files){need(legacyShape(f,['Path','Text','Sha256'])&&[...paths,gift].includes(f.Path)&&typeof f.Text==='string'&&typeof f.Sha256==='string'&&await digest(bytes(f.Text))===f.Sha256.toLowerCase(),'legacy_archive_files');
    const envelope=parseLegacyJson(f.Text);need(legacyShape(envelope,['Version','Payload','Sha256'])&&envelope.Version===1&&typeof envelope.Payload==='string'&&typeof envelope.Sha256==='string'&&await digest(bytes(envelope.Payload))===envelope.Sha256.toLowerCase(),'legacy_store_checksum');
    records[f.Path]=parseLegacyJson(envelope.Payload);}
  need(paths.every(path=>Object.hasOwn(records,path)),'legacy_archive_files');
  // Validate structured source strings before comparing with the proposal. A
  // mismatch must not hide malformed Unicode in an embedded source document.
  parseLegacyJson(records[paths[1]]?.ProgressJson);
  parseLegacyJson(records[paths[2]]?.DecksJson);
  if(Object.hasOwn(records,gift))need(records[gift]!==null&&typeof records[gift]==='object'&&!Array.isArray(records[gift]),'legacy_gifts_binding');
  // Only UTC tick fields are losslessly normalized to decimal strings, including zero.
  function ticks(v){if(Array.isArray(v))return v.map(ticks);if(v&&typeof v==='object')return Object.fromEntries(Object.entries(v).map(([k,x])=>[k,k.endsWith('UtcTicks')?(typeof x==='number'&&Number.isSafeInteger(x)?String(x):x):ticks(x)]));return v;}
  const state={schema:1,guest:ticks(records[paths[0]]),dailyGifts:Object.hasOwn(records,gift)?records[gift]:null,progressRecord:records[paths[1]],deckRecord:records[paths[2]],preferences:backup.Preferences};
  need(equal(state,proposal.legacyState),'legacy_archive_state_mismatch');validateLegacyState(state,proposal,catalogue);
}

export function projectLegacyRights(record,catalogue){
  need(record?.schema===2&&record.source==='owner-approved-legacy'&&hash(record.proposalSha256)&&hash(record.archiveSha256)&&safe(record.recognizedAt)&&
    record.approval?.policy==='eronya-legacy-recognition-v2'&&record.approval.proposalSha256===record.proposalSha256,'legacy_recognition_corrupt');
  const s=record.legacyState,g=s.guest,entitlements=validateLegacyState(s,record,catalogue);
  return {schema:1,source:'owner-approved-legacy',archiveSha256:record.archiveSha256,proposalSha256:record.proposalSha256,
    sourceRevision:record.sourceRevision,recognizedAt:record.recognizedAt,competitiveHistoryVerified:false,
    rights:{...entitlements,machines:copy(g.VendingMachines),walletReceipts:copy(g.WalletEvents),
      onboarding:{stage:g.OnboardingStage,starterSelections:copy(g.StarterSelections),completedTutorialModules:copy(g.CompletedTutorialModules),quickTutorialRewardOrder:copy(g.QuickTutorialRewardOrder),completedMiniTutorialModules:copy(g.CompletedMiniTutorialModules),
        tutorialPouches:copy(g.TutorialPouches),tutorialMenuVisits:copy(g.TutorialMenuVisits),tutorialMachineReceiptId:g.TutorialMachineReceiptId},
      pouchRoom:{day:g.PouchRoomDay,lastMutationUtc:g.PouchRoomLastMutationUtc,victories:copy(g.PouchVictories),pouches:copy(g.Pouches),openings:copy(g.PouchOpenings),activeIds:copy(g.PouchRoomActiveIds),legacyPendingIds:copy(g.PouchRoomLegacyPendingIds),resetPreparations:copy(g.PouchRoomResetPreparations),resets:copy(g.PouchRoomResets)},
      progression:{claims:copy(g.ProgressionClaims),pouches:copy(g.ProgressionPouches),openings:copy(g.ProgressionOpenings),tutorialVisitedUtc:g.ProgressionTutorialVisitedUtc},
      economy:{configVersion:g.EconomyConfigVersion,pouches:copy(g.EconomyPouches),openings:copy(g.EconomyOpenings),rewardReceipts:copy(g.EconomyRewardReceipts)},
      gifts:{legacyDaily:copy(s.dailyGifts),receipts:copy(g.DailyGiftReceipts),plans:copy(g.DailyGiftPlans),legacySaturnMigration:copy(g.LegacySaturnMigration)},
      challenges:copy(g.Challenges),characterUnlocks:copy(g.CharacterUnlocks),abilityUnlocks:copy(g.AbilityUnlocks),localTrophyState:copy(g.TrophyLadder)},
    selections:{deckRecord:copy(s.deckRecord),preferences:copy(s.preferences)}};
}
