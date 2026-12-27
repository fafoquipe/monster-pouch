// Server-owned public handles. Never use a handle as authentication or permission.
export const PUBLIC_ID_ALPHABET='ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
export const PUBLIC_ID_LENGTH=8;
export class IdentityFault extends Error {
  constructor(status,code){super(code);this.status=status;this.code=code;}
}
export function generatePublicId(){
  const bytes=globalThis.crypto.getRandomValues(new Uint8Array(PUBLIC_ID_LENGTH));
  // 256 is an exact multiple of 32: masking introduces no modulo bias.
  return Array.from(bytes,byte=>PUBLIC_ID_ALPHABET[byte&31]).join('');
}
export function normalizePublicId(value){
  if(typeof value!=='string'||value.length>32)return null;
  const trimmed=value.trim();
  if(!/^[A-Za-z2-9]{8}$/.test(trimmed))return null;
  const normalized=trimmed.toUpperCase();
  return /^[A-HJ-NP-Z2-9]{8}$/.test(normalized)?normalized:null;
}
export function validInternalKey(value){
  return typeof value==='string'&&value===value.trim()&&/^[a-z][a-z0-9_-]{0,31}:[A-Za-z0-9_.-]{1,160}$/.test(value);
}
export function validContext(value){return typeof value==='string'&&value===value.trim()&&/^[A-Za-z0-9_-]{1,128}$/.test(value);}

// Instance-local abuse control. Host must additionally enforce durable/provider quotas.
class LookupLimiter {
  constructor(now){this.now=now;this.entries=new Map();}
  take(key){
    const now=this.now();
    for(const [id,value] of this.entries)if(value.until<=now)this.entries.delete(id);
    let entry=this.entries.get(key);
    if(!entry){if(this.entries.size>=1024)throw new IdentityFault(429,'rate_limited');entry={count:0,until:now+60_000};this.entries.set(key,entry);}
    if(++entry.count>60)throw new IdentityFault(429,'rate_limited');
  }
}
export class PublicIdentityService {
  constructor({store,authenticate,trustedContext,now=Date.now}={}){
    if(!store||typeof store.ensureId!=='function'||typeof store.lookupGranted!=='function'||typeof authenticate!=='function'||typeof trustedContext!=='function')throw new Error('verified_identity_and_context_required');
    Object.assign(this,{store,authenticate,trustedContext,now});this.limiter=new LookupLimiter(now);
  }
  async principal(request){
    let principal;
    try{principal=await this.authenticate(request);}catch{throw new IdentityFault(401,'unauthorized');}
    if(!principal||!validInternalKey(principal.internalKey))throw new IdentityFault(401,'unauthorized');
    this.limiter.take(principal.internalKey);return principal;
  }
  async self(request){
    const principal=await this.principal(request);
    return {publicId:await this.store.ensureId(principal.internalKey)};
  }
  async resolveForServer(request,value){
    const principal=await this.principal(request),publicId=normalizePublicId(value);
    // Context is derived by trusted code from verified room/friend membership.
    // Do not implement this callback by returning a context claimed by the client.
    let context;
    try{context=await this.trustedContext(request,principal);}catch{throw new IdentityFault(404,'not_found');}
    if(!publicId||!validContext(context))throw new IdentityFault(404,'not_found');
    const internalKey=await this.store.lookupGranted(principal.internalKey,publicId,context,this.now());
    if(!internalKey)throw new IdentityFault(404,'not_found');
    return {internalKey,publicId}; // Internal server result: never serialize this object publicly.
  }
  async publicView(request,value){
    const result=await this.resolveForServer(request,value);
    return {publicId:result.publicId};
  }
}
