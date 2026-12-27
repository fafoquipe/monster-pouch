import assert from 'node:assert/strict';
import {mkdtemp,rm,writeFile,stat} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {startServer,testAuthenticator} from './server.mjs';
import {RoomClient} from './client.mjs';
const results=[];
for(const count of [2,10,25,50]) {
  const dir=await mkdtemp(join(tmpdir(),'eronya-soak-')),path=join(dir,'rooms.sqlite');
  const tokens=new Map(Array.from({length:count},(_,i)=>[`token-${i}`,{id:`player-${i}`,trophies:1000+(i%2)*20}]));
  const config={path,verify:testAuthenticator(tokens)};
  let server=await startServer(config),reads=0,writes=0,transactions=0,transactionMs=0;
  function instrument() {
    const original=server.store.transaction.bind(server.store);
    server.store.transaction=fn=>{
      const before=server.store.db.prepare('SELECT total_changes() AS n').get().n,start=performance.now();
      try{return original(fn);}finally{transactionMs+=performance.now()-start;transactions++;reads++;writes+=server.store.db.prepare('SELECT total_changes() AS n').get().n-before;}
    };
  }
  instrument();
  const samples=[];let requestBytes=0,responseBytes=0,expectedRejections=0,unexpectedErrors=0;
  const clients=[...tokens.keys()].map(token=>{
    const client=new RoomClient(server.url,token);
    client.request=async(action,body={})=>{
      const start=performance.now(),json=JSON.stringify(body);requestBytes+=Buffer.byteLength(json);
      try {
        const response=await fetch(`${client.url}/v1/${action}`,{method:'POST',headers:{Authorization:`Bearer ${token}`,'Content-Type':'application/json'},body:json});
        const raw=await response.text();responseBytes+=Buffer.byteLength(raw);const result=JSON.parse(raw);
        if(!response.ok){const error=new Error(result.error);error.status=response.status;throw error;}return result;
      }finally{samples.push(performance.now()-start);}
    };return client;
  });
  const cpuBefore=process.cpuUsage(),start=performance.now();let restartRecovered=false;
  try {
    await Promise.all(clients.map(c=>c.activate()));
    // Duplicate requests use the same key and must not make another ticket.
    await Promise.all(clients.map(c=>Promise.all([c.queue({},'search'),c.queue({},'search')])));
    let states=await Promise.all(clients.map(c=>c.status()));
    await Promise.all(clients.map((c,i)=>states[i].room?c.ready(states[i]):null));
    states=await Promise.all(clients.map(c=>c.status()));
    const rooms=states.filter(s=>s.state==='active').map(s=>s.room.id);
    assert.equal(new Set(rooms).size,Math.floor(count/2));assert.equal(states.filter(s=>s.state==='waiting').length,count%2);
    await Promise.all(clients.map(c=>c.call('disconnect')));
    await new Promise(r=>setTimeout(r,1100));
    await Promise.all(clients.map(c=>c.call('heartbeat')));
    const beforeRestart=await Promise.all(clients.map(c=>c.status()));
    await server.close();server=await startServer(config);instrument();clients.forEach(c=>c.url=server.url);
    const afterRestart=await Promise.all(clients.map(c=>c.status()));
    assert.deepEqual(afterRestart.map(s=>s.room?.id??null),beforeRestart.map(s=>s.room?.id??null));restartRecovered=true;
    // Real wall-clock wait, heartbeat/status traffic across tick alarms; no combat simulated.
    for(let cycle=0;cycle<3;cycle++) {
      await new Promise(r=>setTimeout(r,2100));
      await Promise.all(clients.map(c=>c.call('heartbeat')));await Promise.all(clients.map(c=>c.status()));
    }
    const victim=states.findIndex(s=>s.state==='active'),intruder=(victim+1)%count;
    await assert.rejects(clients[intruder].request('status',{activationId:clients[victim].activationId}),e=>{assert.equal(e.status,409);expectedRejections++;return true;});
    await assert.rejects(clients[victim].call('result',{winner:'player-0',coins:999}),e=>{assert.equal(e.status,404);expectedRejections++;return true;});
    await Promise.all(clients.map(c=>c.call('leave',{},'exit')));
    await Promise.all(clients.map(c=>c.call('leave',{},'exit')));
    const snapshot=server.store.inspect();assert.equal(Object.keys(snapshot.sessions).length,0);
    assert.equal(Object.values(snapshot.rooms).filter(r=>r.state!=='closed').length,0);
    const databaseBytes=(await stat(path)).size,walBytes=await stat(path+'-wal').then(s=>s.size,()=>0);
    const cpu=process.cpuUsage(cpuBefore);samples.sort((a,b)=>a-b);
    const ms=performance.now()-start;
    const result={clients:count,pairedRooms:Math.floor(count/2),waiting:count%2,durationMs:+ms.toFixed(2),httpRequests:samples.length,expectedRejections,unexpectedErrors,duplicateAssignments:0,restartRecovered,requestP50Ms:+samples[Math.floor(samples.length*.5)].toFixed(2),requestP95Ms:+samples[Math.floor(samples.length*.95)].toFixed(2),requestMaxMs:+samples.at(-1).toFixed(2),cpuUserMs:cpu.user/1000,cpuSystemMs:cpu.system/1000,rssBytes:process.memoryUsage().rss,requestJsonBytes:requestBytes,responseJsonBytes:responseBytes,transactions,transactionMs:+transactionMs.toFixed(2),stateRowReads:reads,stateRowWrites:writes,snapshotBytes:Buffer.byteLength(JSON.stringify(snapshot)),databaseBytes,walBytes};
    results.push(result);console.log(JSON.stringify(result));
  } catch(error) {unexpectedErrors++;throw error;}
  finally {await server.close();await rm(dir,{recursive:true,force:true});}
}
const report={at:new Date().toISOString(),node:process.version,environment:'Local file-backed SQLite, real loopback HTTP, 4 sequential cohorts. Session coordination only, no simulation/rendering/mobile RTT. CPU is process-wide, SQL counts instrumented state-row operations; excludes cloud auth, alarms and platform internals. No public capacity claim.',results};
await writeFile(new URL('./soak-results.json',import.meta.url),JSON.stringify(report,null,2)+'\n');
