import { createServer } from "node:http";
import { readFile, appendFile } from "node:fs/promises";
import path from "node:path";
import { createHash } from "node:crypto";
import { publish } from "./publish.mjs";

// Local, read-only object fixture. Only files enumerated in a build's public
// inventory are routable. A control file in the QA workspace selects the release.
const [artifacts, evidence] = process.argv.slice(2);
const releases = new Map(), objects = new Map();
for (const version of ["full","update-01"]) {
  const directory = path.join(artifacts,"releases",version);
  const meta = JSON.parse(await readFile(path.join(directory,"metadata.json"),"utf8"));
  const prefix = "/eronya-pilot/" + meta.baseId + "/Android/";
  const root = path.join(directory,"publication",...prefix.split("/").filter(Boolean));
  const catalogRecord = meta.publicationFiles.find(o => /(^|\/)catalog_[^/]+\.(bin|json)$/i.test(o.path));
  if (!catalogRecord) throw new Error("Missing remote catalog");
  const revision = version === "full" ? "android-pilot-1" : "android-pilot-2";
  const catalog = "releases/" + revision + "/catalog" + path.extname(catalogRecord.path);
  const requiredBundles = meta.activeBundles.map(row => ({path:prefix.slice(1)+row.path.replaceAll("\\","/"),
    size:row.bytes,sha256:row.sha256.toLowerCase()}));
  const active = new Set(requiredBundles.map(row => row.path));
  const files = [];
  for (const file of meta.publicationFiles) {
    const bytes = await readFile(path.join(root,file.path));
    if (createHash("sha256").update(bytes).digest("hex") !== file.sha256.toLowerCase()) throw new Error("Hash mismatch");
    const key = prefix.slice(1) + file.path.replaceAll("\\","/");
    if (active.has(key)) files.push({path:key,bytes});
    if (file.path === catalogRecord.path) files.push({path:catalog,bytes});
  }
  const manifest = {schema:1,platform:"Android",channel:"internal",minAppCode:2,maxAppCode:2,
    protocol:"mp-2026-10-27-v20-eronya-rules",rules:"embedded-v1",content:revision,catalog,
    catalogSha256:catalogRecord.sha256.toLowerCase()};
  await publish({manifest,requiredBundles,files,previous:version==="full"?null:"android-pilot-1"},{
    async createIfAbsent(key,data) { if (!objects.has("/"+key)) objects.set("/"+key,data); },
    async readPublic(key) { return objects.get("/"+key); },
    async activate(previous,value) { if (previous && previous!==releases.get("full")?.content) throw new Error("Stale revision"); releases.set(version,value); }
  });
}
const log = path.join(evidence,"http.ndjson");
createServer(async (req,res) => {
  try {
    const mode = (await readFile(path.join(evidence,"qa-mode.txt"),"utf8")).trim();
    const release = releases.get(mode === "full" || mode === "warm" ? "full" : "update-01");
    let status = 200;
    let bytes = objects.get(req.url);
    if (req.url === "/active.json") bytes = Buffer.from(JSON.stringify(mode === "app" ? {...release,minAppCode:3,maxAppCode:3} : release));
    if (mode === "offline") {status=503;bytes=Buffer.alloc(0);}
    if (!bytes || !["HEAD","GET"].includes(req.method)) { status=404; bytes=Buffer.alloc(0); }
    res.writeHead(status,{"Content-Length":bytes.length,"Cache-Control":"no-store"});
    res.end(req.method === "HEAD" ? undefined : bytes);
    await appendFile(log,JSON.stringify({mode,path:req.url,status,bytes:req.method==="GET"?bytes.length:0})+"\n");
  } catch { if (!res.headersSent) res.writeHead(500); res.end(); }
}).listen(8765,"127.0.0.1");
