using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    public enum OnlineCharacterSkinEligibility
    {
        Eligible, AlreadyOwned, UnknownSkin, CharacterRequired, TrophyMilestoneRequired, InsufficientFunds
    }

    // A complete, immutable pair. Only this session can publish one after both clients validate it.
    public sealed class OnlineCharacterSkinView
    {
        public OnlineCanonicalProfile Profile { get; }
        public OnlineCharacterSkinInventory Skins { get; }
        public string UserId => Profile.UserId;
        public long Revision => Profile.Revision;

        internal OnlineCharacterSkinView(OnlineCanonicalProfile profile, OnlineCharacterSkinInventory skins)
        { Profile = profile; Skins = skins; }

        // Presentation advice, never permission to debit or grant ownership.
        public OnlineCharacterSkinEligibility Evaluate(string entitlementId)
        {
            if (!GuestCharacterSkins.TryGet(entitlementId, out var definition)) return OnlineCharacterSkinEligibility.UnknownSkin;
            var eligibility = GuestCharacterSkins.Evaluate(entitlementId,
                Profile.CharacterIds.Contains(definition.CharacterId), Profile.HighestTrophies);
            if (eligibility == GuestCharacterSkinEligibility.CharacterRequired) return OnlineCharacterSkinEligibility.CharacterRequired;
            if (eligibility == GuestCharacterSkinEligibility.TrophyMilestoneRequired) return OnlineCharacterSkinEligibility.TrophyMilestoneRequired;
            if (Skins.Owns(entitlementId)) return OnlineCharacterSkinEligibility.AlreadyOwned;
            return Skins.EarnedSaturnkens >= definition.Price ?
                OnlineCharacterSkinEligibility.Eligible : OnlineCharacterSkinEligibility.InsufficientFunds;
        }
    }

    public sealed class OnlineCharacterSkinSessionPurchase
    {
        public string Status { get; }
        public string RequestId { get; }
        public string EntitlementId { get; }
        // Historical evidence only; View contains the current full server balance.
        public long OriginalDebit { get; }
        public OnlineCharacterSkinView View { get; }

        internal OnlineCharacterSkinSessionPurchase(OnlineCharacterSkinPurchase purchase, OnlineCharacterSkinView view)
        {
            Status = purchase.Status; RequestId = purchase.RequestId; EntitlementId = purchase.EntitlementId;
            OriginalDebit = purchase.OriginalDebit; View = view;
        }
    }

    public sealed class OnlineCharacterSkinSessionFault : InvalidOperationException
    {
        public string Code { get; }
        public int Status { get; }
        internal OnlineCharacterSkinSessionFault(string code, int status = 0) : base(code)
        { Code = code; Status = status; }
    }

    // One UGS binding, one operation at a time. Owns both clients; no guest, paid-wallet or UI dependency.
    public sealed class OnlineCharacterSkinSession : IDisposable
    {
        public const string PurchasePolicy = "eronya-character-skins-v2-2026-12-10";
        public const int MaxSnapshotAttempts = 3;
        public const int OperationTimeoutMilliseconds = 60000;
        readonly IOnlineMatchResolverIdentity identity;
        readonly OnlineCanonicalProfileClient profiles;
        readonly OnlineCharacterSkinClient skins;
        readonly string player;
        readonly object state = new object();
        readonly SemaphoreSlim serial = new SemaphoreSlim(1, 1);
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        bool disposed;
        OnlineCharacterSkinView last;
        public string UserId { get; }

        public OnlineCharacterSkinSession(string endpoint, IOnlineMatchResolverIdentity identity,
            OnlineCanonicalCatalogue catalogue, IOnlineAuthorityTransport transport = null)
        {
            this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
            player = identity.PlayerId;
            if (!OnlineCanonicalProfileWire.Player(player)) throw new ArgumentException("frozen-ugs-identity-required", nameof(identity));
            UserId = "ugs:" + player;
            profiles = new OnlineCanonicalProfileClient(endpoint, identity, catalogue, transport);
            skins = new OnlineCharacterSkinClient(endpoint, identity, transport);
        }

        public Task<OnlineCharacterSkinView> ReadAsync(CancellationToken cancel = default) =>
            RunAsync(RefreshAsync, view => view, cancel);

        // No synchronous Last property: a frozen PlayerId cannot detect a changed UGS authentication profile.
        // This optional display cache is authenticated on every access and is never a read/purchase fallback.
        public Task<OnlineCharacterSkinView> GetCachedViewAsync(CancellationToken cancel = default) =>
            RunAsync(token => { lock (state) return Task.FromResult(last); }, null, cancel);

        public Task<OnlineCharacterSkinSessionPurchase> PurchaseAsync(string entitlementId, CancellationToken cancel = default)
        {
            if (!GuestCharacterSkins.Known(entitlementId)) throw new ArgumentException("known-skin-required", nameof(entitlementId));
            return RunAsync(async token =>
            {
                // Always ask the server, including retries whose current balance is below the price.
                // It checks the original receipt BEFORE eligibility. The phone cannot decide that outcome.
                var purchase = await skins.PurchaseAsync(RequestId(entitlementId), entitlementId, token);
                var view = await RefreshAsync(token);
                if (!view.Skins.Owns(entitlementId)) throw new OnlineCharacterSkinSessionFault("skin-session-purchase-not-visible");
                return new OnlineCharacterSkinSessionPurchase(purchase, view);
            }, result => result.View, cancel);
        }

        async Task<OnlineCharacterSkinView> RefreshAsync(CancellationToken cancel)
        {
            for (int attempt = 0; attempt < MaxSnapshotAttempts; attempt++)
            {
                cancel.ThrowIfCancellationRequested();
                // Re-read BOTH complete projections on every attempt. Never splice partial updates.
                var profile = await profiles.ReadProgressAsync(cancel);
                var inventory = await skins.ReadAsync(cancel);
                if (profile.UserId != UserId || inventory.UserId != UserId)
                    throw new OnlineCharacterSkinSessionFault("skin-session-identity-mismatch");
                if (profile.Revision != inventory.Revision) continue;
                if (profile.EarnedSaturnkens != inventory.EarnedSaturnkens ||
                    inventory.Entitlements.Any(id => !GuestCharacterSkins.TryGet(id, out var definition) ||
                        !profile.CharacterIds.Contains(definition.CharacterId)))
                    throw new OnlineCharacterSkinSessionFault("skin-session-snapshot-conflict");
                return new OnlineCharacterSkinView(profile, inventory);
            }
            throw new OnlineCharacterSkinSessionFault("skin-session-revisions-unsettled");
        }

        string RequestId(string entitlementId)
        {
            // Unambiguous closed identifiers and a fixed policy namespace. No bearer, counter, time or disk state.
            // This is an idempotency key, not a credential; the server authorizes the caller and binds the item.
            byte[] input = Encoding.UTF8.GetBytes(PurchasePolicy + "\n" + UserId + "\n" + entitlementId);
            using (var hash = SHA256.Create())
            {
                byte[] digest = hash.ComputeHash(input);
                const string hex = "0123456789abcdef";
                var id = new StringBuilder("skin_v2_", 72);
                foreach (byte value in digest) { id.Append(hex[value >> 4]); id.Append(hex[value & 15]); }
                return id.ToString();
            }
        }

        async Task<T> RunAsync<T>(Func<CancellationToken, Task<T>> action,
            Func<T, OnlineCharacterSkinView> adopt, CancellationToken cancel)
        {
            using (var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel, lifetime.Token))
            {
                bool held = false;
                try
                {
                    Guard();
                    await serial.WaitAsync(stop.Token); held = true;
                    stop.CancelAfter(OperationTimeoutMilliseconds);
                    if (adopt != null) ClearView();
                    await ValidateIdentityAsync(stop.Token);
                    var result = await action(stop.Token);
                    await ValidateIdentityAsync(stop.Token);
                    lock (state)
                    {
                        stop.Token.ThrowIfCancellationRequested(); Guard();
                        if (adopt != null) last = adopt(result);
                    }
                    return result;
                }
                catch (OperationCanceledException)
                { ClearView(); throw new OperationCanceledException("skin-session-canceled", stop.Token); }
                catch (ObjectDisposedException)
                { ClearView(); throw new ObjectDisposedException(nameof(OnlineCharacterSkinSession)); }
                catch (OnlineCharacterSkinSessionFault) { ClearView(); throw; }
                catch (OnlineCanonicalProfileFault fault)
                { ClearView(); throw new OnlineCharacterSkinSessionFault(fault.Code, fault.Status); }
                catch (OnlineCharacterSkinFault fault)
                { ClearView(); throw new OnlineCharacterSkinSessionFault(fault.Code, fault.Status); }
                catch (Exception)
                { ClearView(); throw new OnlineCharacterSkinSessionFault("skin-session-unavailable"); }
                finally { if (held) serial.Release(); }
            }
        }

        async Task ValidateIdentityAsync(CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested(); Guard();
            string token;
            try { token = await identity.AccessTokenAsync(cancel); }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { throw new OnlineCharacterSkinSessionFault("skin-session-authentication-required"); }
            cancel.ThrowIfCancellationRequested(); Guard();
            if (string.IsNullOrEmpty(token) || token.Length > 8192 || token.Any(c => c <= 32 || c >= 127))
                throw new OnlineCharacterSkinSessionFault("skin-session-authentication-required");
        }

        void ClearView() { lock (state) last = null; }
        void Guard()
        {
            lock (state)
            {
                if (disposed) throw new ObjectDisposedException(nameof(OnlineCharacterSkinSession));
                if (identity.PlayerId != player)
                { last = null; throw new OnlineCharacterSkinSessionFault("skin-session-identity-changed"); }
            }
        }
        public void Dispose()
        {
            lock (state) { if (disposed) return; disposed = true; last = null; }
            // Keep synchronization primitives alive for queued/in-flight continuations to retire safely.
            lifetime.Cancel(); profiles.Dispose(); skins.Dispose();
        }
    }
}
