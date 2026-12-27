import test from 'node:test';
import assert from 'node:assert/strict';
import { DatabaseSync } from 'node:sqlite';
import { generateKeyPairSync, sign, verify, createPublicKey } from 'node:crypto';
import { mkdtempSync, rmSync, readFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { createDurableLedger } from '../cloudflare/sqlite.mjs';
import { CommerceJobs } from '../cloudflare/jobs.mjs';
import { createUgsAuthenticator, UGS_ISSUER } from '../cloudflare/ugs-auth.mjs';
import { createPlayAccessTokenProvider } from '../cloudflare/google-oauth.mjs';
import { fetchJson } from '../cloudflare/bounded-fetch.mjs';
import { GooglePlayAdapter } from '../google-play.mjs';
import { CommerceService } from '../service.mjs';
import { accountBinding, sha256 } from '../common.mjs';
import worker, { CommerceDurableObject } from '../cloudflare/worker.mjs';

// API CONTRACT DOUBLE ONLY. Executes real Node SQLite; does not emulate workerd
// durability/output gates, platform billing, remote isolation or Wrangler bundling.
class StorageContract {
  constructor(path = ':memory:') {
    this.db = new DatabaseSync(path); this.calls = [];
    this.sql = { exec: (sql, ...args) => {
      this.calls.push(sql);
      if (/\b(BEGIN|COMMIT|ROLLBACK)\b/i.test(sql)) throw new Error('transaction_sql_forbidden');
      let rows;
      if (sql.trim().split(';').filter(x => x.trim()).length > 1) { this.db.exec(sql); rows = []; }
      else rows = this.db.prepare(sql).all(...args);
      return { toArray: () => rows };
    } };
  }
  transactionSync(fn) {
    this.db.exec('BEGIN IMMEDIATE');
    try { const result = fn(); this.db.exec('COMMIT'); return result; }
    catch (error) { this.db.exec('ROLLBACK'); throw error; }
  }
  async sync() {}
  close() { this.db.close(); }
}
const principal = { verified: true, commerceLinked: true, issuer: UGS_ISSUER, subject: 'player-one' };
const account = accountBinding(principal), key = Buffer.alloc(32, 5);
function fixture(t, path) {
  const storage = new StorageContract(path), ledger = createDurableLedger(storage, key);
  t.after(() => { ledger.close(); storage.close(); });
  const credit = (token = 'purchase-one', amount = 40) => ledger.credit({ id: sha256(token), account,
    product: 'moe.saturn.40', amount, token, now: 100 });
  return { storage, ledger, credit };
}
test('DO adapter applies identical credit/spend/refund/debt rules atomically with no transaction SQL', t => {
  const f = fixture(t); f.credit();
  assert.equal(f.credit(), false);
  assert.equal(f.ledger.balance(account), 40);
  f.ledger.spend({ account, requestId: 'one', offerId: 'map.lounge', price: 20, entitlement: 'map:lounge', now: 101 });
  f.ledger.refund(sha256('purchase-one'), 102); f.ledger.refund(sha256('purchase-one'), 103);
  assert.equal(f.ledger.balance(account), 0); assert.equal(f.ledger.debt(account), 20);
  assert.deepEqual(f.ledger.inventory(account).entitlements, [{ id: 'map:lounge', active: false }]);
  f.credit('purchase-two'); assert.equal(f.ledger.balance(account), 20); assert.equal(f.ledger.debt(account), 0);
  assert.ok(!f.storage.calls.some(sql => /journal_mode|synchronous=|BEGIN|COMMIT|ROLLBACK/.test(sql)));
});
test('DO adapter uses changes(), not index row counts; duplicate claim fails and transaction rollback preserves balances', t => {
  const f = fixture(t); f.credit(); const id = sha256('purchase-one');
  assert.equal(f.ledger.claim(id, 200), true); assert.equal(f.ledger.claim(id, 201), false);
  assert.throws(() => f.ledger.transaction(() => { f.ledger.db.prepare('UPDATE wallets SET balance=0').run(); throw Error('rollback'); }));
  assert.equal(f.ledger.balance(account), 40);
  assert.throws(() => f.ledger.transaction(() => Promise.resolve()), /synchronous_ledger_transaction_required/);
});
test('DO contract storage reopens durable file; encrypted token and all receipt/entitlement uniqueness survive restart', t => {
  const dir = mkdtempSync(join(tmpdir(), 'moe-do-contract-')), path = join(dir, 'ledger.sqlite');
  t.after(() => rmSync(dir, { recursive: true, force: true }));
  let storage = new StorageContract(path), ledger = createDurableLedger(storage, key);
  ledger.credit({ id: 'receipt', account, product: 'moe.saturn.40', amount: 40, token: 'secret-receipt', now: 1 });
  ledger.close(); storage.close();
  storage = new StorageContract(path); ledger = createDurableLedger(storage, key);
  try {
    assert.equal(ledger.balance(account), 40); assert.equal(ledger.token(ledger.get('receipt')), 'secret-receipt');
    assert.ok(!ledger.get('receipt').token_box.includes('secret-receipt'));
    assert.throws(() => ledger.credit({ id: 'receipt', account: 'other', product: 'moe.saturn.40', amount: 40, token: 'x', now: 2 }), e => e.code === 'receipt_conflict');
  } finally { ledger.close(); storage.close(); }
});
test('interleaved DO receipt verification credits and consumes once with shared existing service', async t => {
  const f = fixture(t); let consumes = 0;
  const snapshot = { obfuscatedExternalAccountId: account, purchaseStateContext: { purchaseState: 'PURCHASED' },
    productLineItem: [{ productId: 'moe.saturn.40', productOfferDetails: { quantity: 1, refundableQuantity: 1,
      consumptionState: 'CONSUMPTION_STATE_YET_TO_BE_CONSUMED' } }] };
  const service = new CommerceService({ ledger: f.ledger, products: new Map([['moe.saturn.40', 40]]),
    play: { get: async () => { await Promise.resolve(); return snapshot; }, consume: async () => { consumes++; } },
    enabled: true, authoritativeSpendingReady: true });
  const body = { packageName: 'monsters_of_eronya.moe', productId: 'moe.saturn.40', purchaseToken: 'purchase' };
  const result = await Promise.all([service.verify(principal, body), service.verify(principal, body)]);
  assert.equal(result.reduce((sum, r) => sum + r.creditedSaturnkens, 0), 40);
  assert.equal(f.ledger.balance(account), 40); assert.equal(consumes, 1);
});
test('jobs keep durable lease, resume after host reconstruction and do not expose admin', async t => {
  const f = fixture(t); let time = 0;
  const options = { db: f.ledger.db, transaction: fn => f.ledger.transaction(fn), service: {}, now: () => time };
  let jobs = new CommerceJobs(options);
  assert.equal((await jobs.tick()).status, 'OK');
  assert.equal((await jobs.tick()).status, 'SKIPPED');
  time += 900000; jobs = new CommerceJobs(options);
  assert.equal((await jobs.tick()).status, 'OK');
  const response = await worker.fetch(new Request('https://commerce.example/_scheduled', { method: 'POST' }), { HOST_READY: 'true' });
  assert.equal(response.status, 404);
});
test('durable daily HTTP budget survives host reconstruction and rolls over in UTC', t => {
  const f = fixture(t); let time = 0;
  const options = { db: f.ledger.db, transaction: fn => f.ledger.transaction(fn), service: {}, now: () => time };
  let jobs = new CommerceJobs(options);
  for (let i = 0; i < 500; i++) assert.equal(jobs.takeBudget('requests'), true);
  jobs = new CommerceJobs(options); assert.equal(jobs.takeBudget('requests'), false);
  time += 86400000; assert.equal(jobs.takeBudget('requests'), true);
});

const pair = generateKeyPairSync('rsa', { modulusLength: 2048 });
const publicJwk = { ...pair.publicKey.export({ format: 'jwk' }), alg: 'RS256', use: 'sig', kid: 'test-key' };
const projectId = 'c600bc6a-62a6-4cf3-8dc2-9657e7c301a4', environmentId = '11111111-2222-3333-4444-555555555555';
const environmentName = 'production', now = 1700000000000;
const b64 = x => Buffer.from(JSON.stringify(x)).toString('base64url');
const claims = { iss: UGS_ISSUER, sub: 'player-one', project_id: projectId,
  aud: [`upid:${projectId}`, `envId:${environmentId}`, `envName:${environmentName}`], nbf: now / 1000 - 1, exp: now / 1000 + 3600 };
function jwt(changes = {}, header = {}) {
  const unsigned = b64({ alg: 'RS256', kid: 'test-key', typ: 'JWT', ...header }) + '.' + b64({ ...claims, ...changes });
  return unsigned + '.' + sign('RSA-SHA256', Buffer.from(unsigned), pair.privateKey).toString('base64url');
}
const request = token => new Request('https://commerce.example/v1/commerce/wallet', { headers: { Authorization: 'Bearer ' + token, 'X-Commerce-Linked': 'true' } });
function authFixture(overrides = {}) {
  const calls = [];
  const auth = createUgsAuthenticator({ projectId, environmentId, environmentName, now: () => now,
    fetchImpl: async (url, options) => {
      calls.push({ url, options });
      return Response.json(url.endsWith('jwks.json') ? { keys: [publicJwk] } : {
        id: 'player-one', disabled: false, externalIds: [{ providerId: 'google-play-games', externalId: 'real-platform-id' }]
      });
    }, ...overrides });
  return { auth, calls };
}
test('Workers fetch accepts fixed endpoints and rejects every redirect before contacting a second host', async () => {
  const calls=[];
  const fetchImpl=async (url,options)=>{
    calls.push([new URL(url).hostname,options.redirect]);
    return Response.redirect('https://never.invalid/',307);
  };
  await assert.rejects(fetchJson('https://fixed.example', {redirect:'follow'}, {fetchImpl}), /upstream_unavailable/);
  const adapter=new GooglePlayAdapter({accessTokenProvider:async ()=>'fixture',fetchImpl});
  for(const method of ['GET','POST'])
    await assert.rejects(adapter.call('test',method),e=>e.code==='play_unavailable');
  assert.deepEqual(calls,[['fixed.example','manual'],['androidpublisher.googleapis.com','manual'],['androidpublisher.googleapis.com','manual']]);
});
test('UGS signature, issuer, project and aud bind to exact environment; commerce link fetched from official API', async () => {
  const f = authFixture(), p = await f.auth(request(jwt()));
  assert.deepEqual(p, principal); assert.equal(f.calls.length, 2);
  assert.equal(f.calls[0].url, UGS_ISSUER + '/.well-known/jwks.json');
  assert.equal(f.calls[1].url, UGS_ISSUER + '/v1/users/player-one');
  assert.equal(f.calls[1].options.headers.ProjectId, projectId);
  await f.auth(request(jwt())); assert.equal(f.calls.length, 3, 'JWKS cached, link rechecked');
});
test('UGS rejects forged signature, issuer/audience/project/expiry, future nbf, none and untrusted key sources', async () => {
  const f = authFixture();
  for (const invalid of [jwt({ iss: 'evil' }), jwt({ aud: ['other'] }), jwt({ project_id: 'other' }),
    jwt({ exp: now / 1000 }), jwt({ nbf: now / 1000 + 1 }), jwt({}, { alg: 'none' }), jwt({}, { jku: 'https://evil' }),
    jwt({}, { crit: ['unknown'] }), jwt({ sub: '../../admin' }), jwt({ aud: [`upid:${projectId}`] })])
    await assert.rejects(f.auth(request(invalid)), e => e.code === 'unauthorized');
  const parts = jwt().split('.'); parts[1] = b64({ ...claims, commerceLinked: true, sub: 'forged' });
  await assert.rejects(f.auth(request(parts.join('.'))), e => e.code === 'unauthorized');
  assert.ok(f.calls.every(call => call.url.endsWith('jwks.json')), 'bad signature never queries player API');
});
test('UGS ignores client-linked claim/header, rejects mismatched/disabled player and never caches linkage', async () => {
  for (const player of [{ id: 'player-one', disabled: false, externalIds: [] },
    { id: 'player-one', disabled: false, externalIds: [{ providerId: 'anonymous', externalId: 'x' }] }]) {
    const f = authFixture({ fetchImpl: async url => Response.json(url.endsWith('jwks.json') ? { keys: [publicJwk] } : player) });
    assert.equal((await f.auth(request(jwt({ commerceLinked: true })))).commerceLinked, false);
  }
  for (const player of [{ id: 'other', disabled: false, externalIds: [] }, { id: 'player-one', disabled: true, externalIds: [] }]) {
    const f = authFixture({ fetchImpl: async url => Response.json(url.endsWith('jwks.json') ? { keys: [publicJwk] } : player) });
    await assert.rejects(f.auth(request(jwt())), e => e.code === 'unauthorized');
  }
});
test('UGS failed or missing JWKS closes auth and unknown-kid flood does not refetch per token', async () => {
  const f = authFixture(); await f.auth(request(jwt()));
  for (let i = 0; i < 3; i++) await assert.rejects(f.auth(request(jwt({}, { kid: 'unknown' + i }))));
  assert.equal(f.calls.filter(c => c.url.endsWith('jwks.json')).length, 1);
  assert.throws(() => createUgsAuthenticator({ projectId, environmentName }), /verified_ugs_project_and_environment_required/);
  const failed = authFixture({ fetchImpl: async () => new Response('private', { status: 500 }) });
  await assert.rejects(failed.auth(request(jwt())), e => e.message === 'unauthorized');
});
test('OAuth signs scoped server JWT, fixed token URL, concurrent refresh joins, cache and scope are bounded', async () => {
  let calls = 0;
  const provider = createPlayAccessTokenProvider({ clientEmail: 'commerce@example.iam.gserviceaccount.com',
    privateKeyPem: pair.privateKey.export({ format: 'pem', type: 'pkcs8' }), now: () => now,
    fetchImpl: async (url, options) => {
      calls++; assert.equal(url, 'https://oauth2.googleapis.com/token'); assert.equal(options.redirect, 'manual');
      const assertion = options.body.get('assertion').split('.'), payload = JSON.parse(Buffer.from(assertion[1], 'base64url'));
      assert.equal(payload.aud, url); assert.equal(payload.scope, 'https://www.googleapis.com/auth/androidpublisher');
      assert.equal(payload.exp - payload.iat, 3600);
      assert.ok(verify('RSA-SHA256', Buffer.from(assertion[0] + '.' + assertion[1]), pair.publicKey, Buffer.from(assertion[2], 'base64url')));
      return Response.json({ access_token: 'ephemeral-test-token', token_type: 'Bearer', expires_in: 3600 });
    } });
  const scope = { scope: 'https://www.googleapis.com/auth/androidpublisher' };
  assert.deepEqual(await Promise.all([provider(scope), provider(scope)]), ['ephemeral-test-token', 'ephemeral-test-token']);
  await provider(scope); assert.equal(calls, 1); await assert.rejects(provider({ scope: 'other' }));
});
test('OAuth errors are redacted and invalid upstream responses never become credentials', async () => {
  const provider = createPlayAccessTokenProvider({ clientEmail: 'commerce@example.iam.gserviceaccount.com',
    privateKeyPem: pair.privateKey.export({ format: 'pem', type: 'pkcs8' }),
    fetchImpl: async () => new Response('PRIVATE_SECRET', { status: 403 }) });
  await assert.rejects(provider({ scope: 'https://www.googleapis.com/auth/androidpublisher' }), e => e.message === 'oauth_unavailable');
});
test('bounded upstream request enforces deadline even when adapter ignores abort and rejects oversized stream', async () => {
  await assert.rejects(fetchJson('https://fixed.example', {}, { timeoutMs: 10, fetchImpl: async () => new Promise(() => {}) }), /upstream_unavailable/);
  await assert.rejects(fetchJson('https://fixed.example', {}, { maxBytes: 4, fetchImpl: async () => Response.json({ too: 'large' }) }), /upstream_unavailable/);
});
test('host disabled never accesses DO, secrets or network; HTTPS/method/auth/admin gates fail closed', async () => {
  const env = { HOST_READY: 'false', COMMERCE: { get() { throw Error('must not call'); } } };
  assert.equal((await worker.fetch(new Request('https://commerce.example/v1/commerce/wallet'), env)).status, 503);
  await worker.scheduled({}, env);
  env.HOST_READY = 'true';
  assert.equal((await worker.fetch(new Request('http://commerce.example/v1/commerce/wallet'), env)).status, 400);
  assert.equal((await worker.fetch(new Request('https://commerce.example/v1/commerce/spend'), env)).status, 405);
  assert.equal((await worker.fetch(new Request('https://commerce.example/v1/commerce/wallet'), env)).status, 401);
  const object = new CommerceDurableObject({}, { HOST_READY: 'true' });
  const failed = await object.fetch(request(jwt())); assert.equal(failed.status, 503);
  assert.equal((await failed.json()).error, 'commerce_unavailable');
  const config = JSON.parse(readFileSync(new URL('../cloudflare/wrangler.jsonc', import.meta.url)));
  // The read-only authenticated host was deployed separately; purchases stay closed.
  assert.equal(config.vars.HOST_READY, 'true'); assert.equal(config.vars.PURCHASES_ENABLED, 'false');
  assert.equal(config.vars.REQUIRE_TEST_PURCHASES, 'true');
  assert.equal(config.vars.QA_ACCOUNT_BINDINGS, '');
  assert.equal(config.vars.AUTHORITATIVE_SPENDING_READY, 'false');
});
