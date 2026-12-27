import {boundedText} from '../rooms/http-guards.mjs';
const fault=code=>Object.assign(new Error(code),{code,status:503});
const uuid=value=>typeof value==='string'&&/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/.test(value);

// Credentials enter only from private Worker secret bindings after authorization.
// Never place this object or its returned headers in storage, responses or logs.
export class ServiceTokenProvider {
  #keyId; #secret; #cached=null; #inflight=null;
  constructor({projectId,environmentId,keyId,secret,fetchImpl=fetch,now=Date.now,timeoutMs=4000}){
    if(!uuid(projectId)||!uuid(environmentId)||typeof keyId!=='string'||!/^[A-Za-z0-9_-]{1,128}$/.test(keyId)||
       typeof secret!=='string'||! /^[\x21-\x7e]{1,512}$/.test(secret)||secret.includes(':')||!Number.isInteger(timeoutMs)||timeoutMs<1||timeoutMs>5000)
      throw fault('service_identity_not_configured');
    this.#keyId=keyId;this.#secret=secret;this.fetchImpl=(...args)=>fetchImpl(...args);this.now=now;this.timeoutMs=timeoutMs;
    this.url=`https://services.api.unity.com/auth/v2/token-exchange?projectId=${projectId}&environmentId=${environmentId}`;
  }
  async authorization(){
    if(this.#cached?.expiresAt>this.now()+60000)return this.#cached.authorization;
    if(this.#inflight)return this.#inflight;
    const pending=this.#exchange();this.#inflight=pending;
    try{return await pending;}finally{if(this.#inflight===pending)this.#inflight=null;}
  }
  async #exchange(){
    this.#cached=null;const controller=new AbortController();let timer;
    const deadline=new Promise((_,reject)=>{timer=setTimeout(()=>{controller.abort();reject(fault('service_identity_timeout'));},this.timeoutMs);});
    const run=async()=>{
      const response=await this.fetchImpl(this.url,{method:'POST',headers:{Authorization:'Basic '+btoa(this.#keyId+':'+this.#secret),'Content-Type':'application/json'},
        body:'{}',redirect:'manual',signal:controller.signal});
      if(response.status!==201||response.headers.get('content-type')?.split(';')[0]!=='application/json')throw fault('service_identity_unavailable');
      let value,payload;
      try{
        value=JSON.parse(await boundedText(response.body,12288));
        if(typeof value.accessToken!=='string'||value.accessToken.length>8192||! /^[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$/.test(value.accessToken))throw Error();
        const encoded=value.accessToken.split('.')[1].replaceAll('-','+').replaceAll('_','/');
        payload=JSON.parse(atob(encoded));
      }catch{throw fault('invalid_service_identity_response');}
      // exp is read only for caching a token just obtained from Unity over TLS.
      // It is never used as authentication proof for an incoming request.
      const expiresAt=payload.exp*1000,now=this.now();
      if(!Number.isSafeInteger(expiresAt)||expiresAt<=now+60000||expiresAt>now+3900000)throw fault('invalid_service_identity_response');
      if(controller.signal.aborted)throw fault('service_identity_timeout');
      this.#cached={authorization:'Bearer '+value.accessToken,expiresAt:Math.min(expiresAt,now+3600000)};
      return this.#cached.authorization;
    };
    try{return await Promise.race([run(),deadline]);}finally{clearTimeout(timer);}
  }
}
