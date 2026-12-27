import {defaults,RETENTION_CONTRACT} from './coordinator.mjs';
export class RoomClient {
  constructor(url,token){this.url=url;this.token=token;this.activationId=null;this.nextSequence=1;this.commands=new Map();this.activations=new Map();this.tail=Promise.resolve();}
  serial(fn){const result=this.tail.then(fn,fn);this.tail=result.catch(()=>{});return result;}
  async request(action,body={}){
    const response=await fetch(`${this.url}/v1/${action}`,{method:'POST',headers:{Authorization:`Bearer ${this.token}`,'Content-Type':'application/json'},body:JSON.stringify(body)});
    const result=await response.json();if(!response.ok){const error=new Error(result.error);error.status=response.status;throw error;}return result;
  }
  remember(map,key,value){map.set(key,value);if(map.size>128)map.delete(map.keys().next().value);}
  adopt(result){if(result.activationId){if(this.activationId!==result.activationId)this.nextSequence=1;this.activationId=result.activationId;this.nextSequence=Math.max(this.nextSequence,result.nextSequence??1);}return result;}
  activate(requestId=crypto.randomUUID()){
    return this.serial(async()=>{
      let body=this.activations.get(requestId);
      if(!body){
        const challenge=await this.request('challenge');
        if(challenge.contract!==RETENTION_CONTRACT)throw new Error('incompatible_queue_contract');
        if(challenge.session)return this.adopt(challenge.session);
        body={requestId,nonce:challenge.nonce};this.remember(this.activations,requestId,body);
      }
      return this.adopt(await this.request('activate',body));
    });
  }
  call(action,fields={},requestId=crypto.randomUUID()){
    return this.serial(async()=>{
      if(action==='status')return this.adopt(await this.request(action,{activationId:this.activationId}));
      const cached=this.commands.get(requestId);
      const body={activationId:cached?.activationId??this.activationId,requestId,seq:cached?.seq??this.nextSequence,...fields};
      this.remember(this.commands,requestId,body);
      const result=await this.request(action,body);
      if(body.activationId===this.activationId)this.nextSequence=Math.max(this.nextSequence,body.seq+1);
      return this.adopt(result);
    });
  }
  // For retries outside the bounded local requestId cache, retain the exact
  // envelope and use this method: never assign a fresh sequence to an old wire command.
  retry(action,envelope){return this.serial(async()=>this.adopt(await this.request(action,envelope)));}
  queue(fields={},requestId){const {mode,protocol,content,rules,region}=defaults;return this.call('queue',{mode,protocol,content,rules,region,latencyMs:30,...fields},requestId);}
  status(){return this.call('status');}
  ready(state,requestId){return this.call('ready',{roomId:state.room.id,ticketId:state.ticketId},requestId);}
}
