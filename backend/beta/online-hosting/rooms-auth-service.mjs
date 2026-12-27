// Private in-process binding for rooms. Reuses the existing verified UGS authenticator.
// It never accepts client-provided identity, trophies, or profile balances.
export function createRoomsAuthService(authenticate, {now=Date.now}={}) {
  if(typeof authenticate!=='function')throw new TypeError('verified_ugs_authenticator_required');
  return Object.freeze({async fetch(request) {
    try {
      const url=new URL(request.url);
      if(url.origin!=='https://auth.internal'||url.pathname!=='/verify'||url.search||request.method!=='POST')
        return Response.json({error:'not_found'},{status:404});
      const authorization=request.headers.get('authorization')??'';
      if(!/^Bearer [^\s]{1,8192}$/.test(authorization))throw new Error('unauthorized');
      // Validate signature, project, environment, expiry and live UGS subject first.
      const verified=await authenticate(request);
      if(verified?.verified!==true||verified.issuer!=='https://player-auth.services.api.unity.com'||
         typeof verified.subject!=='string'||! /^[A-Za-z0-9_-]{1,128}$/.test(verified.subject))throw new Error('unauthorized');
      // Reading expiry is safe only after the exact request token has been verified.
      const parts=authorization.slice(7).split('.');
      if(parts.length!==3)throw new Error('unauthorized');
      const claims=JSON.parse(Buffer.from(parts[1],'base64url').toString('utf8'));
      const expiresAt=claims.exp*1000;
      if(claims.sub!==verified.subject||!Number.isSafeInteger(claims.exp)||!Number.isSafeInteger(expiresAt)||expiresAt<=now())throw new Error('unauthorized');
      return Response.json({id:'ugs:'+verified.subject,expiresAt},{headers:{'Cache-Control':'no-store'}});
    }catch{return Response.json({error:'unauthorized'},{status:401,headers:{'Cache-Control':'no-store'}});}
  }});
}
