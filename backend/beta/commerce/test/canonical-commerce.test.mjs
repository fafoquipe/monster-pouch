// Synthetic UGS principal and Google responses. Real SQLite; zero network,
// provider credentials, Android Billing or production rewarded-ad impressions.
import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync} from 'node:fs';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {MatchSQLiteStore} from '../../rooms/persistent-match-sqlite.mjs';
import {CanonicalProfiles,legacyProposalHash} from '../../online-hosting/canonical-profile.mjs';
import {CharacterSkinCommerce} from '../../online-hosting/character-skin-commerce.mjs';
import {canonicalCatalogue} from '../../online-hosting/canonical-catalogue.mjs';
import {createCanonicalCommerceModule} from '../canonical-module.mjs';
import {accountBinding,sha256,PACKAGE_NAME} from '../common.mjs';
import {CANONICAL_AUTHORITY,CANONICAL_COMMERCE as ns} from '../canonical-wallet.mjs';
import {UGS_ISSUER} from '../cloudflare/ugs-auth.mjs';
import {createCanonicalCommerceHost,takeSourceBudget,rejectCanonicalCommercePublicIngress} from '../canonical-host.mjs';
import edge from '../cloudflare/worker.mjs';

const product='moe.saturn.40',products=new Map([['moe.saturn.40',40],['moe.saturn.110',110],['moe.saturn.240',240],['moe.saturn.520',520]]);
const principal=(subject='synthetic-A')=>({verified:true,commerceLinked:true,issuer:UGS_ISSUER,subject});
const receipt=(purchaseToken='synthetic-token-1')=>({packageName:PACKAGE_NAME,productId:product,purchaseToken});
const mapRequest=(requestId='synthetic_map_request_01',offerId='map.lounge')=>({requestId,offerId});
const rejects=(fn,code)=>assert.rejects(fn,e=>e.code===code);
function fixture(t,{balance=0,durable=false,options={}}={}){
  const dir=mkdtempSync(join(tmpdir(),'moe-canonical-commerce-')),file=durable?join(dir,'canonical.sqlite'):':memory:';
  let store,profiles,module,now=1700000000000,active=principal(),getFailure=false,consumeFailure=false,lostConsume=false,consumes=0,lookups=0;
  const snapshots=new Map();
  function snapshot(p=active,pid=product){return {obfuscatedExternalAccountId:accountBinding(p),purchaseStateContext:{purchaseState:'PURCHASED'},
    productLineItem:[{productId:pid,productOfferDetails:{quantity:1,refundableQuantity:1,consumptionState:'CONSUMPTION_STATE_YET_TO_BE_CONSUMED'}}]};}
  const play={async get(token){lookups++;if(getFailure)throw Error('synthetic-unavailable');return structuredClone(snapshots.get(token)??snapshot());},
    async consume(pid,token){
      const row=module.ledger.get(sha256(token));assert.ok(row);assert.ok(store.has('migration',ns+'credit:'+row.id));
      assert.equal(store.rows("SELECT name FROM sqlite_master WHERE name='wallets'").length,0,'no second wallet table');
      consumes++;if(consumeFailure)throw Error('synthetic-consume-failure');
      const s=snapshots.get(token)??snapshot();s.productLineItem[0].productOfferDetails.consumptionState='CONSUMPTION_STATE_CONSUMED';snapshots.set(token,s);
      if(lostConsume)throw Error('synthetic-lost-response');
    }};
  function start(){store=new MatchSQLiteStore(file,{now:()=>now});profiles=new CanonicalProfiles(store,{now:()=>now});
    module=createCanonicalCommerceModule(store,{profiles,encryptionKey:Buffer.alloc(32,7),products,play,now:()=>now,authenticate:async()=>active,
      enabled:true,authoritativeSpendingReady:true,sourceLedgerReviewed:true,requireTestPurchases:false,...options});}
  start();
  function enroll(p=active,amount=balance){const cp={id:'ugs:'+p.subject,expiresAt:now+3600000};profiles.enroll(cp,{requestId:'synthetic_enroll_01',catalogueSha256:canonicalCatalogue.catalogueSha256,starterId:'cael'});
    if(amount)store.atomic(()=>{const a=profiles.account(cp.id);a.earnedSaturnkens=amount;a.revision++;store.set('accounts',cp.id,a);});return cp;}
  enroll();t.after(()=>{store.close();rmSync(dir,{recursive:true,force:true});});
  return {get store(){return store;},get profiles(){return profiles;},get module(){return module;},get service(){return module.service;},get ledger(){return module.ledger;},
    get p(){return active;},snapshot,snapshots,enroll,as:p=>active=p,account:()=>accountBinding(active),profile:()=>profiles.read({id:'ugs:'+active.subject,expiresAt:now+3600000},{}),
    advance:ms=>now+=ms,consumes:()=>consumes,lookups:()=>lookups,getFails:v=>getFailure=v,consumeFails:v=>consumeFailure=v,consumeLost:v=>lostConsume=v,
    restart(){store.close();start();},
    async request(path='wallet',body=null,extra={}){return module.handle(new Request('https://synthetic.invalid/v1/commerce/'+path,{method:body===null?'GET':'POST',headers:{authorization:'Bearer synthetic-not-a-real-UGS-token','content-type':'application/json',...extra},...(body===null?{}:{body:JSON.stringify(body)})}));}
  };
}

test('Google credit is the exact canonical wallet observed by profiles, maps and skins',async t=>{
  const f=fixture(t,{balance:60});const selected=structuredClone(f.profile().selectedLoadout);
  const paid=await f.service.verify(f.p,receipt());assert.equal(paid.authority,CANONICAL_AUTHORITY);assert.equal(paid.paidSaturnkens,100);assert.equal(paid.earnedSaturnkens,100);
  assert.equal(f.profile().earnedSaturnkens,100);assert.equal(f.service.wallet(f.p).paidSaturnkens,100);
  const map=f.service.spend(f.p,mapRequest());assert.equal(map.debitedSaturnkens,20);assert.equal(map.paidSaturnkens,80);
  const skins=new CharacterSkinCommerce(f.store,{profiles:f.profiles});const skin=skins.purchase({id:'ugs:'+f.p.subject,expiresAt:1800000000000},{requestId:'synthetic_skin_request_01',entitlementId:'skin:brol-decorated',currency:'Saturnkens'});
  assert.equal(skin.earnedSaturnkens,40);assert.equal(f.service.wallet(f.p).paidSaturnkens,40);assert.equal(f.profile().earnedSaturnkens,40);
  assert.deepEqual(f.profile().selectedLoadout,selected,'purchase never equips');assert.equal(f.consumes(),1);
  assert.equal(f.store.rows("SELECT name FROM sqlite_master WHERE name IN ('wallets','purchases')").length,0);
});
test('same receipt and simultaneous retry never mint twice',async t=>{
  const f=fixture(t);const results=await Promise.all([f.service.verify(f.p,receipt()),f.service.verify(f.p,receipt())]);
  assert.equal(results.reduce((n,r)=>n+r.creditedSaturnkens,0),40);assert.equal(f.profile().earnedSaturnkens,40);assert.equal(f.consumes(),1);
  const replay=await f.service.verify(f.p,receipt());assert.equal(replay.creditedSaturnkens,0);assert.equal(replay.fulfillment,'CONSUMED');
});
test('lost verify response and process restart recover exact credit and map receipt',async t=>{
  const f=fixture(t,{durable:true});await f.service.verify(f.p,receipt());const original=f.service.spend(f.p,mapRequest());
  const revision=f.profile().revision;f.restart();assert.equal((await f.service.verify(f.p,receipt())).creditedSaturnkens,0);
  const repeated=f.service.spend(f.p,mapRequest());assert.equal(repeated.status,'ALREADY_APPLIED');assert.equal(repeated.debitedSaturnkens,original.debitedSaturnkens);
  assert.equal(f.profile().revision,revision);assert.equal(f.profile().earnedSaturnkens,20);
});
test('pending and canceled official state never grant, consume, or create credit rows',async t=>{
  const f=fixture(t);
  for(const state of ['PENDING','CANCELLED']){const s=f.snapshot();s.purchaseStateContext.purchaseState=state;f.snapshots.set(state,s);
    const result=await f.service.verify(f.p,receipt(state));assert.equal(result.creditedSaturnkens,0);assert.equal(f.ledger.get(sha256(state)),null);}
  assert.equal(f.profile().earnedSaturnkens,0);assert.equal(f.consumes(),0);
});
test('client amount/account/price and wrong package cannot grant',async t=>{
  const f=fixture(t);
  for(const body of [{...receipt(),amount:99999},{...receipt(),account:'victim'},{...receipt(),packageName:'monsters_of_eronya.moe.devbuild'}])await rejects(()=>f.service.verify(f.p,body),'invalid_receipt');
  assert.equal(f.lookups(),0);assert.equal(f.profile().earnedSaturnkens,0);
});
test('Google binding mismatch and another UGS account cannot claim receipt',async t=>{
  const f=fixture(t),b=principal('synthetic-B');f.snapshots.set('wrong',f.snapshot(b));await rejects(()=>f.service.verify(f.p,receipt('wrong')),'receipt_conflict');
  await f.service.verify(f.p,receipt());f.enroll(b,0);f.as(b);await rejects(()=>f.service.verify(f.p,receipt()),'receipt_conflict');assert.equal(f.profile().earnedSaturnkens,0);
});
test('unlinked/foreign issuer/missing canonical account cannot bootstrap a purchase wallet',async t=>{
  const f=fixture(t);
  for(const p of [{...f.p,commerceLinked:false},{...f.p,issuer:'https://attacker.invalid'}])await rejects(()=>f.service.verify(p,receipt()),'linked_account_required');
  const p=principal('no-profile');await assert.rejects(()=>f.service.verify(p,receipt()));assert.equal(f.store.has('accounts','ugs:no-profile'),false);assert.equal(f.lookups(),0);
});
test('all activation gates default closed and require old-ledger review',async t=>{
  for(const options of [{enabled:false},{authoritativeSpendingReady:false},{sourceLedgerReviewed:false},{requireTestPurchases:true}]){
    const f=fixture(t,{options});if(options.requireTestPurchases)assert.equal(f.service.wallet(f.p).purchasesEnabled,false);
    else assert.equal(f.service.wallet(f.p).purchasesEnabled,false);
    await rejects(()=>f.service.verify(f.p,receipt()),'purchases_disabled');assert.equal(f.profile().earnedSaturnkens,0);
  }
});
test('sandbox-only cannot grant from an official real-money snapshot even for allowlisted account',async t=>{
  const p=principal(),f=fixture(t,{options:{requireTestPurchases:true,allowTestPurchases:true,testAccountBindings:[accountBinding(p)]}});
  await rejects(()=>f.service.verify(p,receipt()),'test_purchase_required');assert.equal(f.profile().earnedSaturnkens,0);
});
test('consume failure retries from durable lease without a second credit',async t=>{
  const f=fixture(t,{durable:true});f.consumeFails(true);const result=await f.service.verify(f.p,receipt());assert.equal(result.fulfillment,'RETRY_PENDING');assert.equal(f.profile().earnedSaturnkens,40);
  f.restart();f.consumeFails(false);f.advance(31000);await f.service.retryFulfillment();assert.equal(f.ledger.get(sha256(receipt().purchaseToken)).consumed,1);assert.equal(f.profile().earnedSaturnkens,40);
});
test('lost consume response is resolved by Google state without double consume',async t=>{
  const f=fixture(t);f.consumeLost(true);assert.equal((await f.service.verify(f.p,receipt())).fulfillment,'RETRY_PENDING');f.advance(31000);await f.service.retryFulfillment();assert.equal(f.consumes(),1);assert.equal(f.ledger.get(sha256(receipt().purchaseToken)).consumed,1);
});
test('consumed receipt without this global ledger is rejected rather than credited',async t=>{
  const f=fixture(t),s=f.snapshot();s.productLineItem[0].productOfferDetails.consumptionState='CONSUMPTION_STATE_CONSUMED';f.snapshots.set('orphan',s);
  await rejects(()=>f.service.verify(f.p,receipt('orphan')),'already_consumed_without_ledger');assert.equal(f.profile().earnedSaturnkens,0);
});
test('map replay, alternate request and conflict preserve original debit',async t=>{
  const f=fixture(t,{balance:40});f.service.wallet(f.p);const r=f.service.spend(f.p,mapRequest());assert.equal(r.debitedSaturnkens,20);
  assert.equal(f.service.spend(f.p,mapRequest()).status,'ALREADY_APPLIED');assert.equal(f.service.spend(f.p,mapRequest('synthetic_map_request_02')).status,'ALREADY_OWNED');
  assert.throws(()=>f.service.spend(f.p,mapRequest('synthetic_map_request_01','map.casino-night')),e=>e.code==='spend_conflict');assert.equal(f.profile().earnedSaturnkens,20);
});
test('map delivery failure rolls back debit, entitlement, receipt and revision together',t=>{
  const f=fixture(t,{balance:40});f.service.wallet(f.p);const before=f.profile(),old=f.store.set.bind(f.store);
  f.store.set=(table,id,value)=>{if(id.includes('entitlement:'))throw Error('synthetic-disk-failure');return old(table,id,value);};
  assert.throws(()=>f.service.spend(f.p,mapRequest()));f.store.set=old;assert.deepEqual(f.profile(),before);assert.equal(f.service.inventory(f.p).entitlements.length,0);
  assert.equal(f.service.spend(f.p,mapRequest()).status,'COMMITTED');
});
test('credit persistence failure rolls back amount and token, before consumption',async t=>{
  const f=fixture(t),before=f.profile(),old=f.store.set.bind(f.store);
  f.store.set=(table,id,value)=>{if(table==='accounts'&&value.earnedSaturnkens===40)throw Error('synthetic-disk-failure');return old(table,id,value);};
  await assert.rejects(()=>f.service.verify(f.p,receipt()));f.store.set=old;assert.deepEqual(f.profile(),before);assert.equal(f.ledger.get(sha256(receipt().purchaseToken)),null);assert.equal(f.consumes(),0);
});
test('official refund is idempotent, creates debt after spending and blocks map/skin debit',async t=>{
  const f=fixture(t,{balance:10});await f.service.verify(f.p,receipt());f.service.spend(f.p,mapRequest());const s=f.snapshots.get(receipt().purchaseToken);s.productLineItem[0].productOfferDetails.refundableQuantity=0;
  await f.service.reconcilePurchase(sha256(receipt().purchaseToken));await f.service.reconcilePurchase(sha256(receipt().purchaseToken));
  assert.equal(f.profile().earnedSaturnkens,0);assert.equal(f.ledger.debt(f.account()),10);assert.equal(f.service.inventory(f.p).entitlements[0].active,false);
  assert.throws(()=>f.service.spend(f.p,mapRequest('synthetic_map_request_02','map.casino-night')),e=>e.code==='wallet_debt');
  const skins=new CharacterSkinCommerce(f.store,{profiles:f.profiles});assert.throws(()=>skins.purchase({id:'ugs:'+f.p.subject,expiresAt:1800000000000},{requestId:'synthetic_skin_request_02',entitlementId:'skin:brol-decorated',currency:'Saturnkens'}),e=>e.code==='wallet_debt');
  await f.service.verify(f.p,receipt('second-token'));assert.equal(f.ledger.debt(f.account()),0);assert.equal(f.profile().earnedSaturnkens,30);assert.equal(f.service.inventory(f.p).entitlements[0].active,true);
});
test('overflow and corrupt debt fail closed without consuming',async t=>{
  const f=fixture(t,{balance:Number.MAX_SAFE_INTEGER});await rejects(()=>f.service.verify(f.p,receipt()),'ledger_overflow');assert.equal(f.consumes(),0);
  f.store.atomic(()=>f.store.set('quota',ns+'debt:ugs:'+f.p.subject,null));assert.throws(()=>f.service.wallet(f.p),e=>e.code==='canonical_commerce_corrupt');
});
test('HTTP uses authenticated principal, exact body, no-store and canonical balance alias',async t=>{
  const f=fixture(t);let r=await f.request();assert.equal(r.status,200);assert.equal(r.headers.get('cache-control'),'no-store');assert.equal((await r.json()).authority,CANONICAL_AUTHORITY);
  r=await f.request('google-play/verify',receipt());assert.equal(r.status,200);assert.equal((await r.json()).earnedSaturnkens,40);
  r=await f.request('spend',{...mapRequest(),price:1});assert.equal(r.status,400);assert.equal(f.profile().earnedSaturnkens,40);
  r=await f.request('google-play/verify',receipt(),{authorization:''});assert.equal(r.status,401);
});
test('durable background sweep retries and reconciles after app disappears',async t=>{
  const f=fixture(t,{durable:true});f.consumeFails(true);await f.service.verify(f.p,receipt());f.restart();f.consumeFails(false);f.advance(31000);
  assert.equal((await f.module.jobs.tick()).status,'OK');assert.equal(f.ledger.get(sha256(receipt().purchaseToken)).consumed,1);
  assert.equal((await f.module.jobs.tick()).status,'SKIPPED');
  const s=f.snapshots.get(receipt().purchaseToken);s.productLineItem[0].productOfferDetails.refundableQuantity=0;f.advance(900001);await f.module.jobs.tick();assert.equal(f.profile().earnedSaturnkens,0);
});
test('upstream outage and invalid quantity leave balance unchanged',async t=>{
  const f=fixture(t);f.getFails(true);await assert.rejects(()=>f.service.verify(f.p,receipt()));f.getFails(false);const s=f.snapshot();s.productLineItem[0].productOfferDetails.quantity=2;f.snapshots.set('quantity',s);
  await rejects(()=>f.service.verify(f.p,receipt('quantity')),'unsupported_purchase_offer');assert.equal(f.profile().earnedSaturnkens,0);assert.equal(f.consumes(),0);
});
test('missing mutable receipt cannot recreate a credit already present in immutable ledger',async t=>{
  const f=fixture(t);await f.service.verify(f.p,receipt());const id=sha256(receipt().purchaseToken),before=f.profile();
  f.store.atomic(()=>f.store.delete('quota',ns+'purchase:'+id));await rejects(()=>f.service.verify(f.p,receipt()),'canonical_commerce_corrupt');assert.deepEqual(f.profile(),before);assert.equal(f.consumes(),1);
});
test('persisted null purchase or job budget is corruption, never an empty row',async t=>{
  const f=fixture(t);f.store.atomic(()=>f.store.set('quota',ns+'purchase:'+sha256(receipt().purchaseToken),null));await rejects(()=>f.service.verify(f.p,receipt()),'canonical_commerce_corrupt');
  f.store.atomic(()=>f.store.set('quota',ns+'budget:requests',null));assert.throws(()=>f.module.jobs.takeBudget('requests',500),e=>e.code==='canonical_commerce_corrupt');
  f.store.atomic(()=>f.store.set('quota',ns+'job',null));await rejects(()=>f.module.jobs.tick(),'canonical_commerce_corrupt');assert.equal(f.profile().earnedSaturnkens,0);
});
test('encrypted token authentication failure never calls consume or changes canonical balance',async t=>{
  const f=fixture(t);f.consumeFails(true);await f.service.verify(f.p,receipt());const id=sha256(receipt().purchaseToken),row=f.ledger.get(id);
  f.store.atomic(()=>f.store.set('quota',ns+'purchase:'+id,{...row,token_box:Buffer.alloc(60).toString('base64')}));f.consumeFails(false);f.advance(31000);
  await f.service.retryFulfillment();assert.equal(f.ledger.get(id).consumed,0);assert.equal(f.consumes(),1);assert.equal(f.profile().earnedSaturnkens,40);
});
test('durable source budget rejects spoofed/missing source, caps per minute and prunes only its namespace',t=>{
  const f=fixture(t),source='a'.repeat(64),now=1700000000000;
  assert.equal(takeSourceBudget(f.store,null,now),false);assert.equal(takeSourceBudget(f.store,'forged',now),false);
  for(let i=0;i<120;i++)assert.equal(takeSourceBudget(f.store,source,now),true);
  assert.equal(takeSourceBudget(f.store,source,now),false);
  f.store.atomic(()=>f.store.set('quota','unrelated-state',{preserve:true}));
  assert.equal(takeSourceBudget(f.store,source,now+120000),true);assert.deepEqual(f.store.get('quota','unrelated-state'),{preserve:true});
  assert.equal(f.store.rows('SELECT id FROM pm_quota WHERE id>=? AND id<?',ns+'abuse:',ns+'abuse:\uffff').length,1);
});
test('public edge has no paid-wallet fallback and routes only to the exact canonical DO name',async()=>{
  let oldCalls=0,newCalls=0,forwarded;
  const env={HOST_READY:'true',COMMERCE:{idFromName(){oldCalls++;throw Error('must never reach old wallet');}},CANONICAL_ROOMS:{idFromName(name){assert.equal(name,'beta-fixed-v1');return 'synthetic-id';},get(id){assert.equal(id,'synthetic-id');return {async fetch(request){newCalls++;forwarded=request;return Response.json({synthetic:true});}};}}};
  const request=()=>new Request('https://synthetic.invalid/v1/commerce/wallet',{headers:{authorization:'Bearer synthetic','cf-connecting-ip':'127.0.0.1','X-Moe-Edge-Source':'forged'}});
  assert.equal((await edge.fetch(request(),env)).status,503);assert.equal(oldCalls,0);assert.equal(newCalls,0);
  env.CANONICAL_COMMERCE_MODE=CANONICAL_AUTHORITY;assert.equal((await edge.fetch(request(),env)).status,200);assert.equal(oldCalls,0);assert.equal(newCalls,1);
  assert.equal(forwarded.headers.get('X-Moe-Edge-Source'),sha256('commerce-abuse-v1\0'+'127.0.0.1'));
});
test('canonical host stays closed without mode or credentials and performs no outgoing request',async t=>{
  const f=fixture(t);let outgoing=0;
  for(const env of [{},{HOST_READY:'true',CANONICAL_COMMERCE_MODE:CANONICAL_AUTHORITY}]){
    const host=createCanonicalCommerceHost(f.store,{async sync(){}},env,{fetchImpl:async()=>{outgoing++;throw Error('network forbidden');}});
    assert.equal(await host(new Request('https://synthetic.invalid/other')),null);
    const r=await host(new Request('https://synthetic.invalid/v1/commerce/wallet',{headers:{'X-Moe-Edge-Source':'a'.repeat(64)}}));assert.equal(r.status,503);
  }
  assert.equal(outgoing,0);
});
test('public rooms ingress guard rejects private tick and commerce bypass, leaves match routing alone',()=>{
  for(const p of ['/v1/commerce/wallet','/v1/commerce/google-play/verify','/_canonical-commerce/tick','/_canonical-commerce/future'])
    assert.equal(rejectCanonicalCommercePublicIngress(new Request('https://synthetic.invalid'+p)).status,404);
  assert.equal(rejectCanonicalCommercePublicIngress(new Request('https://synthetic.invalid/v2/match/progress')),null);
});
test('commerce mutates only current legacy account balance/revision, never original recognition or a second wallet',async t=>{
  const f=fixture(t),p=principal('synthetic-legacy'),userId='ugs:'+p.subject;
  const proposal={schema:1,source:'owner-approved-legacy',userId,profileId:'synthetic-legacy-profile',sourceRevision:19,archiveSha256:'e'.repeat(64),archiveBytes:2500,catalogueSha256:canonicalCatalogue.catalogueSha256,
    baseline:{trophies:600,highestTrophies:900,earthkens:137,sunkens:249,earnedSaturnkens:30,revision:19,
      inventory:{characterIds:['arboreo','cael','guarda-veterano'],abilityAccess:{unrestricted:false,entries:[]}},
      progress:{level:4,experience:55,unlocks:['old-unlock'],completedMatches:['old-match']}}};
  await f.profiles.importApprovedLegacy(proposal,{id:'synthetic-exact-approval',policy:'eronya-legacy-recognition-v1',proposalSha256:await legacyProposalHash(proposal)});
  const original=JSON.stringify(f.store.get('migration',userId));f.as(p);await f.service.verify(p,receipt());f.service.spend(p,mapRequest());
  assert.equal(f.profile().earnedSaturnkens,50);assert.equal(f.profile().revision,21);assert.equal(JSON.stringify(f.store.get('migration',userId)),original);
  for(const field of ['trophies','highestTrophies','earthkens','sunkens','inventory','progress'])assert.deepEqual(f.profile()[field],proposal.baseline[field]);
  assert.equal(f.store.rows("SELECT name FROM sqlite_master WHERE name='wallets'").length,0);
});
