using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json;
using NUnit.Framework;

namespace MonsterPouch.Local.Tests
{
    // Presentation acceptance only: explicit identity/session doubles, no UGS, disk or network.
    // OnlineGeneralShopSessionTests separately validates the actual durable HTTP client.
    public sealed class GeneralShopCommerceControllerTests
    {
        const string User = "ugs:ShopUiFixture", Offer = "fixture-offer";
        [SetUp] public void SetUp() => Progress("START");
        [TearDown] public void TearDown() => Progress("END " + TestContext.CurrentContext.Result.Outcome.Status);
        static void Progress(string step) => UnityEngine.Debug.Log("[shop-native-progress] " + TestContext.CurrentContext.Test.FullName + " :: " + step);
        // A held test double must retire promptly after its gate is released. This deadline
        // diagnoses fixture/continuation stalls; ordinary presenter calls are not timed out.
        static async Task CompleteHeldOperationAsync(Task operation, string label)
        {
            using (var deadline = new CancellationTokenSource())
            {
                var completed = await Task.WhenAny(operation, Task.Delay(5000, deadline.Token)); deadline.Cancel();
                Assert.AreSame(operation, completed, label + " did not finish within 5 seconds after releasing the fixture gate; status=" + operation.Status);
                await operation;
            }
        }
        static readonly string Hash = new string('a', 64);
        static OnlineCanonicalProfile Profile(long revision = 10, long earth = 25, long saturn = 80, string user = User) =>
            new OnlineCanonicalProfile(new object(), "fixture:" + user + ":" + revision + ":" + earth + ":" + saturn,
                user, Hash, revision, 135, 1800, earth, 30, saturn, new[] { "bugaloo", "fixture_whelp" },
                Array.Empty<OnlineCanonicalAbilityAccess>(), 3, 19, new[] { "road:1" }, new[] { "prior-match" }, null, new string('b', 64), null);
        static OnlineGeneralShopQuote Quote(long revision = 10, GuestShopStatus status = GuestShopStatus.Ready, string user = User) =>
            new OnlineGeneralShopQuote(user, Offer, revision, "{}", JsonConvert.SerializeObject(new GuestShopQuote {
                Status = status, Revision = revision, ProfileId = new string('c', 32),
                Offer = new GuestShopOffer { Id = Offer, NameEs = "Oferta", NameEn = "Offer", Kind = GuestShopOfferKind.ResourcePack,
                    SaturnCost = 15, Resources = new[] { new GuestShopResource { Currency = PermanentCurrency.Earthcoins, Amount = 1000 } } }
            }), new object());
        static OnlineGeneralShopIntent Intent(string request = "shop_fixture_request_01") =>
            new OnlineGeneralShopIntent(User, "https://fixture.invalid", request, Offer, 10, GuestShopPayment.Saturn,
                new string('c', 32), "{}", new string('A', 64), 1, new string('B', 64), null);
        static OnlineGeneralShopPurchase Purchase(OnlineCanonicalProfile profile = null, string request = "shop_fixture_request_01") =>
            new OnlineGeneralShopPurchase("COMMITTED", request, profile ?? Profile(11, 1025, 65), "{}");
        sealed class Binding : IGeneralShopCommerceBinding
        {
            internal bool Authorized = true, Disposed, FailDiscovery, LoseResponse, RejectBeforeCommit;
            internal int Discoveries, Quotes, Purchases, Recoveries, Listeners;
            internal OnlineGeneralShopIntent DurablePending;
            internal OnlineGeneralShopQuote Quotation = Quote();
            internal OnlineGeneralShopPurchase Result = Purchase();
            internal Func<CancellationToken, Task<OnlineGeneralShopQuote>> QuoteOverride;
            internal Func<CancellationToken, Task<OnlineGeneralShopPurchase>> PurchaseOverride;
            internal readonly List<string> Replayed = new List<string>();
            internal CancellationToken LastCancel;
            Action revoked;
            public string UserId { get; set; } = User;
            public bool IsCurrent => Authorized && !Disposed;
            public event Action Revoked { add { revoked += value; Listeners++; } remove { revoked -= value; Listeners--; } }
            public Task<OnlineGeneralShopIntent> GetPendingAsync(CancellationToken cancel)
            { LastCancel = cancel; Discoveries++; if (FailDiscovery) throw new IOException("private-fixture-disk"); return Task.FromResult(DurablePending); }
            public Task<OnlineGeneralShopQuote> QuoteAsync(string offerId, CancellationToken cancel)
            { LastCancel = cancel; Quotes++; Assert.AreEqual(Offer, offerId); return QuoteOverride != null ? QuoteOverride(cancel) : Task.FromResult(Quotation); }
            public async Task<OnlineGeneralShopPurchase> PurchaseAsync(OnlineGeneralShopQuote quote, GuestShopPayment payment, CancellationToken cancel)
            {
                LastCancel = cancel; Purchases++; Assert.AreSame(Quotation, quote); Assert.AreEqual(GuestShopPayment.Saturn, payment);
                DurablePending = Intent(); Replayed.Add(DurablePending.RequestId);
                if (RejectBeforeCommit) { DurablePending = null; throw new InvalidOperationException("explicit-definitive-rejection"); }
                if (LoseResponse) throw new IOException("private-fixture-lost-response");
                var result = PurchaseOverride != null ? await PurchaseOverride(cancel) : Result;
                DurablePending = null; return result;
            }
            public Task<OnlineGeneralShopPurchase> RecoverAsync(CancellationToken cancel)
            {
                LastCancel = cancel; Recoveries++;
                if (FailDiscovery) throw new IOException("private-fixture-disk");
                if (DurablePending == null) return Task.FromResult<OnlineGeneralShopPurchase>(null);
                Replayed.Add(DurablePending.RequestId);
                if (LoseResponse) throw new IOException("private-fixture-lost-response");
                DurablePending = null; return Task.FromResult(Result);
            }
            internal void Revoke() { Authorized = false; revoked?.Invoke(); }
            public void Dispose() { Disposed = true; revoked = null; }
        }
        static GeneralShopCommerceController Controller(Binding binding, Func<OnlineCanonicalProfile, bool> publish = null) =>
            new GeneralShopCommerceController(_ => Task.FromResult<IGeneralShopCommerceBinding>(binding), publish ?? (_ => true));

        [Test] public async Task OpeningAndInspectingNeverPurchaseAndOnlyExplicitConfirmationDispatches()
        {
            var b = new Binding(); int publications = 0;
            using (var c = Controller(b, _ => { publications++; return true; }))
            {
                await c.OpenAsync(User, 10); Assert.AreEqual(1, b.Discoveries); Assert.AreEqual(0, b.Quotes); Assert.AreEqual(0, b.Purchases);
                await c.InspectAsync(Offer); Assert.AreEqual(1, b.Quotes); Assert.AreEqual(0, b.Purchases); Assert.IsTrue(c.CanConfirm);
                var displayed = c.Quote;
                // Odds and confirmation access defensive copies of this same quote, with no polling.
                Assert.AreEqual(15, displayed.Snapshot.Offer.SaturnCost); displayed.Snapshot.Offer.SaturnCost = 999;
                Assert.AreEqual(15, c.Quote.Snapshot.Offer.SaturnCost); Assert.AreEqual(1, b.Quotes);
                await c.ConfirmAsync(displayed, GuestShopPayment.Saturn);
                Assert.AreEqual(1, b.Purchases); Assert.AreEqual(1, publications); Assert.IsFalse(c.CanConfirm);
                await c.ConfirmAsync(displayed, GuestShopPayment.Saturn); Assert.AreEqual(1, b.Purchases);
            }
        }
        [Test] public async Task DoubleConfirmationDuringHeldDispatchHasOneAttemptAndOneCompleteProfile()
        {
            var b = new Binding(); var gate = new TaskCompletionSource<OnlineGeneralShopPurchase>();
            b.PurchaseOverride = _ => gate.Task; var snapshots = new List<OnlineCanonicalProfile>();
            using (var c = Controller(b, p => { snapshots.Add(p); return true; }))
            {
                await c.OpenAsync(User, 10); await c.InspectAsync(Offer); var quote = c.Quote;
                var first = c.ConfirmAsync(quote, GuestShopPayment.Saturn); var second = c.ConfirmAsync(quote, GuestShopPayment.Saturn);
                Assert.AreEqual(1, b.Purchases); Assert.IsTrue(c.Busy); Assert.IsTrue(c.NeedsRecovery);
                gate.SetResult(b.Result); await CompleteHeldOperationAsync(first, "First confirmation"); await second;
                Assert.AreEqual(1, b.Purchases); Assert.AreEqual(1, snapshots.Count); Assert.AreSame(b.Result.Profile, snapshots[0]);
                Assert.AreEqual(1025, snapshots[0].Earthkens); Assert.AreEqual(65, snapshots[0].EarnedSaturnkens);
                Assert.AreEqual(3, snapshots[0].Level); CollectionAssert.AreEqual(new[] { "prior-match" }, snapshots[0].CompletedMatches);
            }
        }
        [Test] public async Task PendingAtOpenBlocksQuotesAndRetryKeepsRequestDespiteLowerBalanceAndNewRevision()
        {
            var b = new Binding { DurablePending = Intent(), Result = Purchase(Profile(19, 2, 0)) };
            OnlineCanonicalProfile projection = Profile(18, 2, 0);
            using (var c = Controller(b, p => { projection = p; return true; }))
            {
                await c.OpenAsync(User, 18); Assert.IsTrue(c.NeedsRecovery); Assert.AreEqual(0, b.Recoveries);
                await c.InspectAsync(Offer); Assert.AreEqual(0, b.Quotes); Assert.AreEqual(0, b.Purchases);
                await c.RetryAsync(); Assert.AreEqual(1, b.Recoveries); Assert.AreEqual("shop_fixture_request_01", b.Replayed[0]);
                Assert.AreEqual(0, b.Quotes); Assert.AreEqual(0, b.Purchases); Assert.IsFalse(c.NeedsRecovery);
                Assert.AreSame(b.Result.Profile, projection); Assert.AreEqual(0, projection.EarnedSaturnkens);
            }
        }
        [Test] public async Task LostResponseSurvivesLeavingAndReopeningAndNeverCreatesAnotherAttempt()
        {
            var b = new Binding { LoseResponse = true };
            using (var c = Controller(b))
            {
                await c.OpenAsync(User, 10); await c.InspectAsync(Offer); await c.ConfirmAsync(c.Quote, GuestShopPayment.Saturn);
                Assert.IsTrue(c.NeedsRecovery); Assert.IsTrue(c.HasActionError); string request = b.DurablePending.RequestId;
                c.Leave(); Assert.IsTrue(c.NeedsRecovery); await c.OpenAsync(User, 14);
                b.LoseResponse = false; b.Result = Purchase(Profile(15, 1, 0), request); await c.RetryAsync();
                CollectionAssert.AreEqual(new[] { request, request }, b.Replayed); Assert.AreEqual(1, b.Purchases); Assert.AreEqual(1, b.Recoveries);
                Assert.AreEqual(1, b.Quotes); Assert.IsFalse(c.NeedsRecovery);
            }
        }
        [Test] public async Task FailedDiscoveryAndCorruptStoreBlockNewPurchasesUntilCheckingSucceeds()
        {
            var b = new Binding { FailDiscovery = true };
            using (var c = Controller(b))
            {
                await c.OpenAsync(User, 10); Assert.IsTrue(c.NeedsRecovery); Assert.IsFalse(c.HasActionError);
                await c.InspectAsync(Offer); Assert.AreEqual(0, b.Quotes);
                await c.RetryAsync(); Assert.IsTrue(c.NeedsRecovery); Assert.IsTrue(c.HasActionError); Assert.AreEqual(0, b.Purchases);
                b.FailDiscovery = false; await c.RetryAsync(); Assert.IsFalse(c.NeedsRecovery); Assert.AreEqual(0, b.Quotes);
            }
        }
        [Test] public async Task DefinitiveFailureIsVisibleAndConsumesConfirmationWithoutInventingPendingOrReward()
        {
            var b = new Binding { RejectBeforeCommit = true }; int rewards = 0;
            using (var c = Controller(b, _ => throw new AssertionException("No rejected profile")))
            {
                c.Purchased += _ => rewards++; await c.OpenAsync(User, 10); await c.InspectAsync(Offer); var quote = c.Quote;
                await c.ConfirmAsync(quote, GuestShopPayment.Saturn);
                Assert.IsTrue(c.HasActionError); Assert.IsFalse(c.NeedsRecovery); Assert.IsFalse(c.CanConfirm); Assert.AreEqual(0, rewards);
                await c.ConfirmAsync(quote, GuestShopPayment.Saturn); Assert.AreEqual(1, b.Purchases);
                await c.InspectAsync(Offer); Assert.AreEqual(2, b.Quotes); Assert.AreEqual(1, b.Purchases);
            }
        }
        [Test] public async Task DestroyDuringPurchaseCancelsAndRejectsEvenAnIgnoringLateBinding()
        {
            var b = new Binding(); var gate = new TaskCompletionSource<OnlineGeneralShopPurchase>(); b.PurchaseOverride = _ => gate.Task;
            int publications = 0, rewards = 0; var c = Controller(b, _ => { publications++; return true; }); c.Purchased += _ => rewards++;
            await c.OpenAsync(User, 10); await c.InspectAsync(Offer); var purchasing = c.ConfirmAsync(c.Quote, GuestShopPayment.Saturn);
            var token = b.LastCancel; c.Dispose(); Assert.IsTrue(token.IsCancellationRequested); Assert.IsTrue(b.Disposed); Assert.AreEqual(0, b.Listeners);
            gate.SetResult(b.Result); await CompleteHeldOperationAsync(purchasing, "Disposed purchase"); Assert.AreEqual(0, publications); Assert.AreEqual(0, rewards);
        }
        [TestCase(false)] [TestCase(true)] public async Task NavigationCancellationAndDestroySuppressLateQuoteAndReward(bool destroy)
        {
            var b = new Binding(); var quoteGate = new TaskCompletionSource<OnlineGeneralShopQuote>(); b.QuoteOverride = _ => quoteGate.Task;
            int publications = 0, rewards = 0; var c = Controller(b, _ => { publications++; return true; }); c.Purchased += _ => rewards++;
            await c.OpenAsync(User, 10); var inspection = c.InspectAsync(Offer); var token = b.LastCancel;
            if (destroy) c.Dispose(); else c.Leave(); Assert.IsTrue(token.IsCancellationRequested);
            quoteGate.SetResult(b.Quotation); await CompleteHeldOperationAsync(inspection, "Canceled inspection"); Assert.IsNull(c.Quote); Assert.AreEqual(0, b.Purchases);
            if (destroy) { Assert.AreEqual(0, publications); Assert.AreEqual(0, rewards); return; }
            b.QuoteOverride = null; await c.OpenAsync(User, 10); await c.InspectAsync(Offer);
            var purchaseGate = new TaskCompletionSource<OnlineGeneralShopPurchase>(); b.PurchaseOverride = _ => purchaseGate.Task;
            var purchase = c.ConfirmAsync(c.Quote, GuestShopPayment.Saturn); token = b.LastCancel; c.Leave();
            Assert.IsTrue(token.IsCancellationRequested); purchaseGate.SetResult(b.Result); await CompleteHeldOperationAsync(purchase, "Navigated purchase");
            Assert.AreEqual(1, publications, "A confirmed complete profile may refresh the same identity after navigation.");
            Assert.AreEqual(0, rewards); c.Dispose(); Assert.AreEqual(0, b.Listeners);
        }
        [Test] public async Task AccountChangeCannotPublishOrReconstructTheOldAccountsDetail()
        {
            var old = new Binding(); var next = new Binding { UserId = "ugs:Other", Quotation = Quote(user: "ugs:Other") };
            IGeneralShopCommerceBinding active = old; var gate = new TaskCompletionSource<OnlineGeneralShopPurchase>(); old.PurchaseOverride = _ => gate.Task;
            int publications = 0, rewards = 0;
            using (var c = new GeneralShopCommerceController(_ => Task.FromResult(active), _ => { publications++; return true; }))
            {
                c.Purchased += _ => rewards++; await c.OpenAsync(User, 10); await c.InspectAsync(Offer);
                var purchasing = c.ConfirmAsync(c.Quote, GuestShopPayment.Saturn); old.Revoke(); active = next;
                await c.OpenAsync(next.UserId, 10); gate.SetResult(old.Result); await CompleteHeldOperationAsync(purchasing, "Revoked account purchase");
                Assert.AreEqual(0, publications); Assert.AreEqual(0, rewards); Assert.IsNull(c.Quote); Assert.IsFalse(c.NeedsRecovery);
                Assert.AreEqual(0, old.Listeners); Assert.IsTrue(old.Disposed); Assert.AreEqual(1, next.Listeners);
            }
        }
        [Test] public async Task NewerCompleteProjectionInvalidatesOldConfirmationWithoutDeltaOrRequote()
        {
            var b = new Binding(); using (var c = Controller(b))
            {
                await c.OpenAsync(User, 10); await c.InspectAsync(Offer); var stale = c.Quote;
                c.ObserveProfile(Profile(11, 1, 0)); Assert.IsFalse(c.CanConfirm); Assert.IsNull(c.Quote);
                await c.ConfirmAsync(stale, GuestShopPayment.Saturn); Assert.AreEqual(0, b.Purchases); Assert.AreEqual(1, b.Quotes);
            }
        }
        [Test] public async Task ReceiptWithOlderSnapshotPreservesNewerProjectionWithoutApplyingHistoricalAmounts()
        {
            var b = new Binding(); var gate = new TaskCompletionSource<OnlineGeneralShopPurchase>(); b.PurchaseOverride = _ => gate.Task;
            int publications = 0, rewards = 0; var latest = Profile(20, 1, 0);
            using (var c = Controller(b, _ => { publications++; return true; }))
            {
                c.Purchased += _ => rewards++; await c.OpenAsync(User, 10); await c.InspectAsync(Offer);
                var purchase = c.ConfirmAsync(c.Quote, GuestShopPayment.Saturn); c.ObserveProfile(latest);
                gate.SetResult(b.Result); await CompleteHeldOperationAsync(purchase, "Purchase with newer projection"); Assert.AreEqual(0, publications); Assert.AreEqual(1, rewards);
                Assert.AreEqual(1, latest.Earthkens); Assert.AreEqual(0, latest.EarnedSaturnkens); Assert.IsFalse(c.NeedsRecovery);
            }
        }
        [Test] public async Task WrongAccountFactoryAndLateFactoryNeverReachTheShop()
        {
            var gate = new TaskCompletionSource<IGeneralShopCommerceBinding>(); var b = new Binding();
            using (var c = new GeneralShopCommerceController(_ => gate.Task, _ => throw new AssertionException("No publication")))
            {
                var opening = c.OpenAsync(User, 10); c.Leave(); gate.SetResult(b); await CompleteHeldOperationAsync(opening, "Late binding factory");
                Assert.IsTrue(b.Disposed); Assert.AreEqual(0, b.Discoveries); Assert.IsNull(c.Quote);
            }
            var foreign = new Binding { UserId = "ugs:Other" }; using (var c = Controller(foreign))
            { await c.OpenAsync(User, 10); Assert.AreEqual(0, foreign.Discoveries); Assert.IsTrue(foreign.Disposed); Assert.IsFalse(c.CanConfirm); }
        }
    }
}
