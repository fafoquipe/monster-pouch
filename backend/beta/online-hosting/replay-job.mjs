// Private coordinator -> simulator adapter. This is not an HTTP request handler.
import {validPreparationCommand} from '../rooms/preparation-command-shape.mjs';
const encoder=new TextEncoder();
const bytes=value=>encoder.encode(JSON.stringify(value)).byteLength;
const fail=()=>{throw new Error('invalid_trusted_replay_input');};
const object=v=>v&&typeof v==='object'&&!Array.isArray(v);
const exact=(v,keys)=>{if(!object(v)||Object.keys(v).length!==keys.length||Object.keys(v).some(k=>!keys.includes(k)))fail();};
const integer=(n,min,max)=>Number.isSafeInteger(n)&&n>=min&&n<=max;
const identifier=v=>typeof v==='string'&&/^[A-Za-z0-9_-]{1,96}$/.test(v);
const character=v=>typeof v==='string'&&/^[A-Za-z0-9_-]{1,64}$/.test(v);
const user=v=>typeof v==='string'&&/^ugs:[A-Za-z0-9_-]{1,96}$/.test(v);
const hash=v=>typeof v==='string'&&/^[a-f0-9]{64}$/.test(v);
export async function replayDigest(value){return [...new Uint8Array(await crypto.subtle.digest('SHA-256',encoder.encode(JSON.stringify(value))))].map(b=>b.toString(16).padStart(2,'0')).join('');}

function loadout(value,userId,selectionLimit){
  exact(value,['userId','monsterId','whelpIds','abilityAccess']);
  if(value.userId!==userId||!character(value.monsterId)||!Array.isArray(value.whelpIds)||value.whelpIds.length>selectionLimit||
     !value.whelpIds.every(character)||new Set(value.whelpIds).size!==value.whelpIds.length)fail();
  exact(value.abilityAccess,['unrestricted','entries']);
  // Production grants are explicit inventory entries; unrestricted is only a test mode.
  if(value.abilityAccess.unrestricted!==false||!Array.isArray(value.abilityAccess.entries)||value.abilityAccess.entries.length>44)fail();
  let previous='';
  for(const entry of value.abilityAccess.entries){
    exact(entry,['characterId','abilityIds']);
    if(!character(entry.characterId)||entry.characterId<=previous||!Array.isArray(entry.abilityIds)||entry.abilityIds.length<1||entry.abilityIds.length>3||
       entry.abilityIds.some((id,i)=>!character(id)||i>0&&id<=entry.abilityIds[i-1]))fail();
    previous=entry.characterId;
  }
}
function journal(value,reservation,round,side,clockPolicy){
  exact(value,['schema','matchId','epoch','round','side','commands','commandTicks','preparationTicks','clockPolicy']);
  if(value.schema!==1||value.matchId!==reservation.matchId||value.epoch!==reservation.epoch||value.round!==round||value.side!==side||value.clockPolicy!==clockPolicy||
     !integer(value.preparationTicks,0,12000)||!Array.isArray(value.commands)||!Array.isArray(value.commandTicks)||value.commands.length>256||value.commands.length!==value.commandTicks.length||bytes(value)>32768)fail();
  let previous=0;
  for(let i=0;i<value.commands.length;i++){
    const command=value.commands[i],tick=value.commandTicks[i];
    if(!validPreparationCommand(command)||Object.keys(command).some(k=>!['kind','unit','slot','index','x','y','bench','sourceBench'].includes(k))||
       typeof command.kind!=='string'||command.kind.length>32||command.unit!=null&&!character(command.unit)||
       ['slot','index','x','y'].some(k=>k in command&&!integer(command[k],-2147483648,2147483647))||
       ['bench','sourceBench'].some(k=>k in command&&typeof command[k]!=='boolean')||bytes(command)>2048||
       !integer(tick,previous,Math.min(3999,value.preparationTicks)))fail();
    previous=tick;
  }
}

export async function buildReplayJob(input,pins,principal,{now=Date.now}={}){
  exact(input,['reservation','preparation','journals','round','inputId']);
  if(bytes(input)>1048576||!hash(input.inputId)||!integer(input.round,1,64)||!pins||!principal||!user(principal.id)||!integer(principal.expiresAt,now()+1,Number.MAX_SAFE_INTEGER))fail();
  if(!integer(pins.selectionLimit,1,7)||!hash(pins.catalogueSha256)||!hash(pins.abilitySignature)||!identifier(pins.rules)||
     typeof pins.mechanicsVersion!=='string'||!/^[-A-Za-z0-9_.]{1,128}$/.test(pins.mechanicsVersion)||
     !/^mp-[-A-Za-z0-9_]{1,90}$/.test(pins.protocol??'')||pins.clockPolicy!=='bo5-clock-10ms-v1'||
     !/^[a-f0-9-]{36}$/.test(pins.projectId??'')||!/^[a-f0-9-]{36}$/.test(pins.environmentId??''))fail();
  const {reservation:r,preparation:p,journals}=input;
  exact(r,['matchId','epoch','users','protocol','content','rules','seed']);
  if(!/^[a-f0-9]{32}$/.test(r.matchId??'')||!identifier(r.epoch)||!Array.isArray(r.users)||r.users.length!==2||!r.users.every(user)||r.users[0]===r.users[1]||!r.users.includes(principal.id)||
     !integer(r.seed,-2147483648,2147483647)||r.seed===0||r.protocol!==pins.protocol||r.content!==pins.catalogueSha256||r.rules!==pins.rules)fail();
  exact(p,['schema','loadouts','mechanicsVersion','catalogueSha256','abilitySignature','clockPolicy']);
  if(p.schema!==1||!Array.isArray(p.loadouts)||p.loadouts.length!==2||p.mechanicsVersion!==pins.mechanicsVersion||p.catalogueSha256!==pins.catalogueSha256||
     p.abilitySignature!==pins.abilitySignature||p.clockPolicy!==pins.clockPolicy||!Array.isArray(journals)||journals.length!==input.round*2)fail();
  p.loadouts.forEach((value,i)=>loadout(value,r.users[i],pins.selectionLimit));
  const rounds=[];
  for(let i=0;i<journals.length;i++){
    const item=journals[i],round=Math.floor(i/2)+1,side=i%2;
    exact(item,['userId','round','sealed','inputId']);
    if(item.userId!==r.users[side]||item.round!==round||!hash(item.inputId))fail();
    journal(item.sealed,r,round,side,p.clockPolicy);
    if(item.inputId!==await replayDigest({reservation:r,round,userId:item.userId,sealed:item.sealed}))fail();
    if(side===1){
      const inputId=await replayDigest({reservation:r,preparation:p,journals:journals.slice(0,i+1),round});
      rounds.push({inputId,blue:JSON.stringify(journals[i-1].sealed),red:JSON.stringify(item.sealed)});
    }
  }
  if(rounds.at(-1).inputId!==input.inputId)fail();
  const result={schema:1,projectId:pins.projectId,environmentId:pins.environmentId,callerUserId:principal.id,
    expiresAt:Math.min(now()+20000,principal.expiresAt),reservation:structuredClone(r),preparation:structuredClone(p),rounds};
  if(bytes(result)>1048576)fail();
  return result;
}
