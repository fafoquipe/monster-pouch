import {ServiceTokenProvider} from './service-token-provider.mjs';
import {AuthorityUsageBudget} from './authority-usage-budget.mjs';

const fault=code=>Object.assign(new Error(code),{code,status:503});
const fail=code=>{throw fault(code);};
const shape=(v,keys)=>!!v&&typeof v==='object'&&!Array.isArray(v)&&Object.keys(v).length===keys.length&&keys.every(k=>Object.hasOwn(v,k));
const pinKeys=['id','sourceSha256','characterCatalogueSha256','catalogueVersion','catalogueSignature'];
const uuid=v=>typeof v==='string'&&/^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/.test(v);
const utf8=new TextEncoder(),size=v=>utf8.encode(v).byteLength;
// CloudCode POST limit applies to the complete escaped wrapper, not inputJson.
// 1,000,000 bytes conservatively satisfies the provider's documented 1 MB cap.
export const generalShopRpcLimits=Object.freeze({inputBytes:1048576,outputBytes:131072,responseBytes:131072*6+64,requestBytes:1000000,timeoutMs:16000});
export function validGeneralShopEnginePin(pin){return shape(pin,pinKeys)&&typeof pin.id==='string'&&/^[A-Za-z0-9_-]{1,64}$/.test(pin.id)&&
  typeof pin.sourceSha256==='string'&&/^[a-f0-9]{64}$/.test(pin.sourceSha256)&&
  typeof pin.characterCatalogueSha256==='string'&&/^[a-f0-9]{64}$/.test(pin.characterCatalogueSha256)&&
  Number.isSafeInteger(pin.catalogueVersion)&&pin.catalogueVersion>0&&typeof pin.catalogueSignature==='string'&&/^[A-F0-9]{64}$/.test(pin.catalogueSignature);}
const samePin=(a,b)=>validGeneralShopEnginePin(a)&&pinKeys.every(k=>a[k]===b[k]);
const localCodes=new Set(['service_identity_not_configured','service_identity_timeout','service_identity_unavailable','invalid_service_identity_response',
  'authority_clock_unavailable','authority_budget_integrity','authority_admission_capacity','authority_monthly_capacity','authority_daily_capacity',
  'durable_storage_capacity','daily_sql_write_budget','row_capacity']);
const rpcCodes=new Set(['general_shop_rpc_timeout','general_shop_rpc_identity_invalid','general_shop_rpc_invalid','general_shop_rpc_capacity','general_shop_rpc_unavailable']);

async function responseText(body,limit,signal){
  if(!body)fail('general_shop_rpc_invalid');
  const reader=body.getReader(),decoder=new TextDecoder('utf-8',{fatal:true});let bytes=0,text='';
  const cancel=()=>{try{reader.cancel().catch(()=>{});}catch{}};
  signal.addEventListener('abort',cancel,{once:true});
  try{
    if(signal.aborted)fail('general_shop_rpc_timeout');
    while(true){
      const item=await reader.read();if(signal.aborted)fail('general_shop_rpc_timeout');if(item.done)break;
      bytes+=item.value.byteLength;if(bytes>limit){cancel();fail('general_shop_rpc_capacity');}
      text+=decoder.decode(item.value,{stream:true});
    }
    return text+decoder.decode();
  }finally{signal.removeEventListener('abort',cancel);reader.releaseLock();}
}

// Private server composition only. There is no caller token, URL or operation
// parameter. Both operations use the SAME service identity and shared budget as
// combat. Token exchange is not a CloudCode invocation and is not billed to this
// local CloudCode meter; ServiceTokenProvider bounds and caches its own exchange.
export function createGeneralShopCloudCode({projectId,identity,budget,enginePin,flush,fetchImpl=fetch,timeoutMs=generalShopRpcLimits.timeoutMs}={}){
  if(!uuid(projectId)||!(identity instanceof ServiceTokenProvider)||!(budget instanceof AuthorityUsageBudget)||
    !validGeneralShopEnginePin(enginePin)||typeof flush!=='function'||typeof fetchImpl!=='function'||
    !Number.isInteger(timeoutMs)||timeoutMs<1||timeoutMs>18000)fail('general_shop_rpc_configuration_required');
  // Verify the reused provider belongs to this project; its environment was
  // validated by ServiceTokenProvider and cannot be supplied by a phone.
  const identityUrl=new URL(identity.url);
  if(identityUrl.origin!=='https://services.api.unity.com'||identityUrl.pathname!=='/auth/v2/token-exchange'||identityUrl.searchParams.get('projectId')!==projectId)fail('general_shop_rpc_configuration_required');
  const pin=structuredClone(enginePin),base=`https://cloud-code.services.api.unity.com/v1/projects/${projectId}/modules/EronyaAuthority/`;
  async function call(operation,inputJson){
    if(typeof inputJson!=='string'||size(inputJson)>generalShopRpcLimits.inputBytes)fail('general_shop_rpc_input_capacity');
    let input;try{input=JSON.parse(inputJson);}catch{fail('general_shop_rpc_input_invalid');}
    const purchase=operation==='CanonicalGeneralShopEvaluate';
    if(!input||Array.isArray(input)||input.schema!==1||input.operation!==(purchase?'purchase':'quote')||!samePin(input.enginePin,pin))fail('general_shop_rpc_input_invalid');
    const body=JSON.stringify({params:{inputJson}});
    if(size(body)>generalShopRpcLimits.requestBytes)fail('general_shop_rpc_input_capacity');
    const controller=new AbortController();let timer;
    const active=()=>{if(controller.signal.aborted)fail('general_shop_rpc_timeout');};
    const deadline=new Promise((_,reject)=>{timer=setTimeout(()=>{controller.abort();reject(fault('general_shop_rpc_timeout'));},timeoutMs);});
    const perform=async()=>{
      const inputSha256=[...new Uint8Array(await crypto.subtle.digest('SHA-256',utf8.encode(inputJson)))].map(b=>b.toString(16).padStart(2,'0')).join('');active();
      const authorization=await identity.authorization();active();
      if(typeof authorization!=='string'||!/^Bearer [A-Za-z0-9_-]+\.[A-Za-z0-9_-]+\.[A-Za-z0-9_-]+$/.test(authorization)||authorization.length>8199)fail('general_shop_rpc_identity_invalid');
      // One invocation reservation, no matchId: respect all match headroom.
      // Flush it before CloudCode IO. Never refund timeout, rejected response,
      // failed flush or late completion. Identity failure above spends no RPC.
      await budget.reserve();active();await flush();active();
      const response=await fetchImpl(base+operation,{method:'POST',headers:{Authorization:authorization,'Content-Type':'application/json'},body,redirect:'manual',signal:controller.signal});active();
      if(response.status!==200||!/^application\/json(?:\s*;\s*charset=utf-8)?$/i.test(response.headers.get('content-type')??'')){
        try{response.body?.cancel().catch(()=>{});}catch{}fail('general_shop_rpc_unavailable');
      }
      const raw=await responseText(response.body,generalShopRpcLimits.responseBytes,controller.signal);active();
      let outer,value;
      try{
        outer=JSON.parse(raw);
        if(!shape(outer,['output'])||typeof outer.output!=='string')fail('general_shop_rpc_invalid');
        if(size(outer.output)>generalShopRpcLimits.outputBytes)fail('general_shop_rpc_capacity');
        value=JSON.parse(outer.output);
      }catch(error){if(error?.code==='general_shop_rpc_capacity')throw error;fail('general_shop_rpc_invalid');}
      if(!shape(value,['schema','inputSha256','enginePin','status','walletReceipt','characterUnlocks','abilityUnlocks','quote'])||value.schema!==1||
        value.inputSha256!==inputSha256||!samePin(value.enginePin,pin)||typeof value.status!=='string'||
        !Array.isArray(value.characterUnlocks)||!Array.isArray(value.abilityUnlocks))fail('general_shop_rpc_invalid');
      return value;
    };
    try{return await Promise.race([perform(),deadline]);}
    catch(error){
      // Remote errors, fetch URLs/headers and identity details never escape.
      if(rpcCodes.has(error?.code)||localCodes.has(error?.code))throw fault(error.code);
      throw fault('general_shop_rpc_unavailable');
    }finally{clearTimeout(timer);controller.abort();}
  }
  return Object.freeze({evaluate:input=>call('CanonicalGeneralShopEvaluate',input),quote:input=>call('CanonicalGeneralShopQuote',input)});
}
