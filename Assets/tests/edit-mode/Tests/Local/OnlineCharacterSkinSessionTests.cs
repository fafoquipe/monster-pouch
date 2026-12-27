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
    // Contract fixtures only. No account creation, real wallet, network, Unity lifecycle or Android evidence.
    public sealed class OnlineCharacterSkinSessionTests
    {
        const string Brol = "skin:brol-decorated", Pombu = "skin:pombu-dragon";
        const string Private = "private-fixture-authentication-text";
        static readonly string CatalogueHash = new string('a', 64), MigrationHash = new string('b', 64);

        sealed class Identity : IOnlineMatchResolverIdentity
        {
            public string PlayerId { get; set; } = "SessionFixture";
            internal bool Authorized = true;
            internal string Token = "fictional-session-bearer";
            internal int Reads;
            internal Action<int> OnRead;
            internal Func<CancellationToken, Task<string>> TokenReply;
            public Task<string> AccessTokenAsync(CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested(); Reads++; OnRead?.Invoke(Reads);
                if (!Authorized) throw new InvalidOperationException(Private);
                return TokenReply != null ? TokenReply(cancel) : Task.FromResult(Token);
            }
        }

        sealed class Receipt
        {
            internal string Entitlement, Status;
            internal long Revision, Balance, Debit, Highest;
        }

        // An explicit in-memory SERVER double. Its arithmetic simulates a remote atomic debit;
        // no production session/profile is mutated by a test to authorize a purchase.
        sealed class Server : IOnlineAuthorityTransport
        {
            internal string Player = "SessionFixture";
            internal long Revision = 10, Balance = 80, Highest = 1800;
            internal HashSet<string> Characters = new HashSet<string>(GuestCharacterSkins.All.Select(d => d.CharacterId), StringComparer.Ordinal);
            internal readonly HashSet<string> Owned = new HashSet<string>(StringComparer.Ordinal);
            internal readonly Dictionary<string, Receipt> Receipts = new Dictionary<string, Receipt>(StringComparer.Ordinal);
            internal readonly List<string> Urls = new List<string>(), Bodies = new List<string>();
            internal Func<string, string, CancellationToken, Task<OnlineAuthorityResponse>> Handler;
            internal int Debits;

            public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string body, int max, CancellationToken cancel)
            {
                Assert.That(url, Does.StartWith("https://fixture.invalid/v2/match/"));
                Assert.That(bearer, Is.Not.Null.And.Not.Empty);
                Assert.That(max, Is.EqualTo(url.EndsWith("/progress") ? OnlineCanonicalProfileClient.MaxResponseBytes : OnlineCharacterSkinClient.MaxResponseBytes));
                Urls.Add(url); Bodies.Add(body);
                return Handler != null ? Handler(url, body, cancel) : Task.FromResult(Reply(url, body));
            }
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel) =>
                throw new AssertionException("Skin sessions never open WSS.");

            internal JObject Profile() => new JObject
            {
                ["schema"] = 1, ["userId"] = "ugs:" + Player, ["catalogueSha256"] = CatalogueHash,
                ["revision"] = Revision, ["trophies"] = 100, ["highestTrophies"] = Highest,
                ["earthkens"] = 25, ["sunkens"] = 30, ["earnedSaturnkens"] = Balance,
                ["inventory"] = new JObject
                {
                    ["characterIds"] = new JArray(Characters.OrderBy(id => id, StringComparer.Ordinal)),
                    ["abilityAccess"] = new JObject { ["unrestricted"] = false, ["entries"] = new JArray() }
                },
                ["progress"] = new JObject { ["level"] = 2, ["experience"] = 10, ["unlocks"] = new JArray("road:1"), ["completedMatches"] = new JArray("old-match") },
                ["selectedLoadout"] = null,
                ["migration"] = new JObject { ["source"] = "owner-approved-legacy", ["proposalSha256"] = MigrationHash },
                ["receipt"] = null
            };
            internal JObject Inventory() => new JObject
            {
                ["schema"] = 1, ["userId"] = "ugs:" + Player, ["authority"] = "canonical-earned-saturnkens",
                ["revision"] = Revision, ["earnedSaturnkens"] = Balance,
                ["entitlements"] = new JArray(Owned.OrderBy(id => id, StringComparer.Ordinal).Select(id =>
                {
                    GuestCharacterSkins.TryGet(id, out var definition);
                    return new JObject { ["id"] = id, ["characterId"] = definition.CharacterId, ["active"] = true };
                }))
            };
            internal OnlineAuthorityResponse Reply(string url, string body)
            {
                if (url.EndsWith("/progress")) { Assert.That(body, Is.EqualTo("{}")); return Json(Profile()); }
                if (url.EndsWith("/inventory")) { Assert.That(body, Is.EqualTo("{}")); return Json(Inventory()); }
                Assert.That(url, Does.EndWith("/skins/purchase"));
                var request = JObject.Parse(body);
                CollectionAssert.AreEquivalent(new[] { "requestId", "entitlementId", "currency" }, request.Properties().Select(p => p.Name));
                Assert.That((string)request["currency"], Is.EqualTo("Saturnkens"));
                string key = (string)request["requestId"], item = (string)request["entitlementId"];
                Assert.That(GuestCharacterSkins.ValidRequestId(key), Is.True);
                Assert.That(GuestCharacterSkins.TryGet(item, out var definition), Is.True);
                bool replay = Receipts.TryGetValue(key, out var receipt);
                if (replay) Assert.That(receipt.Entitlement, Is.EqualTo(item));
                else
                {
                    bool alreadyOwned = Owned.Contains(item);
                    if (!alreadyOwned)
                    {
                        if (!Characters.Contains(definition.CharacterId)) return Error("skin_character_required", 409);
                        if (definition.RequiresFinalTrophies && Highest < GuestProgressionCatalogue.FinalTrophies) return Error("skin_trophy_milestone_required", 409);
                        if (Balance < definition.Price) return Error("skin_insufficient_funds", 409);
                        Balance -= definition.Price; Revision++; Debits++; Owned.Add(item);
                    }
                    receipt = new Receipt { Entitlement = item, Status = alreadyOwned ? "ALREADY_OWNED" : "COMMITTED",
                        Revision = Revision, Balance = Balance, Debit = alreadyOwned ? 0 : definition.Price, Highest = Highest };
                    Receipts.Add(key, receipt);
                }
                var result = Inventory(); result["status"] = replay ? "ALREADY_APPLIED" : receipt.Status;
                result["receipt"] = new JObject
                {
                    ["schema"] = 1, ["policy"] = "eronya-character-skins-v2-2026-12-10", ["userId"] = "ugs:" + Player,
                    ["requestId"] = key, ["entitlementId"] = item, ["characterId"] = definition.CharacterId,
                    ["currency"] = "Saturnkens", ["debitedSaturnkens"] = receipt.Debit, ["profileRevision"] = receipt.Revision,
                    ["earnedSaturnkensAfter"] = receipt.Balance, ["highestTrophiesAtPurchase"] = receipt.Highest,
                    ["createdAt"] = 100000, ["status"] = receipt.Status
                };
                return Json(result);
            }
            internal string[] Routes => Urls.Select(u => u.Substring(u.LastIndexOf('/') + 1)).ToArray();
            internal string[] Purchases => Bodies.Where(b => b.Contains("\"requestId\"")).ToArray();
        }

        static OnlineAuthorityResponse Json(JObject body, int status = 200) =>
            new OnlineAuthorityResponse { Status = status, ContentType = "application/json; charset=utf-8", Body = body.ToString() };
        static OnlineAuthorityResponse Error(string code, int status) => Json(new JObject { ["error"] = code }, status);
        static OnlineCanonicalCatalogue Catalogue()
        {
            var units = GuestCharacterSkins.All.Select(d => new OnlineCanonicalUnit(d.CharacterId, d.CharacterId == "popow", Array.Empty<string>())).ToList();
            for (int i = 0; i < 39; i++) units.Add(new OnlineCanonicalUnit("fixture" + i.ToString("D2"), false, Array.Empty<string>()));
            return new OnlineCanonicalCatalogue(CatalogueHash, units);
        }
        static OnlineCharacterSkinSession Session(Server server, Identity identity = null) =>
            new OnlineCharacterSkinSession("https://fixture.invalid", identity ?? new Identity { PlayerId = server.Player }, Catalogue(), server);
        static void AssertPrivate(Exception error)
        { Assert.That(error.ToString(), Does.Not.Contain(Private)); Assert.That(error.InnerException, Is.Null); }

        // NUnit's synchronous ThrowsAsync/CatchAsync blocks Unity's captured context for
        // genuinely suspended operations. Await here so the editor can resume cancellation.
        static Task<T> ExpectExactAsync<T>(Func<Task> action) where T:Exception => ExpectAsync<T>(action,true);
        static Task<T> ExpectCatchAsync<T>(Func<Task> action) where T:Exception => ExpectAsync<T>(action,false);
        static async Task<T> ExpectAsync<T>(Func<Task> action,bool exact) where T:Exception
        {
            Exception observed=null;
            try
            {
                var task=action();
                var completed=await Task.WhenAny(task,Task.Delay(10000));
                Assert.That(completed,Is.SameAs(task),"Fixture operation did not finish within ten seconds.");
                await task;
            }
            catch(Exception error){observed=error;}
            Assert.That(observed,Is.Not.Null,"Expected an exception.");
            if(exact)Assert.That(observed.GetType(),Is.EqualTo(typeof(T)));
            else Assert.That(observed,Is.InstanceOf<T>());
            return (T)observed;
        }

        [Test] public async Task ReadPublishesCompleteImmutablePairAndAuthenticatedOptionalCache()
        {
            var server = new Server(); var identity = new Identity();
            using (var session = Session(server, identity))
            {
                Assert.That(await session.GetCachedViewAsync(), Is.Null);
                var view = await session.ReadAsync(); Assert.That(await session.GetCachedViewAsync(), Is.SameAs(view));
                Assert.That(view.UserId, Is.EqualTo("ugs:SessionFixture")); Assert.That(view.Revision, Is.EqualTo(10));
                Assert.That(view.Skins.Revision, Is.EqualTo(view.Profile.Revision)); Assert.That(view.Profile.EarnedSaturnkens, Is.EqualTo(80));
                Assert.That(view.Profile.Earthkens, Is.EqualTo(25)); Assert.That(view.Profile.Sunkens, Is.EqualTo(30));
                Assert.That(view.Profile.Level, Is.EqualTo(2)); Assert.That(view.Profile.Experience, Is.EqualTo(10));
                Assert.That(view.Profile.Unlocks, Is.EqualTo(new[] { "road:1" })); Assert.That(view.Profile.CompletedMatches, Is.EqualTo(new[] { "old-match" }));
                Assert.That(view.Profile.MigrationProposalSha256, Is.EqualTo(MigrationHash)); Assert.That(view.Profile.CatalogueSha256, Is.EqualTo(CatalogueHash));
                Assert.That(view.Evaluate("skin:unknown"), Is.EqualTo(OnlineCharacterSkinEligibility.UnknownSkin));
                Assert.Throws<NotSupportedException>(() => ((IList<string>)view.Profile.CharacterIds).Add("foreign"));
                Assert.Throws<NotSupportedException>(() => ((IList<string>)view.Skins.Entitlements).Add(Brol));
                Assert.That(identity.Reads, Is.GreaterThanOrEqualTo(10)); Assert.That(server.Routes, Is.EqualTo(new[] { "progress", "inventory" }));
            }
        }

        [Test] public async Task RecreatedSessionRecoversCommittedLostResponseWithSameIdDespiteCurrentZeroBalance()
        {
            var server = new Server { Balance = 40 }; bool lose = true;
            server.Handler = (url, body, token) =>
            {
                var response = server.Reply(url, body);
                if (url.EndsWith("/purchase") && lose) { lose = false; throw new IOException(Private); }
                return Task.FromResult(response);
            };
            using (var first = Session(server))
            {
                AssertPrivate(await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await first.PurchaseAsync(Brol)));
                Assert.That(await first.GetCachedViewAsync(), Is.Null);
            }
            using (var recreated = Session(server))
            {
                var before = await recreated.ReadAsync(); Assert.That(before.Skins.EarnedSaturnkens, Is.Zero);
                var result = await recreated.PurchaseAsync(Brol);
                Assert.That(result.Status, Is.EqualTo("ALREADY_APPLIED")); Assert.That(result.OriginalDebit, Is.EqualTo(40));
                Assert.That(result.View.Skins.EarnedSaturnkens, Is.Zero); Assert.That(result.View.Skins.Owns(Brol), Is.True);
                Assert.That(server.Purchases[0], Is.EqualTo(server.Purchases[1])); Assert.That(server.Debits, Is.EqualTo(1));
                Assert.That(result.RequestId, Does.Match("^skin_v2_[0-9a-f]{64}$"));
            }
        }

        [Test] public async Task ConfirmedPurchaseWithFailedRefreshRetainsSameIdForNextAttempt()
        {
            var server = new Server(); bool failRefresh = true;
            server.Handler = (url, body, token) =>
            {
                if (url.EndsWith("/progress") && failRefresh) throw new IOException(Private);
                return Task.FromResult(server.Reply(url, body));
            };
            using (var session = Session(server))
            {
                await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.PurchaseAsync(Brol));
                Assert.That(await session.GetCachedViewAsync(), Is.Null); Assert.That(server.Debits, Is.EqualTo(1));
                failRefresh = false; var result = await session.PurchaseAsync(Brol);
                Assert.That(result.Status, Is.EqualTo("ALREADY_APPLIED")); Assert.That(result.View.Skins.EarnedSaturnkens, Is.EqualTo(40));
                Assert.That(server.Purchases[0], Is.EqualTo(server.Purchases[1])); Assert.That(server.Debits, Is.EqualTo(1));
            }
        }

        [Test] public async Task HistoricalReceiptNeverSubtractsFromCurrentRewardedProjectionOrEquips()
        {
            var server = new Server(); bool reward = true;
            server.Handler = (url, body, token) =>
            {
                var response = server.Reply(url, body);
                if (url.EndsWith("/purchase") && reward) { reward = false; server.Balance += 5; server.Revision++; }
                return Task.FromResult(response);
            };
            using (var session = Session(server))
            {
                var first = await session.PurchaseAsync(Brol); var retry = await session.PurchaseAsync(Brol);
                Assert.That(first.OriginalDebit, Is.EqualTo(40)); Assert.That(retry.OriginalDebit, Is.EqualTo(40));
                Assert.That(first.View.Skins.EarnedSaturnkens, Is.EqualTo(45)); Assert.That(retry.View.Profile.EarnedSaturnkens, Is.EqualTo(45));
                Assert.That(retry.View.Revision, Is.EqualTo(12)); Assert.That(retry.View.Profile.SelectedLoadout, Is.Null);
                Assert.That(retry.View.Profile.Earthkens, Is.EqualTo(25)); Assert.That(retry.View.Profile.Sunkens, Is.EqualTo(30));
                Assert.That(server.Routes, Is.EqualTo(new[] { "purchase", "progress", "inventory", "purchase", "progress", "inventory" }));
            }
        }

        [Test] public async Task AlreadyOwnedUsesZeroHistoricalDebitAndStillRefreshesBothProjections()
        {
            var server = new Server { Balance = 0 }; server.Owned.Add(Brol);
            using (var session = Session(server))
            {
                var result = await session.PurchaseAsync(Brol);
                Assert.That(result.Status, Is.EqualTo("ALREADY_OWNED")); Assert.That(result.OriginalDebit, Is.Zero);
                Assert.That(result.View.Evaluate(Brol), Is.EqualTo(OnlineCharacterSkinEligibility.AlreadyOwned));
                Assert.That(server.Debits, Is.Zero); Assert.That(server.Routes, Is.EqualTo(new[] { "purchase", "progress", "inventory" }));
            }
        }

        [Test] public async Task StableKeysAreDistinctForEveryItemAndAccountAndMatchPinnedPolicyVector()
        {
            var server = new Server { Balance = 240 }; var keys = new List<string>();
            using (var session = Session(server))
                foreach (var definition in GuestCharacterSkins.All) keys.Add((await session.PurchaseAsync(definition.EntitlementId)).RequestId);
            Assert.That(keys.Distinct(StringComparer.Ordinal).Count(), Is.EqualTo(5));
            var brol = (string)JObject.Parse(server.Purchases.Single(b => (string)JObject.Parse(b)["entitlementId"] == Brol))["requestId"];
            Assert.That(brol, Is.EqualTo("skin_v2_c1ee9d9d7df10b9a90700fb7f242c2f6e28d555d03bb89d10c57592eb3e31e23"));
            var other = new Server { Player = "OtherFixture" };
            using (var session = Session(other)) Assert.That((await session.PurchaseAsync(Brol)).RequestId, Is.Not.EqualTo(brol));
            Assert.That(OnlineCharacterSkinSession.PurchasePolicy, Is.EqualTo("eronya-character-skins-v2-2026-12-10"));
        }

        [TestCase("skin:pombu-dragon")][TestCase("skin:bugrum-santa-claus")][TestCase("skin:floru-christmas-tree")]
        [TestCase("skin:brol-decorated")][TestCase("skin:wudo-nutcracker")]
        public async Task EachSkinUsesItsApprovedPriceInSnapshotAdvice(string item)
        {
            GuestCharacterSkins.TryGet(item,out var definition);
            var server = new Server { Balance = definition.Price };
            using (var session = Session(server))
            {
                Assert.That(definition.Price, Is.EqualTo(item==Pombu||item=="skin:wudo-nutcracker"?60:40));
                Assert.That((await session.ReadAsync()).Evaluate(item), Is.EqualTo(OnlineCharacterSkinEligibility.Eligible));
                server.Balance = definition.Price-1; server.Revision++;
                Assert.That((await session.ReadAsync()).Evaluate(item), Is.EqualTo(OnlineCharacterSkinEligibility.InsufficientFunds));
                var error = await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.PurchaseAsync(item));
                Assert.That(error.Code, Is.EqualTo("skin_insufficient_funds")); Assert.That(server.Purchases.Length, Is.EqualTo(1));
                Assert.That(server.Debits, Is.Zero); Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }

        [TestCase(1799, OnlineCharacterSkinEligibility.TrophyMilestoneRequired)]
        [TestCase(1800, OnlineCharacterSkinEligibility.Eligible)]
        [TestCase(1900, OnlineCharacterSkinEligibility.Eligible)]
        public async Task PombuUsesHistoricalMaximumAtEighteenHundredNotCurrentTrophies(long highest, OnlineCharacterSkinEligibility expected)
        {
            var server = new Server { Highest = highest };
            using (var session = Session(server))
            {
                var view = await session.ReadAsync(); Assert.That(view.Profile.Trophies, Is.EqualTo(100));
                Assert.That(view.Evaluate(Pombu), Is.EqualTo(expected));
                Assert.That(view.Evaluate(Brol), Is.EqualTo(OnlineCharacterSkinEligibility.Eligible));
                if (highest == 1799)
                {
                    Assert.That((await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.PurchaseAsync(Pombu))).Code,
                        Is.EqualTo("skin_trophy_milestone_required"));
                    server.Highest = 1800; server.Revision++;
                }
                Assert.That((await session.PurchaseAsync(Pombu)).View.Skins.Owns(Pombu), Is.True);
            }
        }

        [TestCase("skin:pombu-dragon")][TestCase("skin:bugrum-santa-claus")][TestCase("skin:floru-christmas-tree")]
        [TestCase("skin:brol-decorated")][TestCase("skin:wudo-nutcracker")]
        public async Task EverySkinRequiresItsCanonicalCharacterAndServerRemainsDecisive(string item)
        {
            var server = new Server(); GuestCharacterSkins.TryGet(item, out var definition); server.Characters.Remove(definition.CharacterId);
            using (var session = Session(server))
            {
                Assert.That((await session.ReadAsync()).Evaluate(item), Is.EqualTo(OnlineCharacterSkinEligibility.CharacterRequired));
                Assert.That((await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.PurchaseAsync(item))).Code, Is.EqualTo("skin_character_required"));
                Assert.That(server.Purchases.Length, Is.EqualTo(1)); Assert.That(server.Debits, Is.Zero);
            }
        }

        [Test] public async Task EligibleSnapshotCannotOverrideServerRejectionOrProvideFallback()
        {
            var server = new Server();
            using (var session = Session(server))
            {
                Assert.That((await session.ReadAsync()).Evaluate(Brol), Is.EqualTo(OnlineCharacterSkinEligibility.Eligible));
                server.Handler = (u, b, c) => Task.FromResult(Error("skin_insufficient_funds", 409));
                var fault = await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.PurchaseAsync(Brol));
                Assert.That(fault.Code, Is.EqualTo("skin_insufficient_funds")); Assert.That(fault.Status, Is.EqualTo(409));
                Assert.That(await session.GetCachedViewAsync(), Is.Null); Assert.That(server.Debits, Is.Zero);
            }
        }

        [Test] public async Task FrozenPlayerIdWithChangedAuthenticationProfileFailsBeforeDispatchAndClearsCache()
        {
            var server = new Server(); var identity = new Identity();
            using (var session = Session(server, identity))
            {
                await session.ReadAsync(); int calls = server.Urls.Count; identity.Authorized = false;
                var error = await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.PurchaseAsync(Brol));
                Assert.That(error.Code, Is.EqualTo("skin-session-authentication-required")); AssertPrivate(error);
                Assert.That(identity.PlayerId, Is.EqualTo("SessionFixture")); Assert.That(server.Urls.Count, Is.EqualTo(calls));
                identity.Authorized = true; Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }

        [TestCase("progress")][TestCase("inventory")][TestCase("purchase")]
        public async Task FrozenPlayerIdWithProfileChangedDuringTransportRejectsLateBody(string route)
        {
            var server = new Server(); var identity = new Identity(); var release = new TaskCompletionSource<OnlineAuthorityResponse>();
            using (var session = Session(server, identity))
            {
                await session.ReadAsync(); OnlineAuthorityResponse late = null;
                server.Handler = (u, b, c) =>
                {
                    var response = server.Reply(u, b);
                    if (!u.EndsWith("/" + route)) return Task.FromResult(response);
                    late = response; return release.Task;
                };
                Task pending = route == "purchase" ? (Task)session.PurchaseAsync(Brol) : session.ReadAsync();
                Assert.That(late, Is.Not.Null); identity.Authorized = false; release.SetResult(late);
                AssertPrivate(await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await pending));
                identity.Authorized = true; Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }

        [TestCase("before")][TestCase("during-token")]
        public async Task ChangedPlayerBeforeOrDuringIdentityAwaitCannotSend(string stage)
        {
            var server = new Server(); var identity = new Identity();
            using (var session = Session(server, identity))
            {
                await session.ReadAsync(); int calls = server.Urls.Count;
                if (stage == "before")
                {
                    identity.PlayerId = "OtherFixture";
                    Assert.That((await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.PurchaseAsync(Brol))).Code, Is.EqualTo("skin-session-identity-changed"));
                }
                else
                {
                    var release = new TaskCompletionSource<string>(); identity.TokenReply = c => release.Task;
                    var pending = session.PurchaseAsync(Brol); identity.PlayerId = "OtherFixture"; release.SetResult(identity.Token);
                    Assert.That((await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await pending)).Code, Is.EqualTo("skin-session-identity-changed"));
                }
                Assert.That((await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.GetCachedViewAsync())).Code, Is.EqualTo("skin-session-identity-changed"));
                Assert.That(server.Urls.Count, Is.EqualTo(calls)); identity.PlayerId = "SessionFixture"; identity.TokenReply = null;
                Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }

        [Test] public async Task FrozenAccountInvalidatedAtFinalSessionValidationCannotPublishCompletePair()
        {
            var server = new Server(); var identity = new Identity();
            server.Handler = (u, b, c) =>
            {
                var response = server.Reply(u, b);
                if (u.EndsWith("/inventory"))
                {
                    int finalRead = identity.Reads + 2; // Skin client post-response check, then session publication check.
                    identity.OnRead = count => { if (count == finalRead) identity.Authorized = false; };
                }
                return Task.FromResult(response);
            };
            using (var session = Session(server, identity))
            {
                Assert.That((await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.ReadAsync())).Code,
                    Is.EqualTo("skin-session-authentication-required"));
                identity.Authorized = true; identity.OnRead = null; Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }

        [TestCase(false)][TestCase(true)]
        public async Task FrozenProfileChangeDuringIdentityAwaitIsDetectedAgainBeforeReturningCacheOrDispatching(bool cached)
        {
            var server = new Server(); var identity = new Identity();
            using (var session = Session(server, identity))
            {
                await session.ReadAsync(); int calls = server.Urls.Count; var release = new TaskCompletionSource<string>();
                identity.TokenReply = c => release.Task;
                var pending = cached ? session.GetCachedViewAsync() : session.ReadAsync();
                identity.Authorized = false; identity.TokenReply = null; release.SetResult(identity.Token);
                AssertPrivate(await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await pending));
                Assert.That(server.Urls.Count, Is.EqualTo(calls)); identity.Authorized = true;
                Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }

        [TestCase(null)][TestCase("")][TestCase("space token")][TestCase("control\ntoken")][TestCase("nonascii_ñ")][TestCase("oversized")]
        public async Task InvalidTokenBeforeDispatchClearsCachedView(string invalid)
        {
            var server = new Server(); var identity = new Identity();
            using (var session = Session(server, identity))
            {
                await session.ReadAsync(); int calls = server.Urls.Count; identity.Token = invalid == "oversized" ? new string('x', 8193) : invalid;
                Assert.That((await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.ReadAsync())).Code, Is.EqualTo("skin-session-authentication-required"));
                Assert.That(server.Urls.Count, Is.EqualTo(calls)); identity.Token = "valid-refreshed-token";
                Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }

        [Test] public async Task InvalidTokenAfterResponseAndPrivateAsyncIdentityFailureAreSanitized()
        {
            var server = new Server(); var identity = new Identity();
            using (var session = Session(server, identity))
            {
                await session.ReadAsync(); server.Handler = (u, b, c) => { identity.Token = ""; return Task.FromResult(server.Reply(u, b)); };
                AssertPrivate(await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.ReadAsync()));
                identity.Token = "valid-token"; Assert.That(await session.GetCachedViewAsync(), Is.Null);
                identity.TokenReply = c => Task.FromException<string>(new IOException(Private));
                AssertPrivate(await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.GetCachedViewAsync()));
            }
        }

        [TestCase(401, "progress")][TestCase(403, "progress")][TestCase(401, "inventory")][TestCase(403, "purchase")]
        public async Task HttpAuthorizationFailureClearsPreviouslyVerifiedView(int status, string route)
        {
            var server = new Server();
            using (var session = Session(server))
            {
                await session.ReadAsync(); server.Handler = (u, b, c) => Task.FromResult(u.EndsWith("/" + route) ? Error("unauthorized", status) : server.Reply(u, b));
                Task pending = route == "purchase" ? (Task)session.PurchaseAsync(Brol) : session.ReadAsync();
                var error = await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await pending);
                Assert.That(error.Status, Is.EqualTo(status)); Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }

        [TestCase(false)][TestCase(true)]
        public async Task ConcurrentAwardRefreshesBothFullSnapshotsUntilRevisionsAgree(bool profileAhead)
        {
            var server = new Server(); bool award = true;
            server.Handler = (u, b, c) =>
            {
                if (profileAhead && award && u.EndsWith("/progress"))
                { server.Revision++; server.Balance += 5; return Task.FromResult(server.Reply(u, b)); }
                if (profileAhead && award && u.EndsWith("/inventory"))
                {
                    award = false; var old = server.Inventory(); old["revision"] = 10; old["earnedSaturnkens"] = 80;
                    return Task.FromResult(Json(old));
                }
                if (u.EndsWith("/inventory") && award) { award = false; server.Revision++; server.Balance += 5; }
                return Task.FromResult(server.Reply(u, b));
            };
            using (var session = Session(server))
            {
                var view = await session.ReadAsync(); Assert.That(view.Revision, Is.EqualTo(11));
                Assert.That(view.Profile.EarnedSaturnkens, Is.EqualTo(85)); Assert.That(view.Skins.EarnedSaturnkens, Is.EqualTo(85));
                Assert.That(server.Routes, Is.EqualTo(new[] { "progress", "inventory", "progress", "inventory" }));
            }
        }

        [TestCase(false)][TestCase(true)]
        public async Task RevisionsThatNeverSettleStopAtFixedLimitWithoutPublishingPartialOrCachedFallback(bool purchase)
        {
            var server = new Server();
            using (var session = Session(server))
            {
                await session.ReadAsync(); int calls = server.Urls.Count;
                server.Handler = (u, b, c) => { if (u.EndsWith("/inventory")) server.Revision++; return Task.FromResult(server.Reply(u, b)); };
                Task pending = purchase ? (Task)session.PurchaseAsync(Brol) : session.ReadAsync();
                Assert.That((await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await pending)).Code, Is.EqualTo("skin-session-revisions-unsettled"));
                Assert.That(server.Urls.Count - calls, Is.EqualTo((purchase ? 1 : 0) + 2 * OnlineCharacterSkinSession.MaxSnapshotAttempts));
                Assert.That(OnlineCharacterSkinSession.MaxSnapshotAttempts, Is.EqualTo(3)); Assert.That(await session.GetCachedViewAsync(), Is.Null);
                if (purchase)
                {
                    server.Handler = null; Assert.That((await session.PurchaseAsync(Brol)).Status, Is.EqualTo("ALREADY_APPLIED"));
                    Assert.That(server.Debits, Is.EqualTo(1)); Assert.That(server.Purchases[0], Is.EqualTo(server.Purchases[1]));
                }
            }
        }

        [TestCase("balance")][TestCase("character")][TestCase("profile-user")][TestCase("inventory-user")][TestCase("corrupt-profile")][TestCase("corrupt-inventory")]
        public async Task InconsistentOrCorruptPairNeverBecomesVerifiedOwnership(string mutation)
        {
            var server = new Server();
            if (mutation == "character") { server.Owned.Add(Brol); server.Characters.Remove("arboreo"); }
            server.Handler = (u, b, c) =>
            {
                bool profile = u.EndsWith("/progress"); var body = profile ? server.Profile() : server.Inventory();
                if (mutation == "balance" && !profile) body["earnedSaturnkens"] = server.Balance + 1;
                if (mutation == "profile-user" && profile || mutation == "inventory-user" && !profile) body["userId"] = "ugs:OtherFixture";
                if (mutation == "corrupt-profile" && profile) body.Remove("progress");
                if (mutation == "corrupt-inventory" && !profile) body["entitlements"] = new JArray(new JObject { ["id"] = Brol, ["characterId"] = "arboreo", ["active"] = false });
                return Task.FromResult(Json(body));
            };
            using (var session = Session(server))
            {
                await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.ReadAsync());
                Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }

        [Test] public async Task NetworkFailureDuringSecondReadDoesNotReturnCachedOrHalfUpdatedView()
        {
            var server = new Server();
            using (var session = Session(server))
            {
                var old = await session.ReadAsync(); server.Revision++; server.Balance += 5;
                server.Handler = (u, b, c) => { if (u.EndsWith("/inventory")) throw new IOException(Private); return Task.FromResult(server.Reply(u, b)); };
                AssertPrivate(await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.ReadAsync()));
                Assert.That(await session.GetCachedViewAsync(), Is.Null); Assert.That(old.Profile.EarnedSaturnkens, Is.EqualTo(80));
            }
        }

        [TestCase(false)][TestCase(true)]
        public async Task CancellationRejectsLateTransportAndCommittedPurchaseCanRetrySameKey(bool purchase)
        {
            var server = new Server(); var release = new TaskCompletionSource<OnlineAuthorityResponse>(); OnlineAuthorityResponse late = null;
            server.Handler = (u, b, c) => { late = server.Reply(u, b); return release.Task; };
            using (var session = Session(server)) using (var cancel = new CancellationTokenSource())
            {
                Task pending = purchase ? (Task)session.PurchaseAsync(Brol, cancel.Token) : session.ReadAsync(cancel.Token);
                Assert.That(late, Is.Not.Null); cancel.Cancel(); release.SetResult(late);
                await ExpectCatchAsync<OperationCanceledException>(async () => await pending); Assert.That(await session.GetCachedViewAsync(), Is.Null);
                server.Handler = null;
                if (purchase)
                {
                    Assert.That((await session.PurchaseAsync(Brol)).Status, Is.EqualTo("ALREADY_APPLIED"));
                    Assert.That(server.Purchases[0], Is.EqualTo(server.Purchases[1])); Assert.That(server.Debits, Is.EqualTo(1));
                }
            }
        }

        [Test] public async Task CanceledQueuedPurchaseNeverDispatchesAndDoesNotCancelActiveRead()
        {
            var server = new Server(); var release = new TaskCompletionSource<OnlineAuthorityResponse>(); bool hold = true;
            server.Handler = (u, b, c) => { var reply = server.Reply(u, b); if (hold) { hold = false; return release.Task; } return Task.FromResult(reply); };
            using (var session = Session(server)) using (var cancel = new CancellationTokenSource())
            {
                var active = session.ReadAsync(); var queued = session.PurchaseAsync(Brol, cancel.Token); cancel.Cancel();
                await ExpectCatchAsync<OperationCanceledException>(async () => await queued); Assert.That(server.Purchases, Is.Empty);
                release.SetResult(Json(server.Profile())); var view = await active;
                Assert.That(await session.GetCachedViewAsync(), Is.SameAs(view)); Assert.That(server.Routes, Is.EqualTo(new[] { "progress", "inventory" }));
            }
        }

        [Test] public async Task AlreadyCanceledOperationsCannotAuthenticateOrSend()
        {
            var server = new Server(); var identity = new Identity();
            using (var session = Session(server, identity)) using (var cancel = new CancellationTokenSource())
            {
                cancel.Cancel(); await ExpectCatchAsync<OperationCanceledException>(async () => await session.ReadAsync(cancel.Token));
                await ExpectCatchAsync<OperationCanceledException>(async () => await session.PurchaseAsync(Brol, cancel.Token));
                Assert.That(server.Urls, Is.Empty); Assert.That(identity.Reads, Is.Zero);
            }
        }

        [Test] public async Task DisposeCancelsActiveAndQueuedOperationsAndCannotPublishLatePurchase()
        {
            var server = new Server(); var release = new TaskCompletionSource<OnlineAuthorityResponse>(); OnlineAuthorityResponse late = null;
            server.Handler = (u, b, c) => { late = server.Reply(u, b); return release.Task; };
            var session = Session(server); var active = session.PurchaseAsync(Brol); var queued = session.ReadAsync();
            session.Dispose(); session.Dispose(); release.SetResult(late);
            await ExpectCatchAsync<OperationCanceledException>(async () => await active); await ExpectCatchAsync<OperationCanceledException>(async () => await queued);
            await ExpectExactAsync<ObjectDisposedException>(async () => await session.GetCachedViewAsync());
            Assert.That(server.Routes, Is.EqualTo(new[] { "purchase" }));
        }

        [Test] public async Task ConcurrentPurchaseAttemptsSerializeWholeTransactionAndUseOneDeterministicRequest()
        {
            var server = new Server(); var release = new TaskCompletionSource<OnlineAuthorityResponse>(); bool hold = true; OnlineAuthorityResponse late = null;
            server.Handler = (u, b, c) =>
            {
                var reply = server.Reply(u, b);
                if (u.EndsWith("/purchase") && hold) { hold = false; late = reply; return release.Task; }
                return Task.FromResult(reply);
            };
            using (var session = Session(server))
            {
                var first = session.PurchaseAsync(Brol); var second = session.PurchaseAsync(Brol);
                Assert.That(server.Routes, Is.EqualTo(new[] { "purchase" })); Assert.That(second.IsCompleted, Is.False);
                release.SetResult(late); var a = await first; var b = await second;
                Assert.That(a.Status, Is.EqualTo("COMMITTED")); Assert.That(b.Status, Is.EqualTo("ALREADY_APPLIED"));
                Assert.That(a.RequestId, Is.EqualTo(b.RequestId)); Assert.That(server.Debits, Is.EqualTo(1));
                Assert.That(server.Routes, Is.EqualTo(new[] { "purchase", "progress", "inventory", "purchase", "progress", "inventory" }));
                Assert.That(await session.GetCachedViewAsync(), Is.SameAs(b.View));
            }
        }

        [TestCase(null)][TestCase("")][TestCase("base")][TestCase("skin:unknown")]
        public void OnlyClosedSkinIdsAreAcceptedAndUnknownAdviceIsNotOwnership(string item)
        {
            var server = new Server(); using (var session = Session(server))
            {
                Assert.Throws<ArgumentException>(() => session.PurchaseAsync(item)); Assert.That(server.Urls, Is.Empty);
            }
        }

        [Test] public async Task RefreshingBearerForSameSubjectIsAllowedAndCacheStillChecksAuthentication()
        {
            var server = new Server(); var identity = new Identity();
            using (var session = Session(server, identity))
            {
                var view = await session.ReadAsync(); identity.Token = "new-valid-token";
                Assert.That(await session.GetCachedViewAsync(), Is.SameAs(view));
                identity.Authorized = false;
                await ExpectExactAsync<OnlineCharacterSkinSessionFault>(async () => await session.GetCachedViewAsync());
                identity.Authorized = true; Assert.That(await session.GetCachedViewAsync(), Is.Null);
            }
        }
    }
}
