using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;

namespace MonsterPouch.Tests
{
    // Contract fixtures only: these transports are named doubles, never a running server or Android evidence.
    public sealed class OnlineAuthorityClientTests
    {
        const string Match = "1234567890abcdef1234567890abcdef", Epoch = "8be99d8c-0e92-48a8-9e1c-cf8f0df50000";
        static readonly string Content = new string('a', 64), Input = new string('b', 64);
        sealed class IdentityDouble : IOnlineMatchResolverIdentity
        {
            public string PlayerId { get; set; } = "Blue";
            internal bool Retired;
            public Task<string> AccessTokenAsync(CancellationToken cancel) { cancel.ThrowIfCancellationRequested(); if (Retired) throw new InvalidOperationException("retired-account-profile"); return Task.FromResult("explicit-fixture-token"); }
        }
        sealed class SocketDouble : IOnlineAuthoritySocket
        {
            public bool Connected { get; private set; } = true;
            internal void ReopenFixture(){Connected=true;}
            internal readonly List<string> Frames = new List<string>();
            internal Func<string, Task<string>> Reply;
            public Task<string> ExchangeAsync(string frame, int max, CancellationToken cancel) { Frames.Add(frame); return Reply(frame); }
            public Task PingAsync(CancellationToken cancel) => Task.CompletedTask;
            public void Dispose() { Connected = false; }
        }
        sealed class TransportDouble : IOnlineAuthorityTransport
        {
            internal readonly List<string> Bodies = new List<string>(), Urls = new List<string>();
            internal Func<string, string, Task<OnlineAuthorityResponse>> Reply;
            internal readonly SocketDouble Socket = new SocketDouble();
            internal int LastLimit;
            public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string json, int max, CancellationToken cancel)
            { Bodies.Add(json); Urls.Add(url); LastLimit = max; return Reply(url, json); }
            public Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel)
            { Assert.That(url, Does.StartWith("wss://fixture.invalid/v2/match/socket?")); Assert.That(url, Does.Not.Contain("token")); return Task.FromResult<IOnlineAuthoritySocket>(Socket); }
        }
        static OnlineMatchReservation Reservation() => new OnlineMatchReservation { Endpoint = "https://fixture.invalid", MatchId = Match, Epoch = Epoch, Protocol = "mp-test-v2", Content = Content, Rules = "rules-v1" };
        static OnlineAuthorityResponse Json(string body, int status = 200) => new OnlineAuthorityResponse { Body = body, Status = status, ContentType = "application/json; charset=utf-8" };
        static string Draft(string commands = "[]", string ticks = "[]", string sequences = "[]", int seq = 0, bool seal = false) => "{\"schema\":1,\"matchId\":\"" + Match + "\",\"epoch\":\"" + Epoch + "\",\"round\":1,\"side\":0,\"commands\":" + commands + ",\"commandTicks\":" + ticks + ",\"sequences\":" + sequences + ",\"lastSequence\":" + seq + ",\"roundOpenedAt\":1000000,\"sealed\":" + (seal ? "true" : "false") + ",\"journalSeq\":" + (seal ? seq.ToString() : "null") + ",\"inputId\":" + (seal ? "\"" + Input + "\"" : "null") + ",\"preparationTicks\":" + (seal ? "4000" : "null") + "}";
        static string State(int seq = 1, string extra = "", string phase = "active", string result = "null") =>
            "{\"contract\":\"eronya-match-admission-1\",\"matchId\":\"" + Match + "\",\"epoch\":\"" + Epoch + "\",\"protocol\":\"mp-test-v2\",\"content\":\"" + Content + "\",\"rules\":\"rules-v1\",\"seed\":-42,\"localSeat\":0,\"phase\":\"" + phase + "\",\"serverTime\":1000000,\"available\":" + (phase == "finished" ? "false" : "true") + ",\"nextSequence\":" + seq + ",\"bothReady\":true,\"startToken\":null,\"startedAt\":900000,\"result\":" + result + ",\"round\":1,\"roundOpenedAt\":1000000,\"combatStartedAt\":null,\"lastTiming\":null,\"roundResult\":null" + extra + "}";
        static string Receipt(long visible = 2000000) => "{\"contract\":\"eronya-match-admission-1\",\"matchId\":\"" + Match + "\",\"epoch\":\"" + Epoch + "\",\"users\":[\"ugs:Blue\",\"ugs:Red\"],\"reason\":\"completed\",\"winnerId\":\"ugs:Blue\",\"finishedAt\":1000000,\"resultVisibleAt\":" + visible + ",\"policyId\":\"local-online.ladder.2026-10-25\",\"policyVersion\":5,\"rewardPolicyId\":\"match-victory.20-20.v1\",\"awards\":[{\"userId\":\"ugs:Blue\",\"outcome\":\"victory\",\"delta\":30,\"before\":100,\"after\":130,\"revision\":2,\"earthkensDelta\":20,\"sunkensDelta\":20,\"earthkensAfter\":45,\"sunkensAfter\":50}]}";
        static string RoundResult(string accepted = "[0]", int round = 1) => "{\"schema\":1,\"matchId\":\"" + Match + "\",\"epoch\":\"" + Epoch + "\",\"inputId\":\"" + Input + "\",\"round\":" + round + ",\"blueWins\":1,\"redWins\":0,\"terminal\":false,\"winner\":null,\"roundWinner\":\"blue\",\"reason\":\"combat\",\"receiptHash\":\"" + new string('c', 64) + "\",\"combatTicks\":900,\"resultTicks\":1064,\"acceptedBlue\":" + accepted + ",\"acceptedRed\":[]}";
        static string Round(string accepted = "[0]")
        {
            string common = "\"schema\":1,\"matchId\":\"" + Match + "\",\"epoch\":\"" + Epoch + "\",\"round\":1";
            string journal = common + ",\"commands\":[{\"kind\":\"reroll\"}],\"commandTicks\":[3],\"preparationTicks\":4000,\"clockPolicy\":\"server-10ms-v1\"";
            return "{" + common + ",\"reservation\":{\"matchId\":\"" + Match + "\",\"epoch\":\"" + Epoch + "\",\"users\":[\"ugs:Blue\",\"ugs:Red\"],\"protocol\":\"mp-test-v2\",\"content\":\"" + Content + "\",\"rules\":\"rules-v1\",\"seed\":-42},\"preparation\":{\"schema\":1,\"catalogueSha256\":\"" + Content + "\",\"mechanicsVersion\":\"eronya-20261203-shared-combat-math-1.17\",\"abilitySignature\":\"trusted-fixture\",\"clockPolicy\":\"server-10ms-v1\",\"loadouts\":[{\"userId\":\"ugs:Blue\",\"monsterId\":\"bugaloo\",\"whelpIds\":[\"tsu\",\"blotan\"],\"abilityAccess\":{\"unrestricted\":false,\"entries\":[]}},{\"userId\":\"ugs:Red\",\"monsterId\":\"bugaloo\",\"whelpIds\":[\"tsu\",\"blotan\"],\"abilityAccess\":{\"unrestricted\":false,\"entries\":[]}}]},\"blue\":{" + journal + ",\"side\":0},\"red\":{" + journal + ",\"side\":1},\"inputId\":\"" + Input + "\",\"roundResult\":" + RoundResult(accepted) + "}";
        }
        static string IntroState(int seq=1,bool opened=false)=>State(seq).Replace("\"round\":1","\"round\":2")
            .Replace("\"roundOpenedAt\":1000000","\"roundOpenedAt\":"+(opened?"1000000":"null"));
        static string IntroDraft(int seq=0)=>Draft(seq:seq).Replace("\"round\":1","\"round\":2").Replace("\"roundOpenedAt\":1000000","\"roundOpenedAt\":null");
        [Test] public async Task IntroductionAcknowledgementWaitsForServerOpeningAndSendsOnlyOnce()
        {
            bool opened=false;var t=new TransportDouble{Reply=(url,body)=>Task.FromResult(Json(url.EndsWith("draft")?IntroDraft():IntroState()))};
            t.Socket.Reply=frame=>Task.FromResult("{\"ok\":true,\"result\":"+IntroState(2,opened)+"}");
            using(var c=new OnlineAuthorityClient(Reservation(),new IdentityDouble(),t))
            {
                await c.ConnectAsync();Assert.IsFalse(c.PreparationOpen);
                Assert.ThrowsAsync<InvalidOperationException>(async()=>await c.SubmitCommandAsync(2,new PreparationCommand{kind="reroll"}));
                await c.CompleteRoundIntroductionAsync(2);Assert.IsTrue(c.RoundIntroductionConfirmed(2));Assert.IsFalse(c.PreparationOpen);
                await c.CompleteRoundIntroductionAsync(2);Assert.AreEqual(1,t.Socket.Frames.Count);
                Assert.That(t.Socket.Frames[0],Does.Contain("\"action\":\"round-ready\""));Assert.That(t.Socket.Frames[0],Does.Contain("\"round\":2"));
                Assert.That(t.Socket.Frames[0],Does.Not.Contain("winner"));
                opened=true;await c.RefreshAsync();Assert.IsTrue(c.PreparationOpen);Assert.IsFalse(c.HasPending);
            }
        }
        [TestCase(false)][TestCase(true)] public async Task LostIntroductionReplySurvivesDraftRecoveryAndRetriesExactAction(bool committed)
        {
            int next=1,calls=0;var t=new TransportDouble{Reply=(url,body)=>Task.FromResult(Json(url.EndsWith("draft")?IntroDraft(next-1):IntroState(next)))};
            t.Socket.Reply=frame=>{
                if(++calls==1){next=committed?2:1;throw new IOException("explicit-lost-intro-response");}
                next=2;return Task.FromResult("{\"ok\":true,\"result\":"+IntroState(next)+"}");
            };
            using(var c=new OnlineAuthorityClient(Reservation(),new IdentityDouble(),t))
            {
                await c.ConnectAsync();Assert.ThrowsAsync<IOException>(async()=>await c.CompleteRoundIntroductionAsync(2));
                Assert.IsTrue(c.HasPending);Assert.IsFalse(c.RoundIntroductionConfirmed(2));string first=t.Socket.Frames[0];
                t.Socket.ReopenFixture();await c.ConnectAsync();Assert.IsTrue(c.HasPending,"A draft sequence does not prove that round-ready was received.");
                await c.RetryPendingAsync();Assert.AreEqual(first,t.Socket.Frames[1]);Assert.IsTrue(c.RoundIntroductionConfirmed(2));
                Assert.IsFalse(c.HasPending);Assert.IsFalse(c.PreparationOpen);Assert.AreEqual(2,c.Last.NextSequence);
            }
        }
        [Test] public async Task ValidStateBindsOpaqueEpochAndClock()
        {
            var t = new TransportDouble { Reply = (url, body) => Task.FromResult(Json(State())) };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t))
            { var state = await c.RefreshAsync(); Assert.That(state.Epoch, Is.EqualTo(Epoch)); Assert.That(state.Seed, Is.EqualTo(-42)); Assert.That(c.PreparationOpen, Is.True); Assert.That(c.EstimatedServerNow, Is.GreaterThanOrEqualTo(1000000)); }
        }
        [TestCase("duplicate")] [TestCase("missing")] [TestCase("number-string")] [TestCase("numeric-epoch")] [TestCase("foreign")] [TestCase("overflow")] [TestCase("trailing")]
        public void StrictStateRejectsMalformedResponses(string kind)
        {
            string s = State();
            switch (kind)
            {
                case "duplicate": s = State(extra: ",\"available\":false"); break;
                case "missing": s = s.Replace("\"bothReady\":true,", ""); break;
                case "number-string": s = s.Replace("\"nextSequence\":1", "\"nextSequence\":\"1\""); break;
                case "numeric-epoch": s = s.Replace("\"epoch\":\"" + Epoch + "\"", "\"epoch\":123"); break;
                case "foreign": s = State(extra: ",\"winner\":\"blue\""); break;
                case "overflow": s = s.Replace("\"serverTime\":1000000", "\"serverTime\":9007199254740992"); break;
                case "trailing": s += "{}"; break;
            }
            var t = new TransportDouble { Reply = (u, b) => Task.FromResult(Json(s)) };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t)) Assert.ThrowsAsync<InvalidOperationException>(async () => await c.RefreshAsync());
        }
        [Test] public async Task LostCommandReplyRetriesExactBodyAndJournalContainsOnlyConfirmedFrozenCommands()
        {
            int calls = 0; string first = null, journal = null;
            var t = new TransportDouble { Reply = (url, body) => {
                if (url.EndsWith("status")) return Task.FromResult(Json(State()));
                if (url.EndsWith("draft")) return Task.FromResult(Json(Draft()));
                if (url.EndsWith("command")) { calls++; if (calls == 1) { first = body; throw new IOException("explicit-lost-reply-double"); } Assert.That(body, Is.EqualTo(first)); return Task.FromResult(Json("{\"accepted\":true,\"seq\":1,\"tick\":12}")); }
                journal = body; return Task.FromResult(Json("{\"accepted\":true,\"round\":1,\"inputId\":\"" + Input + "\"}"));
            } };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t))
            {
                await c.RefreshAsync(); await c.RecoverDraftAsync(1); var command = new PreparationCommand { kind = "reroll", slot = 7 };
                Assert.ThrowsAsync<IOException>(async () => await c.SubmitCommandAsync(1, command)); command.kind = "sell"; command.slot = 99;
                Assert.That(c.HasPending, Is.True); Assert.ThrowsAsync<InvalidOperationException>(async () => await c.SealJournalAsync(1));
                var receipt = (OnlineAuthorityCommandReceipt)await c.RetryPendingAsync(); Assert.That(receipt.Tick, Is.EqualTo(12)); Assert.That(receipt.RawIndex, Is.Zero);
                await c.SealJournalAsync(1); Assert.That(journal, Does.Contain("\"seq\":2")); Assert.That(journal, Does.Contain("\"kind\":\"reroll\"")); Assert.That(journal, Does.Contain("\"slot\":7")); Assert.That(journal, Does.Not.Contain("sell"));
            }
        }
        [Test] public async Task LostWithdrawalRetainsExactRequestAndResealsWithNextSequence()
        {
            string retry=null, newSeal=null;
            bool opened=false;
            var t=new TransportDouble {Reply=(url,body)=>{
                if(url.EndsWith("status"))return Task.FromResult(Json(State(2)));
                if(url.EndsWith("draft"))return Task.FromResult(Json(Draft(seq:opened?2:1,seal:!opened)));
                if(url.EndsWith("journal-withdraw"))
                {
                    if(!opened){opened=true;retry=body;throw new IOException("lost withdrawal response");}
                    Assert.AreEqual(retry,body);
                    return Task.FromResult(Json("{\"accepted\":true,\"round\":1,\"seq\":2}"));
                }
                Assert.True(url.EndsWith("/journal"));newSeal=body;
                return Task.FromResult(Json("{\"accepted\":true,\"round\":1,\"inputId\":\""+Input+"\"}"));
            }};
            using(var c=new OnlineAuthorityClient(Reservation(),new IdentityDouble(),t))
            {
                await c.RefreshAsync();await c.RecoverDraftAsync(1);
                Assert.ThrowsAsync<IOException>(async()=>await c.WithdrawJournalAsync(1));
                Assert.That(retry,Does.Contain("\"seq\":2"));
                await c.RecoverDraftAsync(1);Assert.True(c.HasPending);
                await c.RetryPendingAsync();Assert.False(c.HasPending);
                await c.SealJournalAsync(1);Assert.That(newSeal,Does.Contain("\"seq\":3"));
            }
        }
        [Test] public async Task ResultReceiptCannotEndPresentationEarly()
        {
            var t = new TransportDouble { Reply = (u, b) => Task.FromResult(Json(State(phase: "finished", result: Receipt()))) };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t))
            { var s = await c.RefreshAsync(); Assert.That(s.Result, Is.Not.Null); Assert.That(c.CanPresentResult, Is.False); Assert.That(s.CanPresentResult(1999999), Is.False); Assert.That(s.CanPresentResult(2000000), Is.True); }
        }
        [Test] public async Task FuturePreparationDoesNotOpenEarly()
        {
            var t = new TransportDouble { Reply = (u, b) => Task.FromResult(Json(State().Replace("\"roundOpenedAt\":1000000", "\"roundOpenedAt\":2000000"))) };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t)) { await c.RefreshAsync(); Assert.That(c.PreparationOpen, Is.False); Assert.ThrowsAsync<InvalidOperationException>(async () => await c.SubmitCommandAsync(1, new PreparationCommand { kind = "reroll" })); }
        }
        [Test] public async Task LateAccountReplyIsIgnored()
        {
            var identity = new IdentityDouble(); var completion = new TaskCompletionSource<OnlineAuthorityResponse>();
            var t = new TransportDouble { Reply = (u, b) => completion.Task };
            using (var c = new OnlineAuthorityClient(Reservation(), identity, t))
            { var reading = c.RefreshAsync(); identity.Retired = true; completion.SetResult(Json(State())); Assert.ThrowsAsync<InvalidOperationException>(async () => await reading); Assert.That(c.Last, Is.Null); }
        }
        [Test] public async Task SuspendedGenerationCannotAcceptLateHttpReply()
        {
            var completion = new TaskCompletionSource<OnlineAuthorityResponse>(); var t = new TransportDouble { Reply = (u, b) => completion.Task };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t))
            { var reading = c.RefreshAsync(); c.Suspend(); completion.SetResult(Json(State())); bool cancelled = false; try { await reading; } catch (OperationCanceledException) { cancelled = true; } Assert.That(cancelled, Is.True); Assert.That(c.Last, Is.Null); }
        }
        [Test] public async Task RoundReadReturnsSealedTicksAndMasksThrough96KiBLimit()
        {
            var t = new TransportDouble { Reply = (u, b) => Task.FromResult(Json(Round())) };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t))
            { var r = await c.ReadRoundAsync(1); Assert.That(t.LastLimit, Is.EqualTo(98304)); Assert.That(r.Blue.CommandTicks, Is.EqualTo(new[] { 3 })); Assert.That(r.Result.AcceptedBlue, Is.EqualTo(new[] { 0 })); Assert.That(r.PreparationJson, Does.Contain("1.17")); Assert.That(r.Blue.ClockPolicy, Is.EqualTo(r.Red.ClockPolicy)); }
        }
        [TestCase("[1]")] [TestCase("[0,0]")] [TestCase("[-1]")]
        public void RoundReadRejectsInvalidAcceptedRawIndices(string indices)
        {
            var t = new TransportDouble { Reply = (u, b) => Task.FromResult(Json(Round(indices))) };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t)) Assert.ThrowsAsync<InvalidOperationException>(async () => await c.ReadRoundAsync(1));
        }
        [Test] public async Task WssUsesAuthorizationConnectionAndRetiresAfterUncertainReply()
        {
            var t = new TransportDouble { Reply = (u, b) => Task.FromResult(Json(u.EndsWith("draft") ? Draft() : State())) };
            t.Socket.Reply = f => throw new IOException("explicit-lost-socket-reply-double");
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t))
            {
                await c.ConnectAsync(); Assert.That(c.Connected, Is.True);
                Assert.ThrowsAsync<IOException>(async () => await c.SubmitCommandAsync(1, new PreparationCommand { kind = "reroll" }));
                Assert.That(c.Connected, Is.False); Assert.That(c.HasPending, Is.True); Assert.That(t.Socket.Frames.Single(), Does.Contain("\"action\":\"command\""));
                Assert.That(t.Bodies.Count, Is.EqualTo(2)); // status+draft only; no automatic second proposal on failed socket.
            }
        }
        [Test] public void NoDefaultEndpointOrIdentityIsAccepted()
        {
            var r = Reservation(); r.Endpoint = "http://fixture.invalid";
            Assert.Throws<ArgumentException>(() => new OnlineAuthorityClient(r, new IdentityDouble()));
            r = Reservation(); r.Epoch = ""; Assert.Throws<ArgumentException>(() => new OnlineAuthorityClient(r, new IdentityDouble()));
        }
        [Test] public async Task ResumeUsesHttpAndKeepsFrozenMatchContext()
        {
            var t = new TransportDouble { Reply = (u, b) => Task.FromResult(Json(State())) };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t)) { await c.ResumeAsync(); Assert.That(t.Urls.Single(), Does.EndWith("/v2/match/resume")); Assert.That(t.Bodies.Single(), Is.EqualTo("{}")); }
        }
        [Test] public async Task ColdRecoveryRestoresOwnReceivedDraftAndSealUsesExactOriginalShape()
        {
            string sealedBody = null;
            var t = new TransportDouble { Reply = (u, b) => Task.FromResult(Json(u.EndsWith("status") ? State(4) : u.EndsWith("draft") ? Draft("[{\"kind\":\"reroll\"}]", "[20]", "[3]", 3) : Capture(b))) };
            string Capture(string body) { sealedBody = body; return "{\"accepted\":true,\"round\":1,\"inputId\":\"" + Input + "\"}"; }
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t))
            {
                await c.RefreshAsync(); Assert.ThrowsAsync<InvalidOperationException>(async () => await c.SealJournalAsync(1));
                var d = await c.RecoverDraftAsync(1); Assert.That(d.Commands.Single().kind, Is.EqualTo("reroll")); await c.SealJournalAsync(1);
                Assert.That(sealedBody, Does.Contain("\"seq\":4")); Assert.That(sealedBody, Does.Contain("\"commands\":[{\"kind\":\"reroll\"}]"));
            }
        }
        [Test] public async Task RecoveryResolvesLostCommandFromServerSequenceWithoutResend()
        {
            string commandBody = null;
            var t = new TransportDouble { Reply = (u, b) => {
                if (u.EndsWith("status")) return Task.FromResult(Json(State()));
                if (u.EndsWith("command")) { commandBody = b; throw new IOException("explicit-accepted-lost-reply-double"); }
                string canonical = commandBody == null ? "[]" : "[" + commandBody.Substring(commandBody.IndexOf("\"command\":", StringComparison.Ordinal) + 10).TrimEnd('}') + "}]";
                return Task.FromResult(Json(commandBody == null ? Draft() : Draft(canonical, "[27]", "[1]", 1)));
            } };
            using (var c = new OnlineAuthorityClient(Reservation(), new IdentityDouble(), t))
            {
                await c.RefreshAsync(); await c.RecoverDraftAsync(1); Assert.ThrowsAsync<IOException>(async () => await c.SubmitCommandAsync(1, new PreparationCommand { kind = "reroll" }));
                var d = await c.RecoverDraftAsync(1); Assert.That(c.HasPending, Is.False); Assert.That(d.RecoveredCommand.Tick, Is.EqualTo(27)); Assert.That(d.RecoveredCommand.RawIndex, Is.Zero); Assert.That(t.Urls.Count(u => u.EndsWith("command")), Is.EqualTo(1));
            }
        }
    }
}
