import {boundedText} from '../rooms/http-guards.mjs';
import {buildReplayJob} from './replay-job.mjs';

const fail=(code,status=503)=>{throw Object.assign(new Error(code),{code,status});};
const hex=bytes=>[...crypto.getRandomValues(new Uint8Array(bytes))].map(x=>x.toString(16).padStart(2,'0')).join('');
const sameSecret=(a,b)=>{if(typeof a!=='string'||typeof b!=='string'||a.length!==b.length)return false;let diff=0;for(let i=0;i<a.length;i++)diff|=a.charCodeAt(i)^b.charCodeAt(i);return diff===0;};

// Instance ownership MUST be the same Durable Object as the pending match.
// Jobs are ephemeral capabilities, never serialized or logged. The sole outbound
// identity is a private service account; no player bearer can invoke the module.
export class AuthorityJobBroker {
  #jobs=new Map(); #inflight=new Map(); #serviceAuthorization; #reserveInvocation;
  constructor({pins,serviceAuthorization,reserveInvocation,moduleName='EronyaAuthority',fetchImpl=fetch,now=Date.now,timeoutMs=16000,maxJobs=25}){
    if(!pins||!/^[a-f0-9-]{36}$/.test(pins.projectId??'')||!/^[A-Za-z][A-Za-z0-9_]{0,63}$/.test(moduleName)||
       typeof serviceAuthorization!=='function'||typeof reserveInvocation!=='function'||!Number.isInteger(maxJobs)||maxJobs<1||maxJobs>25||
       !Number.isInteger(timeoutMs)||timeoutMs<1||timeoutMs>18000)throw Error('invalid_authority_configuration');
    Object.assign(this,{pins:structuredClone(pins),fetchImpl:(...args)=>fetchImpl(...args),now,timeoutMs,maxJobs});this.#serviceAuthorization=serviceAuthorization;this.#reserveInvocation=reserveInvocation;
    this.url=`https://cloud-code.services.api.unity.com/v1/projects/${pins.projectId}/modules/${moduleName}/VerifyJob`;
  }
  prune(){for(const [id,value] of this.#jobs)if(value.job.expiresAt<=this.now())this.#jobs.delete(id);}
  async verify(input){
    this.prune();
    if(!/^[a-f0-9]{64}$/.test(input?.inputId??''))fail('invalid_authority_input');
    // Participant comes from the immutable private reservation, never a request body.
    const candidate={id:input.reservation?.users?.[0],expiresAt:this.now()+20000};
    const job=await buildReplayJob(input,this.pins,candidate,{now:this.now});
    const key=input.inputId,existing=this.#inflight.get(key);if(existing)return existing;
    if(this.#jobs.size>=this.maxJobs)fail('authority_capacity');
    const work=this.#perform(job,input.reservation.matchId);
    this.#inflight.set(key,work);
    try{return await work;}finally{if(this.#inflight.get(key)===work)this.#inflight.delete(key);}
  }
  async #perform(job,matchId){
    // Async hashing above must not permit concurrent admissions past the bound.
    this.prune();if(this.#jobs.size>=this.maxJobs)fail('authority_capacity');
    const jobId=hex(16),nonce=hex(32),controller=new AbortController();
    this.#jobs.set(jobId,{job,nonce,reads:0});
    let timer;
    const timeout=new Promise((_,reject)=>{timer=setTimeout(()=>{controller.abort();reject(Object.assign(new Error('authority_timeout'),{code:'authority_timeout',status:503}));},this.timeoutMs);});
    const perform=async()=>{
      // Only the response to THIS outgoing TLS request can become a verified result.
      // No public route accepts a result, hash or winner from a phone/module callback.
      const authorization=await this.#serviceAuthorization();
      if(!/^Bearer [^\s]{1,8192}$/.test(authorization??''))fail('service_identity_required');
      if(controller.signal.aborted||job.expiresAt<=this.now())fail('authority_timeout');
      await this.#reserveInvocation({matchId});
      if(controller.signal.aborted||job.expiresAt<=this.now())fail('authority_timeout');
      const response=await this.fetchImpl(this.url,{method:'POST',headers:{Authorization:authorization,'Content-Type':'application/json'},
        body:JSON.stringify({params:{jobId,nonce,participantId:job.callerUserId.slice(4)}}),redirect:'manual',signal:controller.signal});
      if(response.status!==200||response.headers.get('content-type')?.split(';')[0]!=='application/json')fail('authority_unavailable');
      let value;try{value=JSON.parse(await boundedText(response.body,8192));}catch{fail('invalid_authority_response');}
      if(!value||typeof value!=='object'||Array.isArray(value)||!value.output||typeof value.output!=='object'||Array.isArray(value.output))fail('invalid_authority_response');
      return value.output; // Coordinator independently checks every receipt binding.
    };
    try{return await Promise.race([perform(),timeout]);}finally{clearTimeout(timer);this.#jobs.delete(jobId);}
  }
  // Reentered by Cloud Code while the object's outgoing verification is awaiting IO.
  // The 256-bit nonce is an expiring read capability disclosed only to the private
  // Cloud Code invocation. Reject missing capabilities locally before any UGS IO.
  // No response from this route can settle a match.
  async inputResponse(request){
    try{
      const url=new URL(request.url);
      if(url.pathname!=='/v2/authority/input'||url.search||request.method!=='POST')fail('not_found',404);
      if(request.headers.get('content-type')?.split(';')[0]!=='application/json')fail('json_required',415);
      let body;try{body=JSON.parse(await boundedText(request.body,256));}catch{fail('invalid_job_reference',400);}
      if(!body||Array.isArray(body)||Object.keys(body).length!==2||!Object.hasOwn(body,'jobId')||!Object.hasOwn(body,'nonce')||
         !/^[a-f0-9]{32}$/.test(body.jobId??'')||!/^[a-f0-9]{64}$/.test(body.nonce??''))fail('invalid_job_reference',400);
      this.prune();const value=this.#jobs.get(body.jobId);
      if(!value||!sameSecret(value.nonce,body.nonce)||value.reads>=2)fail('job_unavailable',404);
      value.reads++;
      return Response.json(value.job,{headers:{'Cache-Control':'no-store'}});
    }catch(error){return Response.json({error:error.code??'unavailable'},{status:error.status??503,headers:{'Cache-Control':'no-store'}});}
  }
}
