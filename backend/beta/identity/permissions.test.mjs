import test from 'node:test';
import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {pathToFileURL} from 'node:url';
// Offline review may point at an already-installed PGlite 0.5.15 entry point.
// Normal development resolves the pinned devDependency; this never downloads it.
const pgliteModule=process.env.ERONYA_PGLITE_MODULE;
const {PGlite}=await import(pgliteModule?pathToFileURL(pgliteModule).href:'@electric-sql/pglite');

test('private PostgreSQL migration: roles, RLS, immutable mappings, grants and SQL injection',{timeout:60000},async()=>{
  const db=new PGlite();let denied=0;
  const query=(text,args=[])=>db.query(text,args);
  const ensure=(key,id)=>query('select eronya_identity.ensure_public_id($1,$2) as id',[key,id]);
  const grant=(viewer,target,context,expiry)=>query('select eronya_identity.grant_context($1,$2,$3,$4::timestamptz)',[viewer,target,context,expiry]);
  const lookup=(viewer,id,context)=>query('select eronya_identity.lookup_granted($1,$2,$3) as key',[viewer,id,context]);
  try{
    await db.exec('create role anon nologin; create role authenticated nologin; create role service_role nologin;');
    await db.exec(await readFile(new URL('./migration.sql',import.meta.url),'utf8'));
    const rls=await query("select relrowsecurity from pg_class where oid in ('eronya_identity.public_ids'::regclass,'eronya_identity.context_grants'::regclass)");
    assert.deepEqual(rls.rows.map(row=>row.relrowsecurity),[true,true]);
    for(const role of ['anon','authenticated']){
      await db.exec('set role '+role);
      for(const operation of [()=>query('select * from eronya_identity.public_ids'),()=>query('select * from eronya_identity.context_grants'),()=>ensure('ugs:client','CCCCCCCC'),()=>grant('ugs:a','ugs:b','room',new Date(Date.now()+60000).toISOString()),()=>lookup('ugs:a','AAAAAAAA','room'),()=>query("select eronya_identity.revoke_context('room')")]){
        await assert.rejects(operation(),/permission denied/);denied++;
      }
      await db.exec('reset role');
    }
    await db.exec('set role service_role');
    assert.equal((await ensure('ugs:alice','AAAAAAAA')).rows[0].id,'AAAAAAAA');
    assert.equal((await ensure('ugs:alice','CCCCCCCC')).rows[0].id,'AAAAAAAA');
    assert.equal((await ensure('ugs:bob','BBBBBBBB')).rows[0].id,'BBBBBBBB');
    await assert.rejects(ensure('ugs:collision','AAAAAAAA'),error=>error.code==='23505');
    await assert.rejects(ensure("ugs:x';DROP TABLE eronya_identity.public_ids;--",'CCCCCCCC'),/invalid_server_identity/);
    await assert.rejects(ensure('ugs:bad',"';--"),/invalid_server_identity/);
    for(const direct of ['select * from eronya_identity.public_ids',"update eronya_identity.public_ids set public_id='CCCCCCCC'","delete from eronya_identity.public_ids"]){await assert.rejects(query(direct),/permission denied/);denied++;}
    const future=new Date(Date.now()+60000).toISOString();
    await grant('ugs:alice','ugs:bob','room_1',future);
    assert.equal((await lookup('ugs:alice','BBBBBBBB','room_1')).rows[0].key,'ugs:bob');
    for(const args of [['ugs:bob','AAAAAAAA','room_1'],['ugs:alice','ZZZZZZZZ','room_1'],['ugs:alice','BBBBBBBB','other'],['ugs:alice',"' OR true --",'room_1']])assert.equal((await lookup(...args)).rows[0].key,null);
    await assert.rejects(grant('ugs:alice','ugs:bob','room_1',new Date(Date.now()+2*86400000).toISOString()),/invalid_server_grant/);
    await query("select eronya_identity.revoke_context('room_1')");assert.equal((await lookup('ugs:alice','BBBBBBBB','room_1')).rows[0].key,null);
    await grant('ugs:alice','ugs:bob','room_2',future);
    await db.exec("reset role; update eronya_identity.context_grants set expires_at=now()-interval '1 second' where context_id='room_2'; set role service_role;");
    assert.equal((await lookup('ugs:alice','BBBBBBBB','room_2')).rows[0].key,null);
    await query('select eronya_identity.purge_expired_grants()');
    await db.exec('reset role');
    assert.equal((await query('select count(*)::int as n from eronya_identity.context_grants')).rows[0].n,0);
    assert.equal((await query('select count(*)::int as n from eronya_identity.public_ids')).rows[0].n,2);
    await assert.rejects(query("update eronya_identity.public_ids set public_id='CCCCCCCC' where internal_key='ugs:alice'"),/immutable_public_id/);
    await assert.rejects(query("delete from eronya_identity.public_ids where internal_key='ugs:alice'"),/immutable_public_id/);
    // Defense if a future administrator mistakenly grants schema/table access:
    // no permissive policies means RLS still hides mappings from ordinary roles.
    await db.exec('grant usage on schema eronya_identity to anon; grant select,insert,update,delete on eronya_identity.public_ids to anon; set role anon;');
    assert.equal((await query('select count(*)::int as n from eronya_identity.public_ids')).rows[0].n,0);
    await assert.rejects(query("insert into eronya_identity.public_ids(internal_key,public_id) values('ugs:injected','CCCCCCCC')"),/row-level security/);denied++;
    assert.equal((await query("delete from eronya_identity.public_ids returning internal_key")).rows.length,0);
    await db.exec('reset role; revoke all on schema eronya_identity from anon; revoke all on eronya_identity.public_ids from anon;');
    console.log('permission-evidence',JSON.stringify({engine:'PGlite 0.5.15',deniedOperations:denied,rlsTables:2,hosted:false}));
  }finally{await db.close();}
});
