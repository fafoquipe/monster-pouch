using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    // Explicit contract doubles only; no real profile, migration, network, Unity lifecycle or Android evidence.
    public sealed class OnlineCanonicalProfileClientTests
    {
        const string Match = "1234567890abcdef1234567890abcdef", Epoch = "epoch_fixture_1", Bearer = "explicit-fixture-secret-never-log";
        static readonly string Hash = new string('a', 64), Migration = new string('b', 64);
        sealed class IdentityDouble : IOnlineMatchResolverIdentity
        {
            public string PlayerId { get; set; } = "Blue";
            internal int Reads;
            internal Action<int> OnRead;
            internal string Token = Bearer;
            public Task<string> AccessTokenAsync(CancellationToken cancel) { cancel.ThrowIfCancellationRequested(); Reads++; OnRead?.Invoke(Reads); return Task.FromResult(Token); }
        }
        sealed class TransportDouble : IOnlineAuthorityTransport
        {
            internal readonly List<string> Bodies = new List<string>(), Urls = new List<string>();
            internal Func<string, string, CancellationToken, Task<OnlineAuthorityResponse>> Reply;
            internal int Limit;
            public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string json, int max, CancellationToken cancel)
            { Assert.That(bearer, Is.EqualTo(Bearer)); Bodies.Add(json); Urls.Add(url); Limit = max; return Reply(url, json, cancel); }
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel) => throw new AssertionException("Profile client must never open WSS.");
        }
        static OnlineCanonicalCatalogue Catalogue()
        {
            var units = new List<OnlineCanonicalUnit> {
                new OnlineCanonicalUnit("bugaloo", true, new[] { "bugaloo-healing" }),
                new OnlineCanonicalUnit("blotan", false, new[] { "blotan-fast-income" }), new OnlineCanonicalUnit("tsu", false, new[] { "tsu-chocolate" }) };
            for (int i = 0; i < 41; i++) units.Add(new OnlineCanonicalUnit("unit" + i.ToString("D2"), false, Array.Empty<string>()));
            return new OnlineCanonicalCatalogue(Hash, units);
        }
        static OnlineAuthorityResponse Json(string body, int status = 200) => new OnlineAuthorityResponse { Status = status, ContentType = "application/json; charset=utf-8", Body = body };
        static string Selected(long source = 9, string whelps = "[\"tsu\",\"blotan\"]") => "{\"sourceRevision\":" + source + ",\"selection\":{\"monsterId\":\"bugaloo\",\"whelpIds\":" + whelps + ",\"catalogueSha256\":\"" + Hash + "\"}}";
        static string Receipt(long revision = 10) => "{\"contract\":\"eronya-match-admission-1\",\"matchId\":\"" + Match + "\",\"epoch\":\"" + Epoch + "\",\"users\":[\"ugs:Blue\",\"ugs:Red\"],\"reason\":\"completed\",\"winnerId\":\"ugs:Blue\",\"finishedAt\":1000000,\"resultVisibleAt\":1001000,\"policyId\":\"local-online.ladder.2026-10-25\",\"policyVersion\":5,\"rewardPolicyId\":\"match-victory.20-20.v1\",\"awards\":[{\"userId\":\"ugs:Blue\",\"outcome\":\"victory\",\"delta\":30,\"before\":100,\"after\":130,\"revision\":" + revision + ",\"earthkensDelta\":20,\"sunkensDelta\":20,\"earthkensAfter\":45,\"sunkensAfter\":50}]}";
        static string Profile(long revision = 9, long trophies = 100, long earth = 25, long sun = 30, string selected = "null", string receipt = "null") =>
            "{\"schema\":1,\"userId\":\"ugs:Blue\",\"catalogueSha256\":\"" + Hash + "\",\"revision\":" + revision + ",\"trophies\":" + trophies + ",\"highestTrophies\":200,\"earthkens\":" + earth + ",\"sunkens\":" + sun + ",\"earnedSaturnkens\":5,\"inventory\":{\"characterIds\":[\"blotan\",\"bugaloo\",\"tsu\"],\"abilityAccess\":{\"unrestricted\":false,\"entries\":[{\"characterId\":\"blotan\",\"abilityIds\":[\"blotan-fast-income\"]}]}},\"progress\":{\"level\":2,\"experience\":10,\"unlocks\":[\"road:1\"],\"completedMatches\":[\"old-match\"]},\"selectedLoadout\":" + selected + ",\"migration\":{\"source\":\"owner-approved-legacy\",\"proposalSha256\":\"" + Migration + "\"},\"receipt\":" + receipt + "}";
        static TransportDouble Reply(string body) => new TransportDouble { Reply = (u, b, c) => Task.FromResult(Json(body)) };
        static OnlineCanonicalProfileClient Client(TransportDouble transport, IdentityDouble identity = null) => new OnlineCanonicalProfileClient("https://fixture.invalid", identity ?? new IdentityDouble(), Catalogue(), transport);

        const string RoadDigest="6cc3721e6dda280752b245df004a30703ce7be11000ec054699f53a936362f0b";
        // Wire receipts from the server fixture. Adapt only the owner and the
        // dummy profile used here. Road and profile use different digests.
        static string RoadReply(bool pouch=false)
        {
            string receipt=pouch?"{\"schema\":1,\"userId\":\"ugs:Blue\",\"milestoneId\":\"road-v1-0050\",\"catalogueSha256\":\"6cc3721e6dda280752b245df004a30703ce7be11000ec054699f53a936362f0b\",\"highestTrophiesAtClaim\":100,\"profileRevision\":10,\"createdAt\":2000000000000,\"reward\":{\"schema\":1,\"milestoneId\":\"road-v1-0050\",\"worldId\":\"naturalis\",\"kind\":\"pouch\",\"productId\":\"general\",\"prizeKind\":\"resources\",\"characterId\":null,\"amounts\":[{\"currency\":\"sunkens\",\"amount\":300}],\"eligibleCharacterIds\":[],\"rolls\":{\"categoryRoll\":9999,\"amountRoll\":9999,\"typeRoll\":9999,\"selectionIndex\":0}}}":"{\"schema\":1,\"userId\":\"ugs:Blue\",\"milestoneId\":\"road-v1-0100\",\"catalogueSha256\":\"6cc3721e6dda280752b245df004a30703ce7be11000ec054699f53a936362f0b\",\"highestTrophiesAtClaim\":100,\"profileRevision\":10,\"createdAt\":2000000000000,\"reward\":{\"schema\":1,\"milestoneId\":\"road-v1-0100\",\"worldId\":\"naturalis\",\"kind\":\"currency\",\"productId\":null,\"prizeKind\":\"resources\",\"characterId\":null,\"amounts\":[{\"currency\":\"earthkens\",\"amount\":500}],\"eligibleCharacterIds\":[],\"rolls\":null}}";
            return "{\"schema\":1,\"authority\":\"canonical-trophy-road-v1\",\"status\":\"COMMITTED\",\"receipt\":"+receipt+
                ",\"profile\":"+(pouch?Profile(10,100,25,330):Profile(10,100,525))+"}";
        }
        static string RoadList()
        {
            var steps=Enumerable.Range(1,36).Select(n=>"{\"milestoneId\":\"road-v1-"+(n*50).ToString("D4")+
                "\",\"requiredTrophies\":"+n*50+",\"status\":\""+(n==2?"CLAIMED":n<3?"AVAILABLE":"LOCKED")+"\",\"legacy\":false,\"pending\":false}");
            return "{\"schema\":1,\"authority\":\"canonical-trophy-road-v1\",\"userId\":\"ugs:Blue\",\"catalogueSha256\":\""+
                RoadDigest+"\",\"revision\":10,\"highestTrophies\":100,\"claims\":["+string.Join(",",steps)+"]}";
        }
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        [Test] public async Task Qa20CreditIsBoundToRevisionAndRetriedWithTheSameReceipt()
        {
            var t = Reply(Profile());
            using (var c = Client(t))
            {
                var start = await c.ReadProgressAsync();
                const string id = "f9a0ed10cebe423da7e415ce2c03ea14";
                t.Reply = (u,b,k) => Task.FromResult(Json(Profile(10,earth:45)));
                Assert.AreEqual(45,(await c.CreditTestWalletAsync(start,id,"earthkens",20)).Earthkens);
                Assert.AreEqual(45,(await c.CreditTestWalletAsync(start,id,"earthkens",20)).Earthkens);
                Assert.AreEqual(t.Bodies[1],t.Bodies[2]);
                Assert.That(t.Urls[1],Does.EndWith("/v2/match/test/credit"));
                Assert.That(t.Bodies[1],Does.Contain("\"expectedRevision\":9"));
                Assert.That(t.Bodies[1],Does.Not.Contain("userId"));
            }
        }
        [Test] public async Task Qa20CreditRefusesInvalidOrUnconfirmedAmounts()
        {
            var t = Reply(Profile());
            using (var c = Client(t))
            {
                var start = await c.ReadProgressAsync();
                const string id = "f9a0ed10cebe423da7e415ce2c03ea14";
                Assert.ThrowsAsync<ArgumentException>(() => c.CreditTestWalletAsync(start,id,"sunkens",0));
                Assert.ThrowsAsync<ArgumentException>(() => c.CreditTestWalletAsync(start,id,"trophies",2));
                Assert.AreEqual(1,t.Bodies.Count);
                t.Reply = (u,b,k) => Task.FromResult(Json(Profile(10,sun:31)));
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(() => c.CreditTestWalletAsync(start,id,"sunkens",20));
                Assert.AreSame(start,c.Last);
            }
        }
#endif

        [Test] public async Task Qa15RoadReadsCompleteClaimLedger()
        {
            var t=Reply(RoadList());
            using(var client=Client(t))
            {
                var state=await client.ReadRoadAsync();
                Assert.That(state.Revision,Is.EqualTo(10));Assert.That(state.Highest,Is.EqualTo(100));
                CollectionAssert.AreEqual(new[]{"road-v1-0100"},state.Collected);
                Assert.That(t.Urls.Single(),Does.EndWith("/v2/match/road/claims"));
                Assert.AreEqual("{}",t.Bodies.Single());
            }
        }
        [Test] public async Task Qa20RoadChecksCurrentCupsAndKeepsPaidHistoryBelowTheStep()
        {
            var t=Reply(Profile(10,90));
            using(var client=Client(t))
            {
                await client.ReadProgressAsync();
                string ledger=RoadList().Replace("highestTrophies\":100","highestTrophies\":200");
                t.Reply=Reply(ledger).Reply;
                var state=await client.ReadRoadAsync();
                CollectionAssert.AreEqual(new[]{"road-v1-0100"},state.Collected);
                Assert.AreEqual(90,client.Last.Trophies);
                Assert.AreEqual(200,state.Highest);
                t.Reply=Reply(ledger.Replace("150,\"status\":\"LOCKED","150,\"status\":\"AVAILABLE")).Reply;
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await client.ReadRoadAsync());
                Assert.AreEqual(25,client.Last.Earthkens);
            }
        }
        [Test] public async Task Qa15RoadDirectRewardAndReplayAdoptExactlyOneBalance()
        {
            var t=Reply(RoadReply());
            using(var client=Client(t))
            {
                var claim=await client.ClaimRoadAsync("road-v1-0100");
                Assert.True(claim.Committed);Assert.AreEqual(500,claim.Amount);Assert.AreEqual("earthkens",claim.Currency);
                Assert.That(t.Urls.Single(),Does.EndWith("/v2/match/road/claim"));
                Assert.AreEqual("{\"milestoneId\":\"road-v1-0100\"}",t.Bodies.Single());
                t.Reply=Reply(RoadReply().Replace("COMMITTED","ALREADY_APPLIED")).Reply;
                var replay=await client.ClaimRoadAsync("road-v1-0100");
                Assert.False(replay.Committed);Assert.AreEqual(525,client.Last.Earthkens);Assert.AreEqual(10,client.Last.Revision);
            }
        }
        [Test] public async Task Qa15RoadReadsAutomaticPouchOutcome()
        {
            var t=Reply(RoadReply(true));
            using(var client=Client(t))
            {
                var claim=await client.ClaimRoadAsync("road-v1-0050");
                Assert.True(claim.Committed);Assert.AreEqual(300,claim.Amount);Assert.AreEqual("sunkens",claim.Currency);
                Assert.AreEqual(330,client.Last.Sunkens);Assert.AreEqual(1,t.Bodies.Count);
            }
        }
        [Test] public void Qa15RoadRejectsForeignOrBrokenReplies()
        {
            var list=RoadList();var reply=RoadReply();
            foreach(var invalid in new[]{list.Replace("ugs:Blue","ugs:Red"),list.Replace(RoadDigest,Hash),
                list.Replace("road-v1-0150","road-v1-0050"),list.Replace("LOCKED","AVAILABLE"),list.Replace("1800","1799")})
                using(var client=Client(Reply(invalid)))
                    Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await client.ReadRoadAsync());
            foreach(var invalid in new[]{reply.Replace("ugs:Blue","ugs:Red"),reply.Replace(RoadDigest,Hash),
                reply.Replace("0100","0050"),reply.Replace("\"amount\":500","\"amount\":501"),reply.Replace("profileRevision\":10","profileRevision\":11")})
                using(var client=Client(Reply(invalid)))
                {
                    Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await client.ClaimRoadAsync("road-v1-0100"));
                    Assert.Null(client.Last);
                }
            var identity=new IdentityDouble();var transport=Reply(reply);
            identity.OnRead=i=>{if(i==2)identity.PlayerId="Red";};
            using(var client=Client(transport,identity))
            {
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await client.ClaimRoadAsync("road-v1-0100"));
                Assert.Null(client.Last);
            }
        }
        [Test] public async Task BaselineReadBindsIdentityOriginAndCatalogueAndExposesImmutableValues()
        {
            var id = new IdentityDouble(); var t = Reply(Profile());
            using (var client = Client(t, id))
            {
                var p = await client.ReadProgressAsync(); Assert.That(p, Is.SameAs(client.Last)); Assert.That(p.UserId, Is.EqualTo("ugs:Blue"));
                Assert.That(p.Trophies, Is.EqualTo(100)); Assert.That(p.Earthkens, Is.EqualTo(25)); Assert.That(p.Revision, Is.EqualTo(9));
                Assert.That(p.CharacterIds, Is.EqualTo(new[] { "blotan", "bugaloo", "tsu" })); Assert.That(p.AbilityAccess[0].AbilityIds[0], Is.EqualTo("blotan-fast-income"));
                Assert.That(p.Level, Is.EqualTo(2)); Assert.That(p.MigrationProposalSha256, Is.EqualTo(Migration)); Assert.That(p.SelectedLoadout, Is.Null); Assert.That(p.Receipt, Is.Null);
                Assert.Throws<NotSupportedException>(() => ((IList<string>)p.CharacterIds)[0] = "foreign");
                Assert.Throws<NotSupportedException>(() => ((IList<string>)p.AbilityAccess[0].AbilityIds).Add("foreign"));
                Assert.That(t.Bodies.Single(), Is.EqualTo("{}")); Assert.That(t.Urls.Single(), Is.EqualTo("https://fixture.invalid/v2/match/progress"));
                Assert.That(t.Limit, Is.EqualTo(OnlineCanonicalProfileClient.MaxResponseBytes)); Assert.That(id.Reads, Is.EqualTo(2));
            }
        }
        [Test] public async Task SelectionSendsOnlyRevisionPinsAndFrozenDeckOrderAndSupportsExactRetry()
        {
            var t = new TransportDouble { Reply = (u, b, c) => Task.FromResult(Json(u.EndsWith("progress") ? Profile() : Profile(10, selected: Selected()))) };
            using (var client = Client(t))
            {
                var baseline = await client.ReadProgressAsync(); var list = new[] { "tsu", "blotan" };
                var first = await client.SelectLoadoutAsync(baseline, "bugaloo", list); list[0] = "unowned";
                var second = await client.SelectLoadoutAsync(baseline, "bugaloo", new[] { "tsu", "blotan" });
                string expected = "{\"revision\":9,\"catalogueSha256\":\"" + Hash + "\",\"monsterId\":\"bugaloo\",\"whelpIds\":[\"tsu\",\"blotan\"]}";
                Assert.That(t.Bodies.Skip(1), Is.All.EqualTo(expected)); Assert.That(t.Urls.Last(), Does.EndWith("/v2/match/loadout"));
                Assert.That(first.SelectedLoadout.WhelpIds, Is.EqualTo(new[] { "tsu", "blotan" })); Assert.That(second.Revision, Is.EqualTo(10));
                Assert.That(second.Earthkens, Is.EqualTo(25)); Assert.That(t.Bodies.Last(), Does.Not.Contain("trophies")); Assert.That(t.Bodies.Last(), Does.Not.Contain("inventory"));
            }
        }
        [Test] public async Task MatchContextReadsOwnerReceiptRepeatedlyWithoutAddingAwards()
        {
            var t = Reply(Profile(10, 130, 45, 50, receipt: Receipt()));
            using (var client = Client(t))
            {
                var a = await client.ReadProgressAsync(Match, Epoch); var b = await client.ReadProgressAsync(Match, Epoch);
                Assert.That(a.Receipt.Award.UserId, Is.EqualTo("ugs:Blue")); Assert.That(b.Earthkens, Is.EqualTo(45)); Assert.That(b.Sunkens, Is.EqualTo(50)); Assert.That(b.Trophies, Is.EqualTo(130));
                Assert.That(b.Receipt.Award.EarthkensDelta, Is.EqualTo(20)); Assert.That(t.Bodies, Is.All.EqualTo("{\"matchId\":\"" + Match + "\",\"epoch\":\"" + Epoch + "\"}"));
                t.Reply = (u, body, c) => Task.FromResult(Json(Profile(10, 130, 45, 50)));
                Assert.That((await client.ReadProgressAsync()).Revision, Is.EqualTo(10)); // Receipt context does not change the account baseline.
            }
        }
        [TestCase("wrong-owner")] [TestCase("catalogue")] [TestCase("negative")] [TestCase("overflow")] [TestCase("highest")] [TestCase("schema")]
        [TestCase("duplicate-key")] [TestCase("extra-field")] [TestCase("missing")] [TestCase("string-number")] [TestCase("trailing")]
        [TestCase("unrestricted")] [TestCase("foreign-character")] [TestCase("foreign-ability")] [TestCase("unowned-access")]
        [TestCase("unsorted-characters")] [TestCase("duplicate-characters")] [TestCase("duplicate-unlocks")] [TestCase("level")]
        [TestCase("experience")] [TestCase("selected-revision")] [TestCase("selected-owner")] [TestCase("selected-type")] [TestCase("selected-count")]
        [TestCase("migration")] [TestCase("oversize")] [TestCase("depth")] [TestCase("collection")]
        public void MalformedAndUntrustedProfilesFailClosed(string kind)
        {
            string body = Profile();
            switch (kind)
            {
                case "wrong-owner": body = body.Replace("ugs:Blue", "ugs:Red"); break;
                case "catalogue": body = body.Replace(Hash, new string('c', 64)); break;
                case "negative": body = body.Replace("\"earthkens\":25", "\"earthkens\":-1"); break;
                case "overflow": body = body.Replace("\"revision\":9", "\"revision\":9007199254740992"); break;
                case "highest": body = body.Replace("\"highestTrophies\":200", "\"highestTrophies\":99"); break;
                case "schema": body = body.Replace("\"schema\":1", "\"schema\":2"); break;
                case "duplicate-key": body = body.Replace("\"schema\":1", "\"schema\":1,\"schema\":1"); break;
                case "extra-field": body = body.Replace("\"schema\":1", "\"schema\":1,\"winner\":true"); break;
                case "missing": body = body.Replace("\"experience\":10,", ""); break;
                case "string-number": body = body.Replace("\"revision\":9", "\"revision\":\"9\""); break;
                case "trailing": body += "{}"; break;
                case "unrestricted": body = body.Replace("\"unrestricted\":false", "\"unrestricted\":true"); break;
                case "foreign-character": body = body.Replace("\"tsu\"", "\"unknown\""); break;
                case "foreign-ability": body = body.Replace("blotan-fast-income", "tsu-chocolate"); break;
                case "unowned-access": body = body.Replace("\"characterId\":\"blotan\"", "\"characterId\":\"unit00\""); break;
                case "unsorted-characters": body = body.Replace("[\"blotan\",\"bugaloo\",\"tsu\"]", "[\"tsu\",\"bugaloo\",\"blotan\"]"); break;
                case "duplicate-characters": body = body.Replace("\"bugaloo\",\"tsu\"", "\"bugaloo\",\"blotan\""); break;
                case "duplicate-unlocks": body = body.Replace("[\"road:1\"]", "[\"road:1\",\"road:1\"]"); break;
                case "level": body = body.Replace("\"level\":2", "\"level\":10001"); break;
                case "experience": body = body.Replace("\"experience\":10", "\"experience\":2147483648"); break;
                case "selected-revision": body = Profile(selected: Selected()); break;
                case "selected-owner": body = Profile(10, selected: Selected().Replace("\"tsu\"", "\"unit00\"")); break;
                case "selected-type": body = Profile(10, selected: Selected().Replace("\"monsterId\":\"bugaloo\"", "\"monsterId\":\"blotan\"")); break;
                case "selected-count": body = Profile(10, selected: Selected(whelps: "[\"tsu\"]")); break;
                case "migration": body = body.Replace("owner-approved-legacy", "local-phone-save"); break;
                case "oversize": body = new string(' ', OnlineCanonicalProfileClient.MaxResponseBytes) + body; break;
                case "depth": body = new string('[', 42) + "0" + new string(']', 42); break;
                case "collection": body = body.Replace("[\"road:1\"]", "[" + string.Join(",", Enumerable.Range(0, 1025).Select(i => "\"unlock" + i + "\"")) + "]"); break;
            }
            using (var client = Client(Reply(body)))
            { Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.ReadProgressAsync()); Assert.That(client.Last, Is.Null); }
        }
        [TestCase("owner")] [TestCase("epoch")] [TestCase("match")] [TestCase("award-owner")] [TestCase("outcome")] [TestCase("math")] [TestCase("currency")]
        [TestCase("revision")] [TestCase("baseline-mismatch")] [TestCase("timing")]
        public void MalformedReceiptsCannotBindToBaseline(string kind)
        {
            string receipt = Receipt();
            switch (kind)
            {
                case "owner": receipt = receipt.Replace("[\"ugs:Blue\",\"ugs:Red\"]", "[\"ugs:Other\",\"ugs:Red\"]"); break;
                case "epoch": receipt = receipt.Replace(Epoch, "old-epoch"); break;
                case "match": receipt = receipt.Replace(Match, new string('c', 32)); break;
                case "award-owner": receipt = receipt.Replace("\"userId\":\"ugs:Blue\"", "\"userId\":\"ugs:Red\""); break;
                case "outcome": receipt = receipt.Replace("victory", "defeat"); break;
                case "math": receipt = receipt.Replace("\"delta\":30", "\"delta\":31"); break;
                case "currency": receipt = receipt.Replace("\"earthkensDelta\":20", "\"earthkensDelta\":40"); break;
                case "revision": receipt = Receipt(11); break;
                case "baseline-mismatch": receipt = receipt.Replace("\"earthkensAfter\":45", "\"earthkensAfter\":46"); break;
                case "timing": receipt = receipt.Replace("\"awards\":", "\"timing\":{\"round\":1,\"combatStartedAt\":2,\"combatEndsAt\":1,\"presentationEndsAt\":3,\"opensAt\":1001000},\"awards\":"); break;
            }
            using (var client = Client(Reply(Profile(10, 130, 45, 50, receipt: receipt)))) Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.ReadProgressAsync(Match, Epoch));
        }
        [Test] public async Task RollbackAndEqualRevisionMutationAndNetworkFailureKeepLastBaseline()
        {
            var t = Reply(Profile());
            using (var client = Client(t))
            {
                var baseline = await client.ReadProgressAsync();
                foreach (string invalid in new[] { Profile(8), Profile(9, earth: 26) })
                { t.Reply = (u, b, c) => Task.FromResult(Json(invalid)); Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.ReadProgressAsync()); Assert.That(client.Last, Is.SameAs(baseline)); }
                t.Reply = (u, b, c) => throw new IOException(Bearer); var fault = Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.ReadProgressAsync());
                Assert.That(fault.ToString(), Does.Not.Contain(Bearer)); Assert.That(fault.InnerException, Is.Null); Assert.That(client.Last, Is.SameAs(baseline));
            }
        }
        [Test] public async Task FailedSelectionCanRetrySameBaselineWithoutSpeculativeMutation()
        {
            var t = Reply(Profile());
            using (var client = Client(t))
            {
                var baseline = await client.ReadProgressAsync(); t.Reply = (u, b, c) => throw new IOException("lost-response-double");
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.SelectLoadoutAsync(baseline, "bugaloo", new[] { "tsu", "blotan" }));
                Assert.That(client.Last, Is.SameAs(baseline)); t.Reply = (u, b, c) => Task.FromResult(Json(Profile(10, selected: Selected())));
                await client.SelectLoadoutAsync(baseline, "bugaloo", new[] { "tsu", "blotan" }); Assert.That(t.Bodies[1], Is.EqualTo(t.Bodies[2]));
            }
        }
        [TestCase("missing-selection")] [TestCase("different-order")] [TestCase("source-revision")] [TestCase("unchanged-revision")]
        public async Task SelectionAcknowledgementMustMatchExactRequest(string kind)
        {
            var t = Reply(Profile()); using (var client = Client(t))
            {
                var baseline = await client.ReadProgressAsync(); string response = Profile(10, selected: Selected());
                if (kind == "missing-selection") response = Profile(10);
                if (kind == "different-order") response = Profile(10, selected: Selected(whelps: "[\"blotan\",\"tsu\"]"));
                if (kind == "source-revision") response = Profile(11, selected: Selected(10));
                if (kind == "unchanged-revision") response = Profile();
                t.Reply = (u, b, c) => Task.FromResult(Json(response));
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.SelectLoadoutAsync(baseline, "bugaloo", new[] { "tsu", "blotan" }));
                Assert.That(client.Last, Is.SameAs(baseline));
            }
        }
        [Test] public async Task MutableDeckIsFrozenWhileTransportIsPending()
        {
            var t = Reply(Profile()); var entered = new TaskCompletionSource<bool>(); var release = new TaskCompletionSource<OnlineAuthorityResponse>();
            using (var client = Client(t))
            {
                var baseline = await client.ReadProgressAsync(); var deck = new[] { "tsu", "blotan" };
                t.Reply = (u, b, c) => { entered.TrySetResult(true); return release.Task; };
                var pending = client.SelectLoadoutAsync(baseline, "bugaloo", deck); await entered.Task; deck[0] = "unowned";
                release.SetResult(Json(Profile(10, selected: Selected()))); var accepted = await pending;
                Assert.That(t.Bodies.Last(), Does.Contain("\"whelpIds\":[\"tsu\",\"blotan\"]")); Assert.That(accepted.SelectedLoadout.WhelpIds[0], Is.EqualTo("tsu"));
            }
        }
        [Test] public async Task LateTransportReplyCannotPublishAfterCancellationOrAccountSwitch()
        {
            foreach (bool switchAccount in new[] { false, true })
            {
                var id = new IdentityDouble(); var t = Reply(Profile()); var release = new TaskCompletionSource<OnlineAuthorityResponse>();
                using (var cancel = new CancellationTokenSource()) using (var client = Client(t, id))
                {
                    var baseline = await client.ReadProgressAsync(); t.Reply = (u, b, c) => release.Task;
                    var pending = client.ReadProgressAsync(cancel.Token); if (switchAccount) id.PlayerId = "Red"; else cancel.Cancel();
                    release.SetResult(Json(Profile(10)));
                    if (switchAccount) Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await pending);
                    else Assert.CatchAsync<OperationCanceledException>(async () => await pending);
                    Assert.That(client.Last, Is.SameAs(baseline));
                }
            }
        }
        [Test] public async Task EqualBaselineRevisionAcceptsSemanticPropertyOrder()
        {
            var t = Reply(Profile()); using (var client = Client(t))
            {
                await client.ReadProgressAsync(); t.Reply = (u, b, c) => Task.FromResult(Json(Profile().Replace("\"level\":2,\"experience\":10", "\"experience\":10,\"level\":2")));
                Assert.That((await client.ReadProgressAsync()).Revision, Is.EqualTo(9));
            }
        }
        [TestCase("before")] [TestCase("during-token")] [TestCase("after-response")]
        public void AccountSwitchAndExpiredIdentityFailClosed(string stage)
        {
            var id = new IdentityDouble(); var t = Reply(Profile());
            using (var client = Client(t, id))
            {
                if (stage == "before") id.PlayerId = "Red";
                else if (stage == "during-token") id.OnRead = i => id.PlayerId = "Red";
                else t.Reply = (u, b, c) => { id.Token = ""; return Task.FromResult(Json(Profile())); };
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.ReadProgressAsync()); Assert.That(client.Last, Is.Null);
                Assert.That(t.Bodies.Count, Is.EqualTo(stage == "after-response" ? 1 : 0));
            }
        }
        [Test] public void ErrorBodiesAndIdentityExceptionsNeverDiscloseBearer()
        {
            var t = new TransportDouble { Reply = (u, b, c) => Task.FromResult(Json("{\"error\":\"" + Bearer + "\"}", 503)) };
            using (var client = Client(t))
            { var fault = Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.ReadProgressAsync()); Assert.That(fault.Code, Is.EqualTo("canonical-server-rejected")); Assert.That(fault.ToString(), Does.Not.Contain(Bearer)); }
            var id = new IdentityDouble { OnRead = i => throw new Exception(Bearer) };
            using (var client = Client(t, id)) Assert.That(Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.ReadProgressAsync()).ToString(), Does.Not.Contain(Bearer));
        }
        [Test] public async Task MigrationRequiredIsAnErrorNeverAZeroProfile()
        {
            var t = Reply(Profile()); using (var client = Client(t))
            {
                var baseline = await client.ReadProgressAsync(); t.Reply = (u, b, c) => Task.FromResult(Json("{\"error\":\"canonical_profile_migration_required\"}", 503));
                var fault = Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.ReadProgressAsync()); Assert.That(fault.Code, Is.EqualTo("canonical_profile_migration_required"));
                Assert.That(fault.Status, Is.EqualTo(503)); Assert.That(client.Last, Is.SameAs(baseline));
            }
        }
        [TestCase("text")] [TestCase("null")] [TestCase("redirect")] public void InvalidHttpRepliesAreRejected(string kind)
        {
            var response = Json(Profile()); if (kind == "text") response.ContentType = "text/plain"; if (kind == "null") response.Body = null; if (kind == "redirect") response.Status = 302;
            var t = new TransportDouble { Reply = (u, b, c) => Task.FromResult(response) }; using (var client = Client(t)) Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await client.ReadProgressAsync());
        }
        [Test] public async Task CancellationAndDisposeRetirePendingReadsWithoutPublishingBaseline()
        {
            var entered = new TaskCompletionSource<bool>(); var t = new TransportDouble { Reply = async (u, b, c) => { entered.TrySetResult(true); await Task.Delay(Timeout.Infinite, c); return Json(Profile()); } };
            using (var cancel = new CancellationTokenSource()) using (var client = Client(t))
            {
                var pending = client.ReadProgressAsync(cancel.Token); await entered.Task; cancel.Cancel(); Assert.CatchAsync<OperationCanceledException>(async () => await pending); Assert.That(client.Last, Is.Null);
            }
            entered = new TaskCompletionSource<bool>(); using (var client = Client(t))
            { var pending = client.ReadProgressAsync(); await entered.Task; client.Dispose(); Assert.CatchAsync<OperationCanceledException>(async () => await pending); Assert.That(client.Last, Is.Null); }
        }
        [Test] public async Task InvalidSelectionAndOtherClientBaselineNeverSendMutation()
        {
            var t = Reply(Profile()); using (var client = Client(t)) using (var other = Client(Reply(Profile())))
            {
                var baseline = await client.ReadProgressAsync(); var foreign = await other.ReadProgressAsync();
                Assert.Throws<ArgumentException>(() => client.SelectLoadoutAsync(foreign, "bugaloo", new[] { "tsu", "blotan" }));
                foreach (var deck in new[] { new[] { "tsu" }, new[] { "tsu", "tsu" }, new[] { "tsu", "unit00" }, new[] { "tsu", "bugaloo" } })
                    Assert.Throws<ArgumentException>(() => client.SelectLoadoutAsync(baseline, "bugaloo", deck));
                Assert.That(t.Bodies.Count, Is.EqualTo(1));
            }
        }
        [TestCase("http://fixture.invalid")] [TestCase("https://user@fixture.invalid")] [TestCase("https://fixture.invalid/path")]
        [TestCase("https://fixture.invalid?secret=x")] [TestCase("https://fixture.invalid/#x")] [TestCase("https://fixture.invalid/ ")]
        public void EndpointMustBeAnExplicitSecureOrigin(string origin) => Assert.Throws<ArgumentException>(() => new OnlineCanonicalProfileClient(origin, new IdentityDouble(), Catalogue(), Reply(Profile())));
        [Test] public void MissingOrInvalidContextAndCanceledCallDoNotSend()
        {
            var t = Reply(Profile()); using (var client = Client(t))
            {
                Assert.Throws<ArgumentException>(() => client.ReadProgressAsync(Match, null)); Assert.Throws<ArgumentException>(() => client.ReadProgressAsync("wrong", Epoch));
                using (var stop = new CancellationTokenSource()) { stop.Cancel(); Assert.CatchAsync<OperationCanceledException>(async () => await client.ReadProgressAsync(stop.Token)); }
                Assert.That(t.Bodies, Is.Empty);
            }
        }
    }
}
