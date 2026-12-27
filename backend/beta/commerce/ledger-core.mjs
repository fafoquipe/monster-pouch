import { createCipheriv, createDecipheriv, randomBytes } from 'node:crypto';
import { CommerceFault } from './common.mjs';

export class CommerceLedgerCore {
  constructor({ db, transaction, encryptionKey }) {
    if (!db || typeof transaction !== 'function' || !Buffer.isBuffer(encryptionKey) || encryptionKey.length !== 32)
      throw new Error('durable_database_and_server_32_byte_key_required');
    this.key = Buffer.from(encryptionKey);
    this.db = db;
    this.transact = transaction;
    this.db.exec(`
      CREATE TABLE IF NOT EXISTS wallets(account TEXT PRIMARY KEY, balance INTEGER NOT NULL CHECK(balance>=0 AND balance<=9007199254740991)) STRICT;
      CREATE TABLE IF NOT EXISTS purchases(
        id TEXT PRIMARY KEY, account TEXT NOT NULL, product TEXT NOT NULL,
        amount INTEGER NOT NULL CHECK(amount>0), token_box TEXT NOT NULL,
        consumed INTEGER NOT NULL DEFAULT 0 CHECK(consumed IN(0,1)),
        reversed INTEGER NOT NULL DEFAULT 0 CHECK(reversed IN(0,1)),
        attempts INTEGER NOT NULL DEFAULT 0, next_attempt INTEGER NOT NULL DEFAULT 0,
        created_at INTEGER NOT NULL, updated_at INTEGER NOT NULL) STRICT;
      CREATE INDEX IF NOT EXISTS fulfillment_due ON purchases(consumed,reversed,next_attempt);
      CREATE TABLE IF NOT EXISTS entries(
        purchase_id TEXT NOT NULL, kind TEXT NOT NULL CHECK(kind IN('CREDIT','REFUND')),
        account TEXT NOT NULL, delta INTEGER NOT NULL, created_at INTEGER NOT NULL,
        PRIMARY KEY(purchase_id,kind)) STRICT;
      CREATE TABLE IF NOT EXISTS spend_orders(
        account TEXT NOT NULL, request_id TEXT NOT NULL, offer_id TEXT NOT NULL,
        entitlement TEXT NOT NULL, amount INTEGER NOT NULL CHECK(amount>=0),
        created_at INTEGER NOT NULL, PRIMARY KEY(account,request_id)) STRICT;
      CREATE TABLE IF NOT EXISTS entitlements(
        account TEXT NOT NULL, id TEXT NOT NULL, request_id TEXT NOT NULL,
        created_at INTEGER NOT NULL, PRIMARY KEY(account,id)) STRICT;`);
    // Additive migration: existing wallets/receipts remain intact. Debt never violates
    // the old nonnegative balance constraint and is never silently forgiven.
    this.transaction(() => {
      if (!this.db.prepare('PRAGMA table_info(wallets)').all().some(c => c.name === 'debt'))
        this.db.exec('ALTER TABLE wallets ADD COLUMN debt INTEGER NOT NULL DEFAULT 0 CHECK(debt>=0 AND debt<=9007199254740991)');
    });
  }
  close() { this.db.close(); this.key.fill(0); }
  transaction(fn) {
    return this.transact(() => {
      const value = fn();
      if (value && typeof value.then === 'function') throw new Error('synchronous_ledger_transaction_required');
      return value;
    });
  }
  seal(token, id) {
    const iv = randomBytes(12), cipher = createCipheriv('aes-256-gcm', this.key, iv);
    cipher.setAAD(Buffer.from(id));
    const encrypted = Buffer.concat([cipher.update(token, 'utf8'), cipher.final()]);
    return Buffer.concat([iv, cipher.getAuthTag(), encrypted]).toString('base64');
  }
  token(row) {
    const bytes = Buffer.from(row.token_box, 'base64');
    const cipher = createDecipheriv('aes-256-gcm', this.key, bytes.subarray(0, 12));
    cipher.setAAD(Buffer.from(row.id)); cipher.setAuthTag(bytes.subarray(12, 28));
    return Buffer.concat([cipher.update(bytes.subarray(28)), cipher.final()]).toString('utf8');
  }
  get(id) { return this.db.prepare('SELECT * FROM purchases WHERE id=?').get(id); }
  balance(account) { return this.db.prepare('SELECT balance FROM wallets WHERE account=?').get(account)?.balance ?? 0; }
  debt(account) { return this.db.prepare('SELECT debt FROM wallets WHERE account=?').get(account)?.debt ?? 0; }
  inventory(account) {
    const debtSaturnkens = this.debt(account);
    return { paidSaturnkens: this.balance(account), debtSaturnkens, spendingLocked: debtSaturnkens > 0,
      entitlements: this.db.prepare('SELECT id FROM entitlements WHERE account=? ORDER BY id').all(account)
        .map(row => ({ id: row.id, active: debtSaturnkens === 0 })) };
  }
  spend({ account, requestId, offerId, price, entitlement, now }) {
    return this.transaction(() => {
      const previous = this.db.prepare('SELECT * FROM spend_orders WHERE account=? AND request_id=?').get(account, requestId);
      if (previous) {
        if (previous.offer_id !== offerId) throw new CommerceFault(409, 'spend_conflict');
        return { status: 'ALREADY_APPLIED', requestId, offerId, debitedSaturnkens: previous.amount,
          entitlementId: previous.entitlement, ...this.inventory(account) };
      }
      if (this.debt(account) > 0) throw new CommerceFault(409, 'wallet_debt');
      const owned = this.db.prepare('SELECT 1 FROM entitlements WHERE account=? AND id=?').get(account, entitlement);
      const amount = owned ? 0 : price;
      if (this.balance(account) < amount) throw new CommerceFault(409, 'insufficient_funds');
      this.db.prepare('INSERT INTO spend_orders VALUES(?,?,?,?,?,?)').run(account, requestId, offerId, entitlement, amount, now);
      if (!owned) {
        this.db.prepare('UPDATE wallets SET balance=balance-? WHERE account=?').run(amount, account);
        this.db.prepare('INSERT INTO entitlements VALUES(?,?,?,?)').run(account, entitlement, requestId, now);
      }
      return { status: owned ? 'ALREADY_OWNED' : 'COMMITTED', requestId, offerId,
        debitedSaturnkens: amount, entitlementId: entitlement, ...this.inventory(account) };
    });
  }
  credit({ id, account, product, amount, token, now }) {
    return this.transaction(() => {
      const previous = this.get(id);
      if (previous) {
        if (previous.account !== account || previous.product !== product) throw new CommerceFault(409, 'receipt_conflict');
        return false;
      }
      this.db.prepare('INSERT INTO purchases(id,account,product,amount,token_box,created_at,updated_at) VALUES(?,?,?,?,?,?,?)')
        .run(id, account, product, amount, this.seal(token, id), now, now);
      const debt = this.debt(account), paid = Math.max(0, amount - debt), remainingDebt = Math.max(0, debt - amount);
      this.db.prepare('INSERT INTO wallets(account,balance,debt) VALUES(?,?,?) ON CONFLICT(account) DO UPDATE SET balance=balance+excluded.balance,debt=excluded.debt')
        .run(account, paid, remainingDebt);
      this.db.prepare("INSERT INTO entries VALUES(?,'CREDIT',?,?,?)").run(id, account, amount, now);
      return true;
    });
  }
  refund(id, now) {
    return this.transaction(() => {
      const row = this.get(id); if (!row || row.reversed) return;
      const available = this.balance(row.account);
      this.db.prepare('UPDATE wallets SET balance=?,debt=debt+? WHERE account=?')
        .run(Math.max(0, available-row.amount), Math.max(0, row.amount-available), row.account);
      this.db.prepare("INSERT INTO entries VALUES(?,'REFUND',?,?,?)").run(id, row.account, -row.amount, now);
      this.db.prepare('UPDATE purchases SET reversed=1,updated_at=? WHERE id=?').run(now, id);
    });
  }
  claim(id, now) {
    return this.db.prepare('UPDATE purchases SET attempts=attempts+1,next_attempt=?,updated_at=? WHERE id=? AND consumed=0 AND reversed=0 AND next_attempt<=?')
      .run(now + 30000, now, id, now).changes === 1;
  }
  consumed(id, now) { this.db.prepare('UPDATE purchases SET consumed=1,updated_at=? WHERE id=? AND reversed=0').run(now, id); }
  due(now, limit = 50) {
    return this.db.prepare('SELECT id FROM purchases WHERE consumed=0 AND reversed=0 AND next_attempt<=? ORDER BY created_at,id LIMIT ?').all(now, limit);
  }
  page(after = '', limit = 50) {
    return this.db.prepare('SELECT id FROM purchases WHERE reversed=0 AND id>? ORDER BY id LIMIT ?').all(after, limit);
  }
}
