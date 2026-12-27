import {coordinatorMatchProviders} from './coordinator-match-providers.mjs';
import {AuthorityJobBroker} from './authority-job-broker.mjs';
import {ServiceTokenProvider} from './service-token-provider.mjs';
import {AuthorityUsageBudget} from './authority-usage-budget.mjs';
import {createGeneralShopCloudCode,validGeneralShopEnginePin} from './general-shop-cloud-code.mjs';
import {internalMatchProviders} from '../rooms/persistent-match-http.mjs';
import {boundedText} from '../rooms/http-guards.mjs';
const fail=code=>{throw Object.assign(new Error(code),{code,status:503});};
export const entryWarmupLimits=Object.freeze({dailyAttempts:32,cooldownMs:60000});

// Must be instantiated by the SAME durable object as PersistentMatchCoordinator.
// Explicit coordinator WSS uses approved canonical inventory in this same store.
// Existing private bindings remain supported; neither mode reads phone balances.
export function createHostedAuthority(store,env,{now=Date.now,fetchImpl=fetch,waitUntil,onTiming,flush}={}){
  if(env.AUTHORITY_PLAYER_DENY_POLICY!=='EronyaAuthority-v1'||!env.AUTHORITY_SERVICE_USER_ID||!env.AUTHORITY_SERVICE_ISSUER)fail('authority_access_policy_unverified');
  const pins={projectId:env.UGS_PROJECT_ID,environmentId:env.UGS_ENVIRONMENT_ID,protocol:env.MATCH_PROTOCOL,rules:env.MATCH_RULES,
    mechanicsVersion:env.MATCH_MECHANICS,catalogueSha256:env.MATCH_CONTENT,abilitySignature:env.MATCH_ABILITY_SIGNATURE,selectionLimit:7,clockPolicy:'bo5-clock-10ms-v1'};
  const identity=new ServiceTokenProvider({projectId:pins.projectId,environmentId:pins.environmentId,keyId:env.UGS_AUTHORITY_KEY_ID,secret:env.UGS_AUTHORITY_SECRET,now,fetchImpl});
  const budget=new AuthorityUsageBudget(store,{now});
  const broker=new AuthorityJobBroker({pins,serviceAuthorization:()=>identity.authorization(),reserveInvocation:input=>budget.reserve(input),now,fetchImpl});
  if(env.MATCH_TRANSPORT&&env.MATCH_TRANSPORT!=='coordinator-wss')fail('unsupported_authority_transport');
  let generalShop;
  // Optional until root supplies and accepts the actual host pin. No inferred
  // build pin, public result route, fallback engine or plan/quota change.
  if(env.GENERAL_SHOP_ENABLED==='true'){
    if(env.MATCH_TRANSPORT!=='coordinator-wss'||typeof flush!=='function')fail('general_shop_configuration_required');
    let enginePin;try{enginePin=JSON.parse(env.GENERAL_SHOP_ENGINE_PIN_JSON);}catch{fail('general_shop_configuration_required');}
    if(!validGeneralShopEnginePin(enginePin)||enginePin.characterCatalogueSha256!==pins.catalogueSha256)fail('general_shop_configuration_required');
    generalShop={enginePin,flush,native:createGeneralShopCloudCode({projectId:pins.projectId,identity,budget,enginePin,flush,fetchImpl})};
  }
  const base=env.MATCH_TRANSPORT==='coordinator-wss'?coordinatorMatchProviders(store,pins,{now,generalShop}):internalMatchProviders(env.MATCH_AUTHORITY);
  let validUntil=0,validatedAt=0,checking=null,healthGeneration=0;
  // Optional diagnostics contain only fixed phase/state labels and elapsed time.
  // No automatic logging, account context, bearer, URL or remote error text.
  function mark(stage,state,started=now()){
    try{
      const ended=now(),elapsedMs=ended-started;
      const valid=Number.isSafeInteger(started)&&started>=0&&Number.isSafeInteger(ended)&&ended>=started&&Number.isSafeInteger(elapsedMs);
      onTiming?.(Object.freeze({stage,state,...(valid?{elapsedMs}:{})}));
    }catch{}
  }
  async function timed(stage,work){const started=now();try{const result=await work();mark(stage,'completed',started);return result;}catch(error){mark(stage,'failed',started);throw error;}}
  const cached=()=>Number.isSafeInteger(now())&&now()>=validatedAt&&validUntil>now();
  function invalidate(){validUntil=0;healthGeneration++;}
  async function runtimeHealthy(matchId){
    if(cached()){mark('runtime-cache','reused');return true;}
    if(checking)return timed('runtime-shared',()=>checking);
    const generation=healthGeneration;
    const work=async()=>{
      const controller=new AbortController();let timer;
      const deadline=new Promise((_,reject)=>{timer=setTimeout(()=>{controller.abort();reject(Object.assign(new Error('authority_health_timeout'),{code:'authority_health_timeout',status:503}));},8000);});
      const perform=async()=>{
        const authorization=await timed('service-identity',()=>identity.authorization());if(controller.signal.aborted)fail('authority_health_timeout');budget.reserve({matchId});
        const response=await timed('runtime-rpc',()=>fetchImpl(broker.url.replace(/\/VerifyJob$/,'/Runtime'),{method:'POST',headers:{Authorization:authorization,'Content-Type':'application/json'},body:'{"params":{}}',redirect:'manual',signal:controller.signal}));
        if(response.status!==200||response.headers.get('content-type')?.split(';')[0]!=='application/json')fail('authority_unavailable');
        let value;try{value=JSON.parse(await boundedText(response.body,8192)).output;}catch{fail('invalid_authority_runtime');}
        if(value?.schema!==1||value.ready!==true||value.protocol!==pins.protocol||value.mechanics!==pins.mechanicsVersion||value.catalogue!==pins.catalogueSha256||value.abilitySignature!==pins.abilitySignature||
           value.serviceAccountUserId!==env.AUTHORITY_SERVICE_USER_ID||value.serviceAccountIssuer!==env.AUTHORITY_SERVICE_ISSUER||controller.signal.aborted)fail('invalid_authority_runtime');
        if(generation!==healthGeneration)fail('authority_health_invalidated');
        validatedAt=now();validUntil=validatedAt+30000;return true;
      };
      try{return await Promise.race([perform(),deadline]);}catch(error){validUntil=0;throw error;}finally{clearTimeout(timer);}
    };
    checking=work();try{return await checking;}finally{checking=null;}
  }
  function reserveEntryWarmup(){return store.atomic(()=>{
    let attempt;
    // Validation is read-only and shares this transaction with the later write.
    // A rejected hint must not unwind atomic() and discard its reserved SQL
    // allowance. Actual write failures still escape and retain full rollback.
    try{
      const at=now(),day=Math.floor(at/86400000);
      if(!Number.isSafeInteger(at)||at<0)fail('authority_clock_unavailable');
      const present=store.has('quota','authority-entry-warmup');
      const old=present?store.get('quota','authority-entry-warmup'):undefined;
      if(present&&(!old||Object.keys(old).length!==4||old.schema!==1||!Number.isSafeInteger(old.lastAt)||old.lastAt<0||old.lastAt>at||
        old.day!==Math.floor(old.lastAt/86400000)||!Number.isInteger(old.attempts)||old.attempts<1||old.attempts>entryWarmupLimits.dailyAttempts))fail('authority_warmup_integrity');
      const attempts=old?.day===day?old.attempts:0;
      if(old&&at-old.lastAt<entryWarmupLimits.cooldownMs||attempts>=entryWarmupLimits.dailyAttempts)return false;
      // admissionState only reads; the enclosing atomic supplies its boundary.
      const free=budget.admissionState().free;
      if(free.monthRemaining<1||free.dayRemaining<1)return false;
      attempt={schema:1,day,lastAt:at,attempts:attempts+1};
    }catch{return false;}
    store.set('quota','authority-entry-warmup',attempt);return true;
  });}
  function suggestEntryWarmup(){
    if(typeof waitUntil!=='function'||cached()||checking)return;
    try{
      if(!reserveEntryWarmup())return;
      // Register before starting IO. A failed lifetime registration consumes this
      // bounded attempt conservatively but cannot launch an unowned request.
      let registered=false;
      const work=Promise.resolve().then(()=>registered?timed('entry-warmup',()=>runtimeHealthy()):undefined).catch(()=>{});
      waitUntil(work);registered=true;
    }catch{mark('entry-warmup','skipped');}
  }
  const providers={...base,
    reserveAdmission:()=>budget.reserveAdmission(),
    sealJournal:async({journal,preparation})=>{
      if(preparation.clockPolicy!==pins.clockPolicy)fail('trusted_clock_required');
      return {...structuredClone(journal),clockPolicy:pins.clockPolicy};
    },
    verify:async input=>{try{return await broker.verify(input);}catch(error){invalidate();throw error;}},
    health:async input=>{
      if(typeof base.health!=='function')fail('trusted_providers_required');
      const health=await base.health(input);await runtimeHealthy(input?.reservation?.matchId);return health;
    }
  };
  if(typeof base.readProgress==='function')providers.readProgress=async(p,body)=>{
    const profile=await base.readProgress(p,body);
    // Auth/rate and the canonical reader have already succeeded. A receipt read
    // after combat is not a menu-entry hint. Never delay or fail the profile.
    if(body&&Object.keys(body).length===0)suggestEntryWarmup();
    return profile;
  };
  return {broker,providers};
}
