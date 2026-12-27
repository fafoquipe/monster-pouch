import { CommerceLedgerCore } from '../ledger-core.mjs';

// sql.exec cursors are always exhausted synchronously, before external I/O.
export function createSqliteDatabase(storage) {
  if (!storage?.sql || typeof storage.transactionSync !== 'function') throw new Error('sqlite_durable_object_required');
  const query = (sql, args) => storage.sql.exec(sql, ...args).toArray();
  return {
    exec(sql) { query(sql, []); },
    prepare(sql) { return {
      all(...args) { return query(sql, args); },
      get(...args) { return query(sql, args)[0]; },
      run(...args) {
        query(sql, args);
        // rowsWritten includes index updates, so it is NOT SQLite changes().
        return { changes: query('SELECT changes() AS n', [])[0].n };
      }
    }; },
    close() {} // The platform owns the lifetime of durable storage.
  };
}
export function createDurableLedger(storage, encryptionKey) {
  return new CommerceLedgerCore({ db: createSqliteDatabase(storage), encryptionKey,
    transaction: fn => storage.transactionSync(fn) });
}
