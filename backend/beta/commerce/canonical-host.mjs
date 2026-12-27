import productsData from '../../../Assets/resources/MonsterPouch/Economy/SaturnProducts.json' with {type:'json'};
import {parseProducts,CommerceFault} from './common.mjs';
import {GooglePlayAdapter} from './google-play.mjs';
import {createUgsAuthenticator} from './cloudflare/ugs-auth.mjs';
import {createPlayAccessTokenProvider} from './cloudflare/google-oauth.mjs';
import {createCanonicalCommerceModule} from './canonical-module.mjs';
import {CANONICAL_AUTHORITY,CANONICAL_COMMERCE as ns} from './canonical-wallet.mjs';
const paths=new Set(['/v1/commerce/wallet','/v1/commerce/inventory','/v1/commerce/spend','/v1/commerce/google-play/verify']);
export const isCanonicalCommercePath=path=>paths.has(path)||path==='/_canonical-commerce/tick';
const reply=(error,status=503)=>Response.json({error},{status,headers:{'Cache-Control':'no-store','X-Content-Type-Options':'nosniff'}});
// Call at the public ROOMS worker entry point BEFORE forwarding to its DO.
// COMMERCE's direct namespace binding bypasses that public entry point safely.
export function rejectCanonicalCommercePublicIngress(request){
  const path=new URL(request.url).pathname;
  return paths.has(path)||path.startsWith('/_canonical-commerce/')?reply('not_found',404):null;
}

// Mount once on RegionCoordinator's existing this.store, independently of combat
// provider initialization. This helper performs no deployment/account mutation.
export function createCanonicalCommerceHost(store,storage,env,{now=Date.now,fetchImpl=fetch}={}){
  let commerce;
  function initialize(){
    if(commerce)return commerce;
    const encoded=env.LEDGER_ENCRYPTION_KEY_B64;
    if(typeof encoded!=='string'||!/^[A-Za-z0-9+/]{43}=$/.test(encoded))throw Error('ledger_secret_required');
    const key=Buffer.from(encoded,'base64');if(key.length!==32||key.toString('base64')!==encoded)throw Error('ledger_secret_required');
    // Every outgoing call waits for SQLite durability, including auth, OAuth,
    // receipt validation and consume. No external side effect precedes its commit.
    const durableFetch=async(url,options)=>{await storage.sync();return fetchImpl(url,options);};
    try{
      const authenticate=createUgsAuthenticator({projectId:env.UGS_PROJECT_ID,environmentId:env.UGS_ENVIRONMENT_ID,
        environmentName:env.UGS_ENVIRONMENT_NAME,now,fetchImpl:durableFetch});
      const accessTokenProvider=createPlayAccessTokenProvider({clientEmail:env.PLAY_CLIENT_EMAIL,privateKeyPem:env.PLAY_PRIVATE_KEY_PEM,now,fetchImpl:durableFetch});
      const play=new GooglePlayAdapter({accessTokenProvider,fetchImpl:durableFetch});
      commerce=createCanonicalCommerceModule(store,{encryptionKey:key,products:parseProducts(productsData),play,authenticate,now,
        enabled:env.PURCHASES_ENABLED==='true',authoritativeSpendingReady:env.AUTHORITATIVE_SPENDING_READY==='true',
        sourceLedgerReviewed:env.SOURCE_COMMERCE_LEDGER_REVIEWED==='true',
        allowTestPurchases:env.ALLOW_TEST_PURCHASES==='true',requireTestPurchases:env.REQUIRE_TEST_PURCHASES!=='false',
        testAccountBindings:(env.QA_ACCOUNT_BINDINGS||'').split(',').map(v=>v.trim()).filter(Boolean)});
      return commerce;
    }finally{key.fill(0);}
  }
  return async request=>{
    const url=new URL(request.url);if(!isCanonicalCommercePath(url.pathname))return null;
    if(env.CANONICAL_COMMERCE_MODE!==CANONICAL_AUTHORITY||env.HOST_READY!=='true')return reply('canonical_commerce_required');
    if(url.protocol!=='https:'||url.search)return reply('invalid_method',405);
    try{
      if(url.pathname==='/_canonical-commerce/tick'){
        if(request.method!=='POST')return reply('invalid_method',405);
        return Response.json(await initialize().jobs.tick(),{headers:{'Cache-Control':'no-store'}});
      }
      if(!takeSourceBudget(store,request.headers.get('X-Moe-Edge-Source'),now()))return reply('rate_limited',429);
      return await initialize().handle(request);
    }catch(error){return reply(error instanceof CommerceFault?error.code:'commerce_unavailable',error instanceof CommerceFault?error.status:503);}
  };
}

export function takeSourceBudget(store,source,now){
  if(typeof source!=='string'||!/^[a-f0-9]{64}$/.test(source))return false;
  return store.atomic(()=>{
    const prefix=ns+'abuse:',window=Math.floor(now/60000),current=prefix+String(window).padStart(16,'0')+':';
    const oldest=prefix+String(Math.max(0,window-1)).padStart(16,'0')+':';
    // Prune a bounded range in this namespace, never commerce receipts/legacy.
    for(const row of store.rows('SELECT id FROM pm_quota WHERE id>=? AND id<? ORDER BY id LIMIT 32',prefix,oldest))store.delete('quota',row.id);
    const key=current+source,old=store.get('quota',key);
    if(store.has('quota',key)&&(!Number.isSafeInteger(old)||old<0))throw new CommerceFault(503,'canonical_commerce_corrupt');
    if(old===null&&Number(store.rows('SELECT count(*) AS n FROM pm_quota WHERE id>=? AND id<?',current,current+'\uffff')[0]?.n)>=1024)return false;
    if((old??0)>=120)return false;store.set('quota',key,(old??0)+1);return true;
  });
}
