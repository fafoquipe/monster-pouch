import { createHash } from "node:crypto";

const digest = bytes => createHash("sha256").update(bytes).digest("hex");
const validPath = value => typeof value === "string" && value.length < 300 &&
  value.split("/").every(part => /^[a-zA-Z0-9_-][a-zA-Z0-9_.-]*$/.test(part));
const validRevision = value => typeof value === "string" && /^[a-z0-9][a-z0-9-]{0,63}$/.test(value);
const hashPattern = /^[a-f0-9]{64}$/;

// The transport supplies create-only storage, reads from the client-facing URL
// and the PostgreSQL compare-and-swap. No administrative HTTP endpoint in Unity.
export async function publish({ manifest, files, requiredBundles, previous }, transport) {
  if (Buffer.byteLength(JSON.stringify(manifest)) > 64 * 1024 || manifest.schema !== 1 || manifest.platform !== "Android" ||
      !["internal","beta","play"].includes(manifest.channel) ||
      ![manifest.content,manifest.rules].every(validRevision) ||
      typeof manifest.protocol !== "string" || !/^[a-zA-Z0-9._-]{1,100}$/.test(manifest.protocol) ||
      !Number.isSafeInteger(manifest.minAppCode) || !Number.isSafeInteger(manifest.maxAppCode) ||
      manifest.minAppCode < 1 || manifest.maxAppCode < manifest.minAppCode ||
      !validPath(manifest.catalog) || !manifest.catalog.startsWith("releases/" + manifest.content + "/") ||
      !/\.(bin|json)$/.test(manifest.catalog) || !hashPattern.test(manifest.catalogSha256)) {
    throw new Error("Invalid release manifest");
  }
  if (!Array.isArray(requiredBundles) || requiredBundles.length === 0) throw new Error("Missing private build inventory");
  const required = new Map();
  for (const row of requiredBundles) {
    if (!validPath(row.path) || !row.path.endsWith(".bundle") || !Number.isSafeInteger(row.size) ||
        row.size < 1 || !hashPattern.test(row.sha256) || required.has(row.path)) throw new Error("Invalid build inventory");
    required.set(row.path,row);
  }
  const inventory = [];
  const entries = new Map();
  for (const file of files) {
    if (!validPath(file.path) || entries.has(file.path) || !(file.bytes instanceof Uint8Array) ||
        !file.bytes.length || file.bytes.length > 50_000_000) throw new Error("Invalid release object");
    const size = file.bytes.length;
    const sha256 = digest(file.bytes);
    if (file.path !== manifest.catalog) {
      const expected = required.get(file.path);
      if (!expected || expected.sha256 !== sha256 || expected.size !== size) throw new Error("Unexpected release object");
    }
    entries.set(file.path, file);
    inventory.push({path:file.path,size,sha256});
  }
  const catalog = inventory.find(obj => obj.path === manifest.catalog);
  if (!catalog || catalog.size > 16 * 1024 * 1024 || catalog.sha256 !== manifest.catalogSha256) throw new Error("Missing, oversized or corrupt catalog");
  if (entries.size !== required.size + 1) throw new Error("Incomplete release inventory");
  inventory.sort((a,b) => a.path < b.path ? -1 : 1);
  const ordered = [...inventory.filter(o => o.path !== manifest.catalog),catalog];
  for (const object of ordered) {
    await transport.createIfAbsent(object.path, entries.get(object.path).bytes);
    const visible = await transport.readPublic(object.path);
    if (visible.byteLength !== object.size || digest(visible) !== object.sha256) {
      throw new Error("Public readback failed for " + object.path);
    }
  }
  await transport.activate(previous, manifest, inventory);
  return inventory;
}
