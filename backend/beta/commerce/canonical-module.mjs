import {CommerceService} from './service.mjs';
import {createCommerceHandler} from './http.mjs';
import {CanonicalCommerceLedger} from './canonical-ledger.mjs';
import {CANONICAL_COMMERCE as ns,CANONICAL_AUTHORITY} from './canonical-wallet.mjs';
import {CommerceFault} from './common.mjs';

class CanonicalCommerceService extends CommerceService {
  wallet(p){const account=this.ledger.bind(p);return {...super.wallet(p),...this.ledger.inventory(account),authority:CANONICAL_AUTHORITY};}
  inventory(p){this.ledger.bind(p);return super.inventory(p);}
  spend(p,body){this.ledger.bind(p);return super.spend(p,body);}
  async verify(p,body){this.ledger.bind(p);return super.verify(p,body);}
  result(account,id,status,credited){return {...super.result(account,id,status,credited),...this.ledger.inventory(account)};}
  // Canonical callers also get independent receipt attempts when using the
  // batch API directly. The legacy wallet's refund policy remains unchanged.
  async reconcilePurchases({after='',limit=50,beforeEach}={}){
    if(!/^([a-f0-9]{64})?$/.test(after)||!Number.isInteger(limit)||limit<1||limit>100||
       beforeEach!==undefined&&typeof beforeEach!=='function')throw Error('invalid_batch_limit');
    const rows=this.ledger.page(after,limit);let pending=false,visited=0;
    for(const {id} of rows){
      if(beforeEach)beforeEach(id); // durable host progress before remote I/O
      try{
        if(!this.ledger.claimReconcile(id,this.now()))continue;
        visited++;await this.reconcilePurchase(id);this.ledger.reconciled(id,this.now());
      }catch{pending=true;}
    }
    return {visited,pending,nextCursor:rows.length===limit?rows.at(-1).id:null};
  }
}

// Private composition only. Mount the handler on the EXISTING fixed room DO.
// authenticate is the verified commerce UGS authenticator, including real server
// Google Play Games link lookup; no principal or account is read from HTTP bodies.
export function createCanonicalCommerceModule(store,{profiles,encryptionKey,products,play,authenticate,now=Date.now,
  enabled=false,authoritativeSpendingReady=false,sourceLedgerReviewed=false,
  allowTestPurchases=false,requireTestPurchases=true,testAccountBindings=[]}={}){
  const ledger=new CanonicalCommerceLedger(store,{profiles,encryptionKey});
  const service=new CanonicalCommerceService({ledger,products,play,now,enabled:enabled===true&&sourceLedgerReviewed===true,
    authoritativeSpendingReady,allowTestPurchases,requireTestPurchases,testAccountBindings});
  const jobs=new CanonicalCommerceJobs(store,service,{now});
  const handle=createCommerceHandler({service,authenticate,now,takeWorkBudget:(_account,principal)=>{
    try{ledger.eligible(principal);}catch(error){
      // Fixed-size durable abuse budget, independent of useful eligible work.
      if(!jobs.takeBudget('rejected',120))throw new CommerceFault(429,'rate_limited');
      throw error;
    }
    return jobs.takeBudget('requests',500);
  }});
  return {ledger,service,jobs,handle};
}

// Bounded round-robin sweep. Persist progress BEFORE each independent I/O so a
// failed receipt or lost job response cannot pin the sweep to its first page.
// Each receipt retains a durable retry deadline; no error is treated as refund.
export class CanonicalCommerceJobs {
  constructor(store,service,{now=Date.now}={}){Object.assign(this,{store,service,now});}
  takeBudget(kind,cap){
    return this.store.atomic(()=>{
      const key=ns+'budget:'+kind,day=Math.floor(this.now()/86400000),old=this.store.get('quota',key);
      if(this.store.has('quota',key)&&(!old||!Number.isSafeInteger(old.day)||!Number.isSafeInteger(old.used)||old.used<0))throw new CommerceFault(503,'canonical_commerce_corrupt');
      const used=old?.day===day?old.used:0;
      if(used>=cap)return false;
      this.store.set('quota',key,{day,used:used+1});return true;
    });
  }
  async tick(){
    const key=ns+'job',now=this.now();
    const state=this.store.atomic(()=>{
      const old=this.store.has('quota',key)?this.store.get('quota',key):{until:0,cursor:''};
      if(!old)throw new CommerceFault(503,'canonical_commerce_corrupt');
      if(!Number.isSafeInteger(old.until)||old.until<0||!/^([a-f0-9]{64})?$/.test(old.cursor))throw new CommerceFault(503,'canonical_commerce_corrupt');
      if(old.until>now||!this.takeBudget('jobs',96))return null;
      this.store.set('quota',key,{...old,until:now+900000});return old;
    });
    if(!state)return {status:'SKIPPED',visited:0};
    let pending=false,visited=0;
    for(const {id} of this.service.ledger.due(now,2)){
      try{await this.service.fulfill(id);const r=this.service.ledger.get(id);pending||=!r.consumed&&!r.reversed;}catch{pending=true;}
    }
    const result=await this.service.reconcilePurchases({after:state.cursor,limit:2,
      beforeEach:id=>this.store.atomic(()=>this.store.set('quota',key,{until:now+900000,cursor:id}))});
    visited=result.visited;pending||=result.pending;
    this.store.atomic(()=>this.store.set('quota',key,{until:now+900000,cursor:result.nextCursor??''}));
    return {status:pending?'RETRY_PENDING':'OK',visited};
  }
}
