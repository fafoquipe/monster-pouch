import { DatabaseSync } from 'node:sqlite';
import { CommerceLedgerCore } from './ledger-core.mjs';

// Preserve the existing Node API; Workers imports only ledger-core.mjs.
export class CommerceLedger extends CommerceLedgerCore {
  constructor({ path, encryptionKey, allowMemoryForTests = false }) {
    if (!path || (path === ':memory:' && !allowMemoryForTests) ||
        !Buffer.isBuffer(encryptionKey) || encryptionKey.length !== 32)
      throw new Error('durable_path_and_server_32_byte_key_required');
    const db = new DatabaseSync(path);
    try {
      db.exec('PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL; PRAGMA busy_timeout=5000;');
      super({ db, encryptionKey, transaction: fn => {
        db.exec('BEGIN IMMEDIATE');
        try { const result = fn(); db.exec('COMMIT'); return result; }
        catch (error) { db.exec('ROLLBACK'); throw error; }
      } });
    } catch (error) { db.close(); throw error; }
  }
}
