import { premiumMapOffers, spendInput, linkedAccount } from './offers.mjs';
import { accountBinding, CommerceFault, receiptInput, sha256 } from './common.mjs';

const CONSUMED = 'CONSUMPTION_STATE_CONSUMED';
const UNCONSUMED = 'CONSUMPTION_STATE_YET_TO_BE_CONSUMED';
export class CommerceService {
  constructor({ ledger, products, play, enabled = false, authoritativeSpendingReady = false,
    allowTestPurchases = false, requireTestPurchases = false, testAccountBindings = [], offers = premiumMapOffers, now = Date.now } = {}) {
    if (!ledger || !(products instanceof Map) || !products.size ||
        typeof play?.get !== 'function' || typeof play?.consume !== 'function')
      throw new Error('server_ledger_catalogue_and_play_required');
    Object.assign(this, { ledger, products: new Map(products), play, allowTestPurchases, requireTestPurchases, now });
    // Google licence status is only known after purchase. Restrict the sheet's
    // eligibility to explicitly selected, authenticated QA accounts beforehand.
    if (!Array.isArray(testAccountBindings) || testAccountBindings.length > 20 ||
        testAccountBindings.some(value => typeof value !== 'string' || !/^[a-f0-9]{64}$/.test(value)))
      throw new Error('invalid_test_account_bindings');
    this.testAccountBindings = new Set(testAccountBindings);
    this.offers = new Map(offers);
    for (const [id, offer] of this.offers) {
      if (typeof id !== 'string' || !Number.isSafeInteger(offer?.price) || offer.price < 1 ||
          typeof offer.entitlement !== 'string' || !/^map:[a-z-]+$/.test(offer.entitlement))
        throw new Error('invalid_server_offer');
    }
    // Host still owns public durable deployment, verified linked identity and jobs.
    this.purchasesEnabled = enabled === true && authoritativeSpendingReady === true;
  }
  mayPurchase(principal, account) {
    return this.purchasesEnabled && principal.commerceLinked === true &&
      (!this.requireTestPurchases || this.testAccountBindings.has(account));
  }
  wallet(principal) {
    const account = accountBinding(principal);
    return { paidSaturnkens: this.ledger.balance(account), obfuscatedAccountId: account,
      purchasesEnabled: this.mayPurchase(principal, account) };
  }
  inventory(principal) {
    const account = accountBinding(principal); linkedAccount(principal);
    return this.ledger.inventory(account);
  }
  spend(principal, body) {
    const account = accountBinding(principal); linkedAccount(principal);
    spendInput(body, this.offers);
    if (!this.mayPurchase(principal, account)) throw new CommerceFault(503, 'purchases_disabled');
    const offer = this.offers.get(body.offerId);
    return this.ledger.spend({ account, ...body, price: offer.price, entitlement: offer.entitlement, now: this.now() });
  }
  inspect(snapshot, account, product) {
    if (snapshot?.obfuscatedExternalAccountId !== account) throw new CommerceFault(409, 'receipt_conflict');
    const lines = snapshot.productLineItem;
    if (!Array.isArray(lines) || lines.length !== 1 || lines[0]?.productId !== product || !this.products.has(product))
      throw new CommerceFault(422, 'product_mismatch');
    if (snapshot.testPurchaseContext && !this.allowTestPurchases) throw new CommerceFault(422, 'test_purchase_disallowed');
    const state = snapshot.purchaseStateContext?.purchaseState;
    if (!['PURCHASED', 'PENDING', 'CANCELLED'].includes(state)) throw new CommerceFault(422, 'invalid_purchase_state');
    if (state !== 'PURCHASED') return { state };
    const offer = lines[0].productOfferDetails;
    // These four server-catalogued products are consumables, single quantity only.
    // Rental/preorder/multi-item/multi-quantity offers cannot buy these grants.
    if (!offer || offer.quantity !== 1 || ![0, 1].includes(offer.refundableQuantity) ||
        offer.rentOfferDetails || offer.preorderOfferDetails ||
        ![CONSUMED, UNCONSUMED].includes(offer.consumptionState))
      throw new CommerceFault(422, 'unsupported_purchase_offer');
    return { state, consumed: offer.consumptionState === CONSUMED, refunded: offer.refundableQuantity === 0 };
  }
  async verify(principal, body) {
    const account = accountBinding(principal);
    linkedAccount(principal);
    receiptInput(body, this.products);
    if (!this.mayPurchase(principal, account)) throw new CommerceFault(503, 'purchases_disabled');
    const { productId, purchaseToken } = body, id = sha256(purchaseToken);
    let row = this.ledger.get(id);
    if (row && (row.account !== account || row.product !== productId)) throw new CommerceFault(409, 'receipt_conflict');
    const snapshot = await this.play.get(purchaseToken);
    // Sandbox admission is based only on Google's authenticated response. Allowing
    // test purchases alone also allows real money purchases. Keep historical
    // fulfillment/refund jobs independent so a mode change cannot strand receipts.
    if (this.requireTestPurchases && snapshot?.testPurchaseContext?.fopType !== 'TEST')
      throw new CommerceFault(422, 'test_purchase_required');
    const checked = this.inspect(snapshot, account, productId);
    if (checked.state === 'CANCELLED' || checked.refunded || row?.reversed) {
      if (row && (checked.state === 'CANCELLED' || checked.refunded)) this.ledger.refund(id, this.now());
      return this.result(account, id, 'CANCELED', 0);
    }
    if (checked.state === 'PENDING') return this.result(account, id, 'PENDING', 0);
    if (checked.consumed && !row) throw new CommerceFault(409, 'already_consumed_without_ledger');
    const granted = this.ledger.credit({ id, account, product: productId,
      amount: this.products.get(productId), token: purchaseToken, now: this.now() });
    // credit() commits FULL synchronous SQLite before any consume call can happen.
    await this.fulfill(id);
    row = this.ledger.get(id);
    return this.result(account, id, row.reversed ? 'CANCELED' : 'CREDITED',
      granted && !row.reversed ? row.amount : 0);
  }
  result(account, id, status, creditedSaturnkens) {
    const row = this.ledger.get(id);
    return { status, creditedSaturnkens, paidSaturnkens: this.ledger.balance(account),
      fulfillment: status !== 'CREDITED' ? 'NONE' : row?.consumed ? 'CONSUMED' : 'RETRY_PENDING', purchaseId: id };
  }
  async fulfill(id) {
    if (!this.ledger.claim(id, this.now())) return;
    try {
      const row = this.ledger.get(id), token = this.ledger.token(row);
      const checked = this.inspect(await this.play.get(token), row.account, row.product);
      if (checked.state === 'CANCELLED' || checked.refunded) { this.ledger.refund(id, this.now()); return; }
      if (checked.state !== 'PURCHASED') return;
      if (!checked.consumed) await this.play.consume(row.product, token);
      this.ledger.consumed(id, this.now());
    } catch {
      // Durable row and 30-second lease remain. The host retries even if the app
      // never returns. Lost consume response is resolved by a fresh official GET.
    }
  }
  async retryFulfillment(limit = 50) {
    if (!Number.isInteger(limit) || limit < 1 || limit > 100) throw new Error('invalid_batch_limit');
    const rows = this.ledger.due(this.now(), limit);
    for (const row of rows) await this.fulfill(row.id);
    return { visited: rows.length };
  }
  // Server job only: no unauthenticated refund webhook or public mutation route.
  async reconcilePurchase(id) {
    if (!/^[a-f0-9]{64}$/.test(id)) throw new Error('invalid_purchase_id');
    const row = this.ledger.get(id);
    if (!row || row.reversed) return;
    const checked = this.inspect(await this.play.get(this.ledger.token(row)), row.account, row.product);
    if (checked.state === 'CANCELLED' || checked.refunded) this.ledger.refund(id, this.now());
  }
  // The host must persist the cursor and repeatedly sweep all credited purchases.
  async reconcilePurchases({ after = '', limit = 50 } = {}) {
    if (!/^[a-f0-9]{0,64}$/.test(after) || !Number.isInteger(limit) || limit < 1 || limit > 100)
      throw new Error('invalid_batch_limit');
    const rows = this.ledger.page(after, limit);
    for (const { id } of rows) {
      // Failures propagate: host must retry the same page, not advance past errors.
      await this.reconcilePurchase(id);
    }
    return { visited: rows.length, nextCursor: rows.length === limit ? rows.at(-1).id : null };
  }
}
