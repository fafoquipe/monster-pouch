import {createHostedAuthority} from '../online-hosting/hosted-authority.mjs';
import {createRoomsAuthService} from '../online-hosting/rooms-auth-service.mjs';
import {createUgsAuthenticator} from '../commerce/cloudflare/ugs-auth.mjs';
import {PersistentMatchStore,durableDriver} from './persistent-match-store.mjs';
import {PersistentMatchCoordinator} from './persistent-match-coordinator.mjs';
import {persistentMatchHandler,authenticateMatch,internalMatchProviders,matchError,publicMatchView} from './persistent-match-http.mjs';
import {MatchFault} from './match-lifecycle.mjs';
import {currentRelease} from './release-gateway.mjs';
import {boundedText} from './http-guards.mjs';
import {emptyState,assertSnapshotCapacity,MAX_STATE_BYTES} from './coordinator.mjs';
// Kept solely for reading/testing historical room_state snapshots. Public v1
// admission stays closed and never runs this store alongside canonical matches.
export class DurableSQLiteStore {
  constructor(storage,{maxStateBytes=MAX_STATE_BYTES}={}){this.storage=storage;this.sql=storage.sql;this.maxStateBytes=maxStateBytes;this.sql.exec('CREATE TABLE IF NOT EXISTS room_state(id INTEGER PRIMARY KEY CHECK(id=1),value TEXT NOT NULL)');this.sql.exec('INSERT OR IGNORE INTO room_state VALUES(1,?)',JSON.stringify(emptyState()));}
  transaction(fn){return this.storage.transactionSync(()=>{const previous=[...this.sql.exec('SELECT value FROM room_state WHERE id=1')][0].value,s=JSON.parse(previous),result=fn(s),next=JSON.stringify(s);assertSnapshotCapacity(previous,next,this.maxStateBytes);if(next!==previous)this.sql.exec('UPDATE room_state SET value=? WHERE id=1',next);return result;});}
}
// STAGING adapter. Requires real AUTH_SERVICE/MATCH_AUTHORITY and explicit versions.
// Missing integration/configuration returns 503; this file does not deploy bindings.
export class RegionCoordinator {
  constructor(ctx,env) {
    this.ctx=ctx;this.env=env;this.store=new PersistentMatchStore(durableDriver(ctx.storage));
    this.engine=null;this.initError=null;
    try {

      if(env.MATCH_AUTHORITY_MODE&&env.MATCH_AUTHORITY_MODE!=='ugs-service-v1')throw new MatchFault(503,'unsupported_authority_mode');
      const hosted=env.MATCH_AUTHORITY_MODE==='ugs-service-v1'?createHostedAuthority(this.store,env,{waitUntil:work=>ctx.waitUntil(work),flush:()=>ctx.storage.sync()}):null;
      this.authorityBroker=hosted?.broker??null;
      const authService=env.AUTH_SERVICE??(hosted?createRoomsAuthService(createUgsAuthenticator({projectId:env.UGS_PROJECT_ID,environmentId:env.UGS_ENVIRONMENT_ID,environmentName:env.UGS_ENVIRONMENT_NAME})):null);
      this.engine=new PersistentMatchCoordinator(this.store,{waitUntil:typeof ctx.waitUntil==='function'?work=>ctx.waitUntil(work):undefined,recoverOnConstruction:ctx.getWebSockets().length===0,versions:{protocol:env.MATCH_PROTOCOL,content:env.MATCH_CONTENT,rules:env.MATCH_RULES},providers:hosted?.providers??internalMatchProviders(env.MATCH_AUTHORITY)});
      this.verify=async authorization=>{
        if(!authService)throw new MatchFault(503,'real_auth_service_required');
        const response=await authService.fetch(new Request('https://auth.internal/verify',{method:'POST',headers:{Authorization:authorization},redirect:'manual'}));
        if(!response.ok)throw new MatchFault(401,'unauthorized');
        return JSON.parse(await boundedText(response.body,8192));
      };
      this.handler=persistentMatchHandler({coordinator:this.engine,verify:this.verify});
      // Runtime auto-pong timestamps are checkpointed together by the alarm;
      // expired authorization and replaced generations cannot renew presence.
      if(typeof WebSocketRequestResponsePair!=='undefined')ctx.setWebSocketAutoResponse(new WebSocketRequestResponsePair('ping','pong'));
    }catch(e){this.initError=e;}
  }
  async fetch(request) {
    try {
      if(!this.engine)throw this.initError instanceof MatchFault?this.initError:new MatchFault(503,'explicit_current_versions_required');
      const url=new URL(request.url);
      if(url.pathname==='/v2/authority/input'){
        if(!this.authorityBroker)throw new MatchFault(503,'hosted_authority_required');
        // Reentrant capability read while this SAME object awaits its outgoing job.
        // No player authentication/network call or result mutation occurs here.
        return await this.authorityBroker.inputResponse(request);
      }
      if(url.pathname.startsWith('/v1/'))throw new MatchFault(503,'legacy_admission_migration_required');
      if(url.pathname==='/v2/match/socket')return await this.socket(request);
      const result=await this.handler(request);await this.armAlarm();return result;
    }catch(e){return matchError(e);}
  }
  async socket(request) {
    if(request.method!=='GET'||request.headers.get('Upgrade')?.toLowerCase()!=='websocket')throw new MatchFault(400,'websocket_required');
    const url=new URL(request.url);if([...url.searchParams.keys()].some(k=>!['matchId','epoch'].includes(k)))throw new MatchFault(400,'invalid_context');
    const p=await authenticateMatch(request,this.verify,this.engine.now),body={matchId:url.searchParams.get('matchId'),epoch:url.searchParams.get('epoch')};
    this.engine.rate(p);let m=this.engine.context(p,body);
    if(m.phase!=='finished'&&!this.engine.dependencies(m.reservation)){
      await this.engine.prepare(body.matchId);
      m=this.engine.context(p,body);
    }
    if(m.phase==='finished'||!this.engine.dependencies(m.reservation))throw new MatchFault(503,'match_unavailable');
    const seat=m.seats.find(s=>s.userId===p.id),generation=seat.transportGeneration+1;
    const pair=new WebSocketPair(),client=pair[0],server=pair[1];
    server.serializeAttachment({id:p.id,expiresAt:p.expiresAt,...body,generation});
    this.ctx.acceptWebSocket(server,[p.id,body.matchId]);
    this.engine.life.transportConnected(body.matchId,p.id,generation);
    // Replace old socket only after the new generation is durable. Old close cannot
    // disconnect its replacement; total attached sockets stay bounded per account.
    for(const old of this.ctx.getWebSockets(p.id))if(old!==server)old.close(1000,'replaced');
    await this.armAlarm();return new Response(null,{status:101,webSocket:client});
  }
  async webSocketMessage(socket,message) {
    try {
      const a=socket.deserializeAttachment();this.engine.principal(a);
      if(typeof message!=='string'||new TextEncoder().encode(message).byteLength>34816)throw new MatchFault(413,'message_too_large');
      let frame;try{frame=JSON.parse(message);}catch{throw new MatchFault(400,'invalid_json');}
      if(!frame||Object.keys(frame).some(k=>!['action','body'].includes(k))||!['status','round','draft','bootstrap','ready','round-ready','ack','heartbeat','reconnect','command','journal'].includes(frame.action)||
        frame.body?.matchId!==a.matchId||frame.body?.epoch!==a.epoch)throw new MatchFault(400,'invalid_context');
      const m=this.engine.context(a,frame.body),seat=m.seats.find(s=>s.userId===a.id);
      if(seat.transportGeneration!==a.generation)throw new MatchFault(409,'retired_transport');
      const result=await this.engine.run(a,frame.action,frame.body);socket.send(JSON.stringify({ok:true,result:publicMatchView(a,result)}));await this.armAlarm();
    }catch(e){socket.send(JSON.stringify({ok:false,error:e.code??'unavailable',status:e.status??503}));if(e.status===401)socket.close(1008,'authorization_expired');}
  }
  webSocketClose(socket){const a=socket.deserializeAttachment();if(a)this.engine?.life.transportLost(a.matchId,a.id,a.generation);}
  webSocketError(socket){this.webSocketClose(socket);}
  async armAlarm(){
    const active=this.store.entries('matches').some(([,m])=>m.phase!=='finished'),queue=this.store.get('queue','current');
    const pendingQueue=queue&&this.engine.queue.hasMaintenance(queue);
    if((active||pendingQueue)&&await this.ctx.storage.getAlarm()===null)await this.ctx.storage.setAlarm(Date.now()+60000);
  }
  async alarm(){try{if(this.engine){
    const proofs=this.ctx.getWebSockets().flatMap(socket=>{const a=socket.deserializeAttachment(),at=this.ctx.getWebSocketAutoResponseTimestamp(socket)?.getTime();return a&&at?[{...a,at}]:[];});
    if(proofs.length)this.engine.transportPulses(proofs);
    await this.engine.recover();
  }}finally{await this.armAlarm();}}
}
export default {async fetch(request,env){
  const release=await currentRelease(request,env);if(release)return release;
  if(!env.ROOMS)return Response.json({error:'rooms_binding_required'},{status:503});
  // Preserve the existing fixed object name and SQLite namespace across deployment.
  return env.ROOMS.get(env.ROOMS.idFromName('beta-fixed-v1')).fetch(request);
}};
