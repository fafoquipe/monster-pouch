#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Local.Tests
{
    // Root's independent client review. Real C# evaluator/quote, synthetic HTTP and canonical projection.
    // No real account, network, server commit, player preferences or gameplay save is touched.
    public sealed class OnlineGeneralShopNativeBridgeTests
    {
        const string Origin="https://native-fixture.invalid",User="ugs:SYNTHETIC_NATIVE";
        string directory;
        MatchConfig characters;
        [SetUp] public void Setup()
        {
            directory=Path.Combine(Path.GetTempPath(),"EronyaNativeClientReview",Guid.NewGuid().ToString("N"));
            characters=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        }
        [TearDown] public void Cleanup()
        {
            UnityEngine.Object.DestroyImmediate(characters);
            string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EronyaNativeClientReview"))+Path.DirectorySeparatorChar;
            Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
            if(Directory.Exists(directory))Directory.Delete(directory,true);
        }
        sealed class Identity:IOnlineMatchResolverIdentity
        {
            public string PlayerId=>"SYNTHETIC_NATIVE";
            public Task<string> AccessTokenAsync(CancellationToken cancel)
            {cancel.ThrowIfCancellationRequested();return Task.FromResult("synthetic-native-client-token");}
        }
        sealed class Bridge:IOnlineAuthorityTransport
        {
            readonly JObject input,pin;
            readonly CanonicalGeneralShopNative engine;
            readonly int firstRoll;
            JObject profile,receipt;
            internal int Evaluations,Quotes;
            internal bool LoseFirstPurchaseResponse;
            internal readonly List<string> PurchaseBodies=new List<string>();
            internal OnlineCanonicalCatalogue Catalogue {get;}
            internal string OfferId=>(string)input["offerId"];
            internal GuestShopPayment Payment=>(GuestShopPayment)(int)input["request"]["payment"];
            internal bool GrantedCharacter {get;private set;}
            internal Bridge(MatchConfig characters,int index)
            {
                var fixture=JObject.Parse(OnlineGeneralShopRootFixtures.Json[index]);
                input=(JObject)fixture["input"].DeepClone();firstRoll=(int)fixture["firstRoll"];
                Catalogue=OnlineAuthorityRelease.CreateCatalogue(characters);
                var shopCatalogue=JsonUtility.FromJson<GuestShopCatalogue>(Resources.Load<TextAsset>("MonsterPouch/Economy/ShopCatalogue").text);
                pin=(JObject)input["enginePin"].DeepClone();pin["characterCatalogueSha256"]=Catalogue.Sha256;
                Assert.AreEqual(shopCatalogue.Signature(),(string)pin["catalogueSignature"],"Fixture catalogue must remain the live approved catalogue.");
                var description=pin.ToObject<CanonicalGeneralShopEnginePin>();
                engine=new CanonicalGeneralShopNative(characters,shopCatalogue,null,description,Catalogue.Sha256);
                input["enginePin"]=pin.DeepClone();
                var account=input["account"];
                profile=new JObject{
                    ["schema"]=1,["userId"]=User,["catalogueSha256"]=Catalogue.Sha256,["revision"]=account["revision"].DeepClone(),
                    ["trophies"]=account["trophies"].DeepClone(),["highestTrophies"]=account["highestTrophies"].DeepClone(),
                    ["earthkens"]=account["earthkens"].DeepClone(),["sunkens"]=account["sunkens"].DeepClone(),["earnedSaturnkens"]=account["earnedSaturnkens"].DeepClone(),
                    ["inventory"]=account["inventory"].DeepClone(),["progress"]=new JObject{["level"]=1,["experience"]=0,["unlocks"]=new JArray(),["completedMatches"]=new JArray()},
                    ["selectedLoadout"]=null,["migration"]=new JObject{["source"]="owner-approved-legacy",["proposalSha256"]=new string('c',64)},["receipt"]=null};
            }
            public Task<OnlineAuthorityResponse> PostAsync(string url,string bearer,string body,int max,CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested();Assert.AreEqual("synthetic-native-client-token",bearer);
                Assert.IsTrue(url.StartsWith(Origin+"/v2/match/",StringComparison.Ordinal));
                if(url.EndsWith("/progress",StringComparison.Ordinal))return Response(profile);
                if(url.EndsWith("/quote",StringComparison.Ordinal))
                {
                    Quotes++;Assert.AreEqual(OfferId,(string)JObject.Parse(body)["offerId"]);
                    var q=(JObject)input.DeepClone();q["operation"]="quote";q["request"]=null;
                    var native=JObject.Parse(engine.QuoteJson(q.ToString(Formatting.None)));
                    Assert.AreEqual("Ready",(string)native["status"]);
                    return Response(new JObject{["schema"]=1,["authority"]="canonical-general-shop-v1",["status"]=native["status"].DeepClone(),
                        ["enginePin"]=pin.DeepClone(),["profileRevision"]=profile["revision"].DeepClone(),["quote"]=native["quote"].DeepClone()});
                }
                Assert.IsTrue(url.EndsWith("/purchase",StringComparison.Ordinal));PurchaseBodies.Add(body);
                var request=JObject.Parse(body);
                if(receipt!=null)
                {
                    Assert.IsTrue(JToken.DeepEquals(request,receipt["request"]),"Recovery must dispatch the exact original request.");
                    return PurchaseResponse("ALREADY_APPLIED");
                }
                input["request"]=request.DeepClone();input["operation"]="purchase";
                int samples=0;var evaluated=JObject.Parse(engine.EvaluateForTests(input.ToString(Formatting.None),n=>samples++==0?firstRoll:0));
                Assert.AreEqual("Committed",(string)evaluated["status"]);Evaluations++;
                var wallet=evaluated["walletReceipt"];
                foreach(var amount in wallet["Amounts"])
                {
                    string field=new[]{"earthkens","sunkens","earnedSaturnkens"}[(int)amount["Currency"]];
                    profile[field]=(long)profile[field]+(long)amount["Amount"];
                }
                string character=(string)wallet["ShopReceipt"]["CharacterId"];
                GrantedCharacter=!string.IsNullOrEmpty(character);
                if(GrantedCharacter)
                {
                    var ids=(JArray)profile["inventory"]["characterIds"];ids.Add(character);
                    profile["inventory"]["characterIds"]=new JArray(ids.Values<string>().OrderBy(x=>x,StringComparer.Ordinal));
                    var entries=(JArray)profile["inventory"]["abilityAccess"]["entries"];
                    entries.Add(new JObject{["characterId"]=character,["abilityIds"]=new JArray(evaluated["abilityUnlocks"].Select(x=>(string)x["AbilityId"]).OrderBy(x=>x,StringComparer.Ordinal))});
                    profile["inventory"]["abilityAccess"]["entries"]=new JArray(entries.OrderBy(x=>(string)x["characterId"],StringComparer.Ordinal).Select(x=>x.DeepClone()));
                }
                profile["revision"]=(long)profile["revision"]+1;
                receipt=new JObject{["schema"]=1,["userId"]=User,["request"]=request.DeepClone(),["enginePin"]=pin.DeepClone(),
                    ["profileRevision"]=profile["revision"].DeepClone(),["createdAt"]=123456,["walletReceipt"]=wallet.DeepClone(),
                    ["characterUnlocks"]=evaluated["characterUnlocks"].DeepClone(),["abilityUnlocks"]=evaluated["abilityUnlocks"].DeepClone()};
                if(LoseFirstPurchaseResponse){LoseFirstPurchaseResponse=false;throw new IOException("synthetic lost response after native evaluation");}
                return PurchaseResponse("COMMITTED");
            }
            Task<OnlineAuthorityResponse> PurchaseResponse(string status)=>Response(new JObject{
                ["schema"]=1,["authority"]="canonical-general-shop-v1",["status"]=status,["receipt"]=receipt.DeepClone(),["profile"]=profile.DeepClone()});
            static Task<OnlineAuthorityResponse> Response(JObject value)=>Task.FromResult(new OnlineAuthorityResponse{
                Status=200,ContentType="application/json",Body=value.ToString(Formatting.None)});
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url,string bearer,CancellationToken cancel)=>throw new AssertionException("No shop websocket.");
        }
        [TestCase(0)][TestCase(1)][TestCase(2)][TestCase(3)][TestCase(4)][TestCase(5)][TestCase(6)][TestCase(7)]
        public async Task RealNativeQuotesAndEightGoldenBranchesPassTheCompleteClient(int fixture)
        {
            var bridge=new Bridge(characters,fixture);
            using(var session=new OnlineGeneralShopSession(Origin,new Identity(),bridge.Catalogue,new OnlineGeneralShopIntentStore(directory),bridge))
            {
                var before=await session.ReadAsync();var quote=await session.QuoteAsync(bridge.OfferId);
                Assert.AreEqual(GuestShopStatus.Ready,quote.Status);
                // Presentation cannot mutate the capability that will authorize this request.
                var display=quote.Snapshot;display.Offer.Id="display-copy-only";display.Offer.SaturnCost=999999;
                var result=await session.PurchaseAsync(quote,bridge.Payment);
                Assert.AreEqual("COMMITTED",result.Status);Assert.AreEqual(before.Revision+1,result.Profile.Revision);
                Assert.AreEqual(1,bridge.Evaluations);Assert.AreEqual(1,bridge.Quotes);
                Assert.AreEqual(bridge.OfferId,result.Receipt.ShopReceipt.Offer.Id);
                Assert.AreEqual(bridge.GrantedCharacter,!string.IsNullOrEmpty(result.Receipt.ShopReceipt.CharacterId));
                if(bridge.GrantedCharacter)Assert.Contains(result.Receipt.ShopReceipt.CharacterId,result.Profile.CharacterIds.ToArray());
                Assert.IsNull(await session.GetPendingAsync());
            }
        }
        [TestCase(0)][TestCase(4)]
        public async Task NativeCharacterReceiptRecoversAfterRestartWithoutAnotherDraw(int fixture)
        {
            var bridge=new Bridge(characters,fixture){LoseFirstPurchaseResponse=true};string request;
            using(var session=new OnlineGeneralShopSession(Origin,new Identity(),bridge.Catalogue,new OnlineGeneralShopIntentStore(directory),bridge))
            {
                var quote=await session.QuoteAsync(bridge.OfferId);
                Assert.ThrowsAsync<OnlineGeneralShopFault>(async()=>await session.PurchaseAsync(quote,bridge.Payment));
                request=(await session.GetPendingAsync()).RequestId;Assert.IsTrue(bridge.GrantedCharacter);
            }
            using(var recovered=new OnlineGeneralShopSession(Origin,new Identity(),bridge.Catalogue,new OnlineGeneralShopIntentStore(directory),bridge))
            {
                var result=await recovered.RecoverAsync();Assert.AreEqual("ALREADY_APPLIED",result.Status);Assert.AreEqual(request,result.RequestId);
                Assert.AreEqual(1,bridge.Evaluations);Assert.AreEqual(1,bridge.Quotes);Assert.AreEqual(2,bridge.PurchaseBodies.Count);
                Assert.AreEqual(bridge.PurchaseBodies[0],bridge.PurchaseBodies[1]);Assert.IsNull(await recovered.GetPendingAsync());
            }
        }
    }
}
#endif
