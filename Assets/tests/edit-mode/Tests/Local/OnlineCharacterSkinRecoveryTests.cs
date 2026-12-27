// Independent regression cases accepted by root; execution recorded separately.
// These three NUnit cases describe the expected corrected behavior and expose
// two defects by source-level reasoning on the captured production SHA.
using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MonsterPouch.Local.Tests
{
    public sealed class OnlineCharacterSkinRecoveryTests
    {
        const string Brol="skin:brol-decorated",Wudo="skin:wudo-nutcracker";
        sealed class FrozenIdentity : IOnlineMatchResolverIdentity
        {
            // Mirrors EronyaOnlineUgsSession: the session's ID does not mutate
            // when the global UGS account or authentication profile changes.
            public string PlayerId => "FrozenSkinFixture";
            public bool Current=true;
            public Task<string> AccessTokenAsync(CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested();
                if(!Current)throw new InvalidOperationException("online-identity-changed-or-expired");
                return Task.FromResult("fictional-review-token");
            }
        }
        sealed class Transport : IOnlineAuthorityTransport
        {
            public int Calls;
            public Func<string,Task<OnlineAuthorityResponse>> Reply;
            public Task<OnlineAuthorityResponse> PostAsync(string url,string bearer,string body,int max,CancellationToken cancel)
            {Calls++;return Reply(body);}
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url,string bearer,CancellationToken cancel)
                =>throw new AssertionException("Unexpected socket");
        }
        static OnlineAuthorityResponse Response(JObject body,int status=200)=>new OnlineAuthorityResponse{
            Status=status,ContentType="application/json",Body=body.ToString()};
        static JObject Snapshot(long revision=11,long balance=40,string entitlement=Brol)=>new JObject{
            ["schema"]=1,["userId"]="ugs:FrozenSkinFixture",["authority"]="canonical-earned-saturnkens",
            ["revision"]=revision,["earnedSaturnkens"]=balance,["entitlements"]=new JArray(new JObject{
                ["id"]=entitlement,["characterId"]=entitlement==Wudo?"kayon":"arboreo",["active"]=true})};
        static JObject Purchased(string request)
        {
            var body=Snapshot(11,0,Wudo);body["status"]="COMMITTED";
            body["receipt"]=new JObject{
                ["schema"]=1,["policy"]="eronya-character-skins-v1-2026-12-10",["userId"]="ugs:FrozenSkinFixture",
                ["requestId"]=request,["entitlementId"]=Wudo,["characterId"]="kayon",["currency"]="Saturnkens",
                ["debitedSaturnkens"]=40,["profileRevision"]=11,["earnedSaturnkensAfter"]=0,
                ["highestTrophiesAtPurchase"]=0,["createdAt"]=100000,["status"]="COMMITTED"};
            return body;
        }
        [Test] public async Task DefinitiveRejectedPurchasesDoNotConsumeAllSlotsForANewSkin()
        {
            bool funded=false;var t=new Transport{Reply=body=>Task.FromResult(funded?
                Response(Purchased((string)JObject.Parse(body)["requestId"])):
                Response(new JObject{["error"]="skin_insufficient_funds"},409))};
            using(var client=new OnlineCharacterSkinClient("https://fixture.invalid",new FrozenIdentity(),t))
            {
                for(int n=0;n<65;n++)Assert.AreEqual("skin_insufficient_funds",
                    Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await client.PurchaseAsync("failed_funds_"+n.ToString("D4"),Brol)).Code);
                funded=true;
                // Captured implementation throws local skin_request_limit here,
                // before consulting the server, although the server has zero receipts.
                var result=await client.PurchaseAsync("fresh_wudo_request_0066",Wudo);
                Assert.IsTrue(result.Inventory.Owns(Wudo));Assert.AreEqual(66,t.Calls);
            }
        }
        [Test] public async Task FrozenSessionInvalidatedBeforeSendClearsCachedInventory()
        {
            var identity=new FrozenIdentity();var t=new Transport{Reply=_=>Task.FromResult(Response(Snapshot()))};
            using(var client=new OnlineCharacterSkinClient("https://fixture.invalid",identity,t))
            {
                await client.ReadAsync();Assert.IsTrue(client.Last.Owns(Brol));identity.Current=false;
                Assert.AreEqual("skin-authentication-required",
                    Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await client.ReadAsync()).Code);
                Assert.AreEqual(1,t.Calls);
                // Captured implementation retains the old account's snapshot.
                Assert.IsNull(client.Last);
            }
        }
        [Test] public async Task FrozenSessionInvalidatedDuringAwaitClearsPreviouslyCachedInventory()
        {
            var identity=new FrozenIdentity();var t=new Transport{Reply=_=>Task.FromResult(Response(Snapshot()))};
            using(var client=new OnlineCharacterSkinClient("https://fixture.invalid",identity,t))
            {
                await client.ReadAsync();var pending=new TaskCompletionSource<OnlineAuthorityResponse>();t.Reply=_=>pending.Task;
                var request=client.ReadAsync();identity.Current=false;pending.SetResult(Response(Snapshot(12)));
                Assert.AreEqual("skin-authentication-required",
                    Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await request).Code);
                // The late reply is rejected correctly, but captured Last is still
                // the earlier snapshot for the invalidated account.
                Assert.IsNull(client.Last);
            }
        }
    }
}
