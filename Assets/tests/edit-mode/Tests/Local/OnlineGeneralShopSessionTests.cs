using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Local.Tests
{
    // All responses are explicit doubles; the wallet payload comes from retained synthetic native84.
    public sealed class OnlineGeneralShopSessionTests
    {
        const string Origin="https://fixture.invalid",User="ugs:SYNTHETIC_NATIVE",Offer="resources-earthkens";
        string directory;
        [SetUp] public void SetUp()
        {
            directory=Path.Combine(Path.GetTempPath(),"eronya-shop-tests-"+Guid.NewGuid().ToString("N"));
            Progress("START");
        }
        [TearDown] public void TearDown()
        {
            Progress("END "+TestContext.CurrentContext.Result.Outcome.Status);
            if(Directory.Exists(directory))Directory.Delete(directory,true);
        }
        static void Progress(string step)=>Debug.Log("[shop-native-progress] "+TestContext.CurrentContext.Test.FullName+" :: "+step);
        // Only held fixture gates have a deadline. If preparation fails before transport, await
        // that operation itself so its original exception is reported instead of awaiting START forever.
        static async Task WaitForDispatchAsync(Task started,Task operation)
        {
            using(var deadline=new CancellationTokenSource())
            {
                var timeout=Task.Delay(5000,deadline.Token);
                var completed=await Task.WhenAny(started,operation,timeout);deadline.Cancel();
                if(completed==operation){await operation;Assert.Fail("Purchase completed without entering the held transport.");}
                Assert.AreSame(started,completed,"Held transport did not start within 5 seconds; purchase status="+operation.Status);
                await started;Progress("TRANSPORT STARTED");
            }
        }
        static async Task CompleteHeldOperationAsync(Task operation,string label)
        {
            using(var deadline=new CancellationTokenSource())
            {
                var completed=await Task.WhenAny(operation,Task.Delay(5000,deadline.Token));deadline.Cancel();
                Assert.AreSame(operation,completed,label+" did not finish within 5 seconds after releasing the fixture gate; status="+operation.Status);
                await operation;
            }
        }
        // These tests already return Task; stay asynchronous rather than making NUnit block
        // the UnitySynchronizationContext while an expected-failure operation is still pending.
        static async Task<T> ThrowsAsync<T>(Func<Task> action) where T:Exception
        {
            try{await action();}
            catch(Exception error)
            {
                Assert.AreEqual(typeof(T),error.GetType(),"Expected exact exception type. Actual: "+error);
                return (T)error;
            }
            throw new AssertionException("Expected "+typeof(T).FullName+", but the operation succeeded.");
        }
        sealed class Identity : IOnlineMatchResolverIdentity
        {
            public string PlayerId {get;set;}="SYNTHETIC_NATIVE";
            internal bool Expired;internal int Reads;internal Action<int> OnRead;
            public Task<string> AccessTokenAsync(CancellationToken cancel)
            {cancel.ThrowIfCancellationRequested();OnRead?.Invoke(++Reads);if(Expired)throw new InvalidOperationException("private fixture detail");return Task.FromResult("explicit-fixture-token");}
        }
        sealed class Transport : IOnlineAuthorityTransport
        {
            internal Func<string,string,CancellationToken,Task<OnlineAuthorityResponse>> Reply;
            internal readonly List<string> Purchases=new List<string>(),Urls=new List<string>();
            public Task<OnlineAuthorityResponse> PostAsync(string url,string bearer,string json,int max,CancellationToken cancel)
            {
                Assert.AreEqual("explicit-fixture-token",bearer);Assert.AreEqual(OnlineGeneralShopClient.MaxResponseBytes==max||OnlineCanonicalProfileClient.MaxResponseBytes==max,true);
                Assert.IsTrue(cancel.CanBeCanceled,"Every HTTP call must carry the operation/deadline cancellation token.");
                Urls.Add(url);if(url.EndsWith("/purchase",StringComparison.Ordinal))Purchases.Add(json);return Reply(url,json,cancel);
            }
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url,string bearer,CancellationToken cancel)=>throw new AssertionException("No shop websocket.");
        }
        sealed class RejectPrepareStore : IOnlineGeneralShopIntentStore
        {
            readonly OnlineGeneralShopIntentStore inner;
            internal RejectPrepareStore(string path){inner=new OnlineGeneralShopIntentStore(path);}
            public OnlineGeneralShopStoreState Read(string user,string origin)=>inner.Read(user,origin);
            public OnlineGeneralShopStoreState Write(string user,string origin,OnlineGeneralShopStoreState expected,OnlineGeneralShopIntent pending,long revision,string digest)
            {if(pending!=null)throw new IOException("explicit disk failure");return inner.Write(user,origin,expected,pending,revision,digest);}
        }
        sealed class Rig
        {
            internal readonly JObject Native=JObject.Parse(OnlineGeneralShopNativeFixture.Json);
            internal readonly Identity Identity=new Identity();
            internal readonly Transport Transport=new Transport();
            internal long Revision=4,Earth=200000,Saturn=100;
            internal Func<JObject,CancellationToken,Task<OnlineAuthorityResponse>> PurchaseReply;
            internal Rig(){Transport.Reply=Reply;}
            internal JObject Pin=>(JObject)Native["input"]["enginePin"].DeepClone();
            internal OnlineCanonicalCatalogue Catalogue()
            {
                var units=((JArray)Native["input"]["account"]["inventory"]["abilityAccess"]["entries"]).Select(e=>
                    new OnlineCanonicalUnit((string)e["characterId"],(string)e["characterId"]=="cael",e["abilityIds"].Select(a=>(string)a))).ToList();
                for(int i=0;i<41;i++)units.Add(new OnlineCanonicalUnit("fixture_"+i,false,Array.Empty<string>()));
                return new OnlineCanonicalCatalogue((string)Pin["characterCatalogueSha256"],units);
            }
            internal JObject Profile(long? revision=null,long? earth=null,long? saturn=null)=>new JObject{
                ["schema"]=1,["userId"]=User,["catalogueSha256"]=(string)Pin["characterCatalogueSha256"],["revision"]=revision??Revision,
                ["trophies"]=0,["highestTrophies"]=0,["earthkens"]=earth??Earth,["sunkens"]=200000,["earnedSaturnkens"]=saturn??Saturn,
                ["inventory"]=Native["input"]["account"]["inventory"].DeepClone(),["progress"]=new JObject{["level"]=1,["experience"]=0,["unlocks"]=new JArray(),["completedMatches"]=new JArray()},
                ["selectedLoadout"]=null,["migration"]=new JObject{["source"]="owner-approved-legacy",["proposalSha256"]=new string('c',64)},["receipt"]=null};
            internal JObject Quote()
            {
                var w=Native["evaluated"]["walletReceipt"];var offer=w["ShopReceipt"]["Offer"].ToObject<GuestShopOffer>();
                var quote=new GuestShopQuote{Status=GuestShopStatus.Ready,ProfileId=(string)w["ShopReceipt"]["Request"]["ProfileId"],Revision=Revision,
                    CatalogueVersion=(int)Pin["catalogueVersion"],CatalogueSignature=(string)Pin["catalogueSignature"],Offer=offer,EligibleCharacterIds=Array.Empty<string>()};
                return new JObject{["schema"]=1,["authority"]="canonical-general-shop-v1",["status"]="Ready",["enginePin"]=Pin,["profileRevision"]=Revision,["quote"]=JObject.FromObject(quote)};
            }
            internal JObject Purchase(JObject request,string status="COMMITTED",long? current=null,long? balance=null)
            {
                var w=Native["evaluated"]["walletReceipt"].DeepClone();w["Id"]="shop-v1:"+(string)request["requestId"];
                var q=w["ShopReceipt"]["Request"];
                foreach(var pair in new[]{new[]{"RequestId","requestId"},new[]{"OfferId","offerId"},new[]{"ExpectedRevision","expectedRevision"},new[]{"Payment","payment"},new[]{"CatalogueVersion","catalogueVersion"},new[]{"CatalogueSignature","catalogueSignature"},new[]{"CaseRewardSignature","caseRewardSignature"}})q[pair[0]]=request[pair[1]].DeepClone();
                long committed=(long)request["expectedRevision"]+1;
                return new JObject{["schema"]=1,["status"]=status,["authority"]="canonical-general-shop-v1",["receipt"]=new JObject{
                    ["schema"]=1,["userId"]=User,["request"]=request.DeepClone(),["enginePin"]=Pin,["profileRevision"]=committed,["createdAt"]=123456,
                    ["walletReceipt"]=w,["characterUnlocks"]=new JArray(),["abilityUnlocks"]=new JArray()},["profile"]=Profile(current??committed,Earth+1000,balance??Saturn-15)};
            }
            async Task<OnlineAuthorityResponse> Reply(string url,string body,CancellationToken cancel)
            {
                if(url.EndsWith("/progress",StringComparison.Ordinal))return Response(Profile());
                if(url.EndsWith("/quote",StringComparison.Ordinal)){Assert.AreEqual("{\"offerId\":\""+Offer+"\"}",body);return Response(Quote());}
                var q=JObject.Parse(body);Assert.AreEqual(7,q.Properties().Count());
                if(PurchaseReply!=null)return await PurchaseReply(q,cancel);
                var response=Purchase(q);Revision=(long)response["profile"]["revision"];Earth=(long)response["profile"]["earthkens"];Saturn=(long)response["profile"]["earnedSaturnkens"];return Response(response);
            }
            internal OnlineGeneralShopSession Session(string path,IOnlineGeneralShopIntentStore store=null)=>new OnlineGeneralShopSession(Origin,Identity,Catalogue(),store??new OnlineGeneralShopIntentStore(path),Transport);
        }
        static OnlineAuthorityResponse Response(JObject body,int status=200)=>new OnlineAuthorityResponse{Status=status,ContentType="application/json",Body=body.ToString()};
        static OnlineAuthorityResponse Rejection(string code,int status=409)=>Response(new JObject{["error"]=code},status);
        static string SealStoreEnvelope(JObject root)
        {
            root["sha256"]=OnlineGeneralShopWire.Digest(root["payload"].ToString(Newtonsoft.Json.Formatting.None)+"\n"+
                ((long)root["previousGeneration"]).ToString(CultureInfo.InvariantCulture)+"\n"+(string)root["previousSha256"]+"\n"+((string)root["recoveryOfSha256"]??""));
            return root.ToString(Newtonsoft.Json.Formatting.None);
        }
        [TestCase("machine")][TestCase("case")][TestCase("legacy-case")]
        public void RetainedNative84WalletsKeepTheirCompleteFieldWireAndHistoricalHashes(string kind)
        {
            string json=kind=="machine"?OnlineGeneralShopNativeFixture.MachineWallet:kind=="case"?OnlineGeneralShopNativeFixture.CaseWallet:OnlineGeneralShopNativeFixture.LegacyCaseWallet;
            var node=OnlineAuthorityJson.Parse(json,131072);OnlineGeneralShopWire.Native(node,typeof(GuestWalletEvent));
            var receipt=JsonUtility.FromJson<GuestWalletEvent>(json).ShopReceipt;
            Assert.AreEqual(receipt.OfferSignature,OnlineGeneralShopWire.OfferSignature(receipt.Offer));
            if(!string.IsNullOrEmpty(receipt.Request.CaseRewardSignature))
                Assert.AreEqual(receipt.Request.CaseRewardSignature,OnlineGeneralShopWire.CaseSignature(receipt.Case.Configuration,receipt.Case.EronyaWeight,receipt.Case.LegacyWeight));
        }
        [Test] public async Task TwoExplicitClicksUseDifferentRequestsAndReceiptCopiesCannotGrantOrChangeProfile()
        {
            var r=new Rig();using(var s=r.Session(directory))
            {
                var quote=await s.QuoteAsync(Offer);quote.Snapshot.Offer.SaturnCost=999999;
                var first=await s.PurchaseAsync(quote,GuestShopPayment.Saturn);Assert.AreEqual(201000,first.Profile.Earthkens);Assert.AreEqual(85,first.Profile.EarnedSaturnkens);
                first.Receipt.Amounts[0].Amount=999999;Assert.AreEqual(1000,first.Receipt.Amounts[0].Amount);Assert.IsNull(await s.GetPendingAsync());
                Assert.AreEqual("general-shop-quote-already-used",(await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(quote,GuestShopPayment.Saturn))).Code);
                var second=await s.PurchaseAsync(await s.QuoteAsync(Offer),GuestShopPayment.Saturn);
                Assert.AreNotEqual(first.RequestId,second.RequestId);Assert.AreEqual(2,r.Transport.Purchases.Count);
                Assert.AreEqual(1,(int)JObject.Parse(r.Transport.Purchases[0])["payment"]);
            }
            foreach(string file in Directory.GetFiles(directory,"*.json"))Assert.IsFalse(File.ReadAllText(file).Contains("explicit-fixture-token"));
        }
        [Test] public async Task ConcurrentDoubleClickDispatchesOnePurchase()
        {
            var r=new Rig();var gate=new TaskCompletionSource<bool>();var started=new TaskCompletionSource<bool>();
            r.PurchaseReply=async(q,c)=>{started.TrySetResult(true);await gate.Task;return Response(r.Purchase(q));};
            using(var s=r.Session(directory))
            {
                var quote=await s.QuoteAsync(Offer);var first=s.PurchaseAsync(quote,GuestShopPayment.Saturn);
                try
                {
                    await WaitForDispatchAsync(started.Task,first);
                    var second=s.PurchaseAsync(quote,GuestShopPayment.Saturn);gate.SetResult(true);Progress("GATE RELEASED");
                    await CompleteHeldOperationAsync(first,"First purchase");
                    await ThrowsAsync<OnlineGeneralShopFault>(()=>CompleteHeldOperationAsync(second,"Queued duplicate"));Assert.AreEqual(1,r.Transport.Purchases.Count);
                }
                finally{gate.TrySetResult(true);}
            }
        }
        [Test] public async Task LostResponseSurvivesRestartAndLowerCurrentBalanceWithoutRequoting()
        {
            var r=new Rig();r.PurchaseReply=(q,c)=>throw new IOException("lost after commit");string request;
            using(var s=r.Session(directory))
            {
                await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(await s.QuoteAsync(Offer),GuestShopPayment.Saturn));
                request=(await s.GetPendingAsync()).RequestId;await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.QuoteAsync(Offer));
            }
            int before=r.Transport.Urls.Count;r.Revision=9;r.Saturn=0;r.PurchaseReply=(q,c)=>Task.FromResult(Response(r.Purchase(q,"ALREADY_APPLIED",9,0)));
            using(var s=r.Session(directory))
            {
                var result=await s.RecoverAsync();Assert.AreEqual(request,result.RequestId);Assert.AreEqual(0,result.Profile.EarnedSaturnkens);
                Assert.AreEqual(9,result.Profile.Revision);Assert.IsNull(await s.GetPendingAsync());Assert.AreEqual(before+1,r.Transport.Urls.Count);
                Assert.AreEqual(r.Transport.Purchases[0],r.Transport.Purchases[1]);
            }
        }
        [TestCase("general_shop_revision_conflict")][TestCase("general_shop_catalogue_conflict")][TestCase("general_shop_request_conflict")]
        [TestCase("rate_limited")][TestCase("unrecognized_private_error")]
        public async Task AmbiguousRejectionKeepsExactIntent(string code)
        {
            var r=new Rig();r.PurchaseReply=(q,c)=>Task.FromResult(Rejection(code));using(var s=r.Session(directory))
            {
                await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(await s.QuoteAsync(Offer),GuestShopPayment.Saturn));
                var original=await s.GetPendingAsync();Assert.IsNotNull(original);
                await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.RecoverAsync());Assert.AreEqual(original.RequestId,(await s.GetPendingAsync()).RequestId);
                Assert.AreEqual(r.Transport.Purchases[0],r.Transport.Purchases[1]);
            }
        }
        [Test] public async Task DefinitiveInsufficientFundsClearsIntentButNeverReusesQuote()
        {
            var r=new Rig();r.PurchaseReply=(q,c)=>Task.FromResult(Rejection("general_shop_native_InsufficientFunds"));using(var s=r.Session(directory))
            {
                var quote=await s.QuoteAsync(Offer);await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(quote,GuestShopPayment.Saturn));
                Assert.IsNull(await s.GetPendingAsync());await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(quote,GuestShopPayment.Saturn));Assert.AreEqual(1,r.Transport.Purchases.Count);
            }
        }
        [TestCase("request")][TestCase("offer")][TestCase("payment")][TestCase("user")][TestCase("revision")][TestCase("pin")]
        [TestCase("missing-wallet-field")][TestCase("missing-profile")][TestCase("profile-user")][TestCase("offer-signature")][TestCase("incomplete-envelope")]
        public async Task ForgedOrIncompleteResponseKeepsRecovery(string mutation)
        {
            var r=new Rig();r.PurchaseReply=(q,c)=>
            {
                var b=r.Purchase(q);var receipt=b["receipt"];var request=receipt["walletReceipt"]["ShopReceipt"]["Request"];
                switch(mutation)
                {
                    case "request":request["RequestId"]="another_request_0001";break;case "offer":request["OfferId"]="resources-sunkens";break;
                    case "payment":request["Payment"]=0;break;case "user":receipt["userId"]="ugs:Other";break;case "revision":receipt["profileRevision"]=12;break;
                    case "pin":receipt["enginePin"]["sourceSha256"]=new string('d',64);break;
                    case "missing-wallet-field":((JObject)receipt["walletReceipt"]).Remove("Amounts");break;case "missing-profile":b["profile"]=null;break;
                    case "profile-user":b["profile"]["userId"]="ugs:Other";break;case "offer-signature":receipt["walletReceipt"]["ShopReceipt"]["OfferSignature"]=new string('A',64);break;
                    case "incomplete-envelope":((JObject)receipt).Remove("abilityUnlocks");break;
                }
                return Task.FromResult(Response(b));
            };
            using(var s=r.Session(directory))
            {await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(await s.QuoteAsync(Offer),GuestShopPayment.Saturn));Assert.IsNotNull(await s.GetPendingAsync());}
        }
        [Test] public async Task CancelAfterDispatchRetainsIntentAndIgnoresLateResponse()
        {
            var r=new Rig();var gate=new TaskCompletionSource<bool>();var started=new TaskCompletionSource<bool>();using(var cancel=new CancellationTokenSource())
            using(var s=r.Session(directory))
            {
                r.PurchaseReply=async(q,c)=>{started.SetResult(true);await gate.Task;Assert.IsTrue(c.IsCancellationRequested,"Cancel must reach the transport before a late response.");return Response(r.Purchase(q));};
                var task=s.PurchaseAsync(await s.QuoteAsync(Offer),GuestShopPayment.Saturn,cancel.Token);
                try
                {
                    await WaitForDispatchAsync(started.Task,task);cancel.Cancel();gate.SetResult(true);Progress("GATE RELEASED AFTER CANCEL");
                    await ThrowsAsync<OperationCanceledException>(()=>CompleteHeldOperationAsync(task,"Canceled purchase"));Assert.IsNotNull(await s.GetPendingAsync());
                }
                finally{cancel.Cancel();gate.TrySetResult(true);}
            }
        }
        [TestCase(false)][TestCase(true)] public async Task IdentityChangeOrExpiryAfterDispatchRetainsOriginalAccountIntent(bool expire)
        {
            var r=new Rig();r.PurchaseReply=(q,c)=>{if(expire)r.Identity.Expired=true;else r.Identity.PlayerId="Other";return Task.FromResult(Response(r.Purchase(q)));};
            using(var s=r.Session(directory))
            {await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(await s.QuoteAsync(Offer),GuestShopPayment.Saturn));}
            r.Identity.Expired=false;r.Identity.PlayerId="SYNTHETIC_NATIVE";
            using(var s=r.Session(directory))Assert.IsNotNull(await s.GetPendingAsync());
            var other=new Identity{PlayerId="Other"};using(var s=new OnlineGeneralShopSession(Origin,other,r.Catalogue(),new OnlineGeneralShopIntentStore(directory),r.Transport))Assert.IsNull(await s.GetPendingAsync());
        }
        [Test] public async Task FailedPrepareCannotDispatchAndCorruptionCannotStartAnotherPurchase()
        {
            var r=new Rig();using(var s=r.Session(directory,new RejectPrepareStore(directory)))
            {await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(await s.QuoteAsync(Offer),GuestShopPayment.Saturn));Assert.AreEqual(0,r.Transport.Purchases.Count);}
            string file=Directory.GetFiles(directory,"*.json").Single();File.AppendAllText(file,"corruption");
            using(var s=r.Session(directory)){await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.QuoteAsync(Offer));await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.RecoverAsync());}
            Assert.AreEqual(0,r.Transport.Purchases.Count);Assert.IsTrue(File.ReadAllText(file).EndsWith("corruption",StringComparison.Ordinal));
        }
        [Test] public async Task DurableFloorRejectsOldProfileAfterRestartAndCrossSessionQuoteIsRejected()
        {
            var r=new Rig();OnlineGeneralShopQuote quote;using(var s=r.Session(directory)){quote=await s.QuoteAsync(Offer);await s.PurchaseAsync(quote,GuestShopPayment.Saturn);}
            r.Revision=4;using(var s=r.Session(directory))
            {await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.ReadAsync());Assert.Throws<ArgumentException>(()=>s.PurchaseAsync(quote,GuestShopPayment.Saturn));}
        }
        [Test] public async Task CompetingSessionCannotOverwritePreparedIntentOrSwitchOffer()
        {
            var r=new Rig();r.PurchaseReply=(q,c)=>throw new IOException("uncertain");using(var a=r.Session(directory))using(var b=r.Session(directory))
            {
                var first=await a.QuoteAsync(Offer);var second=await b.QuoteAsync(Offer);
                await ThrowsAsync<OnlineGeneralShopFault>(async()=>await a.PurchaseAsync(first,GuestShopPayment.Saturn));
                await ThrowsAsync<OnlineGeneralShopFault>(async()=>await b.PurchaseAsync(second,GuestShopPayment.Saturn));
                Assert.AreEqual(1,r.Transport.Purchases.Count);Assert.AreEqual((await a.GetPendingAsync()).RequestId,(await b.GetPendingAsync()).RequestId);
            }
        }
        [TestCase("before-flush")][TestCase("after-flush")][TestCase("after-rename")]
        public async Task RestartAtPreparationWriteWindowsPreservesTheOriginalRequest(string window)
        {
            var r=new Rig();r.PurchaseReply=(q,c)=>throw new IOException("uncertain");string before,prepared,request,file;
            using(var s=r.Session(directory))
            {
                var quote=await s.QuoteAsync(Offer);file=Directory.GetFiles(directory,"*.json").Single();before=File.ReadAllText(file);
                await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(quote,GuestShopPayment.Saturn));
                request=(await s.GetPendingAsync()).RequestId;prepared=File.ReadAllText(file);
            }
            if(window!="after-rename")
            {File.WriteAllText(file,before);File.WriteAllText(file+".pending",window=="before-flush"?prepared.Substring(0,prepared.Length/2):prepared);}
            using(var s=r.Session(directory))
            {
                if(window=="before-flush")
                {
                    await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.GetPendingAsync());
                    Assert.AreEqual(before,File.ReadAllText(file));Assert.AreEqual(prepared.Substring(0,prepared.Length/2),File.ReadAllText(file+".pending"));
                }
                else
                {Assert.AreEqual(request,(await s.GetPendingAsync()).RequestId);Assert.IsFalse(File.Exists(file+".pending"));Assert.AreEqual(prepared,File.ReadAllText(file));}
            }
            Assert.AreEqual(1,r.Transport.Purchases.Count,"Reading/recovering disk state must not dispatch another purchase.");
        }
        [TestCase("candidate-flushed")][TestCase("replay-partial")][TestCase("replay-flushed")][TestCase("replay-renamed")]
        public async Task RestartDuringRetirementRecoveryKeepsSameRequestAndSurvivesRecoveryRename(string window)
        {
            var r=new Rig();r.PurchaseReply=(q,c)=>throw new IOException("uncertain");string prepared,retired,request,file;
            using(var s=r.Session(directory))
            {
                await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(await s.QuoteAsync(Offer),GuestShopPayment.Saturn));
                request=(await s.GetPendingAsync()).RequestId;file=Directory.GetFiles(directory,"*.json").Single();prepared=File.ReadAllText(file);
                r.PurchaseReply=(q,c)=>Task.FromResult(Response(r.Purchase(q,"ALREADY_APPLIED")));
                await s.RecoverAsync();retired=File.ReadAllText(file);Assert.IsNull(await s.GetPendingAsync());
            }
            var replay=JObject.Parse(retired);replay["payload"]["intent"]=JObject.Parse(prepared)["payload"]["intent"].DeepClone();
            replay["recoveryOfSha256"]=OnlineGeneralShopWire.Digest(retired);string replayText=SealStoreEnvelope(replay);
            File.WriteAllText(file,window=="replay-renamed"?replayText:prepared);File.WriteAllText(file+".pending",retired);
            if(window=="replay-partial"||window=="replay-flushed")File.WriteAllText(file+".replay",window=="replay-partial"?replayText.Substring(0,replayText.Length/2):replayText);
            int calls=r.Transport.Purchases.Count;
            using(var s=r.Session(directory))
            {
                if(window=="replay-partial")
                {
                    await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.GetPendingAsync());
                    Assert.AreEqual(prepared,File.ReadAllText(file));Assert.AreEqual(retired,File.ReadAllText(file+".pending"));
                    Assert.AreEqual(replayText.Substring(0,replayText.Length/2),File.ReadAllText(file+".replay"));
                }
                else
                {
                    Assert.AreEqual(request,(await s.GetPendingAsync()).RequestId);Assert.AreEqual(calls,r.Transport.Purchases.Count);
                    Assert.IsFalse(File.Exists(file+".pending"));Assert.IsFalse(File.Exists(file+".replay"));
                    var result=await s.RecoverAsync();Assert.AreEqual(request,result.RequestId);Assert.IsNull(await s.GetPendingAsync());
                    Assert.AreEqual(r.Transport.Purchases[0],r.Transport.Purchases.Last());
                }
            }
        }
        [TestCase("checksum")][TestCase("predecessor")][TestCase("account")][TestCase("origin")][TestCase("generation")]
        public async Task InvalidCompleteTemporaryIsPreservedAndCannotReplaceFinal(string mutation)
        {
            var r=new Rig();r.PurchaseReply=(q,c)=>throw new IOException("uncertain");string before,prepared,file;
            using(var s=r.Session(directory))
            {
                var quote=await s.QuoteAsync(Offer);file=Directory.GetFiles(directory,"*.json").Single();before=File.ReadAllText(file);
                await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.PurchaseAsync(quote,GuestShopPayment.Saturn));prepared=File.ReadAllText(file);
            }
            var temp=JObject.Parse(prepared);
            switch(mutation)
            {
                case "checksum":temp["sha256"]=new string('0',64);break;case "predecessor":temp["previousSha256"]=new string('0',64);break;
                case "account":temp["payload"]["userId"]="ugs:Other";break;case "origin":temp["payload"]["origin"]="https://other.invalid";break;
                case "generation":temp["payload"]["generation"]=99;break;
            }
            string invalid=mutation=="checksum"?temp.ToString(Newtonsoft.Json.Formatting.None):SealStoreEnvelope(temp);
            File.WriteAllText(file,before);File.WriteAllText(file+".pending",invalid);
            using(var s=r.Session(directory))await ThrowsAsync<OnlineGeneralShopFault>(async()=>await s.GetPendingAsync());
            Assert.AreEqual(before,File.ReadAllText(file));Assert.AreEqual(invalid,File.ReadAllText(file+".pending"));Assert.AreEqual(1,r.Transport.Purchases.Count);
        }
        [TestCase("http://fixture.invalid")][TestCase("https://fixture.invalid/path")][TestCase("https://user@fixture.invalid")]
        public void InvalidOriginFailsBeforeTokenOrTransport(string origin)
        {
            var r=new Rig();Assert.Throws<ArgumentException>(()=>new OnlineGeneralShopSession(origin,r.Identity,r.Catalogue(),new OnlineGeneralShopIntentStore(directory),r.Transport));
            Assert.AreEqual(0,r.Identity.Reads);Assert.AreEqual(0,r.Transport.Urls.Count);
        }
    }
}
