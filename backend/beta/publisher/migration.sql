begin;

create schema if not exists eronya_release;
revoke all on schema eronya_release from public, anon, authenticated;

create table eronya_release.revisions (
    id text primary key check (id ~ '^[a-z0-9][a-z0-9-]{0,63}$'),
    channel text not null check (channel in ('internal', 'beta', 'play')),
    manifest jsonb not null,
    inventory jsonb not null check (jsonb_typeof(inventory) = 'array' and jsonb_array_length(inventory) > 0),
    created_at timestamptz not null default now(),
    unique (channel, id),
    check (manifest->>'content' is not null and manifest->>'content' = id),
    check (manifest->>'channel' is not null and manifest->>'channel' = channel),
    check (manifest->>'platform' is not null and manifest->>'platform' = 'Android')
);
create table eronya_release.channels (
    channel text primary key,
    revision text not null,
    foreign key(channel, revision) references eronya_release.revisions(channel, id)
);
alter table eronya_release.revisions enable row level security;
alter table eronya_release.channels enable row level security;
revoke all on all tables in schema eronya_release from public, anon, authenticated;

create function public.eronya_current_release(request_channel text)
returns jsonb language sql stable security definer set search_path = '' as $$
    select r.manifest
    from eronya_release.channels c join eronya_release.revisions r on r.id = c.revision
    where c.channel = request_channel;
$$;
revoke all on function public.eronya_current_release(text) from public;
grant execute on function public.eronya_current_release(text) to anon, authenticated;

-- Dedicated database login assumes this role only in the publisher environment.
-- Storage uploader permissions are separately confined to the beta content bucket.
create role eronya_release_publisher nologin;
create function public.eronya_activate_release(expected_revision text, candidate jsonb, objects jsonb)
returns void language plpgsql security definer set search_path = '' as $$
declare
    next_id text := candidate->>'content';
    target_channel text := candidate->>'channel';
    previous text;
begin
    perform pg_catalog.pg_advisory_xact_lock(pg_catalog.hashtext('eronya-release-' || target_channel));
    select revision into previous from eronya_release.channels where channel = target_channel;
    insert into eronya_release.revisions (id, channel, manifest, inventory)
        values (next_id, target_channel, candidate, objects) on conflict (id) do nothing;
    if not exists (select 1 from eronya_release.revisions where id = next_id
                   and manifest = candidate and inventory = objects) then
        raise exception 'immutable revision conflict';
    end if;
    if previous = next_id then return; end if;
    if previous is distinct from expected_revision then raise exception 'release pointer changed'; end if;
    insert into eronya_release.channels (channel, revision) values (target_channel, next_id)
        on conflict (channel) do update set revision = excluded.revision;
end;
$$;
revoke all on function public.eronya_activate_release(text,jsonb,jsonb) from public, anon, authenticated;
grant execute on function public.eronya_activate_release(text,jsonb,jsonb) to eronya_release_publisher;

-- Compose with any existing permissive storage policies. Both old and new
-- bucket IDs are checked on UPDATE, including moves between buckets.
create policy eronya_content_no_insert on storage.objects as restrictive
    for insert to anon, authenticated with check (bucket_id <> 'eronya-content');
create policy eronya_content_no_update on storage.objects as restrictive
    for update to anon, authenticated using (bucket_id <> 'eronya-content')
    with check (bucket_id <> 'eronya-content');
create policy eronya_content_no_delete on storage.objects as restrictive
    for delete to anon, authenticated using (bucket_id <> 'eronya-content');
commit;
