// Network work stays outside transactions. Retry state belongs to each receipt.
export class CommerceJobs {
  constructor({ db, transaction, service, now = Date.now }) {
    Object.assign(this, { db, transaction, service, now });
    db.exec(`CREATE TABLE IF NOT EXISTS host_state(key TEXT PRIMARY KEY,value TEXT NOT NULL) STRICT;
      CREATE TABLE IF NOT EXISTS host_budget(day INTEGER PRIMARY KEY,requests INTEGER NOT NULL,jobs INTEGER NOT NULL) STRICT;
      CREATE TABLE IF NOT EXISTS host_abuse(window INTEGER NOT NULL,source TEXT NOT NULL,count INTEGER NOT NULL,
        PRIMARY KEY(window,source)) STRICT;
      CREATE TABLE IF NOT EXISTS host_receipt_retry(purchase_id TEXT NOT NULL,kind TEXT NOT NULL,
        attempts INTEGER NOT NULL,next_at INTEGER NOT NULL,status TEXT NOT NULL,
        PRIMARY KEY(purchase_id,kind),CHECK(kind IN('fulfillment','reconcile'))) STRICT;`);
  }
  takeBudget(kind) {
    if (!['requests', 'jobs'].includes(kind)) throw new Error('invalid_budget_kind');
    return this.transaction(() => this.takeBudgetWithinTransaction(kind));
  }
  takeBudgetWithinTransaction(kind) {
    const day = Math.floor(this.now() / 86400000);
    this.db.prepare('DELETE FROM host_budget WHERE day<?').run(day - 1);
    this.db.prepare('INSERT OR IGNORE INTO host_budget VALUES(?,0,0)').run(day);
    const cap = kind === 'requests' ? 500 : 96;
    return this.db.prepare(`UPDATE host_budget SET ${kind}=${kind}+1 WHERE day=? AND ${kind}<?`).run(day, cap).changes === 1;
  }
  // Source is an edge-overwritten hash, never a body/JWT identity claim.
  takeAbuseBudget(source) {
    if (typeof source !== 'string' || !/^[a-f0-9]{64}$/.test(source)) return false;
    return this.transaction(() => {
      const window = Math.floor(this.now() / 60000);
      this.db.prepare('DELETE FROM host_abuse WHERE window<?').run(window - 1);
      this.db.prepare('INSERT OR IGNORE INTO host_abuse VALUES(?,?,0)').run(window, source);
      return this.db.prepare('UPDATE host_abuse SET count=count+1 WHERE window=? AND source=? AND count<120')
        .run(window, source).changes === 1;
    });
  }
  state(key) { return this.db.prepare('SELECT value FROM host_state WHERE key=?').get(key)?.value; }
  put(key, value) { this.db.prepare('INSERT INTO host_state VALUES(?,?) ON CONFLICT(key) DO UPDATE SET value=excluded.value').run(key, String(value)); }
  candidates(kind) {
    const extra = kind === 'fulfillment' ? 'AND p.consumed=0 AND p.next_attempt<=?' : '';
    const args = kind === 'fulfillment' ? [kind, this.now(), this.now()] : [kind, this.now()];
    return this.db.prepare(`SELECT p.id FROM purchases p LEFT JOIN host_receipt_retry r
      ON r.purchase_id=p.id AND r.kind=? WHERE p.reversed=0 AND COALESCE(r.next_at,0)<=? ${extra}
      ORDER BY COALESCE(r.next_at,0),p.created_at,p.id LIMIT 2`).all(...args);
  }
  record(id, kind, success) {
    this.transaction(() => {
      if (kind === 'fulfillment' && success) {
        this.db.prepare('DELETE FROM host_receipt_retry WHERE purchase_id=? AND kind=?').run(id, kind); return;
      }
      const previous = this.db.prepare('SELECT attempts FROM host_receipt_retry WHERE purchase_id=? AND kind=?').get(id, kind);
      const attempts = success ? 0 : Math.min(16, (previous?.attempts ?? 0) + 1);
      const delay = success ? 900000 : Math.min(21600000, 900000 * 2 ** (attempts - 1));
      this.db.prepare(`INSERT INTO host_receipt_retry VALUES(?,?,?,?,?) ON CONFLICT(purchase_id,kind)
        DO UPDATE SET attempts=excluded.attempts,next_at=excluded.next_at,status=excluded.status`)
        .run(id, kind, attempts, this.now() + delay, success ? 'OK' : 'RETRY_PENDING');
      // Preserve a diagnostic cursor; per-receipt next_at now schedules work.
      if (kind === 'reconcile' && success) this.put('reconcile_cursor', id);
    });
  }
  async tick() {
    const claimed = this.transaction(() => {
      if (Number(this.state('job_until') ?? 0) > this.now()) return false;
      if (!this.takeBudgetWithinTransaction('jobs')) return false;
      this.put('job_until', this.now() + 900000); return true;
    });
    if (!claimed) return { status: 'SKIPPED' };
    let pending = false, visited = 0;
    try {
      for (const { id } of this.candidates('fulfillment')) {
        let success = false;
        try {
          await this.service.fulfill(id);
          const row = this.service.ledger.get(id);
          success = row?.consumed === 1 || row?.reversed === 1;
        } catch { /* Durable retry below retains this receipt. */ }
        this.record(id, 'fulfillment', success); pending ||= !success;
      }
      for (const { id } of this.candidates('reconcile')) {
        let success = false;
        try { await this.service.reconcilePurchase(id); success = true; }
        catch { /* Lookup error never deletes or refunds a receipt. */ }
        this.record(id, 'reconcile', success); pending ||= !success; visited++;
      }
      const status = pending ? 'RETRY_PENDING' : 'OK';
      this.put('job_status', status); return { status, visited };
    } catch {
      this.put('job_status', 'RETRY_PENDING'); return { status: 'RETRY_PENDING', visited };
    }
  }
}
