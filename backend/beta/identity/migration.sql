-- PRIVATE server directory. Run only after review on the selected backend.
-- Supabase roles must already exist. Never expose this schema through PostgREST.
begin;
create schema eronya_identity;
revoke all on schema eronya_identity from public, anon, authenticated;
grant usage on schema eronya_identity to service_role;

create table eronya_identity.public_ids (
  internal_key text primary key check (internal_key ~ '^[a-z][a-z0-9_-]{0,31}:[A-Za-z0-9_.-]{1,160}$'),
  public_id text not null unique check (public_id ~ '^[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{8}$'),
  created_at timestamptz not null default now()
);
create table eronya_identity.context_grants (
  viewer_key text not null references eronya_identity.public_ids(internal_key),
  target_key text not null references eronya_identity.public_ids(internal_key),
  context_id text not null check (context_id ~ '^[A-Za-z0-9_-]{1,128}$'),
  expires_at timestamptz not null,
  primary key (viewer_key,target_key,context_id)
);
create index context_grants_expiry on eronya_identity.context_grants(expires_at);
alter table eronya_identity.public_ids enable row level security;
alter table eronya_identity.context_grants enable row level security;
-- No client policies. No direct table access, even for the application role.
revoke all on all tables in schema eronya_identity from public, anon, authenticated, service_role;
alter default privileges in schema eronya_identity revoke all on tables from public, anon, authenticated, service_role;
alter default privileges in schema eronya_identity revoke execute on functions from public, anon, authenticated;

create function eronya_identity.reject_mapping_change() returns trigger
language plpgsql set search_path='' as $$
begin
  if TG_OP='DELETE' then raise exception 'immutable_public_id'; end if;
  if NEW.internal_key is distinct from OLD.internal_key or NEW.public_id is distinct from OLD.public_id
     or NEW.created_at is distinct from OLD.created_at then raise exception 'immutable_public_id'; end if;
  return NEW;
end;
$$;
create trigger immutable_mapping before update or delete on eronya_identity.public_ids
for each row execute function eronya_identity.reject_mapping_change();

-- candidate_id comes from the server CSPRNG. A public-ID collision raises 23505;
-- caller retries with a fresh candidate (maximum 16, matching the SQLite adapter).
-- Concurrent assignment of one internal account returns its winning stable ID.
create function eronya_identity.ensure_public_id(account_key text, candidate_id text) returns text
language plpgsql security definer set search_path='' as $$
declare result text;
begin
  if account_key is null or account_key !~ '^[a-z][a-z0-9_-]{0,31}:[A-Za-z0-9_.-]{1,160}$'
     or candidate_id is null or candidate_id !~ '^[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{8}$' then
    raise exception 'invalid_server_identity';
  end if;
  select public_id into result from eronya_identity.public_ids where internal_key=account_key;
  if result is not null then return result; end if;
  insert into eronya_identity.public_ids(internal_key,public_id) values(account_key,candidate_id)
    on conflict(internal_key) do nothing;
  select public_id into result from eronya_identity.public_ids where internal_key=account_key;
  return result;
end;
$$;

create function eronya_identity.grant_context(viewer text,target text,context text,expiry timestamptz) returns void
language plpgsql security definer set search_path='' as $$
begin
  if expiry is null or expiry<=pg_catalog.now() or expiry>pg_catalog.now()+interval '1 day'
     or context is null or context !~ '^[A-Za-z0-9_-]{1,128}$' then raise exception 'invalid_server_grant'; end if;
  insert into eronya_identity.context_grants(viewer_key,target_key,context_id,expires_at)
    values(viewer,target,context,expiry)
    on conflict(viewer_key,target_key,context_id) do update set expires_at=excluded.expires_at;
end;
$$;

-- Internal-only return value. HTTP adapters return ONLY {publicId}; do not
-- serialize this internal account key or publish these functions as client RPCs.
create function eronya_identity.lookup_granted(viewer text,handle text,context text) returns text
language sql stable security definer set search_path='' as $$
  select ids.internal_key from eronya_identity.public_ids ids
  join eronya_identity.context_grants access on access.target_key=ids.internal_key
  where access.viewer_key=viewer and ids.public_id=handle and access.context_id=context
    and access.expires_at>pg_catalog.now();
$$;
create function eronya_identity.revoke_context(context text) returns void
language sql security definer set search_path='' as $$
  delete from eronya_identity.context_grants where context_id=context;
$$;
create function eronya_identity.purge_expired_grants() returns void
language sql security definer set search_path='' as $$
  delete from eronya_identity.context_grants where expires_at<=pg_catalog.now();
$$;
revoke all on all functions in schema eronya_identity from public, anon, authenticated, service_role;
grant execute on function eronya_identity.ensure_public_id(text,text),
  eronya_identity.grant_context(text,text,text,timestamptz),
  eronya_identity.lookup_granted(text,text,text),
  eronya_identity.revoke_context(text),eronya_identity.purge_expired_grants() to service_role;
commit;
