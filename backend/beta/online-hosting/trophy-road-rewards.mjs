import {MatchFault} from '../rooms/match-lifecycle.mjs';
import {canonicalCatalogue} from './canonical-catalogue.mjs';

// Frozen server policy transcribed from the effective native economy-v2 road.
// See source SHA256 pins and deterministic parity tests in the delivery manifest.
const fail=(code,status=503)=>{throw new MatchFault(status,code);};
const copy=structuredClone,json=JSON.stringify;
const safe=n=>Number.isSafeInteger(n)&&n>=0;
const shape=(v,keys)=>!!v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const freeze=v=>{if(v&&typeof v==='object'){for(const x of Object.values(v))freeze(x);Object.freeze(v);}return v;};
const characterPin='bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399';
const modern=new Set('cael,guarda-veterano,arboreo,antidota,drayven,titanica,jabalinero,maestro-de-las-mareas,korran,golem-tectonico,la-minera,protectora-del-mausoleo,serya,legionario,dagata,canonero-del-orvek,alveyr,zephalontropo,alboguera,palista'.split(','));
const factions=['naturalis','aquarion','geothar','volkanar','aireola'];
const membership=[
  'anuik,flo,rosie,kayon,kazuru,cael,guarda-veterano,arboreo,antidota',
  'bugaloo,suki,pokrak,tokoro,tsu,hymay,drayven,titanica,jabalinero,maestro-de-las-mareas',
  'tauris,trimol,blotan,atong,korran,golem-tectonico,la-minera,protectora-del-mausoleo',
  'popow,gochan,jazar,atori,serya,legionario,dagata,canonero-del-orvek',
  'sepora,stein,aky,bugui,martio,alveyr,zephalontropo,alboguera,palista'
];
const units=new Map(canonicalCatalogue.units.map(u=>[u.id,copy(u)]));
const factionById=new Map(membership.flatMap((s,i)=>s.split(',').map(id=>[id,factions[i]])));
const category=id=>{const u=units.get(id);if(!u)fail('trophy_road_catalogue_corrupt');return u.isMonster?(modern.has(id)?1:3):(modern.has(id)?0:2);};
if(canonicalCatalogue.catalogueSha256!==characterPin||units.size!==44||factionById.size!==44||
   [...factionById].some(([id])=>!units.has(id)||units.get(id).abilityIds.length!==3)||
   [15,5,18,6].some((n,c)=>[...units.keys()].filter(id=>category(id)===c).length!==n))throw Error('trophy_road_catalogue_pin_required');
const tables={
  general:{weights:[140,40,12,8,4900,4900,0],amountWeights:[6000,3000,900,100],softAmounts:[40,80,160,300],saturnAmounts:[0,0,0,0]},
  faction:{weights:[260,100,25,15,4800,4800,0],amountWeights:[6000,3000,900,100],softAmounts:[100,200,400,750],saturnAmounts:[0,0,0,0]},
  royal:{weights:[480,200,70,50,4600,4600,0],amountWeights:[6000,3000,900,100],softAmounts:[200,400,800,1500],saturnAmounts:[0,0,0,0]}
};
const worlds=[...factions,'royal'].map((id,i)=>({worldId:id,startTrophies:i*300,endTrophies:(i+1)*300,
  characterIds:(i===5?[...factionById.keys()]:membership[i].split(',')).sort()}));
const roadAmounts=[500,600,700,800,900,1000];
const milestones=worlds.flatMap((w,i)=>Array.from({length:6},(_,n)=>{
  const step=n+1,requiredTrophies=w.startTrophies+step*50,currency=step===2?'earthkens':step===5?'sunkens':null;
  return {milestoneId:'road-v1-'+String(requiredTrophies).padStart(4,'0'),requiredTrophies,worldId:w.worldId,
    kind:currency?'currency':'pouch',productId:currency?null:step===1||step===4?'general':i===5?'royal':'faction',
    currency,amount:currency?roadAmounts[i]:0};
}));
export const trophyRoadCatalogue=freeze({schema:1,policyId:'eronya-trophy-road-economy-v2',
  catalogueSha256:'6cc3721e6dda280752b245df004a30703ce7be11000ec054699f53a936362f0b',characterCatalogueSha256:characterPin,economyId:'eronya-economy-beta-20261130',economyVersion:1,
  allowDropsFromLockedFactions:false,worlds,tables,milestones});
const byMilestone=new Map(milestones.map(m=>[m.milestoneId,m]));

// Exact BinaryWriter signatures of GuestTrophyRules policies, not arbitrary client versions.
export const trophyRoadPolicySignatures=freeze({
  1:'6931E074D9354C67992CF605438FFFF193DFFEFC219772A96125C3CD25091E17',
  2:'8897DCCA1F3F767123A2A6C1BB57491EF8EB4B597157C1916A7BDB196D2EBBA9',
  3:'AECB61AAF08672FDF9CDA443D6A04F819C76C0C4CBA7E3E62A208404EA1CADEB',
  4:'66618883AE797712C4EBBB100DB54969F7E614691FBC6769836F7B0FBE911489',
  5:'AF593FA8361322C1A1CD2C0F4242C7D783213DE3DE9EB278774AC2635C29B149'
});
const policyVersions=new Map(Object.entries(trophyRoadPolicySignatures).map(([v,h])=>[h,Number(v)]));
// Caller supplies only a previously recognized server-side legacy guest, never phone JSON.
export function trophyRoadReachedWorldIds(account,legacyGuest=null){
  if(!safe(account?.highestTrophies)||!safe(account.trophies)||account.highestTrophies<account.trophies)fail('trophy_road_account_corrupt');
  const reached=new Set(worlds.filter(w=>w.worldId!=='royal'&&account.highestTrophies>=w.startTrophies).map(w=>w.worldId));
  if(legacyGuest!==null){
    const s=legacyGuest.TrophyLadder;
    if(!s||!safe(s.HighestTrophies)||s.HighestTrophies>account.highestTrophies||!Array.isArray(s.Matches)||!Array.isArray(s.HistoricalSegments)||
       !policyVersions.has(s.PolicySignature))fail('trophy_road_legacy_corrupt');
    const activeVersion=policyVersions.get(s.PolicySignature);
    const retainOld=(v,prefix)=>{
      if(prefix.some(m=>!safe(m?.TrophiesAfter)||m.TrophiesAfter>s.HighestTrophies))fail('trophy_road_legacy_corrupt');
      const high=prefix.reduce((n,m)=>Math.max(n,m.TrophiesAfter),0);
      if(v===2)for(const [i,id]of ['naturalis','aquarion','geothar','volkanar'].entries())if(high>=i*150)reached.add(id);
      if(v<=2&&high>=600)reached.add('aireola');
    };
    let end=0,version=0;
    const segments=[...s.HistoricalSegments];
    if(s.HistoricalPolicySignature){
      if(segments.length||!safe(s.HistoricalMatchCount)||s.HistoricalMatchCount<1)fail('trophy_road_legacy_corrupt');
      segments.push({PolicySignature:s.HistoricalPolicySignature,EndMatchIndex:s.HistoricalMatchCount});
    }
    for(const segment of segments){
      const v=policyVersions.get(segment?.PolicySignature);
      if(!v||v<=version||v>=activeVersion||!safe(segment.EndMatchIndex)||
         segment.EndMatchIndex<=end||segment.EndMatchIndex>s.Matches.length)fail('trophy_road_legacy_corrupt');
      retainOld(v,s.Matches.slice(0,segment.EndMatchIndex));
      end=segment.EndMatchIndex;version=v;
    }
    // UpgradeState appends the active old policy's remaining matches as a segment.
    if(activeVersion<=2&&s.Matches.length>end)retainOld(activeVersion,s.Matches);
  }
  return factions.filter(id=>reached.has(id));
}

export function secureTrophyRoadRandomInt(maxExclusive){
  if(!Number.isSafeInteger(maxExclusive)||maxExclusive<1||maxExclusive>0x100000000)fail('trophy_road_random_bound');
  if(typeof globalThis.crypto?.getRandomValues!=='function')fail('trophy_road_secure_random_required');
  const limit=Math.floor(0x100000000/maxExclusive)*maxExclusive,word=new Uint32Array(1);
  // Bound even an unavailable/broken provider; never substitute Math.random().
  for(let attempt=0;attempt<128;attempt++){crypto.getRandomValues(word);if(word[0]<limit)return word[0]%maxExclusive;}
  fail('trophy_road_secure_random_unavailable');
}
function sample(randomInt,bound){const n=randomInt(bound);if(!Number.isInteger(n)||n<0||n>=bound)fail('trophy_road_invalid_random_sample');return n;}
function pick(weights,roll){for(let i=0;i<weights.length;i++){if(roll<weights[i])return i;roll-=weights[i];}fail('trophy_road_invalid_random_sample');}
function resolve(m,eligible,rolls){
  const table=tables[m.productId];let c=pick(table.weights,rolls.categoryRoll);
  if(c<4){const id=eligible.find(id=>category(id)===c);if(id)return {characterId:id,amounts:[]};c=rolls.typeRoll<5000?4:5;}
  const tier=pick(table.amountWeights,rolls.amountRoll),currency=['earthkens','sunkens','earnedSaturnkens'][c-4];
  return {characterId:null,amounts:[{currency,amount:c===6?table.saturnAmounts[tier]:table.softAmounts[tier]}]};
}
export function calculateTrophyRoadReward(milestoneId,account,{randomInt=secureTrophyRoadRandomInt,reachedWorldIds=null}={}){
  const m=byMilestone.get(milestoneId);if(!m)fail('invalid_trophy_road_milestone',400);
  return calculateCataloguePrize(m,account,randomInt,reachedWorldIds);
}
// Victories use the same general prize table. Eligibility is checked against
// the immutable win receipt separately and never creates a road claim.
export function calculateVictoryCaseReward(account,randomInt=secureTrophyRoadRandomInt){
  const m={kind:'pouch',productId:'general',worldId:null,milestoneId:null,requiredTrophies:0};
  return calculateCataloguePrize(m,account,randomInt,null);
}
function calculateCataloguePrize(m,account,randomInt,reachedWorldIds){
  const reached=reachedWorldIds??trophyRoadReachedWorldIds(account);
  const owned=account?.inventory?.characterIds;
  if(!Array.isArray(owned)||!owned.length||owned.length>44||new Set(owned).size!==owned.length||owned.some(id=>!units.has(id))||
     !safe(account?.highestTrophies)||!safe(account?.trophies)||account.highestTrophies<account.trophies||
     !Array.isArray(reached)||!reached.length||new Set(reached).size!==reached.length||reached.some(id=>!factions.includes(id))||!reached.includes('naturalis'))fail('trophy_road_account_corrupt');
  if(account.trophies<m.requiredTrophies)fail('trophy_road_locked',409);
  let eligible=[],rolls=null,prize={characterId:null,amounts:m.currency?[{currency:m.currency,amount:m.amount}]:[]};
  if(m.kind==='pouch'){
    if(typeof randomInt!=='function')fail('trophy_road_secure_random_required');
    const pool=worlds.filter(w=>w.worldId!=='royal'&&reached.includes(w.worldId)&&(m.productId!=='faction'||w.worldId===m.worldId)).flatMap(w=>w.characterIds).sort();
    if(!pool.length)fail('trophy_road_faction_unavailable');
    for(let i=pool.length-1;i>0;i--){const j=sample(randomInt,i+1);[pool[i],pool[j]]=[pool[j],pool[i]];}
    eligible=pool.filter(id=>!owned.includes(id));
    const categoryRoll=sample(randomInt,10000),typeRoll=sample(randomInt,10000),amountRoll=sample(randomInt,10000);
    rolls={categoryRoll,amountRoll,typeRoll,selectionIndex:0};prize=resolve(m,eligible,rolls);
  }
  const reward={schema:1,milestoneId:m.milestoneId,worldId:m.worldId,kind:m.kind,productId:m.productId,
    prizeKind:prize.characterId?'character':'resources',characterId:prize.characterId,amounts:prize.amounts,eligibleCharacterIds:eligible,rolls};
  const currencies={earthkens:0,sunkens:0,earnedSaturnkens:0};for(const a of prize.amounts)currencies[a.currency]=a.amount;
  return {reward,currencies,characterIds:prize.characterId?[prize.characterId]:[],abilityUnlocks:prize.characterId?
    [{characterId:prize.characterId,abilityIds:[...units.get(prize.characterId).abilityIds].sort()}]:[]};
}

export function validateTrophyRoadReward(r){
  try{
    if(!shape(r,['schema','milestoneId','worldId','kind','productId','prizeKind','characterId','amounts','eligibleCharacterIds','rolls'])||r.schema!==1)return false;
    const m=byMilestone.get(r.milestoneId);if(!m||r.worldId!==m.worldId||r.kind!==m.kind||r.productId!==m.productId)return false;
    if(!Array.isArray(r.eligibleCharacterIds)||r.eligibleCharacterIds.length>44||new Set(r.eligibleCharacterIds).size!==r.eligibleCharacterIds.length||
       r.eligibleCharacterIds.some(id=>!units.has(id)||m.productId==='faction'&&factionById.get(id)!==m.worldId))return false;
    let p;
    if(m.kind==='currency'){
      if(r.rolls!==null||r.eligibleCharacterIds.length)return false;p={characterId:null,amounts:[{currency:m.currency,amount:m.amount}]};
    }else{
      if(!shape(r.rolls,['categoryRoll','amountRoll','typeRoll','selectionIndex'])||r.rolls.selectionIndex!==0||
         ['categoryRoll','amountRoll','typeRoll'].some(k=>!Number.isInteger(r.rolls[k])||r.rolls[k]<0||r.rolls[k]>=10000))return false;
      p=resolve(m,r.eligibleCharacterIds,r.rolls);
    }
    return r.characterId===p.characterId&&r.prizeKind===(p.characterId?'character':'resources')&&Array.isArray(r.amounts)&&
      r.amounts.length===p.amounts.length&&r.amounts.every((a,i)=>shape(a,['currency','amount'])&&a.currency===p.amounts[i].currency&&a.amount===p.amounts[i].amount);
  }catch{return false;}
}

// Recognition only: old receipts already contributed to the recognized baseline.
// Pending pouches retain their acquired tables/rolls and require their historical opener.
export function legacyTrophyRoadClaims(guest){
  if(guest===null||guest===undefined)return [];
  for(const key of ['ProgressionClaims','ProgressionPouches','ProgressionOpenings','EconomyRewardReceipts','EconomyPouches','EconomyOpenings','WalletEvents'])
    if(!Array.isArray(guest[key])||guest[key].length>2000)fail('trophy_road_legacy_corrupt');
  const seen=new Set(),pouchSeen=new Set();
  const records=guest.ProgressionClaims.map(claim=>{
    const m=byMilestone.get(claim?.MilestoneId);
    if(!m||seen.has(m.milestoneId)||!Number.isFinite(Date.parse(claim.TimestampUtc)))fail('trophy_road_legacy_corrupt');seen.add(m.milestoneId);
    let pouch=null,opening=null;
    if(claim.RewardVersion===2){
      const source='road-reward-v2-'+m.milestoneId;
      const receipts=guest.EconomyRewardReceipts.filter(r=>r?.SourceId===source);
      if(claim.EconomyRewardId!==source||receipts.length!==1||receipts[0].TimestampUtc!==claim.TimestampUtc||!Array.isArray(claim.RewardAmounts)||
         json(receipts[0].Amounts)!==json(claim.RewardAmounts)||!Array.isArray(receipts[0].PouchIds))fail('trophy_road_legacy_corrupt');
      if(m.kind==='currency'){
        if(claim.PouchId||receipts[0].PouchIds.length||claim.RewardAmounts.length!==1||claim.RewardAmounts[0]?.Currency!==(m.currency==='earthkens'?0:1)||!safe(claim.RewardAmounts[0].Amount)||!claim.RewardAmounts[0].Amount)fail('trophy_road_legacy_corrupt');
      }else{
        if(!claim.PouchId||receipts[0].PouchIds.length!==1||receipts[0].PouchIds[0]!==claim.PouchId||claim.RewardAmounts.length)fail('trophy_road_legacy_corrupt');
        const ps=guest.EconomyPouches.filter(p=>p?.Instance?.Id===claim.PouchId),os=guest.EconomyOpenings.filter(o=>o?.PouchId===claim.PouchId);
        if(ps.length!==1||os.length>1||ps[0].SourceId!==source||ps[0].AcquiredUtc!==claim.TimestampUtc||ps[0].Table?.Id!==m.productId||
           m.productId==='faction'&&ps[0].Instance.WorldId!==m.worldId)fail('trophy_road_legacy_corrupt');
        pouch=ps[0];opening=os[0]??null;
      }
    }else if(claim.RewardVersion===0){
      if(claim.EconomyRewardId)fail('trophy_road_legacy_corrupt');
      if(m.kind==='currency'){
        const credits=guest.WalletEvents.filter(w=>w?.Id==='road-v1:claim:'+m.milestoneId);
        if(claim.PouchId||credits.length!==1||credits[0].SourceId!=='eronya-trophy-road-v1'||credits[0].Kind!==0||
           credits[0].TimestampUtc!==claim.TimestampUtc||json(credits[0].Amounts)!==json([{Currency:m.currency==='earthkens'?0:1,Amount:20}]))fail('trophy_road_legacy_corrupt');
      }else{
        if(claim.PouchId!=='road-pouch-'+m.milestoneId)fail('trophy_road_legacy_corrupt');
        const ps=guest.ProgressionPouches.filter(p=>p?.Id===claim.PouchId),os=guest.ProgressionOpenings.filter(o=>o?.PouchId===claim.PouchId);
        const kind=m.productId==='general'?1:2;
        if(ps.length!==1||os.length>1||ps[0].MilestoneId!==m.milestoneId||ps[0].ClaimedUtc!==claim.TimestampUtc||ps[0].WorldId!==m.worldId||ps[0].Kind!==kind)fail('trophy_road_legacy_corrupt');
        pouch=ps[0];opening=os[0]??null;
      }
    }else fail('trophy_road_legacy_corrupt');
    if(pouch){if(pouchSeen.has(claim.PouchId))fail('trophy_road_legacy_corrupt');pouchSeen.add(claim.PouchId);}
    return copy({milestoneId:m.milestoneId,claim,pouch,opening});
  });
  if(guest.EconomyRewardReceipts.some(r=>typeof r?.SourceId==='string'&&r.SourceId.startsWith('road-reward-v2-')&&!seen.has(r.SourceId.slice('road-reward-v2-'.length)))||
     guest.ProgressionPouches.some(p=>!pouchSeen.has(p?.Id)))fail('trophy_road_legacy_corrupt');
  return records;
}
