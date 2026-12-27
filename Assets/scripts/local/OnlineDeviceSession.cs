using System;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    // Main-thread state of one app launch. It never stores or persists an access token.
    internal sealed class OnlineDeviceSession
    {
        internal const string Header = "X-Eronya-Session";
        internal const string Prefix = OnlineAuthorityRelease.Endpoint + "/v2/match/session/";
        internal delegate Task<OnlineAuthorityResponse> Exchange(string action, string json, CancellationToken cancel);
        internal readonly string Id = Guid.NewGuid().ToString("N");
        readonly SemaphoreSlim activation = new SemaphoreSlim(1, 1);
        readonly CancellationTokenSource interrupted = new CancellationTokenSource();
        long? generation;
        internal bool Active { get; private set; }
        internal bool Replaced { get; private set; }
        internal CancellationToken Interrupted => interrupted.Token;

        internal void Retire()
        {
            Active = false;
            interrupted.Cancel();
        }

        internal void Observe(OnlineAuthorityResponse reply)
        {
            if (reply == null || reply.Status != 409 || !Json(reply)) return;
            try
            {
                var error = OnlineAuthorityJson.Parse(reply.Body, 512, 4, 2);
                error.Keys("error");
                if (error.Get("error").String() != "session_replaced") return;
            }
            catch (InvalidOperationException) { return; }
            Replaced = true;
            Retire();
        }

        static bool Json(OnlineAuthorityResponse response) => response.ContentType != null &&
            response.ContentType.Split(';')[0].Trim().Equals("application/json", StringComparison.OrdinalIgnoreCase);

        static OnlineAuthorityJson Payload(OnlineAuthorityResponse response)
        {
            if (response == null || !Json(response)) throw new IOException("invalid-session-reply");
            return OnlineAuthorityJson.Parse(response.Body, 512, 8, 2);
        }

        // null is success. Pass admission failures through unchanged so the link prompt still works.
        internal async Task<OnlineAuthorityResponse> EnsureAsync(Exchange exchange, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            Interrupted.ThrowIfCancellationRequested();
            if (Active) return null;
            await activation.WaitAsync(cancel);
            try
            {
                cancel.ThrowIfCancellationRequested();
                Interrupted.ThrowIfCancellationRequested();
                if (Active) return null;
                if (!generation.HasValue)
                {
                    var read = await exchange("current", "{}", cancel);
                    Interrupted.ThrowIfCancellationRequested();
                    if (read == null) throw new IOException("missing-session-reply");
                    if (read.Status != 200) { Observe(read); return read; }
                    var data = Payload(read);
                    data.Keys("generation,active");
                    var value = data.Get("generation").Integer();
                    var alreadyActive = data.Get("active").Boolean();
                    if (alreadyActive && value == 0) throw new IOException("invalid-session-generation");
                    generation = value;
                    cancel.ThrowIfCancellationRequested();
                    if (alreadyActive) { Active = true; return null; }
                }
                // Once observed, never sample another generation on a retry, even after a lost response.
                string body = "{\"generation\":" + generation.Value.ToString(CultureInfo.InvariantCulture) + "}";
                var start = await exchange("start", body, cancel);
                Interrupted.ThrowIfCancellationRequested();
                if (start == null) throw new IOException("missing-session-reply");
                if (start.Status != 200) { Observe(start); return start; }
                var ok = Payload(start);
                ok.Keys("ok");
                if (!ok.Get("ok").Boolean()) throw new IOException("session-not-confirmed");
                Active = true;
                cancel.ThrowIfCancellationRequested();
                return null;
            }
            finally { activation.Release(); }
        }
    }
}