import { startServer,testAuthenticator } from './server.mjs';
import { RoomClient } from './client.mjs';
import { writeFile } from 'node:fs/promises';
import assert from 'node:assert/strict';
const results=[];
for(const count of [2,10,25,50]) {
  const tokens=new Map(Array.from({length:count},(_,i)=>[`token-${i}`,{id:`player-${i}`,trophies:1000}]));
  const server=await startServer({verify:testAuthenticator(tokens)});
  try {
    const clients=[...tokens.keys()].map(token=>new RoomClient(server.url,token));
    const samples=[];const timed=async fn=>{const start=performance.now();const result=await fn();samples.push(performance.now()-start);return result;};
    const start=performance.now();await Promise.all(clients.map(c=>timed(()=>c.activate())));await Promise.all(clients.map(c=>timed(()=>c.queue())));
    const states=await Promise.all(clients.map(c=>timed(()=>c.status())));
    await Promise.all(clients.map((c,i)=>states[i].room?timed(()=>c.ready(states[i])):null));
    const final=await Promise.all(clients.map(c=>timed(()=>c.status())));
    const elapsed=performance.now()-start;const state=server.store.inspect();samples.sort((a,b)=>a-b);
    const active=final.filter(s=>s.state==='active').length, waiting=final.filter(s=>s.state==='waiting').length;
    assert.equal(active,Math.floor(count/2)*2);assert.equal(waiting,count%2);assert.equal(state.metrics.reservations,Math.floor(count/2));
    assert.equal(new Set(Object.values(state.rooms).flatMap(r=>r.users)).size,active);
    results.push({clients:count,activePlayers:active,waitingPlayers:waiting,rooms:state.metrics.reservations,httpRequests:samples.length,totalMs:+elapsed.toFixed(2),requestP50Ms:+samples[Math.floor(samples.length*.5)].toFixed(2),requestP95Ms:+samples[Math.floor(samples.length*.95)].toFixed(2),maxMs:+samples.at(-1).toFixed(2),requestsPerSecond:+(samples.length/elapsed*1000).toFixed(1),duplicateAssignments:0});
  } finally {await server.close();}
}
const report={at:new Date().toISOString(),node:process.version,environment:'single process, loopback HTTP, SQLite :memory:, one run per cohort; smoke measurement, not capacity/SLA',results};
await writeFile(new URL('./benchmark-results.json',import.meta.url),JSON.stringify(report,null,2)+'\n');console.log(JSON.stringify(report,null,2));
