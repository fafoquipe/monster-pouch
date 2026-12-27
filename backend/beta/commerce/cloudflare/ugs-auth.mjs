import { createPublicKey, verify } from 'node:crypto';
import { CommerceFault } from '../common.mjs';
import { fetchJson } from './bounded-fetch.mjs';

export const UGS_ISSUER = 'https://player-auth.services.api.unity.com';
const JWKS = UGS_ISSUER + '/.well-known/jwks.json';
const uuid = value => typeof value === 'string' && /^[a-f0-9]{8}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{4}-[a-f0-9]{12}$/i.test(value);
function decode(value) {
  if (!/^[A-Za-z0-9_-]+$/.test(value)) throw new Error();
  const bytes = Buffer.from(value, 'base64url');
  if (bytes.toString('base64url') !== value) throw new Error();
  return bytes;
}
export function createUgsAuthenticator({ projectId, environmentId, environmentName, fetchImpl = fetch, now = Date.now } = {}) {
  if (!uuid(projectId) || !uuid(environmentId) || typeof environmentName !== 'string' || !/^[A-Za-z0-9_-]{1,64}$/.test(environmentName))
    throw new Error('verified_ugs_project_and_environment_required');
  let keys = [], refreshAt = 0, lastAttempt = -Infinity, pending;
  const keyFor = async kid => {
    let key = keys.find(k => k.kid === kid);
    if (!key || refreshAt <= now()) {
      if (!pending && now() - lastAttempt >= 60000) {
        lastAttempt = now();
        pending = (async () => {
          const set = await fetchJson(JWKS, {}, { fetchImpl });
          if (!Array.isArray(set.keys) || set.keys.length < 1 || set.keys.length > 20) throw new Error();
          keys = set.keys.filter(k => k.kty === 'RSA' && k.alg === 'RS256' && k.use === 'sig' &&
            typeof k.kid === 'string' && typeof k.n === 'string' && typeof k.e === 'string');
          refreshAt = now() + 8 * 3600000;
        })().finally(() => { pending = undefined; });
      }
      if (pending) await pending;
      key = refreshAt > now() ? keys.find(k => k.kid === kid) : undefined;
    }
    if (!key) throw new Error();
    return createPublicKey({ key, format: 'jwk' });
  };
  return async request => {
    try {
      const bearer = request.headers.get('authorization') ?? '';
      if (!bearer.startsWith('Bearer ') || bearer.length > 12288) throw new Error();
      const token = bearer.slice(7), parts = token.split('.');
      if (parts.length !== 3) throw new Error();
      const header = JSON.parse(decode(parts[0]).toString('utf8'));
      const claims = JSON.parse(decode(parts[1]).toString('utf8'));
      if (header.alg !== 'RS256' || typeof header.kid !== 'string' || header.kid.length > 200 ||
          header.crit !== undefined || header.jku !== undefined || header.jwk !== undefined || header.x5u !== undefined)
        throw new Error();
      const time = Math.floor(now() / 1000);
      if (claims.iss !== UGS_ISSUER || claims.project_id !== projectId ||
          typeof claims.sub !== 'string' || !/^[A-Za-z0-9_-]{1,128}$/.test(claims.sub) ||
          !Number.isSafeInteger(claims.exp) || claims.exp <= time ||
          !Number.isSafeInteger(claims.nbf) || claims.nbf > time ||
          (claims.iat !== undefined && (!Number.isSafeInteger(claims.iat) || claims.iat > time)) ||
          !Array.isArray(claims.aud) || !claims.aud.every(a => typeof a === 'string') ||
          ![`upid:${projectId}`, `envId:${environmentId}`, `envName:${environmentName}`].every(a => claims.aud.includes(a)))
        throw new Error();
      const key = await keyFor(header.kid);
      if (!verify('RSA-SHA256', Buffer.from(parts[0] + '.' + parts[1]), key, decode(parts[2]))) throw new Error();
      // Query Unity on the server for this verified subject, never a client claim.
      // No link cache: unlink/disabled state is observed on the next request.
      const player = await fetchJson(`${UGS_ISSUER}/v1/users/${encodeURIComponent(claims.sub)}`, {
        headers: { Authorization: `Bearer ${token}`, ProjectId: projectId, UnityEnvironment: environmentName }
      }, { fetchImpl });
      if (player.id !== claims.sub || player.disabled !== false || !Array.isArray(player.externalIds)) throw new Error();
      const commerceLinked = player.externalIds.some(id => id?.providerId === 'google-play-games' &&
        typeof id.externalId === 'string' && id.externalId.length > 0 && id.externalId.length <= 512);
      return Object.freeze({ verified: true, issuer: UGS_ISSUER, subject: claims.sub, commerceLinked });
    } catch { throw new CommerceFault(401, 'unauthorized'); }
  };
}
