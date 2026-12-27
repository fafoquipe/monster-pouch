// Test-only bridge: existing behavioral fixtures now send nonce/sequence fields.
// Raw wire validation and retention/replay tests use the actual Coordinator directly.
import {Coordinator as RawCoordinator} from './coordinator.mjs';
export class Coordinator extends RawCoordinator {
  constructor(...args){super(...args);this.fixtureNonces=new Map();this.fixtureSequences=new Map();}
  run(user,action,body={}){
    if(body&&typeof body==='object'&&!Array.isArray(body)){
      if(action==='activate'&&typeof body.requestId==='string'&&body.nonce===undefined){
        const key=user.id+':'+body.requestId;
        let nonce=this.fixtureNonces.get(key);
        if(!nonce){const challenge=super.run(user,'challenge');if(challenge.session)throw new Error('session_exists');nonce=challenge.nonce;this.fixtureNonces.set(key,nonce);}
        body={...body,nonce};
      }else if(['queue','cancel','ready','heartbeat','disconnect','leave'].includes(action)&&body.seq===undefined){
        const key=user.id+':'+body.activationId+':'+body.requestId;
        let seq=this.fixtureSequences.get(key);
        if(seq===undefined){seq=this.store.transaction(s=>s.operations[key]?JSON.parse(s.operations[key].signature).seq:(Object.hasOwn(s.sessions,user.id)?s.sessions[user.id].seq??0:0)+1);this.fixtureSequences.set(key,seq);}
        body={...body,seq};
      }
    }
    return super.run(user,action,body);
  }
}
