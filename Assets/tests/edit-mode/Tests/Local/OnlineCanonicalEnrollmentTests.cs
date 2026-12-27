using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    // Prepared contract tests. No guest filesystem, Unity lifecycle, service or real account.
    public sealed class OnlineCanonicalEnrollmentTests
    {
        sealed class Identity : IOnlineMatchResolverIdentity
        {
            public string PlayerId { get; set; } = "New1";
            internal int Reads; internal Action<int> OnRead;
            public Task<string> AccessTokenAsync(CancellationToken cancel)
            { cancel.ThrowIfCancellationRequested(); Reads++; OnRead?.Invoke(Reads); return Task.FromResult("synthetic-bearer"); }
        }
        sealed class Transport : IOnlineAuthorityTransport
        {
            internal string Body = OnlineCanonicalEnrollmentFixtures.Fresh;
            internal int Status = 200; internal int Calls;
            internal readonly List<string> Bodies = new List<string>(), Urls = new List<string>();
            internal Func<CancellationToken, Task<OnlineAuthorityResponse>> Reply;
            public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string json, int max, CancellationToken cancel)
            {
                Calls++; Bodies.Add(json); Urls.Add(url); Assert.AreEqual("synthetic-bearer", bearer);
                Assert.AreEqual(OnlineCanonicalProfileClient.MaxResponseBytes, max);
                return Reply != null ? Reply(cancel) : Task.FromResult(new OnlineAuthorityResponse { Status = Status, ContentType = "application/json", Body = Body });
            }
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel) => throw new AssertionException("No socket allowed.");
        }
        static OnlineCanonicalEnrollmentRequest Request(string id = "enrollment_request_0001") => new OnlineCanonicalEnrollmentRequest(id);
        static OnlineCanonicalProfileClient Client(Transport t, Identity id = null, OnlineCanonicalCatalogue c = null) =>
            new OnlineCanonicalProfileClient("https://fixture.invalid", id ?? new Identity(), c ?? OnlineCanonicalEnrollmentFixtures.Catalogue(), t);

        [Test] public async Task ExplicitEnrollmentSendsOnlyStableRequestPinsAndStarterAndReadsImmutableOrigin()
        {
            var t = new Transport(); var id = new Identity();
            using (var c = Client(t, id))
            {
                var a = await c.EnrollNewPlayerAsync(Request()); var b = await c.EnrollNewPlayerAsync(Request());
                Assert.AreEqual(3, a.Schema); Assert.AreEqual("server-created", a.OriginSource); Assert.IsNull(a.MigrationSource);
                Assert.IsNull(a.MigrationProposalSha256); Assert.IsNull(a.LegacyRecognition); Assert.IsNull(a.Receipt);
                Assert.AreEqual("starter:v3-naturalis", a.ServerEnrollment.PolicyId); Assert.AreEqual(100000, a.ServerEnrollment.CreatedAt);
                Assert.AreEqual(Request().RequestId, a.ServerEnrollment.RequestId); Assert.AreEqual(a.Revision, b.Revision);
                Assert.AreEqual(new[] { "arboreo", "cael", "guarda-veterano" }, a.CharacterIds);
                Assert.IsTrue(a.AbilityAccess.All(x => x.AbilityIds.Count == 3)); Assert.AreEqual(0, a.EarnedSaturnkens);
                Assert.AreEqual(0, a.Earthkens); Assert.AreEqual(0, a.Sunkens); Assert.AreEqual(0, a.Trophies); Assert.IsEmpty(a.CompletedMatches);
                Assert.AreEqual(new[] { "arboreo", "guarda-veterano" }, a.SelectedLoadout.WhelpIds);
                Assert.AreEqual(4, id.Reads); Assert.That(t.Urls, Is.All.EqualTo("https://fixture.invalid/v2/match/enroll"));
                string expected = "{\"requestId\":\"enrollment_request_0001\",\"catalogueSha256\":\"" + a.CatalogueSha256 + "\",\"starterId\":\"cael\"}";
                Assert.That(t.Bodies, Is.All.EqualTo(expected)); Assert.AreSame(b, c.Last);
            }
        }
        [Test] public async Task RetryAdoptsCurrentProfileWithoutApplyingAnAwardOrResettingIt()
        {
            var t = new Transport();
            using (var c = Client(t))
            {
                await c.EnrollNewPlayerAsync(Request()); t.Body = OnlineCanonicalEnrollmentFixtures.Advanced;
                var p = await c.EnrollNewPlayerAsync(Request()); Assert.AreEqual(2, p.Revision); Assert.AreEqual(20, p.Earthkens);
                var replay = await c.EnrollNewPlayerAsync(Request()); Assert.AreEqual(20, replay.Earthkens); Assert.AreEqual(p.Revision, replay.Revision);
                t.Body = OnlineCanonicalEnrollmentFixtures.Fresh;
                var error = Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await c.EnrollNewPlayerAsync(Request()));
                Assert.AreEqual("canonical-revision-rollback", error.Code); Assert.AreSame(replay, c.Last);
            }
        }
        [Test] public async Task OrdinaryReadAcceptsSchema3ButMissingMigrationNeverAutomaticallyEnrolls()
        {
            var t = new Transport();
            using (var c = Client(t))
            {
                Assert.AreEqual(3, (await c.ReadProgressAsync()).Schema); Assert.That(t.Urls.Single(), Does.EndWith("/progress"));
                t.Status = 503; t.Body = "{\"error\":\"canonical_profile_migration_required\"}";
                Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await c.ReadProgressAsync());
                Assert.AreEqual(2, t.Calls); Assert.IsTrue(t.Urls.All(url => !url.EndsWith("/enroll", StringComparison.Ordinal)));
            }
        }
        [TestCase(1)][TestCase(2)] public async Task LegacySchemasRetainTheirMigrationAndRights(int schema)
        {
            var t = new Transport { Body = schema == 1 ? OnlineLegacyRecognitionFixtures.V1 : OnlineLegacyRecognitionFixtures.V2 };
            using (var c = Client(t, new Identity { PlayerId = "SyntheticUser1" }, OnlineLegacyRecognitionFixtures.Catalogue()))
            {
                var p = await c.ReadProgressAsync(); Assert.AreEqual(schema, p.Schema); Assert.IsNull(p.ServerEnrollment);
                Assert.AreEqual("owner-approved-legacy", p.MigrationSource); Assert.IsNotNull(p.MigrationProposalSha256);
                Assert.AreEqual(schema == 2, p.LegacyRecognition != null); Assert.AreEqual(990, p.Earthkens);
            }
        }
        [TestCase("")][TestCase("short")][TestCase("enrollment.request.0001")][TestCase("enrollment_request_0001\n")][TestCase("éééééééééééééééé")]
        public void InvalidRequestsCannotReachTransport(string requestId)
        { Assert.Throws<ArgumentException>(() => Request(requestId)); Assert.Throws<ArgumentException>(() => new OnlineCanonicalEnrollmentRequest("enrollment_request_0001", "bugaloo")); }
        [Test] public void RequestLengthsAreBoundedAndNoIdIsGeneratedImplicitly()
        {
            Assert.Throws<ArgumentException>(() => Request(null)); Assert.Throws<ArgumentException>(() => Request(new string('x', 101)));
            Assert.DoesNotThrow(() => Request(new string('x', 16))); Assert.DoesNotThrow(() => Request(new string('x', 100)));
            var t = new Transport(); using (var c = Client(t)) Assert.Throws<ArgumentNullException>(() => c.EnrollNewPlayerAsync(null)); Assert.AreEqual(0, t.Calls);
        }
        [TestCase("source")][TestCase("request")][TestCase("policy")][TestCase("time")][TestCase("catalogue")][TestCase("legacy")][TestCase("recognition")]
        [TestCase("starter")][TestCase("extra")][TestCase("wallet")][TestCase("trophies")][TestCase("history")][TestCase("revision")][TestCase("wrong-user")]
        [TestCase("abilities")][TestCase("depth")][TestCase("size")][TestCase("duplicate")]
        public void UntrustedOriginsAndInitialRightsFailClosed(string kind)
        {
            string json = OnlineCanonicalEnrollmentFixtures.Fresh;
            switch (kind)
            {
                case "source": json = json.Replace("server-created", "owner-approved-legacy"); break;
                case "request": json = json.Replace("enrollment_request_0001", "enrollment_request_0002"); break;
                case "policy": json = json.Replace("starter:v3-naturalis", "starter:v1"); break;
                case "time": json = json.Replace("\"createdAt\":100000", "\"createdAt\":-1"); break;
                case "catalogue": json = json.Replace(OnlineCanonicalEnrollmentFixtures.Catalogue().Sha256, new string('a', 64)); break;
                case "legacy": json = json.Replace("\"schema\":3", "\"schema\":3,\"migration\":null"); break;
                case "recognition": json = json.Replace("\"schema\":3", "\"schema\":3,\"legacyRecognition\":null"); break;
                case "starter": json = json.Replace("\"starterId\":\"cael\"", "\"starterId\":\"bugaloo\""); break;
                case "extra": json = json.Replace("\"createdAt\":100000", "\"createdAt\":100000,\"approval\":true"); break;
                case "wallet": json = json.Replace("\"earthkens\":0", "\"earthkens\":20"); break;
                case "trophies": json = json.Replace("\"highestTrophies\":0", "\"highestTrophies\":1"); break;
                case "history": json = json.Replace("\"completedMatches\":[]", "\"completedMatches\":[\"invented\"]"); break;
                case "revision": json = json.Replace("\"revision\":1", "\"revision\":0"); break;
                case "wrong-user": json = json.Replace("ugs:New1", "ugs:Other"); break;
                case "abilities": json = json.Replace("\"arboreo-bosque-cerrado\"", "\"unknown-ability\""); break;
                case "depth": json = new string('[', 41) + "0" + new string(']', 41); break;
                case "size": json = new string(' ', OnlineCanonicalProfileClient.MaxResponseBytes) + json; break;
                case "duplicate": json = json.Replace("\"schema\":3", "\"schema\":3,\"schema\":3"); break;
            }
            var t = new Transport { Body = json }; using (var c = Client(t))
            { Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await c.EnrollNewPlayerAsync(Request())); Assert.IsNull(c.Last); }
        }
        [Test] public async Task OriginCannotChangeAtAHigherRevision()
        {
            var t = new Transport(); using (var c = Client(t))
            {
                var p = await c.EnrollNewPlayerAsync(Request());
                t.Body = OnlineCanonicalEnrollmentFixtures.Advanced.Replace("\"createdAt\":100000", "\"createdAt\":100001");
                var error = Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await c.ReadProgressAsync());
                Assert.AreEqual("canonical-enrollment-origin-conflict", error.Code); Assert.AreSame(p, c.Last);
            }
        }
        [Test] public async Task IdentityChangeBeforeOrAfterAwaitDoesNotCreateOrAdoptAnotherAccount()
        {
            var id = new Identity(); var t = new Transport();
            using (var c = Client(t, id))
            {
                id.PlayerId = "Other"; Assert.Throws<OnlineCanonicalProfileFault>(() => c.EnrollNewPlayerAsync(Request())); Assert.AreEqual(0, t.Calls);
            }
            id = new Identity { OnRead = count => { } }; var current = id;
            current.OnRead = count => { if (count == 2) current.PlayerId = "Other"; };
            using (var c = Client(t, current))
            { Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await c.EnrollNewPlayerAsync(Request())); Assert.IsNull(c.Last); Assert.AreEqual(1, t.Calls); }
            await Task.CompletedTask;
        }
        [TestCase("account_exists")][TestCase("enrollment_conflict")][TestCase("enrollment_catalogue_mismatch")]
        public void ServerConflictNeverBecomesAnAutomaticRetry(string code)
        {
            var t = new Transport { Status = 409, Body = "{\"error\":\"" + code + "\"}" };
            using (var c = Client(t))
            { var error = Assert.ThrowsAsync<OnlineCanonicalProfileFault>(async () => await c.EnrollNewPlayerAsync(Request())); Assert.AreEqual(code, error.Code); Assert.AreEqual(1, t.Calls); Assert.IsNull(c.Last); }
        }
        [Test] public void CancellationKeepsCallerRequestAndDoesNotAdoptOrRetry()
        {
            var request = Request(); var t = new Transport { Reply = cancel => Task.FromCanceled<OnlineAuthorityResponse>(new CancellationToken(true)) };
            using (var c = Client(t))
            { Assert.ThrowsAsync(Is.InstanceOf<OperationCanceledException>(), async () => await c.EnrollNewPlayerAsync(request)); Assert.AreEqual(1, t.Calls); Assert.IsNull(c.Last); Assert.AreEqual("enrollment_request_0001", request.RequestId); }
        }
    }
}
