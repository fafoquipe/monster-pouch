import {MatchFault} from './match-lifecycle.mjs';
import {boundedText,RequestLimiter} from './http-guards.mjs';
export async function authenticateMatch(request,verify,now=Date.now) {
  const token=request.headers.get('authorization')??'';
  if(!/^Bearer [^\s]{1,8192}$/.test(token))throw new MatchFault(401,'unauthorized');
  const p=await verify(token);
  if(!p||!/^ugs:[A-Za-z0-9_-]{1,96}$/.test(p.id??'')||!Number.isSafeInteger(p.expiresAt)||p.expiresAt<=now())throw new MatchFault(401,'unauthorized');
  // Only identity/expiry cross this boundary. Never accept auth-provided local totals.
  return {id:p.id,expiresAt:p.expiresAt};
}
export function persistentMatchHandler({coordinator,verify}) {
  if(!coordinator||typeof verify!=='function')throw Error('real_auth_service_required');
  const latencyLimiter=new RequestLimiter({now:coordinator.now,limit:600,maxKeys:1});
  return async request=>{
    try{
      const url=new URL(request.url);
      if(url.pathname==='/v2/match/ping'&&!url.search){
        if(request.method!=='GET')throw new MatchFault(405,'get_required');
        latencyLimiter.take('coordinator-ping');
        const versions=coordinator.versions;
        if(!versions)throw new MatchFault(503,'explicit_current_versions_required');
        // The request reaches the same object as matchmaking. It measures RTT,
        // not UGS identity/Cloud Code latency; it neither admits nor renews presence.
        return Response.json({schema:1,region:'beta-fixed',protocol:versions.protocol,content:versions.content,rules:versions.rules},{headers:{'Cache-Control':'no-store'}});
      }
      const action=url.pathname.match(/^\/v2\/match\/(resolve|resume|status|round|draft|bootstrap|progress|loadout|enroll|skins\/(?:inventory|purchase)|shop\/(?:quote|purchase)|cases\/(?:list|open)|road\/(?:claims|claim)|ready|round-ready|ack|heartbeat|reconnect|command|journal|queue\/(?:challenge|activate|enter|queue|status|cancel|heartbeat|disconnect|leave|retire))$/)?.[1];
      if(!action||url.search)throw new MatchFault(404,'not_found');
      if(request.method!=='POST')throw new MatchFault(405,'post_required');
      if(request.headers.get('content-type')?.split(';')[0]!=='application/json')throw new MatchFault(415,'json_required');
      const p=await authenticateMatch(request,verify,coordinator.now);
      const raw=await boundedText(request.body,action==='journal'?34816:4096);
      let body;try{body=JSON.parse(raw);}catch{throw new MatchFault(400,'invalid_json');}
      if(!body||typeof body!=='object'||Array.isArray(body))throw new MatchFault(400,'invalid_fields');
      const result=await coordinator.run(p,action,body);
      return Response.json(publicMatchView(p,result),{headers:{'Cache-Control':'no-store'}});
    }catch(e){return matchError(e);}
  };
}
export const matchError=e=>Response.json({error:e.code??'unavailable'},{status:e.status??503,headers:{'Cache-Control':'no-store'}});
export function publicMatchView(principal,result){
  const view=structuredClone(result);
  if(view.result?.awards)view.result.awards=view.result.awards.filter(a=>a.userId===principal.id);
  return view;
}

// Service binding only. No user-selected URL and no public result route. The
// chief supplies the real implementation; absence leaves admission closed.
export function internalMatchProviders(binding) {
  if(!binding||typeof binding.fetch!=='function')return {};
  const call=async(method,input,max=8192)=>{
    const controller=new AbortController();let timer;
    const deadline=new Promise((_,reject)=>{timer=setTimeout(()=>{reject(new MatchFault(503,'trusted_authority_timeout'));controller.abort();},18000);});
    const perform=async()=>{
      const response=await binding.fetch(new Request(`https://match-authority.internal/v1/${method}`,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(input),redirect:'manual',signal:controller.signal}));
      if(!response.ok)throw new MatchFault(503,'trusted_authority_unavailable');
      const text=await boundedText(response.body,max);try{return JSON.parse(text);}catch{throw new MatchFault(503,'invalid_trusted_response');}
    };
    try{return await Promise.race([perform(),deadline]);}finally{clearTimeout(timer);}
  };
  return {verifyReservation:input=>call('verify-reservation',input),loadPreparation:input=>call('load-preparation',input,65536),
    sealJournal:input=>call('seal-journal',input,34816),verify:input=>call('verify-prefix',input),health:input=>call('health',input)};
}
