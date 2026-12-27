import {MatchFault} from '../rooms/match-lifecycle.mjs';
import {CanonicalProfiles} from './canonical-profile.mjs';
import {canonicalDebt} from '../commerce/canonical-wallet.mjs';

import {CHARACTER_SKIN_NAMESPACE,CHARACTER_SKIN_POLICY,validateCharacterSkinReceipt,readCharacterSkinEntitlement} from './character-skin-entitlements.mjs';
export {CHARACTER_SKIN_NAMESPACE,CHARACTER_SKIN_POLICY};
const policy=CHARACTER_SKIN_POLICY,copy=structuredClone;
const integer=v=>Number.isSafeInteger(v)&&v>=0;
const requestId=v=>typeof v==='string'&&/^[A-Za-z0-9_-]{16,100}$/.test(v);
const shape=(v,keys)=>!!v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const offer=id=>policy.skins.find(s=>s.entitlementId===id);
const fail=(code,status=409)=>{throw new MatchFault(status,code);};
const key=(kind,user,id)=>CHARACTER_SKIN_NAMESPACE+kind+':'+user+':'+id;

/** Server-only earned wallet adapter. Caller supplies an authenticated UGS principal.
 * No route is installed here. Never instantiate against a second/empty account store.
 * All callbacks remain synchronous inside the existing store transaction.
 */
export class CharacterSkinCommerce {
  constructor(store,{profiles=new CanonicalProfiles(store)}={}) {
    if(!(profiles instanceof CanonicalProfiles)||profiles.store!==store)throw Error('same_canonical_profile_store_required');
    this.store=store;this.profiles=profiles;
    for(const s of policy.skins)if(!profiles.units.has(s.characterId))throw Error('skin_character_catalogue_mismatch');
  }
  validateReceipt(r,user) {return validateCharacterSkinReceipt(r,user);}
  entitlement(user,id) {return readCharacterSkinEntitlement(this.store,user,id);}
  checkRequestCapacity(user,owned) {
    const prefix=key('request',user,'');
    // Bound index range: no scan of other users or owner-recognition archives.
    const count=Number(this.store.rows('SELECT count(*) AS n FROM pm_migration WHERE id>=? AND id<?',prefix,prefix+'\uffff')[0]?.n);
    if(!integer(count))fail('skin_ledger_corrupt',503);
    const grants=policy.skins.filter(s=>this.entitlement(user,s.entitlementId)).length;
    // Reserve five slots for real purchases: already-owned attempts can never strand a missing skin.
    if(count>=policy.maxRequestsPerAccount||owned&&count-grants>=policy.maxAlreadyOwnedRequests)fail('skin_request_limit');
  }
  snapshot(user,a) {
    const entitlements=[];
    for(const s of policy.skins)if(this.entitlement(user,s.entitlementId)) {
      if(!a.inventory.characterIds.includes(s.characterId))fail('skin_ledger_corrupt',503);
      entitlements.push({id:s.entitlementId,characterId:s.characterId,active:true});
    }
    return {schema:1,userId:user,authority:'canonical-earned-saturnkens',revision:a.revision,
      earnedSaturnkens:a.earnedSaturnkens,entitlements};
  }
  read(principal,body) {
    this.profiles.principal(principal);
    if(!shape(body,[]))fail('invalid_skin_fields',400);
    return this.store.atomic(()=>this.snapshot(principal.id,this.profiles.account(principal.id)));
  }
  purchase(principal,body) {
    this.profiles.principal(principal);
    if(!shape(body,['requestId','entitlementId','currency'])||!requestId(body.requestId)||
       !offer(body.entitlementId)||body.currency!==policy.currency)fail('invalid_skin_purchase',400);
    return this.store.atomic(()=>{
      const user=principal.id,a=this.profiles.account(user),s=offer(body.entitlementId);
      const requestKey=key('request',user,body.requestId),entitlementKey=key('entitlement',user,s.entitlementId);
      const previous=this.store.get('migration',requestKey);
      if(this.store.has('migration',requestKey)) {
        this.validateReceipt(previous,user);
        if(previous.entitlementId!==body.entitlementId||previous.currency!==body.currency)fail('skin_purchase_conflict');
        if(!this.entitlement(user,body.entitlementId))fail('skin_ledger_corrupt',503);
        return {status:'ALREADY_APPLIED',receipt:copy(previous),...this.snapshot(user,a)};
      }
      const owned=this.entitlement(user,s.entitlementId);
      this.checkRequestCapacity(user,owned);
      if(!a.inventory.characterIds.includes(s.characterId))fail('skin_character_required');
      if(s.requiresFinalTrophies&&a.highestTrophies<policy.finalTrophies)fail('skin_trophy_milestone_required');
      if(canonicalDebt(this.store,user)>0)fail('wallet_debt');
      const debit=owned?0:s.price;
      if(a.earnedSaturnkens<debit)fail('skin_insufficient_funds');
      if(!owned&&!Number.isSafeInteger(a.revision+1))fail('ledger_overflow',503);
      const now=this.profiles.now();if(!integer(now))fail('invalid_skin_clock',503);
      const receipt={schema:1,policy:policy.id,userId:user,requestId:body.requestId,entitlementId:s.entitlementId,
        characterId:s.characterId,currency:policy.currency,debitedSaturnkens:debit,profileRevision:a.revision+(owned?0:1),
        earnedSaturnkensAfter:a.earnedSaturnkens-debit,highestTrophiesAtPurchase:a.highestTrophies,createdAt:now,
        status:owned?'ALREADY_OWNED':'COMMITTED'};
      // A successful already-owned request is also bound permanently to this item.
      this.store.set('migration',requestKey,receipt);
      if(!owned) {
        a.earnedSaturnkens-=debit;a.revision++;
        this.store.set('accounts',user,a);
        this.store.set('migration',entitlementKey,receipt);
      }
      return {status:receipt.status,receipt:copy(receipt),...this.snapshot(user,a)};
    });
  }
}
