import {MatchFault} from './match-lifecycle.mjs';
// Fetch-compatible adapter. No reserve/provision/finish/transportLost public endpoints.
// Instantiate ONLY server-side with a real bearer verifier. No default or test auth.
export function matchLifecycleHandler({lifecycle,verify,limiter}) {
  if(!lifecycle||typeof verify!=='function'||!limiter)throw Error('server_dependencies_required');
  return async request=>{
    try {
      if(request.method!=='POST')throw new MatchFault(405,'post_required');
      const action=new URL(request.url).pathname.match(/^\/v2\/match\/(resolve|resume|status|ready|ack|heartbeat|reconnect)$/)?.[1];
      if(!action)throw new MatchFault(404,'not_found');
      if(request.headers.get('content-type')?.split(';')[0]!=='application/json')throw new MatchFault(415,'json_required');
      const token=request.headers.get('authorization')??'';
      if(!/^Bearer [^\s]{1,8192}$/.test(token))throw new MatchFault(401,'unauthorized');
      const principal=await verify(token);
      if(!principal)throw new MatchFault(401,'unauthorized');
      limiter.take(principal.id);
      let bytes=0,raw='';const decoder=new TextDecoder('utf-8',{fatal:true});
      if(request.body)for await(const chunk of request.body){bytes+=chunk.length;if(bytes>2048)throw new MatchFault(413,'body_too_large');raw+=decoder.decode(chunk,{stream:true});}
      raw+=decoder.decode();let body;try{body=JSON.parse(raw);}catch{throw new MatchFault(400,'invalid_json');}
      const result=lifecycle.run(principal,action,body);
      // Status is scoped to this exact match/version AND its required dependencies.
      // A valid final receipt remains retrievable while admission dependencies are down.
      return Response.json(result,{status:action==='resolve'||result.available||result.result?200:503,headers:{'Cache-Control':'no-store'}});
    }catch(e){return Response.json({error:e.code??'unavailable'},{status:e.status??503,headers:{'Cache-Control':'no-store'}});}
  };
}
