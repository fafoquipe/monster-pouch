using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MonsterPouch.Local.Tests
{
    public sealed class OnlineCharacterSkinClientTests
    {
        const string Brol="skin:brol-decorated",Wudo="skin:wudo-nutcracker",Request="skin_http_retry_0001";
        sealed class Identity : IOnlineMatchResolverIdentity
        {
            public string PlayerId {get;set;}="SkinFixture";
            public Task<string> AccessTokenAsync(CancellationToken cancel){cancel.ThrowIfCancellationRequested();return Task.FromResult("fictional-test-bearer");}
        }
        sealed class Transport : IOnlineAuthorityTransport
        {
            public Func<string,Task<OnlineAuthorityResponse>> Reply;
            public readonly List<string> Bodies=new List<string>(),Urls=new List<string>();
            public Task<OnlineAuthorityResponse> PostAsync(string url,string bearer,string body,int max,CancellationToken cancel)
            {Assert.AreEqual("fictional-test-bearer",bearer);Assert.AreEqual(8192,max);Bodies.Add(body);Urls.Add(url);return Reply(body);}
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url,string bearer,CancellationToken cancel)=>throw new AssertionException("Skin commerce never uses WSS.");
        }
        static OnlineAuthorityResponse Response(JObject body,int status=200)=>new OnlineAuthorityResponse{Status=status,ContentType="application/json; charset=utf-8",Body=body.ToString()};
        static JObject Snapshot(long revision=11,long balance=40,string entitlement=Brol)=>new JObject{
            ["schema"]=1,["userId"]="ugs:SkinFixture",["authority"]="canonical-earned-saturnkens",["revision"]=revision,["earnedSaturnkens"]=balance,
            ["entitlements"]=entitlement==null?new JArray():new JArray(new JObject{["id"]=entitlement,["characterId"]=entitlement==Wudo?"kayon":"arboreo",["active"]=true})};
        static JObject Purchase(string status="COMMITTED",long revision=11,long balance=40,string entitlement=Brol)
        {
            var body=Snapshot(revision,balance,entitlement);body["status"]=status;
            body["receipt"]=new JObject{["schema"]=1,["policy"]="eronya-character-skins-v1-2026-12-10",["userId"]="ugs:SkinFixture",["requestId"]=Request,
                ["entitlementId"]=entitlement,["characterId"]=entitlement==Wudo?"kayon":"arboreo",["currency"]="Saturnkens",["debitedSaturnkens"]=40,
                ["profileRevision"]=11,["earnedSaturnkensAfter"]=40,["highestTrophiesAtPurchase"]=100,["createdAt"]=100000,["status"]="COMMITTED"};
            return body;
        }
        static Transport Replier(Func<JObject> body)=>new Transport{Reply=_=>Task.FromResult(Response(body()))};
        static OnlineCharacterSkinClient Client(Transport t,Identity id=null)=>new OnlineCharacterSkinClient("https://fixture.invalid",id??new Identity(),t);
        [Test] public async Task InventoryHasFrozenIdentityImmutableEntitlementsAndNoEconomyMutation()
        {
            var t=Replier(()=>Snapshot());using(var client=Client(t))
            {
                var result=await client.ReadAsync();Assert.AreSame(result,client.Last);Assert.AreEqual("ugs:SkinFixture",result.UserId);
                Assert.AreEqual(40,result.EarnedSaturnkens);Assert.IsTrue(result.Owns(Brol));Assert.IsFalse(result.Owns(Wudo));
                Assert.Throws<NotSupportedException>(()=>((IList<string>)result.Entitlements)[0]=Wudo);
                Assert.AreEqual("{}",t.Bodies.Single());Assert.AreEqual("https://fixture.invalid/v2/match/skins/inventory",t.Urls.Single());
            }
        }
        [Test] public async Task LostResponseRetriesExactPurchaseAndUsesCurrentBalanceInsteadOfReapplyingHistoricalDebit()
        {
            var t=Replier(()=>Purchase());int calls=0;
            t.Reply=_=>{if(calls++==0)throw new Exception("transport fixture");return Task.FromResult(Response(Purchase("ALREADY_APPLIED",12,45)));};
            using(var client=Client(t))
            {
                Assert.AreEqual("skin-transport-unavailable",Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await client.PurchaseAsync(Request,Brol)).Code);
                Assert.IsNull(client.Last);var result=await client.PurchaseAsync(Request,Brol);
                Assert.AreEqual(40,result.OriginalDebit);Assert.AreEqual(45,result.Inventory.EarnedSaturnkens);Assert.AreEqual(12,result.Inventory.Revision);
                Assert.AreEqual(t.Bodies[0],t.Bodies[1]);var sent=JObject.Parse(t.Bodies[0]);
                CollectionAssert.AreEquivalent(new[]{"requestId","entitlementId","currency"},sent.Properties().Select(p=>p.Name));
                Assert.AreEqual("Saturnkens",(string)sent["currency"]);Assert.AreEqual("https://fixture.invalid/v2/match/skins/purchase",t.Urls[0]);
            }
        }
        [Test] public async Task WudoPurchaseWorksWithoutThePombuMilestoneAndBaseIsNotAPurchasableItem()
        {
            var t=Replier(()=>Purchase(entitlement:Wudo));using(var client=Client(t))
            {
                Assert.IsTrue((await client.PurchaseAsync(Request,Wudo)).Inventory.Owns(Wudo));
                Assert.Throws<ArgumentException>(()=>client.PurchaseAsync("another_request_0001",""));
                Assert.Throws<ArgumentException>(()=>client.PurchaseAsync("another_request_0001","skin:unknown"));
                Assert.AreEqual(1,t.Bodies.Count);
            }
        }
        [Test] public async Task AlreadyOwnedReceiptHasZeroDebitAndReusingRequestForAnotherSkinCannotSend()
        {
            var body=Purchase("ALREADY_OWNED");body["receipt"]["status"]="ALREADY_OWNED";body["receipt"]["debitedSaturnkens"]=0;
            var t=Replier(()=>body);using(var client=Client(t))
            {
                Assert.AreEqual(0,(await client.PurchaseAsync(Request,Brol)).OriginalDebit);
                Assert.AreEqual("skin_purchase_conflict",Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await client.PurchaseAsync(Request,Wudo)).Code);
                Assert.AreEqual(1,t.Bodies.Count);
            }
        }
        [TestCase("foreign-user")][TestCase("other-authority")][TestCase("unknown-skin")][TestCase("wrong-character")]
        [TestCase("duplicate")][TestCase("inactive")][TestCase("negative")][TestCase("unsafe-integer")][TestCase("extra-field")]
        public void InvalidInventoryNeverBecomesOwnership(string mutation)
        {
            var body=Snapshot();switch(mutation)
            {
                case "foreign-user":body["userId"]="ugs:Other";break;
                case "other-authority":body["authority"]="local-wallet";break;
                case "unknown-skin":body["entitlements"][0]["id"]="skin:unknown";break;
                case "wrong-character":body["entitlements"][0]["characterId"]="kayon";break;
                case "duplicate":((JArray)body["entitlements"]).Add(body["entitlements"][0].DeepClone());break;
                case "inactive":body["entitlements"][0]["active"]=false;break;
                case "negative":body["earnedSaturnkens"]=-1;break;
                case "unsafe-integer":body["revision"]=9007199254740992L;break;
                case "extra-field":body["price"]=0;break;
            }
            using(var client=Client(Replier(()=>body))){Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await client.ReadAsync());Assert.IsNull(client.Last);}
        }
        [TestCase("request")][TestCase("item")][TestCase("price")][TestCase("currency")][TestCase("revision")][TestCase("balance")][TestCase("status")][TestCase("missing-ownership")]
        public void InvalidPurchaseReceiptDoesNotGrantSkin(string mutation)
        {
            var body=Purchase();switch(mutation)
            {
                case "request":body["receipt"]["requestId"]="different_request_001";break;
                case "item":body["receipt"]["entitlementId"]=Wudo;break;
                case "price":body["receipt"]["debitedSaturnkens"]=20;break;
                case "currency":body["receipt"]["currency"]="Earthkens";break;
                case "revision":body["receipt"]["profileRevision"]=12;break;
                case "balance":body["receipt"]["earnedSaturnkensAfter"]=0;break;
                case "status":body["status"]="ALREADY_OWNED";break;
                case "missing-ownership":body["entitlements"]=new JArray();break;
            }
            using(var client=Client(Replier(()=>body))){Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await client.PurchaseAsync(Request,Brol));Assert.IsNull(client.Last);}
        }
        [Test] public async Task AccountSwitchDuringRequestRejectsLateResponseAndClearsOldProjection()
        {
            var identity=new Identity();var t=Replier(()=>Snapshot());using(var client=Client(t,identity))
            {
                await client.ReadAsync();var pending=new TaskCompletionSource<OnlineAuthorityResponse>();t.Reply=_=>pending.Task;
                var request=client.ReadAsync();identity.PlayerId="Other";pending.SetResult(Response(Snapshot(12)));
                Assert.AreEqual("skin-identity-changed",Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await request).Code);Assert.IsNull(client.Last);
            }
        }
        [Test] public void DisposeAndCancellationCannotAdoptLateOwnership()
        {
            var pending=new TaskCompletionSource<OnlineAuthorityResponse>();var t=new Transport{Reply=_=>pending.Task};var client=Client(t);
            var request=client.ReadAsync();client.Dispose();pending.SetResult(Response(Snapshot()));
            Assert.CatchAsync<OperationCanceledException>(async()=>await request);Assert.IsNull(client.Last);
        }
        [Test] public async Task OlderOrConflictingRevisionNeverReplacesCurrentInventory()
        {
            var body=Snapshot();var t=Replier(()=>body);using(var client=Client(t))
            {
                var original=await client.ReadAsync();body=Snapshot(10);
                Assert.AreEqual("skin-revision-conflict",Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await client.ReadAsync()).Code);
                body=Snapshot(11,41);Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await client.ReadAsync());Assert.AreSame(original,client.Last);
            }
        }
        [Test] public void UnknownServerErrorsDoNotReflectRemoteTextOrAuthenticationIntoUi()
        {
            var t=new Transport{Reply=_=>Task.FromResult(Response(new JObject{["error"]="remote text with fictional-test-bearer"},503))};
            using(var client=Client(t))
            {
                var error=Assert.ThrowsAsync<OnlineCharacterSkinFault>(async()=>await client.ReadAsync());
                Assert.AreEqual("skin-server-rejected",error.Message);Assert.AreEqual(503,error.Status);Assert.IsNull(client.Last);
            }
        }
        [TestCase("http://fixture.invalid")][TestCase("https://user@fixture.invalid")][TestCase("https://fixture.invalid/path")][TestCase("https://fixture.invalid/?secret=x")]
        public void OnlyFixedSecureOriginIsAccepted(string origin)
        {Assert.Throws<ArgumentException>(()=>new OnlineCharacterSkinClient(origin,new Identity(),Replier(()=>Snapshot())));}
        [TestCase(Brol,40)][TestCase(Wudo,60)]
        public async Task CurrentPolicyUsesTheSpecificSkinPrice(string id,long price)
        {
            var body=Purchase(entitlement:id);
            body["receipt"]["policy"]=OnlineCharacterSkinSession.PurchasePolicy;
            body["receipt"]["debitedSaturnkens"]=price;
            using(var client=Client(Replier(()=>body)))
                Assert.AreEqual(price,(await client.PurchaseAsync(Request,id)).OriginalDebit);
        }
        [TestCase(Brol,60)][TestCase(Wudo,40)]
        public async Task CurrentPolicyRejectsTheOtherTierDebit(string id,long wrong)
        {
            var body=Purchase(entitlement:id);
            body["receipt"]["policy"]=OnlineCharacterSkinSession.PurchasePolicy;
            body["receipt"]["debitedSaturnkens"]=wrong;
            using(var client=Client(Replier(()=>body)))
            {
                try {await client.PurchaseAsync(Request,id);Assert.Fail("Wrong price must fail.");}
                catch(OnlineCharacterSkinFault) {Assert.IsNull(client.Last);}
            }
        }
        [Test] public async Task HistoricalWudoReceiptKeepsItsOriginalFortyDebitOnRetry()
        {
            var body=Purchase(status:"ALREADY_APPLIED",entitlement:Wudo);
            using(var client=Client(Replier(()=>body)))
                Assert.AreEqual(40,(await client.PurchaseAsync(Request,Wudo)).OriginalDebit);
        }

    }
}
