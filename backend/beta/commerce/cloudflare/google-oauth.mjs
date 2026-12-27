import { createPrivateKey, sign } from 'node:crypto';
import { fetchJson } from './bounded-fetch.mjs';

const TOKEN_URL = 'https://oauth2.googleapis.com/token';
const SCOPE = 'https://www.googleapis.com/auth/androidpublisher';
const b64 = object => Buffer.from(JSON.stringify(object)).toString('base64url');
// Called only with Workers Secret bindings. Never serializes or logs credentials.
export function createPlayAccessTokenProvider({ clientEmail, privateKeyPem, fetchImpl = fetch, now = Date.now } = {}) {
  if (typeof clientEmail !== 'string' || !/^[A-Za-z0-9._-]+@[A-Za-z0-9.-]+\.iam\.gserviceaccount\.com$/.test(clientEmail) ||
      typeof privateKeyPem !== 'string' || privateKeyPem.length > 8192) throw new Error('server_play_secret_required');
  const key = createPrivateKey(privateKeyPem);
  if (key.asymmetricKeyType !== 'rsa') throw new Error('server_play_secret_required');
  let token, expiresAt = 0, pending;
  return async ({ scope } = {}) => {
    if (scope !== SCOPE) throw new Error('oauth_unavailable');
    if (token && expiresAt - now() > 60000) return token;
    if (!pending) pending = (async () => {
      try {
        const iat = Math.floor(now() / 1000);
        const unsigned = b64({ alg: 'RS256', typ: 'JWT' }) + '.' + b64({
          iss: clientEmail, scope: SCOPE, aud: TOKEN_URL, iat, exp: iat + 3600
        });
        const assertion = unsigned + '.' + sign('RSA-SHA256', Buffer.from(unsigned), key).toString('base64url');
        const result = await fetchJson(TOKEN_URL, { method: 'POST',
          headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
          body: new URLSearchParams({ grant_type: 'urn:ietf:params:oauth:grant-type:jwt-bearer', assertion })
        }, { fetchImpl, maxBytes: 16384 });
        if (typeof result.access_token !== 'string' || !/^[^\s]{1,8192}$/.test(result.access_token) ||
            result.token_type !== 'Bearer' || !Number.isSafeInteger(result.expires_in) || result.expires_in < 120 || result.expires_in > 3600)
          throw new Error();
        token = result.access_token; expiresAt = now() + result.expires_in * 1000;
        return token;
      } catch { throw new Error('oauth_unavailable'); }
    })().finally(() => { pending = undefined; });
    return pending;
  };
}
