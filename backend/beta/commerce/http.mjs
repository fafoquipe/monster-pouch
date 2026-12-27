import { accountBinding, CommerceFault } from './common.mjs';

const WALLET = '/v1/commerce/wallet', VERIFY = '/v1/commerce/google-play/verify', INVENTORY = '/v1/commerce/inventory', SPEND = '/v1/commerce/spend';
async function boundedJson(request) {
  if (request.headers.get('content-type')?.split(';')[0].trim().toLowerCase() !== 'application/json')
    throw new CommerceFault(415, 'json_required');
  const reader = request.body?.getReader();
  if (!reader) throw new CommerceFault(400, 'invalid_receipt');
  const chunks = []; let size = 0;
  try {
    while (true) {
      const { done, value } = await reader.read(); if (done) break;
      size += value.length; if (size > 8192) throw new CommerceFault(413, 'receipt_too_large');
      chunks.push(value);
    }
    return JSON.parse(Buffer.concat(chunks).toString('utf8'));
  } catch (error) {
    if (error instanceof CommerceFault) throw error;
    throw new CommerceFault(400, 'invalid_receipt');
  } finally { await reader.cancel().catch(() => {}); }
}
export function createCommerceHandler({ service, authenticate, now = Date.now, takeWorkBudget } = {}) {
  if (!service || typeof authenticate !== 'function') throw new Error('verified_authenticator_required');
  if (takeWorkBudget !== undefined && typeof takeWorkBudget !== 'function') throw new Error('invalid_work_budget');
  const limits = new Map();
  return async request => {
    const url = new URL(request.url);
    if (![WALLET, VERIFY, INVENTORY, SPEND].includes(url.pathname)) return null;
    const response = (data, status = 200) => Response.json(data, { status,
      headers: { 'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff' } });
    try {
      if (url.search || request.method !== ([WALLET, INVENTORY].includes(url.pathname) ? 'GET' : 'POST'))
        throw new CommerceFault(405, 'invalid_method');
      if (!/^Bearer [^\s]+$/.test(request.headers.get('authorization') ?? '')) throw new CommerceFault(401, 'unauthorized');
      let principal;
      try { principal = await authenticate(request); } catch { throw new CommerceFault(401, 'unauthorized'); }
      const account = accountBinding(principal), time = now();
      for (const [key, value] of limits) if (value.until <= time) limits.delete(key);
      let limit = limits.get(account);
      if (!limit) {
        if (limits.size >= 1024) throw new CommerceFault(503, 'busy');
        limit = { until: time + 60000, count: 0 }; limits.set(account, limit);
      }
      if (++limit.count > 60) throw new CommerceFault(429, 'rate_limited');
      // Host-injected only, after identity verification. No client flag bypasses it.
      if (takeWorkBudget && takeWorkBudget(account, principal) !== true) throw new CommerceFault(503, 'daily_capacity_reached');
      if (url.pathname === WALLET) return response(service.wallet(principal));
      if (url.pathname === INVENTORY) return response(service.inventory(principal));
      const body = await boundedJson(request);
      return response(url.pathname === SPEND ? service.spend(principal, body) : await service.verify(principal, body));
    } catch (error) {
      return response({ error: error instanceof CommerceFault ? error.code : 'commerce_unavailable' },
        error instanceof CommerceFault ? error.status : 503);
    }
  };
}
