import { DatabaseSync } from 'node:sqlite';
import { emptyState,assertSnapshotCapacity,MAX_STATE_BYTES } from './coordinator.mjs';
export class SQLiteStore {
  constructor(path=':memory:',{maxStateBytes=MAX_STATE_BYTES}={}) { this.maxStateBytes=maxStateBytes;this.db=new DatabaseSync(path); this.db.exec('PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000; CREATE TABLE IF NOT EXISTS room_state (id INTEGER PRIMARY KEY CHECK(id=1), value TEXT NOT NULL)'); this.db.prepare('INSERT OR IGNORE INTO room_state VALUES(1,?)').run(JSON.stringify(emptyState())); }
  transaction(fn) {
    this.db.exec('BEGIN IMMEDIATE');
    try { const previous=this.db.prepare('SELECT value FROM room_state WHERE id=1').get().value;const state=JSON.parse(previous);const result=fn(state);const next=JSON.stringify(state);assertSnapshotCapacity(previous,next,this.maxStateBytes);if(next!==previous)this.db.prepare('UPDATE room_state SET value=? WHERE id=1').run(next);this.db.exec('COMMIT');return result; }
    catch(e) { this.db.exec('ROLLBACK');throw e; }
  }
  inspect() { return JSON.parse(this.db.prepare('SELECT value FROM room_state WHERE id=1').get().value); }
  close() { this.db.close(); }
}
