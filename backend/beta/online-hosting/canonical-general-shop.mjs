import {MatchFault} from '../rooms/match-lifecycle.mjs';
import {CanonicalProfiles} from './canonical-profile.mjs';
import {validGeneralShopReceiptStructure,generalShopSignatureInputs} from './general-shop-receipt-schema.mjs';

export const GENERAL_SHOP_NAMESPACE='canonical-general-shop:v1:';
export const GENERAL_SHOP_AUTHORITY='canonical-general-shop-v1';
const copy=structuredClone, json=JSON.stringify;
const safe=v=>Number.isSafeInteger(v)&&v>=0;
const id=v=>typeof v==='string'&&/^[A-Za-z0-9_-]{1,64}$/.test(v);
const hash=v=>typeof v==='string'&&/^[a-f0-9]{64}$/.test(v);
const nativeHash=v=>typeof v==='string'&&/^[A-F0-9]{64}$/.test(v);
const shape=(v,keys)=>!!v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const validPin=p=>shape(p,['id','sourceSha256','characterCatalogueSha256','catalogueVersion','catalogueSignature'])&&id(p.id)&&hash(p.sourceSha256)&&
  hash(p.characterCatalogueSha256)&&Number.isSafeInteger(p.catalogueVersion)&&p.catalogueVersion>0&&nativeHash(p.catalogueSignature);
const fail=(code,status=409)=>{throw new MatchFault(status,code);};
const key=(kind,user,request='')=>GENERAL_SHOP_NAMESPACE+kind+':'+user+(request?':'+request:'');
const stable=v=>Array.isArray(v)?v.map(stable):v&&typeof v==='object'?Object.fromEntries(Object.keys(v).sort().map(k=>[k,stable(v[k])])):v;
const same=(a,b)=>json(stable(a))===json(stable(b));
export async function generalShopDigest(text){return [...new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(text)))].map(b=>b.toString(16).padStart(2,'0')).join('');}
export const generalShopReceiptCommitDigest=receipt=>generalShopDigest('canonical-general-shop:receipt-commit:v1\n'+json(stable(receipt)));

// Only a server-composed native dependency may evaluate this input. No public
// commit method and no route accepting an evaluation/result from the phone.
export class CanonicalGeneralShop {
  constructor(store,{profiles=new CanonicalProfiles(store),native,enginePin,flush,maxHistory=512}={}){
    if(!(profiles instanceof CanonicalProfiles)||profiles.store!==store)throw Error('same_canonical_profile_store_required');
    if(!native||typeof native.evaluate!=='function'||typeof native.quote!=='function'||typeof flush!=='function')throw Error('trusted_native_shop_and_durable_flush_required');
    if(!validPin(enginePin)||enginePin.characterCatalogueSha256!==profiles.catalogue.catalogueSha256)throw Error('native_shop_pin_required');
    if(!Number.isInteger(maxHistory)||maxHistory<1||maxHistory>512)throw Error('bounded_shop_history_required');
    this.store=store;this.profiles=profiles;this.native=native;this.pin=copy(enginePin);this.flush=flush;this.maxHistory=maxHistory;
  }
  request(body){
    if(!shape(body,['requestId','expectedRevision','offerId','payment','catalogueVersion','catalogueSignature','caseRewardSignature'])||!id(body.requestId)||body.requestId.length<16||
      !safe(body.expectedRevision)||!id(body.offerId)||!Number.isInteger(body.payment)||body.payment<0||body.payment>3||
      !Number.isSafeInteger(body.catalogueVersion)||body.catalogueVersion<1||!nativeHash(body.catalogueSignature)||
      body.caseRewardSignature!==null&&!nativeHash(body.caseRewardSignature))fail('invalid_general_shop_request',400);
    // Normalize field order before awaits, comparison and persistence.
    return Object.fromEntries(['requestId','expectedRevision','offerId','payment','catalogueVersion','catalogueSignature','caseRewardSignature'].map(k=>[k,body[k]]));
  }
  debt(user){
    const k='canonical-commerce:v1:debt:'+user;
    if(!this.store.has('quota',k))return 0;
    const d=this.store.get('quota',k);if(!safe(d))fail('canonical_commerce_corrupt',503);return d;
  }
  unlocked(user){
    if(this.debt(user)>0)fail('general_shop_debt');
    if(Object.hasOwn(this.store.get('queue','current')?.sessions??{},user)||
      this.store.entries('matches').some(([,m])=>(m.phase!=='finished'||m.resultVisibleAt>this.profiles.now())&&m.reservation.users.includes(user)))fail('general_shop_profile_locked');
  }
  state(user){
    const prefix=key('receipt',user)+':';
    // Both prefixes end in ':'. Its ASCII successor bounds every suffix,
    // including malformed non-BMP orphan keys that a U+FFFF sentinel misses.
    const count=Number(this.store.rows('SELECT count(*) AS n FROM pm_migration WHERE id>=? AND id<?',prefix,prefix.slice(0,-1)+';')[0]?.n);
    const witnessPrefix=key('witness',user)+':';
    const witnessCount=Number(this.store.rows('SELECT count(*) AS n FROM pm_migration WHERE id>=? AND id<?',witnessPrefix,witnessPrefix.slice(0,-1)+';')[0]?.n);
    if(!safe(count)||count>this.maxHistory||!safe(witnessCount)||witnessCount!==count)fail('general_shop_ledger_corrupt',503);
    const s=this.store.get('preparation',key('state',user));
    if(s===null){if(this.store.has('preparation',key('state',user))||count!==0)fail('general_shop_ledger_corrupt',503);return {schema:1,requests:[]};}
    if(!shape(s,['schema','requests'])||s.schema!==1||!Array.isArray(s.requests)||s.requests.length>this.maxHistory||
      s.requests.some(x=>!id(x)||x.length<16)||new Set(s.requests).size!==s.requests.length||count!==s.requests.length)fail('general_shop_ledger_corrupt',503);
    return s;
  }
  receipt(user,request,profileId){
    const k=key('receipt',user,request),r=this.store.get('migration',k);
    if(!r){if(this.store.has('migration',k))fail('general_shop_ledger_corrupt',503);return null;}
    if(!shape(r,['schema','userId','request','enginePin','profileRevision','createdAt','walletReceipt','characterUnlocks','abilityUnlocks'])||r.schema!==1||r.userId!==user||
      r.request?.requestId!==request||!safe(r.profileRevision)||r.profileRevision!==r.request.expectedRevision+1||!safe(r.createdAt)||
      !validPin(r.enginePin)||r.enginePin.catalogueVersion!==r.request.catalogueVersion||r.enginePin.catalogueSignature!==r.request.catalogueSignature||
      new TextEncoder().encode(json(r)).length>131072)fail('general_shop_ledger_corrupt',503);
    try{this.request(r.request);}catch{fail('general_shop_ledger_corrupt',503);}
    this.validateReceiptPayload(r.request,r,profileId,'general_shop_ledger_corrupt','general_shop_ledger_corrupt');
    return r;
  }
  witness(user,request,receipt){
    const w=this.store.get('migration',key('witness',user,request));
    if(!shape(w,['schema','userId','requestId','profileRevision','receiptSha256'])||w.schema!==1||w.userId!==user||w.requestId!==request||
      w.profileRevision!==receipt.profileRevision||!hash(w.receiptSha256))fail('general_shop_ledger_corrupt',503);
    return w;
  }
  snapshot(user,serverProfileId){
    const account=this.profiles.account(user),state=this.state(user),legacy=this.store.get('migration',user);
    if(!account.serverEnrollment&&(legacy?.schema!==2||legacy.userId!==user||legacy.proposalSha256!==account.legacyMigration))fail('general_shop_native_legacy_state_required',503);
    const profileId=legacy?.legacyState?.guest?.ProfileId??serverProfileId;
    if(typeof profileId!=='string'||!/^[A-Fa-f0-9]{32}$/.test(profileId))fail('general_shop_ledger_corrupt',503);
    let revision=-1;
    const characters=new Set(),unlockIds=new Set(),proofs=[];
    const history=state.requests.map(request=>{
      const r=this.receipt(user,request,profileId);
      // Other canonical writers may consume revisions between purchases. Never
      // sort/repair this index: its order must agree with committed revisions.
      if(!r||r.profileRevision<=revision||r.profileRevision>account.revision)fail('general_shop_ledger_corrupt',503);
      const witness=this.witness(user,request,r);
      const {walletReceipt,characterUnlocks,abilityUnlocks,...header}=r;proofs.push({header,witness});
      revision=r.profileRevision;
      for(const c of r.characterUnlocks){
        if(characters.has(c.CharacterId)||!account.inventory.characterIds.includes(c.CharacterId))fail('general_shop_ledger_corrupt',503);
        characters.add(c.CharacterId);
      }
      for(const u of [...r.characterUnlocks,...r.abilityUnlocks]){
        if(unlockIds.has(u.ReceiptId))fail('general_shop_ledger_corrupt',503);unlockIds.add(u.ReceiptId);
      }
      for(const b of r.abilityUnlocks)
        if(!account.inventory.abilityAccess.entries.some(e=>e.characterId===b.CharacterId&&e.abilityIds.includes(b.AbilityId)))fail('general_shop_ledger_corrupt',503);
      return {walletReceipt:r.walletReceipt,characterUnlocks:r.characterUnlocks,abilityUnlocks:r.abilityUnlocks};
    });
    return {account,state,legacyGuest:legacy?.legacyState?.guest??null,history,proofs};
  }
  nativeSnapshot({account,state,legacyGuest,history}){return {account,state,legacyGuest,history};}
  response(p,r,status){return {schema:1,status,authority:GENERAL_SHOP_AUTHORITY,receipt:copy(r),profile:this.profiles.read(p,{})};}
  retry(p,request,serverProfileId,deferConflict=false){
    const k=key('receipt',p.id,request.requestId);
    if(!this.store.has('migration',k))return null;
    // Validate the complete index and every referenced payload before returning
    // success, including when debt or the current build/catalogue has changed.
    const snapshot=this.snapshot(p.id,serverProfileId);
    const r=this.receipt(p.id,request.requestId,snapshot.legacyGuest?.ProfileId??serverProfileId);
    if(!r)fail('general_shop_ledger_corrupt',503);
    if(!deferConflict&&!same(r.request,request))fail('general_shop_request_conflict');
    const state=this.state(p.id);if(!state.requests.includes(request.requestId))fail('general_shop_ledger_corrupt',503);
    return this.response(p,r,'ALREADY_APPLIED');
  }
  envelope(result,inputSha256){
    if(!shape(result,['schema','inputSha256','enginePin','status','walletReceipt','characterUnlocks','abilityUnlocks','quote'])||result.schema!==1||
      result.inputSha256!==inputSha256||!same(result.enginePin,this.pin)||typeof result.status!=='string'||
      new TextEncoder().encode(json(result)).length>131072)fail('general_shop_native_invalid',503);
  }
  async signatures(history,code='general_shop_ledger_corrupt'){
    // WebCrypto stays outside atomic SQLite callbacks. Every caller rechecks the
    // exact snapshot after these awaits, before using history or returning retry.
    for(const r of history)for(const [text,signature]of generalShopSignatureInputs(r.walletReceipt))
      if((await generalShopDigest(text)).toUpperCase()!==signature)fail(code,503);
  }
  async integrity(snapshot){
    for(let i=0;i<snapshot.history.length;i++){
      const {header,witness}=snapshot.proofs[i];
      if(await generalShopReceiptCommitDigest({...header,...snapshot.history[i]})!==witness.receiptSha256)fail('general_shop_ledger_corrupt',503);
    }
    await this.signatures(snapshot.history);
  }
  unchanged(user,serverProfileId,snapshot){
    if(!same(this.snapshot(user,serverProfileId),snapshot))fail('general_shop_revision_conflict');
  }
  async quote(principal,body){
    const p=copy(principal);this.profiles.principal(p);
    if(!shape(body,['offerId'])||!id(body.offerId))fail('invalid_general_shop_quote',400);
    const offerId=body.offerId;
    const serverProfileId=(await generalShopDigest(p.id)).slice(0,32);
    const s=this.store.atomic(()=>{this.unlocked(p.id);return this.snapshot(p.id,serverProfileId);});
    await this.integrity(s);this.profiles.principal(p);
    this.store.atomic(()=>{this.unlocked(p.id);this.unchanged(p.id,serverProfileId,s);});
    const input=json({schema:1,operation:'quote',userId:p.id,enginePin:this.pin,offerId,request:null,...this.nativeSnapshot(s)});
    if(new TextEncoder().encode(input).length>1048576)fail('general_shop_native_capacity',503);
    const digest=await generalShopDigest(input);
    const r=copy(await this.native.quote(input));this.envelope(r,digest);
    this.profiles.principal(p);
    this.store.atomic(()=>{this.unlocked(p.id);if(!same(this.snapshot(p.id,serverProfileId),s))fail('general_shop_revision_conflict');});
    if(!r.quote||r.walletReceipt!==null||!Array.isArray(r.characterUnlocks)||r.characterUnlocks.length!==0||!Array.isArray(r.abilityUnlocks)||r.abilityUnlocks.length!==0)fail('general_shop_native_invalid',503);
    return {schema:1,authority:GENERAL_SHOP_AUTHORITY,status:r.status,enginePin:copy(this.pin),profileRevision:s.account.revision,quote:r.quote};
  }
  async purchase(principal,body){
    const p=copy(principal);this.profiles.principal(p);const request=this.request(body);
    const serverProfileId=(await generalShopDigest(p.id)).slice(0,32);
    const prepared=this.store.atomic(()=>{
      const old=this.retry(p,request,serverProfileId,true);if(old)return {old,snapshot:this.snapshot(p.id,serverProfileId)};
      this.unlocked(p.id);const snapshot=this.snapshot(p.id,serverProfileId);
      if(snapshot.account.revision!==request.expectedRevision)fail('general_shop_revision_conflict');
      if(request.catalogueVersion!==this.pin.catalogueVersion||request.catalogueSignature!==this.pin.catalogueSignature)fail('general_shop_catalogue_conflict');
      if(snapshot.state.requests.length>=this.maxHistory)fail('general_shop_history_capacity',503);
      return {snapshot};
    });
    const s=prepared.snapshot;
    await this.integrity(s);this.profiles.principal(p);
    this.store.atomic(()=>this.unchanged(p.id,serverProfileId,s));
    if(prepared.old){if(!same(prepared.old.receipt.request,request))fail('general_shop_request_conflict');await this.flush();return prepared.old;}
    const input=json({schema:1,operation:'purchase',userId:p.id,enginePin:this.pin,offerId:request.offerId,request,...this.nativeSnapshot(s)});
    if(new TextEncoder().encode(input).length>1048576)fail('general_shop_native_capacity',503);
    const profileId=s.legacyGuest?.ProfileId??serverProfileId;
    const digest=await generalShopDigest(input),result=copy(await this.native.evaluate(input));this.envelope(result,digest);
    let receipt,witness;
    if(result.status==='Committed'){
      this.validateReceiptPayload(request,result,profileId);
      await this.signatures([result],'general_shop_native_invalid');
      const profileRevision=s.account.revision+1;if(!safe(profileRevision))fail('ledger_overflow',503);
      const createdAt=this.profiles.now();if(!safe(createdAt))fail('general_shop_clock_invalid',503);
      receipt={schema:1,userId:p.id,request,enginePin:copy(this.pin),profileRevision,createdAt,
        walletReceipt:result.walletReceipt,characterUnlocks:result.characterUnlocks,abilityUnlocks:result.abilityUnlocks};
      witness={schema:1,userId:p.id,requestId:request.requestId,profileRevision,receiptSha256:await generalShopReceiptCommitDigest(receipt)};
    }
    // Auth can expire while a private native host is evaluating.
    this.profiles.principal(p);
    const commitSnapshot=this.store.atomic(()=>this.snapshot(p.id,serverProfileId));
    await this.integrity(commitSnapshot);this.profiles.principal(p);
    const response=this.store.atomic(()=>{
      this.unchanged(p.id,serverProfileId,commitSnapshot);
      const old=this.retry(p,request,serverProfileId);if(old)return old;
      this.unlocked(p.id);if(!same(this.snapshot(p.id,serverProfileId),s))fail('general_shop_revision_conflict');
      if(result.status!=='Committed'){
        const statuses=['Conflict','InsufficientFunds','Locked','InvalidRequest','NeedsConfiguration','MissingProfile','StarterRequired','LegacyUnavailable','RecoveryRequired','NoEligibleCharacters'];
        if(!statuses.includes(result.status)||result.walletReceipt!==null||!Array.isArray(result.characterUnlocks)||result.characterUnlocks.length||!Array.isArray(result.abilityUnlocks)||result.abilityUnlocks.length||result.quote!==null)fail('general_shop_native_invalid',503);
        fail('general_shop_native_'+result.status,result.status==='NeedsConfiguration'?503:409);
      }
      const a=copy(s.account);this.applyNative(a,request,result,profileId);
      if(!Number.isSafeInteger(a.revision+1))fail('ledger_overflow',503);a.revision++;
      if(a.revision!==receipt.profileRevision)fail('general_shop_revision_conflict');
      // Atomic and same store: native net amounts, ownership, receipt and pity index.
      this.store.set('accounts',p.id,a);
      this.store.set('migration',key('receipt',p.id,request.requestId),receipt);
      this.store.set('migration',key('witness',p.id,request.requestId),witness);
      this.store.set('preparation',key('state',p.id),{schema:1,requests:[...s.state.requests,request.requestId]});
      return this.response(p,receipt,'COMMITTED');
    });
    await this.flush();return response;
  }
  // Structural/binding checks are shared by new native output and persisted
  // receipts. Pricing, reward draws and pity remain exclusively in the C# core.
  validateReceiptPayload(request,r,profileId,code='general_shop_native_invalid',inventoryCode='general_shop_native_inventory_invalid'){
    const w=r.walletReceipt,q=w?.ShopReceipt?.Request;
    if(!validGeneralShopReceiptStructure(w)||w.Id!=='shop-v1:'+request.requestId||w.SourceId!==request.catalogueSignature||
      !shape(q,['RequestId','ProfileId','OfferId','CatalogueSignature','CaseRewardSignature','CatalogueVersion','ExpectedRevision','Payment'])||
      q.RequestId!==request.requestId||q.OfferId!==request.offerId||q.ExpectedRevision!==request.expectedRevision||q.Payment!==request.payment||
      q.CatalogueVersion!==request.catalogueVersion||q.CatalogueSignature!==request.catalogueSignature||
      !(q.CaseRewardSignature===null||q.CaseRewardSignature===''||nativeHash(q.CaseRewardSignature))||
      (q.CaseRewardSignature||null)!==request.caseRewardSignature||q.ProfileId!==profileId||
      w.ShopReceipt.Offer.Id!==request.offerId||!nativeHash(w.ShopReceipt.OfferSignature)||
      typeof w.TimestampUtc!=='string'||!Number.isFinite(Date.parse(w.TimestampUtc))||
      !Array.isArray(w.Amounts)||w.Amounts.length<1||w.Amounts.length>3||
      w.Amounts.some(v=>!shape(v,['Currency','Amount'])||!Number.isInteger(v.Currency)||v.Currency<0||v.Currency>2||!Number.isSafeInteger(v.Amount))||
      new Set(w.Amounts.map(v=>v.Currency)).size!==w.Amounts.length)fail(code,503);
    if(!Array.isArray(r.characterUnlocks)||!Array.isArray(r.abilityUnlocks))fail(code,503);
    const character=w.ShopReceipt.CharacterId;
    if(character===null||character===''){
      if(r.characterUnlocks.length||r.abilityUnlocks.length)fail(code,503);return {character:null,ids:[]};
    }
    const unit=this.profiles.units.get(character),c=r.characterUnlocks[0];
    if(!id(character)||!unit||r.characterUnlocks.length!==1||
      !shape(c,['ReceiptId','CharacterId','TimestampUtc','Source'])||c.CharacterId!==character||c.ReceiptId!==w.Id+':character'||c.Source!==6||c.TimestampUtc!==w.TimestampUtc||
      r.abilityUnlocks.length!==3)fail(inventoryCode,503);
    const ids=[];
    for(const b of r.abilityUnlocks){
      if(!shape(b,['ReceiptId','CharacterId','AbilityId','Source','TimestampUtc'])||b.CharacterId!==character||b.Source!==6||b.TimestampUtc!==w.TimestampUtc||
        typeof b.ReceiptId!=='string'||!/^character-tricks:v1:[A-F0-9]{64}$/.test(b.ReceiptId)||!unit.abilityIds.includes(b.AbilityId))fail(inventoryCode,503);
      ids.push(b.AbilityId);
    }
    if(new Set(ids).size!==3||new Set(r.abilityUnlocks.map(b=>b.ReceiptId)).size!==3)fail(inventoryCode,503);
    return {character,ids};
  }
  applyNative(a,request,r,profileId){
    if(r.quote!==null)fail('general_shop_native_invalid',503);
    const {character,ids}=this.validateReceiptPayload(request,r,profileId),fields=['earthkens','sunkens','earnedSaturnkens'];
    for(const v of r.walletReceipt.Amounts){
      const f=fields[v.Currency],next=a[f]+v.Amount;if(!safe(next))fail('general_shop_balance_invalid',503);a[f]=next;
    }
    if(!character)return;
    if(a.inventory.characterIds.includes(character))fail('general_shop_native_inventory_invalid',503);
    a.inventory.characterIds.push(character);a.inventory.characterIds.sort();
    a.inventory.abilityAccess.entries.push({characterId:character,abilityIds:ids.sort()});
    a.inventory.abilityAccess.entries.sort((x,y)=>x.characterId<y.characterId?-1:1);
    this.profiles.validateInventory(a.inventory);
    // Acquisition changes the required team size. Preserve the saved selection;
    // CanonicalProfiles will require the player to select a complete team again.
    // For server-created profiles its invariant validates selectedLoadout eagerly.
    if(a.selectedLoadout){
      try{this.profiles.validateTeam(a,a.selectedLoadout.selection.monsterId,a.selectedLoadout.selection.whelpIds);}
      catch{a.selectedLoadout=null;}
    }
  }
}
