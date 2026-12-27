using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    // Main-thread owned, per frozen account and match. This object does not start matches, replay combat or modify balances.
    public sealed class OnlineAuthorityClient : IDisposable
    {
        public const int ResponseBytes = 8192, RoundResponseBytes = 98304, JournalBytes = 32768;
        readonly IOnlineMatchResolverIdentity identity;
        readonly IOnlineAuthorityTransport transport;
        readonly OnlineMatchReservation reservation;
        readonly string playerId, userId;
        readonly SemaphoreSlim serial = new SemaphoreSlim(1, 1);
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Dictionary<int, List<ReceivedCommand>> received = new Dictionary<int, List<ReceivedCommand>>();
        readonly Dictionary<int, OnlineAuthorityJournalReceipt> sealedRounds = new Dictionary<int, OnlineAuthorityJournalReceipt>();
        readonly HashSet<int> recoveredRounds = new HashSet<int>();
        readonly HashSet<int> confirmedIntroductions = new HashSet<int>();
        public bool RoundIntroductionConfirmed(int round) => confirmedIntroductions.Contains(round);
        IOnlineAuthoritySocket socket;
        Pending pending;
        long sequence = 1, generation, sampledServerTime;
        double sampledLocalMs, lastPingMs, lastStatusMs;
        bool disposed, suspended, hasClock;
        public OnlineAuthorityState Last { get; private set; }
        public bool HasPending => pending != null;
        // A final, settled status obtained over authenticated HTTPS may have no
        // socket. The receipt is immutable. Suspend must still force a new status.
        internal bool HasSettledPlayback
        {
            get
            {
                Guard();
                return !suspended && hasClock && !HasPending && Last?.Phase == "finished" &&
                    !Last.SettlementPending && !Last.ArchivedReceipt && Last.Result != null && Last.ResultVisibleAt.HasValue;
            }
        }
        public bool Connected => !suspended && socket != null && socket.Connected;
        public long EstimatedServerNow => hasClock ? sampledServerTime + (long)Math.Max(0, clock.Elapsed.TotalMilliseconds - sampledLocalMs) : 0;
        // Server only emits the archived variant after removing the live match (currently one hour after finish).
        public bool CanPresentResult => Last != null && (Last.ArchivedReceipt || hasClock && Last.CanPresentResult(EstimatedServerNow));
        public bool PreparationOpen => hasClock && Last != null && Last.PreparationOpen(EstimatedServerNow);
        sealed class ReceivedCommand { internal string Json; internal long Sequence; internal int Tick; }
        sealed class Pending { internal string Action, Json, CommandJson; internal long Sequence; internal int Round; }

        public OnlineAuthorityClient(OnlineMatchReservation value, IOnlineMatchResolverIdentity identity, IOnlineAuthorityTransport transport = null)
        {
            if (value == null || !Uri.TryCreate(value.Endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || uri.AbsolutePath != "/" ||
                !OnlineAuthorityProtocol.Hash(value.MatchId, 32) || !OnlineAuthorityProtocol.Id(value.Epoch) || !OnlineAuthorityProtocol.Id(value.Protocol) ||
                !OnlineAuthorityProtocol.Hash(value.Content) || !OnlineAuthorityProtocol.Id(value.Rules)) throw new ArgumentException("explicit-authority-reservation-required");
            this.identity = identity ?? throw new ArgumentNullException(nameof(identity)); playerId = identity.PlayerId;
            if (!OnlineAuthorityProtocol.Id(playerId)) throw new ArgumentException("frozen-ugs-identity-required");
            userId = "ugs:" + playerId;
            reservation = new OnlineMatchReservation { Endpoint = uri.GetLeftPart(UriPartial.Authority), MatchId = value.MatchId, Epoch = value.Epoch, Protocol = value.Protocol, Content = value.Content, Rules = value.Rules };
            this.transport = transport ?? new OnlineAuthorityTransport();
        }
        public async Task<OnlineAuthorityState> RefreshAsync(CancellationToken cancel = default)
        {
            await serial.WaitAsync(cancel);
            try { return await RefreshCoreAsync(cancel); } finally { serial.Release(); }
        }
        public async Task<OnlineAuthorityState> ResumeAsync(CancellationToken cancel = default)
        {
            await serial.WaitAsync(cancel);
            try
            {
                var state = OnlineAuthorityProtocol.State(await SendAsync("resume", "{}", ResponseBytes, cancel, true), reservation, userId);
                if (state.NextSequence > 0) { OnlineAuthorityProtocol.Require(state.NextSequence >= sequence); sequence = state.NextSequence; }
                Last = state;
                if (state.ServerTime > 0) { sampledServerTime = state.ServerTime; sampledLocalMs = clock.Elapsed.TotalMilliseconds; hasClock = true; }
                return state;
            }
            finally { serial.Release(); }
        }
        async Task<OnlineAuthorityState> RefreshCoreAsync(CancellationToken cancel)
        {
            var node = await SendAsync("status", Context(), ResponseBytes, cancel);
            var state = OnlineAuthorityProtocol.State(node, reservation, userId);
            if (Last != null && state.NextSequence > 0) OnlineAuthorityProtocol.Require(state.NextSequence >= sequence);
            if (state.NextSequence > 0) sequence = state.NextSequence;
            Last = state;
            if (state.ServerTime > 0) { sampledServerTime = state.ServerTime; sampledLocalMs = clock.Elapsed.TotalMilliseconds; hasClock = true; }
            lastStatusMs = clock.Elapsed.TotalMilliseconds; return state;
        }
        // Open WSS before ready: the lifecycle requires two verified transport seats.
        public async Task ConnectAsync(CancellationToken cancel = default)
        {
            await serial.WaitAsync(cancel);
            try
            {
                Guard(); suspended = false; await RefreshCoreAsync(cancel);
                if (Last.Phase == "finished") return;
                var old = socket; socket = null; old?.Dispose(); long current = generation;
                using (var stop = Deadline(cancel))
                {
                    string token = await TokenAsync(stop.Token);
                    string url = "wss://" + new Uri(reservation.Endpoint).Authority + "/v2/match/socket?matchId=" + Uri.EscapeDataString(reservation.MatchId) + "&epoch=" + Uri.EscapeDataString(reservation.Epoch);
                    IOnlineAuthoritySocket opened = null;
                    try { opened = await transport.ConnectAsync(url, token, stop.Token); await ValidateCurrentAsync(current, stop.Token); OnlineAuthorityProtocol.Require(opened != null && opened.Connected); socket = opened; lastPingMs = clock.Elapsed.TotalMilliseconds; }
                    catch { opened?.Dispose(); throw; }
                }
                if (Last.Phase == "active" && Last.Round.HasValue) await RecoverDraftCoreAsync(pending != null && pending.Round > 0 ? pending.Round : Last.Round.Value, cancel);
            }
            finally { serial.Release(); }
        }
        // Presentation acknowledgement only; the server owns when both players' preparation starts.
        public async Task<OnlineAuthorityState> CompleteRoundIntroductionAsync(int round,CancellationToken cancel=default)
        {
            if(round<2||round>64)throw new ArgumentOutOfRangeException(nameof(round));
            await serial.WaitAsync(cancel);
            try
            {
                Guard();RequireNoPending();
                if(!Connected||Last==null||Last.Phase!="active"||!Last.Available||Last.Round!=round||!recoveredRounds.Contains(round))
                    throw new InvalidOperationException("authority-round-introduction-unavailable");
                if(confirmedIntroductions.Contains(round)||Last.RoundOpenedAt.HasValue)return Last;
                pending=new Pending{Action="round-ready",Round=round,Sequence=sequence,Json=WithSequence(",\"round\":"+round)};
                await SendPendingCoreAsync(cancel);return Last;
            }
            finally{serial.Release();}
        }
        public Task<OnlineAuthorityState> ReadyAsync(CancellationToken cancel = default) => PulseAsync("ready", cancel);
        public Task<OnlineAuthorityState> AcknowledgeAsync(CancellationToken cancel = default) => PulseAsync("ack", cancel);
        public Task<OnlineAuthorityState> ReconnectPresenceAsync(CancellationToken cancel = default) => PulseAsync("reconnect", cancel);
        async Task<OnlineAuthorityState> PulseAsync(string action, CancellationToken cancel)
        {
            await serial.WaitAsync(cancel);
            try
            {
                Guard(); RequireNoPending(); if (!Connected) throw new InvalidOperationException("authority-socket-required");
                string extra = action == "ready" ? ",\"protocol\":" + Q(reservation.Protocol) + ",\"content\":" + Q(reservation.Content) + ",\"rules\":" + Q(reservation.Rules) :
                    action == "ack" ? ",\"startToken\":" + Q(Last?.StartToken ?? throw new InvalidOperationException("authority-start-token-required")) : "";
                pending = new Pending { Action = action, Sequence = sequence, Json = WithSequence(extra) };
                await SendPendingCoreAsync(cancel); return Last;
            }
            finally { serial.Release(); }
        }
        public async Task<OnlineAuthorityCommandReceipt> SubmitCommandAsync(int round, PreparationCommand command, CancellationToken cancel = default)
        {
            // Freeze mutable UI data before the first await. Semantic legality belongs to shared C# authority.
            string json = OnlineAuthorityProtocol.Command(command);
            await serial.WaitAsync(cancel);
            try
            {
                Guard(); RequireNoPending(); RequireRound(round);
                if (sealedRounds.ContainsKey(round)) throw new InvalidOperationException("authority-journal-already-sealed");
                var list = Received(round); if (list.Count >= 256) throw new InvalidOperationException("authority-command-capacity");
                pending = new Pending { Action = "command", Round = round, Sequence = sequence, CommandJson = json, Json = WithSequence(",\"round\":" + round + ",\"command\":" + json) };
                return (OnlineAuthorityCommandReceipt)await SendPendingCoreAsync(cancel);
            }
            finally { serial.Release(); }
        }
        public async Task<OnlineAuthorityJournalReceipt> SealJournalAsync(int round, CancellationToken cancel = default)
        {
            await serial.WaitAsync(cancel);
            try
            {
                Guard(); RequireNoPending(); RequireRound(round);
                if (sealedRounds.TryGetValue(round, out var known)) return new OnlineAuthorityJournalReceipt { Round = known.Round, InputId = known.InputId };
                // Only acknowledged requests enter the journal, in reception order. Never copy the UI's speculative log.
                string commands = "[" + string.Join(",", Received(round).Select(c => c.Json)) + "]";
                var p = new Pending { Action = "journal", Round = round, Sequence = sequence, Json = WithSequence(",\"round\":" + round + ",\"commands\":" + commands) };
                if (Encoding.UTF8.GetByteCount(p.Json) > JournalBytes) throw new InvalidOperationException("authority-journal-capacity");
                pending = p; return (OnlineAuthorityJournalReceipt)await SendPendingCoreAsync(cancel);
            }
            finally { serial.Release(); }
        }
        public async Task WithdrawJournalAsync(int round, CancellationToken cancel = default)
        {
            await serial.WaitAsync(cancel);
            try
            {
                Guard(); RequireNoPending(); RequireRound(round);
                if(!sealedRounds.ContainsKey(round))throw new InvalidOperationException("authority-journal-not-sealed");
                pending=new Pending{Action="journal-withdraw",Round=round,Sequence=sequence,Json=WithSequence(",\"round\":"+round)};
                await SendPendingCoreAsync(cancel);
            }
            finally{serial.Release();}
        }
        // Same action, body, sequence and round. Unknown delivery never becomes a new proposal.
        public async Task<object> RetryPendingAsync(CancellationToken cancel = default)
        {
            await serial.WaitAsync(cancel);
            try { Guard(); if (pending == null) throw new InvalidOperationException("authority-no-pending-request"); return await SendPendingCoreAsync(cancel); }
            finally { serial.Release(); }
        }
        async Task<object> SendPendingCoreAsync(CancellationToken cancel)
        {
            Pending p = pending; OnlineAuthorityJson n;
            try { n = await SendAsync(p.Action, p.Json, ResponseBytes, cancel); }
            catch (OnlineAuthorityFault fault)
            {
                if (fault.Code == "stale_sequence" && p.Action != "command" && p.Action != "journal" && p.Action != "round-ready" && p.Action != "journal-withdraw")
                {
                    await RefreshCoreAsync(cancel);
                    if (sequence == p.Sequence + 1) { pending = null; return Last; }
                }
                // These are rejected before server mutation. Other failures retain delivery uncertainty.
                if (fault.Status == 400 || fault.Status == 413 || fault.Status == 422 || new[] { "preparation_not_open", "preparation_commands_closed", "journal_already_sealed", "stale_round", "preparation_committed", "journal_not_sealed" }.Contains(fault.Code)) pending = null;
                throw;
            }
            object answer;
            if (p.Action == "command")
            {
                n.Keys("accepted,seq,tick"); OnlineAuthorityProtocol.Require(n.Get("accepted").Boolean() && n.Get("seq").Integer() == p.Sequence);
                int tick = (int)n.Get("tick").Integer(0, 3999); var list = Received(p.Round);
                OnlineAuthorityProtocol.Require(list.Count == 0 || tick >= list[list.Count - 1].Tick);
                list.Add(new ReceivedCommand { Json = p.CommandJson, Sequence = p.Sequence, Tick = tick });
                answer = new OnlineAuthorityCommandReceipt { Sequence = p.Sequence, Tick = tick, RawIndex = list.Count - 1 };
            }
            else if(p.Action=="journal-withdraw")
            {
                n.Keys("accepted,round,seq");
                OnlineAuthorityProtocol.Require(n.Get("accepted").Boolean()&&n.Get("round").Integer()==p.Round&&n.Get("seq").Integer()==p.Sequence);
                sealedRounds.Remove(p.Round);answer=null;
            }
            else if (p.Action == "journal")
            {
                n.Keys("accepted,round,inputId"); string id = n.Get("inputId").String();
                OnlineAuthorityProtocol.Require(n.Get("accepted").Boolean() && n.Get("round").Integer() == p.Round && OnlineAuthorityProtocol.Hash(id));
                answer = new OnlineAuthorityJournalReceipt { Round = p.Round, InputId = id }; sealedRounds[p.Round] = (OnlineAuthorityJournalReceipt)answer;
            }
            else
            {
                var state = OnlineAuthorityProtocol.State(n, reservation, userId);
                OnlineAuthorityProtocol.Require((p.Action=="round-ready" ? state.NextSequence>=p.Sequence+1 : state.NextSequence==p.Sequence+1) || state.Phase=="finished");
                if(p.Action=="round-ready")
                {
                    OnlineAuthorityProtocol.Require(state.Round==p.Round||state.Phase=="finished");
                    confirmedIntroductions.Add(p.Round);
                }
                Last = state; answer = state;
                if (state.ServerTime > 0) { sampledServerTime = state.ServerTime; sampledLocalMs = clock.Elapsed.TotalMilliseconds; hasClock = true; }
            }
            sequence = Math.Max(sequence, p.Sequence + 1); pending = null; return answer;
        }
        public async Task<OnlineAuthorityBootstrap> ReadBootstrapAsync(CancellationToken cancel = default)
        {
            await serial.WaitAsync(cancel);
            try { return OnlineAuthorityProtocol.Bootstrap(await SendAsync("bootstrap",Context(),RoundResponseBytes,cancel,true),reservation,userId); }
            finally { serial.Release(); }
        }
        public async Task<OnlineAuthorityRound> ReadRoundAsync(int round, CancellationToken cancel = default)
        {
            if (round < 1 || round > 64) throw new ArgumentOutOfRangeException(nameof(round));
            await serial.WaitAsync(cancel);
            try { var n = await SendAsync("round", Context(",\"round\":" + round), RoundResponseBytes, cancel, true); return OnlineAuthorityProtocol.Round(n, reservation, userId, round); }
            finally { serial.Release(); }
        }
        public async Task<OnlineAuthorityDraft> RecoverDraftAsync(int round, CancellationToken cancel = default)
        {
            if (round < 1 || round > 64) throw new ArgumentOutOfRangeException(nameof(round));
            await serial.WaitAsync(cancel);
            try { return await RecoverDraftCoreAsync(round, cancel); } finally { serial.Release(); }
        }
        async Task<OnlineAuthorityDraft> RecoverDraftCoreAsync(int round, CancellationToken cancel)
        {
            var d = OnlineAuthorityProtocol.Draft(await SendAsync("draft", Context(",\"round\":" + round), 34816, cancel, true), reservation, round);
            OnlineAuthorityProtocol.Require(Last == null || Last.ArchivedReceipt || d.Side == Last.LocalSeat);
            OnlineAuthorityProtocol.Require(d.LastSequence + 1 >= sequence);
            Pending p = pending;
            if (p != null)
            {
                OnlineAuthorityProtocol.Require(p.Round == 0 || p.Round == round);
                if (p.Action == "command")
                {
                    int index = Array.IndexOf(d.Sequences, p.Sequence);
                    if (index >= 0)
                    {
                        // Both originated in the same frozen request; property order is retained by server JSON.
                        OnlineAuthorityProtocol.Require(d.CommandJson[index] == p.CommandJson);
                        d.RecoveredCommand = new OnlineAuthorityCommandReceipt { RawIndex = index, Sequence = p.Sequence, Tick = d.CommandTicks[index] }; pending = null;
                    }
                    else OnlineAuthorityProtocol.Require(!d.Sealed && d.LastSequence + 1 == p.Sequence);
                }
                else if (p.Action == "journal" && d.Sealed)
                {
                    OnlineAuthorityProtocol.Require(d.JournalSequence == p.Sequence);
                    d.RecoveredJournal = new OnlineAuthorityJournalReceipt { Round = round, InputId = d.InputId }; pending = null;
                }
                else if(p.Action=="round-ready"||p.Action=="journal-withdraw")
                {
                    // A sequence alone cannot prove which action was accepted.
                    // Keep the exact acknowledgement pending for its idempotent replay.
                    OnlineAuthorityProtocol.Require(d.LastSequence>=p.Sequence-1);
                }
                else if (p.Round == 0 && d.LastSequence == p.Sequence) pending = null;
                else OnlineAuthorityProtocol.Require(d.LastSequence + 1 == p.Sequence);
            }
            var list = new List<ReceivedCommand>();
            for (int i = 0; i < d.Commands.Length; i++) list.Add(new ReceivedCommand { Json = d.CommandJson[i], Sequence = d.Sequences[i], Tick = d.CommandTicks[i] });
            received[round] = list; recoveredRounds.Add(round); sequence = d.LastSequence + 1;
            if (d.Sealed) sealedRounds[round] = new OnlineAuthorityJournalReceipt { Round = round, InputId = d.InputId };
            else sealedRounds.Remove(round);
            return d;
        }
        // Call from an awaited lifecycle loop, no fire-and-forget worker. No HTTP heartbeat polling.
        // Waiting-for-start/result UI may explicitly RefreshAsync more often under its own bounded deadline.
        public async Task PumpAsync(CancellationToken cancel = default)
        {
            await serial.WaitAsync(cancel);
            try
            {
                Guard(); if (suspended || !Connected) return;
                if (clock.Elapsed.TotalMilliseconds - lastPingMs >= 25000)
                {
                    long current = generation;
                    using (var stop = Deadline(cancel))
                    {
                        await TokenAsync(stop.Token);
                        try { await socket.PingAsync(stop.Token); await ValidateCurrentAsync(current, stop.Token); lastPingMs = clock.Elapsed.TotalMilliseconds; }
                        catch { RetireSocket(); throw; }
                    }
                }
                if (clock.Elapsed.TotalMilliseconds - lastStatusMs >= 20000) await RefreshCoreAsync(cancel);
            }
            finally { serial.Release(); }
        }
        public void Suspend() { if (disposed) return; generation++; suspended = true; RetireSocket(); hasClock = false; recoveredRounds.Clear(); }
        public void Dispose() { if (disposed) return; disposed = true; generation++; lifetime.Cancel(); RetireSocket(); hasClock = false; }
        void RetireSocket() { var old = socket; socket = null; old?.Dispose(); }
        void Guard() { if (disposed) throw new ObjectDisposedException(nameof(OnlineAuthorityClient)); if (identity.PlayerId != playerId) throw new InvalidOperationException("authority-identity-changed"); }
        // No requests or sequence changes between local replay batches. Suspend
        // retires the authenticated snapshot even if Android resumes in one frame.
        internal void VerifyPlaybackSession(OnlineAuthorityState snapshot)
        {
            Guard();
            if (suspended || snapshot == null || !ReferenceEquals(snapshot, Last))
                throw new OperationCanceledException("authority-session-retired");
        }
        void RequireNoPending() { if (pending != null) throw new InvalidOperationException("authority-pending-delivery-retry-required"); }
        void RequireRound(int round) { if (round < 1 || round > 64 || Last == null || Last.Phase != "active" || Last.Round != round || !PreparationOpen || suspended) throw new InvalidOperationException("authority-preparation-not-open"); if (!recoveredRounds.Contains(round)) throw new InvalidOperationException("authority-draft-recovery-required"); }
        List<ReceivedCommand> Received(int round) { if (!received.TryGetValue(round, out var list)) received.Add(round, list = new List<ReceivedCommand>()); return list; }
        static string Q(string text) => OnlineAuthorityJson.Quote(text);
        string Context(string extra = "") => "{\"matchId\":" + Q(reservation.MatchId) + ",\"epoch\":" + Q(reservation.Epoch) + extra + "}";
        string WithSequence(string extra) => Context(",\"seq\":" + sequence + extra);
        CancellationTokenSource Deadline(CancellationToken cancel) { var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel, lifetime.Token); stop.CancelAfter(8000); return stop; }
        async Task<string> TokenAsync(CancellationToken cancel)
        {
            Guard(); string token = await identity.AccessTokenAsync(cancel); cancel.ThrowIfCancellationRequested(); Guard();
            if (string.IsNullOrEmpty(token) || token.Length > 8192 || token.Any(c => c <= 32 || c >= 127)) throw new InvalidOperationException("authority-authentication-required"); return token;
        }
        async Task ValidateCurrentAsync(long expected, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested(); Guard(); if (generation != expected) throw new OperationCanceledException("authority-session-retired");
            await TokenAsync(cancel); if (generation != expected) throw new OperationCanceledException("authority-session-retired");
        }
        async Task<OnlineAuthorityJson> SendAsync(string action, string body, int limit, CancellationToken cancel, bool httpOnly = false)
        {
            Guard(); long current = generation;
            int maxBody = action == "journal" ? JournalBytes : 4096;
            if (Encoding.UTF8.GetByteCount(body) > maxBody) throw new InvalidOperationException("authority-request-too-large");
            using (var stop = Deadline(cancel))
            {
                string token = await TokenAsync(stop.Token); OnlineAuthorityJson node;
                if (!httpOnly && Connected)
                {
                    string raw;
                    try { raw = await socket.ExchangeAsync("{\"action\":" + Q(action) + ",\"body\":" + body + "}", limit + 256, stop.Token); }
                    catch { RetireSocket(); throw; }
                    await ValidateCurrentAsync(current, stop.Token);
                    var frame = OnlineAuthorityJson.Parse(raw, limit + 256);
                    bool ok = frame.Get("ok").Boolean(); frame.Keys(ok ? "ok,result" : "ok,error,status");
                    if (!ok) throw new OnlineAuthorityFault((int)frame.Get("status").Integer(400, 599), frame.Get("error").String());
                    node = frame.Get("result"); OnlineAuthorityProtocol.Require(node.RawByteCount <= limit);
                }
                else
                {
                    // When transport is lost the controller reconnects WSS. HTTPS is used for bounded reads/retries, never a heartbeat loop.
                    var reply = await transport.PostAsync(reservation.Endpoint + "/v2/match/" + action, token, body, limit, stop.Token);
                    await ValidateCurrentAsync(current, stop.Token);
                    OnlineAuthorityProtocol.Require(reply != null && reply.ContentType != null && reply.ContentType.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase));
                    node = OnlineAuthorityJson.Parse(reply.Body, limit);
                    if (reply.Status != 200)
                    { node.Keys("error"); throw new OnlineAuthorityFault(reply.Status, node.Get("error").String()); }
                }
                return node;
            }
        }
    }
}
