import {DatabaseSync} from 'node:sqlite';
import {emptyMatchState,MatchFault} from './match-lifecycle.mjs';
// Local reference store, not a Supabase account ledger. Never resets on process restart.
export class MatchSQLiteStore {
  constructor(path,{maxBytes=4*1024*1024}={}) {
    if(!path)throw Error('explicit_store_path_required');
    this.maxBytes=maxBytes;this.db=new DatabaseSync(path);
    this.db.exec('PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000; CREATE TABLE IF NOT EXISTS match_lifecycle (id INTEGER PRIMARY KEY CHECK(id=1), value TEXT NOT NULL)');
    this.db.prepare('INSERT OR IGNORE INTO match_lifecycle VALUES(1,?)').run(JSON.stringify(emptyMatchState()));
  }
  transaction(fn) {
    this.db.exec('BEGIN IMMEDIATE');
    try {
      const old=this.db.prepare('SELECT value FROM match_lifecycle WHERE id=1').get().value;
      const s=JSON.parse(old);if(s.schema!==1)throw Error('unsupported_match_store');
      const result=fn(s),next=JSON.stringify(s);
      if(Buffer.byteLength(next)>this.maxBytes&&next.length>old.length)throw new MatchFault(503,'ledger_capacity');
      if(next!==old)this.db.prepare('UPDATE match_lifecycle SET value=? WHERE id=1').run(next);
      this.db.exec('COMMIT');return result;
    }catch(e){this.db.exec('ROLLBACK');throw e;}
  }
  close(){this.db.close();}
}
