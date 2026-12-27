using System;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    public sealed class OnlineCanonicalQueueFault : InvalidOperationException
    {
        public string Code { get; }
        public int Status { get; }
        internal OnlineCanonicalQueueFault(string code, int status = 0) : base(code) { Code = code; Status = status; }
    }

    // Immutable projection. A fresh legacy adapter is returned on each access so callers cannot mutate Last.
    public sealed class OnlineCanonicalQueueState
    {
        public string State { get; }
        public string ActivationId { get; }
        public long NextSequence { get; }
        public string TicketId { get; }
        public long Expires { get; }
        public string MatchId { get; }
        public string Epoch { get; }
        readonly Func<OnlineMatchReservation> reservation;
        public OnlineMatchReservation Reservation => reservation?.Invoke();
        internal OnlineCanonicalQueueState(string state, string activation = null, long sequence = 0, string ticket = null,
            long expires = 0, string match = null, string epoch = null, Func<OnlineMatchReservation> reservation = null)
        { State = state; ActivationId = activation; NextSequence = sequence; TicketId = ticket; Expires = expires; MatchId = match; Epoch = epoch; this.reservation = reservation; }
    }

    // One frozen account, origin and version tuple. Caller selects the canonical loadout before NEW admission.
    // Existing reservations are recovered first and never require a fresh selection, Relay, or client totals.
    public sealed class OnlineCanonicalQueueClient : IDisposable
    {
        public const int MaxRequestBytes = 4096, MaxResponseBytes = 8192;
        public const string Contract = "rooms-retention-2";
        readonly string endpoint, playerId, protocol, content, rules;
        readonly IOnlineMatchResolverIdentity identity;
        readonly IOnlineAuthorityTransport transport;
        readonly SemaphoreSlim serial = new SemaphoreSlim(1, 1);
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        bool disposed;
        int cancelGeneration, cancellationPending;
        Pending pending;
        sealed class Pending
        {
            internal readonly string Action, Body, Activation;
            internal readonly long Sequence;
            internal Pending(string action, string body, string activation = null, long sequence = 0)
            { Action = action; Body = body; Activation = activation; Sequence = sequence; }
        }
        public OnlineCanonicalQueueState Last { get; private set; }
        public string UserId => "ugs:" + playerId;
        public bool HasPendingRequest => pending != null;
        internal bool CombinedAdmission { get; set; }
        internal string ProfileAvatar { get; set; }
        // Parsed under the same serial lock as the body. Copy into the immutable
        // reservation closure only after validating that particular reserved response.
        string responseAvatar,responseName;

        public OnlineCanonicalQueueClient(string origin, IOnlineMatchResolverIdentity identity, string protocol, string content, string rules,
            IOnlineAuthorityTransport transport = null)
        {
            if (origin == null || origin.Any(c => c <= 32 || c >= 127) || !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
                uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) || uri.AbsolutePath != "/")
                throw new ArgumentException("secure-queue-origin-required", nameof(origin));
            this.identity = identity ?? throw new ArgumentNullException(nameof(identity)); playerId = identity.PlayerId;
            if (!Id(playerId, 96) || protocol == null || !protocol.StartsWith("mp-", StringComparison.Ordinal) || !Id(protocol.Substring(3), 90) ||
                content == null || content.Length != 64 || content.Any(c => !(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) || !Id(rules, 96))
                throw new ArgumentException("queue-identity-and-versions-required");
            endpoint = uri.GetLeftPart(UriPartial.Authority); this.protocol = protocol; this.content = content; this.rules = rules;
            this.transport = transport ?? new OnlineAuthorityTransport();
        }

        // Short-lived within a single serialized duel entry. Only the server can
        // issue or accept this nonce. A retry or cancellation starts fresh.
        internal sealed class EntryAttempt
        {
            internal string Nonce;
            internal int Generation;
            internal readonly System.Diagnostics.Stopwatch Age=System.Diagnostics.Stopwatch.StartNew();
        }
        internal Task<OnlineCanonicalQueueState> RecoverForEntryAsync(EntryAttempt entry, CancellationToken cancel)
            => RunAsync("recover", 0, Volatile.Read(ref cancelGeneration), cancel, entry);

        // latencyMs must be an actual measured sample supplied by the root; it is neither clamped nor defaulted.
        public Task<OnlineCanonicalQueueState> BeginOrRecoverAsync(double latencyMs, CancellationToken cancel = default)
            => AdmitAsync(null,latencyMs,cancel);
        internal Task<OnlineCanonicalQueueState> AdmitAsync(EntryAttempt entry, double latencyMs, CancellationToken cancel)
        {
            if (double.IsNaN(latencyMs) || double.IsInfinity(latencyMs) || latencyMs < 0) throw new ArgumentException("measured-queue-latency-required");
            return RunAsync("begin", latencyMs, Volatile.Read(ref cancelGeneration), cancel, entry);
        }
        // Recover does not activate a new session or enqueue an idle one.
        public Task<OnlineCanonicalQueueState> RecoverAsync(CancellationToken cancel = default) => RunAsync("recover", 0, Volatile.Read(ref cancelGeneration), cancel);
        public Task<OnlineCanonicalQueueState> PollAsync(CancellationToken cancel = default) => RunAsync("poll", 0, Volatile.Read(ref cancelGeneration), cancel);
        public Task<OnlineCanonicalQueueState> HeartbeatAsync(CancellationToken cancel = default) => RunAsync("heartbeat", 0, Volatile.Read(ref cancelGeneration), cancel);
        public async Task<OnlineCanonicalQueueState> CancelAsync(CancellationToken cancel = default)
        {
            Interlocked.Increment(ref cancellationPending); Interlocked.Increment(ref cancelGeneration);
            try { return await RunAsync("cancel", 0, Volatile.Read(ref cancelGeneration), cancel); }
            finally { Interlocked.Decrement(ref cancellationPending); }
        }
        bool CancelRequested(int generation) => generation != Volatile.Read(ref cancelGeneration) || Volatile.Read(ref cancellationPending) > 0;
        async Task<OnlineCanonicalQueueState> RunAsync(string operation, double latency, int generation, CancellationToken cancel, EntryAttempt entry = null)
        {
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel, lifetime.Token))
            {
                await serial.WaitAsync(stop.Token);
                try
                {
                    Guard();
                    if (operation == "cancel" || CancelRequested(generation)) return await CancelLockedAsync(stop.Token);
                    if (Last?.State == "reserved") return Last;
                    // Never substitute a new request ID or body for an ambiguous mutation.
                    if (pending != null)
                    {
                        try { await CompletePendingAsync(stop.Token); }
                        catch (OnlineCanonicalQueueFault e) when (Recoverable(e)) { pending = null; }
                    }
                    if (CancelRequested(generation)) return await CancelLockedAsync(stop.Token);
                    if (Last?.State == "reserved") return Last;
                    string challenge;
                    if (operation != "begin" && Last?.ActivationId != null)
                    {
                        try { Adopt(ParseState(await SendAsync("status", "{\"activationId\":" + Q(Last.ActivationId) + "}", stop.Token))); challenge = null; }
                        catch (OnlineCanonicalQueueFault e) when (Recoverable(e)) { challenge = await ChallengeAsync(stop.Token); }
                        catch (OnlineCanonicalQueueFault) { throw; }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception) { throw Fault("invalid-queue-response"); }
                    }
                    else if (operation == "begin" && entry?.Nonce != null && generation == entry.Generation &&
                        entry.Age.ElapsedMilliseconds < 5000 && Last?.State == "left" && Last.ActivationId == null)
                    {
                        challenge = entry.Nonce;
                        entry.Nonce = null;
                    }
                    else challenge = await ChallengeAsync(stop.Token);
                    if (CancelRequested(generation)) return await CancelLockedAsync(stop.Token);
                    if (Last?.State == "reserved") return Last;
                    if (operation != "begin")
                    {
                        if (challenge != null)
                        {
                            if (entry != null && operation == "recover")
                            {
                                entry.Nonce = challenge;
                                entry.Generation = generation;
                            }
                            return SetAbsent();
                        }
                        if (operation == "heartbeat")
                        {
                            pending = Mutation("heartbeat"); await CompletePendingAsync(stop.Token);
                            if (CancelRequested(generation)) return await CancelLockedAsync(stop.Token);
                        }
                        return Last;
                    }
                    if (challenge != null)
                    {
                        if (CombinedAdmission)
                        {
                            pending = new Pending("enter", "{\"requestId\":" + Q(NewId()) + ",\"nonce\":" + Q(challenge) +
                                ",\"mode\":\"ranked\",\"protocol\":" + Q(protocol) + ",\"content\":" + Q(content) +
                                ",\"rules\":" + Q(rules) + ",\"region\":\"beta-fixed\",\"latencyMs\":" + latency.ToString("R", CultureInfo.InvariantCulture) + "}");
                            await CompletePendingAsync(stop.Token);
                            return CancelRequested(generation) ? await CancelLockedAsync(stop.Token) : Last;
                        }
                        pending = new Pending("activate", "{\"requestId\":" + Q(NewId()) + ",\"nonce\":" + Q(challenge) + "}");
                        await CompletePendingAsync(stop.Token);
                        if (CancelRequested(generation)) return await CancelLockedAsync(stop.Token);
                    }
                    if (Last.State == "reserved" || Last.State == "waiting") return Last;
                    if (Last.State != "idle") throw Fault("queue-session-not-admissible");
                    var pulse = Mutation("queue");
                    pending = new Pending("queue", pulse.Body.Substring(0, pulse.Body.Length - 1) + ",\"mode\":\"ranked\",\"protocol\":" + Q(protocol) +
                        ",\"content\":" + Q(content) + ",\"rules\":" + Q(rules) + ",\"region\":\"beta-fixed\",\"latencyMs\":" + latency.ToString("R", CultureInfo.InvariantCulture) + "}", pulse.Activation, pulse.Sequence);
                    await CompletePendingAsync(stop.Token);
                    if (CancelRequested(generation)) return await CancelLockedAsync(stop.Token);
                    return Last;
                }
                finally { serial.Release(); }
            }
        }

        async Task<OnlineCanonicalQueueState> CancelLockedAsync(CancellationToken cancel)
        {
            if (Last?.State == "reserved") return Last;
            // A read cannot prove an earlier request is no longer in flight (e.g. delayed authentication).
            // Complete the SAME mutation first; server idempotency fences a late original after leave.
            if (pending != null)
            {
                try
                {
                    var resolved = await CompletePendingAsync(cancel);
                    if (resolved.State == "reserved" || resolved.State == "left") return resolved;
                }
                catch (OnlineCanonicalQueueFault e) when (Recoverable(e)) { pending = null; }
                catch (OnlineCanonicalQueueFault e) when (e.Status == 503 && pending != null &&
                    (pending.Action == "activate" || pending.Action == "enter" || pending.Activation != null && pending.Action != "retire"))
                {
                    // Fence the exact generation/nonce on the server. An original
                    // request may still be delayed in authentication; 503 is not leave.
                    var original = pending;
                    string body;
                    if (original.Action == "activate" || original.Action == "enter")
                    {
                        var activation = OnlineAuthorityJson.Parse(original.Body, MaxRequestBytes);
                        body = "{\"activationRequestId\":" + Q(activation.Get("requestId").String()) + ",\"nonce\":" + Q(activation.Get("nonce").String()) + "}";
                    }
                    else body = "{\"activationId\":" + Q(original.Activation) + "}";
                    pending = new Pending("retire", body);
                    return await CompletePendingAsync(cancel);
                }
            }
            // Challenge observes ownership atomically on the server, including a match won by a queue/cancel race.
            string nonce;
            try { nonce = await ChallengeAsync(cancel, true); }
            catch (OnlineCanonicalQueueFault e) when (e.Status == 503 && Last?.ActivationId != null)
            {
                // A health/admission check may fail while retirement itself is
                // available. The exact generation still belongs to this account.
                pending = new Pending("retire", "{\"activationId\":" + Q(Last.ActivationId) + "}");
                return await CompletePendingAsync(cancel);
            }
            if (Last?.State == "reserved") { pending = null; return Last; }
            pending = null;
            if (nonce != null) return SetAbsent();
            pending = Mutation("leave"); return await CompletePendingAsync(cancel);
        }

        Pending Mutation(string action)
        {
            if (Last == null || Last.ActivationId == null || Last.NextSequence < 1) throw Fault("queue-session-required");
            return new Pending(action, "{\"activationId\":" + Q(Last.ActivationId) + ",\"requestId\":" + Q(NewId()) + ",\"seq\":" + Last.NextSequence.ToString(CultureInfo.InvariantCulture) + "}", Last.ActivationId, Last.NextSequence);
        }
        async Task<OnlineCanonicalQueueState> CompletePendingAsync(CancellationToken cancel)
        {
            var request = pending ?? throw Fault("queue-pending-required");
            OnlineAuthorityJson wire;
            try { wire = await SendAsync(request.Action, request.Body, cancel); }
            catch (OnlineCanonicalQueueFault error) when (error.Status == 422 &&
                (error.Code == "invalid_latency" || error.Code == "unsupported_protocol" || error.Code == "unsupported_content" || error.Code == "unsupported_rules"))
            {
                // These rejections depend only on the immutable body/configuration, so a late identical
                // original cannot later become a valid admission. Keep Last; permit a confirmed leave.
                pending = null; throw;
            }
            OnlineCanonicalQueueState value;
            try
            {
                value = ParseState(wire);
                if (value.State == "left")
                { if (request.Action != "leave" && request.Action != "retire") throw OnlineAuthorityJson.Invalid(); }
                else if (value.State != "reserved")
                {
                    if (request.Action == "leave" || request.Activation != null && (value.ActivationId != request.Activation || value.NextSequence != request.Sequence + 1))
                        throw OnlineAuthorityJson.Invalid();
                    if (request.Action == "queue" && value.State != "waiting") throw OnlineAuthorityJson.Invalid();
                    if (request.Action == "enter" && (value.State != "waiting" || value.NextSequence != 2)) throw OnlineAuthorityJson.Invalid();
                }
                Adopt(value, request.Action == "retire"); pending = null; return Last;
            }
            catch (OnlineCanonicalQueueFault) { throw; }
            catch (Exception) { throw Fault("invalid-queue-response"); }
        }
        // Returns a nonce only if no live session exists. A nonce is not exposed or kept as authority by the UI.
        async Task<string> ChallengeAsync(CancellationToken cancel, bool reconcilingCancellation = false)
        {
            var wire = await SendAsync("challenge", "{}", cancel);
            try
            {
                if (wire.Has("state")) { var reserved = ParseState(wire); if (reserved.State != "reserved") throw OnlineAuthorityJson.Invalid(); Adopt(reserved); return null; }
                if (wire.Has("session"))
                {
                    wire.Keys("contract,session"); if (wire.Get("contract").String() != Contract) throw OnlineAuthorityJson.Invalid();
                    var value = ParseState(wire.Get("session"));
                    if (value.State == "reserved" || value.State == "left") throw OnlineAuthorityJson.Invalid();
                    // A cancellation may observe the server applying an ambiguous mutation. This is a read of
                    // canonical nextSequence, never an invented acknowledgement or a locally advanced counter.
                    if (pending != null && reconcilingCancellation && pending.Activation != null &&
                        value.ActivationId == pending.Activation && value.NextSequence != pending.Sequence && value.NextSequence != pending.Sequence + 1)
                        throw OnlineAuthorityJson.Invalid();
                    Adopt(value, true); return null;
                }
                wire.Keys("contract,nonce,expiresAt");
                if (wire.Get("contract").String() != Contract || !Id(wire.Get("nonce").String(), 128) || wire.Get("expiresAt").Integer(1) < 1)
                    throw OnlineAuthorityJson.Invalid();
                SetAbsent(); return wire.Get("nonce").String();
            }
            catch (OnlineCanonicalQueueFault) { throw; }
            catch (Exception) { throw Fault("invalid-queue-response"); }
        }
        OnlineCanonicalQueueState ParseState(OnlineAuthorityJson wire)
        {
            string state = wire.Get("state").String();
            if (state == "reserved")
            {
                wire.Keys("state,matchId,epoch"); string match = wire.Get("matchId").String(), epoch = wire.Get("epoch").String();
                if (match.Length != 32 || match.Any(c => !(c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) || !Id(epoch, 96)) throw OnlineAuthorityJson.Invalid();
                string rival=responseAvatar,rivalName=responseName;
                return new OnlineCanonicalQueueState(state, match: match, epoch: epoch, reservation: () => new OnlineMatchReservation
                { Endpoint = endpoint, MatchId = match, Epoch = epoch, Protocol = protocol, Content = content, Rules = rules, AccessToken = TokenAsync, RivalProfileAvatar=rival, RivalName=rivalName });
            }
            if (state == "left") { wire.Keys("state"); return new OnlineCanonicalQueueState(state); }
            wire.Keys("activationId,nextSequence,state,ticketId,expires,room");
            string activation = wire.Get("activationId").String(), ticket = wire.Get("ticketId").NullableString();
            long sequence = wire.Get("nextSequence").Integer(1), expires = wire.Get("expires").Integer(1);
            if (!Id(activation, 128) || ticket != null && !Id(ticket, 128) || state != "idle" && state != "waiting" ||
                state == "idle" && ticket != null || state == "waiting" && ticket == null || wire.Get("room").Kind != 'n') throw OnlineAuthorityJson.Invalid();
            // The persistent bridge atomically turns preparing rooms into reserved; an unbridged room is not a match.
            return new OnlineCanonicalQueueState(state, activation, sequence, ticket, expires);
        }
        void Adopt(OnlineCanonicalQueueState value, bool recovery = false)
        {
            Guard();
            if (Last?.State == "reserved" && (value.State != "reserved" || value.MatchId != Last.MatchId || value.Epoch != Last.Epoch)) throw Fault("queue-reservation-conflict");
            if (Last?.ActivationId != null && value.ActivationId != null)
            {
                if (Last.ActivationId == value.ActivationId && value.NextSequence < Last.NextSequence) throw Fault("queue-sequence-regression");
                if (Last.ActivationId == value.ActivationId && value.NextSequence == Last.NextSequence && (value.State != Last.State || value.TicketId != Last.TicketId)) throw Fault("queue-sequence-conflict");
                if (Last.ActivationId != value.ActivationId && !recovery) throw Fault("queue-activation-conflict");
            }
            Last = value;
        }
        OnlineCanonicalQueueState SetAbsent() { Guard(); Last = new OnlineCanonicalQueueState("left"); return Last; }
        async Task<OnlineAuthorityJson> SendAsync(string action, string body, CancellationToken cancel)
        {
            Guard(); if (Encoding.UTF8.GetByteCount(body) > MaxRequestBytes) throw Fault("queue-request-too-large");
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel, lifetime.Token))
            {
                stop.CancelAfter(8000); string token = await TokenAsync(stop.Token); OnlineAuthorityResponse response;
                try
                {
                    string url=endpoint+"/v2/match/queue/"+action;
                    response=transport is IOnlineProfileQueueTransport queue
                        ? await queue.QueueAsync(url,token,body,MaxResponseBytes,LobbyAvatarSelection.PublicIcon(ProfileAvatar),stop.Token)
                        : await transport.PostAsync(url,token,body,MaxResponseBytes,stop.Token);
                }
                catch (OperationCanceledException) { throw new OperationCanceledException("queue-request-canceled", stop.Token); }
                catch (Exception) { throw Fault("queue-transport-unavailable"); }
                stop.Token.ThrowIfCancellationRequested(); await TokenAsync(stop.Token);
                if (response == null || response.ContentType == null || !response.ContentType.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
                    response.Body == null || Encoding.UTF8.GetByteCount(response.Body) > MaxResponseBytes) throw Fault("invalid-queue-response");
                try
                {
                    if (response.Status != 200)
                    {
                        var error = OnlineAuthorityJson.Parse(response.Body, 1024); error.Keys("error"); string code = error.Get("error").String();
                        string[] known = { "stale_challenge", "retired_activation", "stale_activation", "session_exists", "sequence_gap", "stale_sequence", "idempotency_conflict", "invalid_latency", "canonical_migration_required", "canonical_profile_migration_required", "canonical_loadout_required", "loadout_locked", "unauthorized", "unsupported_protocol", "unsupported_content", "unsupported_rules", "capacity_reached", "daily_admission_capacity", "operation_window_full" };
                        throw new OnlineCanonicalQueueFault((known.Contains(code) || (response.Status == 403 && code == "play_games_link_required")) ? code : "queue-server-rejected", response.Status >= 400 && response.Status <= 599 ? response.Status : 0);
                    }
                    var wire=OnlineAuthorityJson.Parse(response.Body,MaxResponseBytes);
                    responseAvatar=LobbyAvatarSelection.PublicIcon(response.RivalProfileAvatar);
                    responseName=PlayerNameState.Clean(response.RivalName)==response.RivalName?response.RivalName:null;
                    return wire;
                }
                catch (OnlineCanonicalQueueFault) { throw; }
                catch (Exception) { throw Fault("invalid-queue-response"); }
            }
        }
        static bool Recoverable(OnlineCanonicalQueueFault error) => error.Status == 409 && (error.Code == "stale_challenge" || error.Code == "retired_activation" || error.Code == "stale_activation" || error.Code == "session_exists");
        async Task<string> TokenAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested(); Guard(); string token;
            try { token = await identity.AccessTokenAsync(cancel); }
            catch (OperationCanceledException) { throw new OperationCanceledException("queue-request-canceled", cancel); }
            catch (Exception) { throw Fault("queue-authentication-required"); }
            cancel.ThrowIfCancellationRequested(); Guard();
            if (string.IsNullOrEmpty(token) || token.Length > 8192 || token.Any(c => c <= 32 || c >= 127)) throw Fault("queue-authentication-required");
            return token;
        }
        void Guard()
        {
            if (disposed) throw new ObjectDisposedException(nameof(OnlineCanonicalQueueClient));
            if (identity.PlayerId != playerId) throw Fault("queue-identity-changed");
        }
        static OnlineCanonicalQueueFault Fault(string code) => new OnlineCanonicalQueueFault(code);
        static string NewId() => Guid.NewGuid().ToString("N");
        static string Q(string value) => OnlineAuthorityJson.Quote(value);
        static bool Id(string value, int max) => !string.IsNullOrEmpty(value) && value.Length <= max && value.All(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9' || c == '_' || c == '-');
        // Cancels only local work. The caller must use CancelAsync for a remotely confirmed leave.
        public void Dispose() { if (disposed) return; disposed = true; lifetime.Cancel(); }
    }
}
