// Public read projection. No release-publisher credential or write RPC belongs in this worker.
export async function currentRelease(request, env, read = fetch) {
  const endpoint = new URL(request.url);
  const match = /^\/releases\/(internal|beta|play)\.json$/.exec(endpoint.pathname);
  if (!match) return null;
  const error = (message,status) => Response.json({error:message},{status,headers:{"Cache-Control":"no-store"}});
  if (request.method !== "GET" || endpoint.search) return error("invalid_request",400);
  let origin;
  try { origin = new URL(env.SUPABASE_URL); } catch { return error("release_unavailable",503); }
  if (origin.protocol !== "https:" || !origin.hostname.endsWith(".supabase.co") || origin.port ||
      origin.username || origin.password || !env.SUPABASE_PUBLISHABLE_KEY?.startsWith("sb_publishable_")) {
    return error("release_unavailable",503);
  }
  const rpc = new URL("/rest/v1/rpc/eronya_current_release",origin);
  rpc.searchParams.set("request_channel",match[1]);
  try {
    const result = await read(rpc,{method:"GET",headers:{apikey:env.SUPABASE_PUBLISHABLE_KEY},redirect:"manual"});
    if (!result.ok) return error("release_unavailable",503);
    const json = await result.text();
    if (new TextEncoder().encode(json).length > 65536) return error("release_unavailable",503);
    const manifest = JSON.parse(json);
    if (manifest?.schema !== 1 || manifest.channel !== match[1] || manifest.platform !== "Android") return error("no_compatible_release",503);
    return Response.json(manifest,{headers:{"Cache-Control":"no-cache"}});
  } catch { return error("release_unavailable",503); }
}
