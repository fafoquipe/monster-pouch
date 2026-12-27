import {emptyMatchState,MatchFault} from './match-lifecycle.mjs';
const encode=JSON.stringify, decode=JSON.parse;
const fail=code=>{throw new MatchFault(503,code);};
const equal=(a,b)=>encode(a)===encode(b);
// Both adapters execute these exact statements. No node imports in the DO graph.
export class PersistentMatchStore {
  constructor(driver,{maxBytes=4*1024*1024,maxRows=10000,maxDailyRowsWritten=80000,now=Date.now}={}) {
    this.driver=driver;this.maxBytes=maxBytes;this.maxRows=maxRows;this.depth=0;this.now=now;this.maxDailyRowsWritten=maxDailyRowsWritten;this.writeBudget=null;this.sizeCache=null;
    this.exec('CREATE TABLE IF NOT EXISTS pm_budget (id INTEGER PRIMARY KEY, reserved INTEGER NOT NULL)');
    for(const name of ['meta','accounts','matches','receipts','queue','preparation','bindings','commands','journals','verification','migration','quota'])
      this.exec(`CREATE TABLE IF NOT EXISTS pm_${name} (id TEXT PRIMARY KEY, value TEXT NOT NULL)`);
    this.atomic(()=>{
      if(!this.get('meta','lifecycle'))this.set('meta','lifecycle',{schema:1,observedAt:null,nextOrder:0});
      // Import historical JSON atomically, preserving IDs/policies/currencies/receipts.
      const legacy=this.rows("SELECT name FROM sqlite_master WHERE type='table' AND name='match_lifecycle'");
      if(legacy.length&&!this.get('migration','legacy-json-v1')) {
        const row=this.rows('SELECT value FROM match_lifecycle WHERE id=1')[0];
        if(row){const state=decode(row.value);if(state.schema!==1)fail('unsupported_match_store');this.writeState(state,emptyMatchState());}
        this.set('migration','legacy-json-v1',{source:'match_lifecycle',status:'preserved'});
      }
      if(this.rows("SELECT name FROM sqlite_master WHERE type='table' AND name='room_state'").length&&!this.get('migration','legacy-room-state-reviewed')){
        const row=this.rows('SELECT value FROM room_state WHERE id=1')[0],state=row?decode(row.value):null;
        if(state&&Object.keys(state.sessions??{}).length&&!this.get('migration','legacy-room-state-pending'))this.set('migration','legacy-room-state-pending',{status:'manual_canonical_mapping_required',sessions:Object.keys(state.sessions).length});
      }
    });
  }
  rows(sql,...args){return this.driver.rows(sql,...args);}
  exec(sql,...args){return this.driver.exec(sql,...args);}
  atomic(fn) {
    if(this.depth)return fn();
    return this.driver.atomic(()=>{this.depth++;try{return fn();}catch(e){this.writeBudget=null;this.sizeCache=null;throw e;}finally{this.depth--;}});
  }
  get(table,id){const row=this.rows(`SELECT value FROM pm_${this.table(table)} WHERE id=?`,id)[0];return row?decode(row.value):null;}
  // Existence is independent of JSON value (including persisted JSON null).
  has(table,id){return this.rows(`SELECT id FROM pm_${this.table(table)} WHERE id=?`,id).length!==0;}
  table(name){if(!['meta','accounts','matches','receipts','queue','preparation','bindings','commands','journals','verification','migration','quota'].includes(name))throw Error('invalid_table');return name;}
  entries(table){return this.rows(`SELECT id,value FROM pm_${this.table(table)} ORDER BY id`).map(r=>[r.id,decode(r.value)]);}
  set(table,id,value) {
    this.table(table);const json=encode(value),row=this.rows(`SELECT value FROM pm_${table} WHERE id=?`,id)[0],exists=row!==undefined,old=exists?decode(row.value):null;
    if(exists&&equal(old,value))return;
    if(['receipts','migration'].includes(table)&&exists)fail('immutable_record_conflict');
    const size=new TextEncoder().encode(json).byteLength;
    if(size>262144)fail('row_capacity');
    const delta=size-(exists?new TextEncoder().encode(encode(old)).byteLength:0),usage=this.usage();
    if((delta>0&&usage.bytes+delta>this.maxBytes)||(!exists&&usage.rows>=this.maxRows))fail('durable_storage_capacity');
    this.takeWriteBudget(exists?1:2);
    this.exec(`INSERT INTO pm_${table}(id,value) VALUES(?,?) ON CONFLICT(id) DO UPDATE SET value=excluded.value`,id,json);
    this.sizeCache={bytes:usage.bytes+delta,rows:usage.rows+(exists?0:1)};
  }
  // Reserve small blocks durably so hibernation/restart can only over-count unused
  // capacity. Conservative application guard, not a platform/account-wide meter.
  takeWriteBudget(cost){
    const day=Math.floor(this.now()/86400000);
    if(this.writeBudget?.day!==day||this.writeBudget.remaining<cost){
      const row=this.rows('SELECT reserved FROM pm_budget WHERE id=?',day)[0],reserved=Number(row?.reserved??0),block=64;
      if(reserved+block+1>this.maxDailyRowsWritten)fail('daily_sql_write_budget');
      this.exec('INSERT INTO pm_budget(id,reserved) VALUES(?,?) ON CONFLICT(id) DO UPDATE SET reserved=excluded.reserved',day,reserved+block+1);
      this.writeBudget={day,remaining:block};
    }
    this.writeBudget.remaining-=cost;
  }
  delete(table,id){this.table(table);const row=this.rows(`SELECT value FROM pm_${table} WHERE id=?`,id)[0];if(row===undefined)return;const old=decode(row.value),usage=this.usage();this.takeWriteBudget(2);this.exec(`DELETE FROM pm_${table} WHERE id=?`,id);this.sizeCache={rows:usage.rows-1,bytes:usage.bytes-new TextEncoder().encode(encode(old)).byteLength};}
  usage(){if(this.sizeCache)return {...this.sizeCache};let bytes=0,rows=0;for(const table of ['meta','accounts','matches','receipts','queue','preparation','bindings','commands','journals','verification','migration','quota']){const r=this.rows(`SELECT count(*) AS n,coalesce(sum(length(CAST(value AS BLOB))),0) AS bytes FROM pm_${table}`)[0];rows+=Number(r.n);bytes+=Number(r.bytes);}this.sizeCache={bytes,rows};return {...this.sizeCache};}
  transaction(fn) {
    return this.atomic(()=>{
      const state={...this.get('meta','lifecycle'),accounts:Object.fromEntries(this.entries('accounts')),matches:Object.fromEntries(this.entries('matches'))};
      const before=structuredClone(state),result=fn(state);this.writeState(state,before);return result;
    });
  }
  writeState(state,before) {
    if(state.schema!==1)fail('unsupported_match_store');
    for(const [id,a]of Object.entries(state.accounts))if(!equal(a,before.accounts[id]))this.set('accounts',id,a);
    for(const [id,m]of Object.entries(state.matches))if(!equal(m,before.matches[id])){
      if(m.result)this.set('receipts',id,m.result);
      this.set('matches',id,m);
    }
    if(Object.keys(before.accounts).some(id=>!Object.hasOwn(state.accounts,id)))fail('account_deletion_forbidden');
    if(Object.keys(before.matches).some(id=>!Object.hasOwn(state.matches,id)))fail('match_deletion_forbidden');
    this.set('meta','lifecycle',{schema:1,observedAt:state.observedAt,nextOrder:state.nextOrder});
  }
  archivedReceipt(id){return this.get('receipts',id);}
  recentReceipt(user){return this.entries('receipts').map(([,r])=>r).filter(r=>r.users.includes(user)).sort((a,b)=>b.finishedAt-a.finishedAt)[0]??null;}
  prune(now,{technicalMs=86400000,recentMs=3600000}={}) {
    return this.atomic(()=>{let removed=0;
      // Receipts are immutable. Reuse each lookup only for this synchronous
      // sweep, including a missing receipt; never keep stale absence across calls.
      const receipts=new Map();
      for(const [id,m]of this.entries('matches'))if(m.phase==='finished'&&m.result.finishedAt+recentMs<=now){this.delete('matches',id);removed++;}
      for(const table of ['commands','journals','preparation','bindings','verification'])for(const [key,value]of this.entries(table)){
        const id=value.matchId??key.split(':')[0];
        if(!receipts.has(id))receipts.set(id,this.get('receipts',id));
        const r=receipts.get(id);
        if(r&&r.finishedAt+technicalMs<=now){this.delete(table,key);removed++;}
      }
      const oldBudget=this.rows('SELECT id FROM pm_budget WHERE id<?',Math.floor(this.now()/86400000)-2);if(oldBudget.length){this.takeWriteBudget(oldBudget.length);this.exec('DELETE FROM pm_budget WHERE id<?',Math.floor(this.now()/86400000)-2);}
      return removed;
    });
  }
}
export function durableDriver(storage) {
  const metrics={statements:0,rowsRead:0,rowsWritten:0,transactions:0};
  const consume=(sql,args)=>{const cursor=storage.sql.exec(sql,...args),rows=[...cursor];metrics.statements++;metrics.rowsRead+=cursor.rowsRead;metrics.rowsWritten+=cursor.rowsWritten;return rows;};
  return {metrics,rows:(sql,...args)=>consume(sql,args),exec:(sql,...args)=>consume(sql,args),atomic:fn=>{metrics.transactions++;return storage.transactionSync(fn);}};
}
