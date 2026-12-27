import { test } from "node:test";
import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { publish } from "./publish.mjs";

function release(id, previous) {
  const catalog = "releases/" + id + "/catalog.bin";
  const bytes = Buffer.from("catalog-" + id);
  const bundle = {path:"Android/shared-hash.bundle",bytes:Buffer.from("same asset")};
  return { previous, manifest:{schema:1, platform:"Android", channel:"internal", content:id, rules:"embedded-v1",
    minAppCode:2,maxAppCode:2,protocol:"v1",catalog,catalogSha256:createHash("sha256").update(bytes).digest("hex")},
    requiredBundles:[{path:bundle.path,size:bundle.bytes.length,sha256:createHash("sha256").update(bundle.bytes).digest("hex")}],
    files:[{path:catalog,bytes},bundle] };
}

test("An interrupted or corrupted update preserves the live revision and is recoverable",async () => {
  const blobs = new Map(), created = [];
  let active = null, corrupt = false;
  const transport = {
    async createIfAbsent(key, bytes) { if (!blobs.has(key)) { blobs.set(key,bytes); created.push(key); } },
    async readPublic(key) { return corrupt && key.endsWith("catalog.bin") ? Buffer.from("bad") : blobs.get(key); },
    async activate(previous, manifest) { assert.equal(previous,active); active=manifest.content; }
  };
  await publish(release("base",null),transport);
  assert.equal(created[0],"Android/shared-hash.bundle");
  corrupt=true;
  await assert.rejects(publish(release("update","base"),transport),/readback/);
  assert.equal(active,"base");
  corrupt=false;
  await publish(release("update","base"),transport);
  assert.equal(active,"update");
  await publish(release("base","update"),transport);
  assert.equal(active,"base");
  assert.equal(created.filter(key => key.endsWith(".bundle")).length,1);
});

test("Missing referenced bundle or private file stops before any upload",async () => {
  const incomplete = release("base",null);
  incomplete.requiredBundles.push({...incomplete.requiredBundles[0],path:"Android/missing.bundle"});
  await assert.rejects(publish(incomplete,{}),/Incomplete release inventory/);
  const extra = release("base",null);
  extra.files.push({path:"addressables_content_state.bin",bytes:Buffer.from("private")});
  await assert.rejects(publish(extra,{}),/Unexpected release object/);
});
