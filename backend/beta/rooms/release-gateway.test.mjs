import test from "node:test";
import assert from "node:assert/strict";
import { currentRelease } from "./release-gateway.mjs";
test("Projects a release through the read-only RPC and drops client credentials",async () => {
  const request = new Request("https://example.test/releases/internal.json",{headers:{Authorization:"local-test-only"}});
  const response = await currentRelease(request,{SUPABASE_URL:"https://fixture.supabase.co",SUPABASE_PUBLISHABLE_KEY:"sb_publishable_fixture"},
    async (url, options) => {
      assert.equal(url.pathname,"/rest/v1/rpc/eronya_current_release");
      assert.equal(url.searchParams.get("request_channel"),"internal");
      assert.equal(options.method,"GET");assert.deepEqual(Object.keys(options.headers),["apikey"]);
      return Response.json({schema:1,platform:"Android",channel:"internal"});
    });
  assert.equal(response.status,200);
  assert.equal((await currentRelease(new Request(request,{method:"POST"}),{})).status,400);
  assert.equal((await currentRelease(request,{})).status,503);
});
