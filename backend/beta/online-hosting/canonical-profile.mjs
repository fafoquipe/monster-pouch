import {MatchFault} from '../rooms/match-lifecycle.mjs';
import {verifiedSkinChoices,validateSkinChoices} from './character-skin-entitlements.mjs';
import {canonicalCatalogue} from './canonical-catalogue.mjs';
import {LEGACY_STATE_MAX_BYTES,legacyShape,validateLegacyState,verifyLegacyArchive,projectLegacyRights} from './legacy-recognized-state.mjs';
import {legacyProposalCanonicalV2} from './legacy-proposal-canonical-v2.mjs';
const fail=(code,status=409)=>{throw new MatchFault(status,code);};
const copy=structuredClone, json=JSON.stringify;
const integer=v=>Number.isSafeInteger(v)&&v>=0;
const userId=v=>typeof v==='string'&&/^ugs:[A-Za-z0-9_-]{1,96}$/.test(v);
const identifier=v=>typeof v==='string'&&/^[A-Za-z0-9_.:-]{1,160}$/.test(v);
const hash=v=>typeof v==='string'&&/^[a-f0-9]{64}$/.test(v);
const enrollmentRequest=v=>typeof v==='string'&&/^[A-Za-z0-9_-]{16,100}$/.test(v);
// Frozen release policy, derived from StarterRoster/ChooseStarter. The phone
// chooses only the starter ID; it cannot supply any part of the initial rights.
const starterPolicy='starter:v3-naturalis',starterMonster='cael',starterWhelps=['arboreo','guarda-veterano'];
function shape(v,keys){return !!v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));}
function strings(v,max,{sorted=false}={}){return Array.isArray(v)&&v.length<=max&&v.every(identifier)&&new Set(v).size===v.length&&(!sorted||v.every((x,i)=>!i||v[i-1]<x));}
function stable(v){if(Array.isArray(v))return v.map(stable);if(v&&typeof v==='object')return Object.fromEntries(Object.keys(v).sort().map(k=>[k,stable(v[k])]));return v;}
export async function legacyProposalHash(proposal){return [...new Uint8Array(await crypto.subtle.digest('SHA-256',proposal?.schema===2?legacyProposalCanonicalV2(proposal):new TextEncoder().encode(json(stable(proposal)))))].map(b=>b.toString(16).padStart(2,'0')).join('');}

// A project-owner recognition is deliberately distinct from a verified historical
// server ledger. This private method has NO HTTP or websocket import route.
// The administrative caller must retain the complete original archive, verify its
// hash/identity, and obtain approval of this exact proposal before calling import.
export class CanonicalProfiles {
  constructor(store,{catalogue=canonicalCatalogue,now=Date.now}={}){
    this.store=store;this.now=now;this.catalogue=copy(catalogue);
    this.units=new Map(this.catalogue.units.map(u=>[u.id,u]));
    if(this.units.size!==44||this.catalogue.selectionLimit!==7||!hash(this.catalogue.catalogueSha256))throw Error('canonical_catalogue_required');
  }
  principal(p){if(!userId(p?.id)||!Number.isSafeInteger(p.expiresAt)||p.expiresAt<=this.now())fail('unauthorized',401);}
  validateInventory(inventory){
    if(!shape(inventory,['characterIds','abilityAccess'])||!strings(inventory.characterIds,44,{sorted:true})||!inventory.characterIds.length||
       inventory.characterIds.some(id=>!this.units.has(id))||!shape(inventory.abilityAccess,['unrestricted','entries'])||inventory.abilityAccess.unrestricted!==false||
       !Array.isArray(inventory.abilityAccess.entries)||inventory.abilityAccess.entries.length>44)fail('invalid_canonical_inventory',400);
    let previous='';
    for(const e of inventory.abilityAccess.entries){
      if(!shape(e,['characterId','abilityIds'])||typeof e.characterId!=='string'||e.characterId<=previous||!inventory.characterIds.includes(e.characterId)||
         !strings(e.abilityIds,3,{sorted:true})||!e.abilityIds.length||e.abilityIds.some(id=>!this.units.get(e.characterId).abilityIds.includes(id)))fail('invalid_canonical_inventory',400);
      previous=e.characterId;
    }
  }
  validateBaseline(b){
    if(!shape(b,['trophies','highestTrophies','earthkens','sunkens','earnedSaturnkens','revision','inventory','progress'])||
       !['trophies','highestTrophies','earthkens','sunkens','earnedSaturnkens','revision'].every(k=>integer(b[k]))||b.highestTrophies<b.trophies)fail('invalid_legacy_baseline',400);
    this.validateInventory(b.inventory);
    const p=b.progress;
    if(!shape(p,['level','experience','unlocks','completedMatches'])||!Number.isInteger(p.level)||p.level<1||p.level>10000||!Number.isInteger(p.experience)||p.experience<0||p.experience>2147483647||
       !strings(p.unlocks,1024)||!strings(p.completedMatches,2000))fail('invalid_legacy_progress',400);
  }
  async importApprovedLegacy(proposal,approval,evidence){
    // Snapshot before hashing/awaiting so concurrent caller mutation cannot change
    // the identity, rights or approval between validation and the atomic commit.
    proposal=copy(proposal);approval=copy(approval);
    const v2=proposal?.schema===2,keys=['schema','source','userId','profileId','sourceRevision','archiveSha256','archiveBytes','catalogueSha256','baseline'];
    if(!legacyShape(proposal,v2?[...keys,'legacyState']:keys)||![1,2].includes(proposal.schema)||
       proposal.source!=='owner-approved-legacy'||!userId(proposal.userId)||!identifier(proposal.profileId)||!integer(proposal.sourceRevision)||
       !hash(proposal.archiveSha256)||!Number.isSafeInteger(proposal.archiveBytes)||proposal.archiveBytes<1||proposal.archiveBytes>8388608||
       proposal.catalogueSha256!==this.catalogue.catalogueSha256)fail('legacy_proposal_required',400);
    this.validateBaseline(proposal.baseline);
    if(proposal.sourceRevision!==proposal.baseline.revision||new TextEncoder().encode(json(proposal)).byteLength>(v2?LEGACY_STATE_MAX_BYTES+32768:49152))fail('legacy_proposal_capacity',400);
    if(v2){validateLegacyState(proposal.legacyState,proposal,this.catalogue);await verifyLegacyArchive(proposal,evidence,this.catalogue);}
    const proposalSha256=await legacyProposalHash(proposal);
    if(!legacyShape(approval,['id','policy','proposalSha256'])||!identifier(approval.id)||approval.policy!==(v2?'eronya-legacy-recognition-v2':'eronya-legacy-recognition-v1')||approval.proposalSha256!==proposalSha256)fail('exact_legacy_approval_required',400);
    return this.store.atomic(()=>{
      if(this.store.has('migration',proposal.userId)){
        const old=this.store.get('migration',proposal.userId);
        if(!old||old.proposalSha256!==proposalSha256||(v2?old.approval?.id!==approval.id||old.approval?.policy!==approval.policy||old.approval?.proposalSha256!==approval.proposalSha256:json(old.approval)!==json(approval)))fail('migration_conflict');return copy(old);
      }
      if(this.store.has('accounts',proposal.userId))fail('account_exists');
      // One original profile/archive cannot mint baselines for another account.
      if(this.store.entries('migration').some(([,m])=>m.source==='owner-approved-legacy'&&(m.profileId===proposal.profileId||m.archiveSha256===proposal.archiveSha256)))fail('legacy_source_already_claimed');
      const record={...copy(proposal),proposalSha256,approval:copy(approval),recognizedAt:this.now()};
      // The existing settlement ledger owns canonicalProfileSchema:1. Keep that
      // contract; the separate recognition marker selects the new read DTO only.
      this.store.set('accounts',proposal.userId,{...copy(proposal.baseline),canonicalProfileSchema:1,...(v2?{legacyRecognitionSchema:1}:{}),legacyMigration:proposalSha256,selectedLoadout:null});
      this.store.set('migration',proposal.userId,record);return copy(record);
    });
  }
  enroll(p,body){
    this.principal(p);
    if(!shape(body,['requestId','catalogueSha256','starterId'])||!enrollmentRequest(body.requestId)||typeof body.catalogueSha256!=='string'||typeof body.starterId!=='string')fail('invalid_enrollment_fields',400);
    if(body.catalogueSha256!==this.catalogue.catalogueSha256)fail('enrollment_catalogue_mismatch',400);
    if(body.starterId!==starterMonster)fail('invalid_enrollment_starter',400);
    return this.store.atomic(()=>{
      // Both private imports and enroll share this exact transaction/store. An
      // orphan migration is still an existing identity, never an empty account.
      if(this.store.has('migration',p.id))fail('account_exists');
      if(this.store.has('accounts',p.id)){
        const old=this.store.get('accounts',p.id);
        if(!old||typeof old!=='object'||!Object.hasOwn(old,'serverEnrollment'))fail('account_exists');
        const a=this.account(p.id),e=a.serverEnrollment;
        if(e.requestId!==body.requestId||e.starterId!==body.starterId||e.catalogueSha256!==body.catalogueSha256)fail('enrollment_conflict');
        return this.read(p,{}); // Current state, including any later spending/results.
      }
      const ids=[starterMonster,...starterWhelps].sort();
      if(this.units.get(starterMonster)?.isMonster!==true||starterWhelps.some(id=>this.units.get(id)?.isMonster!==false)||
         ids.some(id=>this.units.get(id)?.abilityIds?.length!==3))fail('enrollment_policy_unavailable',503);
      const createdAt=this.now();if(!integer(createdAt))fail('enrollment_policy_unavailable',503);
      const inventory={characterIds:ids,abilityAccess:{unrestricted:false,entries:ids.map(id=>({characterId:id,abilityIds:[...this.units.get(id).abilityIds].sort()}))}};
      this.validateInventory(inventory);
      const a={canonicalProfileSchema:1,serverEnrollment:{schema:1,source:'server-created',requestId:body.requestId,starterId:starterMonster,policyId:starterPolicy,catalogueSha256:body.catalogueSha256,createdAt},
        trophies:0,highestTrophies:0,earthkens:0,sunkens:0,earnedSaturnkens:0,revision:1,inventory,
        progress:{level:1,experience:0,unlocks:[],completedMatches:[]},
        selectedLoadout:{sourceRevision:0,selection:{monsterId:starterMonster,whelpIds:[...starterWhelps],catalogueSha256:body.catalogueSha256}}};
      this.store.set('accounts',p.id,a);return this.read(p,{});
    });
  }
  account(id){
    const a=this.store.get('accounts',id);
    if(a&&Object.hasOwn(a,'serverEnrollment')){
      const e=a.serverEnrollment;
      if(a.canonicalProfileSchema!==1||Object.hasOwn(a,'legacyMigration')||Object.hasOwn(a,'legacyRecognitionSchema')||this.store.has('migration',id)||
         !shape(e,['schema','source','requestId','starterId','policyId','catalogueSha256','createdAt'])||e.schema!==1||e.source!=='server-created'||
         !enrollmentRequest(e.requestId)||e.starterId!==starterMonster||e.policyId!==starterPolicy||e.catalogueSha256!==this.catalogue.catalogueSha256||!integer(e.createdAt)||!integer(a.revision)||a.revision<1)fail('server_enrollment_corrupt',503);
      this.validateServerCreated(a);
      return a;
    }
    if(!a||a.canonicalProfileSchema!==1||!hash(a.legacyMigration)||Object.hasOwn(a,'legacyRecognitionSchema')&&a.legacyRecognitionSchema!==1)fail('canonical_profile_migration_required',503);
    this.validateBaseline(Object.fromEntries(['trophies','highestTrophies','earthkens','sunkens','earnedSaturnkens','revision','inventory','progress'].map(k=>[k,a[k]])));
    const recognition=this.store.get('migration',id);
    if((recognition?.schema===2||Object.hasOwn(a,'legacyRecognitionSchema'))&&
       (a.legacyRecognitionSchema!==1||recognition?.schema!==2||recognition.userId!==id||recognition.proposalSha256!==a.legacyMigration))fail('legacy_recognition_corrupt',503);
    return a;
  }
  validateServerCreated(a){
    // These are persistent invariants, never a grant or a repair. Legacy rights
    // remain governed by their existing, deliberately less restrictive validator.
    try{
      this.validateBaseline(Object.fromEntries(['trophies','highestTrophies','earthkens','sunkens','earnedSaturnkens','revision','inventory','progress'].map(k=>[k,a[k]])));
      const ids=[starterMonster,...starterWhelps],inventory=a.inventory,p=a.progress,s=a.selectedLoadout;
      if(ids.some(id=>!inventory.characterIds.includes(id)||this.units.get(id)?.abilityIds.length!==3||
         inventory.abilityAccess.entries.find(e=>e.characterId===id)?.abilityIds.length!==3))fail('server_enrollment_corrupt',503);
      if(s!==null){
        if(!shape(s,['sourceRevision','selection'])||!integer(s.sourceRevision)||s.sourceRevision>=a.revision||
           (!shape(s.selection,['monsterId','whelpIds','catalogueSha256'])&&!shape(s.selection,['monsterId','whelpIds','catalogueSha256','skins']))||
           s.selection.catalogueSha256!==this.catalogue.catalogueSha256)fail('server_enrollment_corrupt',503);
        this.validateTeam(a,s.selection.monsterId,s.selection.whelpIds);
        if(Object.hasOwn(s.selection,'skins'))validateSkinChoices(s.selection.skins,[s.selection.monsterId,...s.selection.whelpIds]);
      }
      // Only genesis is zero. Later server awards, purchases and selections must
      // survive replay unchanged while retaining the starter rights above.
      if(a.revision===1&&(['trophies','highestTrophies','earthkens','sunkens','earnedSaturnkens'].some(k=>a[k]!==0)||
         p.level!==1||p.experience!==0||p.unlocks.length!==0||p.completedMatches.length!==0||
         inventory.characterIds.length!==3||inventory.abilityAccess.entries.length!==3||!s||s.sourceRevision!==0||
         s.selection.monsterId!==starterMonster||json(s.selection.whelpIds)!==json(starterWhelps)||
         (s.selection.skins?.length??0)!==0))fail('server_enrollment_corrupt',503);
    }catch{fail('server_enrollment_corrupt',503);}
  }
  read(p,body){
    this.principal(p);
    if(!shape(body,[])&&!shape(body,['matchId','epoch']))fail('invalid_fields',400);
    let receipt=null;
    if(Object.hasOwn(body,'matchId')){
      if(!/^[a-f0-9]{32}$/.test(body.matchId??'')||typeof body.epoch!=='string')fail('invalid_context',400);
      const r=this.store.archivedReceipt(body.matchId);
      if(!r||r.epoch!==body.epoch||!r.users.includes(p.id))fail('receipt_not_found',404);
      receipt={...copy(r),awards:r.awards.filter(a=>a.userId===p.id)};
    }
    const a=this.account(p.id);
    const profile={schema:a.serverEnrollment?3:a.legacyRecognitionSchema===1?2:1,userId:p.id,catalogueSha256:this.catalogue.catalogueSha256,revision:a.revision,trophies:a.trophies,highestTrophies:a.highestTrophies,
      earthkens:a.earthkens,sunkens:a.sunkens,earnedSaturnkens:a.earnedSaturnkens,inventory:copy(a.inventory),progress:copy(a.progress),
      selectedLoadout:copy(a.selectedLoadout),...(a.serverEnrollment?{origin:copy(a.serverEnrollment)}:{migration:{source:'owner-approved-legacy',proposalSha256:a.legacyMigration}}),receipt};
    if(a.legacyRecognitionSchema===1){
      const record=this.store.get('migration',p.id);
      if(!record||record.userId!==p.id||record.proposalSha256!==a.legacyMigration)fail('legacy_recognition_corrupt',503);
      profile.legacyRecognition=projectLegacyRights(record,this.catalogue);
    }
    return profile;
  }
  validateTeam(a,monsterId,whelpIds){
    if(!a.inventory.characterIds.includes(monsterId)||this.units.get(monsterId)?.isMonster!==true||!strings(whelpIds,this.catalogue.selectionLimit)||
       whelpIds.some(id=>!a.inventory.characterIds.includes(id)||this.units.get(id)?.isMonster!==false))fail('unowned_or_invalid_loadout',400);
    const required=Math.min(this.catalogue.selectionLimit,a.inventory.characterIds.filter(id=>!this.units.get(id).isMonster).length);
    if(required<1||whelpIds.length!==required)fail('incomplete_loadout',400);
  }
  select(p,body){
    this.principal(p);
    if((!shape(body,['revision','catalogueSha256','monsterId','whelpIds'])&&!shape(body,['revision','catalogueSha256','monsterId','whelpIds','skins']))||!integer(body.revision)||body.catalogueSha256!==this.catalogue.catalogueSha256)fail('invalid_loadout_fields',400);
    return this.store.atomic(()=>{
      const a=this.account(p.id);this.validateTeam(a,body.monsterId,body.whelpIds);
      const selected={monsterId:body.monsterId,whelpIds:copy(body.whelpIds),catalogueSha256:body.catalogueSha256};
      // Keep legacy selection wire unchanged for callers without cosmetic support.
      if(Object.hasOwn(body,'skins'))selected.skins=verifiedSkinChoices(this.store,p.id,a,{...selected,skins:body.skins});
      // A lost response may be retried with the exact revision and selection.
      if(a.selectedLoadout&&a.selectedLoadout.sourceRevision===body.revision&&json(a.selectedLoadout.selection)===json(selected))return this.read(p,{});
      if(body.revision!==a.revision)fail('profile_revision_conflict');
      if(this.store.entries('matches').some(([,m])=>(m.phase!=='finished'||m.resultVisibleAt>this.now())&&m.reservation.users.includes(p.id))||
         Object.hasOwn(this.store.get('queue','current')?.sessions??{},p.id))fail('loadout_locked');
      if(!Number.isSafeInteger(a.revision+1))fail('ledger_overflow',503);
      a.selectedLoadout={sourceRevision:a.revision,selection:selected};a.revision++;
      this.store.set('accounts',p.id,a);return this.read(p,{});
    });
  }
  loadout(id){const a=this.account(id),s=a.selectedLoadout?.selection;
    if(!s||s.catalogueSha256!==this.catalogue.catalogueSha256)fail('canonical_loadout_required',503);
    this.validateTeam(a,s.monsterId,s.whelpIds);
    return {userId:id,monsterId:s.monsterId,whelpIds:copy(s.whelpIds),abilityAccess:copy(a.inventory.abilityAccess)};
  }
}
