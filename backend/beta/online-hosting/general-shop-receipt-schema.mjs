import {legacyNativeTypes} from './legacy-recognized-state.mjs';

// Field-only wire pinned to the C# source schema. This module checks transport
// structure and bindings, never prices, draws, availability or guarantee cycles.
const schemas=legacyNativeTypes;
const enums={PermanentCurrency:[0,1,2],GuestWalletEventKind:[0,1,2,3,4,5,6,7],GuestShopPayment:[0,1,2,3],
  GuestShopOfferKind:[0,1,2],GuestPouchKind:[0,1,2,3,4],GuestPouchRewardKind:[0,1],MachineGuarantee:[0,1,2]};
const int=(v,min=0,max=2147483647)=>Number.isInteger(v)&&v>=min&&v<=max;
const safe=(v,min=0)=>Number.isSafeInteger(v)&&v>=min;
const empty=v=>v===null||v==='';
const id=v=>typeof v==='string'&&/^[A-Za-z0-9_-]{1,64}$/.test(v);
const label=(v,max)=>typeof v==='string'&&v.trim().length>0&&v.length<=max;
const array=(v,max=44)=>Array.isArray(v)&&v.length<=max&&Object.keys(v).length===v.length&&Object.keys(v).every((k,i)=>k===String(i));
const unique=v=>new Set(v).size===v.length;
const same=(a,b)=>JSON.stringify(a)===JSON.stringify(b);
const text=v=>{
  if(v===null)return true;
  if(typeof v!=='string'||v.length>4096||/[\u0000-\u001f\u007f]/.test(v))return false;
  for(let i=0;i<v.length;i++){const c=v.charCodeAt(i);if(c>=0xd800&&c<=0xdbff){const low=v.charCodeAt(++i);if(!(low>=0xdc00&&low<=0xdfff))return false;}else if(c>=0xdc00&&c<=0xdfff)return false;}
  return true;
};
export const generalShopTimestamp=v=>{
  if(typeof v!=='string'||!/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}(?:\.\d{1,7})?Z$/.test(v))return false;
  const n=Date.parse(v);return Number.isFinite(n)&&new Date(n).toISOString().slice(0,19)===v.slice(0,19)&&v.slice(0,4)!=='0000';
};
function native(type,v,depth=0){
  if(depth>12)return false;
  if(type.endsWith('[]'))return v===null||array(v,64)&&v.every(x=>native(type.slice(0,-2),x,depth+1));
  if(type==='string')return text(v);
  if(type==='bool')return typeof v==='boolean';
  if(type==='int')return int(v,-2147483648);
  if(type==='long')return safe(v,-Number.MAX_SAFE_INTEGER);
  if(enums[type])return enums[type].includes(v);
  const fields=schemas[type];
  if(!fields)throw Error('unrecognized_native_shop_type:'+type);
  return v===null||!!v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===fields.length&&
    fields.every(([key,t])=>Object.hasOwn(v,key)&&native(t,v[key],depth+1));
}
const ids=(v,max=44)=>array(v,max)&&v.every(id)&&unique(v);
const amounts=(v,min=0)=>array(v,3)&&v.every(a=>a&&enums.PermanentCurrency.includes(a.Currency)&&safe(a.Amount,min))&&unique(v.map(a=>a.Currency));
const sameAmounts=(a,b)=>a.length===b.length&&a.every(v=>b.some(w=>w.Currency===v.Currency&&w.Amount===v.Amount));
const neutral=(type,v)=>{
  if(v===null)return true;
  if(type.endsWith('[]'))return v.length===0;
  if(type==='string')return empty(v);
  if(type==='bool')return v===false;
  if(type==='int'||type==='long'||enums[type])return v===0;
  return schemas[type].every(([k,t])=>neutral(t,v[k]));
};
// Unity serializes unused inline classes as either null or complete empty
// placeholders. Initializer defaults below are permitted only when inactive.
function emptyTable(v){return v===null||empty(v.Id)&&['Weights','AmountWeights','SoftAmounts','SaturnAmounts'].every(k=>v[k]===null||v[k].length===0)&&
  v.SaturnCost===0&&v.EarthCost===0&&v.SunCost===0&&!v.Machine&&!v.ForSale;}
function emptyConfiguration(v){return v===null||emptyTable(v.EconomyTable)&&[0,1].includes(v.Version)&&v.BasicCharacterChanceBasisPoints===0&&
  empty(v.ApprovalId)&&empty(v.ResourceTableId)&&(v.Resources===null||v.Resources.length===0);}
function emptyCase(v){return v===null||['Id','MatchId','Day','CharacterId','WorldId'].every(k=>empty(v[k]))&&v.SlotIndex===0&&v.Kind===0&&
  [-1,0].includes(v.CharacterRoll)&&v.ResourceRoll===0&&['BasicWorldIds','CharacterOrder','EconomyPool'].every(k=>v[k]===null||v[k].length===0)&&
  v.GroupRoll===0&&[0,3].includes(v.EronyaWeight)&&[0,1].includes(v.LegacyWeight)&&emptyConfiguration(v.Configuration);}
function validTable(v){return v&&id(v.Id)&&array(v.Weights,7)&&v.Weights.length===7&&v.Weights.every(x=>int(x,0,10000))&&
  array(v.AmountWeights,4)&&v.AmountWeights.length===4&&v.AmountWeights.every(x=>int(x,1,10000))&&
  array(v.SoftAmounts,4)&&v.SoftAmounts.length===4&&v.SoftAmounts.every(x=>safe(x,1))&&
  array(v.SaturnAmounts,4)&&v.SaturnAmounts.length===4&&v.SaturnAmounts.every(x=>safe(x))&&
  safe(v.SaturnCost,1)&&safe(v.EarthCost,1)&&safe(v.SunCost,1);}
function validOffer(o){
  if(!o||!id(o.Id)||!label(o.NameEs,80)||!label(o.NameEn,80)||!int(o.RequiredTrophies)||!int(o.CharacterChanceBasisPoints,0,10000)||
    !int(o.MaximumCharacterPool,1,44)||!int(o.ProposedPityAfterAttempts,1)||!safe(o.EarthCost)||!safe(o.SunCost)||!safe(o.SaturnCost,1)||
    !ids(o.CharacterIds)||!array(o.CharacterCategories)||o.CharacterCategories.some(c=>!int(c,0,3))||
    !array(o.Resources,40)||!o.Resources.length||o.Resources.some(r=>!r||!safe(r.Amount,1)||!int(r.Weight,1,10000)))return false;
  const economy=o.EconomyTable&&!empty(o.EconomyTable.Id);
  if(economy? !validTable(o.EconomyTable)||o.CharacterCategories.length!==o.CharacterIds.length:!emptyTable(o.EconomyTable)||o.CharacterCategories.length!==0)return false;
  return o.Kind===1?empty(o.WorldId)&&o.CharacterIds.length===0&&o.CharacterCategories.length===0:
    id(o.WorldId)&&o.CharacterIds.length>0;
}
function validCase(s,w){
  const c=s.Case,o=s.CaseOpening,offer=s.Offer,q=s.Request;
  if(!c||!o||s.RulesVersion!==1||!c.Configuration||!s.Request.CaseRewardSignature||
    c.Id!=='shop-case-'+q.RequestId||c.MatchId!==w.Id||c.Day!==w.TimestampUtc.slice(0,10)||c.SlotIndex!==-1||c.Kind!==3||
    !empty(c.CharacterId)||c.WorldId!==offer.WorldId||!ids(c.BasicWorldIds)||c.BasicWorldIds.length||!ids(c.CharacterOrder)||
    !same([...c.CharacterOrder].sort(),[...offer.CharacterIds].sort())||!array(c.EconomyPool)||c.EconomyPool.length||
    !int(c.CharacterRoll,0,9999)||!int(c.ResourceRoll,0,9999)||!int(c.GroupRoll,0,9999)||!int(c.EronyaWeight,1)||!int(c.LegacyWeight,1)||
    !int(c.EronyaWeight+c.LegacyWeight,1)||s.CharacterRoll!==c.CharacterRoll||s.SelectionIndex!==c.ResourceRoll||
    !same(c.CharacterOrder.filter(x=>s.EligibleCharacterIds.includes(x)),s.EligibleCharacterIds))return false;
  const config=c.Configuration;
  if(![2,3].includes(config.Version)||!int(config.BasicCharacterChanceBasisPoints,1,10000)||!label(config.ApprovalId,160)||!label(config.ResourceTableId,160)||
    !emptyTable(config.EconomyTable)||!array(config.Resources,40)||!config.Resources.length||config.Resources.some(r=>!r||!safe(r.Amount,1)||!int(r.Chances,1,10000))||
    config.Resources.length!==offer.Resources.length||config.Resources.some((r,i)=>r.Currency!==offer.Resources[i].Currency||r.Amount!==offer.Resources[i].Amount||r.Chances!==offer.Resources[i].Weight)||
    o.RequestId!==q.RequestId||o.PouchId!==c.Id||o.TimestampUtc!==w.TimestampUtc||o.RewardRulesVersion!==2||o.CharacterOwnedBefore||
    !ids(o.EligibleCharacterIds)||!same(o.EligibleCharacterIds,s.EligibleCharacterIds)||!amounts(o.Amounts,1)||
    (o.CharacterId||null)!==(s.CharacterId||null)||!sameAmounts(o.Amounts,s.RewardAmounts)||
    (o.RewardKind===1?empty(o.CharacterId)||o.Amounts.length!==0:!empty(o.CharacterId)||o.Amounts.length===0))return false;
  return true;
}
export function validGeneralShopReceiptStructure(w){
  if(!w||!native('GuestWalletEvent',w)||w.Kind!==3||!generalShopTimestamp(w.TimestampUtc)||w.PermanentPolicyVersion!==0||
    ['MachineId','MapId','SkinId','SkinProfileId','CharacterId','AbilityId'].some(k=>!empty(w[k]))||
    !neutral('MachineOwnership',w.OwnershipBefore)||!neutral('MachineDrawReceipt',w.Draw)||!amounts(w.Amounts,-Number.MAX_SAFE_INTEGER)||!w.Amounts.length)return false;
  const s=w.ShopReceipt,o=s?.Offer;
  if(!s||!s.Request||!validOffer(o)||![0,1,2].includes(s.RulesVersion)||!int(s.MachineAttemptInCycle,0,4)||
    !int(s.EconomyTypeRoll,0,9999)||!int(s.CharacterRoll,0,9999)||!int(s.SelectionIndex,0,9999)||
    !ids(s.EligibleCharacterIds)||s.EligibleCharacterIds.length>o.MaximumCharacterPool||s.EligibleCharacterIds.some(c=>!o.CharacterIds.includes(c))||
    !amounts(s.RewardAmounts,1)||!(empty(s.CharacterId)||id(s.CharacterId)&&s.EligibleCharacterIds.includes(s.CharacterId))||
    (!empty(s.CharacterId)&&s.RewardAmounts.length!==0)||
    (o.Kind!==0||s.RulesVersion===0)&&(s.MachineAttemptInCycle!==0||s.GuaranteedCharacter))return false;
  const economy=o.EconomyTable&&!empty(o.EconomyTable.Id);
  if((s.RulesVersion===2)!==!!economy||!economy&&s.EconomyTypeRoll!==0)return false;
  if(o.Kind===2&&s.RulesVersion!==2)return validCase(s,w);
  return empty(s.Request.CaseRewardSignature)&&emptyCase(s.Case)&&neutral('GuestPouchOpenReceipt',s.CaseOpening);
}
// Recreate field declaration order, excluding derived properties. This matches
// JsonUtility's field-only wire; the native golden wires verify it independently.
function ordered(type,v){
  if(v===null)return null;
  if(type.endsWith('[]'))return v.map(x=>ordered(type.slice(0,-2),x));
  if(!schemas[type])return v;
  return Object.fromEntries(schemas[type].map(([k,t])=>[k,ordered(t,v[k])]));
}
export function generalShopSignatureInputs(w){
  const s=w.ShopReceipt,offer=ordered('GuestShopOffer',s.Offer);
  if(!offer.EconomyTable||empty(offer.EconomyTable.Id)){delete offer.CharacterCategories;delete offer.EconomyTable;}
  const inputs=[[JSON.stringify(offer),s.OfferSignature]];
  if(s.Offer.Kind===2&&s.RulesVersion!==2){
    const config=ordered('GuestPouchRoomConfiguration',s.Case.Configuration);delete config.EconomyTable;
    inputs.push([JSON.stringify(config)+':'+s.Case.EronyaWeight+':'+s.Case.LegacyWeight,s.Request.CaseRewardSignature]);
  }
  return inputs;
}
