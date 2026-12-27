using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MonsterPouch.Local.Tests
{
    // All auth and HTTP below are declared doubles. No real account, network or wallet is used.
    public sealed class CharacterSkinCommerceControllerTests
    {
        const string Hash = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        const string Migration = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
        static CharacterSkin Brol => CharacterSkinCatalog.Find("brol-decorated");
        sealed class Preferences : ICharacterSkinPreferences
        {
            internal readonly Dictionary<string, string> Values = new Dictionary<string, string>();
            public string Read(string key) => Values.TryGetValue(key, out var v) ? v : "";
            public void Write(string key, string value) => Values[key] = value;
        }
        sealed class Binding : ICharacterSkinCommerceBinding, IOnlineMatchResolverIdentity
        {
            internal readonly Server Server = new Server();
            internal readonly OnlineCharacterSkinSession Session;
            readonly string player;
            internal bool Authorized = true, Disposed;
            internal string Profile = "bound", BoundProfile = "bound";
            internal int Reads, Purchases;
            internal Func<CancellationToken, Task<OnlineCharacterSkinView>> ReadOverride;
            internal Func<string, CancellationToken, Task<OnlineCharacterSkinSessionPurchase>> PurchaseOverride;
            public string PlayerId => player; // intentionally frozen even when the account becomes invalid
            public string UserId => "ugs:" + PlayerId;
            public bool IsCurrent => !Disposed && Authorized && Profile == BoundProfile;
            public event Action Revoked;
            internal Binding(string player = "CommerceFixture")
            {
                this.player = player; Server.Player = player;
                var units = GuestCharacterSkins.All.Select(d => new OnlineCanonicalUnit(d.CharacterId, d.CharacterId == "popow", Array.Empty<string>())).ToList();
                for (int i = 0; i < 39; i++) units.Add(new OnlineCanonicalUnit("fixture" + i.ToString("D2"), false, Array.Empty<string>()));
                Session = new OnlineCharacterSkinSession("https://fixture.invalid", this, new OnlineCanonicalCatalogue(Hash, units), Server);
            }
            public Task<string> AccessTokenAsync(CancellationToken cancel)
            { cancel.ThrowIfCancellationRequested(); if (!IsCurrent) throw new InvalidOperationException("private-auth-double"); return Task.FromResult("fictional-token"); }
            public Task<OnlineCharacterSkinView> ReadAsync(CancellationToken cancel)
            { Reads++; return ReadOverride != null ? ReadOverride(cancel) : Session.ReadAsync(cancel); }
            public Task<OnlineCharacterSkinSessionPurchase> PurchaseAsync(string item, CancellationToken cancel)
            { Purchases++; return PurchaseOverride != null ? PurchaseOverride(item, cancel) : Session.PurchaseAsync(item, cancel); }
            internal void SignOut() { Authorized = false; Revoked?.Invoke(); }
            public void Dispose() { if (Disposed) return; Disposed = true; Session.Dispose(); Revoked = null; }
        }
        sealed class Receipt { internal string Item; internal long Balance, Revision; }
        sealed class Server : IOnlineAuthorityTransport
        {
            internal string Player = "CommerceFixture";
            internal long Balance = 80, Revision = 10, Highest = 1800;
            internal int Debits, Calls, RejectStatus;
            internal string RejectCode = "unauthorized";
            internal bool LosePurchaseReply, FailReads;
            internal readonly HashSet<string> Characters = new HashSet<string>(GuestCharacterSkins.All.Select(x => x.CharacterId));
            internal readonly HashSet<string> Owned = new HashSet<string>();
            internal readonly List<string> RequestIds = new List<string>();
            readonly Dictionary<string, Receipt> receipts = new Dictionary<string, Receipt>();
            public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string body, int max, CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested(); Calls++;
                Assert.That(url, Does.StartWith("https://fixture.invalid/")); Assert.AreEqual("fictional-token", bearer);
                if (RejectStatus != 0) return Task.FromResult(Json(new JObject { ["error"] = RejectCode }, RejectStatus));
                if (url.EndsWith("/purchase"))
                {
                    var request = JObject.Parse(body); string id = (string)request["requestId"], item = (string)request["entitlementId"];
                    Assert.AreEqual("Saturnkens", (string)request["currency"]); RequestIds.Add(id);
                    GuestCharacterSkins.TryGet(item, out var definition);
                    bool replay = receipts.TryGetValue(id, out var receipt);
                    if (!replay)
                    {
                        if (!Characters.Contains(definition.CharacterId)) return Task.FromResult(Error("skin_character_required"));
                        if (definition.RequiresFinalTrophies && Highest < 1800) return Task.FromResult(Error("skin_trophy_milestone_required"));
                        if (Balance < definition.Price) return Task.FromResult(Error("skin_insufficient_funds"));
                        Balance -= definition.Price; Revision++; Debits++; Owned.Add(item);
                        receipt = new Receipt { Item = item, Balance = Balance, Revision = Revision }; receipts.Add(id, receipt);
                    }
                    Assert.AreEqual(item, receipt.Item);
                    var result = Inventory(); result["status"] = replay ? "ALREADY_APPLIED" : "COMMITTED";
                    result["receipt"] = new JObject {
                        ["schema"] = 1, ["policy"] = OnlineCharacterSkinSession.PurchasePolicy, ["userId"] = "ugs:" + Player,
                        ["requestId"] = id, ["entitlementId"] = item, ["characterId"] = definition.CharacterId, ["currency"] = "Saturnkens",
                        ["debitedSaturnkens"] = definition.Price, ["profileRevision"] = receipt.Revision, ["earnedSaturnkensAfter"] = receipt.Balance,
                        ["highestTrophiesAtPurchase"] = Highest, ["createdAt"] = 1000, ["status"] = "COMMITTED" };
                    if (LosePurchaseReply) { LosePurchaseReply = false; throw new IOException("private-transport-double"); }
                    return Task.FromResult(Json(result));
                }
                if (FailReads) throw new IOException("private-transport-double");
                return Task.FromResult(Json(url.EndsWith("/progress") ? Profile() : Inventory()));
            }
            JObject Inventory() => new JObject {
                ["schema"] = 1, ["userId"] = "ugs:" + Player, ["authority"] = "canonical-earned-saturnkens", ["revision"] = Revision,
                ["earnedSaturnkens"] = Balance, ["entitlements"] = new JArray(Owned.OrderBy(x => x, StringComparer.Ordinal).Select(id => {
                    GuestCharacterSkins.TryGet(id, out var d); return new JObject { ["id"] = id, ["characterId"] = d.CharacterId, ["active"] = true }; })) };
            JObject Profile() => new JObject {
                ["schema"] = 1, ["userId"] = "ugs:" + Player, ["catalogueSha256"] = Hash, ["revision"] = Revision,
                ["trophies"] = 100, ["highestTrophies"] = Highest, ["earthkens"] = 25, ["sunkens"] = 30, ["earnedSaturnkens"] = Balance,
                ["inventory"] = new JObject { ["characterIds"] = new JArray(Characters.OrderBy(x => x, StringComparer.Ordinal)),
                    ["abilityAccess"] = new JObject { ["unrestricted"] = false, ["entries"] = new JArray() } },
                ["progress"] = new JObject { ["level"] = 2, ["experience"] = 10, ["unlocks"] = new JArray("road:1"), ["completedMatches"] = new JArray("prior-match") },
                ["selectedLoadout"] = null, ["migration"] = new JObject { ["source"] = "owner-approved-legacy", ["proposalSha256"] = Migration }, ["receipt"] = null };
            static OnlineAuthorityResponse Json(JObject value, int status = 200) => new OnlineAuthorityResponse { Status = status, ContentType = "application/json", Body = value.ToString() };
            static OnlineAuthorityResponse Error(string code) => Json(new JObject { ["error"] = code }, 409);
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel) => throw new AssertionException("No WSS for wardrobe.");
        }
        static CharacterSkinCommerceController Controller(Binding binding) => new CharacterSkinCommerceController(_ => Task.FromResult<ICharacterSkinCommerceBinding>(binding));
        static async Task Complete(Task work)
        {
            Assert.That(await Task.WhenAny(work, Task.Delay(5000)), Is.SameAs(work), "The asynchronous fixture did not finish within five seconds.");
            await work;
        }

        [Test] public async Task NoExistingIdentityLeavesBaseAvailableWithoutNetworkOrCreation()
        {
            int factories = 0;
            using (var controller = new CharacterSkinCommerceController(_ => { factories++; return Task.FromResult<ICharacterSkinCommerceBinding>(null); }))
            {
                await controller.EnsureLoadedAsync();
                Assert.AreEqual(1, factories); Assert.AreEqual(CharacterSkinCommerceState.SignInRequired, controller.State);
                Assert.IsNull(controller.View); Assert.IsFalse(controller.CanPurchase(Brol)); Assert.IsFalse(controller.Busy);
                Assert.AreEqual(44, EconomyCharacterCatalog.Worlds.SelectMany(w => w.CharacterIds).Count());
                Assert.AreEqual(5, CharacterSkinCatalog.All.Count);
            }
        }
        [Test] public async Task CompleteViewOwnsOnlyCanonicalEntitlementsAndNeverEquipsOnPurchase()
        {
            var binding = new Binding(); var preferences = new Preferences();
            using (var controller = Controller(binding))
            {
                var selection = new CharacterSkinSelection(controller, preferences);
                preferences.Write(CharacterSkinSelection.PreferenceKey(binding.UserId, Brol.CharacterId), Brol.Id);
                await controller.RefreshAsync();
                Assert.IsNull(selection.Selected(Brol.CharacterId), "A preference cannot grant ownership."); preferences.Values.Clear();
                var events = new List<OnlineCharacterSkinView>(); controller.ViewChanged += events.Add;
                await controller.PurchaseAsync(Brol);
                Assert.IsTrue(selection.CanUse(Brol)); Assert.IsNull(selection.Selected(Brol.CharacterId)); Assert.IsEmpty(preferences.Values);
                Assert.AreEqual(40, controller.View.Profile.EarnedSaturnkens); Assert.AreEqual(25, controller.View.Profile.Earthkens);
                Assert.AreEqual(new[] { "prior-match" }, controller.View.Profile.CompletedMatches);
                Assert.AreSame(controller.View, events.Last()); Assert.IsTrue(events.Last().Skins.Owns(Brol.Entitlement));
                Assert.AreEqual(controller.View.Revision, controller.View.Skins.Revision); Assert.AreEqual(1, binding.Server.Debits);
            }
        }
        [TestCase("pombu-dragon")] [TestCase("bugrum-santa-claus")] [TestCase("floru-christmas-tree")]
        [TestCase("brol-decorated")] [TestCase("wudo-nutcracker")]
        public async Task EverySkinUsesItsApprovedPriceAndRequiresItsOwnCharacter(string id)
        {
            var binding = new Binding(); var skin = CharacterSkinCatalog.Find(id);
            using (var controller = Controller(binding))
            {
                binding.Server.Characters.Remove(skin.CharacterId); await controller.RefreshAsync(); Assert.IsFalse(controller.CanPurchase(skin));
                binding.Server.Characters.Add(skin.CharacterId); binding.Server.Revision++; binding.Server.Balance = skin.DisplaySaturnkensPrice-1;
                await controller.RefreshAsync(); Assert.IsFalse(controller.CanPurchase(skin));
                binding.Server.Revision++; binding.Server.Balance = skin.DisplaySaturnkensPrice; await controller.RefreshAsync(); Assert.IsTrue(controller.CanPurchase(skin));
                await controller.PurchaseAsync(skin); Assert.AreEqual(0, controller.View.Profile.EarnedSaturnkens); Assert.AreEqual(1, binding.Server.Debits);
            }
        }
        [TestCase(1799, false)] [TestCase(1800, true)] [TestCase(1900, true)]
        public async Task OnlyPombuUsesHistoricalMilestoneWhileCurrentTrophiesAreOneHundred(int highest, bool eligible)
        {
            var binding = new Binding(); binding.Server.Highest = highest;
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); Assert.AreEqual(100, controller.View.Profile.Trophies);
                Assert.AreEqual(eligible, controller.CanPurchase(CharacterSkinCatalog.Find("pombu-dragon")));
                Assert.IsTrue(controller.CanPurchase(Brol));
            }
        }
        [Test] public async Task FrozenPlayerIdWithChangedAuthenticationProfileRevokesOwnershipSynchronously()
        {
            var binding = new Binding(); binding.Server.Owned.Add(Brol.Entitlement);
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); var selection = new CharacterSkinSelection(controller, new Preferences());
                Assert.IsTrue(selection.CanUse(Brol)); binding.Profile = "other";
                Assert.IsFalse(selection.CanUse(Brol)); Assert.IsNull(controller.View); Assert.IsTrue(binding.Disposed);
                Assert.AreEqual(CharacterSkinCommerceState.SignInRequired, controller.State);
            }
        }
        [Test] public async Task SignOutEventRevokesImmediatelyWithoutAFrameOrOwnershipQuery()
        {
            var binding = new Binding(); binding.Server.Owned.Add(Brol.Entitlement);
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); bool revoked = false; controller.ViewChanged += v => revoked |= v == null;
                binding.SignOut(); Assert.IsTrue(revoked); Assert.IsTrue(binding.Disposed); Assert.IsFalse(controller.Busy);
            }
        }
        [Test] public async Task InvalidBindingBeforeReadNeverDispatchesHttp()
        {
            var binding = new Binding { Authorized = false };
            using (var controller = Controller(binding))
            { await controller.RefreshAsync(); Assert.AreEqual(0, binding.Server.Calls); Assert.IsNull(controller.View); Assert.IsTrue(binding.Disposed); }
        }
        [Test] public async Task AccountChangesDuringIgnoredAwaitNeverAdoptsOldView()
        {
            var binding = new Binding(); var stale = await binding.Session.ReadAsync(); var gate = new TaskCompletionSource<OnlineCharacterSkinView>();
            binding.ReadOverride = _ => gate.Task;
            using (var controller = Controller(binding))
            {
                var read = controller.RefreshAsync(); binding.Profile = "other"; gate.SetResult(stale); await Complete(read);
                Assert.IsNull(controller.View); Assert.IsTrue(binding.Disposed); Assert.IsFalse(controller.Busy);
            }
        }
        [TestCase(false)] [TestCase(true)] public async Task ExpirationOrProfileChangeDuringPurchaseCannotGrantOldOwnership(bool expire)
        {
            var binding = new Binding();
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); var result = await binding.Session.PurchaseAsync(Brol.Entitlement);
                var gate = new TaskCompletionSource<OnlineCharacterSkinSessionPurchase>(); binding.PurchaseOverride = (_, token) => gate.Task;
                var purchase = controller.PurchaseAsync(Brol);
                if (expire) binding.SignOut(); else binding.Profile = "new-profile";
                gate.SetResult(result); await Complete(purchase);
                Assert.IsNull(controller.View); Assert.IsFalse(controller.OwnsEntitlement(Brol.Entitlement));
                Assert.IsTrue(binding.Disposed); Assert.IsFalse(controller.NeedsPurchaseRecovery(Brol)); Assert.IsFalse(controller.Busy);
            }
        }
        [Test] public async Task AccountChangedBeforeClickCannotDispatchPurchase()
        {
            var binding = new Binding();
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); binding.Profile = "new-profile"; await controller.PurchaseAsync(Brol);
                Assert.AreEqual(0, binding.Purchases); Assert.AreEqual(0, binding.Server.Debits); Assert.IsNull(controller.View);
            }
        }
        [Test] public async Task SwitchingAccountsClearsOldOwnershipRecoveryAndBalance()
        {
            var first = new Binding(); var next = new Binding("AnotherFixture"); Binding active = first;
            first.Server.Balance = 40;
            using (var controller = new CharacterSkinCommerceController(_ => Task.FromResult<ICharacterSkinCommerceBinding>(active)))
            {
                await controller.RefreshAsync(); first.Server.LosePurchaseReply = true; await controller.PurchaseAsync(Brol);
                Assert.IsTrue(controller.NeedsPurchaseRecovery(Brol)); first.SignOut(); active = next;
                await controller.RefreshAsync(); Assert.AreEqual("ugs:AnotherFixture", controller.View.UserId);
                Assert.AreEqual(80, controller.View.Profile.EarnedSaturnkens); Assert.IsFalse(controller.OwnsEntitlement(Brol.Entitlement));
                Assert.IsFalse(controller.NeedsPurchaseRecovery(Brol)); Assert.IsTrue(controller.CanPurchase(Brol));
                Assert.AreEqual(1, first.Server.Debits); Assert.AreEqual(0, next.Server.Debits);
            }
        }
        [TestCase(false)] [TestCase(true)] public async Task ClosingOrDestroyingDiscardsLateReadDespiteIgnoredCancellation(bool destroy)
        {
            var binding = new Binding(); var stale = await binding.Session.ReadAsync(); var gate = new TaskCompletionSource<OnlineCharacterSkinView>();
            CancellationToken observed = default; binding.ReadOverride = token => { observed = token; return gate.Task; };
            var controller = Controller(binding); int published = 0; controller.ViewChanged += value => { if (value != null) published++; };
            var read = controller.RefreshAsync();
            if (destroy) controller.Dispose(); else controller.CancelOperation();
            Assert.IsTrue(observed.IsCancellationRequested); gate.SetResult(stale); await Complete(read);
            Assert.AreEqual(0, published); Assert.IsNull(controller.View); Assert.IsFalse(controller.Busy); controller.Dispose();
        }
        [Test] public async Task SupersededReadCannotReplaceNewGeneration()
        {
            var binding = new Binding(); var stale = await binding.Session.ReadAsync(); var gate = new TaskCompletionSource<OnlineCharacterSkinView>();
            binding.ReadOverride = _ => gate.Task;
            using (var controller = Controller(binding))
            {
                var old = controller.RefreshAsync(); controller.CancelOperation(); binding.ReadOverride = null;
                binding.Server.Revision++; binding.Server.Balance = 120; await controller.RefreshAsync();
                var expected = controller.View; gate.SetResult(stale); await Complete(old);
                Assert.AreSame(expected, controller.View); Assert.AreEqual(120, expected.Profile.EarnedSaturnkens);
            }
        }
        [Test] public async Task DoubleClickAndReadReentryDispatchOnlyOnePurchase()
        {
            var binding = new Binding(); var gate = new TaskCompletionSource<OnlineCharacterSkinSessionPurchase>();
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); binding.PurchaseOverride = (_, token) => gate.Task;
                var first = controller.PurchaseAsync(Brol); await controller.PurchaseAsync(Brol); await controller.RefreshAsync();
                Assert.AreEqual(1, binding.Purchases); Assert.AreEqual(1, binding.Reads);
                binding.PurchaseOverride = null; gate.SetResult(await binding.Session.PurchaseAsync(Brol.Entitlement)); await Complete(first);
                Assert.AreEqual(1, binding.Server.Debits); Assert.IsFalse(controller.Busy);
            }
        }
        [Test] public async Task LostCommittedReplyAllowsSameItemRetryEvenWithoutBalanceOrFallback()
        {
            var binding = new Binding(); binding.Server.Balance = 40;
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); binding.Server.LosePurchaseReply = true; await controller.PurchaseAsync(Brol);
                Assert.IsNull(controller.View); Assert.IsFalse(controller.OwnsEntitlement(Brol.Entitlement));
                Assert.IsTrue(controller.NeedsPurchaseRecovery(Brol)); Assert.IsTrue(controller.CanPurchase(Brol));
                Assert.IsFalse(controller.CanPurchase(CharacterSkinCatalog.Find("wudo-nutcracker")));
                await controller.PurchaseAsync(Brol);
                Assert.AreEqual(0, controller.View.Profile.EarnedSaturnkens); Assert.IsTrue(controller.OwnsEntitlement(Brol.Entitlement));
                Assert.IsFalse(controller.NeedsPurchaseRecovery(Brol)); Assert.AreEqual(1, binding.Server.Debits);
                Assert.AreEqual(2, binding.Server.RequestIds.Count); Assert.AreEqual(binding.Server.RequestIds[0], binding.Server.RequestIds[1]);
            }
        }
        [Test] public async Task PurchaseResponseAfterCloseIsIgnoredAndSameBindingRecoversOnRead()
        {
            var binding = new Binding();
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); var committed = await binding.Session.PurchaseAsync(Brol.Entitlement);
                var gate = new TaskCompletionSource<OnlineCharacterSkinSessionPurchase>(); binding.PurchaseOverride = (_, token) => gate.Task;
                var purchase = controller.PurchaseAsync(Brol); controller.CancelOperation(); gate.SetResult(committed); await Complete(purchase);
                Assert.IsNull(controller.View); Assert.IsTrue(controller.NeedsPurchaseRecovery(Brol));
                await controller.RefreshAsync(); Assert.IsTrue(controller.OwnsEntitlement(Brol.Entitlement));
                Assert.IsFalse(controller.NeedsPurchaseRecovery(Brol)); Assert.AreEqual(1, binding.Server.Debits);
            }
        }
        [TestCase(401)] [TestCase(403)] public async Task ServerAuthorizationFailureRevokesEvenWithValidLocalAuthFlags(int status)
        {
            var binding = new Binding();
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); binding.Server.RejectStatus = status; await controller.PurchaseAsync(Brol);
                Assert.IsNull(controller.View); Assert.IsTrue(binding.Disposed); Assert.IsFalse(controller.NeedsPurchaseRecovery(Brol));
                Assert.AreEqual(CharacterSkinCommerceState.SignInRequired, controller.State);
            }
        }
        [Test] public async Task DefinitiveRejectionClearsRecoveryAndUserCanExplicitlyRefresh()
        {
            var binding = new Binding();
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); binding.Server.Balance = 0; await controller.PurchaseAsync(Brol);
                Assert.IsFalse(controller.Busy); Assert.IsNull(controller.View); Assert.IsFalse(controller.NeedsPurchaseRecovery(Brol));
                binding.Server.Balance = 80; binding.Server.Revision++; await controller.RefreshAsync();
                Assert.IsTrue(controller.CanPurchase(Brol)); Assert.AreEqual(CharacterSkinCommerceState.Ready, controller.State);
            }
        }
        [Test] public async Task FailedReadWithdrawsOwnershipAndRetryRemainsUsable()
        {
            var binding = new Binding(); binding.Server.Owned.Add(Brol.Entitlement);
            using (var controller = Controller(binding))
            {
                await controller.RefreshAsync(); binding.Server.FailReads = true; await controller.RefreshAsync();
                Assert.IsNull(controller.View); Assert.IsFalse(controller.OwnsEntitlement(Brol.Entitlement)); Assert.IsFalse(controller.Busy);
                binding.Server.FailReads = false; await controller.RefreshAsync(); Assert.IsTrue(controller.OwnsEntitlement(Brol.Entitlement));
            }
        }
        [Test] public async Task FactoryCompletingAfterDisposeIsDisposedWithoutRead()
        {
            var binding = new Binding(); var gate = new TaskCompletionSource<ICharacterSkinCommerceBinding>();
            var controller = new CharacterSkinCommerceController(_ => gate.Task); var read = controller.RefreshAsync(); controller.Dispose();
            gate.SetResult(binding); await Complete(read); Assert.IsTrue(binding.Disposed); Assert.AreEqual(0, binding.Reads); Assert.IsNull(controller.View);
        }
    }
}
