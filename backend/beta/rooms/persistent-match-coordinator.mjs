import {validateReservationCosmetics} from '../online-hosting/character-skin-entitlements.mjs';
import {validPreparationCommand} from './preparation-command-shape.mjs';
import {Coordinator,emptyState,assertSnapshotCapacity} from './coordinator.mjs';
import {MatchLifecycle,MatchFault,CONTRACT} from './match-lifecycle.mjs';
import {RequestLimiter} from './http-guards.mjs';
const fail=(code,status=409)=>{throw new MatchFault(status,code);};
const clone=structuredClone, json=JSON.stringify;
const canonical=id=>typeof id==='string'&&/^ugs:[A-Za-z0-9_-]{1,96}$/.test(id);
const uuid=()=>crypto.randomUUID().replaceAll('-','');
const bytes=v=>new TextEncoder().encode(json(v)).byteLength;
const exact=(body,keys)=>{if(!body||typeof body!=='object'||Array.isArray(body)||Object.keys(body).some(k=>!keys.includes(k)))fail('invalid_fields',400);};
async function digest(value){return [...new Uint8Array(await crypto.subtle.digest('SHA-256',new TextEncoder().encode(json(value))))].map(b=>b.toString(16).padStart(2,'0')).join('');}
export const PERSISTENT_CONTRACT='eronya-persistent-match-1';
export const persistentLimits=Object.freeze({maxCommands:256,maxJournalBytes:32768,maxRounds:64,maxActive:25,maxSearches:50,
  maxRequestsPerMinute:360,dailyAdmissionLimit:1500,heartbeatMs:75000,reconnectMs:90000,observerGapMs:180000,loadMs:120000,maxPreparationTicks:12000,maxCommandTick:4000,maxCombatTicks:120000,maxResultTicks:12000,maxVerificationMs:120000});

// Only constructed with server-owned functions. There is no HTTP result callback,
// binding action, simulated signature, or default verifier.
export class PersistentMatchCoordinator {
  constructor(store,{now=Date.now,versions,providers={},limits={},afterVerified=()=>{},recoverOnConstruction=true,waitUntil}={}) {
    this.waitUntil=waitUntil;
    if(!versions||!/^mp-[A-Za-z0-9_-]{1,90}$/.test(versions.protocol)||!/^([a-f0-9]{64})$/.test(versions.content)||!/^[-A-Za-z0-9_]{1,96}$/.test(versions.rules))throw Error('explicit_current_versions_required');
    this.store=store;this.now=now;this.versions=clone(versions);this.p=providers;this.c={...persistentLimits,...limits};this.afterVerified=afterVerified;this.inflight=new Map();
    for(const n of Object.values(this.c))if(!Number.isSafeInteger(n)||n<1)throw Error('invalid_persistent_limits');
    this.limiter=new RequestLimiter({now,limit:this.c.maxRequestsPerMinute,maxKeys:256});
    this.life=new MatchLifecycle(store,{now,dependencies:r=>this.dependencies(r),pendingResult:id=>{const v=store.get('verification',id);return !!v&&!v.applied&&v.result.terminal;},deferAbsence:id=>this.introductionPending(id),recoverOnConstruction,maxMatches:this.c.maxActive,loadMs:this.c.loadMs,
      heartbeatMs:this.c.heartbeatMs,reconnectMs:this.c.reconnectMs,maxObserverGapMs:this.c.observerGapMs,recoveryMs:this.c.loadMs,dependencyTtlMs:60000});
    this.queue=new Coordinator({transaction:fn=>store.atomic(()=>{const s=store.get('queue','current')??emptyState(),before=json(s),result=fn(s);assertSnapshotCapacity(before,json(s),262144);store.set('queue','current',s);return result;})},
      // Preparation is turn-based. The observed regional coordinator RTT is
      // already ~245 ms on a warm connection. Admit the best of three samples
      // within 450 ms without an extra latency expansion wait. Combat uses the
      // same fixed clock, command deadlines and server verification as before.
      {...versions,mode:'ranked',initialLatency:450,maxLatency:450,maxSessions:this.c.maxSearches,now,readyMs:this.c.loadMs,heartbeatMs:this.c.heartbeatMs,reconnectMs:this.c.reconnectMs,sessionMs:this.c.loadMs});
    this.recoveryErrors=[];
    for(const [id,v]of store.entries('verification'))if(!v.applied)try{this.applyVerified(id);}catch(e){this.recoveryErrors.push({matchId:id,code:e.code??'settlement_unavailable'});}
  }
  providersReady(){return ['verifyReservation','loadPreparation','sealJournal','verify','health'].every(k=>typeof this.p[k]==='function');}
  dependencies(r) {
    const binding=this.store.get('bindings',r.matchId),prep=this.store.get('preparation',r.matchId);
    return this.providersReady()&&binding&&prep?prep.health:null;
  }
  principal(p){if(!p||!canonical(p.id)||!Number.isSafeInteger(p.expiresAt)||p.expiresAt<=this.now())fail('unauthorized',401);return p;}
  // Trusted migration only: an authenticated local profile is NOT a canonical source.
  // Caller must itself validate backup/revision via its internal migration authority.
  importCanonicalAccount(record) {
    if(!record||!canonical(record.userId)||!['trophies','earthkens','sunkens','revision'].every(k=>Number.isSafeInteger(record[k])&&record[k]>=0)||
      !/^[A-Za-z0-9_-]{1,128}$/.test(record.sourceReceipt??'')||record.source!=='verified-canonical-backup')fail('verified_migration_required',400);
    return this.store.atomic(()=>{
      const id=record.userId,old=this.store.get('migration',id);
      if(old){if(json(old)!==json(record))fail('migration_conflict');return clone(old);}
      if(this.store.get('accounts',id))fail('account_exists');
      this.store.set('accounts',id,Object.fromEntries(['trophies','earthkens','sunkens','revision'].map(k=>[k,record[k]])));
      this.store.set('migration',id,record);return clone(record);
    });
  }
  rate(principal) {
    this.principal(principal);
    this.limiter.limit=this.c.maxRequestsPerMinute;this.limiter.take(principal.id);
  }
  // Private runtime evidence only. Auto-response timestamps are produced by
  // Cloudflare for already authenticated sockets; no public route accepts them.
  transportPulses(proofs){return this.store.transaction(s=>{
    for(const p of proofs){const m=s.matches[p.matchId],seat=m?.seats.find(x=>x.userId===p.id);
      if(!m||!seat||m.phase==='finished'||m.phase==='recovering'||m.reservation.epoch!==p.epoch||seat.transportGeneration!==p.generation||p.expiresAt<=this.now()||
        !Number.isSafeInteger(p.at)||p.at>this.now()||p.at<=seat.lastSeen||this.now()-p.at>this.c.heartbeatMs)continue;
      seat.lastSeen=p.at;
    }
  });}
  active(userId){return this.store.entries('matches').map(([,m])=>m).find(m=>(m.phase!=='finished'||m.resultVisibleAt>this.now())&&m.reservation.users.includes(userId));}
  context(p,body) {
    this.principal(p);
    if(typeof body?.matchId!=='string'||!/^[a-f0-9]{32}$/.test(body.matchId)||typeof body?.epoch!=='string')fail('invalid_context',400);
    const m=this.store.get('matches',body.matchId);
    if(!m||!m.reservation.users.includes(p.id))fail('match_not_found',404);
    if(m.reservation.epoch!==body.epoch)fail('stale_epoch');return m;
  }
  async run(p,action,body) {
    this.principal(p);this.rate(p);
    if(action==='progress'||action==='loadout'||action==='enroll'){
      const fn=action==='progress'?this.p.readProgress:action==='enroll'?this.p.enrollNewPlayer:this.p.selectLoadout;
      if(typeof fn!=='function')fail('canonical_profile_provider_required',503);
      return fn(p,body);
    }
    if(action==='skins/inventory'||action==='skins/purchase'){
      const fn=action==='skins/inventory'?this.p.readCharacterSkins:this.p.purchaseCharacterSkin;
      if(typeof fn!=='function')fail('canonical_skin_provider_required',503);
      return fn(p,body);
    }
    if(action==='shop/quote'||action==='shop/purchase'){
      const fn=action==='shop/quote'?this.p.quoteGeneralShop:this.p.purchaseGeneralShop;
      if(typeof fn!=='function')fail('canonical_general_shop_provider_required',503);
      return fn(p,body);
    }
    if(action==='cases/list'||action==='cases/open'){
      const fn=action==='cases/list'?this.p.listCases:this.p.openCase;
      if(typeof fn!=='function')fail('cases_not_enabled',404);
      return fn(p,body);
    }
    if(action==='road/claims'||action==='road/claim'){
      const fn=action==='road/claims'?this.p.readTrophyRoadClaims:this.p.claimTrophyRoadReward;
      if(typeof fn!=='function')fail('canonical_trophy_road_provider_required',503);
      return fn(p,body);
    }
    if(action.startsWith('queue/'))return this.runQueue(p,action.slice(6),body);
    if(action==='round')return this.readVerifiedRound(p,body);
    if(action==='draft')return this.readOwnDraft(p,body);
    if(action==='bootstrap')return this.readBootstrap(p,body);
    if(action==='round-ready')return this.roundReady(p,body);
    if(action==='resume'){
      const m=this.active(p.id);if(m)await this.prepare(m.reservation.matchId);
      if(!m&&!this.store.entries('matches').some(([,m])=>m.reservation.users.includes(p.id))){const r=this.store.recentReceipt(p.id);if(r)return {contract:CONTRACT,phase:'finished',result:r,available:false};}
    }
    if(action==='status'){
      const r=this.store.archivedReceipt(body?.matchId);
      if(r&&!this.store.get('matches',body.matchId)){exact(body,['matchId','epoch']);if(!r.users.includes(p.id))fail('match_not_found',404);if(r.epoch!==body.epoch)fail('stale_epoch');return {contract:CONTRACT,phase:'finished',result:r,available:false};}
    }
    if(['status','ready','ack','heartbeat','reconnect','command','journal'].includes(action)){
      const m=this.context(p,body);if(m.phase!=='finished')await this.prepare(m.reservation.matchId);
    }
    if(action==='command')return this.submitCommand(p,body);
    if(action==='journal')return this.submitJournal(p,body);
    const result=this.life.run(p,action,body);
    if(result.matchId)this.expireRoundIntroduction(result.matchId);
    if(result.phase==='active')this.openRound(result.matchId);
    return result.phase&&this.store.get('matches',result.matchId)?.phase!==result.phase?this.matchView(p,result.matchId):this.decorate(result);
  }
  matchView(p,matchId){
    const m=this.store.get('matches',matchId),seat=m?.seats.find(s=>s.userId===p.id);
    if(!seat)fail('match_not_found',404);
    return this.decorate(this.life.view(null,m,seat,this.now()));
  }
  introductionPending(matchId){const prep=this.store.get('preparation',matchId);return !!prep?.roundIntroduction&&prep.roundOpenedAt===null;}
  roundReadyContext(p,body){
    exact(body,['matchId','epoch','seq','round']);const m=this.context(p,body),prep=this.store.get('preparation',body.matchId),intro=prep?.roundIntroduction;
    if(!Number.isSafeInteger(body.round)||body.round<2||body.round>this.c.maxRounds)fail('invalid_round',400);
    if(!intro||body.round!==prep.round||intro.round!==body.round||intro.epoch!==body.epoch)fail('stale_round');
    const side=m.reservation.users.indexOf(p.id),seat=m.seats.find(s=>s.userId===p.id),ack=intro.acks[side];
    // Only this exact persisted acknowledgement is replayable, even after later
    // heartbeats. It never observes, renews presence or increments sequence again.
    if(ack&&ack.userId===p.id&&ack.seq===body.seq)return {m,prep,intro,side,duplicate:true};
    if(!Number.isSafeInteger(body.seq)||body.seq<=seat.seq)fail('stale_sequence');
    if(body.seq!==seat.seq+1)fail('sequence_gap');
    if(ack||prep.roundOpenedAt!==null)fail('round_already_ready');
    if(m.phase!=='active')fail('active_match_required');
    return {m,prep,intro,side,duplicate:false};
  }
  async roundReady(p,body){
    if(this.roundReadyContext(p,body).duplicate)return this.matchView(p,body.matchId);
    await this.prepare(body.matchId);
    return this.store.atomic(()=>{
      const context=this.roundReadyContext(p,body);if(context.duplicate)return this.matchView(p,body.matchId);
      if(!this.life.health(context.m,this.now()))fail('dependencies_unavailable',503);
      // Same sequenced authority as commands: authentication alone cannot erase
      // a transport loss or bypass restart/reconnection evidence.
      const pulse=this.life.run(p,'heartbeat',{matchId:body.matchId,epoch:body.epoch,seq:body.seq});
      if(pulse.phase!=='active')fail('active_match_required');
      const m=this.context(p,body),seat=m.seats.find(s=>s.userId===p.id);
      if(seat.transportGeneration<1||seat.disconnectedAt!==undefined)fail('authenticated_transport_required');
      this.expireRoundIntroduction(body.matchId);
      if(this.store.get('matches',body.matchId).phase==='finished')return this.matchView(p,body.matchId);
      const prep=this.store.get('preparation',body.matchId),intro=prep.roundIntroduction;
      intro.acks[context.side]={userId:p.id,seq:body.seq,at:this.now()};
      if(intro.acks.every((ack,side)=>ack?.userId===m.reservation.users[side])){
        prep.roundOpenedAt=Math.max(this.now(),intro.earliestAt);prep.lastTiming.opensAt=prep.roundOpenedAt;
      }
      this.store.set('preparation',body.matchId,prep);
      this.expireRoundIntroduction(body.matchId);
      return this.matchView(p,body.matchId);
    });
  }
  expireRoundIntroduction(matchId){
    if(!this.introductionPending(matchId))return;
    this.store.transaction(s=>{
      const m=s.matches[matchId],prep=this.store.get('preparation',matchId),intro=prep?.roundIntroduction,now=this.now();
      if(!m||m.phase!=='active'||!intro||prep.roundOpenedAt!==null||now<intro.deadlineAt||!this.life.health(m,now))return;
      // Preserve the full existing transport/heartbeat reconnection window.
      const expiry=seat=>(seat.disconnectedAt??(seat.lastSeen+this.c.heartbeatMs))+this.c.reconnectMs;
      const absent=m.seats.filter(seat=>seat.disconnectedAt!==undefined||now-seat.lastSeen>=this.c.heartbeatMs);
      if(absent.some(seat=>now<expiry(seat)))return;
      const acknowledged=m.seats.filter(seat=>intro.acks[m.reservation.users.indexOf(seat.userId)]?.userId===seat.userId);
      let winner=null;
      if(acknowledged.length===1){
        const survivor=acknowledged[0];
        const proofAt=Math.max(intro.deadlineAt,...absent.map(expiry));
        if(survivor.transportGeneration>0&&survivor.disconnectedAt===undefined&&now-survivor.lastSeen<this.c.heartbeatMs){
          // A pre-deadline pulse is not proof of survival after the deadline.
          if(survivor.lastSeen<proofAt)return;
          winner=survivor.userId;
        }
      }
      this.life.finish(s,m,winner?'round_introduction_abandonment':'round_introduction_timeout',winner,now);
    });
  }
  readBootstrap(principal,body){
    exact(body,['matchId','epoch']);const match=this.context(principal,body),prep=this.store.get('preparation',body.matchId);
    if(!prep)fail('trusted_preparation_required',503);
    // This is a public gameplay projection for the two reserved players, not an
    // arbitrary dump of private provider metadata or account balances.
    const shape=(value,keys)=>value&&typeof value==='object'&&!Array.isArray(value)&&Object.keys(value).length===keys.length&&Object.keys(value).every(k=>keys.includes(k));
    const input=prep.input;
    if(!shape(input,['schema','loadouts','mechanicsVersion','catalogueSha256','abilitySignature','clockPolicy'])||
      !Array.isArray(input.loadouts)||input.loadouts.length!==2||input.loadouts.some((loadout,side)=>
        !shape(loadout,['userId','monsterId','whelpIds','abilityAccess'])||loadout.userId!==match.reservation.users[side]||
        !shape(loadout.abilityAccess,['unrestricted','entries'])||loadout.abilityAccess.unrestricted!==false||!Array.isArray(loadout.abilityAccess.entries)||
        loadout.abilityAccess.entries.some(entry=>!shape(entry,['characterId','abilityIds']))))fail('private_preparation_projection_unavailable',503);
    const result={schema:1,matchId:body.matchId,epoch:body.epoch,reservation:clone(match.reservation),preparation:clone(input)};
    // Missing field identifies a legacy reservation: base on both seats forever.
    // Never rebuild cosmetics from today's profile during recovery or replay.
    if(Object.hasOwn(match,'cosmetics'))result.cosmetics=validateReservationCosmetics(match.cosmetics,input.loadouts);
    if(bytes(result)>98304)fail('bootstrap_projection_capacity',503);
    return result;
  }
  readOwnDraft(principal,body){
    exact(body,['matchId','epoch','round']);const match=this.context(principal,body);
    if(!Number.isSafeInteger(body.round)||body.round<1||body.round>this.c.maxRounds)fail('invalid_round',400);
    const prep=this.store.get('preparation',body.matchId),key=body.matchId+':'+body.round+':'+principal.id;
    const journal=this.store.get('journals',key),draft=this.store.get('commands',key);
    if(!prep||body.round!==prep.round&&!journal)fail('stale_round');
    if(journal&&journal.epoch!==body.epoch)fail('stale_epoch');
    const side=match.reservation.users.indexOf(principal.id),seat=match.seats[side];
    const commands=clone(draft?.commands??[]),commandTicks=clone(draft?.commandTicks??[]),sequences=clone(draft?.sequences??[]);
    if(commands.length!==commandTicks.length||commands.length!==sequences.length||journal&&
      (json(commands)!==json(journal.sealed.commands)||json(commandTicks)!==json(journal.sealed.commandTicks)))fail('draft_history_integrity',503);
    const result={schema:1,matchId:body.matchId,epoch:body.epoch,round:body.round,side,commands,commandTicks,sequences,
      lastSequence:seat.seq,roundOpenedAt:body.round===prep.round?prep.roundOpenedAt:null,sealed:!!journal,
      journalSeq:journal?.seq??null,inputId:journal?.inputId??null,preparationTicks:journal?.sealed.preparationTicks??null};
    if(bytes(result)>34816)fail('draft_projection_capacity',503);
    return result;
  }
  async readVerifiedRound(principal,body){
    exact(body,['matchId','epoch','round']);const match=this.context(principal,body);
    if(!Number.isSafeInteger(body.round)||body.round<1||body.round>this.c.maxRounds)fail('invalid_round',400);
    const verified=this.store.get('verification',body.matchId),prep=this.store.get('preparation',body.matchId);
    if(!verified?.applied||body.round>verified.result.round||!prep)fail('round_not_verified');
    const input=this.readBootstrap(principal,{matchId:body.matchId,epoch:body.epoch}).preparation;
    const journals=[];
    for(let round=1;round<=body.round;round++)for(const userId of match.reservation.users){
      const journal=this.store.get('journals',body.matchId+':'+round+':'+userId);
      if(!journal||journal.epoch!==body.epoch)fail('round_history_unavailable',503);
      journals.push({userId,round,sealed:clone(journal.sealed),inputId:journal.inputId});
    }
    const binding={reservation:clone(match.reservation),preparation:clone(input),journals,round:body.round};
    const inputId=await digest(binding);
    if(body.round===verified.result.round&&inputId!==verified.inputId)fail('round_history_integrity',503);
    const result={schema:1,matchId:body.matchId,epoch:body.epoch,round:body.round,reservation:binding.reservation,preparation:binding.preparation,
      blue:journals[journals.length-2].sealed,red:journals[journals.length-1].sealed,inputId,
      roundResult:body.round===verified.result.round?clone(verified.result):null};
    if(bytes(result)>98304)fail('round_projection_capacity',503);
    return result;
  }
  decorate(result){
    if(!result.matchId)return result;
    const prep=this.store.get('preparation',result.matchId),v=this.store.get('verification',result.matchId);
    const settlementPending=!!v&&!v.applied&&v.result.terminal;
    return {...result,available:result.available&&!settlementPending,settlementPending,round:prep?.round??null,roundOpenedAt:prep?.roundOpenedAt??null,combatStartedAt:prep?.combatStartedAt??null,lastTiming:prep?.lastTiming??null,roundResult:v?.applied?clone(v.result):null};
  }
  async runQueue(p,action,body) {
    if(!['challenge','activate','enter','queue','status','cancel','heartbeat','disconnect','leave','retire'].includes(action))fail('not_found',404);
    if(action==='enter')exact(body,['requestId','nonce','mode','protocol','content','rules','region','latencyMs']);
    if(action==='retire')return this.store.atomic(()=>{
      // Retirement never admits/matches peers or spends authority headroom. A
      // subsequent normal operation reconciles budget against the reduced queue.
      const current=this.active(p.id);
      if(current)return {state:'reserved',matchId:current.reservation.matchId,epoch:current.reservation.epoch};
      const account=this.store.get('accounts',p.id);
      return this.queue.run({id:p.id,trophies:account?.trophies??0},action,body);
    });
    if(!this.providersReady())fail('trusted_providers_required',503);
    const result=this.store.atomic(()=>{
      const current=this.active(p.id);
      if(current){if(['cancel','leave','disconnect','queue','activate'].includes(action))return {state:'reserved',matchId:current.reservation.matchId,epoch:current.reservation.epoch};return {state:'reserved',matchId:current.reservation.matchId,epoch:current.reservation.epoch};}
      const a=this.store.get('accounts',p.id);if(!a)fail('canonical_migration_required',503);
      if(this.store.get('migration','legacy-room-state-pending'))fail('legacy_admission_migration_required',503);
      if(action==='activate'||action==='queue'||action==='enter'){
        if(typeof this.p.assertAdmission==='function')this.p.assertAdmission(p.id);
        const day=Math.floor(this.now()/86400000),q=this.store.get('quota','admissions');
        if(q?.day===day&&q.count>=this.c.dailyAdmissionLimit)fail('daily_admission_capacity',503);
      }
      const user={id:p.id,trophies:a.trophies};
      let r;
      if(action==='enter'){
        // Same nonce, activation fence and idempotency keys as two requests.
        // Bad pin, latency or quota rolls both operations back together.
        const {requestId,nonce,...ticket}=body;
        const {activationId}=this.queue.run(user,'activate',{requestId,nonce});
        r=this.queue.run(user,'queue',{activationId,requestId,seq:1,...ticket});
      }else r=this.queue.run(user,action,body);
      this.bridgeQueue();
      const match=this.active(p.id);return match?{state:'reserved',matchId:match.reservation.matchId,epoch:match.reservation.epoch}:r;
    });
    if(result.matchId){
      // The reservation and frozen seats have committed. A cold Runtime must
      // not hold the queue response open. Ready/status still require prepare()
      // and validated health; they share this work or retry a transient failure.
      const work=this.prepare(result.matchId);
      if(this.waitUntil)this.waitUntil(work.catch(()=>{}));else await work;
    }
    return result;
  }
  bridgeQueue(){
    const queue=this.store.get('queue','current');if(!queue){this.p.reserveAdmission?.();return;}
    for(const room of Object.values(queue.rooms))if(room.state==='preparing'){
      if(room.users.some(u=>this.active(u)))fail('active_match_exists');
      const day=Math.floor(this.now()/86400000),q=this.store.get('quota','admissions');
      if(q?.day===day&&q.count>=this.c.dailyAdmissionLimit)fail('daily_admission_capacity',503);
      const matchId=room.id.replaceAll('-',''),seed=crypto.getRandomValues(new Int32Array(1))[0]||1;
      const reservation=this.life.reserve({matchId,epoch:room.id,users:room.users,...this.versions,seed});
      if(typeof this.p.reserveCosmetics==='function'){
        const cosmetics=this.p.reserveCosmetics({reservation:clone(reservation)});
        // Providers are synchronous trusted code. A Promise must never be stored.
        if(!cosmetics||cosmetics.schema!==1||!Array.isArray(cosmetics.seats)||cosmetics.seats.length!==2||bytes(cosmetics)>2048)fail('invalid_reserved_cosmetics',503);
        const match=this.store.get('matches',matchId);match.cosmetics=clone(cosmetics);this.store.set('matches',matchId,match);
      }
      for(const u of room.users){const s=queue.sessions[u];this.queue.retire(queue,s,this.now());queue.tickets[s.ticketId].state='reserved';queue.tickets[s.ticketId].retiredAt=this.now();delete queue.sessions[u];}
      room.state='closed';room.reason='persistent_match_reserved';room.closedAt=this.now();
      this.store.set('quota','admissions',{day,count:(q?.day===day?q.count:0)+1});
    }
    this.store.set('queue','current',queue);
    // Same synchronous transaction owns queue, both seats, lifecycle and quota.
    // Any capacity rejection rolls all of them back before async preparation/IO.
    this.p.reserveAdmission?.();
  }
  async prepare(matchId) {
    return this.once(`prepare:${matchId}`,async()=>{
      const m=this.store.get('matches',matchId);if(!m||m.phase==='finished')return;
      const r=m.reservation;if(!this.providersReady())return;
      if(!this.store.get('bindings',matchId)){
        const b=await this.p.verifyReservation({reservation:clone(r)});
        if(!b||!['matchId','epoch','protocol','content','rules'].every(k=>b[k]===r[k])||json(b.users)!==json(r.users)||
          !(this.p.transport==='coordinator-wss'&&b.transport==='coordinator-wss'&&b.allocationId==='coordinator-'+r.matchId&&b.relayCode===undefined||
            this.p.transport!=='coordinator-wss'&&b.transport!=='coordinator-wss'&&/^[A-Z0-9]{6}$/.test(b.relayCode??''))||!/^[A-Za-z0-9_-]{1,128}$/.test(b.allocationId??'')||!Number.isSafeInteger(b.checkedAt)||b.checkedAt>this.now()||this.now()-b.checkedAt>10000)fail('verified_relay_seats_required',503);
        this.store.atomic(()=>{const current=this.store.get('matches',matchId);if(!current||current.phase==='finished')fail('retired_match');
          const old=this.store.get('bindings',matchId);if(old&&json(old)!==json(b))fail('relay_binding_conflict');
          if(this.store.entries('bindings').some(([id,x])=>id!==matchId&&x.allocationId===b.allocationId&&!this.store.archivedReceipt(id)))fail('relay_allocation_conflict');
          if(b.transport!=='coordinator-wss')this.life.bindRelay(matchId,r.epoch,b.relayCode);
          this.store.set('bindings',matchId,b);
        });
      }
      if(!this.store.get('preparation',matchId)) {
        const input=await this.p.loadPreparation({reservation:clone(r)});
        if(!input||input.schema!==1||!Array.isArray(input.loadouts)||input.loadouts.length!==2||input.loadouts.some((l,i)=>l?.userId!==r.users[i])||!input.mechanicsVersion||input.catalogueSha256!==r.content||!input.abilitySignature||!input.clockPolicy||bytes(input)>65536)fail('trusted_preparation_required',503);
        this.store.atomic(()=>{const current=this.store.get('matches',matchId);if(!current||current.phase==='finished')fail('retired_match');
          const old=this.store.get('preparation',matchId);if(old&&json(old.input)!==json(input))fail('preparation_conflict');
          if(!old)this.store.set('preparation',matchId,{matchId,round:1,input,preparedAt:this.now(),roundOpenedAt:null,combatStartedAt:null,lastTiming:null,health:null});
        });
      }
      const prep=this.store.get('preparation',matchId);
      if(!prep.health||this.now()-prep.health.checkedAt>=30000){
        // A failed refresh invalidates previous healthy evidence immediately.
        const invalidate=()=>this.store.atomic(()=>{const current=this.store.get('preparation',matchId);if(current){current.health=null;this.store.set('preparation',matchId,current);}});
        let health;
        try{health=await this.p.health({reservation:clone(r),mechanicsVersion:prep.input.mechanicsVersion,clockPolicy:prep.input.clockPolicy});}
        catch(error){invalidate();throw error;}
        if(!health||health.contract!==CONTRACT||!['matchId','epoch','protocol','content','rules'].every(k=>health[k]===r[k])||
          !Number.isSafeInteger(health.checkedAt)||health.checkedAt>this.now()||this.now()-health.checkedAt>10000||
          !['auth','coordinator','transport','simulation','ledger'].every(k=>health[k]===true)){invalidate();fail('dependencies_unavailable',503);}
        this.store.atomic(()=>{const current=this.store.get('preparation',matchId);if(current){current.health=health;this.store.set('preparation',matchId,current);}});
      }
    });
  }
  openRound(matchId){return this.store.atomic(()=>{const prep=this.store.get('preparation',matchId);if(prep&&prep.roundOpenedAt===null&&!prep.roundIntroduction){prep.roundOpenedAt=this.now();this.store.set('preparation',matchId,prep);}return prep;});}
  preparationTicks(prep){
    if(prep.roundIntroduction&&prep.roundOpenedAt===null)fail('preparation_not_open');
    if(!Number.isSafeInteger(prep.roundOpenedAt))fail('trusted_clock_unavailable',503);
    if(this.now()<prep.roundOpenedAt)fail('preparation_not_open');
    const ticks=Math.floor((this.now()-prep.roundOpenedAt)/10);if(ticks>this.c.maxPreparationTicks)fail('preparation_time_capacity',503);return ticks;
  }
  submitCommand(p,body) {
    exact(body,['matchId','epoch','seq','round','command']);this.context(p,body);
    if(!validPreparationCommand(body.command)||bytes(body.command)>2048)fail('invalid_command',400);
    return this.store.atomic(()=>{
      const m=this.context(p,body),prep=this.store.get('preparation',body.matchId);
      if(m.phase!=='active'||!prep||prep.round!==body.round)fail('stale_round');
      const key=`${body.matchId}:${body.round}:${p.id}`;
      if(this.store.get('journals',key))fail('journal_already_sealed');
      const draft=this.store.get('commands',key)??{matchId:body.matchId,round:body.round,userId:p.id,commands:[],commandTicks:[],sequences:[]};
      const previous=draft.sequences.indexOf(body.seq);
      if(previous!==-1){if(json(draft.commands[previous])!==json(body.command))fail('command_conflict');return {accepted:true,seq:body.seq,tick:draft.commandTicks[previous]};}
      if(draft.commands.length>=this.c.maxCommands||bytes(draft)+bytes(body.command)>this.c.maxJournalBytes)fail('command_capacity',413);
      const tick=this.preparationTicks(prep);
      if(tick>=this.c.maxCommandTick)fail('preparation_commands_closed');
      const pulse=this.life.run(p,'heartbeat',{matchId:body.matchId,epoch:body.epoch,seq:body.seq});if(pulse.phase!=='active')fail('active_match_required');
      draft.commands.push(clone(body.command));draft.commandTicks.push(tick);draft.sequences.push(body.seq);this.store.set('commands',key,draft);
      return {accepted:true,seq:body.seq,tick};
    });
  }
  async submitJournal(p,body) {
    exact(body,['matchId','epoch','seq','round','commands']);
    const m=this.context(p,body);
    if(!Number.isSafeInteger(body.round)||body.round<1||body.round>this.c.maxRounds||!Number.isSafeInteger(body.seq)||!Array.isArray(body.commands)||body.commands.length>this.c.maxCommands||bytes(body)>this.c.maxJournalBytes)fail('invalid_journal',400);
    const prep=this.store.get('preparation',body.matchId);if(!prep||!this.providersReady())fail('trusted_providers_required',503);
    const key=`${body.matchId}:${body.round}:${p.id}`,signature=json({seq:body.seq,commands:body.commands});
    const previous=this.store.get('journals',key);
    if(previous){if(previous.signature!==signature)fail('journal_conflict');await this.verifyPending(body.matchId);return {accepted:true,round:body.round,inputId:previous.inputId};}
    if(m.phase!=='active')fail('active_match_required');
    if(body.round!==prep.round)fail('stale_round');
    const receivedAt=this.now();
    const draft=this.store.get('commands',key)??{commands:[],commandTicks:[]};
    if(json(body.commands)!==json(draft.commands))fail('unreceived_commands');
    const preparationTicks=this.preparationTicks(prep),side=m.reservation.users.indexOf(p.id);
    const clock={schema:1,matchId:body.matchId,epoch:body.epoch,round:body.round,side,commands:clone(draft.commands),commandTicks:clone(draft.commandTicks),preparationTicks};
    // Provider seals command timing from server-owned evidence, never unilateral ticks.
    const sealed=await this.p.sealJournal({reservation:clone(m.reservation),preparation:clone(prep.input),journal:clone(clock),receivedAt});
    if(!sealed||sealed.clockPolicy!==prep.input.clockPolicy||Object.keys(clock).some(k=>json(sealed[k])!==json(clock[k]))||bytes(sealed)>this.c.maxJournalBytes)fail('trusted_clock_required',503);
    const inputId=await digest({reservation:m.reservation,round:body.round,userId:p.id,sealed});
    this.store.atomic(()=>{
      const current=this.context(p,body),currentPrep=this.store.get('preparation',body.matchId),old=this.store.get('journals',key);
      if(current.phase!=='active'||currentPrep.round!==body.round)fail('stale_round');
      const currentDraft=this.store.get('commands',key)??{commands:[]};if(json(currentDraft.commands)!==json(body.commands))fail('journal_changed');
      if(old){if(old.signature!==signature)fail('journal_conflict');return;}
      const pulse=this.life.run(p,'heartbeat',{matchId:body.matchId,epoch:body.epoch,seq:body.seq});if(pulse.phase!=='active')fail('active_match_required');
      this.store.set('journals',key,{matchId:body.matchId,epoch:body.epoch,userId:p.id,round:body.round,seq:body.seq,signature,sealed,inputId,receivedAt});
    });
    await this.verifyPending(body.matchId);return {accepted:true,round:body.round,inputId:this.store.get('journals',key).inputId};
  }
  async verifyPending(matchId) {
    return this.once(`verify:${matchId}`,async()=>{
      let m=this.store.get('matches',matchId);if(!m||m.phase==='finished')return;
      let verified=this.store.get('verification',matchId);
      if(!verified||verified.applied){
        const prep=this.store.get('preparation',matchId);if(!prep||!this.providersReady()||m.phase!=='active')return;
        const journals=this.store.entries('journals').map(([,j])=>j).filter(j=>j.matchId===matchId).sort((a,b)=>a.round-b.round||m.reservation.users.indexOf(a.userId)-m.reservation.users.indexOf(b.userId));
        if(!m.reservation.users.every(u=>journals.some(j=>j.userId===u&&j.round===prep.round)))return;
        if(journals.length!==prep.round*2)fail('incomplete_journal_prefix',503);
        const input={reservation:m.reservation,preparation:prep.input,journals:journals.map(j=>({userId:j.userId,round:j.round,sealed:j.sealed,inputId:j.inputId})),round:prep.round};
        this.store.atomic(()=>{const current=this.store.get('preparation',matchId);if(current.combatStartedAt===null){current.combatStartedAt=this.now();this.store.set('preparation',matchId,current);}});
        const combatStartedAt=this.store.get('preparation',matchId).combatStartedAt;
        if(bytes(input)>1048576)fail('simulation_input_capacity',503);
        const inputId=await digest(input);let result=await this.p.verify({...clone(input),inputId});
        const previous=this.store.get('verification',matchId)?.result,blueBefore=previous?.blueWins??0,redBefore=previous?.redWins??0;
        if(!result||result.schema!==1||result.matchId!==matchId||result.epoch!==m.reservation.epoch||result.inputId!==inputId||result.round!==prep.round||typeof result.terminal!=='boolean'||
          ![result.blueWins,result.redWins].every(x=>Number.isInteger(x)&&x>=0&&x<=3)||![null,'blue','red'].includes(result.roundWinner)||
          result.blueWins!==blueBefore+(result.roundWinner==='blue'?1:0)||result.redWins!==redBefore+(result.roundWinner==='red'?1:0)||
          result.terminal!==(result.blueWins===3||result.redWins===3)||
          result.winner!==(result.terminal?(result.blueWins===3?'blue':'red'):null)||!/^[-a-zA-Z0-9_]{1,96}$/.test(result.reason??'')||
          !Number.isSafeInteger(result.combatTicks)||result.combatTicks<1||result.combatTicks>this.c.maxCombatTicks||!Number.isSafeInteger(result.resultTicks)||result.resultTicks<0||result.resultTicks>this.c.maxResultTicks||
          !/^[a-f0-9]{64}$/.test(result.receiptHash??'')||bytes(result)>8192)fail('invalid_trusted_result',503);
        if('acceptedBlue' in result||'acceptedRed' in result){
          for(let side=0;side<2;side++){
            const accepted=result[side===0?'acceptedBlue':'acceptedRed'];
            const count=input.journals.find(j=>j.round===prep.round&&j.userId===m.reservation.users[side]).sealed.commands.length;
            if(!Array.isArray(accepted)||accepted.length>count||accepted.some((index,i)=>!Number.isSafeInteger(index)||index<0||index>=count||i>0&&index<=accepted[i-1]))fail('invalid_trusted_result',503);
          }
        }
        const winnerId=result.terminal?m.reservation.users[result.winner==='blue'?0:1]:null;
        result={...result,winnerId};
        verified={matchId,inputId,result,combatStartedAt,verifiedAt:this.now(),applied:false};
        this.store.atomic(()=>{const current=this.store.get('matches',matchId);if(!current||current.phase==='finished')return;
          const old=this.store.get('verification',matchId);if(old&&!old.applied&&json(old)!==json(verified))fail('verification_conflict');this.store.set('verification',matchId,verified);
        });
        // Failure here simulates process loss after the result is durably registered.
        this.afterVerified(clone(verified));
      }
      this.applyVerified(matchId);
    });
  }
  applyVerified(matchId) {
    return this.store.atomic(()=>{
      const v=this.store.get('verification',matchId);if(!v||v.applied)return;
      const m=this.store.get('matches',matchId);if(!m||m.phase==='finished')return;
      const combatEndsAt=v.combatStartedAt+v.result.combatTicks*10,presentationEndsAt=combatEndsAt+v.result.resultTicks*10;
      const opensAt=Math.max(this.now(),presentationEndsAt),timing={round:v.result.round,combatStartedAt:v.combatStartedAt,combatEndsAt,presentationEndsAt,opensAt};
      if(v.result.terminal){
        // The verifier has completed an immutable match prefix. Apply even after
        // process recovery: no fresh player heartbeat is needed to commit this proof.
        this.store.transaction(s=>{const current=s.matches[matchId];if(current.phase==='finished')return;
          if(current.reservation.epoch!==v.result.epoch||current.startedAt===null)fail('invalid_verified_context',503);
          this.life.finish(s,current,'completed',v.result.winnerId,this.now());
          current.resultVisibleAt=opensAt;current.result.resultVisibleAt=opensAt;current.result.timing=timing;
        });
        const prep=this.store.get('preparation',matchId);prep.lastTiming=timing;delete prep.roundIntroduction;this.store.set('preparation',matchId,prep);
      }else{
        const prep=this.store.get('preparation',matchId);if(prep.round!==v.result.round)fail('stale_verified_round');
        if(prep.round>=this.c.maxRounds)fail('round_resource_capacity',503);
        prep.round++;prep.roundOpenedAt=null;prep.lastTiming={...timing,opensAt:opensAt+2540};prep.combatStartedAt=null;
        prep.roundIntroduction={epoch:m.reservation.epoch,round:prep.round,earliestAt:opensAt+2540,deadlineAt:opensAt+2540+this.c.loadMs,acks:[null,null]};
        this.store.set('preparation',matchId,prep);
      }
      v.applied=true;this.store.set('verification',matchId,v);
    });
  }
  once(key,fn){if(this.inflight.has(key))return this.inflight.get(key);const promise=Promise.resolve().then(fn).finally(()=>this.inflight.delete(key));this.inflight.set(key,promise);return promise;}
  async recover(){
    this.recoveryErrors=[];
    // Register-before-ledger results must be drained BEFORE lifecycle timeout sweeps.
    for(const [id,v]of this.store.entries('verification'))if(!v.applied)try{this.applyVerified(id);}catch(e){this.recoveryErrors.push({matchId:id,code:e.code??'settlement_unavailable'});}
    for(const [id,m]of this.store.entries('matches'))if(m.phase!=='finished'){
      try{await this.prepare(id);if(m.phase==='active')await this.verifyPending(id);}catch(e){this.recoveryErrors.push({matchId:id,code:e.code??'dependency_unavailable'});}
    }
    // Verified terminal results were drained above. Adjudicate authenticated
    // absence evidence before technical deadlines, preserving full reconnect grace.
    this.life.tick();
    for(const [id]of this.store.entries('matches'))this.expireRoundIntroduction(id);
    this.store.transaction(s=>{for(const [id,m]of Object.entries(s.matches)){
      if(m.phase!=='active')continue;
      const absent=m.seats.some(p=>p.disconnectedAt!==undefined||this.now()-p.lastSeen>=this.c.heartbeatMs);

      const prep=this.store.get('preparation',id),v=this.store.get('verification',id);
      if(!prep||v&&!v.applied&&v.result.terminal)continue;
      const verifying=Number.isSafeInteger(prep.combatStartedAt),expired=verifying?this.now()-prep.combatStartedAt>=this.c.maxVerificationMs:
        Number.isSafeInteger(prep.roundOpenedAt)&&this.now()-prep.roundOpenedAt>this.c.maxPreparationTicks*10;
      // Preserve absence grace for preparation, while a failed verification still
      // has a finite server-side timeout without inventing any winner.
      if(absent&&!verifying)continue;
      if(expired){
        let winner=null,reason=verifying?'verification_timeout':'preparation_timeout';
        if(!verifying&&this.life.health(m,this.now())){
          const sealed=m.seats.filter(seat=>{
            const journal=this.store.get('journals',id+':'+prep.round+':'+seat.userId);
            return journal&&journal.epoch===m.reservation.epoch&&journal.sealed?.round===prep.round;
          });
          // A healthy, authenticated seat cannot veto a result by retaining its
          // journal beyond the entire preparation deadline. The other journal is
          // durable server evidence; neither client chooses a winner.
          if(sealed.length===1){winner=sealed[0].userId;reason='preparation_abandonment';}
        }
        this.life.finish(s,m,reason,winner,this.now());
      }
    }});
    this.store.atomic(()=>{this.queue.tick();this.bridgeQueue();});this.store.prune(this.now());
    for(const [key,q]of this.store.entries('quota'))if(key.startsWith('ugs:')&&q.minute<Math.floor(this.now()/60000)-1)this.store.delete('quota',key);
  }
}
