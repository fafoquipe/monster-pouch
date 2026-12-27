import http from 'node:http';
import { Coordinator, Fault } from './coordinator.mjs';
import { SQLiteStore } from './sqlite.mjs';
import { RequestLimiter } from './http-guards.mjs';
const loopback = address => address==='127.0.0.1'||address==='::1'||address==='::ffff:127.0.0.1';
export function testAuthenticator(tokens) {
  const verify=async (request, peer) => { if(!loopback(peer)) throw new Fault(403,'test_auth_loopback_only'); const value=tokens.get(request.headers.authorization?.replace(/^Bearer /,'')); if(!value) throw new Fault(401,'unauthorized'); return value; };
  verify.testOnly=true; return verify;
}
export async function startServer({path=':memory:',host='127.0.0.1',port=0,verify,options={},tickMs=250}={}) {
  // This prototype is deliberately loopback-only, including custom auth adapters.
  if(!loopback(host)) throw new Error('local_server_loopback_only');
  if(typeof verify!=='function') throw new Error('authenticated_verifier_required');
  const store=new SQLiteStore(path), coordinator=new Coordinator(store,options), limiter=new RequestLimiter();
  const server=http.createServer(async(req,res)=>{
    const send=(status,body)=>{res.writeHead(status,{'Content-Type':'application/json','Cache-Control':'no-store'});res.end(JSON.stringify(body));};
    try {
      if(req.method!=='POST') throw new Fault(405,'post_required');
      const user=await verify(req,req.socket.remoteAddress);
      limiter.take(user?.id);
      if(req.headers['content-type']?.split(';')[0]!=='application/json') throw new Fault(415,'json_required');
      let bytes=0;const chunks=[];
      for await (const chunk of req) {bytes+=chunk.length;if(bytes>4096)throw new Fault(413,'body_too_large');chunks.push(chunk);}
      let raw;try {raw=new TextDecoder('utf-8',{fatal:true}).decode(Buffer.concat(chunks));}catch {throw new Fault(400,'invalid_utf8');}
      let body; try { body=JSON.parse(raw); } catch { throw new Fault(400,'invalid_json'); }
      const action=req.url?.match(/^\/v1\/([a-z]+)$/)?.[1];
      send(200,coordinator.run(user,action,body));
    } catch(error) { send(error.status??500,{error:error.code??'internal_error'}); }
  });
  server.requestTimeout=5000;server.headersTimeout=5000;
  await new Promise((resolve,reject)=>{server.once('error',reject);server.listen(port,host,resolve);});
  const timer=setInterval(()=>coordinator.tick(),tickMs);timer.unref();
  return {url:`http://${host==='::1'?'[::1]':host}:${server.address().port}`,store,coordinator,close:async()=>{clearInterval(timer);await new Promise(r=>server.close(r));store.close();}};
}
