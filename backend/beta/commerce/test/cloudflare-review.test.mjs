import test from 'node:test';
import assert from 'node:assert/strict';
import { mkdtempSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { CommerceLedger } from '../ledger.mjs';
import { CommerceService } from '../service.mjs';
import { CommerceFault, sha256 } from '../common.mjs';
import { CommerceJobs } from '../cloudflare/jobs.mjs';
import worker, { CommerceDurableObject } from '../cloudflare/worker.mjs';
import { createCommerceHandler } from '../http.mjs';
const account = 'synthetic-account';
const snapshot = (canceled = false) => ({ obfuscatedExternalAccountId: account,
  purchaseStateContext: { purchaseState: canceled ? 'CANCELLED' : 'PURCHASED' },
  productLineItem: [{ productId: 'moe.saturn.40', productOfferDetails: { quantity: 1,
    refundableQuantity: canceled ? 0 : 1, consumptionState: 'CONSUMPTION_STATE_YET_TO_BE_CONSUMED' } }] });
const open = (path = ':memory:') => new CommerceLedger({ path, allowMemoryForTests: true, encryptionKey: Buffer.alloc(32, 9) });
function seed(db, id, token, createdAt, consumed = false) {
  db.credit({ id, token, account, product: 'moe.saturn.40', amount: 40, now: createdAt });
  if (consumed) db.consumed(id, createdAt);
}
function compose(db, clock, play) {
  const service = new CommerceService({ ledger: db, products: new Map([['moe.saturn.40', 40]]), play, now: () => clock.time });
  return new CommerceJobs({ db: db.db, transaction: fn => db.transaction(fn), service, now: () => clock.time });
}
test('R1: permanent receipt failure cannot block later refunds; retry persists through real SQLite reopen', t => {
  return (async () => {
    const dir = mkdtempSync(join(tmpdir(), 'moe-review-')), path = join(dir, 'ledger.sqlite');
    t.after(() => rmSync(dir, { recursive: true, force: true }));
    let db = open(path), fail = true; const clock = { time: 1000 };
    const first = '0'.repeat(64), last = 'f'.repeat(64);
    seed(db, first, 'bad', 1, true); seed(db, last, 'refunded', 2, true);
    const play = { get: async token => {
      if (token === 'bad' && fail) throw new CommerceFault(422, 'purchase_not_verified');
      return snapshot(token === 'refunded'); }, consume: async () => {} };
    try {
      let jobs = compose(db, clock, play);
      assert.equal((await jobs.tick()).status, 'RETRY_PENDING');
      assert.equal(db.get(last).reversed, 1); assert.equal(db.balance(account), 40);
      let retry = db.db.prepare("SELECT * FROM host_receipt_retry WHERE purchase_id=? AND kind='reconcile'").get(first);
      assert.equal(retry.attempts, 1); assert.equal(retry.next_at, 901000);
      db.close(); db = open(path); clock.time = 901000; jobs = compose(db, clock, play);
      assert.equal(jobs.state('reconcile_cursor'), last);
      assert.equal((await jobs.tick()).status, 'RETRY_PENDING');
      retry = db.db.prepare("SELECT * FROM host_receipt_retry WHERE purchase_id=? AND kind='reconcile'").get(first);
      assert.equal(retry.attempts, 2); assert.equal(retry.next_at, 2701000);
      fail = false; clock.time = retry.next_at; jobs = compose(db, clock, play);
      assert.equal((await jobs.tick()).status, 'OK');
      assert.equal(db.db.prepare("SELECT attempts FROM host_receipt_retry WHERE purchase_id=? AND kind='reconcile'").get(first).attempts, 0);
      assert.equal(db.get(last).reversed, 1); assert.equal(db.balance(account), 40);
    } finally { db.close(); }
  })();
});
test('R1: two failed oldest consumes cannot starve later healthy receipts; lease still prevents duplicate tick', async t => {
  const db = open(); t.after(() => db.close()); const clock = { time: 1000 }, consumed = [];
  for (let i = 0; i < 4; i++) seed(db, String(i).repeat(64), i < 2 ? 'bad-' + i : 'healthy-' + i, i + 1);
  const play = { get: async token => { if (token.startsWith('bad')) throw new CommerceFault(422, 'purchase_not_verified'); return snapshot(); },
    consume: async (product, token) => { consumed.push(token); } };
  let jobs = compose(db, clock, play);
  assert.equal((await jobs.tick()).status, 'RETRY_PENDING');
  assert.equal((await jobs.tick()).status, 'SKIPPED');
  clock.time += 900000; jobs = compose(db, clock, play); await jobs.tick();
  assert.deepEqual(consumed, ['healthy-2', 'healthy-3']);
  assert.equal(db.get('2'.repeat(64)).consumed, 1); assert.equal(db.get('3'.repeat(64)).consumed, 1);
  assert.equal(db.get('0'.repeat(64)).reversed, 0); assert.equal(db.balance(account), 160);
});
function httpFixture(t) {
  const db = open(); t.after(() => db.close()); const clock = { time: 1000 };
  const jobs = new CommerceJobs({ db: db.db, transaction: fn => db.transaction(fn), service: {}, now: () => clock.time });
  const object = new CommerceDurableObject({}, { HOST_READY: 'true' }); object.jobs = jobs;
  const service = new CommerceService({ ledger: db, products: new Map([['moe.saturn.40', 40]]),
    play: { get: async () => snapshot(), consume: async () => {} }, enabled: true, authoritativeSpendingReady: true });
  object.handle = createCommerceHandler({ now: () => clock.time, service,
    authenticate: async request => {
      const token = request.headers.get('authorization');
      if (!['Bearer valid-synthetic', 'Bearer anonymous-synthetic'].includes(token)) throw Error('invalid');
      return { verified: true, issuer: 'synthetic-issuer', subject: token === 'Bearer valid-synthetic' ? 'linked-player' : 'anonymous-player',
        commerceLinked: token === 'Bearer valid-synthetic' };
    }, takeWorkBudget: (account, principal) => principal.commerceLinked !== true || jobs.takeBudget('requests') });
  const request = (token, source = 'a'.repeat(64)) => new Request('https://synthetic.invalid/v1/commerce/wallet', {
    headers: { Authorization: 'Bearer ' + token, 'X-Moe-Edge-Source': source } });
  return { db, jobs, clock, object, request };
}
test('R2: 500 unauthenticated requests do not exhaust daily useful work; no client linked header bypass', async t => {
  const f = httpFixture(t);
  for (let i = 0; i < 500; i++) {
    const request = f.request('invalid', sha256('synthetic-source-' + Math.floor(i / 100)));
    request.headers.set('X-Commerce-Linked', 'true');
    assert.equal((await f.object.fetch(request)).status, 401);
  }
  assert.equal(f.db.db.prepare('SELECT SUM(requests) AS n FROM host_budget').get().n, null);
  assert.equal((await f.object.fetch(f.request('valid-synthetic'))).status, 200);
  assert.equal(f.db.db.prepare('SELECT SUM(requests) AS n FROM host_budget').get().n, 1);
});
test('R2: abuse bucket is per edge source, survives reconstruction and expires after a minute', async t => {
  const f = httpFixture(t);
  for (let i = 0; i < 120; i++) assert.equal((await f.object.fetch(f.request('invalid'))).status, 401);
  f.object.jobs = new CommerceJobs({ db: f.db.db, transaction: fn => f.db.transaction(fn), service: {}, now: () => f.clock.time });
  assert.equal((await f.object.fetch(f.request('valid-synthetic'))).status, 429);
  assert.equal((await f.object.fetch(f.request('valid-synthetic', 'b'.repeat(64)))).status, 200);
  f.clock.time += 60000;
  assert.equal((await f.object.fetch(f.request('valid-synthetic'))).status, 200);
});
test('R2: verified but unlinked UGS principal cannot consume useful budget or unlock commerce', async t => {
  const f = httpFixture(t);
  for (let i = 0; i < 500; i++) {
    f.clock.time = 1000 + Math.floor(i / 50) * 60000;
    const request = f.request('anonymous-synthetic'); request.headers.set('X-Commerce-Linked', 'true');
    const response = await f.object.fetch(request);
    assert.equal(response.status, 200); assert.equal((await response.json()).purchasesEnabled, false);
  }
  const request = f.request('anonymous-synthetic');
  const denied = await f.object.fetch(new Request(request.url.replace('/wallet', '/inventory'), { headers: request.headers }));
  assert.equal(denied.status, 403);
  assert.equal(f.db.db.prepare('SELECT SUM(requests) AS n FROM host_budget').get().n, null);
  assert.equal((await f.object.fetch(f.request('valid-synthetic'))).status, 200);
  assert.equal(f.db.db.prepare('SELECT SUM(requests) AS n FROM host_budget').get().n, 1);
});
test('R2: authenticated daily cap remains 500 and resets only on next UTC day', async t => {
  const f = httpFixture(t);
  for (let i = 0; i < 500; i++) {
    f.clock.time = 1000 + Math.floor(i / 50) * 60000;
    assert.equal((await f.object.fetch(f.request('valid-synthetic'))).status, 200);
  }
  assert.equal((await f.object.fetch(f.request('valid-synthetic'))).status, 503);
  f.clock.time = 86400000;
  assert.equal((await f.object.fetch(f.request('valid-synthetic'))).status, 200);
});
test('R2: public router overwrites spoofed internal source header; no missing-source bypass', async () => {
  let forwarded;
  const env = { HOST_READY: 'true', CANONICAL_COMMERCE_MODE: 'canonical-saturnkens-v1',
    CANONICAL_ROOMS: { idFromName: name => {assert.equal(name,'beta-fixed-v1');return name;},
    get: () => ({ fetch: async request => { forwarded = request; return Response.json({ pass: true }); } }) } };
  const request = new Request('https://synthetic.invalid/v1/commerce/wallet', {
    headers: { Authorization: 'Bearer synthetic', 'CF-Connecting-IP': '192.0.2.1', 'X-Moe-Edge-Source': 'f'.repeat(64) } });
  const legacy=await worker.fetch(request, { HOST_READY:'true',COMMERCE:env.CANONICAL_ROOMS });
  assert.equal(legacy.status,503);
  assert.equal((await legacy.json()).error,'canonical_commerce_required');
  assert.equal(forwarded,undefined);
  assert.equal((await worker.fetch(request, env)).status, 200);
  assert.equal(forwarded.headers.get('X-Moe-Edge-Source'), sha256('commerce-abuse-v1\0' + '192.0.2.1'));
  request.headers.delete('CF-Connecting-IP');
  assert.equal((await worker.fetch(request, env)).status, 503);
});
