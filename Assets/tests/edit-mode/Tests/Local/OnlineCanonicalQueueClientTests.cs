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
    // Explicit transport doubles. Wire shapes are separately compared to real SQLite server fixtures.
    public sealed class OnlineCanonicalQueueClientTests
    {
        const string Bearer = "fixture-bearer-never-reflect", Match = "1234567890abcdef1234567890abcdef";
        const string Protocol = "mp-configured-protocol-v25", Content = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", Rules = "ranked-1";
        const string Nonce = "{\"contract\":\"rooms-retention-2\",\"nonce\":\"nonce-1\",\"expiresAt\":130000}";
        const string Reserved = "{\"state\":\"reserved\",\"matchId\":\"" + Match + "\",\"epoch\":\"epoch-1\"}";
        static string View(string state = "idle", long seq = 1, string activation = "activation-1", string ticket = null) =>
            "{\"activationId\":\"" + activation + "\",\"nextSequence\":" + seq + ",\"state\":\"" + state + "\",\"ticketId\":" + (ticket == null ? "null" : "\"" + ticket + "\"") + ",\"expires\":160000,\"room\":null}";
        static string Session(string state = "idle", long seq = 1, string activation = "activation-1", string ticket = null) => "{\"contract\":\"rooms-retention-2\",\"session\":" + View(state, seq, activation, ticket) + "}";
        static string Waiting(long seq = 2) => View("waiting", seq, ticket: "ticket-1");
        static string WaitingSession(long seq = 2) => Session("waiting", seq, ticket: "ticket-1");
        static OnlineAuthorityResponse Json(string body, int status = 200) => new OnlineAuthorityResponse { Status = status, ContentType = "application/json; charset=utf-8", Body = body };
        sealed class IdentityDouble : IOnlineMatchResolverIdentity
        {
            public string PlayerId { get; set; } = "Alice";
            internal string Token = Bearer;
            internal Func<CancellationToken, Task<string>> Read;
            public Task<string> AccessTokenAsync(CancellationToken cancel) { cancel.ThrowIfCancellationRequested(); return Read == null ? Task.FromResult(Token) : Read(cancel); }
        }
        sealed class TransportDouble : IOnlineAuthorityTransport, IOnlineProfileQueueTransport
        {
            internal readonly List<string> Actions = new List<string>(), Bodies = new List<string>();
            internal readonly Queue<Func<CancellationToken, Task<OnlineAuthorityResponse>>> Steps = new Queue<Func<CancellationToken, Task<OnlineAuthorityResponse>>>();
            internal Action<string, string> Inspect;
            internal string Avatar;
            public Task<OnlineAuthorityResponse> QueueAsync(string url,string bearer,string json,int max,string avatar,CancellationToken cancel)
            {
                Avatar=avatar;
                return PostAsync(url,bearer,json,max,cancel);
            }
            internal void Add(string body, int status = 200) => Steps.Enqueue(c => Task.FromResult(Json(body, status)));
            internal void Lose() => Steps.Enqueue(c => throw new IOException("lost " + Bearer));
            public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string json, int max, CancellationToken cancel)
            {
                Assert.That(url, Does.StartWith("https://fixture.invalid/v2/match/queue/")); Assert.That(bearer, Is.EqualTo(Bearer)); Assert.That(max, Is.EqualTo(8192));
                string action = url.Substring(url.LastIndexOf('/') + 1); Actions.Add(action); Bodies.Add(json); Inspect?.Invoke(action, json);
                Assert.That(Steps.Count, Is.GreaterThan(0), "Unexpected HTTP request: " + action); return Steps.Dequeue()(cancel);
            }
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel) => throw new AssertionException("Queue must not open WSS.");
        }
        static OnlineCanonicalQueueClient Client(TransportDouble transport, IdentityDouble id = null) => new OnlineCanonicalQueueClient("https://fixture.invalid", id ?? new IdentityDouble(), Protocol, Content, Rules, transport);
        static async Task<OnlineCanonicalQueueFault> Failure(Task task, string code = null)
        {
            try { await task; Assert.Fail("Expected queue fault."); }
            catch (OnlineCanonicalQueueFault e) { Assert.That(e.ToString(), Does.Not.Contain(Bearer)); if (code != null) Assert.That(e.Code, Is.EqualTo(code)); return e; }
            throw new AssertionException("Expected queue fault.");
        }
        static TransportDouble Start()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Add(View()); t.Add(Waiting()); return t;
        }

        [Test]
        public async Task LinkRejectionDoesNotCreateTicketAndNextChallengeCanSucceed()
        {
            var t=new TransportDouble();
            t.Add("{\"error\":\"play_games_link_required\"}",403);t.Add(Nonce);
            using(var c=Client(t))
            {
                var error=await Failure(c.RecoverAsync(),"play_games_link_required");
                Assert.AreEqual(403,error.Status);
                Assert.IsNull(c.Last);Assert.IsFalse(c.HasPendingRequest);
                Assert.IsTrue(OnlineRoom.CanOfferPlayGamesLink(error.Code,c.HasPendingRequest,c.Last));
                Assert.AreEqual("left",(await c.RecoverAsync()).State);
                CollectionAssert.AreEqual(new[]{"challenge","challenge"},t.Actions);
            }
        }
        [TestCase("play_games_link_required",400)]
        [TestCase("play_games_link_required",401)]
        [TestCase("other_forbidden",403)]
        public async Task UnexpectedRejectionsNeverSuggestAccountLink(string code,int status)
        {
            var t=new TransportDouble();t.Add("{\"error\":\""+code+"\"}",status);
            using(var c=Client(t))
            {
                var error=await Failure(c.RecoverAsync(),"queue-server-rejected");
                Assert.IsFalse(OnlineRoom.CanOfferPlayGamesLink(error.Code,c.HasPendingRequest,c.Last));
            }
        }
        [Test]
        public void LinkingCannotDiscardUnknownWritesOrExistingMatches()
        {
            const string code="play_games_link_required";
            Assert.IsTrue(OnlineRoom.CanOfferPlayGamesLink(code,false,new OnlineCanonicalQueueState("left")));
            Assert.IsFalse(OnlineRoom.CanOfferPlayGamesLink(code,true,null));
            Assert.IsFalse(OnlineRoom.CanOfferPlayGamesLink(code,false,new OnlineCanonicalQueueState("left","a")));
            Assert.IsFalse(OnlineRoom.CanOfferPlayGamesLink(code,false,new OnlineCanonicalQueueState("idle","a")));
            Assert.IsFalse(OnlineRoom.CanOfferPlayGamesLink(code,false,new OnlineCanonicalQueueState("waiting","a")));
            Assert.IsFalse(OnlineRoom.CanOfferPlayGamesLink(code,false,new OnlineCanonicalQueueState("reserved",match:Match)));
        }

        [TestCase("miko","miko")]
        [TestCase(null,"profile-neutral")]
        [TestCase("../miko","profile-neutral")]
        [TestCase("cael, miko","profile-neutral")]
        [TestCase("Miko","profile-neutral")]
        public async Task ReservationUsesOnlyItsOwnValidatedProfileHeader(string id,string expected)
        {
            var t=new TransportDouble();var reply=Json(Reserved);reply.RivalProfileAvatar=id;
            t.Steps.Enqueue(_=>Task.FromResult(reply));
            using(var c=Client(t))
            {
                c.ProfileAvatar="bugaloo";
                var state=await c.RecoverAsync();
                Assert.AreEqual("bugaloo",t.Avatar);
                Assert.AreEqual(1,t.Actions.Count);
                Assert.That(t.Bodies.Single(),Does.Not.Contain("bugaloo"));
                Assert.AreEqual(expected,state.Reservation.RivalProfileAvatar);
                reply.RivalProfileAvatar="cael";state.Reservation.RivalProfileAvatar="cael";
                Assert.AreEqual(expected,state.Reservation.RivalProfileAvatar);
            }
        }
        [Test] public async Task WaitingAvatarNeverLeaksIntoAnOlderReservedReply()
        {
            var t=Start();var reply=Json(Waiting());reply.RivalProfileAvatar="miko";
            t.Steps.Enqueue(_=>Task.FromResult(reply));t.Add(Reserved);
            using(var c=Client(t))
            {
                c.ProfileAvatar="x\r\nInvalid";await c.BeginOrRecoverAsync(41);
                Assert.AreEqual(LobbyAvatarSelection.DefaultId,t.Avatar);
                await c.RecoverAsync();
                var state=await c.RecoverAsync();
                Assert.AreEqual(LobbyAvatarSelection.DefaultId,state.Reservation.RivalProfileAvatar);
            }
        }

        [TestCase("Rival")]
        [TestCase("OPPONENT")]
        [TestCase("WINNER")]
        [TestCase("Érika 龍 🐾")]
        public async Task QA45ReservationPreservesLiteralPublicNameAndFreezesIt(string name)
        {
            var t=new TransportDouble();var reply=Json(Reserved);reply.RivalName=name;
            t.Steps.Enqueue(_=>Task.FromResult(reply));
            using(var c=Client(t))
            {
                var state=await c.RecoverAsync();
                Assert.AreEqual(name,state.Reservation.RivalName);
                reply.RivalName="Other";state.Reservation.RivalName="Changed";
                Assert.AreEqual(name,state.Reservation.RivalName);
            }
        }
        [Test] public async Task QA45WaitingNameCannotLeakIntoLegacyRecoveredReservation()
        {
            var t=Start();var reply=Json(Waiting());reply.RivalName="Other";
            t.Steps.Enqueue(_=>Task.FromResult(reply));t.Add(Reserved);
            using(var c=Client(t))
            {
                await c.BeginOrRecoverAsync(41);await c.RecoverAsync();
                Assert.IsNull((await c.RecoverAsync()).Reservation.RivalName);
            }
        }
        [TestCase("Rival")]
        [TestCase("Érika 龍 🐾")]
        public void QA45HeaderUsesStrictUtf8Base64AndCanonicalPublicName(string name)
        {
            string header=Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(name));
            Assert.AreEqual(name,OnlineAuthorityTransport.DecodeRivalName(header));
            Assert.IsNull(OnlineAuthorityTransport.DecodeRivalName("not base64"));
            Assert.IsNull(OnlineAuthorityTransport.DecodeRivalName("/w=="));
            Assert.IsNull(OnlineAuthorityTransport.DecodeRivalName(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("ugs:private"))));
            Assert.IsNull(OnlineAuthorityTransport.DecodeRivalName(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("<b>Rival</b>"))));
        }
        [Test] public async Task BeginUsesExactCanonicalFieldsAndMeasuredLatency()
        {
            var t = Start(); using (var c = Client(t))
            {
                var state = await c.BeginOrRecoverAsync(67.125);
                Assert.That(state.State, Is.EqualTo("waiting")); Assert.That(state.NextSequence, Is.EqualTo(2)); Assert.That(state, Is.SameAs(c.Last));
                Assert.That(t.Actions, Is.EqualTo(new[] { "challenge", "activate", "queue" }));
                var activate = OnlineAuthorityJson.Parse(t.Bodies[1], 4096); activate.Keys("requestId,nonce"); Assert.That(activate.Get("nonce").String(), Is.EqualTo("nonce-1"));
                var queue = OnlineAuthorityJson.Parse(t.Bodies[2], 4096); queue.Keys("activationId,requestId,seq,mode,protocol,content,rules,region,latencyMs");
                Assert.That(queue.Get("mode").String(), Is.EqualTo("ranked")); Assert.That(queue.Get("region").String(), Is.EqualTo("beta-fixed")); Assert.That(queue.Get("protocol").String(), Is.EqualTo(Protocol));
                Assert.That(queue.Get("content").String(), Is.EqualTo(Content)); Assert.That(queue.Get("rules").String(), Is.EqualTo(Rules)); Assert.That(queue.Get("latencyMs").Raw, Is.EqualTo("67.125"));
                Assert.That(t.Bodies.Last(), Does.Not.Contain("trophies")); Assert.That(t.Bodies.Last(), Does.Not.Contain("loadout")); Assert.That(c.HasPendingRequest, Is.False);
            }
        }
        [Test] public async Task RepeatedBeginRecoversWaitingWithoutSecondActivationOrQueue()
        {
            var t = Start(); t.Add(WaitingSession()); using (var c = Client(t))
            { await c.BeginOrRecoverAsync(20); await c.BeginOrRecoverAsync(88); Assert.That(t.Actions, Is.EqualTo(new[] { "challenge", "activate", "queue", "challenge" })); }
        }
        [Test] public async Task RecoveryCanReturnReservationWithoutSelectionOrLatencyAndAdapterIsFresh()
        {
            var t = new TransportDouble(); var id = new IdentityDouble(); t.Add(Reserved);
            using (var c = Client(t, id))
            {
                var state = await c.RecoverAsync(); var r = state.Reservation; Assert.That(r.MatchId, Is.EqualTo(Match)); Assert.That(r.Endpoint, Is.EqualTo("https://fixture.invalid"));
                Assert.That(r.Protocol, Is.EqualTo(Protocol)); Assert.That(r.Content, Is.EqualTo(Content)); Assert.That(r.Rules, Is.EqualTo(Rules)); Assert.That(await r.AccessToken(default), Is.EqualTo(Bearer));
                r.MatchId = "mutated"; Assert.That(state.Reservation.MatchId, Is.EqualTo(Match));
                Assert.That(await c.CancelAsync(), Is.SameAs(state)); Assert.That(await c.BeginOrRecoverAsync(20), Is.SameAs(state)); Assert.That(t.Actions.Count, Is.EqualTo(1));
                id.PlayerId = "Bob"; await Failure(state.Reservation.AccessToken(default), "queue-identity-changed");
            }
        }
        [Test] public async Task RecoverEmptyAndIdleNeverCreatesAdmission()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Add(Session()); using (var c = Client(t))
            { Assert.That((await c.RecoverAsync()).State, Is.EqualTo("left")); Assert.That((await c.RecoverAsync()).State, Is.EqualTo("idle")); Assert.That(t.Actions, Is.EqualTo(new[] { "challenge", "challenge" })); }
        }
        [Test] public async Task LostActivateRetriesExactRequestThenQueuesOnlyOnce()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Lose(); t.Add(View()); t.Add(Session()); t.Add(Waiting());
            using (var c = Client(t))
            {
                await Failure(c.BeginOrRecoverAsync(21), "queue-transport-unavailable"); Assert.That(c.HasPendingRequest, Is.True);
                Assert.That((await c.BeginOrRecoverAsync(21)).State, Is.EqualTo("waiting")); Assert.That(t.Bodies[2], Is.EqualTo(t.Bodies[1]));
                Assert.That(t.Actions, Is.EqualTo(new[] { "challenge", "activate", "activate", "challenge", "queue" }));
            }
        }
        [Test] public async Task LostQueueRetriesExactBodyDespiteNewLatencyAndCanReturnReservation()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Add(View()); t.Lose(); t.Add(Reserved);
            using (var c = Client(t))
            {
                await Failure(c.BeginOrRecoverAsync(87.5)); var state = await c.BeginOrRecoverAsync(1);
                Assert.That(state.State, Is.EqualTo("reserved")); Assert.That(t.Bodies[3], Is.EqualTo(t.Bodies[2])); Assert.That(t.Bodies[3], Does.Contain("87.5"));
            }
        }
        [Test] public async Task ExpiredChallengeRecoversWithNewNonceAfterExactRetryRejected()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Lose(); t.Add("{\"error\":\"stale_challenge\"}", 409); t.Add(Nonce.Replace("nonce-1", "nonce-2")); t.Add(View()); t.Add(Waiting());
            using (var c = Client(t))
            { await Failure(c.BeginOrRecoverAsync(20)); await c.BeginOrRecoverAsync(20); Assert.That(t.Bodies[2], Is.EqualTo(t.Bodies[1])); Assert.That(t.Bodies[4], Does.Contain("nonce-2")); }
        }
        [Test] public async Task PollAndHeartbeatUseCurrentActivationAndConfirmedNextSequence()
        {
            var t = Start(); t.Add(Waiting()); t.Add(Waiting()); t.Add(Waiting(3));
            using (var c = Client(t))
            {
                await c.BeginOrRecoverAsync(20); await c.PollAsync(); Assert.That((await c.HeartbeatAsync()).NextSequence, Is.EqualTo(3));
                Assert.That(t.Actions, Is.EqualTo(new[] { "challenge", "activate", "queue", "status", "status", "heartbeat" }));
                Assert.That(t.Bodies[3], Is.EqualTo("{\"activationId\":\"activation-1\"}")); Assert.That(OnlineAuthorityJson.Parse(t.Bodies.Last(), 4096).Get("seq").Integer(), Is.EqualTo(2));
            }
        }
        [Test] public async Task LostHeartbeatRetriesExactlyBeforePolling()
        {
            var t = Start(); t.Add(Waiting()); t.Lose(); t.Add(Waiting(3)); t.Add(Waiting(3));
            using (var c = Client(t))
            { await c.BeginOrRecoverAsync(20); await Failure(c.HeartbeatAsync()); await c.PollAsync(); Assert.That(t.Bodies[5], Is.EqualTo(t.Bodies[4])); }
        }
        [Test] public async Task StaleActivationPollRecoversServerOwnedSession()
        {
            var t = Start(); t.Add("{\"error\":\"stale_activation\"}", 409); t.Add(Session("waiting", 7, "new-activation", "new-ticket"));
            using (var c = Client(t))
            { await c.BeginOrRecoverAsync(20); var state = await c.PollAsync(); Assert.That(state.ActivationId, Is.EqualTo("new-activation")); Assert.That(state.NextSequence, Is.EqualTo(7)); }
        }
        [Test] public async Task CancelBeforeAdmissionDoesNotActivateOrQueue()
        {
            var t = new TransportDouble(); t.Add(Nonce); using (var c = Client(t))
            { Assert.That((await c.CancelAsync()).State, Is.EqualTo("left")); Assert.That(t.Actions, Is.EqualTo(new[] { "challenge" })); }
        }
        [Test] public async Task CancelAmbiguousQueueCompletesExactRetryBeforeLeaving()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Add(View()); t.Lose(); t.Add(Waiting()); t.Add(WaitingSession()); t.Add("{\"state\":\"left\"}");
            using (var c = Client(t))
            {
                await Failure(c.BeginOrRecoverAsync(20)); Assert.That((await c.CancelAsync()).State, Is.EqualTo("left"));
                Assert.That(t.Actions, Is.EqualTo(new[] { "challenge", "activate", "queue", "queue", "challenge", "leave" }));
                Assert.That(t.Bodies[3], Is.EqualTo(t.Bodies[2]));
                Assert.That(OnlineAuthorityJson.Parse(t.Bodies.Last(), 4096).Get("seq").Integer(), Is.EqualTo(2));
            }
        }
        [Test] public async Task CancelLostActivationClosesLateOriginalWithExactRetryBeforeLeave()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Lose(); t.Add(View()); t.Add(Session()); t.Add("{\"state\":\"left\"}"); using (var c = Client(t))
            { await Failure(c.BeginOrRecoverAsync(20)); Assert.That((await c.CancelAsync()).State, Is.EqualTo("left")); Assert.That(t.Actions, Is.EqualTo(new[] { "challenge", "activate", "activate", "challenge", "leave" })); Assert.That(t.Bodies[2], Is.EqualTo(t.Bodies[1])); }
        }
        [Test] public async Task CancelRetryThatReservesMatchReturnsItInsteadOfLeaving()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Add(View()); t.Lose(); t.Add(Reserved); using (var c = Client(t))
            { await Failure(c.BeginOrRecoverAsync(20)); Assert.That((await c.CancelAsync()).State, Is.EqualTo("reserved")); Assert.That(t.Actions, Is.EqualTo(new[] { "challenge", "activate", "queue", "queue" })); Assert.That(t.Bodies[3], Is.EqualTo(t.Bodies[2])); }
        }
        [TestCase("activate")] [TestCase("queue")] public async Task CancelFencesDelayedOriginalBeforeItCouldConfirmAfterFastChallenge(string delayed)
        {
            var t = new TransportDouble(); string originalBody = null; var remote = new Dictionary<string, string>(); bool remoteSession = false;
            t.Inspect = (action, body) =>
            {
                if (action == delayed && originalBody == null) originalBody = body;
                else if (action == delayed) { Assert.That(body, Is.EqualTo(originalBody)); remote[body] = delayed == "activate" ? View() : Waiting(); remoteSession = true; }
                if (action == "leave") remoteSession = false;
            };
            t.Add(Nonce); if (delayed == "queue") t.Add(View()); t.Lose();
            t.Add(delayed == "activate" ? View() : Waiting()); t.Add(delayed == "activate" ? Session() : WaitingSession()); t.Add("{\"state\":\"left\"}");
            using (var c = Client(t))
            {
                await Failure(c.BeginOrRecoverAsync(20));
                // A faster challenge could show nonce/idle while the original is still in authentication.
                // Cancel must send the exact retry BEFORE asking that inconclusive read.
                int beforeCancel = t.Actions.Count; await c.CancelAsync(); Assert.That(t.Actions[beforeCancel], Is.EqualTo(delayed));
                Assert.That(remote.ContainsKey(originalBody), Is.True); Assert.That(remoteSession, Is.False);
                // The late original shares the same body/operation, so cannot create another session.
                Assert.That(remote.Count, Is.EqualTo(1)); Assert.That(c.Last.State, Is.EqualTo("left"));
            }
        }
        [Test] public async Task CancelDuringActivationStopsBeforeQueueAndLeavesRecoveredSession()
        {
            var t = new TransportDouble(); var entered = new TaskCompletionSource<bool>(); var response = new TaskCompletionSource<OnlineAuthorityResponse>();
            t.Add(Nonce); t.Steps.Enqueue(c => { entered.SetResult(true); return response.Task; }); t.Add(Session()); t.Add("{\"state\":\"left\"}"); t.Add(Nonce);
            using (var c = Client(t))
            {
                var begin = c.BeginOrRecoverAsync(20); await entered.Task; var cancel = c.CancelAsync(); response.SetResult(Json(View()));
                Assert.That((await begin).State, Is.EqualTo("left")); Assert.That((await cancel).State, Is.EqualTo("left")); Assert.That(t.Actions, Does.Not.Contain("queue"));
            }
        }
        [Test] public async Task CancellationLosingRaceToReservationPreservesMatch()
        {
            var t = Start(); t.Add(Reserved); using (var c = Client(t))
            { await c.BeginOrRecoverAsync(20); var state = await c.CancelAsync(); Assert.That(state.State, Is.EqualTo("reserved")); Assert.That(state.Reservation.MatchId, Is.EqualTo(Match)); Assert.That(t.Actions, Does.Not.Contain("leave")); }
        }
        [Test] public async Task LeaveResponseCanBecomeReservationAndMustNotBeReportedCanceled()
        {
            var t = Start(); t.Add(WaitingSession()); t.Add(Reserved); using (var c = Client(t))
            { await c.BeginOrRecoverAsync(20); Assert.That((await c.CancelAsync()).State, Is.EqualTo("reserved")); Assert.That(t.Actions.Last(), Is.EqualTo("leave")); }
        }
        [Test] public async Task LostLeaveRetriesExactRequestIdAndSequence()
        {
            var t = Start(); t.Add(WaitingSession()); t.Lose(); t.Add("{\"state\":\"left\"}"); using (var c = Client(t))
            { await c.BeginOrRecoverAsync(20); await Failure(c.CancelAsync()); Assert.That((await c.CancelAsync()).State, Is.EqualTo("left")); Assert.That(t.Bodies[5], Is.EqualTo(t.Bodies[4])); }
        }
        [Test] public async Task ConcurrentBeginClicksSerializeAndRecoverSingleQueue()
        {
            var t = new TransportDouble(); var gate = new TaskCompletionSource<OnlineAuthorityResponse>(); t.Steps.Enqueue(c => gate.Task); t.Add(View()); t.Add(Waiting()); t.Add(WaitingSession());
            using (var c = Client(t))
            {
                var a = c.BeginOrRecoverAsync(20); var b = c.BeginOrRecoverAsync(20); Assert.That(t.Actions.Count, Is.EqualTo(1)); gate.SetResult(Json(Nonce)); await Task.WhenAll(a, b);
                Assert.That(t.Actions.Count(x => x == "activate"), Is.EqualTo(1)); Assert.That(t.Actions.Count(x => x == "queue"), Is.EqualTo(1));
            }
        }
        [TestCase(1)] [TestCase(3)] public async Task MutationSequenceRegressionOrGapNeverAdvancesLast(int returnedNext)
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Add(View()); t.Add(Waiting(returnedNext)); using (var c = Client(t))
            { await Failure(c.BeginOrRecoverAsync(20), "invalid-queue-response"); Assert.That(c.Last.State, Is.EqualTo("idle")); Assert.That(c.Last.NextSequence, Is.EqualTo(1)); Assert.That(c.HasPendingRequest, Is.True); }
        }
        [Test] public async Task PollRegressionRetainsLastAndDoesNotInventSequence()
        {
            var t = Start(); t.Add(Waiting(1)); using (var c = Client(t))
            { await c.BeginOrRecoverAsync(20); var last = c.Last; await Failure(c.PollAsync(), "queue-sequence-regression"); Assert.That(c.Last, Is.SameAs(last)); }
        }
        [TestCase("extra")] [TestCase("version")] [TestCase("duplicate")] [TestCase("match")] [TestCase("room")] [TestCase("contract")] [TestCase("type")] [TestCase("html")] [TestCase("size")]
        public async Task InvalidServerFormsFailClosed(string kind)
        {
            string body = Reserved;
            if (kind == "extra") body = Reserved.Replace("}", ",\"unexpected\":true}");
            if (kind == "version") body = Reserved.Replace("}", ",\"protocol\":\"wrong\"}");
            if (kind == "duplicate") body = Reserved.Replace("}", ",\"state\":\"reserved\"}");
            if (kind == "match") body = Reserved.Replace(Match, "foreign");
            if (kind == "room") body = Session().Replace("\"room\":null", "\"room\":{}");
            if (kind == "contract") body = Nonce.Replace("rooms-retention-2", "wrong");
            if (kind == "type") body = Session().Replace("\"nextSequence\":1", "\"nextSequence\":\"1\"");
            if (kind == "html") body = "<html>" + Bearer;
            if (kind == "size") body = new string('x', 8193);
            var t = new TransportDouble(); t.Add(body); using (var c = Client(t)) { await Failure(c.RecoverAsync(), "invalid-queue-response"); Assert.That(c.Last, Is.Null); }
        }
        [TestCase(302)] [TestCase(307)] [TestCase(401)] [TestCase(503)] public async Task RejectedHttpNeverReflectsRemoteBearer(int status)
        {
            var t = new TransportDouble(); t.Add("{\"error\":\"" + Bearer + "\"}", status); using (var c = Client(t)) { await Failure(c.RecoverAsync(), "queue-server-rejected"); Assert.That(t.Actions.Count, Is.EqualTo(1)); }
        }
        [Test] public async Task IdentityChangeDuringTransportCannotAdoptOldReply()
        {
            var id = new IdentityDouble(); var t = new TransportDouble(); t.Steps.Enqueue(c => { id.PlayerId = "Bob"; return Task.FromResult(Json(Reserved)); });
            using (var c = Client(t, id)) { await Failure(c.RecoverAsync(), "queue-identity-changed"); Assert.That(c.Last, Is.Null); }
        }
        [Test] public async Task IdentityChangeDuringAuthenticationCannotSend()
        {
            var id = new IdentityDouble(); id.Read = c => { id.PlayerId = "Bob"; return Task.FromResult(Bearer); }; var t = new TransportDouble();
            using (var c = Client(t, id)) { await Failure(c.RecoverAsync(), "queue-identity-changed"); Assert.That(t.Actions.Count, Is.Zero); }
        }
        [TestCase("bad token")] [TestCase("bad\r\ntoken")] [TestCase("")] public async Task InvalidBearerNeverReachesTransport(string token)
        {
            var t = new TransportDouble(); using (var c = Client(t, new IdentityDouble { Token = token })) { await Failure(c.RecoverAsync(), "queue-authentication-required"); Assert.That(t.Actions.Count, Is.Zero); }
        }
        [Test] public async Task DisposeCancelsLocalNetworkAndDoesNotPromiseRemoteLeave()
        {
            var t = new TransportDouble(); t.Steps.Enqueue(async cancel => { await Task.Delay(10000, cancel); return Json(Reserved); });
            var c = Client(t); var request = c.RecoverAsync(); c.Dispose();
            try { await request; Assert.Fail("Expected canceled local request."); } catch (OperationCanceledException e) { Assert.That(e.ToString(), Does.Not.Contain(Bearer)); }
            Assert.That(c.Last, Is.Null); Assert.That(t.Actions, Does.Not.Contain("leave"));
        }
        [Test] public async Task CallerCancellationPreservesAmbiguousQueueForExactRetry()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Add(View()); var entered = new TaskCompletionSource<bool>(); t.Steps.Enqueue(async cancel => { entered.SetResult(true); await Task.Delay(10000, cancel); return Json(Waiting()); });
            t.Add(Reserved); using (var c = Client(t)) using (var cancel = new CancellationTokenSource())
            {
                var begin = c.BeginOrRecoverAsync(20, cancel.Token); await entered.Task; cancel.Cancel(); try { await begin; Assert.Fail("Expected canceled local request."); } catch (OperationCanceledException) { }
                Assert.That(c.HasPendingRequest, Is.True); await c.BeginOrRecoverAsync(30); Assert.That(t.Bodies[3], Is.EqualTo(t.Bodies[2]));
            }
        }
        [TestCase("http://fixture.invalid")] [TestCase("https://fixture.invalid/path")] [TestCase("https://fixture.invalid/?query")] [TestCase("https://user@fixture.invalid")] [TestCase("https://fixture.invalid/#hash")]
        public void UnsafeOriginsRejected(string origin) => Assert.Throws<ArgumentException>(() => new OnlineCanonicalQueueClient(origin, new IdentityDouble(), Protocol, Content, Rules));
        [TestCase(-1)] [TestCase(double.NaN)] [TestCase(double.PositiveInfinity)] public void InvalidLatencyNeverSends(double latency)
        { var t = new TransportDouble(); using (var c = Client(t)) { Assert.Throws<ArgumentException>(() => c.BeginOrRecoverAsync(latency)); Assert.That(t.Actions.Count, Is.Zero); } }
        [Test] public async Task ExcessLatencyIsSentUnclampedAndServerRejectionDoesNotAdvance()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Add(View()); t.Add("{\"error\":\"invalid_latency\"}", 422); using (var c = Client(t))
            { await Failure(c.BeginOrRecoverAsync(999), "invalid_latency"); Assert.That(t.Bodies.Last(), Does.Contain("\"latencyMs\":999")); Assert.That(c.Last.NextSequence, Is.EqualTo(1)); }
        }
        [Test] public async Task DefinitivelyRejectedQueueCanBeCanceledWithoutRetryingInvalidBody()
        {
            var t = new TransportDouble(); t.Add(Nonce); t.Add(View()); t.Add("{\"error\":\"invalid_latency\"}", 422); t.Add(Session()); t.Add("{\"state\":\"left\"}");
            using (var c = Client(t))
            { await Failure(c.BeginOrRecoverAsync(999)); Assert.That(c.HasPendingRequest, Is.False); Assert.That((await c.CancelAsync()).State, Is.EqualTo("left")); Assert.That(t.Actions.Count(a => a == "queue"), Is.EqualTo(1)); }
        }
        [TestCase("protocol")] [TestCase("content")] [TestCase("rules")] public void InvalidVersionContextRejectedBeforeTransport(string field)
        {
            Assert.Throws<ArgumentException>(() => new OnlineCanonicalQueueClient("https://fixture.invalid", new IdentityDouble(), field == "protocol" ? "wrong" : Protocol, field == "content" ? "wrong" : Content, field == "rules" ? "wrong rules" : Rules));
        }
        [Test] public async Task AuthenticationExceptionDoesNotExposeBearer()
        {
            var id = new IdentityDouble { Read = c => throw new IOException(Bearer) }; var t = new TransportDouble();
            using (var c = Client(t, id)) { await Failure(c.RecoverAsync(), "queue-authentication-required"); Assert.That(t.Actions.Count, Is.Zero); }
        }
        [Test] public async Task UnavailableRecoveryCanStillRetireItsKnownSearch()
        {
            var t=Start();t.Add("{\"error\":\"trusted_providers_required\"}",503);t.Add("{\"state\":\"left\"}");
            using(var c=Client(t))
            {await c.BeginOrRecoverAsync(42);Assert.AreEqual("left",(await c.CancelAsync()).State);Assert.AreEqual("retire",t.Actions.Last());Assert.AreEqual("{\"activationId\":\"activation-1\"}",t.Bodies.Last());}
        }
        [Test] public async Task CapacityRejectedLeaveCanRetireWithoutRepeatingAdmission()
        {
            var t=Start();t.Add(WaitingSession());t.Add("{\"error\":\"authority_daily_capacity\"}",503);
            t.Add("{\"error\":\"authority_daily_capacity\"}",503);t.Add("{\"state\":\"left\"}");
            using(var c=Client(t))
            {await c.BeginOrRecoverAsync(42);await Failure(c.CancelAsync());Assert.True(c.HasPendingRequest);Assert.AreEqual("left",(await c.CancelAsync()).State);Assert.AreEqual(t.Bodies[4],t.Bodies[5]);Assert.AreEqual("retire",t.Actions.Last());}
        }
        [Test] public async Task CapacityRejectionRetiresKnownActivationWithoutAdmittingAgain()
        {
            var t=new TransportDouble();t.Add(Nonce);t.Add(View());t.Add("{\"error\":\"daily_admission_capacity\"}",503);
            t.Add("{\"error\":\"daily_admission_capacity\"}",503);t.Add("{\"state\":\"left\"}");
            using(var c=Client(t))
            {
                await Failure(c.BeginOrRecoverAsync(42));Assert.True(c.HasPendingRequest);
                Assert.AreEqual("left",(await c.CancelAsync()).State);Assert.False(c.HasPendingRequest);
                CollectionAssert.AreEqual(new[]{"challenge","activate","queue","queue","retire"},t.Actions);
                Assert.AreEqual(t.Bodies[2],t.Bodies[3]);Assert.AreEqual("{\"activationId\":\"activation-1\"}",t.Bodies[4]);
            }
        }
        [Test] public async Task UnknownActivationIsFencedByOriginalRequestAndNonceAndRetriedExactly()
        {
            var t=new TransportDouble();t.Add(Nonce);t.Add("{\"error\":\"daily_admission_capacity\"}",503);
            t.Add("{\"error\":\"daily_admission_capacity\"}",503);t.Lose();t.Add("{\"state\":\"left\"}");
            using(var c=Client(t))
            {
                await Failure(c.BeginOrRecoverAsync(42));await Failure(c.CancelAsync());Assert.True(c.HasPendingRequest);
                Assert.AreEqual("left",(await c.CancelAsync()).State);Assert.False(c.HasPendingRequest);
                CollectionAssert.AreEqual(new[]{"challenge","activate","activate","retire","retire"},t.Actions);
                var activate=OnlineAuthorityJson.Parse(t.Bodies[1],4096);var retire=OnlineAuthorityJson.Parse(t.Bodies[3],4096);
                retire.Keys("activationRequestId,nonce");Assert.AreEqual(activate.Get("requestId").String(),retire.Get("activationRequestId").String());
                Assert.AreEqual(activate.Get("nonce").String(),retire.Get("nonce").String());Assert.AreEqual(t.Bodies[3],t.Bodies[4]);
            }
        }
        [TestCase(true)][TestCase(false)] public async Task RetirementReportsReservedMatchOrNewerSearchInsteadOfFalseAbsence(bool reserved)
        {
            var t=new TransportDouble();t.Add(Nonce);t.Add(View());t.Add("{\"error\":\"daily_admission_capacity\"}",503);
            t.Add("{\"error\":\"daily_admission_capacity\"}",503);t.Add(reserved?Reserved:View("waiting",2,"activation-2","ticket-2"));
            using(var c=Client(t))
            {await Failure(c.BeginOrRecoverAsync(42));var result=await c.CancelAsync();Assert.AreEqual(reserved?"reserved":"waiting",result.State);if(!reserved)Assert.AreEqual("activation-2",result.ActivationId);}
        }

    }
}
