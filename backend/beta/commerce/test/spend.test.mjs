import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { DatabaseSync } from 'node:sqlite';
import { Worker } from 'node:worker_threads';
import { CommerceLedger } from '../ledger.mjs';
import { CommerceService } from '../service.mjs';
import { createCommerceHandler } from '../http.mjs';
import { accountBinding } from '../common.mjs';

const principal={verified:true,commerceLinked:true,issuer:'test-verified-provider',subject:'one'};
const other={...principal,subject:'two'}, account=accountBinding(principal);
const key=Buffer.alloc(32,9);
const request=(id='request-0000000001',offerId='map.lounge')=>({requestId:id,offerId});
function fixture(t) {
  const dir=mkdtempSync(join(tmpdir(),'moe-spend-')), path=join(dir,'ledger.sqlite');
  const ledger=new CommerceLedger({path,encryptionKey:key});
  t.after(()=>{try{ledger.close();}catch{} rmSync(dir,{recursive:true,force:true});});
  const service=new CommerceService({ledger,products:new Map([['moe.saturn.40',40]]),
    play:{get:async()=>{throw Error('not called');},consume:async()=>{}},enabled:true,authoritativeSpendingReady:true});
  const credit=(id='credit1',amount=40)=>ledger.credit({id,account,product:'moe.saturn.40',amount,token:'test-not-secret',now:100});
  return {dir,path,ledger,service,credit};
}
const fault=(fn,code)=>assert.throws(fn,e=>e.code===code);

test('spend atomically debits and delivers server-priced entitlement, replay never debits again',t=>{
  const f=fixture(t);f.credit();
  const first=f.service.spend(principal,request());
  assert.equal(first.status,'COMMITTED');assert.equal(first.paidSaturnkens,20);
  assert.deepEqual(first.entitlements,[{id:'map:lounge',active:true}]);
  assert.equal(f.service.spend(principal,request()).status,'ALREADY_APPLIED');
  assert.equal(f.service.spend(principal,request('request-0000000002')).status,'ALREADY_OWNED');
  assert.equal(f.ledger.balance(account),20);
  assert.equal(f.ledger.db.prepare('SELECT COUNT(*) AS n FROM entitlements').get().n,1);
  fault(()=>f.service.spend(principal,request(undefined,'map.casino-night')),'spend_conflict');
});
test('missing/unverified/unlinked identity cannot see inventory or mutate; wallet gate remains false',t=>{
  const f=fixture(t);f.credit();
  for(const p of [{...principal,commerceLinked:false},{...principal,commerceLinked:undefined}]){
    assert.equal(f.service.wallet(p).purchasesEnabled,false);
    fault(()=>f.service.inventory(p),'linked_account_required');
    fault(()=>f.service.spend(p,request()),'linked_account_required');
  }
  fault(()=>f.service.spend({...principal,verified:false},request()),'unauthorized');
  fault(()=>f.service.spend(other,request()),'insufficient_funds');
  assert.deepEqual(f.service.inventory(other).entitlements,[]);
});
test('strict spend input rejects local balance, arbitrary grants, price, quantity and unknown offers',t=>{
  const f=fixture(t);f.credit();
  for(const body of [{...request(),price:1},{...request(),paidSaturnkens:5000},{...request(),userId:'one'},
    {...request(),quantity:2},request('short'),request(undefined,'resource.sun'),null,[]])
    fault(()=>f.service.spend(principal,body),'invalid_spend');
  assert.equal(f.ledger.balance(account),40);
});
test('insufficient funds and failed delivery roll back both debit and receipt; safe retry',t=>{
  const f=fixture(t);
  fault(()=>f.service.spend(principal,request()),'insufficient_funds');f.credit();
  f.ledger.db.exec("CREATE TRIGGER fail_grant BEFORE INSERT ON entitlements BEGIN SELECT RAISE(ABORT,'test-failure'); END;");
  assert.throws(()=>f.service.spend(principal,request()));
  assert.equal(f.ledger.balance(account),40);
  assert.equal(f.ledger.db.prepare('SELECT COUNT(*) AS n FROM spend_orders').get().n,0);
  f.ledger.db.exec('DROP TRIGGER fail_grant');
  assert.equal(f.service.spend(principal,request()).paidSaturnkens,20);
});
test('refund after spend creates debt, disables paid entitlements and freezes spending; credit repays debt',t=>{
  const f=fixture(t);f.credit();f.service.spend(principal,request());f.ledger.refund('credit1',200);
  assert.deepEqual(f.service.inventory(principal),{paidSaturnkens:0,debtSaturnkens:20,spendingLocked:true,
    entitlements:[{id:'map:lounge',active:false}]});
  f.ledger.refund('credit1',201);assert.equal(f.ledger.debt(account),20);
  fault(()=>f.service.spend(principal,request('request-0000000003','map.casino-night')),'wallet_debt');
  const replay=f.service.spend(principal,request());assert.equal(replay.spendingLocked,true);
  f.credit('credit2',40);assert.equal(f.ledger.balance(account),20);assert.equal(f.ledger.debt(account),0);
  assert.equal(f.service.inventory(principal).entitlements[0].active,true);
  f.service.spend(principal,request('request-0000000003','map.casino-night'));
  f.ledger.refund('credit2',300);assert.equal(f.ledger.debt(account),40);
});
test('closed/reopened SQLite preserves receipt, inventory and debt after lost response',t=>{
  const f=fixture(t);f.credit();f.service.spend(principal,request());f.ledger.close();
  const restored=new CommerceLedger({path:f.path,encryptionKey:key});
  try{
    assert.equal(restored.spend({account,...request(),price:20,entitlement:'map:lounge',now:200}).status,'ALREADY_APPLIED');
    assert.equal(restored.balance(account),20);restored.refund('credit1',300);
    assert.equal(restored.inventory(account).spendingLocked,true);
  }finally{restored.close();}
});
test('additive migration retains existing credits and nonnegative wallet schema',t=>{
  const f=fixture(t),path=join(f.dir,'legacy.sqlite'),db=new DatabaseSync(path);
  db.exec('CREATE TABLE wallets(account TEXT PRIMARY KEY,balance INTEGER NOT NULL CHECK(balance>=0)) STRICT;');
  db.prepare('INSERT INTO wallets VALUES(?,?)').run(account,40);db.close();
  const ledger=new CommerceLedger({path,encryptionKey:key});
  try{assert.equal(ledger.balance(account),40);assert.equal(ledger.debt(account),0);
    ledger.spend({account,...request(),price:20,entitlement:'map:lounge',now:100});
    assert.equal(ledger.balance(account),20);
  }finally{ledger.close();}
});
test('HTTP inventory/spend authenticate, reject query and method, never accept client authority',async t=>{
  const f=fixture(t);f.credit();
  const handle=createCommerceHandler({service:f.service,authenticate:async()=>principal});
  const call=(path,body,headers={})=>handle(new Request('https://test.invalid/v1/commerce/'+path,{
    method:body===undefined?'GET':'POST',headers:{Authorization:'Bearer test-token','Content-Type':'application/json',...headers},
    body:body===undefined?undefined:JSON.stringify(body)}));
  assert.equal((await call('inventory')).status,200);
  const spent=await call('spend',request());assert.equal(spent.status,200);
  assert.equal((await spent.json()).paidSaturnkens,20);
  assert.equal((await call('spend',{...request(),amount:1})).status,400);
  assert.equal((await call('spend')).status,405);
  assert.equal((await call('inventory?account=two')).status,405);
  assert.equal((await call('inventory',undefined,{Authorization:''})).status,401);
});
test('independent SQLite writers competing for final balance serialize debit and delivery',async t=>{
  const f=fixture(t);f.credit('credit1',20);
  const barrier=new SharedArrayBuffer(4);
  const run=(id,offerId)=>new Promise((resolve,reject)=>{
    const worker=new Worker(new URL('./spend-worker.mjs',import.meta.url),{workerData:{path:f.path,account,barrier,requestId:id,offerId}});
    worker.on('error',reject);worker.on('message',value=>{if(value==='ready'){
      if(Atomics.add(new Int32Array(barrier),0,1)===1)Atomics.notify(new Int32Array(barrier),0);
    }else resolve(value);});
  });
  const values=await Promise.all([run('request-0000000001','map.lounge'),run('request-0000000002','map.casino-night')]);
  assert.equal(values.filter(v=>v.status==='COMMITTED').length,1);
  assert.equal(values.filter(v=>v.error==='insufficient_funds').length,1);
  assert.equal(f.ledger.balance(account),0);assert.equal(f.service.inventory(principal).entitlements.length,1);
});
