using System;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    public interface IGeneralShopCommerceBinding : IDisposable
    {
        string UserId { get; }
        bool IsCurrent { get; }
        event Action Revoked;
        Task<OnlineGeneralShopIntent> GetPendingAsync(CancellationToken cancel);
        Task<OnlineGeneralShopQuote> QuoteAsync(string offerId, CancellationToken cancel);
        Task<OnlineGeneralShopPurchase> PurchaseAsync(OnlineGeneralShopQuote quote, GuestShopPayment payment, CancellationToken cancel);
        Task<OnlineGeneralShopPurchase> RecoverAsync(CancellationToken cancel);
    }

    public enum GeneralShopCommerceState { Closed, Loading, Browsing, Quoting, Quoted, Purchasing, Pending, Unavailable, SignInRequired }

    // Main-thread presenter. Disk/HTTP validation belongs to the bound session; this class owns
    // one presentation lifetime, explicit confirmation and suppression of stale continuations.
    public sealed class GeneralShopCommerceController : IDisposable
    {
        readonly Func<CancellationToken, Task<IGeneralShopCommerceBinding>> factory;
        readonly Func<OnlineCanonicalProfile, bool> publish;
        IGeneralShopCommerceBinding binding;
        Action revoked;
        CancellationTokenSource operation;
        int generation;
        bool disposed, open, pendingUnknown;
        string owner;
        long profileRevision = -1;
        public event Action Changed;
        public event Action<OnlineGeneralShopPurchase> Purchased;
        public event Action<string> IdentityRevoked;
        public GeneralShopCommerceState State { get; private set; }
        public OnlineGeneralShopQuote Quote { get; private set; }
        public OnlineGeneralShopIntent Pending { get; private set; }
        public bool Busy { get; private set; }
        public bool NeedsRecovery => Pending != null || pendingUnknown;
        public bool HasActionError { get; private set; }
        public bool CanConfirm => open && !disposed && !Busy && !NeedsRecovery && Current(binding) &&
            Quote != null && Quote.UserId == owner && Quote.Status == GuestShopStatus.Ready && Quote.Revision >= profileRevision;

        public GeneralShopCommerceController(Func<CancellationToken, Task<IGeneralShopCommerceBinding>> factory,
            Func<OnlineCanonicalProfile, bool> publish)
        { this.factory = factory ?? throw new ArgumentNullException(nameof(factory)); this.publish = publish ?? throw new ArgumentNullException(nameof(publish)); }

        static bool Current(IGeneralShopCommerceBinding value)
        { try { return value != null && value.IsCurrent; } catch (Exception) { return false; } }
        public void ValidateCurrent()
        { if (!disposed && binding != null && !Current(binding)) InvalidateIdentity(); }

        public void ObserveProfile(OnlineCanonicalProfile profile)
        {
            if (disposed) return;
            if (owner != null && (profile == null || profile.UserId != owner)) { InvalidateIdentity(); return; }
            if (profile == null) return;
            if (profile.Revision > profileRevision)
            {
                profileRevision = profile.Revision;
                if (Quote != null && Quote.Revision < profileRevision)
                { Quote = null; if (!Busy && !NeedsRecovery) State = GeneralShopCommerceState.Browsing; Changed?.Invoke(); }
            }
        }

        // Opening only discovers an existing durable intent. It never quotes all cards or buys.
        public async Task OpenAsync(string userId, long revision)
        {
            if (disposed || !OnlineCanonicalProfileWire.User(userId)) return;
            if (owner != null && owner != userId) InvalidateIdentity();
            Leave(); owner = userId; profileRevision = revision; open = true;
            var stop = Begin(GeneralShopCommerceState.Loading); int ticket = generation;
            try
            {
                var current = binding;
                if (current == null)
                {
                    var candidate = await factory(stop.Token);
                    if (!Live(ticket, stop)) { candidate?.Dispose(); return; }
                    if (!Current(candidate) || candidate.UserId != owner)
                    { candidate?.Dispose(); State = GeneralShopCommerceState.SignInRequired; return; }
                    binding = current = candidate;
                    revoked = () => { if (ReferenceEquals(binding, candidate)) InvalidateIdentity(); };
                    candidate.Revoked += revoked;
                }
                if (!Accept(ticket, stop, current)) return;
                var pending = await current.GetPendingAsync(stop.Token);
                if (!Accept(ticket, stop, current)) return;
                if (pending != null && pending.UserId != owner) throw new InvalidOperationException("foreign-shop-intent");
                Pending = pending; pendingUnknown = false;
                State = NeedsRecovery ? GeneralShopCommerceState.Pending : GeneralShopCommerceState.Browsing;
            }
            catch (Exception error) { Fail(error, ticket, stop, false); }
            finally { Finish(ticket, stop); }
        }

        public async Task InspectAsync(string offerId)
        {
            ValidateCurrent();
            if (disposed || !open || Busy || NeedsRecovery || !Current(binding)) return;
            Quote = null; var current = binding;
            var stop = Begin(GeneralShopCommerceState.Quoting); int ticket = generation;
            try
            {
                var quote = await current.QuoteAsync(offerId, stop.Token);
                if (!Accept(ticket, stop, current)) return;
                if (quote == null || quote.UserId != owner || quote.OfferId != offerId || quote.Revision < profileRevision)
                    throw new InvalidOperationException("shop-quote-context-changed");
                Quote = quote; State = GeneralShopCommerceState.Quoted;
            }
            catch (Exception error) { Fail(error, ticket, stop, true); }
            finally { Finish(ticket, stop); }
        }

        // Only the confirmation button reaches this method. Busy changes before the first await.
        public Task ConfirmAsync(OnlineGeneralShopQuote displayed, GuestShopPayment payment)
        {
            ValidateCurrent();
            if (!CanConfirm || !ReferenceEquals(displayed, Quote)) return Task.CompletedTask;
            return PurchaseAsync(displayed, payment, false);
        }
        public Task RetryAsync()
        {
            ValidateCurrent();
            if (disposed || !open || Busy || !NeedsRecovery || !Current(binding)) return Task.CompletedTask;
            return PurchaseAsync(null, default, true);
        }
        async Task PurchaseAsync(OnlineGeneralShopQuote quote, GuestShopPayment payment, bool recovery)
        {
            var current = binding;
            Quote = null; pendingUnknown = true;
            var stop = Begin(GeneralShopCommerceState.Purchasing); int ticket = generation;
            try
            {
                // Recovery deliberately has no fresh quote, balance check or new request ID.
                var result = recovery ? await current.RecoverAsync(stop.Token) : await current.PurchaseAsync(quote, payment, stop.Token);
                if (result == null)
                {
                    if (!Accept(ticket, stop, current)) return;
                    if (!recovery) throw new InvalidOperationException("missing-shop-result");
                    Pending = null; pendingUnknown = false; State = GeneralShopCommerceState.Browsing; return;
                }
                // A confirmed result may refresh the SAME account after navigation. Its prize
                // presentation still requires the original live context below. Account changes
                // and disposal replace/remove the binding and cannot publish at all.
                if (disposed || !ReferenceEquals(current, binding) || !Current(current) || current.UserId != owner) return;
                if (result.Profile == null || result.Profile.UserId != owner ||
                    result.Status != "COMMITTED" && result.Status != "ALREADY_APPLIED")
                    throw new InvalidOperationException("shop-profile-not-accepted");
                // A newer independent stream may already have replaced this profile. Keep that
                // projection and still acknowledge the validated historical receipt, without deltas.
                if (result.Profile.Revision >= profileRevision && !publish(result.Profile))
                    throw new InvalidOperationException("shop-profile-not-accepted");
                // The only progress mutation is replacement of this complete validated profile.
                profileRevision = Math.Max(profileRevision, result.Profile.Revision);
                if (!Accept(ticket, stop, current)) return;
                Pending = null; pendingUnknown = false;
                State = GeneralShopCommerceState.Browsing;
                if (Accept(ticket, stop, current)) Purchased?.Invoke(result);
            }
            catch (Exception error)
            {
                if (Accept(ticket, stop, current))
                {
                    // Distinguish a definitive rejection from an unresolved dispatch by asking the
                    // durable store, never by guessing from balances or exception text.
                    try
                    {
                        var pending = await current.GetPendingAsync(stop.Token);
                        if (Accept(ticket, stop, current))
                        { Pending = pending; pendingUnknown = false; }
                    }
                    catch (Exception) { /* Keep the blocker when discovery is ambiguous/corrupt. */ }
                }
                Fail(error, ticket, stop, true);
            }
            finally { Finish(ticket, stop); }
        }

        CancellationTokenSource Begin(GeneralShopCommerceState state)
        {
            ++generation; var stop = new CancellationTokenSource(); operation = stop;
            Busy = true; HasActionError = false; State = state; Changed?.Invoke(); return stop;
        }
        bool Live(int ticket, CancellationTokenSource stop) => !disposed && open && ticket == generation && !stop.IsCancellationRequested;
        bool Accept(int ticket, CancellationTokenSource stop, IGeneralShopCommerceBinding current)
        {
            if (!Live(ticket, stop)) return false;
            if (!ReferenceEquals(current, binding) || !Current(current) || current.UserId != owner)
            { InvalidateIdentity(); return false; }
            return true;
        }
        void Fail(Exception error, int ticket, CancellationTokenSource stop, bool action)
        {
            if (!Live(ticket, stop)) return;
#if UNITY_ANDROID && DEVELOPMENT_BUILD
            UnityEngine.Debug.LogWarning("[QA20] shop " + State + " " +
                (error is OnlineGeneralShopFault e ? e.Status + " " + e.Code : error.GetType().Name));
#endif
            if (!Current(binding) || error is OnlineGeneralShopFault fault &&
                (fault.Status == 401 || fault.Status == 403 || fault.Code.Contains("authentication") || fault.Code.Contains("identity")))
            { InvalidateIdentity(); return; }
            HasActionError = action;
            // A failed discovery must also block purchases until it succeeds; it cannot prove no intent.
            if (State == GeneralShopCommerceState.Loading) pendingUnknown = true;
            State = NeedsRecovery ? GeneralShopCommerceState.Pending : GeneralShopCommerceState.Unavailable;
        }
        void Finish(int ticket, CancellationTokenSource stop)
        {
            if (!disposed && ticket == generation) { operation = null; Busy = false; Changed?.Invoke(); }
            stop.Dispose();
        }
        public void Leave()
        {
            if (disposed) return;
            ++generation; open = false; var stop = operation; operation = null; Busy = false;
            Quote = null; HasActionError = false; State = GeneralShopCommerceState.Closed;
            stop?.Cancel(); Changed?.Invoke();
            // Pending and pendingUnknown survive navigation. The session owns their durable copy.
        }
        public void InvalidateIdentity() => InvalidateIdentity(true);
        void InvalidateIdentity(bool notify)
        {
            if (disposed) return;
            Leave(); string oldUser = owner; owner = null; profileRevision = -1;
            var old = binding; binding = null;
            if (old != null && revoked != null) old.Revoked -= revoked;
            revoked = null; Pending = null; pendingUnknown = false;
            old?.Dispose(); State = GeneralShopCommerceState.SignInRequired; Changed?.Invoke();
            if (notify && oldUser != null) IdentityRevoked?.Invoke(oldUser);
        }
        public void Dispose()
        {
            if (disposed) return;
            InvalidateIdentity(false); disposed = true; Changed = null; Purchased = null; IdentityRevoked = null;
        }
    }
}
