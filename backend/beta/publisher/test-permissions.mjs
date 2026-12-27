import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { PGlite } from "@electric-sql/pglite";
const db = new PGlite();
const sql = (strings, ...values) => db.query(strings.reduce((s, part, i) => s + (i ? "$" + i : "") + part, ""), values);
try {
  await db.exec(`
    create role anon; create role authenticated;
    create schema storage;
    create table storage.objects(id integer primary key, bucket_id text not null);
    alter table storage.objects enable row level security;
    grant usage on schema storage to anon,authenticated;
    grant select,insert,update,delete on storage.objects to anon,authenticated;
    create policy unrelated on storage.objects for all using (true) with check (true);
    insert into storage.objects values (1,'eronya-content'),(2,'user-content');
  `);
  await db.exec(await readFile(new URL("migration.sql", import.meta.url), "utf8"));
  const manifest = (content) => JSON.stringify({ schema:1, platform:"Android", channel:"internal", content });
  const inventory = JSON.stringify([{path:"catalog.bin",size:123,sha256:"a".repeat(64)}]);
  const activate = (previous, next) => sql`select public.eronya_activate_release(${previous},${manifest(next)},${inventory})`;
  const current = async () => (await db.query("select public.eronya_current_release('internal') as m")).rows[0].m;
  await db.exec("set role eronya_release_publisher");
  await activate(null, "base");
  await activate(null, "base");
  await activate("base", "update");
  await assert.rejects(activate("base","race"), /release pointer changed/);
  await activate("update","base");
  let checks = 0;
  for (const role of ["anon", "authenticated"]) {
    await db.exec("reset role; set role " + role);
    assert.equal((await current()).content, "base"); checks++;
    await assert.rejects(activate("base","foreign"), /permission denied/); checks++;
    await assert.rejects(db.exec("update eronya_release.channels set revision='update'"), /permission denied/); checks++;
    await assert.rejects(db.exec("insert into storage.objects values(3,'eronya-content')"), /row-level security/); checks++;
    assert.equal((await db.query("delete from storage.objects where id=1 returning id")).rows.length,0); checks++;
    assert.equal((await db.query("update storage.objects set bucket_id='user-content' where id=1 returning id")).rows.length,0); checks++;
    await assert.rejects(db.exec("update storage.objects set bucket_id='eronya-content' where id=2"), /row-level security/); checks++;
    assert.equal((await db.query("select count(*)::int as n from storage.objects")).rows[0].n,2); checks++;
  }
  console.log(JSON.stringify({engine:"PGlite/PostgreSQL",roles:["anon","authenticated","eronya_release_publisher"],
    roleChecks:checks,activationRetry:true,staleActivationRejected:true,rollback:"base",hostedSupabase:false},null,2));
} finally { await db.close(); }
