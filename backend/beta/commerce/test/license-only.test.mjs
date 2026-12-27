import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { CommerceLedger } from '../ledger.mjs';
import { CommerceService } from '../service.mjs';
import { createCommerceModule } from '../index.mjs';
import { accountBinding, PACKAGE_NAME, sha256 } from '../common.mjs';

// Real SQLite + simulated Google; these cases do not prove a Google purchase.
const principal = { verified: true, commerceLinked: true, issuer: 'https://identity.example', subject: 'license-player' };
const products = new Map([['moe.saturn.40', 40]]);
const body = { packageName: PACKAGE_NAME, productId: 'moe.saturn.40', purchaseToken: 'synthetic-license-token' };
function fixture(t, context = { fopType: 'TEST' }, options = {}) {
  const dir = mkdtempSync(join(tmpdir(), 'moe-license-'));
  const ledger = new CommerceLedger({ path: join(dir, 'wallet.sqlite'), encryptionKey: Buffer.alloc(32, 7) });
  t.after(() => { ledger.close(); rmSync(dir, { recursive: true, force: true }); });
  const snapshot = { obfuscatedExternalAccountId: accountBinding(principal), testPurchaseContext: context,
    purchaseStateContext: { purchaseState: 'PURCHASED' }, productLineItem: [{ productId: 'moe.saturn.40',
      productOfferDetails: { quantity: 1, refundableQuantity: 1, consumptionState: 'CONSUMPTION_STATE_YET_TO_BE_CONSUMED' } }] };
  let consumes = 0, gets = 0;
  const play = { get: async () => { gets++; return structuredClone(snapshot); }, consume: async () => {
    consumes++; snapshot.productLineItem[0].productOfferDetails.consumptionState = 'CONSUMPTION_STATE_CONSUMED';
  } };
  const service = new CommerceService({ ledger, products, play, enabled: true,
    authoritativeSpendingReady: true, allowTestPurchases: true, requireTestPurchases: true, testAccountBindings: [accountBinding(principal)], ...options });
  return { dir, ledger, snapshot, service, consumes: () => consumes, gets: () => gets };
}
test('license-only rejects real and malformed Google contexts before credit or consume', async t => {
  for (const context of [null, {}, { fopType: 'FOP_TYPE_UNSPECIFIED' }, { fopType: 'REAL' }, 'TEST']) {
    const f = fixture(t, context);
    await assert.rejects(f.service.verify(principal, body), e => e.code === 'test_purchase_required');
    assert.equal(f.ledger.balance(accountBinding(principal)), 0);
    assert.equal(f.ledger.get(sha256(body.purchaseToken)), undefined);
    assert.equal(f.consumes(), 0);
  }
});
test('Google license snapshot credits once and consumes once across replay', async t => {
  const f = fixture(t);
  assert.equal((await f.service.verify(principal, body)).creditedSaturnkens, 40);
  assert.equal((await f.service.verify(principal, body)).creditedSaturnkens, 0);
  assert.equal(f.consumes(), 1);
  assert.equal(f.ledger.balance(accountBinding(principal)), 40);
});
test('license pending and cancelled never grant or consume', async t => {
  for (const [state, expected] of [['PENDING', 'PENDING'], ['CANCELLED', 'CANCELED']]) {
    const f = fixture(t); f.snapshot.purchaseStateContext.purchaseState = state;
    assert.equal((await f.service.verify(principal, body)).status, expected);
    assert.equal(f.ledger.balance(accountBinding(principal)), 0); assert.equal(f.consumes(), 0);
  }
});
test('license-only retains user binding and never accepts a client test flag', async t => {
  const f = fixture(t); f.snapshot.obfuscatedExternalAccountId = 'another-account';
  await assert.rejects(f.service.verify(principal, body), e => e.code === 'receipt_conflict');
  await assert.rejects(f.service.verify(principal, { ...body, testPurchaseContext: { fopType: 'TEST' } }), e => e.code === 'invalid_receipt');
  assert.equal(f.ledger.balance(accountBinding(principal)), 0); assert.equal(f.consumes(), 0);
});
test('license-only never bypasses disabled commerce or allow-test gates', async t => {
  for (const [options, code] of [[{ enabled: false }, 'purchases_disabled'],
    [{ authoritativeSpendingReady: false }, 'purchases_disabled'], [{ allowTestPurchases: false }, 'test_purchase_disallowed']]) {
    const f = fixture(t, { fopType: 'TEST' }, options);
    await assert.rejects(f.service.verify(principal, body), e => e.code === code);
    assert.equal(f.consumes(), 0); assert.equal(f.ledger.balance(accountBinding(principal)), 0);
  }
});
test('mode change preserves historical real purchase fulfillment and refund', async t => {
  const f = fixture(t, null);
  const id = sha256(body.purchaseToken), account = accountBinding(principal);
  f.ledger.credit({ id, account, product: body.productId, amount: 40, token: body.purchaseToken, now: 1 });
  await f.service.fulfill(id);
  assert.equal(f.consumes(), 1); assert.equal(f.ledger.get(id).consumed, 1);
  f.snapshot.productLineItem[0].productOfferDetails.refundableQuantity = 0;
  await f.service.reconcilePurchase(id); await f.service.reconcilePurchase(id);
  assert.equal(f.ledger.balance(account), 0); assert.equal(f.ledger.get(id).reversed, 1);
  assert.equal(f.ledger.db.prepare("SELECT COUNT(*) AS n FROM entries WHERE kind='REFUND'").get().n, 1);
});
test('Node composition forwards license-only configuration', async t => {
  const f = fixture(t), cataloguePath = join(f.dir, 'products.json');
  writeFileSync(cataloguePath, JSON.stringify({ Products: [{ ProductId: body.productId, Saturnkens: 40 }] }));
  const module = createCommerceModule({ databasePath: join(f.dir, 'composed.sqlite'), encryptionKey: Buffer.alloc(32, 7),
    authenticate: async () => principal, accessTokenProvider: async () => 'not-used', cataloguePath,
    enabled: true, authoritativeSpendingReady: true, allowTestPurchases: true, requireTestPurchases: true, testAccountBindings: [accountBinding(principal)] });
  try {
    assert.equal(module.service.requireTestPurchases, true);
    module.service.play.get = async () => ({ ...f.snapshot, testPurchaseContext: undefined });
    await assert.rejects(module.service.verify(principal, body), e => e.code === 'test_purchase_required');
  } finally { module.close(); }
});


test('QA gate closes wallet, verification and spending for another linked user before Google', async t => {
  const f = fixture(t), stranger = { ...principal, subject: 'not-on-qa-list' };
  assert.equal(f.service.wallet(principal).purchasesEnabled, true);
  assert.equal(f.service.wallet(stranger).purchasesEnabled, false);
  await assert.rejects(f.service.verify(stranger, body), e => e.code === 'purchases_disabled');
  assert.throws(() => f.service.spend(stranger, { offerId: 'map.lounge', requestId: '00000000-0000-4000-8000-000000000001' }),
    e => e.code === 'purchases_disabled');
  assert.equal(f.gets(), 0); assert.equal(f.consumes(), 0);
  assert.equal(f.ledger.balance(accountBinding(stranger)), 0);
});

test('empty or omitted QA allowlist stays closed even if both global commerce gates are open', async t => {
  for (const value of [[], undefined]) {
    const f = fixture(t, { fopType: 'TEST' }, { testAccountBindings: value });
    assert.equal(f.service.wallet(principal).purchasesEnabled, false);
    await assert.rejects(f.service.verify(principal, body), e => e.code === 'purchases_disabled');
    assert.equal(f.gets(), 0);
  }
});

test('QA allowlist rejects malformed configuration and cannot be supplied by the client', async t => {
  for (const value of [null, 'all', ['*'], ['player-id'], Array(21).fill('a'.repeat(64))])
    assert.throws(() => fixture(t, { fopType: 'TEST' }, { testAccountBindings: value }), /invalid_test_account_bindings/);
  const f = fixture(t);
  await assert.rejects(f.service.verify(principal, { ...body, testAccountBindings: [accountBinding(principal)] }),
    e => e.code === 'invalid_receipt');
  assert.equal(f.gets(), 0);
});

test('QA list is copied and does not trust a caller-provided account binding', async t => {
  const bindings = [accountBinding(principal)];
  const f = fixture(t, { fopType: 'TEST' }, { testAccountBindings: bindings });
  const stranger = { ...principal, subject: 'another-user', account: bindings[0] };
  bindings.push(accountBinding(stranger));
  assert.equal(f.service.wallet(stranger).purchasesEnabled, false);
  assert.equal(f.service.wallet(principal).purchasesEnabled, true);
  await assert.rejects(f.service.verify(stranger, body), e => e.code === 'purchases_disabled');
  assert.equal(f.gets(), 0);
});
