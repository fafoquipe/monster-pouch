import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync, writeFileSync, existsSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { Worker } from 'node:worker_threads';
import { CommerceLedger } from '../ledger.mjs';
import { CommerceService } from '../service.mjs';
import { GooglePlayAdapter } from '../google-play.mjs';
import { createCommerceHandler } from '../http.mjs';
import { createCommerceModule } from '../index.mjs';
import { PACKAGE_NAME, accountBinding, loadProducts, sha256 } from '../common.mjs';

const principal = { verified: true, commerceLinked: true, issuer: 'https://identity.example', subject: 'player-a' };
const other = { ...principal, subject: 'player-b' };
const products = new Map([['moe.saturn.40', 40], ['moe.saturn.110', 110], ['moe.saturn.240', 240], ['moe.saturn.520', 520]]);
const key = Buffer.alloc(32, 9);
const input = (token = 'purchase-token') => ({ packageName: PACKAGE_NAME, productId: 'moe.saturn.40', purchaseToken: token });
const snapshot = (p = principal) => ({
  obfuscatedExternalAccountId: accountBinding(p),
  purchaseStateContext: { purchaseState: 'PURCHASED' },
  acknowledgementState: 'ACKNOWLEDGEMENT_STATE_PENDING',
  productLineItem: [{ productId: 'moe.saturn.40', productOfferDetails: {
    quantity: 1, refundableQuantity: 1, consumptionState: 'CONSUMPTION_STATE_YET_TO_BE_CONSUMED' } }]
});
function fixture(t, options = {}) {
  const dir = mkdtempSync(join(tmpdir(), 'moe-commerce-'));
  const ledger = new CommerceLedger({ path: join(dir, 'wallet.sqlite'), encryptionKey: key });
  t.after(() => { try { ledger.close(); } catch {} rmSync(dir, { recursive: true, force: true }); });
  let current = snapshot(), time = 1700000000000, consumes = 0, getFails = false, consumeFails = false;
  const play = {
    async get() { if (getFails) throw new Error('upstream private URL/token'); return structuredClone(current); },
    async consume() {
      assert.equal(ledger.balance(accountBinding(principal)), 40, 'credit must already be committed');
      consumes++; if (consumeFails) throw new Error('network');
      current.productLineItem[0].productOfferDetails.consumptionState = 'CONSUMPTION_STATE_CONSUMED';
    }
  };
  const service = new CommerceService({ ledger, products, play, enabled: true, authoritativeSpendingReady: true,
    now: () => time, ...options });
  return { dir, ledger, service, play, set: value => current = value, snapshot: () => current,
    clock: () => time += 31000, getFails: value => getFails = value, consumeFails: value => consumeFails = value,
    consumes: () => consumes };
}
const rejectsCode = (promise, code) => assert.rejects(promise, error => error.code === code);

test('catalogue reads Unity format, rejects duplicates and invalid grant', t => {
  const f = fixture(t), path = join(f.dir, 'products.json');
  writeFileSync(path, JSON.stringify({ Products: [...products].map(([ProductId, Saturnkens]) => ({ ProductId, Saturnkens })) }));
  assert.deepEqual(loadProducts(path), products);
  writeFileSync(path, JSON.stringify({ Products: [{ ProductId: 'moe.saturn.40', Saturnkens: -40 }] }));
  assert.throws(() => loadProducts(path));
});
test('host composition loads real-format catalogue and remains disabled by default', t => {
  const f = fixture(t), path = join(f.dir, 'products.json');
  writeFileSync(path, JSON.stringify({ Products: [...products].map(([ProductId, Saturnkens]) => ({ ProductId, Saturnkens })) }));
  const module = createCommerceModule({ databasePath: join(f.dir, 'composed.sqlite'), encryptionKey: key,
    cataloguePath: path, authenticate: async () => principal, accessTokenProvider: async () => 'not-used' });
  try { assert.equal(module.service.wallet(principal).purchasesEnabled, false); }
  finally { module.close(); }
  assert.throws(() => createCommerceModule({}), /verified_authenticator_required/);
});
test('production gates need enabled AND authoritative spending, wallet still authenticates', async t => {
  for (const options of [{ enabled: false }, { authoritativeSpendingReady: false }]) {
    const f = fixture(t, options);
    assert.equal(f.service.wallet(principal).purchasesEnabled, false);
    await rejectsCode(f.service.verify(principal, input()), 'purchases_disabled');
    assert.equal(f.ledger.balance(accountBinding(principal)), 0);
  }
});
test('credit, same-account replay, wallet, encrypted token and double callback', async t => {
  const f = fixture(t);
  const first = await f.service.verify(principal, input());
  assert.equal(first.creditedSaturnkens, 40); assert.equal(first.fulfillment, 'CONSUMED');
  const results = await Promise.all([f.service.verify(principal, input()), f.service.verify(principal, input())]);
  assert.ok(results.every(result => result.creditedSaturnkens === 0 && result.paidSaturnkens === 40));
  assert.equal(f.consumes(), 1);
  assert.equal(f.ledger.db.prepare('SELECT COUNT(*) AS n FROM entries').get().n, 1);
  assert.ok(!f.ledger.get(sha256('purchase-token')).token_box.includes('purchase-token'));
  assert.equal(f.ledger.token(f.ledger.get(sha256('purchase-token'))), 'purchase-token');
  assert.deepEqual(f.service.wallet(principal), { paidSaturnkens: 40, obfuscatedAccountId: accountBinding(principal), purchasesEnabled: true });
});
test('cross-account replay is rejected and never consumes or grants twice', async t => {
  const f = fixture(t); await f.service.verify(principal, input());
  await rejectsCode(f.service.verify(other, input()), 'receipt_conflict');
  assert.equal(f.service.wallet(other).paidSaturnkens, 0); assert.equal(f.consumes(), 1);
});
test('wrong or missing Google account binding cannot buy credit', async t => {
  const f = fixture(t);
  for (const value of [accountBinding(other), undefined]) {
    const s = snapshot(); s.obfuscatedExternalAccountId = value; f.set(s);
    await rejectsCode(f.service.verify(principal, input()), 'receipt_conflict');
  }
  assert.equal(f.ledger.balance(accountBinding(principal)), 0); assert.equal(f.consumes(), 0);
});
test('client quantity/price/userId, wrong package and product are rejected', async t => {
  const f = fixture(t);
  for (const body of [ { ...input(), userId: 'admin' }, { ...input(), quantity: 100 },
    { ...input(), price: 0 }, { ...input(), packageName: 'monsters_of_eronya.moe.devbuild' },
    { ...input(), productId: 'moe.saturn.999' } ]) await rejectsCode(f.service.verify(principal, body), 'invalid_receipt');
  const s = snapshot(); s.productLineItem[0].productId = 'moe.saturn.110'; f.set(s);
  await rejectsCode(f.service.verify(principal, input()), 'product_mismatch');
});
test('pending/cancelled cannot credit or consume, pending may later succeed', async t => {
  const f = fixture(t);
  for (const [state, expected] of [['PENDING', 'PENDING'], ['CANCELLED', 'CANCELED']]) {
    const s = snapshot(); s.purchaseStateContext.purchaseState = state; f.set(s);
    assert.equal((await f.service.verify(principal, input())).status, expected);
    assert.equal(f.ledger.balance(accountBinding(principal)), 0); assert.equal(f.consumes(), 0);
  }
  f.set(snapshot()); assert.equal((await f.service.verify(principal, input())).paidSaturnkens, 40);
});
test('unknown/multi-item/rental/preorder/quantity/refund/consumed/test purchases fail closed', async t => {
  const f = fixture(t);
  const modifications = [
    s => s.purchaseStateContext.purchaseState = 'UNKNOWN',
    s => s.productLineItem.push(structuredClone(s.productLineItem[0])),
    s => s.productLineItem[0].productOfferDetails.rentOfferDetails = {},
    s => s.productLineItem[0].productOfferDetails.preorderOfferDetails = {},
    s => s.productLineItem[0].productOfferDetails.quantity = 2,
    s => delete s.productLineItem[0].productOfferDetails.quantity,
    s => s.productLineItem[0].productOfferDetails.consumptionState = 'UNKNOWN',
    s => s.testPurchaseContext = { fopType: 'TEST' },
    s => s.productLineItem[0].productOfferDetails.consumptionState = 'CONSUMPTION_STATE_CONSUMED'
  ];
  for (const modify of modifications) {
    const s = snapshot(); modify(s); f.set(s);
    await assert.rejects(f.service.verify(principal, input()));
  }
  const s = snapshot(); s.productLineItem[0].productOfferDetails.refundableQuantity = 0; f.set(s);
  assert.equal((await f.service.verify(principal, input())).status, 'CANCELED');
  assert.equal(f.ledger.balance(accountBinding(principal)), 0); assert.equal(f.consumes(), 0);
});
test('verification network failure leaves no grant and supports retry', async t => {
  const f = fixture(t); f.getFails(true);
  await assert.rejects(f.service.verify(principal, input()));
  assert.equal(f.ledger.balance(accountBinding(principal)), 0); assert.equal(f.consumes(), 0);
  f.getFails(false); assert.equal((await f.service.verify(principal, input())).creditedSaturnkens, 40);
});
test('failed consume stays credited with durable retry and no second credit', async t => {
  const f = fixture(t); f.consumeFails(true);
  const result = await f.service.verify(principal, input());
  assert.equal(result.fulfillment, 'RETRY_PENDING'); assert.equal(result.paidSaturnkens, 40);
  f.clock(); f.consumeFails(false); assert.equal((await f.service.retryFulfillment()).visited, 1);
  assert.equal((await f.service.verify(principal, input())).fulfillment, 'CONSUMED');
  assert.equal(f.ledger.balance(accountBinding(principal)), 40);
});
test('failed SQLite grant rolls back entries/outbox/wallet and never consumes', async t => {
  const f = fixture(t);
  f.ledger.db.exec("CREATE TRIGGER fail_entry BEFORE INSERT ON entries BEGIN SELECT RAISE(ABORT,'disk failure fixture'); END");
  await assert.rejects(f.service.verify(principal, input()));
  assert.equal(f.ledger.balance(accountBinding(principal)), 0); assert.equal(f.consumes(), 0);
  assert.equal(f.ledger.get(sha256('purchase-token')), undefined);
  f.ledger.db.exec('DROP TRIGGER fail_entry');
  assert.equal((await f.service.verify(principal, input())).creditedSaturnkens, 40);
});
test('refund reconciliation reverses once; sweep retry cannot duplicate debit', async t => {
  const f = fixture(t); await f.service.verify(principal, input());
  f.snapshot().productLineItem[0].productOfferDetails.refundableQuantity = 0;
  assert.equal((await f.service.reconcilePurchases()).visited, 1);
  await f.service.reconcilePurchases();
  assert.equal(f.service.wallet(principal).paidSaturnkens, 0);
  assert.equal(f.ledger.db.prepare('SELECT COUNT(*) AS n FROM entries').get().n, 2);
  assert.equal((await f.service.verify(principal, input())).status, 'CANCELED');
});
test('cancel after credit before fulfillment reverses and stops consume', async t => {
  const f = fixture(t); f.consumeFails(true); await f.service.verify(principal, input());
  f.snapshot().purchaseStateContext.purchaseState = 'CANCELLED'; f.clock();
  await f.service.retryFulfillment();
  assert.equal(f.service.wallet(principal).paidSaturnkens, 0); assert.equal(f.consumes(), 1);
});
test('real process exit after durable commit and after remote consume recovers', async t => {
  for (const mode of ['before-consume', 'after-consume']) {
    const f = fixture(t); f.ledger.close();
    const child = spawnSync(process.execPath, [fileURLToPath(new URL('./crash-child.mjs', import.meta.url)), f.dir, mode], { encoding: 'utf8' });
    assert.equal(child.status, 91, child.stderr);
    const ledger = new CommerceLedger({ path: join(f.dir, 'wallet.sqlite'), encryptionKey: key });
    try {
      assert.equal(ledger.balance(accountBinding(principal)), 40);
      const s = snapshot(); if (existsSync(join(f.dir, 'remote-consumed'))) s.productLineItem[0].productOfferDetails.consumptionState = 'CONSUMPTION_STATE_CONSUMED';
      let count = 0;
      const play = { get: async () => s, consume: async () => { count++; } };
      const service = new CommerceService({ ledger, products, play, enabled: true, authoritativeSpendingReady: true, now: () => Date.now() + 60000 });
      await service.retryFulfillment();
      assert.equal(ledger.get(sha256('purchase-token')).consumed, 1);
      assert.equal(ledger.balance(accountBinding(principal)), 40);
      assert.equal(count, mode === 'after-consume' ? 0 : 1);
    } finally { ledger.close(); }
  }
});
test('HTTP authenticator mandatory; forged body identity cannot impersonate', async t => {
  const f = fixture(t); assert.throws(() => createCommerceHandler({ service: f.service }));
  const handler = createCommerceHandler({ service: f.service, authenticate: async request => {
    if (request.headers.get('authorization') !== 'Bearer verified-token') throw new Error();
    return principal;
  } });
  const req = (path, opts = {}) => new Request('https://api.example' + path, opts);
  assert.equal((await handler(req('/v1/commerce/wallet'))).status, 401);
  assert.equal((await handler(req('/v1/commerce/wallet', { headers: { authorization: 'Bearer forged' } }))).status, 401);
  const wallet = await handler(req('/v1/commerce/wallet', { headers: { authorization: 'Bearer verified-token' } }));
  assert.equal(wallet.status, 200); assert.equal(wallet.headers.get('cache-control'), 'no-store');
  const result = await handler(req('/v1/commerce/google-play/verify', { method: 'POST', headers: {
    authorization: 'Bearer verified-token', 'content-type': 'application/json' }, body: JSON.stringify({ ...input(), userId: 'player-b' }) }));
  assert.equal(result.status, 400); assert.equal(f.consumes(), 0);
  const insecure = createCommerceHandler({ service: f.service, authenticate: async () => ({ issuer: 'x', subject: 'y' }) });
  assert.equal((await insecure(req('/v1/commerce/wallet', { headers: { authorization: 'Bearer any' } }))).status, 401);
});
test('HTTP bounds, methods, content type and account rate limit', async t => {
  const f = fixture(t), handler = createCommerceHandler({ service: f.service, authenticate: async () => principal });
  const req = (path, method = 'GET', body, type = 'application/json') => new Request('https://api.example' + path, {
    method, headers: { authorization: 'Bearer valid', 'content-type': type }, ...(body === undefined ? {} : { body }) });
  assert.equal(await handler(req('/other')), null);
  assert.equal((await handler(req('/v1/commerce/wallet?x=1'))).status, 405);
  assert.equal((await handler(req('/v1/commerce/google-play/verify', 'POST', '{}', 'text/plain'))).status, 415);
  assert.equal((await handler(req('/v1/commerce/google-play/verify', 'POST', 'x'.repeat(9000)))).status, 413);
  assert.equal((await handler(req('/v1/commerce/google-play/verify', 'POST', '{'))).status, 400);
  for (let i = 0; i < 60; i++) await handler(req('/v1/commerce/wallet'));
  assert.equal((await handler(req('/v1/commerce/wallet'))).status, 429);
});
test('REST adapter fixed package, official v2 get and postconsume, OAuth server scope', async () => {
  const calls = [], scopes = [];
  const play = new GooglePlayAdapter({ accessTokenProvider: async value => { scopes.push(value.scope); return 'server-oauth'; }, fetchImpl: async (url, options) => {
    calls.push({ url, ...options });
    return options.method === 'GET' ? Response.json(snapshot()) : new Response(null, { status: 204 });
  } });
  await play.get('token/+?'); await play.consume('moe.saturn.40', 'token/+?');
  assert.ok(calls[0].url.endsWith('/monsters_of_eronya.moe/purchases/productsv2/tokens/token%2F%2B%3F'));
  assert.ok(calls[1].url.endsWith('/products/moe.saturn.40/tokens/token%2F%2B%3F:consume'));
  assert.equal(calls[1].method, 'POST'); assert.equal(calls[1].body, undefined);
  assert.ok(scopes.every(scope => scope === 'https://www.googleapis.com/auth/androidpublisher'));
  assert.equal(calls[0].headers.Authorization, 'Bearer server-oauth');
});
test('REST redacts Google errors, missing permissions, timeout and oversized responses', async () => {
  for (const response of [new Response('PRIVATE_TOKEN', { status: 403 }), new Response('PRIVATE_TOKEN', { status: 503 }),
    new Response('x'.repeat(70000)), new Response('invalid-json')]) {
    const play = new GooglePlayAdapter({ accessTokenProvider: async () => 'oauth', fetchImpl: async () => response });
    await rejectsCode(play.get('private-token'), 'play_unavailable');
  }
  const play = new GooglePlayAdapter({ accessTokenProvider: async () => 'oauth', fetchImpl: async () => new Response('', { status: 404 }) });
  await rejectsCode(play.get('private-token'), 'purchase_not_verified');
  const timed = new GooglePlayAdapter({ timeoutMs: 5, accessTokenProvider: async () => 'oauth', fetchImpl: async (url, options) =>
    new Promise((resolve, reject) => { const timer = setTimeout(resolve, 100);
      options.signal.addEventListener('abort', () => { clearTimeout(timer); reject(options.signal.reason); }); }) });
  await rejectsCode(timed.get('private-token'), 'play_unavailable');
});
test('two independent SQLite writers serialize same token and cross-account races', async t => {
  for (const competingAccount of [accountBinding(principal), accountBinding(other)]) {
    const f = fixture(t), barrier = new SharedArrayBuffer(4), gate = new Int32Array(barrier);
    const tasks = [accountBinding(principal), competingAccount].map(account => {
      const worker = new Worker(new URL('./race-worker.mjs', import.meta.url), { workerData: {
        path: join(f.dir, 'wallet.sqlite'), account, barrier } });
      return { worker, ready: new Promise((resolve, reject) => {
        worker.once('message', resolve); worker.once('error', reject);
      }), result: new Promise((resolve, reject) => {
        worker.on('message', message => { if (message !== 'ready') resolve(message); }); worker.once('error', reject);
      }), exit: new Promise((resolve, reject) => { worker.once('exit', code => code ? reject(new Error(`worker exit ${code}`)) : resolve()); }) };
    });
    await Promise.all(tasks.map(task => task.ready)); Atomics.store(gate, 0, 1); Atomics.notify(gate, 0, 2);
    const results = await Promise.all(tasks.map(task => task.result));
    await Promise.all(tasks.map(task => task.exit));
    assert.equal(results.filter(result => result.granted === true).length, 1);
    assert.equal(f.ledger.db.prepare('SELECT SUM(balance) AS n FROM wallets').get().n, 40);
    assert.equal(f.ledger.db.prepare('SELECT COUNT(*) AS n FROM entries').get().n, 1);
    if (competingAccount !== accountBinding(principal)) assert.equal(results.filter(result => result.error === 'receipt_conflict').length, 1);
  }
});
test('all four grants come only from server catalogue, wallet is account isolated', async t => {
  const f = fixture(t);
  const play = {
    get: async token => { const s = snapshot(); s.productLineItem[0].productId = token; return s; },
    consume: async () => {}
  };
  const service = new CommerceService({ ledger: f.ledger, products, play, enabled: true, authoritativeSpendingReady: true });
  for (const [productId, grant] of products) {
    const result = await service.verify(principal, { packageName: PACKAGE_NAME, productId, purchaseToken: productId });
    assert.equal(result.creditedSaturnkens, grant);
  }
  assert.equal(service.wallet(principal).paidSaturnkens, 910);
  assert.equal(service.wallet(other).paidSaturnkens, 0);
});
