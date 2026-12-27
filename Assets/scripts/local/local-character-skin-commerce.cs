using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local.Accounts;
using Unity.Services.Authentication;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Owns its canonical session and the UGS revocation listeners, never the UGS account itself.
    public sealed class ExistingCharacterSkinCommerceBinding : ICharacterSkinCommerceBinding
    {
        readonly EronyaOnlineUgsSession identity;
        readonly OnlineCharacterSkinSession session;
        readonly IAuthenticationService authentication;
        bool revoked, disposed;
        public string UserId => session.UserId;
        public bool IsCurrent => !disposed && !revoked && identity.IsCurrent;
        public event Action Revoked;
        public ExistingCharacterSkinCommerceBinding(EronyaOnlineUgsSession identity, OnlineCanonicalCatalogue catalogue,
            IOnlineAuthorityTransport transport = null)
        {
            this.identity = identity ?? throw new ArgumentNullException(nameof(identity));
            session = new OnlineCharacterSkinSession(OnlineAuthorityRelease.Endpoint, identity, catalogue, transport);
            authentication = AuthenticationService.Instance;
            authentication.SignedOut += Invalidate; authentication.Expired += Invalidate;
        }
        void Invalidate() { if (revoked || disposed) return; revoked = true; Revoked?.Invoke(); }
        public Task<OnlineCharacterSkinView> ReadAsync(CancellationToken cancel) => session.ReadAsync(cancel);
        public Task<OnlineCharacterSkinSessionPurchase> PurchaseAsync(string entitlement, CancellationToken cancel) => session.PurchaseAsync(entitlement, cancel);
        public void Dispose()
        {
            if (disposed) return; disposed = true;
            authentication.SignedOut -= Invalidate; authentication.Expired -= Invalidate;
            Revoked = null; session.Dispose();
        }
    }

    public sealed partial class LocalGameUI
    {
        CharacterSkinCommerceController skinCommerce;
        RectTransform skinCommerceDetail;
        Action skinCommerceRedraw, skinCommerceRefreshDetails;
        bool skinCommerceDirty, skinCommerceDisposed, skinCommerceRefreshAppearance, skinCommerceRefreshingDetail;
        int skinDetailGeneration;
        public CharacterSkinCommerceController CharacterSkinCommerce => skinCommerce;
        // Root's global projection can replace the entire canonical view. Null revokes that projection.
        public event Action<OnlineCharacterSkinView> CharacterSkinCanonicalViewChanged;

        void SetupCharacterSkinCommerce()
        {
            if (skinCommerce != null || skinCommerceDisposed) return;
#if ERONYA_BOT_BETA
            SetupBetaCharacterSkins();
#else
#if UNITY_EDITOR || (DEVELOPMENT_BUILD && MONSTER_POUCH_ANDROID_DEVBUILD)
            if (TrySetupDevelopmentCharacterSkins()) return;
#endif
            ConfigureCharacterSkinCommerce(async cancel =>
            {
                var identity = await EronyaOnlineUgsSession.OpenExistingAsync(cancel);
                if (identity == null) return null;
                cancel.ThrowIfCancellationRequested();
                if (!identity.IsCurrent) return null;
                return new ExistingCharacterSkinCommerceBinding(identity, OnlineAuthorityRelease.CreateCatalogue(Match.Config));
            });
#endif
        }
        // Explicit injection seam; no fabricated UGS account or real HTTP is required by tests.
        public void ConfigureCharacterSkinCommerce(Func<CancellationToken, Task<ICharacterSkinCommerceBinding>> factory,
            ICharacterSkinPreferences preferences = null)
        {
            if (skinCommerceDisposed) return;
            EndCharacterSkinCommerceDetail();
            skinCommerce?.Dispose();
            skinCommerce = new CharacterSkinCommerceController(factory);
            skinCommerce.Changed += () => skinCommerceDirty = true;
            skinCommerce.IdentityRevoked += OnCharacterSkinIdentityRevoked;
            skinCommerce.ViewChanged += value =>
            {
                if (value == null) CharacterSkinRuntime.Clear();
                else
                {
                    // Only a complete, accepted snapshot can retire an invalid saved selection.
                    // Loading, failures and revocation must never erase a legitimate preference.
                    NormalizeCharacterSkinPreferences(value, preferences);
                    CharacterSkinRuntime.Bind(skinCommerce, preferences);
                }
                skinCommerceRefreshAppearance = true;
                // Rebuild the existing menu projection on the next normal render; the live detail
                // has its own guarded refresh below, preserving the selected ability and scroll.
                if (contentViewReady && Match?.Phase == MatchPhase.Menu && compactCabinet == null && skinCommerceDetail == null && modal == null) rebuild = true;
                CharacterSkinCanonicalViewChanged?.Invoke(value);
            };
            skinCommerce.ObserveCanonicalProfile(canonicalLobby?.Profile);
            CanPurchaseCharacterSkin = skinCommerce.CanPurchase;
            CharacterSkinPurchaseReason = SkinCommerceReason;
            RequestCharacterSkinPurchase = PurchaseCharacterSkinFromClick;
            CharacterSkinRuntime.Clear();
        }
        static void NormalizeCharacterSkinPreferences(OnlineCharacterSkinView value, ICharacterSkinPreferences preferences)
        {
            var store = preferences ?? new CharacterSkinPlayerPreferences();
            foreach (var skin in CharacterSkinCatalog.All)
            {
                string key = CharacterSkinSelection.PreferenceKey(value.UserId, skin.CharacterId);
                string saved = store.Read(key);
                if (!string.IsNullOrEmpty(saved) && (saved != skin.Id ||
                    !value.Profile.CharacterIds.Contains(skin.CharacterId) || !value.Skins.Owns(skin.Entitlement)))
                    store.Write(key, "");
            }
        }
        async void PurchaseCharacterSkinFromClick(CharacterSkin skin, Action finish)
        {
            try
            {
                if (this != null && !skinCommerceDisposed && Match?.Phase == MatchPhase.Menu &&
                    skinCommerceDetail != null && modal == skinCommerceDetail && !PlayUpdateBlocksActions && !applicationPaused)
                    await skinCommerce.PurchaseAsync(skin);
            }
            catch (Exception) { skinCommerceDirty = true; }
            finally { finish?.Invoke(); }
        }
        string SkinCommerceReason(CharacterSkin skin)
        {
            bool es = GameText.Spanish;
            if (skinCommerce == null) return es ? "Conecta tu cuenta para ver tus aspectos." : "Connect your account to view your skins.";
            var current = skinCommerce.View;
            if (skinCommerce.Busy) return es ? "Consultando tus aspectos…" : "Checking your skins…";
            if (skinCommerce.NeedsPurchaseRecovery(skin)) return es ? "No se pudo confirmar. Reintenta la misma compra." : "Could not confirm. Retry the same purchase.";
            if (skinCommerce.State == CharacterSkinCommerceState.SignInRequired) return es ? "Conecta tu cuenta para ver tus aspectos." : "Connect your account to view your skins.";
            if (current == null) return es ? "No pudimos cargar tus aspectos. Reintenta aquí." : "Could not load your skins. Retry here.";
            switch (current.Evaluate(skin.Entitlement))
            {
                case OnlineCharacterSkinEligibility.CharacterRequired: return es ? "Necesitas este personaje." : "This character is required.";
                case OnlineCharacterSkinEligibility.TrophyMilestoneRequired: return es ? "Alcanza un máximo histórico de 1800 copas." : "Reach a best of 1800 trophies.";
                case OnlineCharacterSkinEligibility.InsufficientFunds: return es ? "Necesitas "+skin.DisplaySaturnkensPrice+" Saturnkens." : "You need "+skin.DisplaySaturnkensPrice+" Saturnkens.";
                default: return null;
            }
        }
        void BeginCharacterSkinCommerceDetail(RectTransform detail)
        {
            if (skinCommerceDisposed || detail == null) return;
            if (skinCommerceRefreshingDetail) { skinCommerceDetail = detail; return; }
            SetupCharacterSkinCommerce();
            if (skinCommerceDetail == detail) return;
            EndCharacterSkinCommerceDetail(); skinCommerceDetail = detail;
            // A genuine opening refreshes the full canonical pair, including awards since last visit.
            // Internal redraws take the branch above and never restart this operation.
            _ = skinCommerce?.RefreshAsync();
        }
        void RegisterCharacterSkinCommerceRedraw(Action redraw, Action refreshDetails)
        {
            if (skinCommerceDetail != null && modal == skinCommerceDetail)
            { skinCommerceRedraw = redraw; skinCommerceRefreshDetails = refreshDetails; }
        }
        void RefreshCharacterSkinDetails(Action refreshDetails)
        {
            bool previous = skinCommerceRefreshingDetail; skinCommerceRefreshingDetail = true;
            try { refreshDetails?.Invoke(); } finally { skinCommerceRefreshingDetail = previous; }
        }
        void EndCharacterSkinCommerceDetail()
        {
            if (skinCommerceRefreshingDetail) return;
            ++skinDetailGeneration; skinCommerceDetail = null; skinCommerceRedraw = null; skinCommerceRefreshDetails = null;
            skinPurchasePending.Clear(); skinCommerce?.CancelOperation();
        }
        void SuspendCharacterSkinCommerce()
        {
            ++skinDetailGeneration; skinPurchasePending.Clear(); skinCommerce?.CancelOperation(); skinCommerceDirty = true;
        }
        void OnApplicationFocus(bool focused)
        { if (!focused) SuspendCharacterSkinCommerce(); else skinCommerce?.ValidateCurrent(); }
        void UpdateCharacterSkinCommerce()
        {
            // This runs even while startup, maintenance or update screens block the regular UI.
            skinCommerce?.ValidateCurrent();
            if (skinCommerceDetail != null && (modal != skinCommerceDetail || !skinCommerceDetail.gameObject.activeInHierarchy ||
                Match?.Phase != MatchPhase.Menu)) EndCharacterSkinCommerceDetail();
            if (applicationPaused) return;
            if (!skinCommerceDirty) return; skinCommerceDirty = false;
            if (skinCommerceDetail != null && modal == skinCommerceDetail && skinCommerceDetail.gameObject.activeInHierarchy &&
                Match?.Phase == MatchPhase.Menu)
            {
                var redraw = skinCommerceRefreshAppearance ? skinCommerceRefreshDetails ?? skinCommerceRedraw : skinCommerceRedraw;
                skinCommerceRefreshAppearance = false;
                // A visual refresh must not become a new detail lifetime/read or cancel its purchase.
                RefreshCharacterSkinDetails(redraw);
            }
        }
        void DisposeCharacterSkinCommerce()
        {
            if (skinCommerceDisposed) return; skinCommerceDisposed = true;
            EndCharacterSkinCommerceDetail(); skinCommerce?.Dispose(); skinCommerce = null;
            RequestCharacterSkinPurchase = null; CanPurchaseCharacterSkin = null; CharacterSkinPurchaseReason = null;
            CharacterSkinCanonicalViewChanged = null;
#if UNITY_EDITOR || (DEVELOPMENT_BUILD && MONSTER_POUCH_ANDROID_DEVBUILD)
            ClearDevelopmentCharacterSkins();
#endif
        }
    }
}
