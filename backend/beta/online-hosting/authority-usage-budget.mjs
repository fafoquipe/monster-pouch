const fail=code=>{throw Object.assign(new Error(code),{code,status:503});};
export const authorityAdmissionHeadroom=64;
const safe=n=>Number.isSafeInteger(n)&&n>=0;
// Conservative durable meter for this single coordinator, not provider billing.
// A promise holds headroom; only an outgoing attempt spends it. Never refund IO.
export class AuthorityUsageBudget {
  constructor(store,{now=Date.now,monthlyLimit=4000,dailyLimit=2000,matchHeadroom=authorityAdmissionHeadroom}={}){
    if(!store||!Number.isInteger(monthlyLimit)||monthlyLimit<1||monthlyLimit>4000||!Number.isInteger(dailyLimit)||dailyLimit<1||dailyLimit>2000||
      !Number.isInteger(matchHeadroom)||matchHeadroom<2||matchHeadroom>authorityAdmissionHeadroom||matchHeadroom%2)throw Error('invalid_authority_budget');
    // SQL presence must be independent of JSON truthiness, including JSON null.
    // Adapters without this contract cannot safely distinguish absent/corrupt rows.
    if(typeof store.has!=='function')fail('authority_budget_store_unavailable');
    Object.assign(this,{store,now,monthlyLimit,dailyLimit,matchHeadroom});
  }
  state(){
    const now=this.now();if(!safe(now)||now>8640000000000000)fail('authority_clock_unavailable');
    const month=new Date(now).toISOString().slice(0,7),day=Math.floor(now/86400000),old=this.store.get('quota','authority-invocations');
    const hasUsage=this.store.has('quota','authority-invocations');
    if(hasUsage&&(!old||typeof old!=='object'||Array.isArray(old)||old.schema!==1||!safe(old.lastAt)||now<old.lastAt||!safe(old.monthCount)||!safe(old.dayCount)||
      old.month!==new Date(old.lastAt).toISOString().slice(0,7)||old.day!==Math.floor(old.lastAt/86400000)))fail('authority_budget_integrity');
    const usage={schema:1,month,day,monthCount:old?.month===month?old.monthCount:0,dayCount:old?.day===day?old.dayCount:0,lastAt:now};
    const hasCapacity=this.store.has('quota','authority-capacity');
    const capacity=hasCapacity?this.store.get('quota','authority-capacity'):{schema:1,lastAt:now,claims:[]};
    if(!capacity||typeof capacity!=='object'||Array.isArray(capacity)||capacity.schema!==1||!safe(capacity.lastAt)||now<capacity.lastAt||!Array.isArray(capacity.claims)||capacity.claims.length>75||
      capacity.claims.some(c=>!c||typeof c.key!=='string'||!['match','waiting'].includes(c.kind)||!c.key.startsWith(c.kind+':')||
        !safe(c.allowance)||c.allowance<1||c.allowance>authorityAdmissionHeadroom||!safe(c.remaining)||!safe(c.used)||
        c.remaining!==Math.max(0,c.allowance-c.used)||c.kind==='waiting'&&c.used!==0)||
      new Set(capacity.claims.map(c=>c.key)).size!==capacity.claims.length)fail('authority_budget_integrity');
    capacity.lastAt=now;return {usage,capacity};
  }
  reconcileState(capacity){
    const previous=new Map(capacity.claims.map(c=>[c.key,c])),claims=[],users=new Set();
    for(const [id,m]of this.store.entries('matches'))if(m.phase!=='finished'){
      const key='match:'+id,old=previous.get(key);
      // Existing matches on upgrade reserve conservatively from the live state.
      claims.push(old??{key,kind:'match',allowance:this.matchHeadroom,remaining:this.matchHeadroom,used:0});
      for(const user of m.reservation.users){if(users.has(user))fail('authority_budget_integrity');users.add(user);}
    }
    const queue=this.store.get('queue','current');
    for(const s of Object.values(queue?.sessions??{}))if(['waiting','preparing','active'].includes(s.state)){
      if(users.has(s.userId)||typeof s.activationId!=='string')fail('authority_budget_integrity');
      const key='waiting:'+s.activationId;
      claims.push(previous.get(key)??{key,kind:'waiting',allowance:this.matchHeadroom/2,remaining:this.matchHeadroom/2,used:0});
    }
    if(claims.length>75)fail('authority_admission_capacity');capacity.claims=claims;
  }
  check(usage,held,extra=0){
    if(usage.monthCount+held+extra>this.monthlyLimit)fail('authority_monthly_capacity');
    if(usage.dayCount+held+extra>this.dailyLimit)fail('authority_daily_capacity');
  }
  admissionState(){
    const {usage,capacity}=this.state();this.reconcileState(capacity);
    const held=capacity.claims.reduce((n,c)=>n+c.remaining,0);this.check(usage,held);
    return {usage,capacity,free:{held,monthRemaining:this.monthlyLimit-usage.monthCount-held,dayRemaining:this.dailyLimit-usage.dayCount-held}};
  }
  // A hint promises no capacity. Read/reconcile/check only; denied hints must not
  // spend the shared SQL write allowance. Real IO still calls reserve atomically.
  previewAdmission(){return this.store.atomic(()=>this.admissionState().free);}
  reserveAdmission(){return this.store.atomic(()=>{
    const {usage,capacity,free}=this.admissionState();
    this.store.set('quota','authority-invocations',usage);this.store.set('quota','authority-capacity',capacity);
    return free;
  });}
  reserve({matchId}={}){return this.store.atomic(()=>{
    const {usage,capacity}=this.state();this.reconcileState(capacity);
    const claim=matchId?capacity.claims.find(c=>c.key==='match:'+matchId):null;
    if(matchId&&!claim)fail('authority_reservation_required');
    if(claim?.remaining>0)claim.remaining--;
    const held=capacity.claims.reduce((n,c)=>n+c.remaining,0);
    // Spent headroom allows further calls from free capacity, never others' holds.
    this.check(usage,held,1);if(claim&&claim.used===Number.MAX_SAFE_INTEGER)fail('authority_budget_integrity');
    usage.monthCount++;usage.dayCount++;if(claim)claim.used++;
    this.store.set('quota','authority-invocations',usage);this.store.set('quota','authority-capacity',capacity);
    return {monthRemaining:this.monthlyLimit-usage.monthCount,dayRemaining:this.dailyLimit-usage.dayCount};
  });}
}
