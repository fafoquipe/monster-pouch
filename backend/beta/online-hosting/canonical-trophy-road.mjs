import {MatchFault} from '../rooms/match-lifecycle.mjs';
import {CanonicalProfiles} from './canonical-profile.mjs';
import {trophyRoadCatalogue,calculateTrophyRoadReward,validateTrophyRoadReward,legacyTrophyRoadClaims,trophyRoadReachedWorldIds,secureTrophyRoadRandomInt} from './trophy-road-rewards.mjs';

export const TROPHY_ROAD_AUTHORITY='canonical-trophy-road-v1';
export const TROPHY_ROAD_NAMESPACE='canonical-trophy-road:v1:';
const copy=structuredClone,json=JSON.stringify;
const safe=v=>Number.isSafeInteger(v)&&v>=0;
const hash=v=>typeof v==='string'&&/^[a-f0-9]{64}$/.test(v);
const shape=(v,keys)=>!!v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const unique=v=>Array.isArray(v)&&new Set(v).size===v.length;
const fail=(code,status=409)=>{throw new MatchFault(status,code);};
const receiptPrefix=user=>TROPHY_ROAD_NAMESPACE+'receipt:'+user+':';
const receiptKey=(user,milestone)=>receiptPrefix(user)+milestone;
const currencies=['earthkens','sunkens','earnedSaturnkens'];

// The separate rewards policy owns secure sampling as well as reward math.
export const trophyRoadRandomInt=secureTrophyRoadRandomInt;

export class CanonicalTrophyRoad {
  constructor(store,{profiles=new CanonicalProfiles(store),flush,randomInt=trophyRoadRandomInt}={}){
    if(!(profiles instanceof CanonicalProfiles)||profiles.store!==store)throw Error('same_canonical_profile_store_required');
    if(typeof flush!=='function'||typeof randomInt!=='function')throw Error('durable_trophy_road_dependencies_required');
    this.store=store;this.profiles=profiles;this.flush=flush;this.randomInt=randomInt;
    this.catalogue=copy(trophyRoadCatalogue);
    if(this.catalogue.schema!==1||!hash(this.catalogue.catalogueSha256)||!Array.isArray(this.catalogue.milestones)||this.catalogue.milestones.length!==36)throw Error('trophy_road_catalogue_required');
    this.milestones=new Map(this.catalogue.milestones.map(m=>[m.milestoneId,m]));
    if(this.milestones.size!==36||this.catalogue.milestones.some((m,i)=>typeof m.milestoneId!=='string'||!m.milestoneId.length||!safe(m.requiredTrophies)||m.requiredTrophies!==(i+1)*50))throw Error('trophy_road_catalogue_required');
  }
  milestone(id){
    // Map lookup uses the complete, case-sensitive catalogue ID. Prefixes,
    // alternate numbers, coercions and client-supplied reward fields never pass.
    if(typeof id!=='string'||!this.milestones.has(id))fail('invalid_trophy_road_milestone',400);
    return this.milestones.get(id);
  }
  legacy(user,account){
    if(account.serverEnrollment)return {guest:null,claims:[]};
    const record=this.store.get('migration',user);
    if(account.legacyRecognitionSchema!==1||record?.schema!==2||record.userId!==user||record.proposalSha256!==account.legacyMigration||!record.legacyState?.guest)fail('trophy_road_legacy_state_required',503);
    let claims;
    try{claims=legacyTrophyRoadClaims(record.legacyState.guest);}catch{fail('trophy_road_legacy_corrupt',503);}
    if(!Array.isArray(claims)||claims.length>36||!unique(claims.map(c=>c?.milestoneId))||claims.some(c=>!this.milestones.has(c?.milestoneId)))fail('trophy_road_legacy_corrupt',503);
    return {guest:record.legacyState.guest,claims};
  }
  receipt(user,milestone,account){
    const key=receiptKey(user,milestone.milestoneId),r=this.store.get('migration',key);
    if(r===null){if(this.store.has('migration',key))fail('trophy_road_ledger_corrupt',503);return null;}
    if(!shape(r,['schema','userId','milestoneId','catalogueSha256','highestTrophiesAtClaim','profileRevision','createdAt','reward'])||
      r.schema!==1||r.userId!==user||r.milestoneId!==milestone.milestoneId||r.catalogueSha256!==this.catalogue.catalogueSha256||
      !safe(r.highestTrophiesAtClaim)||r.highestTrophiesAtClaim<milestone.requiredTrophies||r.highestTrophiesAtClaim>account.highestTrophies||
      !safe(r.profileRevision)||r.profileRevision<2||r.profileRevision>account.revision||!safe(r.createdAt)||
      !validateTrophyRoadReward(r.reward)||r.reward.milestoneId!==r.milestoneId||json(r).length>32768)fail('trophy_road_ledger_corrupt',503);
    if(r.reward.characterId){
      const unit=this.profiles.units.get(r.reward.characterId),entry=account.inventory.abilityAccess.entries.find(e=>e.characterId===r.reward.characterId);
      if(!unit||!account.inventory.characterIds.includes(unit.id)||!entry||unit.abilityIds.some(id=>!entry.abilityIds.includes(id)))fail('trophy_road_ledger_corrupt',503);
    }
    return r;
  }
  snapshot(user){
    const account=this.profiles.account(user),legacy=this.legacy(user,account),prefix=receiptPrefix(user);
    // ASCII ':' -> ';' bounds every suffix, including corrupt non-BMP keys.
    // IDs are bound parameters; pairLane rewrites only the static table name.
    const count=Number(this.store.rows('SELECT count(*) AS n FROM pm_migration WHERE id>=? AND id<?',prefix,prefix.slice(0,-1)+';')[0]?.n);
    if(!safe(count)||count>36)fail('trophy_road_ledger_corrupt',503);
    const receipts=new Map(),revisions=new Set(),historical=new Map(legacy.claims.map(c=>[c.milestoneId,c]));
    for(const m of this.catalogue.milestones){
      const r=this.receipt(user,m,account);if(!r)continue;
      if(historical.has(m.milestoneId)||revisions.has(r.profileRevision))fail('trophy_road_ledger_corrupt',503);
      receipts.set(m.milestoneId,r);revisions.add(r.profileRevision);
    }
    if(receipts.size!==count)fail('trophy_road_ledger_corrupt',503);
    return {account,legacy,historical,receipts};
  }
  unlocked(user){
    if(Object.hasOwn(this.store.get('queue','current')?.sessions??{},user)||
      this.store.entries('matches').some(([,m])=>(m.phase!=='finished'||m.resultVisibleAt>this.profiles.now())&&m.reservation.users.includes(user)))fail('trophy_road_profile_locked');
  }
  read(principal,body){
    const p=copy(principal);this.profiles.principal(p);
    if(!shape(body,[]))fail('invalid_trophy_road_fields',400);
    return this.store.atomic(()=>{
      this.profiles.principal(p);
      const s=this.snapshot(p.id);
      return {schema:1,authority:TROPHY_ROAD_AUTHORITY,userId:p.id,catalogueSha256:this.catalogue.catalogueSha256,revision:s.account.revision,highestTrophies:s.account.highestTrophies,
        claims:this.catalogue.milestones.map(m=>{
          const historical=s.historical.get(m.milestoneId),claimed=s.receipts.has(m.milestoneId)||!!historical;
          return {milestoneId:m.milestoneId,requiredTrophies:m.requiredTrophies,status:claimed?'CLAIMED':s.account.trophies>=m.requiredTrophies?'AVAILABLE':'LOCKED',legacy:!!historical,pending:!!historical?.pouch&&!historical.opening};
        })};
    });
  }
  response(p,r,status){return {schema:1,authority:TROPHY_ROAD_AUTHORITY,status,receipt:copy(r),profile:this.profiles.read(p,{})};}
  validateAward(milestone,account,result){
    if(!shape(result,['reward','currencies','characterIds','abilityUnlocks'])||!validateTrophyRoadReward(result.reward)||result.reward.milestoneId!==milestone.milestoneId||
      !shape(result.currencies,currencies)||currencies.some(k=>!safe(result.currencies[k]))||!unique(result.characterIds)||result.characterIds.length>1||
      !Array.isArray(result.abilityUnlocks)||result.abilityUnlocks.length>1)fail('trophy_road_reward_invalid',503);
    const amounts=Object.fromEntries(currencies.map(k=>[k,0]));
    for(const v of result.reward.amounts){
      if(!currencies.includes(v.currency)||!safe(v.amount)||v.amount===0||amounts[v.currency]!==0)fail('trophy_road_reward_invalid',503);
      amounts[v.currency]=v.amount;
    }
    if(currencies.some(k=>amounts[k]!==result.currencies[k]))fail('trophy_road_reward_invalid',503);
    const expected=result.reward.characterId?[result.reward.characterId]:[];
    if(json(expected)!==json(result.characterIds)||result.characterIds.some(id=>!this.profiles.units.has(id)||account.inventory.characterIds.includes(id)))fail('trophy_road_reward_invalid',503);
    if(result.characterIds.length){
      const unit=this.profiles.units.get(result.characterIds[0]),entry=result.abilityUnlocks[0];
      if(result.abilityUnlocks.length!==1||!shape(entry,['characterId','abilityIds'])||entry.characterId!==unit.id||
        !unique(entry.abilityIds)||json([...entry.abilityIds].sort())!==json([...unit.abilityIds].sort()))fail('trophy_road_reward_invalid',503);
    }else if(result.abilityUnlocks.length||!currencies.some(k=>result.currencies[k]>0))fail('trophy_road_reward_invalid',503);
  }
  apply(account,result){
    for(const k of currencies){if(!safe(account[k]+result.currencies[k]))fail('ledger_overflow',503);account[k]+=result.currencies[k];}
    account.inventory.characterIds=[...account.inventory.characterIds,...result.characterIds].sort();
    account.inventory.abilityAccess.entries=[...account.inventory.abilityAccess.entries,...result.abilityUnlocks.map(e=>({characterId:e.characterId,abilityIds:[...e.abilityIds].sort()}))].sort((a,b)=>a.characterId<b.characterId?-1:1);
    if(account.selectedLoadout){
      const s=account.selectedLoadout.selection,required=Math.min(this.profiles.catalogue.selectionLimit,account.inventory.characterIds.filter(id=>!this.profiles.units.get(id).isMonster).length);
      if(s.whelpIds.length<required){
        // The canonical selection must contain every available slot. Preserve the
        // player's order and add newly won whelps only while there are free slots.
        const additions=account.inventory.characterIds.filter(id=>!this.profiles.units.get(id).isMonster&&!s.whelpIds.includes(id));
        s.whelpIds=[...s.whelpIds,...additions.slice(0,required-s.whelpIds.length)];
        account.selectedLoadout.sourceRevision=account.revision;
      }
    }
    if(!safe(account.revision+1))fail('ledger_overflow',503);account.revision++;
    this.profiles.validateInventory(account.inventory);
  }
  async claim(principal,body){
    const p=copy(principal);this.profiles.principal(p);
    if(!shape(body,['milestoneId']))fail('invalid_trophy_road_fields',400);
    const milestone=this.milestone(body.milestoneId);
    const response=this.store.atomic(()=>{
      this.profiles.principal(p);
      const s=this.snapshot(p.id),old=s.receipts.get(milestone.milestoneId);
      // Retry precedes queue/eligibility checks: a response lost before entering
      // a duel remains recoverable without new rolls, writes or rewards.
      if(old)return this.response(p,old,'ALREADY_APPLIED');
      const historical=s.historical.get(milestone.milestoneId);
      if(historical)fail(historical.pouch&&!historical.opening?'trophy_road_legacy_pending':'trophy_road_legacy_already_claimed');
      this.unlocked(p.id);
      // A historical peak can also come from a skin entitlement. Only the
      // current server balance can authorize a new grant in this transaction.
      if(s.account.trophies<milestone.requiredTrophies)fail('trophy_road_milestone_locked');
      const createdAt=this.profiles.now();if(!safe(createdAt))fail('trophy_road_clock_invalid',503);
      const reachedWorldIds=trophyRoadReachedWorldIds(s.account,s.legacy.guest);
      const result=copy(calculateTrophyRoadReward(milestone.milestoneId,copy(s.account),{randomInt:this.randomInt,reachedWorldIds}));
      this.validateAward(milestone,s.account,result);
      const account=copy(s.account);this.apply(account,result);
      const receipt={schema:1,userId:p.id,milestoneId:milestone.milestoneId,catalogueSha256:this.catalogue.catalogueSha256,
        highestTrophiesAtClaim:s.account.highestTrophies,profileRevision:account.revision,createdAt,reward:result.reward};
      // Both records share the match/profile transaction and storage guard. The
      // immutable receipt is the idempotency key; there is no separate claim step.
      this.store.set('accounts',p.id,account);
      this.store.set('migration',receiptKey(p.id,milestone.milestoneId),receipt);
      return this.response(p,receipt,'COMMITTED');
    });
    // Sync covers SQLite writes before successful HTTP acknowledgement. A failed
    // flush can be retried by the same milestone without minting a second reward.
    await this.flush();return response;
  }
}
