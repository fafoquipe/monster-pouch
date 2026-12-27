import { PACKAGE_NAME, CommerceFault } from './common.mjs';

const BASE = `https://androidpublisher.googleapis.com/androidpublisher/v3/applications/${PACKAGE_NAME}/purchases/`;
const SCOPE = 'https://www.googleapis.com/auth/androidpublisher';
// Credentials and OAuth minting stay on the host. No client OAuth token is accepted here.
export class GooglePlayAdapter {
  constructor({ accessTokenProvider, fetchImpl = fetch, timeoutMs = 10000 } = {}) {
    if (typeof accessTokenProvider !== 'function') throw new Error('server_oauth_provider_required');
    Object.assign(this, { accessTokenProvider, fetchImpl, timeoutMs });
  }
  async call(path, method) {
    try {
      const token = await this.accessTokenProvider({ scope: SCOPE });
      if (typeof token !== 'string' || !token || /[\r\n]/.test(token)) throw new Error();
      const response = await this.fetchImpl(BASE + path, {
        method, headers: { Authorization: `Bearer ${token}`, Accept: 'application/json' },
        redirect: 'manual', signal: AbortSignal.timeout(this.timeoutMs)
      });
      if (!response.ok) {
        if (method === 'GET' && [400, 404, 410].includes(response.status))
          throw new CommerceFault(422, 'purchase_not_verified');
        throw new CommerceFault(503, 'play_unavailable');
      }
      if (method === 'POST') return;
      const reader = response.body?.getReader();
      if (!reader) throw new Error();
      let bytes = 0; const chunks = [];
      try {
        while (true) {
          const { value, done } = await reader.read(); if (done) break;
          bytes += value.length;
          if (bytes > 65536) throw new Error();
          chunks.push(value);
        }
      } finally { await reader.cancel().catch(() => {}); }
      return JSON.parse(Buffer.concat(chunks).toString('utf8'));
    } catch (error) {
      if (error instanceof CommerceFault) throw error;
      // Never expose OAuth, receipt, upstream response or URL to logs/client errors.
      throw new CommerceFault(503, 'play_unavailable');
    }
  }
  get(purchaseToken) { return this.call(`productsv2/tokens/${encodeURIComponent(purchaseToken)}`, 'GET'); }
  consume(productId, purchaseToken) {
    return this.call(`products/${encodeURIComponent(productId)}/tokens/${encodeURIComponent(purchaseToken)}:consume`, 'POST');
  }
}
