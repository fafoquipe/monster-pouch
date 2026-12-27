// Portable, synchronous domain logic. Store.transaction must commit the entire state atomically.
export const defaults = Object.freeze({ region:'beta-fixed', protocol:'1', content:'beta-1', rules:'casual-1', mode:'casual', maxSessions:50, sessionMs:60_000, readyMs:10_000, reconnectMs:15_000, heartbeatMs:10_000, initialRange:100, rangeStep:100, expansionMs:5_000, maxRange:1000, initialLatency:80, maxLatency:200, latencyStep:40 });
export const RETENTION_CONTRACT='rooms-retention-2';
export const retentionDefaults=Object.freeze({challengeMs:30_000,operationWindowMs:120_000,historyMs:120_000,maxOperations:64,maxChallenges:100});
export const emptyState = () => ({ sessions:{}, tickets:{}, rooms:{}, challenges:{}, activations:{}, operations:{}, metrics:{ reservations:0, activated:0, cancelled:0 } });
export class Fault extends Error { constructor(status, code) { super(code); this.status=status; this.code=code; } }
export const MAX_STATE_BYTES = 1_048_576;
// Stop snapshot growth before the SQLite single-value limit. Preserve older data:
// an already oversized installation may still perform transactions that shrink it.
export function assertSnapshotCapacity(previous,next,limit=MAX_STATE_BYTES) {
  const bytes=new TextEncoder().encode(next).byteLength;
  if(bytes>limit&&bytes>new TextEncoder().encode(previous).byteLength) throw new Fault(503,'state_capacity_reached');
}
const fail = (code, status=409) => { throw new Fault(status,code); };
const required = (x) => { if(typeof x!=='string'||!x.length||x.length>128) fail('invalid_identifier',400); return x; };
const id = () => crypto.randomUUID();
const canonical = (x) => JSON.stringify(x, Object.keys(x).sort());
const own = (map,key) => Object.hasOwn(map,key) ? map[key] : undefined;
export class Coordinator {
  constructor(store, options={}) {
    this.store=store; this.c={...defaults,...retentionDefaults,...options}; this.now=options.now??Date.now;
    for(const key of Object.keys(retentionDefaults))if(!Number.isSafeInteger(this.c[key])||this.c[key]<=0)throw new Error('invalid_retention_config');
  }
  run(user, action, body={}) {
    if(!user||typeof user.id!=='string'||!/^(ugs:)?[A-Za-z0-9_-]{1,96}$/.test(user.id)||!Number.isSafeInteger(user.trophies)||user.trophies<0) fail('unauthorized',401);
    // Explicit schema prevents clients supplying account/trophy/authority fields.
    const schemas={challenge:[],activate:['requestId','nonce'],queue:['activationId','requestId','seq','mode','protocol','content','rules','region','latencyMs'],status:['activationId'],retire:['activationId','activationRequestId','nonce'],cancel:['activationId','requestId','seq','ticketId','roomId'],ready:['activationId','requestId','seq','roomId','ticketId'],heartbeat:['activationId','requestId','seq'],disconnect:['activationId','requestId','seq'],leave:['activationId','requestId','seq']};
    if(!Object.hasOwn(schemas,action)) fail('not_found',404);
    if(!body||typeof body!=='object'||Array.isArray(body)||Object.keys(body).some(k=>!schemas[action].includes(k))) fail('invalid_fields',400);
    return this.store.transaction(s=>{
      const now=this.now(); this.sweep(s,now);
      if(action==='challenge') {
        const current=own(s.sessions,user.id);
        if(current)return {contract:RETENTION_CONTRACT,session:this.view(s,current)};
        let challenge=own(s.challenges,user.id);
        if(!challenge){
          if(Object.keys(s.challenges).length>=this.c.maxChallenges)fail('challenge_capacity',503);
          challenge={nonce:id(),expiresAt:now+this.c.challengeMs};
          Object.defineProperty(s.challenges,user.id,{value:challenge,writable:true,enumerable:true,configurable:true});
        }
        return {contract:RETENTION_CONTRACT,...challenge};
      }
      if(action==='retire') {
        // Fence one immutable attempt, independent of operation sequences/admission.
        // Only the authenticated account's current challenge can create a tombstone.
        const known=Object.hasOwn(body,'activationId');
        if(known?Object.keys(body).length!==1:Object.keys(body).length!==2||!Object.hasOwn(body,'activationRequestId')||!Object.hasOwn(body,'nonce'))fail('invalid_fields',400);
        const current=own(s.sessions,user.id);
        let target;
        if(known)target=required(body.activationId);
        else {
          const key=`${user.id}:${required(body.activationRequestId)}`,nonce=required(body.nonce),record=own(s.activations,key);
          if(record){
            if(record.nonce!==nonce)fail('idempotency_conflict');
            target=record.activationId;
          }else if(own(s.challenges,user.id)?.nonce===nonce){
            // Challenge consumption and fence commit together. When history prunes,
            // the consumed nonce remains invalid and a delayed activate stays stale.
            delete s.challenges[user.id];
            s.activations[key]={activationId:null,nonce,retired:true,expiresAt:now+this.c.historyMs};
          }
        }
        if(current&&target===current.activationId){
          this.detach(s,current,'left',now);this.retire(s,current,now);delete s.sessions[user.id];
          return {state:'left'};
        }
        return current?this.view(s,current):{state:'left'};
      }
      if(action==='activate') {
        const key=`${user.id}:${required(body.requestId)}`;
        required(body.nonce);
        if(s.activations[key]) {
          if(s.activations[key].nonce!==body.nonce)fail('idempotency_conflict');
          if(s.activations[key].retired===true)fail('retired_activation');
          const current=own(s.sessions,user.id);
          if(current?.activationId!==s.activations[key].activationId) fail('retired_activation');
          return this.view(s,current);
        }
        if(own(s.sessions,user.id)) fail('session_exists');
        if(own(s.challenges,user.id)?.nonce!==body.nonce)fail('stale_challenge');
        if(Object.keys(s.sessions).length>=this.c.maxSessions) fail('capacity_reached',503);
        const session={userId:user.id,trophies:user.trophies,activationId:id(),activationRequest:key,seq:0,expires:now+this.c.sessionMs,state:'idle'};
        // IDs such as __proto__ and constructor are valid canonical account IDs.
        Object.defineProperty(s.sessions,user.id,{value:session,writable:true,enumerable:true,configurable:true}); s.activations[key]={activationId:session.activationId,nonce:body.nonce,expiresAt:now+this.c.historyMs};delete s.challenges[user.id];
        return this.view(s,session);
      }
      const session=own(s.sessions,user.id);
      // Retrying a successful terminal leave is safe even after a new activation.
      // Other commands must still prove that their activation is current.
      if(action==='leave') {
        const prior=s.operations[`${user.id}:${required(body.activationId)}:${required(body.requestId)}`];
        if(prior) { if(prior.signature!==canonical({action,...body})) fail('idempotency_conflict');return prior.response; }
      }
      if(!session||session.activationId!==required(body.activationId)) fail('stale_activation');
      if(action==='status') { this.match(s,now); return this.view(s,session); }
      const key=`${user.id}:${session.activationId}:${required(body.requestId)}`;
      const signature=canonical({action,...body});
      if(s.operations[key]) {
        if(s.operations[key].signature!==signature) fail('idempotency_conflict');
        return s.operations[key].response;
      }
      if(!Number.isSafeInteger(body.seq)||body.seq<1)fail('invalid_sequence',400);
      if(body.seq<=(session.seq??0))fail('stale_sequence');
      if(body.seq!==(session.seq??0)+1)fail('sequence_gap');
      if(Object.values(s.operations).filter(op=>op.activationId===session.activationId).length>=this.c.maxOperations)fail('operation_window_full',429);
      if(action==='queue') {
        if(session.state!=='idle') fail('already_queued_or_reserved');
        for(const field of ['region','mode','protocol','content','rules']) if(body[field]!==this.c[field]) fail(`unsupported_${field}`,422);
        if(!Number.isFinite(body.latencyMs)||body.latencyMs<0||body.latencyMs>this.c.maxLatency) fail('invalid_latency',422);
        const compatibility=Object.fromEntries(['region','mode','protocol','content','rules'].map(k=>[k,body[k]]));
        const ticket={id:id(),userId:user.id,activationId:session.activationId,trophies:session.trophies,queuedAt:now,latencyMs:body.latencyMs,compatibility,state:'waiting'};
        s.tickets[ticket.id]=ticket; session.ticketId=ticket.id; session.state='waiting'; session.expires=now+this.c.sessionMs;
      } else if(action==='cancel') {
        if(session.ticketId!==required(body.ticketId)) fail('stale_ticket');
        // A delayed queue cancellation cannot tear down an already reserved/started room.
        if(session.state==='active') fail('room_already_active');
        if((session.roomId??null)!==(body.roomId??null)) fail('stale_reservation');
        this.detach(s,session,'cancelled',now); s.metrics.cancelled++;
      } else if(action==='ready') {
        if(session.ticketId!==required(body.ticketId)||session.roomId!==required(body.roomId)) fail('stale_reservation');
        const room=s.rooms[session.roomId];
        if(room.state!=='preparing') fail('room_not_preparing');
        Object.defineProperty(room.ready,user.id,{value:true,writable:true,enumerable:true,configurable:true}); room.lastSeen[user.id]=now;
        if(room.users.every(u=>own(room.ready,u)===true)) { room.state='active'; room.startedAt=now; s.metrics.activated++; for(const u of room.users) s.sessions[u].state='active'; }
      } else if(action==='heartbeat') {
        session.expires=now+this.c.sessionMs;
        if(session.roomId) { const room=s.rooms[session.roomId]; room.lastSeen[user.id]=now; delete room.disconnected[user.id]; }
      } else if(action==='disconnect') {
        if(session.roomId) {
          const disconnected=s.rooms[session.roomId].disconnected;
          if(!Object.hasOwn(disconnected,user.id)) Object.defineProperty(disconnected,user.id,{value:now+this.c.reconnectMs,writable:true,enumerable:true,configurable:true});
        }
        else session.expires=now+this.c.reconnectMs;
      } else if(action==='leave') { this.detach(s,session,'left',now);this.retire(s,session,now);delete s.sessions[user.id]; }
      session.seq=body.seq;
      this.match(s,now);
      const response=action==='leave'?{state:'left'}:this.view(s,session);
      s.operations[key]={activationId:session.activationId,signature,response,expiresAt:now+this.c.operationWindowMs}; return response;
    });
  }
  view(s,session) {
    const room=session.roomId?s.rooms[session.roomId]:null;
    return {activationId:session.activationId,nextSequence:(session.seq??0)+1,state:session.state,ticketId:session.ticketId??null,expires:session.expires,room:room?{id:room.id,state:room.state,users:room.users,ready:room.ready,deadline:room.deadline,startedAt:room.startedAt??null}:null};
  }
  detach(s,session,reason,now) {
    if(session.ticketId&&s.tickets[session.ticketId]) {s.tickets[session.ticketId].state=reason;s.tickets[session.ticketId].retiredAt=now;}
    if(session.roomId) {
      const room=s.rooms[session.roomId], wasPreparing=room.state==='preparing';
      room.state='closed'; room.reason=reason; room.closedAt=now;
      for(const u of room.users) {
        const other=s.sessions[u]; if(!other||other.roomId!==room.id) continue;
        delete other.roomId;
        if(u!==session.userId&&wasPreparing) {
          // Rotate the search ticket after every broken reservation, retaining queue age.
          // This fences a late cancel/ready from the previous reservation.
          const old=s.tickets[other.ticketId];old.state=reason;old.retiredAt=now;
          const replacement={...old,id:id(),state:'waiting'};delete replacement.retiredAt;s.tickets[replacement.id]=replacement;
          other.ticketId=replacement.id;other.state='waiting';
        }
        else { other.state='idle'; if(other.ticketId) {s.tickets[other.ticketId].state=reason;s.tickets[other.ticketId].retiredAt=now;} delete other.ticketId; }
      }
    }
    session.state='idle'; delete session.ticketId; delete session.roomId;
  }
  sweep(s,now=this.now()) {
    s.challenges??={};
    this.prune(s,now);
    for(const session of Object.values(s.sessions)) if(session.expires<=now) { this.detach(s,session,'session_expired',now);this.retire(s,session,now);delete s.sessions[session.userId]; }
    for(const room of Object.values(s.rooms)) {
      if(room.state==='closed') continue;
      if(room.state==='preparing'&&room.deadline<=now) {
        // An unready player forfeits the reservation; ready peer keeps original queue age.
        const missing=room.users.find(u=>own(room.ready,u)!==true);
        if(missing&&s.sessions[missing]) this.detach(s,s.sessions[missing],'ready_timeout',now);
      } else if(room.users.some(u=>own(room.disconnected,u)!==undefined?room.disconnected[u]<=now:room.lastSeen[u]+this.c.heartbeatMs+this.c.reconnectMs<=now)) {
        const expired=room.users.find(u=>own(room.disconnected,u)!==undefined?room.disconnected[u]<=now:room.lastSeen[u]+this.c.heartbeatMs+this.c.reconnectMs<=now);
        if(s.sessions[expired]) this.detach(s,s.sessions[expired],'reconnect_expired',now);
      }
    }
    this.prune(s,now);
  }
  retire(s,session,now){const record=s.activations[session.activationRequest];if(record?.activationId===session.activationId)record.expiresAt=now+this.c.historyMs;}
  prune(s,now){
    for(const [key,value] of Object.entries(s.challenges))if(value.expiresAt<=now)delete s.challenges[key];
    for(const [key,value] of Object.entries(s.operations))if(!Number.isSafeInteger(value.expiresAt)||value.expiresAt<=now)delete s.operations[key];
    const active=new Set(Object.values(s.sessions).map(session=>session.activationId));
    for(const [key,value] of Object.entries(s.activations))if(typeof value!=='object'||(!active.has(value.activationId)&&value.expiresAt<=now))delete s.activations[key];
    const roomIds=new Set(Object.values(s.sessions).map(session=>session.roomId).filter(Boolean));
    for(const [key,room] of Object.entries(s.rooms))if(!roomIds.has(key)&&room.state==='closed'&&room.closedAt+this.c.historyMs<=now)delete s.rooms[key];
    const ticketIds=new Set(Object.values(s.sessions).map(session=>session.ticketId).filter(Boolean));
    for(const [key,ticket] of Object.entries(s.tickets))if(!ticketIds.has(key)){
      ticket.retiredAt??=now;
      if(ticket.retiredAt+this.c.historyMs<=now)delete s.tickets[key];
    }
  }
  hasMaintenance(s){return ['sessions','challenges','activations','operations','rooms','tickets'].some(key=>Object.keys(s[key]??{}).length>0);}
  match(s,now) {
    const waiting=Object.values(s.tickets).filter(t=>t.state==='waiting'&&s.sessions[t.userId]?.ticketId===t.id).sort((a,b)=>a.queuedAt-b.queuedAt||a.id.localeCompare(b.id));
    const range=t=>Math.min(this.c.maxRange,this.c.initialRange+Math.floor((now-t.queuedAt)/this.c.expansionMs)*this.c.rangeStep);
    const latency=t=>Math.min(this.c.maxLatency,this.c.initialLatency+Math.floor((now-t.queuedAt)/this.c.expansionMs)*this.c.latencyStep);
    for(let i=0;i<waiting.length;i++) {
      const a=waiting[i]; if(a.state!=='waiting') continue;
      const b=waiting.slice(i+1).find(t=>t.state==='waiting'&&a.compatibility&&t.compatibility&&['region','mode','protocol','content','rules'].every(k=>a.compatibility[k]===t.compatibility[k])&&Math.abs(t.trophies-a.trophies)<=Math.min(range(a),range(t))&&Math.max(t.latencyMs,a.latencyMs)<=Math.min(latency(a),latency(t)));
      if(!b) continue;
      const room={id:id(),state:'preparing',users:[a.userId,b.userId],ticketIds:[a.id,b.id],ready:{},disconnected:{},lastSeen:{[a.userId]:now,[b.userId]:now},deadline:now+this.c.readyMs};
      s.rooms[room.id]=room; s.metrics.reservations++;
      for(const t of [a,b]) { t.state='reserved'; const session=s.sessions[t.userId]; session.state='preparing'; session.roomId=room.id; }
    }
  }
  tick() { return this.store.transaction(s=>{const now=this.now();this.sweep(s,now);this.match(s,now);return s.metrics;}); }
}
