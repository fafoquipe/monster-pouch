import productsData from '../../../../Assets/resources/MonsterPouch/Economy/SaturnProducts.json' with { type: 'json' };
import { parseProducts, sha256 } from '../common.mjs';
import { CommerceService } from '../service.mjs';
import { createCommerceHandler } from '../http.mjs';
import { GooglePlayAdapter } from '../google-play.mjs';
import { createDurableLedger } from './sqlite.mjs';
import { createUgsAuthenticator } from './ugs-auth.mjs';
import { createPlayAccessTokenProvider } from './google-oauth.mjs';
import { CommerceJobs } from './jobs.mjs';

const routes = new Set(['/v1/commerce/wallet', '/v1/commerce/inventory',
  '/v1/commerce/spend', '/v1/commerce/google-play/verify']);
const objectName = 'commerce-ledger-v1'; // GLOBAL: a token cannot be credited in another player's DO.
const reply = (error, status) => Response.json({ error }, { status, headers: {
  'Cache-Control': 'no-store', 'X-Content-Type-Options': 'nosniff'
} });
export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (!routes.has(url.pathname)) return reply('not_found', 404);
    if (url.protocol !== 'https:') return reply('https_required', 400);
    if (env.HOST_READY !== 'true') return reply('commerce_unavailable', 503);
    const expected = ['/v1/commerce/wallet', '/v1/commerce/inventory'].includes(url.pathname) ? 'GET' : 'POST';
    if (url.search || request.method !== expected) return reply('invalid_method', 405);
    const auth = request.headers.get('authorization') ?? '';
    if (auth.length > 12288 || !/^Bearer [^\s]+$/.test(auth)) return reply('unauthorized', 401);
    // Cloudflare overwrites CF-Connecting-IP on public ingress. Overwrite our
    // internal hash header too: a caller cannot select another abuse bucket.
    const source = request.headers.get('cf-connecting-ip') ?? '';
    if (!/^[0-9a-fA-F:.]{3,64}$/.test(source)) return reply('client_source_unavailable', 503);
    const headers = new Headers(request.headers);
    headers.set('X-Moe-Edge-Source', sha256('commerce-abuse-v1\0' + source.toLowerCase()));
    // The historical commerce DO stays intact for reconciliation only. New public
    // operations MUST use the existing canonical room namespace and fixed object.
    // Missing explicit mode/binding fails closed; there is no paid-wallet fallback.
    if (env.CANONICAL_COMMERCE_MODE !== 'canonical-saturnkens-v1' || !env.CANONICAL_ROOMS)
      return reply('canonical_commerce_required', 503);
    try { return await env.CANONICAL_ROOMS.get(env.CANONICAL_ROOMS.idFromName('beta-fixed-v1')).fetch(new Request(request, { headers })); }
    catch { return reply('commerce_unavailable', 503); }
  },
  async scheduled(controller, env) {
    if (env.HOST_READY !== 'true') return;
    if (env.CANONICAL_COMMERCE_MODE === 'canonical-saturnkens-v1' && env.CANONICAL_ROOMS) {
      await env.CANONICAL_ROOMS.get(env.CANONICAL_ROOMS.idFromName('beta-fixed-v1')).fetch(
        new Request('https://internal.invalid/_canonical-commerce/tick', { method: 'POST' }));
    }
    // Preserve historical receipt jobs until any old paid-ledger migration is approved.
    // Private binding only. Public fetch rejects this path before reaching the DO.
    await env.COMMERCE.get(env.COMMERCE.idFromName(objectName)).fetch(
      new Request('https://internal.invalid/_scheduled', { method: 'POST' }));
  }
};

// Legacy fetch-style class keeps all identity verification inside the durable host.
// No public RPC accepts principal, account ID, grants, job cursors or admin flags.
export class CommerceDurableObject {
  constructor(ctx, env) { this.ctx = ctx; this.env = env; }
  initialize() {
    if (this.handle) return;
    const env = this.env, storage = this.ctx.storage;
    const encoded = env.LEDGER_ENCRYPTION_KEY_B64;
    if (typeof encoded !== 'string' || !/^[A-Za-z0-9+/]{43}=$/.test(encoded)) throw new Error('ledger_secret_required');
    const key = Buffer.from(encoded, 'base64');
    if (key.length !== 32 || key.toString('base64') !== encoded) throw new Error('ledger_secret_required');
    const authenticate = createUgsAuthenticator({ projectId: env.UGS_PROJECT_ID,
      environmentId: env.UGS_ENVIRONMENT_ID, environmentName: env.UGS_ENVIRONMENT_NAME });
    // Explicit barrier before every external request, including OAuth and consume.
    // Ledger credits/leases must be durable even when a process dies mid-network.
    const durableFetch = async (url, options) => { await storage.sync(); return fetch(url, options); };
    const accessTokenProvider = createPlayAccessTokenProvider({ clientEmail: env.PLAY_CLIENT_EMAIL,
      privateKeyPem: env.PLAY_PRIVATE_KEY_PEM, fetchImpl: durableFetch });
    const ledger = createDurableLedger(storage, key); key.fill(0);
    const play = new GooglePlayAdapter({ accessTokenProvider, fetchImpl: durableFetch });
    const service = new CommerceService({ ledger, products: parseProducts(productsData), play,
      enabled: env.PURCHASES_ENABLED === 'true',
      authoritativeSpendingReady: env.AUTHORITATIVE_SPENDING_READY === 'true',
      allowTestPurchases: env.ALLOW_TEST_PURCHASES === 'true',
      // Missing configuration stays sandbox-only. A reviewed production release
      // must explicitly opt out after real Google/Android validation is complete.
      requireTestPurchases: env.REQUIRE_TEST_PURCHASES !== 'false',
      // Missing/empty allowlist means no account may start QA purchases.
      testAccountBindings: (env.QA_ACCOUNT_BINDINGS || '').split(',').map(value => value.trim()).filter(Boolean) });
    this.jobs = new CommerceJobs({ db: ledger.db, transaction: fn => ledger.transaction(fn), service });
    this.handle = createCommerceHandler({ service, authenticate,
      // Unlinked users can read the disabled wallet but cannot spend the useful
      // commerce budget. The principal comes only from the server authenticator.
      takeWorkBudget: (account, principal) => principal.commerceLinked !== true || this.jobs.takeBudget('requests') });
  }
  async fetch(request) {
    if (this.env.HOST_READY !== 'true') return reply('commerce_unavailable', 503);
    try {
      this.initialize();
      const url = new URL(request.url);
      if (url.pathname === '/_scheduled' && request.method === 'POST' && !url.search)
        return Response.json(await this.jobs.tick(), { headers: { 'Cache-Control': 'no-store' } });
      if (!routes.has(url.pathname)) return reply('not_found', 404);
      if (!this.jobs.takeAbuseBudget(request.headers.get('X-Moe-Edge-Source'))) return reply('rate_limited', 429);
      return await this.handle(request);
    } catch { return reply('commerce_unavailable', 503); }
  }
}
