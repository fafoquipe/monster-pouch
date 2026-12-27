using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using Newtonsoft.Json.Linq;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    public sealed class OnlineCanonicalCasesTests
    {
        const string User = "ugs:CasesFixture", Id = "1234567890abcdef1234567890abcdef";
        const string Authority = "canonical-cases-v1";
        static readonly string Hash = new string('a', 64);

        sealed class Fixture : IOnlineMatchResolverIdentity, IOnlineAuthorityTransport, IDisposable
        {
            internal readonly OnlineCanonicalProfileClient Client;
            internal string Path, Body;
            internal int Calls;
            internal int Status = 200;
            internal JObject Reply;
            internal Action DuringPost;
            public string PlayerId { get; set; } = "CasesFixture";
            internal Fixture()
            {
                var catalogue = new OnlineCanonicalCatalogue(Hash, Enumerable.Range(0, 44).Select(i =>
                    new OnlineCanonicalUnit("unit" + i.ToString("D2"), i == 0, Array.Empty<string>())));
                Client = new OnlineCanonicalProfileClient("https://fixture.invalid", this, catalogue, this);
            }
            public Task<string> AccessTokenAsync(CancellationToken cancel) => Task.FromResult("fixture");
            public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string json, int max, CancellationToken cancel)
            {
                Calls++; Path = url; Body = json; DuringPost?.Invoke();
                return Task.FromResult(new OnlineAuthorityResponse { Status = Status, ContentType = "application/json", Body = Reply.ToString() });
            }
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel) =>
                throw new AssertionException("Unexpected socket");
            public void Dispose() => Client.Dispose();
        }

        static JObject Profile(int revision = 6, int earth = 25, int sun = 33) => new JObject {
            ["schema"] = 1, ["userId"] = User, ["catalogueSha256"] = Hash, ["revision"] = revision, ["trophies"] = 80,
            ["highestTrophies"] = 100, ["earthkens"] = earth, ["sunkens"] = sun, ["earnedSaturnkens"] = 0,
            ["inventory"] = new JObject { ["characterIds"] = new JArray("unit00", "unit01"),
                ["abilityAccess"] = new JObject { ["unrestricted"] = false, ["entries"] = new JArray() } },
            ["progress"] = new JObject { ["level"] = 1, ["experience"] = 3, ["unlocks"] = new JArray(), ["completedMatches"] = new JArray(Id) },
            ["selectedLoadout"] = null, ["migration"] = new JObject { ["source"] = "owner-approved-legacy",
                ["proposalSha256"] = new string('b', 64) }, ["receipt"] = null
        };
        static JObject Slot(string id, int index, bool opened) => new JObject { ["caseId"] = id, ["slotIndex"] = index,
            ["productId"] = "general", ["worldId"] = null, ["opened"] = opened };
        static JObject Cases() => new JObject {
            ["schema"] = 1, ["authority"] = Authority, ["userId"] = User, ["revision"] = 6,
            ["serverNow"] = 86399990, ["resetAt"] = 86400000,
            ["slots"] = new JArray(Slot(new string('a', 32), 3, true), Slot(Id, 1, false))
        };
        static JObject Claim() => new JObject {
            ["schema"] = 1, ["authority"] = Authority, ["status"] = "COMMITTED", ["profile"] = Profile(7, 50),
            ["receipt"] = new JObject { ["userId"] = User, ["caseId"] = Id, ["profileRevision"] = 7,
                ["characterId"] = null, ["amounts"] = new JArray(new JObject { ["currency"] = "earthkens", ["amount"] = 25 }) }
        };
        static async Task Reject(Task operation)
        {
            try { await operation; }
            catch (OnlineCanonicalProfileFault) { return; }
            Assert.Fail("An invalid response must not be accepted");
        }

        [Test] public async Task Qa20ReadOnlyListAndUtcRolloverKeepUnopenedCases()
        {
            using (var f = new Fixture { Reply = Cases() })
            {
                var first = await f.Client.ReadCasesAsync();
                Assert.AreEqual("https://fixture.invalid/v2/match/cases/list", f.Path);
                Assert.AreEqual("{}", f.Body); Assert.IsNull(f.Client.Last);
                Assert.AreEqual(10L, first.ResetAt - first.ServerNow);
                Assert.IsTrue(first.HasUnopened); Assert.IsTrue(first.Slots[1].Opened);
                Assert.AreEqual(Id, first.Slots[0].CaseId); Assert.AreEqual(1, first.Slots[0].SlotIndex);
                f.Reply["serverNow"] = first.ResetAt; f.Reply["resetAt"] = first.ResetAt * 2;
                f.Reply["slots"] = new JArray(Slot(Id, 0, false));
                var next = await f.Client.ReadCasesAsync();
                Assert.AreEqual(Id, next.Slots.Single().CaseId);
                Assert.AreEqual(2, f.Calls); Assert.IsNull(f.Client.Last);
            }
        }
        [Test] public async Task Qa20RejectMalformedSlotsAccountAndClock()
        {
            using (var f = new Fixture())
            {
                foreach (var change in new Action<JObject>[] {
                    a => a["userId"] = "ugs:Other", a => a["resetAt"] = 2, a => a["resetAt"] = 86400001,
                    a => a["slots"][0]["caseId"] = Id, a => a["slots"][0]["slotIndex"] = 1,
                    a => a["slots"][0]["slotIndex"] = 5, a => a["slots"][0]["productId"] = "royal",
                    a => a["slots"][0]["worldId"] = "royal", a => a["slots"][0]["opened"] = "false" })
                {
                    f.Reply = Cases(); change(f.Reply); await Reject(f.Client.ReadCasesAsync());
                    Assert.IsNull(f.Client.Last);
                }
            }
        }
        [Test] public async Task Qa20OpenUsesOnlyCaseIdAndReplayDoesNotIncreaseTheBalance()
        {
            using (var f = new Fixture { Reply = Profile() })
            {
                await f.Client.ReadProgressAsync();
                f.Reply = Claim();
                var result = await f.Client.OpenCaseAsync(Id);
                Assert.AreEqual("https://fixture.invalid/v2/match/cases/open", f.Path);
                Assert.AreEqual("{\"caseId\":\"" + Id + "\"}", f.Body);
                Assert.IsTrue(result.Committed); Assert.AreEqual(25, result.Earthkens);
                Assert.AreEqual(50, f.Client.Last.Earthkens); Assert.AreEqual(33, f.Client.Last.Sunkens);
                f.Reply["status"] = "ALREADY_APPLIED";
                Assert.IsFalse((await f.Client.OpenCaseAsync(Id)).Committed);
                Assert.AreEqual(50, f.Client.Last.Earthkens);
                f.Reply["profile"] = Profile(8, 12); // Spent after opening.
                Assert.AreEqual(12, (await f.Client.OpenCaseAsync(Id)).Profile.Earthkens);
            }
        }
        [Test] public async Task Qa20SunAndCharacterUseCompleteVerifiedProfiles()
        {
            using (var f = new Fixture { Reply = Claim() })
            {
                f.Reply["receipt"]["amounts"][0]["currency"] = "sunkens";
                f.Reply["profile"] = Profile(7, 25, 58);
                var sun = await f.Client.OpenCaseAsync(Id);
                Assert.AreEqual(25, sun.Sunkens); Assert.AreEqual(58, sun.Profile.Sunkens);
                f.Reply["profile"] = Profile(8, 25, 58);
                f.Reply["profile"]["inventory"]["characterIds"] = new JArray("unit00", "unit01", "unit02");
                string next = new string('d', 32);
                f.Reply["receipt"]["caseId"] = next;
                f.Reply["receipt"]["profileRevision"] = 8;
                f.Reply["receipt"]["amounts"] = new JArray();
                f.Reply["receipt"]["characterId"] = "unit02";
                var unit = await f.Client.OpenCaseAsync(next);
                Assert.AreEqual("unit02", unit.CharacterId); Assert.AreEqual(0, unit.Sunkens + unit.Earthkens);
            }
        }

        [Test] public async Task Qa20RejectedReceiptNeverPublishesAnUnconfirmedProfile()
        {
            using (var f = new Fixture { Reply = Profile() })
            {
                var baseline = await f.Client.ReadProgressAsync();
                foreach (var change in new Action<JObject>[] {
                    a => a["status"] = "UNKNOWN", a => a["receipt"]["userId"] = "ugs:Other",
                    a => a["profile"]["userId"] = "ugs:Other", a => a["receipt"]["caseId"] = new string('e', 32),
                    a => a["receipt"]["profileRevision"] = 8, a => a["receipt"]["characterId"] = "unit03",
                    a => a["receipt"]["amounts"] = new JArray(), a => a["receipt"]["amounts"][0]["amount"] = -1,
                    a => a["receipt"]["amounts"][0]["currency"] = "earnedSaturnkens", a => a["profile"]["earthkens"] = 75,
                    a => ((JArray)a["receipt"]["amounts"]).Add(a["receipt"]["amounts"][0].DeepClone()) })
                {
                    f.Reply = Claim(); change(f.Reply); await Reject(f.Client.OpenCaseAsync(Id));
                    Assert.AreSame(baseline, f.Client.Last);
                }
                f.Status = 403; f.Reply = new JObject { ["error"] = "unauthorized" };
                await Reject(f.Client.OpenCaseAsync(Id)); Assert.AreSame(baseline, f.Client.Last);
            }
        }

        [Test] public async Task Qa20LogoutAndInvalidIdsCannotPublish()
        {
            using (var f = new Fixture { Reply = Claim() })
            {
                try { await f.Client.OpenCaseAsync("client-victory"); Assert.Fail("Invalid ID"); }
                catch (ArgumentException) { }
                Assert.AreEqual(0, f.Calls);
                f.DuringPost = () => f.PlayerId = "Other";
                await Reject(f.Client.OpenCaseAsync(Id));
                Assert.IsNull(f.Client.Last);
            }
        }
    }
}
