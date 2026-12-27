import {MatchFault} from '../rooms/match-lifecycle.mjs';
// Independent of canonical inventory's exact wire shape and of the paid-commerce ledger.
// pm_migration is immutable and excluded from technical pruning by PersistentMatchStore.
export const CHARACTER_SKIN_NAMESPACE='character-skin-commerce:v1:';
export const CHARACTER_SKIN_POLICY=Object.freeze({
  id:'eronya-character-skins-v2-2026-12-10',legacyId:'eronya-character-skins-v1-2026-12-10',legacyPrice:40,currency:'Saturnkens',finalTrophies:1800,
  maxRequestsPerAccount:65,maxAlreadyOwnedRequests:60,
  skins:Object.freeze([
    Object.freeze({entitlementId:'skin:pombu-dragon',characterId:'popow',requiresFinalTrophies:true,price:60}),
    Object.freeze({entitlementId:'skin:bugrum-santa-claus',characterId:'bugaloo',requiresFinalTrophies:false,price:40}),
    Object.freeze({entitlementId:'skin:floru-christmas-tree',characterId:'flo',requiresFinalTrophies:false,price:40}),
    Object.freeze({entitlementId:'skin:brol-decorated',characterId:'arboreo',requiresFinalTrophies:false,price:40}),
    Object.freeze({entitlementId:'skin:wudo-nutcracker',characterId:'kayon',requiresFinalTrophies:false,price:60})
  ])
});
const policy=CHARACTER_SKIN_POLICY,copy=structuredClone;
const integer=v=>Number.isSafeInteger(v)&&v>=0;
const requestId=v=>typeof v==='string'&&/^[A-Za-z0-9_-]{16,100}$/.test(v);
const shape=(v,keys)=>!!v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const offer=id=>policy.skins.find(s=>s.entitlementId===id);
const fail=(code,status=409)=>{throw new MatchFault(status,code);};
const key=(kind,user,id)=>CHARACTER_SKIN_NAMESPACE+kind+':'+user+':'+id;
const receiptKeys=['schema','policy','userId','requestId','entitlementId','characterId','currency','debitedSaturnkens',
  'profileRevision','earnedSaturnkensAfter','highestTrophiesAtPurchase','createdAt','status'];

export function validateCharacterSkinReceipt(r,user) {
    const s=offer(r?.entitlementId);
    if(!shape(r,receiptKeys)||r.schema!==1||(r.policy!==policy.id&&r.policy!==policy.legacyId)||r.userId!==user||!requestId(r.requestId)||
       !s||r.characterId!==s.characterId||r.currency!==policy.currency||!integer(r.profileRevision)||
       !integer(r.earnedSaturnkensAfter)||!integer(r.highestTrophiesAtPurchase)||!integer(r.createdAt)||
       !['COMMITTED','ALREADY_OWNED'].includes(r.status)||r.debitedSaturnkens!==(r.status==='COMMITTED'?(r.policy===policy.legacyId?policy.legacyPrice:s.price):0)||
       s.requiresFinalTrophies&&r.highestTrophiesAtPurchase<policy.finalTrophies)fail('skin_ledger_corrupt',503);
    return r;
  }
export function readCharacterSkinEntitlement(store,user,id) {
    const entitlementKey=key('entitlement',user,id);
    if(!store.has('migration',entitlementKey))return null;
    const grant=store.get('migration',entitlementKey);
    validateCharacterSkinReceipt(grant,user);
    if(grant.entitlementId!==id||grant.status!=='COMMITTED')fail('skin_ledger_corrupt',503);
    const receipt=store.get('migration',key('request',user,grant.requestId));
    if(JSON.stringify(receipt)!==JSON.stringify(grant))fail('skin_ledger_corrupt',503);
    return grant;
  }

// Closed public selection shape. Empty or absent means every character uses base.
export function validateSkinChoices(value,characters) {
  if(!Array.isArray(value)||value.length>5)fail('invalid_skin_selection',400);
  let previous='';
  for(const e of value) {
    if(!shape(e,['characterId','skinId'])||typeof e.characterId!=='string'||typeof e.skinId!=='string'||e.characterId<=previous||
       !characters.includes(e.characterId)||!policy.skins.some(s=>s.characterId===e.characterId&&s.entitlementId==='skin:'+e.skinId))fail('invalid_skin_selection',400);
    previous=e.characterId;
  }
  return copy(value);
}
export function verifiedSkinChoices(store,user,account,selection) {
  const choices=validateSkinChoices(Object.hasOwn(selection,'skins')?selection.skins:[],[selection.monsterId,...selection.whelpIds]);
  for(const e of choices)if(!account.inventory.characterIds.includes(e.characterId)||
    !readCharacterSkinEntitlement(store,user,'skin:'+e.skinId))fail('skin_not_owned');
  return choices;
}
// No inventory, balances, account IDs, revisions or provider metadata may cross.
export function validateReservationCosmetics(value,loadouts) {
  if(!shape(value,['schema','seats'])||value.schema!==1||!Array.isArray(value.seats)||value.seats.length!==2||!Array.isArray(loadouts)||loadouts.length!==2)
    fail('invalid_reserved_cosmetics',503);
  try {
    return {schema:1,seats:value.seats.map((seat,i)=>{
      if(!shape(seat,['skins']))fail('invalid_reserved_cosmetics',503);
      return {skins:validateSkinChoices(seat.skins,[loadouts[i].monsterId,...loadouts[i].whelpIds])};
    })};
  }catch{fail('invalid_reserved_cosmetics',503);}
}
