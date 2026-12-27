// R1–R5 acceptance, SQLite and synthetic principals/provider only. Serial runner.
import test from 'node:test';
import assert from 'node:assert/strict';
import {mkdtempSync,rmSync,readFileSync,mkdirSync} from 'node:fs';
import {fileURLToPath} from 'node:url';
import {join} from 'node:path';
import {MatchSQLiteStore} from '../../rooms/persistent-match-sqlite.mjs';
import {CanonicalProfiles} from '../../online-hosting/canonical-profile.mjs';
import {canonicalCatalogue} from '../../online-hosting/canonical-catalogue.mjs';
import {CharacterSkinCommerce,CHARACTER_SKIN_NAMESPACE as sk} from '../../online-hosting/character-skin-commerce.mjs';
import {createCanonicalCommerceModule} from '../canonical-module.mjs';
import {CANONICAL_MAP_REQUEST_POLICY as policy} from '../canonical-ledger.mjs';
import {CANONICAL_COMMERCE as ns} from '../canonical-wallet.mjs';
import {UGS_ISSUER} from '../cloudflare/ugs-auth.mjs';
import {accountBinding,sha256,PACKAGE_NAME} from '../common.mjs';
const p={verified:true,commerceLinked:true,issuer:UGS_ISSUER,subject:'security-synthetic-A'};
const pid='moe.saturn.40',body=token=>({packageName:PACKAGE_NAME,productId:pid,purchaseToken:token});
const map=(i=1,offerId='map.lounge')=>({requestId:'security_map_request_'+String(i).padStart(6,'0'),offerId});
const skin=(i=1)=>({requestId:'security_skin_request_'+String(i).padStart(6,'0'),entitlementId:'skin:brol-decorated',currency:'Saturnkens'});
const tmp=fileURLToPath(new URL('../../../../../.test-tmp/',import.meta.url));
mkdirSync(tmp,{recursive:true});
function fixture(t,balance=0){
 const dir=mkdtempSync(join(tmp,'acceptance-')),file=join(dir,'store.sqlite');
 let time=1700000000000,active=p,store,profiles,module;
 const cp={id:'ugs:'+p.subject,expiresAt:time+86400000};
 const snapshots=new Map(),failures=new Set(),consumeFailures=new Set(),lostConsumes=new Set(),reads=[],consumes=[];
 const snapshot=()=>({obfuscatedExternalAccountId:accountBinding(p),purchaseStateContext:{purchaseState:'PURCHASED'},
 productLineItem:[{productId:pid,productOfferDetails:{quantity:1,refundableQuantity:1,consumptionState:'CONSUMPTION_STATE_YET_TO_BE_CONSUMED'}}]});
 const play={async get(token){reads.push(token);if(failures.has(token))throw Object.assign(Error('synthetic-lookup-error'),{status:404});
  if(!snapshots.has(token))snapshots.set(token,snapshot());return structuredClone(snapshots.get(token));},
  async consume(product,token){consumes.push(token);if(consumeFailures.has(token))throw Error('synthetic-consume-error');
   if(!snapshots.has(token))snapshots.set(token,snapshot());
   snapshots.get(token).productLineItem[0].productOfferDetails.consumptionState='CONSUMPTION_STATE_CONSUMED';
   if(lostConsumes.has(token))throw Error('synthetic-lost-consume-response');}};
 function open(){store=new MatchSQLiteStore(file,{now:()=>time});profiles=new CanonicalProfiles(store,{now:()=>time});
  module=createCanonicalCommerceModule(store,{profiles,encryptionKey:Buffer.alloc(32,19),products:new Map([[pid,40]]),play,
   authenticate:async()=>active,now:()=>time,enabled:true,authoritativeSpendingReady:true,sourceLedgerReviewed:true,requireTestPurchases:false});}
 open();profiles.enroll(cp,{requestId:'security_enrollment_01',catalogueSha256:canonicalCatalogue.catalogueSha256,starterId:'cael'});
 if(balance)store.atomic(()=>{const a=profiles.account(cp.id);a.earnedSaturnkens=balance;a.revision++;store.set('accounts',cp.id,a);});
 module.service.wallet(p);
 t.after(()=>{store.close();rmSync(dir,{recursive:true,force:true});});
 return {get store(){return store;},get profiles(){return profiles;},get module(){return module;},cp,snapshots,failures,consumeFailures,lostConsumes,reads,consumes,
  active:v=>active=v,advance:n=>time+=n,now:()=>time,profile:()=>profiles.account(cp.id),snapshot,
  restart(){store.close();open();},
  seed(token){module.ledger.credit({id:sha256(token),account:accountBinding(p),product:pid,amount:40,token,now:time});},
  corrupt(table,key,value){store.atomic(()=>{store.exec(`UPDATE pm_${table} SET value=? WHERE id=?`,JSON.stringify(value),key);store.sizeCache=null;});},
  request:()=>module.handle(new Request('https://synthetic.invalid/v1/commerce/wallet',{headers:{authorization:'Bearer synthetic'}}))};
}
const throws=(fn,code)=>assert.throws(fn,e=>e.code===code);
const sortedTokens=prefix=>[0,1,2].map(i=>prefix+i).sort((a,b)=>sha256(a).localeCompare(sha256(b)));

test('R1 unlinked and unenrolled principals cannot take the last eligible slot',async t=>{
 const f=fixture(t),key=ns+'budget:requests';
 f.store.atomic(()=>f.store.set('quota',key,{day:Math.floor(f.now()/86400000),used:499}));
 for(const candidate of [{...p,subject:'no-link',commerceLinked:false},{...p,subject:'no-enrollment'}, {...p,issuer:'https://foreign.invalid'}]){
  f.active(candidate);const r=await f.request();assert.notEqual(r.status,200);assert.equal(f.store.get('quota',key).used,499);
  assert.equal(f.store.has('accounts','ugs:'+candidate.subject),candidate.subject===p.subject);
 }
 f.active(p);assert.equal((await f.request()).status,200);assert.equal(f.store.get('quota',key).used,500);
 assert.equal((await f.request()).status,503);
});
test('R1 rejection budget is durable, fixed-size, rate-limited and independent after restart',async t=>{
 const f=fixture(t);f.active({...p,subject:'no-link',commerceLinked:false});
 for(let i=0;i<120;i++){if(i===60)f.restart();assert.equal((await f.request()).status,403);}
 f.restart();let r=await f.request();assert.equal(r.status,429);assert.equal((await r.json()).error,'rate_limited');
 assert.equal(f.store.get('quota',ns+'budget:rejected').used,120);assert.equal(f.store.has('quota',ns+'budget:requests'),false);
 f.active(p);assert.equal((await f.request()).status,200);assert.equal(f.store.get('quota',ns+'budget:requests').used,1);
 assert.equal(f.store.rows('SELECT count(*) AS n FROM pm_quota WHERE id>=? AND id<?',ns+'budget:',ns+'budget:\uffff')[0].n,2);
});
test('R2 persistent 404 on first consumed receipt cannot starve later refund across restarts',async t=>{
 const f=fixture(t),tokens=sortedTokens('reconcile-');
 for(const token of tokens)await f.module.service.verify(p,body(token));
 f.failures.add(tokens[0]);f.snapshots.get(tokens[2]).productLineItem[0].productOfferDetails.refundableQuantity=0;
 f.reads.length=0;
 for(let i=0;i<5;i++){f.advance(900001);await f.module.jobs.tick();f.restart();}
 assert.ok(f.reads.includes(tokens[1]));assert.ok(f.reads.includes(tokens[2]));
 assert.equal(f.module.ledger.get(sha256(tokens[2])).reversed,1);assert.equal(f.module.ledger.get(sha256(tokens[0])).reversed,0);
 assert.equal(f.profile().earnedSaturnkens,80,'404 is retryable error, never an invented refund');
 assert.ok(f.module.ledger.get(sha256(tokens[0])).reconcile_attempts>=2);
 f.failures.clear();f.advance(21600001);
 for(let i=0;i<3;i++){await f.module.jobs.tick();f.advance(900001);}
 assert.equal(f.module.ledger.get(sha256(tokens[0])).reconcile_attempts,0,'failed receipt is revisited, not dropped');
});
test('R2 first two fulfillment failures cannot starve third, even after lease expiry and restart',async t=>{
 const f=fixture(t),tokens=sortedTokens('fulfill-');
 for(const token of tokens)f.seed(token);f.failures.add(tokens[0]);f.failures.add(tokens[1]);
 f.advance(900001);await f.module.jobs.tick();f.restart();f.advance(900001);await f.module.jobs.tick();
 assert.equal(f.module.ledger.get(sha256(tokens[2])).consumed,1);assert.deepEqual(f.consumes,[tokens[2]]);
 assert.equal(f.module.ledger.get(sha256(tokens[0])).consumed,0);assert.equal(f.profile().earnedSaturnkens,120);
});
test('R2 per-receipt fulfillment backoff survives restart and a lost consume response',async t=>{
 const f=fixture(t),token='backoff-lost-response',id=sha256(token);f.consumeFailures.add(token);
 await f.module.service.verify(p,body(token));let row=f.module.ledger.get(id);assert.equal(row.attempts,1);assert.equal(row.next_attempt,f.now()+30000);
 f.restart();f.advance(30001);await f.module.service.retryFulfillment();row=f.module.ledger.get(id);
 assert.equal(row.attempts,2);assert.equal(row.next_attempt,f.now()+60000);
 f.restart();f.advance(30001);const before=f.reads.length;await f.module.service.retryFulfillment();assert.equal(f.reads.length,before);
 f.consumeFailures.clear();f.lostConsumes.add(token);f.advance(30000);await f.module.service.retryFulfillment();
 const consumeCount=f.consumes.length;assert.equal(f.module.ledger.get(id).consumed,0);
 f.restart();f.advance(120001);await f.module.service.retryFulfillment();
 assert.equal(f.module.ledger.get(id).consumed,1);assert.equal(f.consumes.length,consumeCount);assert.equal(f.profile().earnedSaturnkens,40);
});
test('R2 reconciliation persists its retry claim and cursor before provider I/O',async t=>{
 const f=fixture(t),token='reconcile-claim-before-io',id=sha256(token);await f.module.service.verify(p,body(token));
 let observed=false;
 const original=f.module.service.reconcilePurchase.bind(f.module.service);
 f.module.service.reconcilePurchase=async value=>{
  const r=f.module.ledger.get(value);assert.equal(r.reconcile_attempts,1);assert.equal(r.reconcile_next_attempt,f.now()+30000);
  assert.equal(f.store.get('quota',ns+'job').cursor,value);observed=true;return original(value);
 };
 f.advance(900001);await f.module.jobs.tick();assert.equal(observed,true);
});
test('R2 lost job response after refund cannot double reverse and does not block other receipts',async t=>{
 const f=fixture(t),tokens=sortedTokens('lost-refund-');
 for(const token of tokens)await f.module.service.verify(p,body(token));
 for(const token of tokens)f.snapshots.get(token).productLineItem[0].productOfferDetails.refundableQuantity=0;
 const original=f.module.ledger.reconciled.bind(f.module.ledger);let lost=false;
 f.module.ledger.reconciled=(id,now)=>{if(!lost){lost=true;throw Error('synthetic-process-loss-after-refund-commit');}return original(id,now);};
 f.advance(900001);await f.module.jobs.tick(); // response intentionally discarded
 f.restart();f.advance(900001);await f.module.jobs.tick();
 assert.equal(f.profile().earnedSaturnkens,0);assert.equal(f.module.ledger.debt(accountBinding(p)),0);
 for(const token of tokens)assert.equal(f.module.ledger.get(sha256(token)).reversed,1);
 assert.equal(f.store.rows('SELECT count(*) AS n FROM pm_migration WHERE id>=? AND id<?',ns+'refund:',ns+'refund:\uffff')[0].n,3);
});
test('R2 newer credits cannot jump ahead of an older due retry',async t=>{
 const f=fixture(t);f.seed('old-due');f.failures.add('old-due');await f.module.service.retryFulfillment(1);
 f.advance(31000);f.seed('newer-credit');assert.equal(f.module.ledger.due(f.now(),1)[0].id,sha256('old-due'));
});
test('R2 direct canonical batch advances past errors and persists growing reconciliation backoff',async t=>{
 const f=fixture(t),tokens=sortedTokens('direct-batch-');
 for(const token of tokens)await f.module.service.verify(p,body(token));
 f.failures.add(tokens[0]);f.snapshots.get(tokens[1]).productLineItem[0].productOfferDetails.refundableQuantity=0;
 let result=await f.module.service.reconcilePurchases({limit:2});
 assert.equal(result.pending,true);assert.equal(result.visited,2);assert.equal(result.nextCursor,sha256(tokens[1]));
 assert.equal(f.module.ledger.get(sha256(tokens[1])).reversed,1);
 let deadline=f.module.ledger.get(sha256(tokens[0])).reconcile_next_attempt;assert.equal(deadline,f.now()+30000);
 f.restart();let count=f.reads.length;result=await f.module.service.reconcilePurchases({limit:1});
 assert.equal(result.visited,0);assert.equal(f.reads.length,count);
 f.advance(30001);await f.module.service.reconcilePurchases({limit:1});
 assert.equal(f.module.ledger.get(sha256(tokens[0])).reconcile_next_attempt,f.now()+60000);
 // A retry cursor continues to the third receipt even when this one's deadline is in the future.
 result=await f.module.service.reconcilePurchases({after:sha256(tokens[1]),limit:2});assert.equal(result.visited,1);
 assert.ok(f.reads.includes(tokens[2]));
});
test('R3 bounded already-owned history reserves the missing map, preserves replays and leaves IAP capacity',async t=>{
 const f=fixture(t,40);const first=f.module.service.spend(p,map());
 for(let i=2;i<policy.maxAlreadyOwnedRequests+2;i++)assert.equal(f.module.service.spend(p,map(i)).status,'ALREADY_OWNED');
 const before=f.store.usage().rows,revision=f.profile().revision;
 for(let i=100;i<104;i++)throws(()=>f.module.service.spend(p,map(i)),'map_request_limit');
 assert.equal(f.store.usage().rows,before);assert.equal(f.profile().earnedSaturnkens,20);assert.equal(f.profile().revision,revision);
 f.restart();assert.equal(f.module.service.spend(p,map()).status,'ALREADY_APPLIED','lost first response replays even at capacity');
 throws(()=>f.module.service.spend(p,map(1,'map.casino-night')),'spend_conflict');
 assert.equal(f.module.service.spend(p,map(200,'map.casino-night')).status,'COMMITTED');
 assert.equal(f.profile().earnedSaturnkens,0);throws(()=>f.module.service.spend(p,map(201)),'map_request_limit');
 const result=await f.module.service.verify(p,body('iap-after-map-limit'));assert.equal(result.creditedSaturnkens,40);assert.equal(f.consumes.length,1);
 assert.equal(f.module.service.spend(p,map()).debitedSaturnkens,first.debitedSaturnkens);
 assert.equal(f.store.rows('SELECT count(*) AS n FROM pm_migration WHERE id>=? AND id<?',ns+'spend:'+f.cp.id+':',ns+'spend:'+f.cp.id+':\uffff')[0].n,62);
});

for(const value of [null,false,0,'']){
 const label=JSON.stringify(value);
 test('R4 corrupt skin grant '+label+' fails closed without debit or automatic repair',t=>{
  const f=fixture(t,100),skins=new CharacterSkinCommerce(f.store,{profiles:f.profiles});skins.purchase(f.cp,skin());
  const key=sk+'entitlement:'+f.cp.id+':'+skin().entitlementId;f.corrupt('migration',key,value);
  const before=f.profile();throws(()=>skins.purchase(f.cp,skin(2)),'skin_ledger_corrupt');assert.deepEqual(f.profile(),before);
  assert.equal(f.store.get('migration',key),value);assert.equal(f.store.has('migration',sk+'request:'+f.cp.id+':'+skin(2).requestId),false);
  throws(()=>skins.read(f.cp,{}),'skin_ledger_corrupt');
 });
 test('R4 corrupt skin request '+label+' is not treated as a new request',t=>{
  const f=fixture(t,100),skins=new CharacterSkinCommerce(f.store,{profiles:f.profiles});skins.purchase(f.cp,skin());
  const key=sk+'request:'+f.cp.id+':'+skin().requestId;f.corrupt('migration',key,value);const before=f.profile();
  throws(()=>skins.purchase(f.cp,skin()),'skin_ledger_corrupt');assert.deepEqual(f.profile(),before);assert.equal(f.store.get('migration',key),value);
 });
 test('R4 immutable JSON '+label+' has existence and cannot be overwritten in migration or receipts',t=>{
  const f=fixture(t);
  for(const table of ['migration','receipts']){
   const key='security-falsy:'+table;f.store.atomic(()=>f.store.set(table,key,value));assert.equal(f.store.has(table,key),true);
   const before=f.store.usage();throws(()=>f.store.atomic(()=>f.store.set(table,key,{replacement:true})),'immutable_record_conflict');
   assert.deepEqual(f.store.usage(),before);assert.equal(f.store.get(table,key),value);
  }
 });
}
test('R4 mutable falsy row accounting uses existence at the row cap',t=>{
 const f=fixture(t);f.store.atomic(()=>f.store.set('quota','security-mutable',null));const before=f.store.usage();f.store.maxRows=before.rows;
 for(const value of [false,0,'',null]){f.store.atomic(()=>f.store.set('quota','security-mutable',value));assert.equal(f.store.usage().rows,before.rows);
  const cached=f.store.usage();f.store.sizeCache=null;assert.deepEqual(f.store.usage(),cached);}
 f.store.atomic(()=>f.store.delete('quota','security-mutable'));assert.equal(f.store.usage().rows,before.rows-1);
});

const source=file=>readFileSync(new URL('../../../../Assets/'+file,import.meta.url),'utf8');
test('R5 source wires premium selection to canonical authority and current-account remote grants',()=>{
 const boards=source('scripts/local/local-trophy-boards.cs'),gallery=source('scripts/local/local-map-gallery.cs');
 assert.match(boards,/PremiumMapAccess\(false,PremiumMapCanonicalContext,[\s\S]*?HasCurrentCanonicalPremiumMap/);
 assert.match(gallery,/bool PremiumMapCanonicalContext => UsesCanonicalLobbyProfile \|\|/);
 assert.match(gallery,/CurrentCanonicalLobbyProfile\?\.UserId=="ugs:"\+GooglePlayShopService.Instance.CommerceAccountId/);
 assert.match(gallery,/preview \|\| \(canonical\?remoteOwned:guestOwned\)/);
 const remoteOnly=gallery.match(/bool remoteOnly=[\s\S]*?;/)[0];assert.match(remoteOnly,/PremiumMapCanonicalContext/);assert.doesNotMatch(remoteOnly,/guestProfile/);
 assert.match(boards,/if\(UsesCanonicalLobbyProfile\)[\s\S]*?profile.LegacyRecognition\?\.Rights\?\.FirstWeek\?\.ClassicMapOwned/);
});
test('R5 source closes guest spend with purchases disabled and preserves DEV preview isolation',()=>{
 const gallery=source('scripts/local/local-map-gallery.cs'),service=source('scripts/local/GooglePlayShopService.cs');
 const confirmed=gallery.slice(gallery.indexOf('void CommitConfirmedPremiumMap'),gallery.indexOf('bool UsePaidPremiumMapBalance'));
 assert.ok(confirmed.indexOf('GuestMapPurchaseAllowed(UsesCanonicalLobbyProfile')<confirmed.indexOf('guestProfileStore.PurchasePremiumMap'));
 assert.match(gallery,/GuestMapPurchaseAllowed\(bool canonical,bool remoteConfigured\) => !canonical && !remoteConfigured/);
 assert.match(gallery,/PremiumMapCanonicalContext && \(!service.RemoteCommerceConfigured \|\| !CanonicalMapAccountCurrent\)/);
 assert.match(service,/CanSpendPaid\(long amount\) => RemoteCommerceConfigured &&/);
 assert.match(gallery,/#if UNITY_EDITOR \|\| DEVELOPMENT_BUILD\s+return DevelopmentAccountActive && TrophyProfileReady && AndroidDeveloperContent.IsUnlocked\(guestProfile\);\s+#else\s+return false;/);
 assert.match(confirmed,/if\(DevelopmentMapPreviewAllowed\)\{SelectTableSkin\(style\);return;\}/);
});
