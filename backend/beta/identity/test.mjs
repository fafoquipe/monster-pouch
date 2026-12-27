import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtemp,rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {Worker,isMainThread,parentPort,workerData} from 'node:worker_threads';
import {PUBLIC_ID_ALPHABET,generatePublicId,normalizePublicId,validInternalKey,validContext,PublicIdentityService} from './public-id.mjs';
import {SQLiteIdentityStore} from './sqlite-id-store.mjs';

if(!isMainThread){
  try{
    const store=new SQLiteIdentityStore(workerData.path,{candidate:(()=>{let n=0;return()=>n++?'BBBBBBBB':'AAAAAAAA';})()});
    parentPort.postMessage({ready:true});Atomics.wait(new Int32Array(workerData.barrier),0,0);
    const publicId=store.ensureId(workerData.account);store.close();parentPort.postMessage({publicId});
  }catch(error){parentPort.postMessage({error:error.message});}
}else{
  function fixture(t){let time=100000;const store=new SQLiteIdentityStore(':memory:',{now:()=>time});t.after(()=>store.close());return {store,now:()=>time,advance(ms){time+=ms;}};}
  async function concurrent(path,accounts){
    const barrier=new SharedArrayBuffer(4),workers=accounts.map(account=>new Worker(new URL(import.meta.url),{workerData:{path,account,barrier}}));
    try{
      await Promise.all(workers.map(worker=>new Promise((resolve,reject)=>{worker.once('error',reject);worker.once('message',m=>m.ready?resolve():reject(new Error(m.error)));})));
      const results=workers.map(worker=>new Promise((resolve,reject)=>{worker.once('error',reject);worker.once('message',m=>m.error?reject(new Error(m.error)):resolve(m.publicId));}));
      Atomics.store(new Int32Array(barrier),0,1);Atomics.notify(new Int32Array(barrier),0,2);
      return await Promise.all(results);
    }finally{await Promise.all(workers.map(worker=>worker.terminate()));}
  }

  test('8 symbols from 32-character alphabet, normalization and strict namespaces',()=>{
    assert.equal(PUBLIC_ID_ALPHABET.length,32);assert.equal(new Set(PUBLIC_ID_ALPHABET).size,32);
    assert.equal(normalizePublicId(' jl29lyyq '),'JL29LYYQ');
    for(const value of ['JL29LYY0','JL29LYYO','JL29LYY1','JL29LYYI','AAAAAAAAA',null,[],'ＡAAAAAAA',"';DROP TABLE public_ids;--"]){assert.equal(normalizePublicId(value),null);}
    const generated=new Set();for(let i=0;i<5000;i++){const value=generatePublicId();assert.equal(value.length,8);assert.equal(normalizePublicId(value),value);generated.add(value);}
    assert.equal(generated.size,5000); // Smoke check, not a claim of collision impossibility.
    for(const value of ['user','ugs:','ugs:x\n','ugs:a\u0000b',"ugs:x'",'UGS:abc'])assert.equal(validInternalKey(value),false);
    for(const value of ['','room\n',"room';--",'x'.repeat(129)])assert.equal(validContext(value),false);
  });

  test('collision retries bounded and stable mapping cannot update/delete, with safe SQL parameters',t=>{
    const f=fixture(t);f.store.candidate=()=> 'AAAAAAAA';
    assert.equal(f.store.ensureId('ugs:one'),'AAAAAAAA');
    assert.equal(f.store.ensureId('ugs:one'),'AAAAAAAA');
    assert.throws(()=>f.store.ensureId('ugs:two'),e=>e.status===503&&e.code==='identity_allocation_unavailable');
    assert.equal(f.store.db.prepare('SELECT count(*) AS n FROM public_ids').get().n,1);
    let count=0;f.store.candidate=()=>++count<3?'AAAAAAAA':'BBBBBBBB';assert.equal(f.store.ensureId('ugs:two'),'BBBBBBBB');assert.equal(count,3);
    assert.throws(()=>f.store.db.exec("UPDATE public_ids SET public_id='CCCCCCCC' WHERE internal_key='ugs:one'"),/immutable_public_id/);
    assert.throws(()=>f.store.db.exec("DELETE FROM public_ids WHERE internal_key='ugs:one'"),/immutable_public_id/);
    assert.throws(()=>f.store.ensureId("ugs:x'; DROP TABLE public_ids;--"));
    assert.equal(f.store.db.prepare('SELECT count(*) AS n FROM public_ids').get().n,2);
  });

  test('two actual SQLite worker connections race same account and distinct-account collision; survives restart',{timeout:20000},async t=>{
    const dir=await mkdtemp(join(tmpdir(),'eronya-public-id-'));t.after(()=>rm(dir,{recursive:true,force:true}));const path=join(dir,'identity.sqlite');
    new SQLiteIdentityStore(path).close();
    const same=await concurrent(path,['ugs:same','ugs:same']);assert.deepEqual(same,['AAAAAAAA','AAAAAAAA']);
    const otherPath=join(dir,'other.sqlite');new SQLiteIdentityStore(otherPath).close();
    const different=await concurrent(otherPath,['ugs:first','ugs:second']);assert.equal(new Set(different).size,2);assert.deepEqual([...different].sort(),['AAAAAAAA','BBBBBBBB']);
    const reopened=new SQLiteIdentityStore(path);try{assert.equal(reopened.ensureId('ugs:same'),'AAAAAAAA');}finally{reopened.close();}
  });

  test('mandatory server authentication/context, anti-impersonation and private scoped grants',async t=>{
    const f=fixture(t),viewer='ugs:viewer',target='ugs:target',outsider='ugs:outsider';
    const viewerId=f.store.ensureId(viewer),targetId=f.store.ensureId(target);f.store.ensureId(outsider);
    const auth=async request=>request.token==='viewer'?{internalKey:viewer}:request.token==='outsider'?{internalKey:outsider}:null;
    const trustedContext=async request=>{if(request.session==='verified-room')return 'room_1';throw new Error('denied');};
    assert.throws(()=>new PublicIdentityService({store:f.store,authenticate:auth}),/verified_identity_and_context_required/);
    const service=new PublicIdentityService({store:f.store,authenticate:auth,trustedContext,now:f.now});
    const request={token:'viewer',session:'verified-room',internalKey:target,publicId:targetId,context:'room_2'};
    assert.deepEqual(await service.self(request),{publicId:viewerId});
    const denied=async value=>{try{await service.publicView(request,value);}catch(e){return {status:e.status,code:e.code};}assert.fail('resolution unexpectedly allowed');};
    assert.deepEqual(await denied(targetId),await denied('ZZZZZZZZ'));
    f.store.grant(viewer,target,'room_1',f.now()+1000);
    assert.deepEqual(await service.publicView(request,targetId.toLowerCase()),{publicId:targetId});
    assert.deepEqual(await service.resolveForServer(request,targetId),{internalKey:target,publicId:targetId});
    await assert.rejects(service.publicView({...request,token:'outsider'},targetId),e=>e.status===404&&e.code==='not_found');
    await assert.rejects(service.publicView({...request,session:'unverified',context:'room_1'},targetId),e=>e.status===404&&e.code==='not_found');
    await assert.rejects(service.self({token:'invalid',internalKey:viewer}),e=>e.status===401);
    f.advance(1000);assert.deepEqual(await denied(targetId),{status:404,code:'not_found'});assert.equal(f.store.purgeExpired(),1);
    f.store.grant(viewer,target,'room_1',f.now()+2000);assert.equal(f.store.revokeContext('room_1'),1);assert.deepEqual(await denied(targetId),{status:404,code:'not_found'});
    assert.equal(f.store.ensureId(target),targetId);
    assert.equal(typeof service.list,'undefined');assert.equal(typeof service.search,'undefined');
  });

  test('grant expiry bounds, unknown principal, limiter isolation/reset and invalid lookup',async t=>{
    const f=fixture(t),account='ugs:one';f.store.ensureId(account);
    for(const expiry of [f.now(),f.now()-1,f.now()+86400001,Infinity,NaN])assert.throws(()=>f.store.grant(account,account,'room',expiry),/invalid_server_grant/);
    assert.equal(f.store.lookupGranted(account,"'; DROP TABLE public_ids;--",'room',f.now()),null);
    const service=new PublicIdentityService({store:f.store,authenticate:async request=>({internalKey:request.key}),trustedContext:async()=>null,now:f.now});
    await assert.rejects(service.self({key:'ugs:bad\n'}),e=>e.status===401);
    for(let i=0;i<60;i++)await service.self({key:account});await assert.rejects(service.self({key:account}),e=>e.status===429);
    assert.ok((await service.self({key:'ugs:another'})).publicId);f.advance(60000);assert.ok((await service.self({key:account})).publicId);
  });

  test('account limiter memory stays bounded and frees capacity when window expires',async t=>{
    const f=fixture(t),service=new PublicIdentityService({store:f.store,authenticate:async request=>({internalKey:request.key}),trustedContext:async()=>null,now:f.now});
    for(let i=0;i<1024;i++)await service.self({key:'ugs:limited-'+i});
    await assert.rejects(service.self({key:'ugs:overflow'}),e=>e.status===429);
    assert.equal(f.store.db.prepare('SELECT count(*) AS n FROM public_ids').get().n,1024);
    f.advance(60000);assert.ok((await service.self({key:'ugs:overflow'})).publicId);
  });
}
