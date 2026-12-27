using System;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace MonsterPouch.Local
{
    public interface IOnlineMatchResolverIdentity
    {
        string PlayerId { get; }
        Task<string> AccessTokenAsync(CancellationToken cancel);
    }

    // Transport seam for contract fixtures. Production uses the bounded Unity transport below.
    public interface IOnlineMatchResolveTransport
    {
        Task<OnlineMatchResolveHttpResponse> PostAsync(string endpoint, string token, string json, CancellationToken cancel);
    }
    public sealed class OnlineMatchResolveHttpResponse
    {
        public long StatusCode;
        public string ContentType, Body;
    }

    // Configuration is explicit. Construction does not change ReservationSource, room mode or rewards.
    public sealed class OnlineMatchReservationSource : IOnlineMatchReservationSource
    {
        public const int MaxResponseBytes = 8192;
        readonly string endpoint, playerId;
        readonly IOnlineMatchResolverIdentity identity;
        readonly IOnlineMatchResolveTransport transport;
        [Serializable] sealed class ResolveBody { public string relayCode, protocol, content; }
        [Serializable] sealed class ResolveReply { public string contract, matchId, epoch, protocol, content, rules, userId; }

        public OnlineMatchReservationSource(string endpoint, IOnlineMatchResolverIdentity identity,
            IOnlineMatchResolveTransport transport = null)
        {
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps ||
                string.IsNullOrEmpty(uri.Host) || !string.IsNullOrEmpty(uri.UserInfo) ||
                !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
                throw new ArgumentException("secure-match-endpoint-required", nameof(endpoint));
            this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
            playerId = identity.PlayerId;
            if (!Identifier(playerId, 128)) throw new ArgumentException("authenticated-player-required", nameof(identity));
            this.endpoint = uri.AbsoluteUri.TrimEnd('/');
            this.transport = transport ?? new UnityResolveTransport();
        }

        public async Task<OnlineMatchReservation> ResolveAsync(string relayCode, string protocol, string content, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            // Relay is only a selector for a server-owned reservation, never a membership proof.
            string code = relayCode?.Trim().ToUpperInvariant();
            if (code == null || code.Length != 6 || !AlphaNumeric(code) || !Identifier(protocol, 96) || !Identifier(content, 96))
                throw new ArgumentException("invalid-match-selector");
            string token = await CurrentTokenAsync(cancel);
            var reply = await transport.PostAsync(endpoint + "/v2/match/resolve", token,
                JsonUtility.ToJson(new ResolveBody { relayCode = code, protocol = protocol, content = content }), cancel);
            cancel.ThrowIfCancellationRequested();
            // Recheck after the HTTP await; a recovery/account switch cannot bind the old reply.
            await CurrentTokenAsync(cancel);
            if (reply == null || reply.StatusCode != 200 || reply.ContentType == null ||
                !reply.ContentType.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrEmpty(reply.Body) || Encoding.UTF8.GetByteCount(reply.Body) > MaxResponseBytes)
                throw new InvalidOperationException("match-reservation-unavailable");
            ResolveReply value;
            try { value = JsonUtility.FromJson<ResolveReply>(reply.Body); }
            catch (ArgumentException) { throw new InvalidOperationException("invalid-match-reservation"); }
            if (value == null || value.contract != OnlineMatchAdmission.Contract || !MatchId(value.matchId) ||
                !Identifier(value.epoch, 96) || value.protocol != protocol || value.content != content ||
                !Identifier(value.rules, 96) || value.userId != "ugs:" + playerId)
                throw new InvalidOperationException("invalid-match-reservation");
            return new OnlineMatchReservation {
                Endpoint = endpoint, MatchId = value.matchId, Epoch = value.epoch,
                Protocol = value.protocol, Content = value.content, Rules = value.rules,
                AccessToken = CurrentTokenAsync
            };
        }

        async Task<string> CurrentTokenAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            if (identity.PlayerId != playerId) throw new InvalidOperationException("match-identity-changed");
            string token = await identity.AccessTokenAsync(cancel);
            cancel.ThrowIfCancellationRequested();
            if (identity.PlayerId != playerId || string.IsNullOrWhiteSpace(token) || token.Length > 8192)
                throw new InvalidOperationException("match-authentication-required");
            foreach (char c in token) if (c <= 32 || c >= 127) throw new InvalidOperationException("match-authentication-required");
            return token;
        }
        static bool AlphaNumeric(string value)
        {
            foreach (char c in value) if (c < 'A' || c > 'Z') if (c < '0' || c > '9') return false;
            return true;
        }
        static bool Identifier(string value, int max)
        {
            if (string.IsNullOrEmpty(value) || value.Length > max) return false;
            foreach (char c in value)
                if (!(c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_' || c == '-')) return false;
            return true;
        }
        static bool MatchId(string value)
        {
            if (value == null || value.Length != 32) return false;
            foreach (char c in value) if (!(c >= 'a' && c <= 'f' || c >= 'A' && c <= 'F' || c >= '0' && c <= '9')) return false;
            return true;
        }

        sealed class UnityResolveTransport : IOnlineMatchResolveTransport
        {
            public async Task<OnlineMatchResolveHttpResponse> PostAsync(string endpoint, string token, string json, CancellationToken cancel)
            {
                cancel.ThrowIfCancellationRequested();
                OnlineRequest.CheckDestination(endpoint, false);
                using (var body = new LimitedBody())
                using (var request = new UnityWebRequest(endpoint, UnityWebRequest.kHttpVerbPOST))
                {
                    request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                    request.downloadHandler = body;
                    request.disposeDownloadHandlerOnDispose = false;
                    request.timeout = 8;
                    request.redirectLimit = 0; // Never forward a bearer to another origin.
                    request.SetRequestHeader("Authorization", "Bearer " + token);
                    request.SetRequestHeader("Content-Type", "application/json");
                    request.SetRequestHeader("Accept", "application/json");
                    request.SetRequestHeader("Cache-Control", "no-store");
                    await OnlineRequest.SendAsync(request, cancel);
                    if (request.result != UnityWebRequest.Result.Success || body.Exceeded)
                        throw new InvalidOperationException("match-reservation-unavailable");
                    string text;
                    try { text = body.Text; }
                    catch (DecoderFallbackException) { throw new InvalidOperationException("invalid-match-reservation"); }
                    return new OnlineMatchResolveHttpResponse {
                        StatusCode = request.responseCode, ContentType = request.GetResponseHeader("Content-Type"), Body = text
                    };
                }
            }
        }
        sealed class LimitedBody : DownloadHandlerScript
        {
            readonly byte[] content = new byte[MaxResponseBytes];
            int count;
            public bool Exceeded { get; private set; }
            public LimitedBody() : base(new byte[1024]) { }
            protected override bool ReceiveData(byte[] bytes, int length)
            {
                if (bytes == null || length < 0 || length > bytes.Length || length > content.Length - count)
                { Exceeded = true; return false; }
                Buffer.BlockCopy(bytes, 0, content, count, length); count += length; return true;
            }
            public string Text => new UTF8Encoding(false, true).GetString(content, 0, count);
        }
    }
}
