import {DatabaseSync} from 'node:sqlite';
import {IdentityFault,generatePublicId,normalizePublicId,validInternalKey,validContext} from './public-id.mjs';

// Local test adapter. Real authentication and trusted grants live outside this store.
export class SQLiteIdentityStore {
  constructor(path=':memory:',{candidate=generatePublicId,now=Date.now}={}){
    this.candidate=candidate;this.now=now;this.db=new DatabaseSync(path);
    this.db.exec(`PRAGMA foreign_keys=ON; PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;
      CREATE TABLE IF NOT EXISTS public_ids (
        internal_key TEXT PRIMARY KEY NOT NULL CHECK(length(internal_key)<=193),
        public_id TEXT NOT NULL UNIQUE COLLATE BINARY CHECK(length(public_id)=8 AND public_id NOT GLOB '*[^ABCDEFGHJKLMNPQRSTUVWXYZ23456789]*'),
        created_at INTEGER NOT NULL
      );
      CREATE TABLE IF NOT EXISTS public_id_grants (
        viewer_key TEXT NOT NULL REFERENCES public_ids(internal_key),
        target_key TEXT NOT NULL REFERENCES public_ids(internal_key),
        context_id TEXT NOT NULL CHECK(length(context_id) BETWEEN 1 AND 128 AND context_id NOT GLOB '*[^ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_-]*'),
        expires_at INTEGER NOT NULL,
        PRIMARY KEY(viewer_key,target_key,context_id)
      );
      CREATE INDEX IF NOT EXISTS public_id_grants_expiry ON public_id_grants(expires_at);
      CREATE TRIGGER IF NOT EXISTS public_ids_no_update BEFORE UPDATE ON public_ids
        WHEN NEW.internal_key<>OLD.internal_key OR NEW.public_id<>OLD.public_id OR NEW.created_at<>OLD.created_at
        BEGIN SELECT RAISE(ABORT,'immutable_public_id'); END;
      CREATE TRIGGER IF NOT EXISTS public_ids_no_delete BEFORE DELETE ON public_ids
        BEGIN SELECT RAISE(ABORT,'immutable_public_id'); END;`);
  }
  transaction(fn){this.db.exec('BEGIN IMMEDIATE');try{const result=fn();this.db.exec('COMMIT');return result;}catch(error){this.db.exec('ROLLBACK');throw error;}}
  ensureId(internalKey){
    if(!validInternalKey(internalKey))throw new IdentityFault(401,'unauthorized');
    return this.transaction(()=>{
      const existing=this.db.prepare('SELECT public_id FROM public_ids WHERE internal_key=?').get(internalKey);
      if(existing)return existing.public_id;
      for(let attempt=0;attempt<16;attempt++){
        const candidate=this.candidate();
        if(normalizePublicId(candidate)!==candidate)throw new Error('invalid_server_id_candidate');
        const inserted=this.db.prepare('INSERT INTO public_ids(internal_key,public_id,created_at) VALUES(?,?,?) ON CONFLICT DO NOTHING RETURNING public_id').get(internalKey,candidate,this.now());
        if(inserted)return inserted.public_id;
      }
      throw new IdentityFault(503,'identity_allocation_unavailable');
    });
  }
  // Server-internal operation; never expose grant/revoke to ordinary clients.
  grant(viewerKey,targetKey,context,expiresAt){
    const now=this.now();
    if(!validInternalKey(viewerKey)||!validInternalKey(targetKey)||!validContext(context)||!Number.isSafeInteger(expiresAt)||expiresAt<=now||expiresAt>now+86_400_000)throw new Error('invalid_server_grant');
    this.db.prepare('INSERT INTO public_id_grants(viewer_key,target_key,context_id,expires_at) VALUES(?,?,?,?) ON CONFLICT(viewer_key,target_key,context_id) DO UPDATE SET expires_at=excluded.expires_at').run(viewerKey,targetKey,context,expiresAt);
  }
  lookupGranted(viewerKey,publicId,context,now){
    if(!validInternalKey(viewerKey)||normalizePublicId(publicId)!==publicId||!validContext(context)||!Number.isSafeInteger(now))return null;
    return this.db.prepare(`SELECT ids.internal_key FROM public_ids ids JOIN public_id_grants access
      ON access.target_key=ids.internal_key WHERE access.viewer_key=? AND ids.public_id=? AND access.context_id=? AND access.expires_at>?`).get(viewerKey,publicId,context,now)?.internal_key??null;
  }
  revokeContext(context){if(!validContext(context))throw new Error('invalid_context');return this.db.prepare('DELETE FROM public_id_grants WHERE context_id=?').run(context).changes;}
  purgeExpired(){return this.db.prepare('DELETE FROM public_id_grants WHERE expires_at<=?').run(this.now()).changes;}
  close(){this.db.close();}
}
