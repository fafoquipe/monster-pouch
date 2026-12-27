import { startServer,testAuthenticator } from './server.mjs';
import { RoomClient } from './client.mjs';
const tokens=new Map([['local-alice',{id:'alice',trophies:1000}],['local-bob',{id:'bob',trophies:1040}]]);
const server=await startServer({verify:testAuthenticator(tokens)});
try {
  const clients=[...tokens.keys()].map(token=>new RoomClient(server.url,token));
  await Promise.all(clients.map(c=>c.activate()));await Promise.all(clients.map(c=>c.queue()));
  const prepared=await Promise.all(clients.map(c=>c.status()));
  console.log('prepare:',JSON.stringify(prepared));
  await Promise.all(clients.map((c,i)=>c.ready(prepared[i])));
  console.log('two authenticated HTTP clients:',JSON.stringify(await Promise.all(clients.map(c=>c.status()))));
} finally {await server.close();}
