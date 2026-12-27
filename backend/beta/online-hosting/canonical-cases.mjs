import {CONTRACT,MatchFault,VICTORY_REWARD} from '../rooms/match-lifecycle.mjs';
import {calculateVictoryCaseReward,secureTrophyRoadRandomInt} from './trophy-road-rewards.mjs';
const DAY=86400000,MAX=5,kind='canonical-cases-v1';
const id32=s=>typeof s==='string'&&/^[a-f0-9]{32}$/.test(s);
const integer=n=>Number.isSafeInteger(n)&&n>=0;
const bad=(code='case_ledger_invalid',status=503)=>{throw new MatchFault(status,code);};
function exact(body,fields){
  if(!body||typeof body!=='object'||Array.isArray(body)||Object.keys(body).length!==fields.length||fields.some(k=>!Object.hasOwn(body,k)))bad('invalid_case_fields',400);
}
const copy=structuredClone;
const day=ms=>Math.floor(ms/DAY);
const prefix=u=>kind+':'+u+':';
const currencies=['earthkens','sunkens'];
// Only composed over the two isolated beta profiles. Every case comes from
// the immutable awards ledger. The handset cannot submit a victory or a roll.
export class CanonicalCases {
  constructor(road,{randomInt=secureTrophyRoadRandomInt}={}){
    if(!road||typeof road.flush!=='function'||typeof randomInt!=='function')throw Error('case_dependencies_required');
    this.road=road;this.profiles=road.profiles;this.store=road.store;this.randomInt=randomInt;
  }
  visibleWins(user,now){
    const wins=[];
    for(const [id,r] of this.store.entries('receipts')){
      if(r?.winnerId!==user)continue;
      const award=r.awards?.find(a=>a.userId===user);
      if(!id32(id)||r.matchId!==id||r.contract!==CONTRACT||!integer(r.finishedAt)||r.finishedAt>now||
        !['completed','abandonment','round_introduction_abandonment','preparation_abandonment'].includes(r.reason)||r.rewardPolicyId!==VICTORY_REWARD.id||
        r.users?.length!==2||new Set(r.users).size!==2||!r.users.includes(user)||r.awards.length!==2||
        award?.outcome!=='victory'||award.earthkensDelta!==VICTORY_REWARD.earthkens||award.sunkensDelta!==VICTORY_REWARD.sunkens)bad();
      const match=this.store.get('matches',id);
      if(match&&(match.phase!=='finished'||(match.resultVisibleAt??0)>now))continue;
      wins.push({id,at:r.finishedAt});
    }
    return wins.sort((a,b)=>a.at-b.at||(a.id<b.id?-1:1));
  }
  state(user,now){
    const account=this.profiles.account(user);
    if(!integer(now))bad();
    const openings=new Map();
    // The two test profiles are limited to 20 admissions/day. The primary
    // production tables are never scanned, read or changed by this provider.
    const start=prefix(user);
    for(const row of this.store.rows('SELECT id,value FROM pm_migration WHERE id>=? AND id<?',start,start.slice(0,-1)+';')){
      const item=JSON.parse(row.value),r=item?.receipt;
      if(!r||!id32(r.caseId)||row.id!==start+r.caseId||r.userId!==user||!integer(r.profileRevision)||
        r.profileRevision>account.revision||r.profileRevision<2||!integer(item.openedAt)||item.openedAt>now||
        !Array.isArray(r.amounts)||!(r.characterId===null?r.amounts.length===1&&currencies.includes(r.amounts[0]?.currency)&&
          [40,80,160,300].includes(r.amounts[0]?.amount):r.amounts.length===0&&account.inventory.characterIds.includes(r.characterId)))bad();
      openings.set(r.caseId,item);
    }
    let active=[],last=-1,used=0;
    const rollDay=at=>{
      const next=day(at);if(next===last)return;
      active=active.filter(s=>!s.opened||day(openings.get(s.caseId).openedAt)>=next);
      used=0;last=next;
    };
    let verified=0;
    for(const win of this.visibleWins(user,now)){
      rollDay(win.at);
      const opened=openings.get(win.id);
      if(used>=MAX||active.length>=MAX){if(opened)bad();continue;}
      if(opened){if(opened.openedAt<win.at)bad();verified++;}
      active.push({caseId:win.id,slotIndex:active.length,productId:'general',worldId:null,opened:!!opened});
      used++;
    }
    if(verified!==openings.size)bad();
    rollDay(now);
    return {account,openings,slots:active.map((s,i)=>({...s,slotIndex:i}))};
  }
  list(principal,body){
    exact(body,[]);
    return this.store.atomic(()=>{
      this.profiles.principal(principal);
      const now=this.profiles.now(),{account,slots}=this.state(principal.id,now);
      return {schema:1,authority:kind,userId:principal.id,revision:account.revision,serverNow:now,resetAt:(day(now)+1)*DAY,slots};
    });
  }
  async open(principal,body){
    const p=copy(principal);
    exact(body,['caseId']);const {caseId}=body;
    if(!id32(caseId))bad('invalid_case_id',400);
    const result=this.store.atomic(()=>{
      this.profiles.principal(p);
      const now=this.profiles.now(),{account,slots,openings}=this.state(p.id,now);
      const response=(status,receipt)=>({schema:1,authority:kind,status,receipt:copy(receipt),profile:this.profiles.read(p,{})});
      const prior=openings.get(caseId);
      if(prior)return response('ALREADY_APPLIED',prior.receipt);
      if(!slots.some(x=>x.caseId===caseId&&!x.opened))bad('case_not_earned',409);
      this.road.unlocked(p.id);
      // This uses the approved general table, never the road's eligibility
      // function or a synthetic milestone. Commit inventory and receipt together.
      const grant=calculateVictoryCaseReward(account,this.randomInt);
      this.road.apply(account,grant);
      const receipt={userId:p.id,caseId,profileRevision:account.revision,characterId:grant.reward.characterId,amounts:grant.reward.amounts};
      this.store.set('accounts',p.id,account);
      this.store.set('migration',prefix(p.id)+caseId,{openedAt:now,receipt});
      return response('COMMITTED',receipt);
    });
    await this.road.flush();return result;
  }
}
