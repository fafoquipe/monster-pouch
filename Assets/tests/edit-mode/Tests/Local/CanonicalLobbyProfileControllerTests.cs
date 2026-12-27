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
    // Proposed EditMode acceptance tests. Explicit auth/HTTP doubles; no live account, migration or files.
    public sealed class CanonicalLobbyProfileControllerTests
    {
        static readonly string Hash = new string('a', 64), Migration = new string('b', 64);
        const string Match = "1234567890abcdef1234567890abcdef", Epoch = "fixture_epoch";
        static OnlineCanonicalCatalogue Catalogue(string hash = null)
        {
            var ids = GuestCharacterSkins.All.Select(d => d.CharacterId).Distinct().OrderBy(id => id, StringComparer.Ordinal).ToArray();
            var units = ids.Select((id, i) => new OnlineCanonicalUnit(id, i == 0, Array.Empty<string>())).ToList();
            for (int i = units.Count; i < 44; i++) units.Add(new OnlineCanonicalUnit("fixture" + i.ToString("D2"), false, Array.Empty<string>()));
            return new OnlineCanonicalCatalogue(hash ?? Hash, units);
        }
        sealed class Server : IOnlineAuthorityTransport
        {
            internal string Player = "Blue";
            internal string CatalogueHash = Hash;
            internal long Revision = 10, Trophies = 100, Highest = 1800, Earth = 25, Sun = 30, Saturn = 80;
            internal int Reads, Purchases, Status;
            internal string Error = "canonical_profile_migration_required";
            internal bool Fail;
            internal readonly HashSet<string> Owned = new HashSet<string>();
            internal readonly List<string> Routes = new List<string>();
            internal readonly List<string> Completed = new List<string> { "prior-match" };
            internal JObject Receipt;
            public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string body, int max, CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested(); Routes.Add(url);
                Assert.That(url, Does.StartWith("https://fixture.invalid/"));
                if (Status != 0) return Task.FromResult(Json(new JObject { ["error"] = Error }, Status));
                if (Fail) throw new IOException("fixture-unavailable");
                if (url.EndsWith("/purchase"))
                {
                    var request = JObject.Parse(body); string item = (string)request["entitlementId"];
                    // Brol remains 40 under the revised price policy; the projection never sets a price.
                    Assert.That(item, Is.EqualTo("skin:brol-decorated"));
                    GuestCharacterSkins.TryGet(item, out var d);
                    Purchases++; Saturn -= 40; Revision++; Owned.Add(item);
                    var result = Inventory(); result["status"] = "COMMITTED";
                    result["receipt"] = new JObject {
                        ["schema"] = 1, ["policy"] = OnlineCharacterSkinSession.PurchasePolicy, ["userId"] = "ugs:" + Player,
                        ["requestId"] = request["requestId"], ["entitlementId"] = item, ["characterId"] = d.CharacterId,
                        ["currency"] = "Saturnkens", ["debitedSaturnkens"] = 40, ["profileRevision"] = Revision,
                        ["earnedSaturnkensAfter"] = Saturn, ["highestTrophiesAtPurchase"] = Highest, ["createdAt"] = 1000, ["status"] = "COMMITTED" };
                    return Task.FromResult(Json(result));
                }
                Reads++;
                return Task.FromResult(Json(url.EndsWith("/progress") ? Profile() : Inventory()));
            }
            internal JObject Profile() => new JObject {
                ["schema"] = 1, ["userId"] = "ugs:" + Player, ["catalogueSha256"] = CatalogueHash, ["revision"] = Revision,
                ["trophies"] = Trophies, ["highestTrophies"] = Highest, ["earthkens"] = Earth, ["sunkens"] = Sun, ["earnedSaturnkens"] = Saturn,
                ["inventory"] = new JObject { ["characterIds"] = new JArray(GuestCharacterSkins.All.Select(d => d.CharacterId).Distinct().OrderBy(id => id, StringComparer.Ordinal)),
                    ["abilityAccess"] = new JObject { ["unrestricted"] = false, ["entries"] = new JArray() } },
                ["progress"] = new JObject { ["level"] = 3, ["experience"] = 19, ["unlocks"] = new JArray("road:1"), ["completedMatches"] = new JArray(Completed) },
                ["selectedLoadout"] = null, ["migration"] = new JObject { ["source"] = "owner-approved-legacy", ["proposalSha256"] = Migration }, ["receipt"] = Receipt?.DeepClone() };
            JObject Inventory() => new JObject { ["schema"] = 1, ["userId"] = "ugs:" + Player,
                ["authority"] = "canonical-earned-saturnkens", ["revision"] = Revision, ["earnedSaturnkens"] = Saturn,
                ["entitlements"] = new JArray(Owned.OrderBy(id => id, StringComparer.Ordinal).Select(id => {
                    GuestCharacterSkins.TryGet(id, out var d); return new JObject { ["id"] = id, ["characterId"] = d.CharacterId, ["active"] = true }; })) };
            internal void Win()
            {
                long before = Trophies; Revision++; Trophies += 30; Earth += 20; Sun += 20; Completed.Add(Match);
                Receipt = new JObject { ["contract"] = "eronya-match-admission-1", ["matchId"] = Match, ["epoch"] = Epoch,
                    ["users"] = new JArray("ugs:" + Player, "ugs:Red"), ["reason"] = "completed", ["winnerId"] = "ugs:" + Player,
                    ["finishedAt"] = 1000, ["policyId"] = "fixture-policy", ["policyVersion"] = 1, ["rewardPolicyId"] = "match-victory.20-20.v1",
                    ["awards"] = new JArray(new JObject { ["userId"] = "ugs:" + Player, ["outcome"] = "victory", ["delta"] = 30,
                        ["before"] = before, ["after"] = Trophies, ["revision"] = Revision, ["earthkensDelta"] = 20, ["sunkensDelta"] = 20,
                        ["earthkensAfter"] = Earth, ["sunkensAfter"] = Sun }) };
            }
            static OnlineAuthorityResponse Json(JObject value, int status = 200) =>
                new OnlineAuthorityResponse { Status = status, ContentType = "application/json", Body = value.ToString() };
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel) => throw new AssertionException("No WSS in lobby projection.");
        }
        sealed class Binding : ICanonicalLobbyProfileBinding, IOnlineMatchResolverIdentity
        {
            internal readonly Server Server;
            internal readonly OnlineCanonicalProfileClient Client;
            internal bool Authorized = true, Disposed;
            internal string AuthProfile = "profile-a";
            internal int Listeners, Disposals;
            internal Func<CancellationToken, Task<OnlineCanonicalProfile>> ReadOverride;
            Action revoked;
            public string PlayerId { get; }
            public string UserId => "ugs:" + PlayerId;
            public bool IsCurrent => Authorized && !Disposed && AuthProfile == "profile-a";
            public event Action Revoked { add { revoked += value; Listeners++; } remove { revoked -= value; Listeners--; } }
            internal Binding(Server server = null)
            { Server = server ?? new Server(); PlayerId = Server.Player; Client = new OnlineCanonicalProfileClient("https://fixture.invalid", this, Catalogue(Server.CatalogueHash), Server); }
            public Task<string> AccessTokenAsync(CancellationToken cancel)
            { cancel.ThrowIfCancellationRequested(); if (!IsCurrent) throw new InvalidOperationException("fixture-auth"); return Task.FromResult("fixture-token"); }
            public Task<OnlineCanonicalProfile> ReadAsync(CancellationToken cancel) => ReadOverride != null ? ReadOverride(cancel) : Client.ReadProgressAsync(cancel);
            internal void Revoke() { Authorized = false; revoked?.Invoke(); }
            public void Dispose() { if (Disposed) return; Disposed = true; Disposals++; Client.Dispose(); }
        }
        sealed class SkinBinding : ICharacterSkinCommerceBinding
        {
            internal readonly Binding Identity;
            readonly OnlineCharacterSkinSession session;
            internal Func<CancellationToken, Task<OnlineCharacterSkinView>> ReadOverride;
            public string UserId => Identity.UserId;
            public bool IsCurrent => Identity.IsCurrent;
            public event Action Revoked { add { Identity.Revoked += value; } remove { Identity.Revoked -= value; } }
            internal SkinBinding(Server server)
            { Identity = new Binding(server); session = new OnlineCharacterSkinSession("https://fixture.invalid", Identity, Catalogue(), server); }
            public Task<OnlineCharacterSkinView> ReadAsync(CancellationToken cancel) => ReadOverride != null ? ReadOverride(cancel) : session.ReadAsync(cancel);
            public Task<OnlineCharacterSkinSessionPurchase> PurchaseAsync(string item, CancellationToken cancel) => session.PurchaseAsync(item, cancel);
            public void Dispose() { session.Dispose(); Identity.Dispose(); }
        }
        sealed class Preferences : ICharacterSkinPreferences
        {
            internal readonly Dictionary<string, string> Values = new Dictionary<string, string>();
            public string Read(string key) => Values.TryGetValue(key, out var value) ? value : null;
            public void Write(string key, string value) => Values[key] = value;
        }
        static CanonicalLobbyProfileController Controller(Binding binding) =>
            new CanonicalLobbyProfileController(Hash, _ => Task.FromResult<ICanonicalLobbyProfileBinding>(binding));
        static async Task<OnlineCanonicalProfile> Snapshot(Server server, bool receipt = false)
        {
            using (var binding = new Binding(server))
                return receipt ? await binding.Client.ReadProgressAsync(Match, Epoch) : await binding.ReadAsync(default);
        }

        [Test] public async Task RenewedDuelIdentityReopensDetachedWalletWithoutReplayingRewards()
        {
            var old=new Binding();var fresh=new Binding(new Server{Revision=12,Earth=100,Sun=140,Trophies=150});
            int factories=0;
            using(var c=new CanonicalLobbyProfileController(Hash,_=>Task.FromResult<ICanonicalLobbyProfileBinding>(++factories==1?old:fresh)))
            {
                await c.RefreshAsync();old.Revoke();Assert.IsNull(c.Summary);
                var previous=await Snapshot(new Server{Revision=11,Earth=80,Sun=120,Trophies=120});
                await c.ObserveDuelProfileAsync(previous);
                Assert.AreEqual(150,c.Profile.Trophies);Assert.AreEqual(100,c.Summary.Earthkens);Assert.AreEqual(140,c.Summary.Sunkens);
                await c.ObserveDuelProfileAsync(previous);
                Assert.AreEqual(150,c.Profile.Trophies);Assert.AreEqual(1,fresh.Server.Reads);Assert.AreEqual(2,factories);
            }
        }
        [Test] public async Task DetachedDuelReceiptCannotFollowChangedPlayer()
        {
            var other=new Binding(new Server{Player="Other"});
            using(var c=Controller(other))
            {
                await c.ObserveDuelProfileAsync(await Snapshot(new Server()));
                Assert.IsNull(c.Profile);Assert.IsNull(c.Summary);Assert.AreEqual(0,other.Server.Reads);Assert.IsTrue(other.Disposed);
            }
        }
        [Test] public async Task UnboundDuelRefreshRejectsLateReplyAfterRevocation()
        {
            var first=new Binding();var late=new TaskCompletionSource<OnlineCanonicalProfile>();
            first.ReadOverride=_=>late.Task;
            using(var c=Controller(first))
            {
                var profile=await Snapshot(new Server());
                var pending=c.ObserveDuelProfileAsync(profile);Assert.IsTrue(c.Busy);
                first.Revoke();late.SetResult(profile);await pending;
                Assert.IsNull(c.Profile);Assert.IsNull(c.Summary);
            }
        }
        [Test] public async Task PostLinkRefreshWaitsForPreLinkDenialThenReadsSameAccountAgain()
        {
            var first = new Binding(); var linked = new Binding();
            var oldReply = new TaskCompletionSource<OnlineCanonicalProfile>();
            first.ReadOverride = _ => oldReply.Task; int factories = 0;
            using (var c = new CanonicalLobbyProfileController(Hash, _ =>
                Task.FromResult<ICanonicalLobbyProfileBinding>(++factories == 1 ? first : linked)))
            {
                var previous = c.RefreshAsync();
                var postLink = c.RefreshAfterPendingAsync(() => true);
                Assert.That(factories, Is.EqualTo(1)); Assert.That(postLink.IsCompleted, Is.False);
                oldReply.SetException(new OnlineCanonicalProfileFault("unauthorized", 403));
                await previous; await postLink;
                Assert.That(first.Disposals, Is.EqualTo(1)); Assert.That(factories, Is.EqualTo(2));
                Assert.That(linked.Server.Reads, Is.EqualTo(1)); Assert.That(c.Profile.UserId, Is.EqualTo("ugs:Blue"));
                Assert.That(c.State, Is.EqualTo(CanonicalLobbyProfileState.Ready));
            }
        }
        [Test] public async Task PostLinkRefreshDoesNotFollowChangedAccountWhileWaiting()
        {
            var binding = new Binding(); var release = new TaskCompletionSource<OnlineCanonicalProfile>();
            binding.ReadOverride = _ => release.Task; bool sameIdentity = true;
            using (var c = Controller(binding))
            {
                var previous = c.RefreshAsync(); var postLink = c.RefreshAfterPendingAsync(() => sameIdentity);
                sameIdentity = false; binding.Revoke();
                release.SetResult(await Snapshot(new Server())); await previous; await postLink;
                Assert.That(c.Profile, Is.Null); Assert.That(binding.Server.Reads, Is.Zero);
                Assert.That(c.State, Is.EqualTo(CanonicalLobbyProfileState.SignInRequired));
            }
        }
        [Test] public async Task PostLinkRefreshWithIdleCurrentAccountReadsOnlyOnce()
        {
            var binding = new Binding(); using (var c = Controller(binding))
            {
                await c.RefreshAfterPendingAsync(() => true);
                Assert.That(binding.Server.Reads, Is.EqualTo(1)); Assert.That(c.Profile, Is.Not.Null);
                await c.RefreshAfterPendingAsync(() => false);
                Assert.That(binding.Server.Reads, Is.EqualTo(1));
            }
        }

        [Test] public async Task NoExistingIdentityHasNoCanonicalBaselineOrNetwork()
        {
            int factories = 0;
            using (var c = new CanonicalLobbyProfileController(Hash, _ => { factories++; return Task.FromResult<ICanonicalLobbyProfileBinding>(null); }))
            {
                await c.RefreshAsync(); Assert.That(factories, Is.EqualTo(1));
                Assert.That(c.State, Is.EqualTo(CanonicalLobbyProfileState.SignInRequired));
                Assert.That(c.UsesCanonicalProfile, Is.False); Assert.That(c.Summary, Is.Null);
            }
        }
        [Test] public async Task ReadProjectsExactUgsIdentityAndEveryCanonicalField()
        {
            var binding = new Binding(); using (var c = Controller(binding))
            {
                await c.RefreshAsync(); Assert.That(c.Summary.ProfileId, Is.EqualTo("ugs:Blue"));
                Assert.That(c.Summary.Earthkens, Is.EqualTo(25)); Assert.That(c.Summary.Sunkens, Is.EqualTo(30));
                Assert.That(c.Profile.EarnedSaturnkens, Is.EqualTo(80)); Assert.That(c.Profile.Trophies, Is.EqualTo(100));
                Assert.That(c.Profile.HighestTrophies, Is.EqualTo(1800)); Assert.That(c.Profile.Level, Is.EqualTo(3));
                Assert.That(c.Profile.Experience, Is.EqualTo(19)); Assert.That(c.Profile.CompletedMatches, Is.EqualTo(new[] { "prior-match" }));
                Assert.That(binding.Server.Routes.All(route => route.EndsWith("/v2/match/progress", StringComparison.Ordinal)), Is.True);
                Assert.That(binding.Listeners, Is.EqualTo(1));
            }
            Assert.That(binding.Listeners, Is.Zero); Assert.That(binding.Disposals, Is.EqualTo(1));
        }
        [Test] public async Task MigrationRequiredPreservesLocalModeWithoutInventingCanonicalProfile()
        {
            var binding = new Binding(new Server { Status = 409 }); using (var c = Controller(binding))
            {
                await c.RefreshAsync(); Assert.That(c.State, Is.EqualTo(CanonicalLobbyProfileState.MigrationRequired));
                Assert.That(c.Profile, Is.Null); Assert.That(c.Summary, Is.Null); Assert.That(c.UsesCanonicalProfile, Is.False);
            }
        }
        [Test] public async Task TransientFailureAndCancellationKeepOnlyTheLastCanonicalProjection()
        {
            var binding = new Binding(); using (var c = Controller(binding))
            {
                await c.RefreshAsync(); var confirmed = c.Profile; binding.Server.Fail = true;
                await c.RefreshAsync(); Assert.That(c.Profile, Is.SameAs(confirmed)); Assert.That(c.UsesCanonicalProfile, Is.True);
                Assert.That(c.State, Is.EqualTo(CanonicalLobbyProfileState.Unavailable));
                var release = new TaskCompletionSource<OnlineCanonicalProfile>(); binding.ReadOverride = _ => release.Task;
                var read = c.RefreshAsync(); c.CancelRefresh();
                release.SetResult(await Snapshot(new Server { Revision = 99, Earth = 999 })); await read;
                Assert.That(c.Profile, Is.SameAs(confirmed)); Assert.That(c.Busy, Is.False);
            }
        }
        [Test] public async Task RevisionsAreMonotonicAcrossIndependentReadersAndConflictDoesNotPublish()
        {
            using (var c = Controller(new Binding()))
            {
                await c.RefreshAsync(); var newer = await Snapshot(new Server { Revision = 12, Earth = 2, Saturn = 20 });
                Assert.That(c.ObserveProfile(newer), Is.True);
                Assert.That(c.ObserveProfile(await Snapshot(new Server { Revision = 11 })), Is.False);
                Assert.That(c.ObserveProfile(await Snapshot(new Server { Revision = 12, Earth = 3, Saturn = 20 })), Is.False);
                Assert.That(c.Profile, Is.SameAs(newer)); Assert.That(c.Summary.Earthkens, Is.EqualTo(2));
                Assert.That(c.State, Is.EqualTo(CanonicalLobbyProfileState.Unavailable));
            }
        }
        [Test] public async Task NewEventWinsAgainstAnOlderInflightRead()
        {
            var binding = new Binding(); var release = new TaskCompletionSource<OnlineCanonicalProfile>();
            using (var c = Controller(binding))
            {
                await c.RefreshAsync(); binding.ReadOverride = _ => release.Task;
                var read = c.RefreshAsync(); var newer = await Snapshot(new Server { Revision = 12, Saturn = 20 });
                c.ObserveProfile(newer); release.SetResult(await Snapshot(new Server { Revision = 11 })); await read;
                Assert.That(c.Profile, Is.SameAs(newer)); Assert.That(c.State, Is.EqualTo(CanonicalLobbyProfileState.Ready));
            }
        }
        [Test] public async Task ExplicitReadOlderThanAnotherStreamRetainsReadyStateAndFullSnapshot()
        {
            var binding = new Binding(); using (var c = Controller(binding))
            {
                await c.RefreshAsync(); var newer = await Snapshot(new Server { Revision = 12, Saturn = 20 });
                c.ObserveProfile(newer); await c.RefreshAsync();
                Assert.That(c.Profile, Is.SameAs(newer)); Assert.That(c.State, Is.EqualTo(CanonicalLobbyProfileState.Ready));
                Assert.That(c.Busy, Is.False);
            }
        }
        [Test] public async Task ForeignAccountAndCatalogueCannotReplaceCurrentProjection()
        {
            using (var c = Controller(new Binding()))
            {
                await c.RefreshAsync(); var confirmed = c.Profile;
                Assert.That(c.ObserveProfile(await Snapshot(new Server { Player = "Other", Revision = 99 })), Is.False);
                Assert.That(c.ObserveProfile(await Snapshot(new Server { CatalogueHash = new string('c', 64), Revision = 99 })), Is.False);
                Assert.That(c.Profile, Is.SameAs(confirmed));
            }
        }
        [TestCase(false)] [TestCase(true)] public async Task SignoutExpiryOrAuthenticationProfileSwitchRevokesSynchronously(bool profileSwitch)
        {
            var binding = new Binding(); using (var c = Controller(binding))
            {
                await c.RefreshAsync(); if (profileSwitch) binding.AuthProfile = "profile-b"; else binding.Revoke();
                Assert.That(c.Profile, Is.Null); Assert.That(c.Summary, Is.Null); Assert.That(c.SkinView, Is.Null);
                Assert.That(c.UsesCanonicalProfile, Is.False); Assert.That(binding.Listeners, Is.Zero); Assert.That(binding.Disposals, Is.EqualTo(1));
            }
        }
        [TestCase(401)] [TestCase(403)] public async Task ServerAuthenticationRejectionClearsProjectionAndReleasesBinding(int status)
        {
            var binding = new Binding(); using (var c = Controller(binding))
            {
                await c.RefreshAsync(); binding.Server.Status = status; binding.Server.Error = "unauthorized";
                await c.RefreshAsync(); Assert.That(c.Profile, Is.Null); Assert.That(c.Summary, Is.Null);
                Assert.That(c.State, Is.EqualTo(CanonicalLobbyProfileState.SignInRequired));
                Assert.That(binding.Listeners, Is.Zero); Assert.That(binding.Disposals, Is.EqualTo(1));
            }
        }
        [Test] public async Task RevokedOldAccountCannotPublishOverNewAccount()
        {
            var old = new Binding(); var next = new Binding(new Server { Player = "Other", Earth = 7 });
            ICanonicalLobbyProfileBinding active = old; var release = new TaskCompletionSource<OnlineCanonicalProfile>();
            using (var c = new CanonicalLobbyProfileController(Hash, _ => Task.FromResult(active)))
            {
                await c.RefreshAsync(); old.ReadOverride = _ => release.Task; var pending = c.RefreshAsync();
                old.Revoke(); active = next; await c.RefreshAsync();
                release.SetResult(await Snapshot(new Server { Revision = 99, Earth = 999 })); await pending;
                Assert.That(c.Profile.UserId, Is.EqualTo("ugs:Other")); Assert.That(c.Profile.Earthkens, Is.EqualTo(7));
                Assert.That(old.Listeners, Is.Zero);
            }
        }
        [Test] public async Task LateFactoryResultIsDisposedAfterIdentityInvalidation()
        {
            var release = new TaskCompletionSource<ICanonicalLobbyProfileBinding>(); var candidate = new Binding();
            using (var c = new CanonicalLobbyProfileController(Hash, _ => release.Task))
            {
                var pending = c.RefreshAsync(); c.InvalidateIdentity(); release.SetResult(candidate); await pending;
                Assert.That(candidate.Disposed, Is.True); Assert.That(candidate.Server.Reads, Is.Zero); Assert.That(c.Profile, Is.Null);
            }
        }
        [Test] public async Task RestartRereadsServerInsteadOfCreatingOrRestoringASecondSave()
        {
            var server = new Server();
            using (var first = Controller(new Binding(server))) await first.RefreshAsync();
            server.Revision++; server.Earth = 8;
            using (var restarted = Controller(new Binding(server)))
            {
                Assert.That(restarted.Profile, Is.Null); await restarted.RefreshAsync();
                Assert.That(restarted.Profile.Earthkens, Is.EqualTo(8)); Assert.That(server.Reads, Is.EqualTo(2));
            }
        }
        [Test] public async Task ResultReplacesCompleteProfileAndRepeatedReceiptNeverAddsTwentyAgain()
        {
            var server = new Server(); using (var c = Controller(new Binding(server)))
            {
                await c.RefreshAsync(); server.Win(); var result = await Snapshot(server, true);
                c.ObserveProfile(result); c.ObserveProfile(result);
                Assert.That(c.Profile, Is.SameAs(result)); Assert.That(c.Profile.Trophies, Is.EqualTo(130));
                Assert.That(c.Profile.Earthkens, Is.EqualTo(45)); Assert.That(c.Profile.Sunkens, Is.EqualTo(50));
                Assert.That(c.Profile.EarnedSaturnkens, Is.EqualTo(80)); Assert.That(c.Profile.CompletedMatches, Does.Contain(Match));
                server.Receipt = null; await c.RefreshAsync(); Assert.That(c.Profile.Receipt, Is.Not.Null);
                Assert.That(c.Profile.Earthkens, Is.EqualTo(45)); Assert.That(c.Profile.Level, Is.EqualTo(3));
            }
        }
        [Test] public async Task SkinRefreshNullCannotEraseNewerResultAndNewProfileDropsStaleSkinPair()
        {
            var server = new Server(); using (var binding = new Binding(server))
            using (var c = Controller(new Binding(server)))
            using (var skins = new OnlineCharacterSkinSession("https://fixture.invalid", binding, Catalogue(), server))
            {
                await c.RefreshAsync(); var oldPair = await skins.ReadAsync(); c.ObserveSkinView(oldPair);
                server.Revision++; server.Earth = 45; var newer = await Snapshot(server); c.ObserveProfile(newer);
                Assert.That(c.SkinView, Is.Null); Assert.That(c.ObserveSkinView(null), Is.False);
                Assert.That(c.ObserveSkinView(oldPair), Is.False); Assert.That(c.Profile, Is.SameAs(newer));
            }
        }
        [Test] public async Task EquivalentProfileAndSkinRefreshNullKeepPairButConflictingSkinRevisionIsRejected()
        {
            var server = new Server(); using (var id = new Binding(server))
            using (var c = Controller(new Binding(server)))
            using (var skins = new OnlineCharacterSkinSession("https://fixture.invalid", id, Catalogue(), server))
            {
                await c.RefreshAsync(); var initialProfile = c.Profile; var confirmed = await skins.ReadAsync(); Assert.That(c.ObserveSkinView(confirmed), Is.True);
                await c.RefreshAsync(); c.ObserveSkinView(null); Assert.That(c.SkinView, Is.SameAs(confirmed));
                var conflictingServer = new Server(); conflictingServer.Owned.Add("skin:brol-decorated");
                using (var otherId = new Binding(conflictingServer))
                using (var other = new OnlineCharacterSkinSession("https://fixture.invalid", otherId, Catalogue(), conflictingServer))
                    Assert.That(c.ObserveSkinView(await other.ReadAsync()), Is.False);
                Assert.That(c.SkinView, Is.SameAs(confirmed)); Assert.That(c.Profile, Is.SameAs(initialProfile));
                Assert.That(c.Profile.Signature, Is.EqualTo(confirmed.Profile.Signature));
            }
        }
        [Test] public async Task PurchasePublishesCoherentLowerSaturnBalanceWithoutEquippingOrChangingOtherFields()
        {
            var server = new Server(); var preferences = new Preferences(); var skinBinding = new SkinBinding(server);
            using (var c = Controller(new Binding(server)))
            using (var commerce = new CharacterSkinCommerceController(_ => Task.FromResult<ICharacterSkinCommerceBinding>(skinBinding)))
            {
                await c.RefreshAsync(); var selection = new CharacterSkinSelection(commerce, preferences);
                commerce.ViewChanged += value => c.ObserveSkinView(value);
                await commerce.RefreshAsync(); var before = c.Profile;
                var brol = CharacterSkinCatalog.Find("brol-decorated"); await commerce.PurchaseAsync(brol);
                Assert.That(server.Purchases, Is.EqualTo(1)); Assert.That(c.Profile.EarnedSaturnkens, Is.EqualTo(40));
                Assert.That(c.SkinView.Revision, Is.EqualTo(c.Profile.Revision)); Assert.That(c.SkinView.Skins.EarnedSaturnkens, Is.EqualTo(40));
                Assert.That(c.Profile.Earthkens, Is.EqualTo(before.Earthkens)); Assert.That(c.Profile.Sunkens, Is.EqualTo(before.Sunkens));
                Assert.That(c.Profile.CompletedMatches, Is.EqualTo(before.CompletedMatches)); Assert.That(c.Profile.CharacterIds, Is.EqualTo(before.CharacterIds));
                Assert.That(selection.Selected(brol.CharacterId), Is.Null); Assert.That(preferences.Values, Is.Empty);
            }
        }
        [Test] public async Task ConcurrentRefreshIsCoalescedAndDisposalCancelsLatePublishAndUnsubscribes()
        {
            var binding = new Binding(); var c = Controller(binding); await c.RefreshAsync();
            var release = new TaskCompletionSource<OnlineCanonicalProfile>(); binding.ReadOverride = _ => release.Task;
            var a = c.RefreshAsync(); var b = c.RefreshAsync(); Assert.That(b, Is.SameAs(a));
            c.Dispose(); release.SetResult(await Snapshot(new Server { Revision = 99 })); await a;
            Assert.That(c.Profile, Is.Null); Assert.That(binding.Listeners, Is.Zero); Assert.That(binding.Disposals, Is.EqualTo(1));
        }
        static void Link(CanonicalLobbyProfileController lobby, CharacterSkinCommerceController commerce)
        {
            lobby.Changed += () => commerce.ObserveCanonicalProfile(lobby.Profile);
            commerce.ViewChanged += value => lobby.ObserveSkinView(value);
            commerce.IdentityRevoked += user => lobby.InvalidateIdentity(user);
            lobby.IdentityRevoked += user => commerce.InvalidateIdentity(user);
            commerce.ObserveCanonicalProfile(lobby.Profile);
        }
        [Test] public async Task LateSkinSnapshotCannotUndoTheNewerGlobalRevisionOrEnableBuying()
        {
            var server = new Server(); var skinBinding = new SkinBinding(server);
            using (var lobby = Controller(new Binding(server)))
            using (var commerce = new CharacterSkinCommerceController(_ => Task.FromResult<ICharacterSkinCommerceBinding>(skinBinding)))
            {
                await lobby.RefreshAsync(); Link(lobby, commerce);
                var old = await skinBinding.ReadAsync(default);
                var gate = new TaskCompletionSource<OnlineCharacterSkinView>(); skinBinding.ReadOverride = _ => gate.Task;
                var reading = commerce.RefreshAsync(); server.Revision++; server.Saturn = 20;
                await lobby.RefreshAsync(); gate.SetResult(old); await reading;
                Assert.That(lobby.Profile.EarnedSaturnkens, Is.EqualTo(20));
                Assert.That(commerce.View, Is.Null); Assert.That(commerce.State, Is.EqualTo(CharacterSkinCommerceState.Unavailable));
                Assert.That(commerce.CanPurchase(CharacterSkinCatalog.Find("wudo-nutcracker")), Is.False);
                skinBinding.ReadOverride = null; await commerce.RefreshAsync();
                Assert.That(commerce.View.Profile.EarnedSaturnkens, Is.EqualTo(20));
                Assert.That(commerce.CanPurchase(CharacterSkinCatalog.Find("wudo-nutcracker")), Is.False);
                Assert.That(server.Purchases, Is.Zero);
            }
        }
        [Test] public async Task AlreadyVisibleSkinPairIsWithdrawnWhenAnotherStreamAdvancesTheProfile()
        {
            var server = new Server(); var skinBinding = new SkinBinding(server);
            using (var lobby = Controller(new Binding(server)))
            using (var commerce = new CharacterSkinCommerceController(_ => Task.FromResult<ICharacterSkinCommerceBinding>(skinBinding)))
            {
                await lobby.RefreshAsync(); Link(lobby, commerce); await commerce.RefreshAsync();
                Assert.That(commerce.CanPurchase(CharacterSkinCatalog.Find("wudo-nutcracker")), Is.True);
                server.Revision++; server.Saturn = 20; await lobby.RefreshAsync();
                Assert.That(commerce.View, Is.Null);
                Assert.That(commerce.CanPurchase(CharacterSkinCatalog.Find("wudo-nutcracker")), Is.False);
                Assert.That(lobby.Profile.EarnedSaturnkens, Is.EqualTo(20));
            }
        }
        [TestCase(401, true)][TestCase(403, true)][TestCase(401, false)][TestCase(403, false)]
        public async Task ServerAuthorizationRejectionWithdrawsBothReaders(int status, bool fromSkin)
        {
            var server = new Server(); var profileBinding = new Binding(server); var skinBinding = new SkinBinding(server);
            using (var lobby = Controller(profileBinding))
            using (var commerce = new CharacterSkinCommerceController(_ => Task.FromResult<ICharacterSkinCommerceBinding>(skinBinding)))
            {
                await lobby.RefreshAsync(); Link(lobby, commerce); await commerce.RefreshAsync();
                server.Status = status; server.Error = "authentication_required";
                if (fromSkin) await commerce.RefreshAsync(); else await lobby.RefreshAsync();
                Assert.That(profileBinding.Authorized, Is.True, "The server rejected authorization before the local SDK noticed.");
                Assert.That(lobby.Profile, Is.Null); Assert.That(commerce.View, Is.Null);
                Assert.That(lobby.State, Is.EqualTo(CanonicalLobbyProfileState.SignInRequired));
                Assert.That(commerce.State, Is.EqualTo(CharacterSkinCommerceState.SignInRequired));
                Assert.That(profileBinding.Listeners, Is.Zero); Assert.That(skinBinding.Identity.Listeners, Is.Zero);
            }
        }
        [Test] public async Task TemporarySkinFailureDoesNotRevokeTheGlobalConfirmedProfile()
        {
            var server = new Server(); var skinBinding = new SkinBinding(server);
            using (var lobby = Controller(new Binding(server)))
            using (var commerce = new CharacterSkinCommerceController(_ => Task.FromResult<ICharacterSkinCommerceBinding>(skinBinding)))
            {
                await lobby.RefreshAsync(); Link(lobby, commerce); await commerce.RefreshAsync(); var confirmed = lobby.Profile;
                server.Status = 503; server.Error = "temporarily_unavailable"; await commerce.RefreshAsync();
                Assert.That(lobby.Profile, Is.SameAs(confirmed)); Assert.That(lobby.State, Is.EqualTo(CanonicalLobbyProfileState.Ready));
                Assert.That(commerce.View, Is.Null); Assert.That(commerce.State, Is.EqualTo(CharacterSkinCommerceState.Unavailable));
                Assert.That(skinBinding.Identity.Disposed, Is.False);
            }
        }

    }
}
