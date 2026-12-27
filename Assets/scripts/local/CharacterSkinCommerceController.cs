using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace MonsterPouch.Local
{
    // The factory may only reuse an existing authenticated account. Tests supply an explicit double.
    public interface ICharacterSkinCommerceBinding : IDisposable
    {
        string UserId { get; }
        bool IsCurrent { get; }
        event Action Revoked;
        Task<OnlineCharacterSkinView> ReadAsync(CancellationToken cancel);
        Task<OnlineCharacterSkinSessionPurchase> PurchaseAsync(string entitlement, CancellationToken cancel);
    }

    public enum CharacterSkinCommerceState { Empty, Loading, Ready, SignInRequired, Unavailable }

    // Main-thread composition only. No disk ownership, wallet arithmetic, auth creation or auto-equip.
    public sealed class CharacterSkinCommerceController : ICharacterSkinOwnership, IDisposable
    {
        readonly Func<CancellationToken, Task<ICharacterSkinCommerceBinding>> factory;
        ICharacterSkinCommerceBinding binding;
        Action revoked;
        CancellationTokenSource operation;
        OnlineCharacterSkinView view;
        OnlineCanonicalProfile profileFloor;
        long skinRevision = -1;
        string skinSignature;
        // Authentication rejection is distinct from a temporary null view while refreshing.
        public event Action<string> IdentityRevoked;
        string recoveryUser, recoveryEntitlement;
        int generation;
        bool disposed;
        public bool Busy { get; private set; }
        public CharacterSkinCommerceState State { get; private set; }
        public event Action Changed;
        // Publish a COMPLETE canonical pair, or null to revoke it. Never publish a debit delta.
        public event Action<OnlineCharacterSkinView> ViewChanged;
        public OnlineCharacterSkinView View { get { ValidateCurrent(); return view; } }
        public string ProfileId => View?.UserId;

        public CharacterSkinCommerceController(Func<CancellationToken, Task<ICharacterSkinCommerceBinding>> factory)
        { this.factory = factory ?? throw new ArgumentNullException(nameof(factory)); }

        public bool OwnsCharacter(string id) => View?.Profile.CharacterIds.Contains(id) == true;
        public bool OwnsEntitlement(string id) => View?.Skins.Owns(id) == true;
        public bool NeedsPurchaseRecovery(CharacterSkin skin)
        {
            ValidateCurrent();
            return skin != null && Current(binding) && recoveryUser == binding.UserId && recoveryEntitlement == skin.Entitlement;
        }
        public bool CanPurchase(CharacterSkin skin)
        {
            ValidateCurrent();
            return !disposed && !Busy && skin != null && Current(binding) &&
                (NeedsPurchaseRecovery(skin) || view?.Evaluate(skin.Entitlement) == OnlineCharacterSkinEligibility.Eligible);
        }

        // Called every frame before action gates, and synchronously by every ownership query.
        // Frozen PlayerId alone is deliberately insufficient; bindings validate profile and UGS state.
        public void ValidateCurrent()
        {
            if (!disposed && binding != null && !Current(binding)) Revoke();
        }
        static bool Current(ICharacterSkinCommerceBinding candidate)
        { try { return candidate != null && candidate.IsCurrent; } catch (Exception) { return false; } }

        // Accept only complete profiles from the already validating global reader.
        // Retain this floor across refreshes so a delayed response cannot re-enable an old balance.
        public bool ObserveCanonicalProfile(OnlineCanonicalProfile value)
        {
            if (disposed || value == null || binding != null && value.UserId != binding.UserId) return false;
            if (profileFloor != null && profileFloor.UserId == value.UserId &&
                (value.CatalogueSha256 != profileFloor.CatalogueSha256 || value.Revision < profileFloor.Revision ||
                 value.Revision == profileFloor.Revision && value.Signature != profileFloor.Signature)) return false;
            profileFloor = value;
            if (view != null && (view.UserId != value.UserId || view.Revision < value.Revision ||
                view.Revision == value.Revision && view.Profile.Signature != value.Signature))
            {
                SetView(null); if (!Busy) State = CharacterSkinCommerceState.Unavailable;
                Changed?.Invoke();
            }
            return true;
        }
        public void InvalidateIdentity(string userId)
        {
            if (!disposed && userId != null && (binding?.UserId == userId || profileFloor?.UserId == userId)) Revoke();
        }
        public Task EnsureLoadedAsync()
        {
            ValidateCurrent();
            return disposed || Busy || view != null ? Task.CompletedTask : RefreshAsync();
        }
        public Task RefreshAsync() => RunAsync(null);
        // A caller must have a legitimate click. Reentry is rejected before the first await.
        public Task PurchaseAsync(CharacterSkin skin) => CanPurchase(skin) ? RunAsync(skin) : Task.CompletedTask;

        async Task RunAsync(CharacterSkin purchase)
        {
            if (disposed || Busy) return;
            ValidateCurrent();
            int ticket = ++generation;
            var stop = new CancellationTokenSource(); operation = stop;
            Busy = true; State = CharacterSkinCommerceState.Loading;
            // Cached ownership is withdrawn during reads/purchases as well as failures.
            SetView(null); Changed?.Invoke();
            ICharacterSkinCommerceBinding current = binding;
            try
            {
                if (current == null)
                {
                    var candidate = await factory(stop.Token);
                    if (!Live(ticket, stop)) { candidate?.Dispose(); return; }
                    if (candidate == null) { State = CharacterSkinCommerceState.SignInRequired; return; }
                    if (!Current(candidate)) { candidate.Dispose(); State = CharacterSkinCommerceState.SignInRequired; return; }
                    current = binding = candidate;
                    if (profileFloor != null && profileFloor.UserId != current.UserId)
                    { profileFloor = null; skinRevision = -1; skinSignature = null; }
                    revoked = () => { if (ReferenceEquals(binding, candidate)) Revoke(); };
                    candidate.Revoked += revoked;
                }
                if (!Accept(ticket, stop, current)) return;
                OnlineCharacterSkinView result;
                if (purchase != null)
                {
                    recoveryUser = current.UserId; recoveryEntitlement = purchase.Entitlement;
                    result = (await current.PurchaseAsync(purchase.Entitlement, stop.Token))?.View;
                }
                else result = await current.ReadAsync(stop.Token);
                // Revalidate AFTER await, including profile/signout/expiry and generation cancellation.
                if (!Accept(ticket, stop, current)) return;
                if (result == null || result.UserId != current.UserId ||
                    result.Profile.Revision != result.Skins.Revision || result.Profile.EarnedSaturnkens != result.Skins.EarnedSaturnkens ||
                    purchase != null && !result.Skins.Owns(purchase.Entitlement))
                    throw new InvalidOperationException("skin-commerce-invalid-view");
                if (!ObserveCanonicalProfile(result.Profile) ||
                    result.Revision == skinRevision && result.Skins.Signature != skinSignature)
                    throw new InvalidOperationException("skin-commerce-stale-or-conflicting-view");
                skinRevision = result.Revision; skinSignature = result.Skins.Signature;
                if (purchase != null || recoveryUser == current.UserId && result.Skins.Owns(recoveryEntitlement))
                { recoveryUser = null; recoveryEntitlement = null; }
                State = CharacterSkinCommerceState.Ready; SetView(result);
            }
            catch (Exception error)
            {
                // No private transport/auth exception is logged or exposed as player-facing text.
                if (!Live(ticket, stop)) return;
                if (!Current(current) && current != null || AuthenticationFailure(error)) { Revoke(); return; }
                if (purchase != null && DefinitiveRejection(error)) { recoveryUser = null; recoveryEntitlement = null; }
                SetView(null); State = CharacterSkinCommerceState.Unavailable;
            }
            finally
            {
                if (ticket == generation && !disposed)
                { operation = null; Busy = false; Changed?.Invoke(); }
                stop.Dispose();
            }
        }

        bool Live(int ticket, CancellationTokenSource stop) => !disposed && ticket == generation && !stop.IsCancellationRequested;
        bool Accept(int ticket, CancellationTokenSource stop, ICharacterSkinCommerceBinding current)
        {
            if (!Live(ticket, stop)) return false;
            if (!ReferenceEquals(binding, current) || !Current(current)) { Revoke(); return false; }
            return true;
        }
        static bool AuthenticationFailure(Exception error) => error is OnlineCharacterSkinSessionFault fault &&
            (fault.Status == 401 || fault.Status == 403 || fault.Code.Contains("authentication") || fault.Code.Contains("identity"));
        static bool DefinitiveRejection(Exception error) => error is OnlineCharacterSkinSessionFault fault && fault.Status == 409 &&
            (fault.Code == "skin_insufficient_funds" || fault.Code == "skin_character_required" || fault.Code == "skin_trophy_milestone_required");
        void SetView(OnlineCharacterSkinView value)
        {
            if (ReferenceEquals(view, value)) return;
            view = value; ViewChanged?.Invoke(value);
        }
        // Closing a detail cancels its work, keeping only the recovery intent for the SAME account.
        // An ignored cancellation cannot publish because the generation changes synchronously.
        public void CancelOperation()
        {
            if (disposed || !Busy) return;
            ++generation; var stop = operation; operation = null; Busy = false;
            SetView(null); State = CharacterSkinCommerceState.Unavailable;
            stop?.Cancel(); Changed?.Invoke();
        }
        void Revoke(bool notify = true)
        {
            ++generation; var stop = operation; operation = null; Busy = false;
            var old = binding; string userId = old?.UserId ?? profileFloor?.UserId; binding = null;
            if (old != null && revoked != null) old.Revoked -= revoked;
            revoked = null; recoveryUser = null; recoveryEntitlement = null;
            profileFloor = null; skinRevision = -1; skinSignature = null;
            State = CharacterSkinCommerceState.SignInRequired; SetView(null);
            stop?.Cancel(); old?.Dispose(); Changed?.Invoke();
            if (notify && userId != null) IdentityRevoked?.Invoke(userId);
        }
        public void Dispose()
        {
            if (disposed) return;
            disposed = true; Revoke(false); Changed = null; ViewChanged = null; IdentityRevoked = null;
        }
    }
}
