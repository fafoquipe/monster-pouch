using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    // Prepared while Android build is active. Execute these in Unity after the production freeze.
    // Fixtures are real backend read() outputs from SYNTHETIC structural archives; no native replay claim.
    public sealed class OnlineLegacyRecognitionTests
    {
        sealed class Identity : IOnlineMatchResolverIdentity
        {
            public string PlayerId => "SyntheticUser1";
            public Task<string> AccessTokenAsync(CancellationToken cancel) => Task.FromResult("synthetic-bearer");
        }
        sealed class Transport : IOnlineAuthorityTransport
        {
            internal string Body;
            internal int Calls;
            public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string json, int max, CancellationToken cancel)
            {
                Calls++; Assert.That(url, Is.EqualTo("https://fixture.invalid/v2/match/progress")); Assert.That(json, Is.EqualTo("{}"));
                return Task.FromResult(new OnlineAuthorityResponse { Status = 200, ContentType = "application/json", Body = Body });
            }
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel) => throw new AssertionException("No WSS allowed.");
        }
        static OnlineCanonicalProfileClient Client(Transport t) => new OnlineCanonicalProfileClient("https://fixture.invalid", new Identity(), OnlineLegacyRecognitionFixtures.Catalogue(), t);
        static async Task<OnlineCanonicalProfile> Read(string json)
        { using (var c = Client(new Transport { Body = json })) return await c.ReadProgressAsync(); }
        static string First(string s, string before, string after)
        {
            int at = s.IndexOf(before, StringComparison.Ordinal); Assert.That(at, Is.GreaterThanOrEqualTo(0), "Fixture token missing: " + before);
            return s.Substring(0, at) + after + s.Substring(at + before.Length);
        }
        static string WithoutRecognition(string s)
        { int at = s.IndexOf(",\"legacyRecognition\":", StringComparison.Ordinal); Assert.That(at, Is.GreaterThan(0)); return s.Substring(0, at) + "}"; }

        [TestCase("\\ud800")][TestCase("\\udc00")][TestCase("\\ud800X\\udc00")]
        public void Schema2RejectsIsolatedUnicodeInMetadataPreferencesKeysAndEmbeddedJson(string escaped)
        {
            string original=OnlineLegacyRecognitionFixtures.V2;
            var mutations=new[]{
                First(original,"\"OriginalLegacyMonster\":\"bugaloo\"","\"OriginalLegacyMonster\":\""+escaped+"\""),
                First(original,"\"Value\":\"casino-night\"","\"Value\":\""+escaped+"\""),
                First(original,"\"OriginalLegacyMonster\":","\""+escaped+"\":"),
                First(original,"\"OriginalLegacyWhelps\":[","\"OriginalLegacyWhelps\":[\""+escaped+"\","),
                First(original,"\\\"Active\\\":2","\\\""+escaped.Replace("\\","\\\\")+"\\\":2")
            };
            foreach(string json in mutations)
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async()=>await Read(json));
        }
        [TestCase("\\ud83d\\ude00","\ud83d\ude00")][TestCase("\\ufffd","\ufffd")]
        [TestCase("\\\\uD800","\\uD800")][TestCase("Eroñya","Eroñya")]
        public async Task Schema2PreservesValidUnicodeAndLiteralBackslash(string escaped,string value)
        {
            var p=await Read(First(OnlineLegacyRecognitionFixtures.V2,"\"OriginalLegacyMonster\":\"bugaloo\"","\"OriginalLegacyMonster\":\""+escaped+"\""));
            Assert.AreEqual(value,p.LegacyRecognition.Selections.DeckRecord.OriginalLegacyMonster);
        }

        [Test] public async Task Schema1RetainsItsExactShapeAndExistingConstructorAndInventsNoRights()
        {
            var p = await Read(OnlineLegacyRecognitionFixtures.V1);
            Assert.That(p.Schema, Is.EqualTo(1)); Assert.That(p.LegacyRecognition, Is.Null);
            Assert.That(p.Earthkens, Is.EqualTo(990)); Assert.That(p.Sunkens, Is.EqualTo(2000)); Assert.That(p.EarnedSaturnkens, Is.EqualTo(240));
            Assert.That(p.Revision, Is.EqualTo(83)); Assert.That(p.SelectedLoadout, Is.Null); Assert.That(p.UnrestrictedAbilityAccess, Is.False);
            Assert.That(typeof(OnlineCanonicalProfile).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic).Any(c => c.GetParameters().Length == 19), Is.True);
            Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await Read(First(OnlineLegacyRecognitionFixtures.V2, "\"schema\":2,\"userId\"", "\"schema\":1,\"userId\"")));
            Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await Read(First(OnlineLegacyRecognitionFixtures.V1, "\"schema\":1,\"userId\"", "\"schema\":2,\"userId\"")));
        }
        [Test] public async Task BackendReadV2PreservesEveryEconomicSectionAndSeparatesSelections()
        {
            var p = await Read(OnlineLegacyRecognitionFixtures.V2); var r = p.LegacyRecognition; var rights = r.Rights;
            Assert.That(p.Schema, Is.EqualTo(2)); Assert.That(r.Schema, Is.EqualTo(1)); Assert.That(r.Source, Is.EqualTo("owner-approved-legacy"));
            Assert.That(r.ProposalSha256, Is.EqualTo(p.MigrationProposalSha256)); Assert.That(r.SourceRevision, Is.EqualTo(83)); Assert.That(r.RecognizedAt, Is.EqualTo(100000));
            Assert.That(r.CompetitiveHistoryVerified, Is.False); Assert.That(p.SelectedLoadout, Is.Null);
            Assert.That(rights.FirstWeek.ClaimedDays, Is.EqualTo(7)); Assert.That(rights.FirstWeek.ClassicMapOwned, Is.True);
            Assert.That(rights.PremiumMapIds, Is.EqualTo(new[] { "lounge" })); Assert.That(rights.CharacterSkinIds, Is.EqualTo(new[] { "skin:bugrum-santa-claus" }));
            Assert.That(rights.WalletReceipts.Count, Is.EqualTo(13)); Assert.That(rights.Machines[0].State.DrawCount, Is.EqualTo(1));
            Assert.That(rights.Machines[0].State.Receipts[0].ExpectedRevision, Is.EqualTo(0)); Assert.That(rights.Machines[0].Configuration.Policy.CharacterChanceByDraw[0], Is.EqualTo(0.1));
            Assert.That(rights.WalletReceipts.Last().ShopReceipt.Request.ProfileId, Is.EqualTo(r.Selections.DeckRecord.InventoryProfileId));
            Assert.That(rights.Onboarding.CompletedTutorialModules, Is.EqualTo(new[] { "synthetic:module" })); Assert.That(rights.Onboarding.TutorialPouches.Count, Is.EqualTo(1));
            Assert.That(rights.PouchRoom.Pouches.Select(x => x.SlotIndex), Is.EqualTo(new[] { 15, 16 })); Assert.That(rights.PouchRoom.ActiveIds, Is.EqualTo(new[] { "synthetic:pouch:closed" }));
            Assert.That(rights.PouchRoom.Openings.Count, Is.EqualTo(1)); Assert.That(rights.PouchRoom.ResetPreparations.Count, Is.EqualTo(1)); Assert.That(rights.PouchRoom.Resets.Count, Is.EqualTo(1));
            Assert.That(rights.Progression.Claims.Count, Is.EqualTo(1)); Assert.That(rights.Progression.Pouches.Count, Is.EqualTo(1)); Assert.That(rights.Progression.Openings[0].CharacterId, Is.EqualTo("flo"));
            Assert.That(rights.Economy.ConfigVersion, Is.EqualTo(1)); Assert.That(rights.Economy.Pouches[0].Instance.Id, Is.EqualTo("synthetic:economy-pouch"));
            Assert.That(rights.Economy.Openings.Count, Is.EqualTo(1)); Assert.That(rights.Economy.RewardReceipts[0].PouchIds, Is.EqualTo(new[] { "synthetic:economy-pouch" }));
            Assert.That(rights.Gifts.Receipts.Count, Is.EqualTo(1)); Assert.That(rights.Gifts.Plans.Count, Is.EqualTo(1)); Assert.That(rights.Gifts.LegacyDaily.Receipts[0].Amount, Is.EqualTo(20));
            Assert.That(rights.Gifts.LegacySaturnMigration.Snapshot[0].Amount, Is.EqualTo(2)); Assert.That(rights.CharacterUnlocks.Count, Is.EqualTo(3)); Assert.That(rights.AbilityUnlocks.Count, Is.EqualTo(1));
            Assert.That(rights.LocalTrophyState.Matches[0].Receipt.MatchId, Is.EqualTo("synthetic:local-match"));
            Assert.That(r.Selections.Preferences.Count, Is.EqualTo(5)); Assert.That(r.Selections.Preferences[0].Value, Is.EqualTo("casino-night"));
            Assert.That(r.Selections.DeckRecord.Library.Active, Is.EqualTo(2)); Assert.That(r.Selections.DeckRecord.Library.Decks.Count, Is.EqualTo(5));
            Assert.That(r.Selections.DeckRecord.Library.Decks[0].Whelps, Is.EqualTo(new[] { "blotan", "atori", "bugui", null, null, null, null }));
            Assert.That(r.Selections.DeckRecord.DecksJson, Does.StartWith("{\"Active\":2,")); Assert.That(r.Selections.DeckRecord.OriginalLegacyJson, Is.EqualTo("{}"));
        }
        [Test] public async Task SixTickFieldsRetainExactInt64AboveJavascriptSafeInteger()
        {
            var c = (await Read(OnlineLegacyRecognitionFixtures.V2)).LegacyRecognition.Rights.Challenges[0];
            long exact = 639009668961234567L;
            Assert.That(new[] { c.StartsUtcTicks, c.Progress.LastMutationUtcTicks, c.Progress.Attempts[0].EnteredUtcTicks,
                c.Progress.Attempts[0].Matches[0].StartedUtcTicks, c.Progress.Attempts[0].Matches[0].CompletedUtcTicks, c.AdPreparations[0].PreparedUtcTicks }, Is.All.EqualTo(exact));
            var zero = await Read(OnlineLegacyRecognitionFixtures.V2.Replace("639009668961234567", "0"));
            Assert.That(zero.LegacyRecognition.Rights.Challenges[0].StartsUtcTicks, Is.Zero);
            var max = await Read(OnlineLegacyRecognitionFixtures.V2.Replace("639009668961234567", "3155378975999999999"));
            Assert.That(max.LegacyRecognition.Rights.Challenges[0].StartsUtcTicks, Is.EqualTo(DateTime.MaxValue.Ticks));
        }
        [Test] public async Task OptionalNativeNullIsPreservedAndMissingDailyFileIsDistinctFromEmptyAccount()
        {
            string daily = "\"legacyDaily\":{\"Version\":1,\"Kind\":\"local-player-daily-gifts\",\"ProfileId\":\"00000000000000000000000000000001\",\"Receipts\":[{\"Day\":\"2026-12-09\",\"TableId\":\"synthetic-daily\",\"Currency\":0,\"Amount\":20}]}";
            var p = await Read(First(OnlineLegacyRecognitionFixtures.V2, daily, "\"legacyDaily\":null"));
            Assert.That(p.LegacyRecognition.Rights.Gifts.LegacyDaily, Is.Null);
            Assert.That(p.LegacyRecognition.Rights.WalletReceipts[0].Draw, Is.Null);
            Assert.That(p.LegacyRecognition.Rights.WalletReceipts[0].ShopReceipt, Is.Null);
        }
        [Test] public async Task AllPublishedRecognitionObjectsAndCollectionsAreDeeplyImmutable()
        {
            var r = (await Read(OnlineLegacyRecognitionFixtures.V2)).LegacyRecognition;
            InspectImmutable(r, new HashSet<object>());
            Assert.Throws<NotSupportedException>(() => ((IList<OnlineLegacyGuestWalletEvent>)r.Rights.WalletReceipts).Clear());
            Assert.Throws<NotSupportedException>(() => ((IList<double>)r.Rights.Machines[0].Configuration.Policy.CharacterChanceByDraw)[0] = 1);
            Assert.Throws<NotSupportedException>(() => ((IList<string>)r.Selections.DeckRecord.Library.Decks[0].Whelps)[3] = "flo");
        }
        static void InspectImmutable(object value, HashSet<object> visited)
        {
            if (value == null || value is string || value.GetType().IsValueType || !visited.Add(value)) return;
            if (value is IList list)
            { Assert.That(list.IsReadOnly, Is.True); foreach (var item in list) InspectImmutable(item, visited); return; }
            Assert.That(value.GetType().Namespace, Is.EqualTo("MonsterPouch.Local"));
            Assert.That(value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public), Is.Empty);
            foreach (var p in value.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public))
            { Assert.That(p.CanWrite, Is.False, p.Name); InspectImmutable(p.GetValue(value), visited); }
        }
        [Test] public async Task SignatureCoversRecognitionAtSameRevisionAndStableOrderingIsAccepted()
        {
            var t = new Transport { Body = OnlineLegacyRecognitionFixtures.V2 };
            using (var c = Client(t))
            {
                var first = await c.ReadProgressAsync();
                t.Body = First(t.Body, "\"claimedDays\":7,\"classicMapOwned\":true", "\"classicMapOwned\":true,\"claimedDays\":7");
                Assert.That((await c.ReadProgressAsync()).Revision, Is.EqualTo(first.Revision));
                var accepted = c.Last;
                t.Body = First(t.Body, "\"Value\":\"casino-night\"", "\"Value\":\"lounge\"");
                var error = Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await c.ReadProgressAsync());
                Assert.That(error.Code, Is.EqualTo("canonical-revision-conflict")); Assert.That(c.Last, Is.SameAs(accepted));
            }
        }
        [Test] public async Task RecognizedWalletDoesNotRefillCurrentCanonicalBalanceOrEquipSelections()
        {
            var t = new Transport { Body = OnlineLegacyRecognitionFixtures.V2 };
            using (var c = Client(t))
            {
                var first = await c.ReadProgressAsync(); t.Body = OnlineLegacyRecognitionFixtures.Spent;
                var spent = await c.ReadProgressAsync();
                Assert.That(spent.Earthkens, Is.EqualTo(first.Earthkens - 100)); Assert.That(spent.Revision, Is.EqualTo(first.Revision + 1));
                Assert.That(spent.LegacyRecognition.SourceRevision, Is.EqualTo(first.LegacyRecognition.SourceRevision));
                Assert.That(spent.LegacyRecognition.Rights.WalletReceipts[0].Amounts[0].Amount, Is.EqualTo(1000));
                Assert.That(spent.SelectedLoadout, Is.Null); Assert.That(t.Calls, Is.EqualTo(2));
            }
        }
        [Test] public async Task BackendSnapshotAboveOldNodeCapIsAcceptedOnlyThroughV2OptIn()
        {
            // Generated for SyntheticUser2; bind that identity for this fixture only.
            using (var c = new OnlineCanonicalProfileClient("https://fixture.invalid", new LargeIdentity(), OnlineLegacyRecognitionFixtures.Catalogue(), new Transport { Body = OnlineLegacyRecognitionFixtures.Large }))
            {
                var p = await c.ReadProgressAsync(); Assert.That(p.Schema, Is.EqualTo(2));
                Assert.That(p.LegacyRecognition.Rights.Onboarding.CompletedTutorialModules.Count, Is.EqualTo(2000));
                Assert.That(p.LegacyRecognition.Rights.Gifts.LegacySaturnMigration.Snapshot.Count, Is.EqualTo(2000));
            }
        }
        sealed class LargeIdentity : IOnlineMatchResolverIdentity
        { public string PlayerId => "SyntheticUser2"; public Task<string> AccessTokenAsync(CancellationToken c) => Task.FromResult("synthetic-bearer"); }
        static object ParseGeneric(string json, bool expanded = false)
        {
            var type = typeof(OnlineCanonicalProfile).Assembly.GetType("MonsterPouch.Local.OnlineAuthorityJson", true);
            var parameters = expanded ? new[] { typeof(string), typeof(int), typeof(int), typeof(int) } : new[] { typeof(string), typeof(int) };
            var method = type.GetMethod("Parse", BindingFlags.Static | BindingFlags.NonPublic, null, parameters, null);
            return method.Invoke(null, expanded ? new object[] { json, 589824, 100000, 64 } : new object[] { json, 589824 });
        }
        [Test] public void GenericJsonDefaultNodeAndDepthLimitsRemainExactAfterProfileOptIn()
        {
            string atNodeLimit = "[" + string.Join(",", Enumerable.Repeat("0", 19999)) + "]", aboveNodeLimit = "[" + string.Join(",", Enumerable.Repeat("0", 20000)) + "]";
            Assert.That(ParseGeneric(atNodeLimit), Is.Not.Null); Assert.Throws<TargetInvocationException>(() => ParseGeneric(aboveNodeLimit));
            Assert.That(ParseGeneric(OnlineLegacyRecognitionFixtures.Large, true), Is.Not.Null);
            Assert.Throws<TargetInvocationException>(() => ParseGeneric(aboveNodeLimit));
            Assert.That(ParseGeneric(new string('[', 40) + "0" + new string(']', 40)), Is.Not.Null);
            string deep = new string('[', 41) + "0" + new string(']', 41);
            Assert.Throws<TargetInvocationException>(() => ParseGeneric(deep)); Assert.That(ParseGeneric(deep, true), Is.Not.Null);
            Assert.Throws<TargetInvocationException>(() => ParseGeneric(deep));
            Assert.Throws<TargetInvocationException>(() => ParseGeneric(new string('[', 65) + "0" + new string(']', 65), true));
        }

        [TestCase("future-schema")] [TestCase("missing-recognition")] [TestCase("null-recognition")] [TestCase("extra-root")] [TestCase("extra-right")] [TestCase("missing-section")]
        [TestCase("duplicate-key")] [TestCase("escaped-duplicate")] [TestCase("unknown-native")] [TestCase("missing-native")] [TestCase("null-required-list")]
        [TestCase("recognition-schema")] [TestCase("source")] [TestCase("archive-hash")] [TestCase("proposal-hash")] [TestCase("future-source-revision")] [TestCase("unsafe-recognized-at")]
        [TestCase("verified-history")] [TestCase("ticks-number")] [TestCase("ticks-leading-zero")] [TestCase("ticks-negative")] [TestCase("ticks-overflow")] [TestCase("ticks-exponent")]
        [TestCase("unknown-enum")] [TestCase("unsafe-amount")] [TestCase("string-amount")] [TestCase("infinite-double")] [TestCase("negative-double")] [TestCase("double-bound")]
        [TestCase("wallet-overflow")] [TestCase("wallet-underflow")] [TestCase("shop-future-revision")]
        [TestCase("duplicate-preference")] [TestCase("unknown-preference")] [TestCase("preference-size")] [TestCase("array-size")] [TestCase("duplicate-pouch")]
        [TestCase("first-week")] [TestCase("classic-without-days")] [TestCase("fake-map")] [TestCase("wrong-profile")] [TestCase("deck-version")] [TestCase("embedded-unknown")]
        [TestCase("embedded-duplicate")] [TestCase("snapshot-size")] [TestCase("response-size")] [TestCase("trailing-json")]
        public void MalformedRecognitionFailsClosedAndPreservesLastProfile(string kind)
        {
            string s = OnlineLegacyRecognitionFixtures.V2;
            switch (kind)
            {
                case "future-schema": s = First(s, "\"schema\":2,\"userId\"", "\"schema\":3,\"userId\""); break;
                case "missing-recognition": s = WithoutRecognition(s); break;
                case "null-recognition": s = WithoutRecognition(s); s = s.Substring(0, s.Length - 1) + ",\"legacyRecognition\":null}"; break;
                case "extra-root": s = "{\"extra\":0," + s.Substring(1); break;
                case "extra-right": s = First(s, "\"rights\":{", "\"rights\":{\"Copies\":1,"); break;
                case "missing-section": s = First(s, "\"firstWeek\":{\"claimedDays\":7,\"classicMapOwned\":true},", ""); break;
                case "duplicate-key": s = First(s, "\"claimedDays\":7", "\"claimedDays\":7,\"claimedDays\":7"); break;
                case "escaped-duplicate": s = First(s, "\"claimedDays\":7", "\"claimedDays\":7,\"\\u0063laimedDays\":7"); break;
                case "unknown-native": s = First(s, "\"DrawCount\":1", "\"DrawCount\":1,\"Copies\":1"); break;
                case "missing-native": s = First(s, "\"DrawCount\":1,", ""); break;
                case "null-required-list": s = First(s, "\"completedTutorialModules\":[\"synthetic:module\"]", "\"completedTutorialModules\":null"); break;
                case "recognition-schema": s = First(s, "\"legacyRecognition\":{\"schema\":1", "\"legacyRecognition\":{\"schema\":2"); break;
                case "source": s = s.Replace("owner-approved-legacy", "phone-approved-legacy"); break;
                case "archive-hash": s = First(s, "\"archiveSha256\":\"", "\"archiveSha256\":\"z"); break;
                case "proposal-hash":
                {
                    const string key = "\"proposalSha256\":\"";
                    int at = s.IndexOf(key, s.IndexOf("\"legacyRecognition\"", StringComparison.Ordinal), StringComparison.Ordinal) + key.Length;
                    s = s.Substring(0, at) + new string('a', 64) + s.Substring(at + 64); break;
                }
                case "future-source-revision": s = First(s, "\"sourceRevision\":83", "\"sourceRevision\":84"); break;
                case "unsafe-recognized-at": s = First(s, "\"recognizedAt\":100000", "\"recognizedAt\":9007199254740992"); break;
                case "verified-history": s = First(s, "\"competitiveHistoryVerified\":false", "\"competitiveHistoryVerified\":true"); break;
                case "ticks-number": s = First(s, "\"StartsUtcTicks\":\"639009668961234567\"", "\"StartsUtcTicks\":639009668961234567"); break;
                case "ticks-leading-zero": s = s.Replace("639009668961234567", "0639009668961234567"); break;
                case "ticks-negative": s = s.Replace("639009668961234567", "-1"); break;
                case "ticks-overflow": s = s.Replace("639009668961234567", "3155378976000000000"); break;
                case "ticks-exponent": s = s.Replace("639009668961234567", "6.39009668961234567e17"); break;
                case "unknown-enum": s = First(s, "\"stage\":0", "\"stage\":99"); break;
                case "unsafe-amount": s = First(s, "\"Amount\":1000", "\"Amount\":9007199254740992"); break;
                case "string-amount": s = First(s, "\"Amount\":1000", "\"Amount\":\"1000\""); break;
                case "wallet-overflow": s = First(s, "\"Amount\":1000", "\"Amount\":9007199254740991"); break;
                case "wallet-underflow": s = First(s, "\"Amount\":1000", "\"Amount\":1"); break;
                case "shop-future-revision": s = First(s, "\"ExpectedRevision\":82", "\"ExpectedRevision\":83"); break;
                case "infinite-double": s = First(s, "\"CharacterChanceByDraw\":[0.1", "\"CharacterChanceByDraw\":[1e309"); break;
                case "negative-double": s = First(s, "\"CharacterChanceByDraw\":[0.1", "\"CharacterChanceByDraw\":[-0.1"); break;
                case "double-bound": s = First(s, "\"CharacterChanceByDraw\":[0.1", "\"CharacterChanceByDraw\":[1000000001"); break;
                case "duplicate-preference": s = First(s, "{\"Key\":\"monster-pouch.map-skin\",\"Value\":\"casino-night\"}", "{\"Key\":\"monster-pouch.lobby-style\",\"Value\":\"casino-night\"}"); break;
                case "unknown-preference": s = s.Replace("monster-pouch.map-skin", "unknown-preference"); break;
                case "preference-size": s = First(s, "\"Value\":\"casino-night\"", "\"Value\":\"" + new string('x', 4097) + "\""); break;
                case "array-size": s = First(s, "\"completedTutorialModules\":[\"synthetic:module\"]", "\"completedTutorialModules\":[" + string.Join(",", Enumerable.Range(0, 2001).Select(i => "\"m:" + i + "\"")) + "]"); break;
                case "duplicate-pouch": s = s.Replace("\"Id\":\"synthetic:pouch:opened\"", "\"Id\":\"synthetic:pouch:closed\""); break;
                case "first-week": s = First(s, "\"claimedDays\":7", "\"claimedDays\":8"); break;
                case "classic-without-days": s = First(s, "\"classicMapOwned\":true", "\"classicMapOwned\":false"); break;
                case "fake-map": s = First(s, "\"premiumMapIds\":[\"lounge\"]", "\"premiumMapIds\":[\"casino-night\"]"); break;
                case "wrong-profile": s = First(s, "\"InventoryProfileId\":\"00000000000000000000000000000001\"", "\"InventoryProfileId\":\"00000000000000000000000000000009\""); break;
                case "deck-version": s = First(s, "\"deckRecord\":{\"Version\":4", "\"deckRecord\":{\"Version\":5"); break;
                case "embedded-unknown": s = First(s, "\\\"Active\\\":2", "\\\"Unknown\\\":2"); break;
                case "embedded-duplicate": s = First(s, "\\\"Active\\\":2", "\\\"Active\\\":2,\\\"Active\\\":2"); break;
                case "snapshot-size": s = First(s, "\"OriginalLegacyJson\":\"{}\"", "\"OriginalLegacyJson\":\"" + new string('x', 240000) + "\""); break;
                case "response-size": s += new string(' ', OnlineCanonicalProfileClient.MaxResponseBytes); break;
                case "trailing-json": s += "{}"; break;
                default: throw new AssertionException(kind);
            }
            var t = new Transport { Body = OnlineLegacyRecognitionFixtures.V2 };
            using (var c = Client(t))
            {
                var before = c.ReadProgressAsync().GetAwaiter().GetResult(); t.Body = s;
                var error = Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await c.ReadProgressAsync());
                Assert.That(error.Code, Is.EqualTo("invalid-canonical-response")); Assert.That(c.Last, Is.SameAs(before));
            }
        }
    }
}
