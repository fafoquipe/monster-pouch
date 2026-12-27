import {createCipheriv,createDecipheriv,randomBytes} from 'node:crypto';
import {accountBinding,CommerceFault,sha256} from './common.mjs';
import {UGS_ISSUER} from './cloudflare/ugs-auth.mjs';
import {CanonicalProfiles} from '../online-hosting/canonical-profile.mjs';
import {projectLegacyRights} from '../online-hosting/legacy-recognized-state.mjs';
import {CANONICAL_COMMERCE as ns,CANONICAL_AUTHORITY,canonicalDebt} from './canonical-wallet.mjs';
const fail=(code='canonical_commerce_corrupt',status=503)=>{throw new CommerceFault(status,code);};
const safe=v=>Number.isSafeInteger(v)&&v>=0;
const hash=v=>typeof v==='string'&&/^[a-f0-9]{64}$/.test(v);
const same=(a,b)=>JSON.stringify(a)===JSON.stringify(b);
const maps=['map:lounge','map:casino-night'];
export const CANONICAL_MAP_REQUEST_POLICY=Object.freeze({maxRequestsPerAccount:62,maxAlreadyOwnedRequests:60});
const purchaseKey=id=>ns+'purchase:'+id;
// A lease is durable before I/O. Repeated failures back off without winning the
// head of the due queue again; a lost response is safe to inspect on the next try.
const retryDelay=attempts=>Math.min(21600000,30000*2**Math.min(attempts,10));

// Uses the very same canonical account row as match awards and skin purchases.
// There is no paid balance, mirror credit or cross-object balance transfer.
export class CanonicalCommerceLedger {
  constructor(store,{profiles=new CanonicalProfiles(store),encryptionKey}={}){
    if(!(profiles instanceof CanonicalProfiles)||profiles.store!==store||!Buffer.isBuffer(encryptionKey)||encryptionKey.length!==32)
      throw Error('same_canonical_store_and_server_key_required');
    this.store=store;this.profiles=profiles;this.key=Buffer.from(encryptionKey);
  }
  transaction(fn){return this.store.atomic(fn);}
  eligible(principal){
    const account=accountBinding(principal);
    if(principal.issuer!==UGS_ISSUER||!/^[-A-Za-z0-9_]{1,96}$/.test(principal.subject)||principal.commerceLinked!==true)
      fail('linked_account_required',403);
    const user='ugs:'+principal.subject;
    this.profiles.account(user); // Existing enrollment/approved legacy only; never create one here.
    return {account,user};
  }
  bind(principal){
    const {account,user}=this.eligible(principal);
    this.transaction(()=>{
      const key=ns+'binding:'+account;
      if(this.store.has('migration',key)){
        if(this.store.get('migration',key)!==user)fail('receipt_conflict',409);
      }else this.store.set('migration',key,user);
    });
    return account;
  }
  user(account){
    if(!hash(account))fail();
    const user=this.store.get('migration',ns+'binding:'+account);
    if(typeof user!=='string'||!/^ugs:[-A-Za-z0-9_]{1,96}$/.test(user)||
      accountBinding({verified:true,issuer:UGS_ISSUER,subject:user.slice(4)})!==account)fail();
    return user;
  }
  balance(account){return this.profiles.account(this.user(account)).earnedSaturnkens;}
  debt(account){return canonicalDebt(this.store,this.user(account));}
  seal(token,id){
    const iv=randomBytes(12),cipher=createCipheriv('aes-256-gcm',this.key,iv);cipher.setAAD(Buffer.from(id));
    return this.sealWithCipher(cipher,iv,token);
  }
  sealWithCipher(cipher,iv,token){
    const encrypted=Buffer.concat([cipher.update(token,'utf8'),cipher.final()]);
    return Buffer.concat([iv,cipher.getAuthTag(),encrypted]).toString('base64');
  }
  token(row){
    const bytes=Buffer.from(row.token_box,'base64'),cipher=createDecipheriv('aes-256-gcm',this.key,bytes.subarray(0,12));
    cipher.setAAD(Buffer.from(row.id));cipher.setAuthTag(bytes.subarray(12,28));
    const token=Buffer.concat([cipher.update(bytes.subarray(28)),cipher.final()]).toString('utf8');
    if(sha256(token)!==row.id)fail();return token;
  }
  get(id){
    if(!hash(id))fail();
    const key=purchaseKey(id);if(!this.store.has('quota',key)){
      if(this.store.has('migration',ns+'credit:'+id)||this.store.has('migration',ns+'refund:'+id))fail();
      return null;
    }
    const row=this.store.get('quota',key),credit=this.store.get('migration',ns+'credit:'+id);
    if(!row||row.schema!==1||row.id!==id||!hash(row.account)||!/^moe\.saturn\.(40|110|240|520)$/.test(row.product)||
       !safe(row.amount)||row.amount===0||row.amount>100000||typeof row.token_box!=='string'||row.token_box.length>6000||
       ![0,1].includes(row.consumed)||![0,1].includes(row.reversed)||!['created_at','updated_at','next_attempt','attempts'].every(k=>safe(row[k]))||
       !same(credit,{id,account:row.account,product:row.product,amount:row.amount,createdAt:row.created_at}))fail();
    const schedule=['reconcile_attempts','reconcile_next_attempt'];
    if(schedule.some(k=>Object.hasOwn(row,k))&&!schedule.every(k=>safe(row[k])))fail();
    this.user(row.account);
    const refunded=this.store.has('migration',ns+'refund:'+id);
    if(refunded!==(row.reversed===1))fail();
    if(refunded){const r=this.store.get('migration',ns+'refund:'+id);
      if(!r||Object.keys(r).length!==4||r.id!==id||r.account!==row.account||r.amount!==row.amount||!safe(r.createdAt))fail();}
    return row;
  }
  legacyMaps(user,a){
    if(a.legacyRecognitionSchema!==1)return [];
    const record=this.store.get('migration',user);
    return projectLegacyRights(record,this.profiles.catalogue).rights.premiumMapIds.map(id=>'map:'+id);
  }
  entitlement(user,id){
    const key=ns+'entitlement:'+user+':'+id;if(!this.store.has('migration',key))return null;
    const receipt=this.store.get('migration',key);this.validateSpend(receipt,user);
    if(receipt.entitlementId!==id||receipt.status!=='COMMITTED'||!same(receipt,this.store.get('migration',ns+'spend:'+user+':'+receipt.requestId)))fail();
    return receipt;
  }
  validateSpend(r,user){
    if(!r||r.schema!==1||r.userId!==user||!/^[-A-Za-z0-9_]{16,100}$/.test(r.requestId??'')||
       !maps.includes(r.entitlementId)||r.offerId!=='map.'+r.entitlementId.slice(4)||
       !['COMMITTED','ALREADY_OWNED'].includes(r.status)||r.debitedSaturnkens!==(r.status==='COMMITTED'?20:0)||
       !safe(r.profileRevision)||!safe(r.createdAt))fail();
  }
  inventory(account){
    const user=this.user(account),a=this.profiles.account(user),debtSaturnkens=this.debt(account),legacy=this.legacyMaps(user,a);
    return {authority:CANONICAL_AUTHORITY,userId:user,revision:a.revision,
      // Wire compatibility alias; both names represent this SAME canonical balance.
      paidSaturnkens:a.earnedSaturnkens,earnedSaturnkens:a.earnedSaturnkens,debtSaturnkens,spendingLocked:debtSaturnkens>0,
      entitlements:maps.filter(id=>this.entitlement(user,id)||legacy.includes(id)).map(id=>({id,active:debtSaturnkens===0}))};
  }
  checkRequestCapacity(user,owned){
    const prefix=ns+'spend:'+user+':';
    const count=Number(this.store.rows('SELECT count(*) AS n FROM pm_migration WHERE id>=? AND id<?',prefix,prefix+'\uffff')[0]?.n);
    if(!safe(count))fail();
    const grants=maps.filter(id=>this.entitlement(user,id)).length;
    // Two permanent slots remain available for the actual map grants. Replays
    // are resolved before this bound and no historical request is ever deleted.
    if(count>=CANONICAL_MAP_REQUEST_POLICY.maxRequestsPerAccount||
       owned&&count-grants>=CANONICAL_MAP_REQUEST_POLICY.maxAlreadyOwnedRequests)fail('map_request_limit',409);
  }
  spend({account,requestId,offerId,price,entitlement,now}){
    if(!maps.includes(entitlement)||offerId!=='map.'+entitlement.slice(4)||price!==20||!safe(now))fail();
    return this.transaction(()=>{
      const user=this.user(account),a=this.profiles.account(user),key=ns+'spend:'+user+':'+requestId;
      if(this.store.has('migration',key)){
        const r=this.store.get('migration',key);this.validateSpend(r,user);
        if(r.offerId!==offerId)fail('spend_conflict',409);
        if(!this.entitlement(user,entitlement)&&!this.legacyMaps(user,a).includes(entitlement))fail();
        return {status:'ALREADY_APPLIED',requestId,offerId,debitedSaturnkens:r.debitedSaturnkens,entitlementId:entitlement,...this.inventory(account)};
      }
      if(this.debt(account)>0)fail('wallet_debt',409);
      const owned=!!this.entitlement(user,entitlement)||this.legacyMaps(user,a).includes(entitlement),amount=owned?0:price;
      this.checkRequestCapacity(user,owned);
      if(a.earnedSaturnkens<amount)fail('insufficient_funds',409);
      if(!owned&&!safe(a.revision+1))fail('ledger_overflow');
      const r={schema:1,userId:user,requestId,offerId,entitlementId:entitlement,debitedSaturnkens:amount,
        profileRevision:a.revision+(owned?0:1),createdAt:now,status:owned?'ALREADY_OWNED':'COMMITTED'};
      this.store.set('migration',key,r);
      if(!owned){a.earnedSaturnkens-=amount;a.revision++;this.store.set('accounts',user,a);this.store.set('migration',ns+'entitlement:'+user+':'+entitlement,r);}
      return {status:r.status,requestId,offerId,debitedSaturnkens:amount,entitlementId:entitlement,...this.inventory(account)};
    });
  }
  credit({id,account,product,amount,token,now}){
    if(!hash(id)||!safe(amount)||amount===0||amount>100000||typeof token!=='string'||!safe(now))fail();
    return this.transaction(()=>{
      const old=this.get(id);
      if(old){if(old.account!==account||old.product!==product||old.amount!==amount)fail('receipt_conflict',409);return false;}
      const user=this.user(account),a=this.profiles.account(user),debt=this.debt(account),paid=Math.max(0,amount-debt);
      if(!safe(a.earnedSaturnkens+paid)||!safe(a.revision+1))fail('ledger_overflow');
      const row={schema:1,id,account,product,amount,token_box:this.seal(token,id),consumed:0,reversed:0,attempts:0,next_attempt:now,created_at:now,updated_at:now};
      this.store.set('migration',ns+'credit:'+id,{id,account,product,amount,createdAt:now});
      this.store.set('quota',purchaseKey(id),row);
      this.store.set('quota',ns+'debt:'+user,Math.max(0,debt-amount));
      a.earnedSaturnkens+=paid;a.revision++;this.store.set('accounts',user,a);return true;
    });
  }
  refund(id,now){
    return this.transaction(()=>{
      const r=this.get(id);if(!r||r.reversed)return;
      const user=this.user(r.account),a=this.profiles.account(user),debt=this.debt(r.account)+Math.max(0,r.amount-a.earnedSaturnkens);
      if(!safe(debt)||!safe(a.revision+1)||!safe(now))fail('ledger_overflow');
      a.earnedSaturnkens=Math.max(0,a.earnedSaturnkens-r.amount);a.revision++;
      this.store.set('migration',ns+'refund:'+id,{id,account:r.account,amount:r.amount,createdAt:now});
      this.store.set('quota',ns+'debt:'+user,debt);this.store.set('accounts',user,a);
      this.store.set('quota',purchaseKey(id),{...r,reversed:1,updated_at:now});
    });
  }
  claim(id,now){return this.transaction(()=>{
    const r=this.get(id);if(!r||r.consumed||r.reversed||r.next_attempt>now)return false;
    const next=now+retryDelay(r.attempts);
    if(!safe(next)||!safe(r.attempts+1))fail();
    this.store.set('quota',purchaseKey(id),{...r,attempts:r.attempts+1,next_attempt:next,updated_at:now});return true;
  });}
  claimReconcile(id,now){return this.transaction(()=>{
    const r=this.get(id);if(!r||r.reversed||(r.reconcile_next_attempt??0)>now)return false;
    const attempts=r.reconcile_attempts??0,next=now+retryDelay(attempts);
    if(!safe(next)||!safe(attempts+1))fail();
    this.store.set('quota',purchaseKey(id),{...r,reconcile_attempts:attempts+1,reconcile_next_attempt:next});return true;
  });}
  reconciled(id,now){this.transaction(()=>{
    const r=this.get(id);if(!r)return;
    if(!safe(now+900000))fail();
    this.store.set('quota',purchaseKey(id),{...r,reconcile_attempts:0,reconcile_next_attempt:now+900000});
  });}
  consumed(id,now){this.transaction(()=>{const r=this.get(id);if(r&&!r.reversed)this.store.set('quota',purchaseKey(id),{...r,consumed:1,updated_at:now});});}
  page(after='',limit=50){
    const prefix=purchaseKey('');
    return this.store.rows('SELECT id FROM pm_quota WHERE id>? AND id<? ORDER BY id LIMIT ?',prefix+after,prefix+'\uffff',limit)
      .map(r=>({id:r.id.slice(prefix.length)}));
  }
  due(now,limit=50){
    // Bounded SQL range; no scans of other users' archives or match histories.
    const prefix=purchaseKey('');
    return this.store.rows("SELECT id FROM pm_quota WHERE id>=? AND id<? AND json_extract(value,'$.consumed')=0 AND json_extract(value,'$.reversed')=0 AND json_extract(value,'$.next_attempt')<=? ORDER BY json_extract(value,'$.next_attempt'),id LIMIT ?",prefix,prefix+'\uffff',now,limit)
      .map(r=>({id:r.id.slice(prefix.length)}));
  }
}
