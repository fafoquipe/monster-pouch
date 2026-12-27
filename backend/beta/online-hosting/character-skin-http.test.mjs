import test from 'node:test';
import assert from 'node:assert/strict';
import {MatchSQLiteStore} from '../rooms/persistent-match-sqlite.mjs';
import {PersistentMatchCoordinator} from '../rooms/persistent-match-coordinator.mjs';
import {persistentMatchHandler} from '../rooms/persistent-match-http.mjs';
import {CanonicalProfiles,legacyProposalHash} from './canonical-profile.mjs';
import {canonicalCatalogue as catalogue} from './canonical-catalogue.mjs';
import {coordinatorMatchProviders} from './coordinator-match-providers.mjs';
import {MatchFault} from '../rooms/match-lifecycle.mjs';

const versions={protocol:'mp-2026-12-04-v25-authority-wss',content:catalogue.catalogueSha256,rules:'ranked-v5'};
const pins={...versions,...catalogue,clockPolicy:'bo5-clock-10ms-v1'};
const buy={requestId:'http_skin_request_0001',entitlementId:'skin:brol-decorated',currency:'Saturnkens'};
async function fixture(t,{limit=360,withProvider=true}={}){
  const store=new MatchSQLiteStore(':memory:'),now=()=>100000,profiles=new CanonicalProfiles(store,{now});
  t.after(()=>store.close());
  for(let n=1;n<=2;n++){
    const p={schema:1,source:'owner-approved-legacy',userId:'ugs:SkinHttp'+n,profileId:'skin-http-fixture-'+n,sourceRevision:10,
      archiveSha256:String(n).padStart(64,'0'),archiveBytes:10000,catalogueSha256:catalogue.catalogueSha256,
      baseline:{trophies:100,highestTrophies:1800,earthkens:99,sunkens:101,earnedSaturnkens:80,revision:10,
        inventory:{characterIds:['arboreo','bugaloo','flo','kayon','popow'],abilityAccess:{unrestricted:false,entries:[]}},
        progress:{level:1,experience:0,unlocks:[],completedMatches:[]}}};
    await profiles.importApprovedLegacy(p,{id:'approved-http-fixture-'+n,policy:'eronya-legacy-recognition-v1',proposalSha256:await legacyProposalHash(p)});
  }
  const providers=withProvider?coordinatorMatchProviders(store,pins,{now}):{};
  const coordinator=new PersistentMatchCoordinator(store,{now,versions,providers,limits:{maxRequestsPerMinute:limit}});
  const handle=persistentMatchHandler({coordinator,verify:async token=>{
    // Authentication double, explicitly restricted to these fictional tokens.
    if(!/^Bearer fictional-[12]$/.test(token))throw new MatchFault(401,'unauthorized');
    return {id:'ugs:SkinHttp'+token.slice(-1),expiresAt:now()+60000};
  }});
  return {store,coordinator,account:(n=1)=>store.get('accounts','ugs:SkinHttp'+n),
    call:async(action,body={},options={})=>{
      const method=options.method??'POST';
      const response=await handle(new Request('https://fixture.invalid/v2/match/'+action+(options.query??''),{
        method,headers:{'Content-Type':options.type??'application/json',Authorization:options.token??'Bearer fictional-1'},
        ...(method==='POST'?{body:options.raw??JSON.stringify(body)}:{})}));
      return {status:response.status,cache:response.headers.get('cache-control'),body:await response.json()};
    }};
}
test('authenticated HTTP uses the same account ledger and exact retry never charges twice',async t=>{
  const f=await fixture(t),first=await f.call('skins/purchase',buy);
  assert.equal(first.status,200);assert.equal(first.body.status,'COMMITTED');assert.equal(first.body.userId,'ugs:SkinHttp1');
  assert.equal(first.body.earnedSaturnkens,40);assert.equal(first.cache,'no-store');
  const retry=await f.call('skins/purchase',buy);assert.equal(retry.body.status,'ALREADY_APPLIED');assert.equal(f.account().earnedSaturnkens,40);
  const own=await f.call('skins/inventory');assert.equal(own.status,200);assert.equal(own.body.entitlements.length,1);
  const other=await f.call('skins/inventory',{}, {token:'Bearer fictional-2'});assert.deepEqual(other.body.entitlements,[]);assert.equal(other.body.earnedSaturnkens,80);
  const progress=await f.call('progress');assert.equal(progress.status,200);assert.equal(progress.body.earnedSaturnkens,40);
});
test('Wudo requires ownership but no Pombu milestone and costs 60 Saturnkens',async t=>{
  const f=await fixture(t);f.store.atomic(()=>{const a=f.account();a.highestTrophies=100;f.store.set('accounts','ugs:SkinHttp1',a);});
  const result=await f.call('skins/purchase',{...buy,entitlementId:'skin:wudo-nutcracker'});
  assert.equal(result.status,200);assert.equal(result.body.earnedSaturnkens,20);assert.equal(result.body.receipt.debitedSaturnkens,60);
  assert.deepEqual(result.body.entitlements,[{id:'skin:wudo-nutcracker',characterId:'kayon',active:true}]);
  const denied=await f.call('skins/purchase',{...buy,requestId:'http_pombu_request_0002',entitlementId:'skin:pombu-dragon'});
  assert.equal(denied.status,409);assert.equal(denied.body.error,'skin_trophy_milestone_required');assert.equal(f.account().earnedSaturnkens,20);
});
test('unauthorized tokens, impersonation and caller prices cannot mutate either account',async t=>{
  const f=await fixture(t),before=JSON.stringify(f.store.entries('accounts'));
  assert.equal((await f.call('skins/purchase',buy,{token:''})).status,401);
  assert.equal((await f.call('skins/purchase',buy,{token:'Bearer someone-else'})).status,401);
  for(const body of [{...buy,userId:'ugs:SkinHttp2'},{...buy,price:0},{...buy,highestTrophies:1800},{...buy,currency:'Earthkens'}])
    assert.equal((await f.call('skins/purchase',body)).status,400);
  assert.equal(JSON.stringify(f.store.entries('accounts')),before);
});
test('route preserves method, JSON, size, unknown-action and query guards',async t=>{
  const f=await fixture(t);
  assert.equal((await f.call('skins/inventory',{}, {method:'GET'})).status,405);
  assert.equal((await f.call('skins/purchase',buy,{type:'text/plain'})).status,415);
  assert.equal((await f.call('skins/purchase',buy,{raw:'x'.repeat(4097)})).status,413);
  assert.equal((await f.call('skins/purchase',buy,{raw:'{'})).status,400);
  assert.equal((await f.call('skins/purchase',buy,{query:'?userId=other'})).status,404);
  assert.equal((await f.call('skins/grant',buy)).status,404);
  assert.equal((await f.call('skins/inventory',{userId:'ugs:SkinHttp2'})).status,400);
  assert.equal(f.account().earnedSaturnkens,80);
});
test('skin operations share authenticated account rate limits and never require opening a duel',async t=>{
  const f=await fixture(t,{limit:2});
  assert.equal((await f.call('skins/inventory')).status,200);
  assert.equal((await f.call('progress')).status,200);
  const denied=await f.call('skins/purchase',buy);assert.equal(denied.status,429);assert.equal(denied.body.error,'rate_limited');
  assert.equal(f.account().earnedSaturnkens,80);assert.deepEqual(f.store.entries('matches'),[]);
});
test('missing trusted provider fails closed without exposing migration or minting operations',async t=>{
  const f=await fixture(t,{withProvider:false});
  const denied=await f.call('skins/purchase',buy);assert.equal(denied.status,503);assert.equal(denied.body.error,'canonical_skin_provider_required');
  assert.equal((await f.call('skins/import',buy)).status,404);assert.equal(f.account().earnedSaturnkens,80);
});
