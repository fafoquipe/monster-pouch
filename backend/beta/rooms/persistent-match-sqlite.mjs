import {DatabaseSync} from 'node:sqlite';
import {PersistentMatchStore} from './persistent-match-store.mjs';
export class MatchSQLiteStore extends PersistentMatchStore {
  constructor(path,options={}) {
    if(!path)throw Error('explicit_store_path_required');
    const db=new DatabaseSync(path);
    db.exec('PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000');
    // Cache compiled SQL only, never rows or bindings. Scope it to this connection
    // and bound it even if a future caller supplies many distinct statements.
    const statements=new Map();
    const prepare=sql=>{
      let statement=statements.get(sql);
      if(!statement){
        statement=db.prepare(sql);
        if(statements.size>=128)statements.delete(statements.keys().next().value);
        statements.set(sql,statement);
      }
      return statement;
    };
    const driver={rows:(sql,...args)=>prepare(sql).all(...args),exec:(sql,...args)=>prepare(sql).run(...args),atomic:fn=>{
      db.exec('BEGIN IMMEDIATE');try{const value=fn();db.exec('COMMIT');return value;}catch(e){db.exec('ROLLBACK');throw e;}
    }};
    super(driver,options);this.db=db;
  }
  close(){this.db.close();}
}
