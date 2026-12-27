using System;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine.Networking;

namespace MonsterPouch.Local
{
    public sealed class OnlineAuthorityResponse
    {
        public int Status;
        public string ContentType, Body;
        public string RivalProfileAvatar;
        public string RivalName;
    }
    // Explicit test doubles implement these interfaces. No fixture service exists in production.
    public interface IOnlineAuthoritySocket : IDisposable
    {
        bool Connected { get; }
        Task<string> ExchangeAsync(string frame, int maxResponseBytes, CancellationToken cancel);
        Task PingAsync(CancellationToken cancel);
    }
    public interface IOnlineAuthorityTransport
    {
        Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string json, int maxResponseBytes, CancellationToken cancel);
        Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel);
    }
    // Optional queue-only metadata. Strict JSON shapes and non-queue requests stay unchanged.
    internal interface IOnlineProfileQueueTransport
    {
        Task<OnlineAuthorityResponse> QueueAsync(string url,string bearer,string json,int maxResponseBytes,string avatar,CancellationToken cancel);
    }
    public sealed partial class OnlineAuthorityTransport : IOnlineAuthorityTransport, IOnlineProfileQueueTransport
    {
        readonly int timeoutSeconds;
        // Existing calls retain 8 seconds. Shop evaluations allow the private host deadline.
        public OnlineAuthorityTransport(int timeoutSeconds = 8)
        {
            if (timeoutSeconds < 1 || timeoutSeconds > 30) throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
            this.timeoutSeconds = timeoutSeconds;
        }
        public Task<OnlineAuthorityResponse> PostAsync(string url, string bearer, string json, int maxResponseBytes, CancellationToken cancel)
            => SendPost(url,bearer,json,maxResponseBytes,null,cancel);

        Task<OnlineAuthorityResponse> IOnlineProfileQueueTransport.QueueAsync(string url,string bearer,string json,int maxResponseBytes,string avatar,CancellationToken cancel)
            => SendPost(url,bearer,json,maxResponseBytes,LobbyAvatarSelection.PublicIcon(avatar),cancel);

        async Task<OnlineAuthorityResponse> SendPost(string url,string bearer,string json,int maxResponseBytes,string avatar,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            OnlineRequest.CheckDestination(url, false);
#if !ERONYA_BOT_BETA
            if (url.StartsWith(OnlineAuthorityRelease.Endpoint + "/v2/match/", StringComparison.Ordinal))
                return await BoundPost(url,bearer,json,maxResponseBytes,avatar,cancel);
#endif
            return await SendRaw(url,bearer,json,maxResponseBytes,avatar,null,cancel);
        }

        async Task<OnlineAuthorityResponse> SendRaw(string url,string bearer,string json,int maxResponseBytes,string avatar,string session,CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            OnlineRequest.CheckDestination(url, false);
            using (var body = new OnlineResponseBody(maxResponseBytes))
            using (var request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST))
            {
                request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(json));
                request.downloadHandler = body; request.disposeDownloadHandlerOnDispose = false;
                request.timeout = timeoutSeconds; request.redirectLimit = 0;
                request.SetRequestHeader("Authorization", "Bearer " + bearer);
                request.SetRequestHeader("Content-Type", "application/json");
                request.SetRequestHeader("Accept", "application/json");
#if !ERONYA_BOT_BETA
                if(session!=null)request.SetRequestHeader(OnlineDeviceSession.Header,session);
#endif
                if(avatar!=null)request.SetRequestHeader("X-Eronya-Avatar",avatar);
                request.SetRequestHeader("Cache-Control", "no-store");
                await OnlineRequest.SendAsync(request, cancel);
                if (body.Exceeded) throw new InvalidOperationException("authority-response-too-large");
                if (request.result == UnityWebRequest.Result.ConnectionError || request.result == UnityWebRequest.Result.DataProcessingError)
                    throw new IOException("authority-transport-unavailable");
                return new OnlineAuthorityResponse { Status = (int)request.responseCode, ContentType = request.GetResponseHeader("Content-Type"), Body = body.Text,
                    RivalProfileAvatar=avatar==null?null:request.GetResponseHeader("X-Eronya-Rival-Avatar"),
                    RivalName=DecodeRivalName(request.GetResponseHeader("X-Eronya-Rival-Name")) };
            }
        }
        // Optional canonical public display name. Never fall back to a user ID or email.
        internal static string DecodeRivalName(string header)
        {
            if(string.IsNullOrEmpty(header)||header.Length>216)return null;
            try
            {
                var bytes=Convert.FromBase64String(header);
                if(Convert.ToBase64String(bytes)!=header)return null;
                string name=new UTF8Encoding(false,true).GetString(bytes);
                return PlayerNameState.Clean(name)==name&&name.Length>0?name:null;
            }
            catch(FormatException){return null;}
            catch(DecoderFallbackException){return null;}
        }
        public async Task<IOnlineAuthoritySocket> ConnectAsync(string url, string bearer, CancellationToken cancel)
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            throw new PlatformNotSupportedException("authority-websocket-unavailable");
#else
            cancel.ThrowIfCancellationRequested();
            OnlineRequest.CheckDestination(url, true);
#if !ERONYA_BOT_BETA
            var owner = await BindAsync(bearer, cancel);
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel, owner.Interrupted);
            cancel = stop.Token;
            if (!owner.Active && await ActivateAsync(owner,bearer,cancel) != null)
                throw new IOException("session-not-confirmed");
            RequireCurrent(owner);
#endif
            var socket = new ClientWebSocket();
#if !ERONYA_BOT_BETA
            socket.Options.SetRequestHeader(OnlineDeviceSession.Header,owner.Id);
#endif
            socket.Options.SetRequestHeader("Authorization", "Bearer " + bearer);
            socket.Options.KeepAliveInterval = TimeSpan.Zero; // Runtime uses the documented text ping/pong below.
            try
            {
                await socket.ConnectAsync(new Uri(url), cancel);
#if !ERONYA_BOT_BETA
                RequireCurrent(owner);
                return new Socket(socket, owner.Interrupted);
#else
                return new Socket(socket, CancellationToken.None);
#endif
            }
            catch { socket.Dispose(); throw; }
#endif
        }
#if !UNITY_WEBGL || UNITY_EDITOR
        sealed class Socket : IOnlineAuthoritySocket
        {
            readonly ClientWebSocket socket;
            // Exactly one exchange at a time, enforced by serial.
            readonly byte[] fragment = new byte[4096];
            readonly SemaphoreSlim serial = new SemaphoreSlim(1, 1);
            bool disposed;
            readonly CancellationTokenRegistration retired;
            internal Socket(ClientWebSocket socket, CancellationToken interrupted)
            {
                this.socket = socket;
                retired = interrupted.Register(() => socket.Abort());
            }
            public bool Connected => !disposed && socket.State == WebSocketState.Open;
            public async Task<string> ExchangeAsync(string frame, int maxResponseBytes, CancellationToken cancel)
            {
                await serial.WaitAsync(cancel);
                try
                {
                    if (!Connected) throw new IOException("authority-socket-closed");
                    byte[] bytes = Encoding.UTF8.GetBytes(frame);
                    await socket.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, cancel);
                    return await ReceiveAsync(maxResponseBytes, cancel);
                }
                // No correlation IDs in server protocol. A failed exchange permanently retires this connection.
                catch { Dispose(); throw; }
                finally { serial.Release(); }
            }
            public async Task PingAsync(CancellationToken cancel)
            {
                if (await ExchangeAsync("ping", 16, cancel) != "pong") { Dispose(); throw new IOException("authority-invalid-pong"); }
            }
            async Task<string> ReceiveAsync(int max, CancellationToken cancel)
            {
                using (var data = new OnlineResponseBytes(max))
                {
                    while (true)
                    {
                        var received = await socket.ReceiveAsync(new ArraySegment<byte>(fragment), cancel);
                        if (received.MessageType != WebSocketMessageType.Text || !data.Append(fragment, received.Count))
                            throw new IOException("authority-invalid-frame");
                        if (received.EndOfMessage) return data.Text;
                    }
                }
            }
            public void Dispose() { if (disposed) return; disposed = true; retired.Dispose(); socket.Abort(); socket.Dispose(); }
        }
#endif
    }
}
