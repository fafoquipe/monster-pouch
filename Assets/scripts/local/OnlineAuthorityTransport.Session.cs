#if !ERONYA_BOT_BETA
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Local.Accounts;

namespace MonsterPouch.Local
{
    public sealed partial class OnlineAuthorityTransport
    {
        // All transports (queue, match, wallets, Plaza) share this binding, even across scene changes.
        static EronyaOnlineUgsSession subject;
        static OnlineDeviceSession lease;
        static bool checking, reloadRequested;
        static float nextCheck;

        internal static bool SessionReplaced => lease != null && lease.Replaced;
        internal static void RequestReload() { if (SessionReplaced) reloadRequested = true; }

        internal static void BeginScene()
        {
            if (!reloadRequested || !SessionReplaced) return;
            subject = null;
            lease = null;
            reloadRequested = false;
            nextCheck = 0;
        }

        static async Task<OnlineDeviceSession> BindAsync(string bearer, CancellationToken cancel)
        {
            if (SessionReplaced) throw new IOException("session-replaced");
            var identity = await EronyaOnlineUgsSession.OpenExistingAsync(cancel);
            if (identity == null || bearer != await identity.AccessTokenAsync(cancel) || !identity.IsCurrent)
                throw new IOException("session-subject-changed");
            if (subject == null || subject.PlayerId != identity.PlayerId ||
                subject.AuthenticationProfile != identity.AuthenticationProfile)
            {
                var previous = lease;
                subject = identity;
                lease = new OnlineDeviceSession();
                previous?.Retire();
                nextCheck = 0;
            }
            lease.Interrupted.ThrowIfCancellationRequested();
            return lease;
        }

        static void RequireCurrent(OnlineDeviceSession owner)
        {
            owner.Interrupted.ThrowIfCancellationRequested();
            if (!ReferenceEquals(owner, lease) || subject == null || !subject.IsCurrent)
                throw new IOException("session-subject-changed");
        }

        async Task<OnlineAuthorityResponse> ActivateAsync(OnlineDeviceSession owner, string bearer, CancellationToken cancel)
        {
            return await owner.EnsureAsync(async (action, body, stop) =>
            {
                RequireCurrent(owner);
                var reply = await SendRaw(OnlineDeviceSession.Prefix + action, bearer, body, 512, null, owner.Id, stop);
                RequireCurrent(owner);
                return reply;
            }, cancel);
        }

        async Task<OnlineAuthorityResponse> BoundPost(string url, string bearer, string json, int limit,
            string avatar, CancellationToken cancel)
        {
            var owner = await BindAsync(bearer, cancel);
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(owner.Interrupted, cancel))
            {
                if (!owner.Active)
                {
                    var refusal = await ActivateAsync(owner, bearer, stop.Token);
                    if (refusal != null) return refusal;
                }
                RequireCurrent(owner);
                var reply = await SendRaw(url, bearer, json, limit, avatar, owner.Id, stop.Token);
                RequireCurrent(owner);
                owner.Observe(reply);
                return reply;
            }
        }

        // The idle check never starts a session. A timeout or an expired token alone is not displacement.
        internal static void TickSession(float now)
        {
            if (lease == null || !lease.Active || checking || now < nextCheck) return;
            nextCheck = now + 12f;
            if (subject == null || !subject.IsCurrent) return;
            checking = true;
            _ = CheckAsync(lease);
        }

        static async Task CheckAsync(OnlineDeviceSession owner)
        {
            try
            {
                using (var stop = CancellationTokenSource.CreateLinkedTokenSource(owner.Interrupted))
                {
                    stop.CancelAfter(6000);
                    string bearer = await subject.AccessTokenAsync(stop.Token);
                    RequireCurrent(owner);
                    var reply = await new OnlineAuthorityTransport(6).SendRaw(OnlineDeviceSession.Prefix + "check",
                        bearer, "{}", 512, null, owner.Id, stop.Token);
                    RequireCurrent(owner);
                    owner.Observe(reply);
                }
            }
            catch (Exception) { /* Later checks require the same live subject. */ }
            finally { checking = false; }
        }
    }
}
#endif