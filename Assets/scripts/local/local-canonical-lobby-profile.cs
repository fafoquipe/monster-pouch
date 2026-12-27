using System;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local.Accounts;
using Unity.Services.Authentication;
using Unity.Services.Core;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        CanonicalLobbyProfileController canonicalLobby;
        OnlineRoom canonicalLobbyRoom;
        bool canonicalLobbyDisposed, canonicalLobbyDirty, canonicalLobbyMonitorUgs, canonicalLobbyIdentityObserved, canonicalLobbyModeChanged;
        string canonicalLobbyPlayer, canonicalLobbyAuthenticationProfile, canonicalBoardUser, canonicalLobbyDisplayedUser;
        float canonicalLobbyIdentityPollAt;
        Text canonicalLobbyTrophy, canonicalVendingSaturn;
        RectTransform canonicalLocalGiftBadge;
        Text[] canonicalShopAmounts;
        LobbyResourceDisplay canonicalLobbyEarth, canonicalLobbySun;
        public CanonicalLobbyProfileController CanonicalLobbyProjection => canonicalLobby;
        bool UsesCanonicalLobbyProfile => canonicalLobby?.UsesCanonicalProfile == true;
        OnlineCanonicalProfile CurrentCanonicalLobbyProfile => canonicalLobby?.Profile;

        // Root hook: after SetupOnline and SetupCharacterSkinCommerce, before the first lobby render.
        void SetupCanonicalLobbyProjection()
        {
            if (canonicalLobby != null || canonicalLobbyDisposed) return;
#if ERONYA_BOT_BETA
            var catalogue = OnlineAuthorityRelease.CreateCatalogue(Match.Config);
#else
            var release = new LobbyCatalogue(Match.Config);
            var catalogue = release.Snapshot;
#endif
            ConfigureCanonicalLobbyProjection(catalogue.Sha256, async cancel =>
            {
                var identity = await EronyaOnlineUgsSession.OpenExistingAsync(cancel);
                cancel.ThrowIfCancellationRequested();
                return identity != null && identity.IsCurrent ? new ExistingCanonicalLobbyProfileBinding(identity, catalogue) : null;
            });
            canonicalLobbyMonitorUgs = true;
#if ERONYA_BOT_BETA
            SetupGeneralShopCommerce();
#else
            SetupGeneralShopCommerce(() => release.ForShop(Match.Config));
#if UNITY_ANDROID && !UNITY_EDITOR
            StartCoroutine(WarmOnlineLobbyArt(catalogue));
#endif
#endif
        }
        // Explicit test seam. Injection never starts services or observes a real account.
        public void ConfigureCanonicalLobbyProjection(string catalogueHash,
            Func<CancellationToken, Task<ICanonicalLobbyProfileBinding>> factory)
        {
            if (canonicalLobbyDisposed) return;
            ForgetPlazaIdentity();
            if (canonicalLobbyRoom != null) canonicalLobbyRoom.CanonicalProfileReceived -= ObserveCanonicalLobbyProfile;
            CharacterSkinCanonicalViewChanged -= ObserveCanonicalLobbySkinView;
            if (canonicalLobby != null) { canonicalLobby.Changed -= CanonicalLobbyChanged; canonicalLobby.Dispose(); }
            ClearRoadPresentationCache();
            if(progressionRoad!=null){progressionRoad.Close();progressionRoad=null;}
            canonicalLobby = new CanonicalLobbyProfileController(catalogueHash, factory);
            canonicalLobby.Changed += CanonicalLobbyChanged;
            canonicalLobby.IdentityRevoked += OnCanonicalLobbyIdentityRevoked;
            canonicalLobbyRoom = online;
            if (canonicalLobbyRoom != null) canonicalLobbyRoom.CanonicalProfileReceived += ObserveCanonicalLobbyProfile;
            CharacterSkinCanonicalViewChanged += ObserveCanonicalLobbySkinView;
            canonicalLobbyMonitorUgs = false; canonicalLobbyIdentityObserved = false;
            canonicalLobbyDirty = true;
            _ = canonicalLobby.RefreshAsync();
        }
        void ObserveCanonicalLobbyProfile(OnlineCanonicalProfile value)
        {
            if(!canonicalLobbyDisposed&&canonicalLobby!=null)_=canonicalLobby.ObserveDuelProfileAsync(value);
        }
        void RefreshDetachedLobbyOnResume()
        {
            if(canonicalLobbyDisposed||!canonicalLobbyMonitorUgs||canonicalLobby==null)return;
            canonicalLobby.ValidateCurrent();
            if(!canonicalLobby.Busy&&canonicalLobby.State==CanonicalLobbyProfileState.SignInRequired)
                _=canonicalLobby.RefreshAsync();
        }
        void ObserveCanonicalLobbySkinView(OnlineCharacterSkinView value) => canonicalLobby?.ObserveSkinView(value);
        void OnCharacterSkinIdentityRevoked(string userId) => canonicalLobby?.InvalidateIdentity(userId);
        void OnCanonicalLobbyIdentityRevoked(string userId)
        {
            ForgetPlazaIdentity();
            if(duelRoster?.Owner==userId)ForgetDuelDeck();
            skinCommerce?.InvalidateIdentity(userId);
        }
        void CanonicalLobbyChanged()
        {
            generalShopCommerce?.ObserveProfile(canonicalLobby?.Profile);
            skinCommerce?.ObserveCanonicalProfile(canonicalLobby?.Profile);
            canonicalLobbyDirty = true;
            AttachPlayerName();
            var current=canonicalLobby?.Profile;
            string currentUser=current?.UserId;
            if(duelRoster!=null && (duelRoster.Owner!=currentUser || current==null))ForgetDuelDeck();
            if(duelRoster!=null && current!=null && !duelRoster.Matches(current))
            {duelDeckRefresh=true;canonicalLobbyModeChanged=true;}
            if (canonicalLobbyDisplayedUser != currentUser)
            {
                ForgetPlazaIdentity();
                if(modal!=null && (modal.name=="Character selection"||modal.name=="Character destination"))CloseModal();
                ClearRoadPresentationCache();
                canonicalLobbyDisplayedUser = currentUser; canonicalLobbyModeChanged = true;
                // These views are bound to the previous account. Keep character details open.
                if(modal!=null && modal.name=="Map gallery"){CloseMapDetail();CloseModal();}
                if (modal != null && modal.name.StartsWith("Shop ", StringComparison.Ordinal)) CloseModal();
            }
            // Revocation must remove another account's visible data synchronously, even behind a startup gate.
            if (canonicalLobby?.Profile == null) RefreshCanonicalLobbyLabels();
            // Null identifies a local road. Invalidate it too when the first
            // server profile arrives after a delayed lookup.
            if (!string.Equals(canonicalBoardUser,currentUser,StringComparison.Ordinal))
            {
                if(trophyBoardScreen!=null)trophyBoardScreen.Close();
                if(progressionRoad!=null)progressionRoad.Close();
                trophyBoardScreen=null;progressionRoad=null;canonicalBoardUser=null;
            }
        }
        // Root hook: first in Update, before any startup/update/action gates. No HTTP or UI reconstruction per frame.
        void UpdateCanonicalLobbyProjection()
        {
            if (canonicalLobbyDisposed || canonicalLobby == null) return;
            UpdateGeneralShopCommerce();
            canonicalLobby.ValidateCurrent();
            if (canonicalLobbyMonitorUgs && Time.unscaledTime >= canonicalLobbyIdentityPollAt)
            {
                canonicalLobbyIdentityPollAt = Time.unscaledTime + .5f;
                PollExistingCanonicalLobbyIdentity();
            }
            if (canonicalLobbyDirty) { canonicalLobbyDirty = false; RefreshCanonicalLobbyLabels(); }
            // Change the shop source once at a normal render boundary, only when no detail/modal is open.
            if (canonicalLobbyModeChanged && contentViewReady && !applicationPaused && Match?.Phase == MatchPhase.Menu &&
                modal == null && compactCabinet == null)
            {
#if ERONYA_INTERNAL_PLAY && UNITY_ANDROID && !ERONYA_BOT_BETA
                // Rebind the social tab when the active profile changes, outside swipe transitions.
                if(menuDragging || menuSwipeSettling || menuSlide!=null || renderingMenuPreview)return;
                if(menuTab==3 && !PlazaTabAvailable){menuTab=2;menuPage="home";}
                rebuild=true;
#endif
                canonicalLobbyModeChanged=false;
                if(menuPage=="shop" || (SelectedLobbyMode=="duel" && (menuPage=="home"||menuPage=="decks")))rebuild=true;
            }
        }
        void PollExistingCanonicalLobbyIdentity()
        {
            string player = null, authenticationProfile = null;
            if (UnityServices.State == ServicesInitializationState.Initialized)
            {
                var auth = AuthenticationService.Instance;
                if (auth.IsSignedIn && auth.IsAuthorized && !auth.IsExpired)
                { player = auth.PlayerId; authenticationProfile = auth.Profile; }
            }
            bool changed = canonicalLobbyIdentityObserved &&
                (player != canonicalLobbyPlayer || authenticationProfile != canonicalLobbyAuthenticationProfile);
            bool first = !canonicalLobbyIdentityObserved;
            canonicalLobbyIdentityObserved = true;
            canonicalLobbyPlayer = player; canonicalLobbyAuthenticationProfile = authenticationProfile;
            if (changed) { online?.InvalidateCanonicalEntryPreparation(); canonicalLobby.InvalidateIdentity(); }
            if (player != null && (changed || first)) _ = canonicalLobby.RefreshAsync();
        }
        public Task RefreshCanonicalLobbyProfileAsync() => canonicalLobby?.RefreshAsync() ?? Task.CompletedTask;
        void RefreshCanonicalLobbyLabels()
        {
            // Update existing labels only. A purchase/result cannot destroy a detail, reset scroll or cancel commerce.
            using (var measure = new TextGenerator())
            {
                RefreshLobbyResourceDisplay(canonicalLobbyEarth, LobbyHeaderBalance(true), measure);
                RefreshLobbyResourceDisplay(canonicalLobbySun, LobbyHeaderBalance(false), measure);
            }
            if (canonicalLobbyTrophy != null)
                RefreshLobbyPlayerTrophy(canonicalLobbyTrophy, AccountTrophies, ResolveLobbyTrophyIcon(AccountTrophies));
            if (canonicalVendingSaturn != null)
            {
                var amount = LobbyEarnedBalance(DailyGiftCurrency.Saturnkens);
                canonicalVendingSaturn.text = amount.HasValue ? LobbyAccountSummary.Number(amount) : "—";
            }
            if (canonicalLocalGiftBadge != null) canonicalLocalGiftBadge.gameObject.SetActive(!UsesCanonicalLobbyProfile);
            var profile = CurrentCanonicalLobbyProfile;
            if (canonicalShopAmounts != null)
                for (int i = 0; i < canonicalShopAmounts.Length; i++)
                    if (canonicalShopAmounts[i] != null)
                        canonicalShopAmounts[i].text = profile == null ? "—" : LobbyAccountSummary.Number(
                            i == 0 ? profile.Earthkens : i == 1 ? profile.Sunkens : profile.EarnedSaturnkens);
        }
        long? LobbyHeaderBalance(bool earth)
        {
            var account = CurrentLobbyAccount;
            if (UsesCanonicalLobbyProfile) return earth ? account?.Earthkens : account?.Sunkens;
            return (earth ? account?.Earthkens : account?.Sunkens) ??
                LobbyEarnedBalance(earth ? DailyGiftCurrency.Earthkens : DailyGiftCurrency.Sunkens);
        }
        void OpenLobbyResourceSource()
        {
            if (!UsesCanonicalLobbyProfile) { ShowLobbyDailyGift(); return; }
            _ = RefreshCanonicalLobbyProfileAsync();
        }
        void RenderCanonicalLobbyWallet()
        {
            RenderShopRoomCore(true);
        }
        // Isolated presentation seam: draws existing balances without starting account services.
        void DrawCanonicalLobbyWallet(float top)
        {
            LobbyNumber(page, GameText.Spanish ? "TIENDA" : "SHOP", new Rect(32, top, 476, 48), 32, LobbyPaper).name = "Shop title";
            var profile = CurrentCanonicalLobbyProfile;
            canonicalShopAmounts = new Text[3];
            for (int i = 0; i < 3; i++)
            {
                var balance = BluePanel(page, "Canonical shop wallet " + i, new Rect(24, top+66+i*68, 492, 58), new Color32(34, 40, 48, 255));
                HeaderImage(balance, i == 0 ? "earthken" : i == 1 ? "sunken" : "saturnken", new Rect(12, 8, 42, 42));
                long? value = profile == null ? (long?)null : i == 0 ? profile.Earthkens : i == 1 ? profile.Sunkens : profile.EarnedSaturnkens;
                canonicalShopAmounts[i] = LobbyNumber(balance, value.HasValue ? LobbyAccountSummary.Number(value) : "—",
                    new Rect(70, 7, 400, 44), 26, LobbyPaper, TextAnchor.MiddleLeft);
                canonicalShopAmounts[i].name = "Canonical shop amount " + i; FitLobbyAmount(canonicalShopAmounts[i], 26);
            }
            LobbyNumber(page, GameText.Spanish ? "Elige un personaje en tu colección para ver sus aspectos." :
                "Choose a character in your collection to view their skins.", new Rect(36, top+276, 468, 110), 22, LobbyPaper);
            GameButton(page, GameText.Spanish ? "ACTUALIZAR" : "REFRESH", new Rect(94, top+408, 352, 64),
                RefreshCanonicalLobbyWallet, true, 22);
        }
        // A refresh failure is relevant only after the player requests it.
        async void RefreshCanonicalLobbyWallet()
        {
            var requestedPage = page; var requestedProjection = canonicalLobby;
            string requestedUser = CurrentCanonicalLobbyProfile?.UserId;
            await RefreshCanonicalLobbyProfileAsync();
            if (this == null || canonicalLobbyDisposed || page != requestedPage || canonicalLobby != requestedProjection ||
                CurrentCanonicalLobbyProfile?.UserId != requestedUser || modal != null) return;
            if (canonicalLobby == null || canonicalLobby.State != CanonicalLobbyProfileState.Ready)
                ShowLobbyNotice(GameText.Spanish ? "TUS RECURSOS" : "YOUR RESOURCES", GameText.Spanish ?
                    "No se pudieron actualizar tus recursos. Comprueba tu conexión y vuelve a intentarlo." :
                    "Could not refresh your resources. Check your connection and try again.");
        }
        // Root hook: first in OnDestroy, before skin commerce clears its event.
        void DisposeCanonicalLobbyProjection()
        {
            if (canonicalLobbyDisposed) return; ForgetDuelDeck(); canonicalLobbyDisposed = true;
            DisposeGeneralShopCommerce();
            if (canonicalLobbyRoom != null) canonicalLobbyRoom.CanonicalProfileReceived -= ObserveCanonicalLobbyProfile;
            canonicalLobbyRoom = null; CharacterSkinCanonicalViewChanged -= ObserveCanonicalLobbySkinView;
            if (canonicalLobby != null) { canonicalLobby.Changed -= CanonicalLobbyChanged; canonicalLobby.Dispose(); }
            canonicalLobby = null;
            if (canonicalBoardUser != null && trophyBoardScreen != null) trophyBoardScreen.Close();
            if (canonicalBoardUser != null && progressionRoad != null) progressionRoad.Close();
            canonicalBoardUser = null;
            canonicalLobbyTrophy = canonicalVendingSaturn = null;
            canonicalLocalGiftBadge = null;
            canonicalShopAmounts = null;
            canonicalLobbyEarth = canonicalLobbySun = null;
        }
        sealed class LobbyResourceDisplay
        {
            internal RectTransform Root, Icon, Plus;
            internal Text Amount;
            internal float Width;
        }
        void RefreshLobbyResourceDisplay(LobbyResourceDisplay slot, long? amount, TextGenerator measure)
        {
            if (slot?.Amount == null || slot.Root == null) return;
            string number = amount.HasValue ? LobbyAccountSummary.Number(amount) : "—";
            bool stacked = !LobbyMeasuredLineFits(measure, font, number, 86, 18);
            SetRect((RectTransform)slot.Root.Find("Slim button face"), new Rect(0, stacked ? 2 : 16, slot.Width, stacked ? 72 : 44));
            if (slot.Icon != null) SetRect(slot.Icon, stacked ? new Rect(8, 3, 26, 26) : new Rect(5, 20, 36, 36));
            if (slot.Plus != null) SetRect(slot.Plus, stacked ? new Rect(slot.Width-34, 1, 28, 28) : new Rect(133, 20, 29, 36));
            SetRect(slot.Amount.rectTransform, stacked ? new Rect(8, 31, slot.Width-16, 44) : new Rect(45, 20, 86, 36));
            slot.Amount.alignment = stacked ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
            slot.Amount.text = number; FitLobbyAmount(slot.Amount, 24);
            if (stacked) slot.Amount.resizeTextMaxSize = 20;
        }
    }
}
