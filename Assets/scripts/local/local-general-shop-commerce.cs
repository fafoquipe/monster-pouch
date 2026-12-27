using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local.Accounts;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        GeneralShopCommerceController generalShopCommerce;
        RectTransform canonicalShopSurface, canonicalShopModal;
        Text canonicalShopStatus, canonicalShopRetryText;
        Button canonicalShopRetry;
        readonly List<Button> canonicalShopInspectButtons = new List<Button>();
        string canonicalShopOwner;
        int canonicalShopGeneration;
        bool canonicalShopDirty, canonicalShopDetailBusy, canonicalShopSuspended;
        OnlineGeneralShopQuote canonicalShopQuote;
        OnlineGeneralShopPurchase canonicalShopCompleted;
        public GeneralShopCommerceController GeneralShopCommerce => generalShopCommerce;

        void SetupGeneralShopCommerce(Func<OnlineCanonicalCatalogue> lobbyCatalogue = null)
        {
            if (generalShopCommerce != null || canonicalLobbyDisposed) return;
            ConfigureGeneralShopCommerce(async cancel =>
            {
                var identity = await EronyaOnlineUgsSession.OpenExistingAsync(cancel);
                cancel.ThrowIfCancellationRequested();
                if (identity == null || !identity.IsCurrent) return null;
                var catalogue = lobbyCatalogue?.Invoke() ?? OnlineAuthorityRelease.CreateCatalogue(Match.Config);
                return new ExistingGeneralShopCommerceBinding(identity, catalogue,
                    new OnlineGeneralShopIntentStore(Path.Combine(Application.persistentDataPath, "online-general-shop")));
            });
        }
        // Explicit test seam: factory supplies doubles; injection never starts UGS or real HTTP.
        public void ConfigureGeneralShopCommerce(Func<CancellationToken, Task<IGeneralShopCommerceBinding>> factory)
        {
            if (canonicalLobbyDisposed) return;
            EndCanonicalShopPage(); generalShopCommerce?.Dispose();
            generalShopCommerce = new GeneralShopCommerceController(factory, profile =>
            {
                if (this == null || canonicalLobbyDisposed || canonicalLobby?.Profile?.UserId != profile.UserId) return false;
                return canonicalLobby?.ObserveProfile(profile) == true;
            });
            generalShopCommerce.Changed += () => canonicalShopDirty = true;
            generalShopCommerce.Purchased += result =>
            {
                if (CurrentCanonicalShopContext() && canonicalShopModal != null && modal == canonicalShopModal)
                    canonicalShopCompleted = result;
            };
            generalShopCommerce.IdentityRevoked += user =>
            {
                CloseCanonicalShopModal(); canonicalShopQuote = null;
                canonicalLobby?.InvalidateIdentity(user);
            };
        }
        bool CurrentCanonicalShopContext() => this != null && !canonicalLobbyDisposed && !applicationPaused &&
            Match?.Phase == MatchPhase.Menu && menuPage == "shop" && canonicalShopSurface != null &&
            canonicalShopSurface.gameObject.activeInHierarchy && CurrentCanonicalLobbyProfile?.UserId == canonicalShopOwner;
        bool CurrentCanonicalShopModal(int ticket, RectTransform requested) => CurrentCanonicalShopContext() &&
            ticket == canonicalShopGeneration && requested != null && canonicalShopModal == requested && modal == requested &&
            requested.gameObject.activeInHierarchy;
        void PrepareCanonicalShopPage()
        {
            EndCanonicalShopPage(); SetupGeneralShopCommerce(); canonicalShopInspectButtons.Clear();
        }
        void BeginCanonicalShopPage(float top)
        {
            canonicalShopOwner = CurrentCanonicalLobbyProfile?.UserId;
            canonicalShopSurface = Panel(page, "Canonical shop action", new Rect(24, top, 492, 48), Color.clear, false);
            canonicalShopStatus = LobbyNumber(canonicalShopSurface, "", new Rect(0, 0, 320, 46), 16, ShopMuted, TextAnchor.MiddleLeft);
            canonicalShopRetry = ShopButton(canonicalShopSurface, "Canonical shop retry", new Rect(326, 2, 166, 42), RetryCanonicalShopPurchase).GetComponent<Button>();
            canonicalShopRetryText = LobbyNumber(canonicalShopRetry.transform, "", new Rect(4, 4, 158, 34), 15, LobbyPaper);
            FitLobbyAmount(canonicalShopRetryText, 15); canonicalShopRetry.gameObject.SetActive(false);
            canonicalShopSuspended = false;
            if (canonicalShopOwner != null) _ = generalShopCommerce.OpenAsync(canonicalShopOwner, CurrentCanonicalLobbyProfile.Revision);
            RefreshCanonicalShopActions();
        }
        void RefreshCanonicalShopActions()
        {
            if (canonicalShopSurface == null || generalShopCommerce == null) return;
            bool pending = generalShopCommerce.NeedsRecovery, busy = generalShopCommerce.Busy;
            canonicalShopStatus.text = busy ? (GameText.Spanish ? "Comprobando tu compra…" : "Checking your purchase…") :
                pending ? (GameText.Spanish ? "Comprueba la compra pendiente antes de elegir otra." : "Check your pending purchase before choosing another.") : "";
            canonicalShopRetry.gameObject.SetActive(pending && !busy);
            canonicalShopRetry.interactable = pending && !busy && CurrentCanonicalShopContext();
            canonicalShopRetryText.text = GameText.Spanish ? "REINTENTAR" : "RETRY";
            foreach (var button in canonicalShopInspectButtons)
                if (button != null) button.interactable = !busy && !pending && !canonicalShopDetailBusy;
            if (canonicalShopModal != null && modal == canonicalShopModal && canonicalShopQuote != null)
                foreach (var button in canonicalShopModal.GetComponentsInChildren<Button>())
                    if (button.name.StartsWith("Canonical shop confirm ", StringComparison.Ordinal))
                        button.interactable = generalShopCommerce.CanConfirm && !canonicalShopDetailBusy;
        }
        async void InspectCanonicalShopOffer(string offerId)
        {
            if (!CurrentCanonicalShopContext() || canonicalShopDetailBusy || generalShopCommerce.Busy) return;
            if (generalShopCommerce.NeedsRecovery) { ShowCanonicalShopRecovery(); return; }
            int ticket = ++canonicalShopGeneration; canonicalShopDetailBusy = true; canonicalShopCompleted = null;
            var loadingBox = LobbyModal("Shop preparing offer", GameText.Spanish ? "TIENDA" : "SHOP", 266, 380, CancelCanonicalShopDetail);
            var loading = modal; canonicalShopModal = loading;
            LobbyNumber(loadingBox, GameText.Spanish ? "Preparando la oferta…" : "Preparing the offer…", new Rect(24, 108, 444, 148), 25, LobbyPaper);
            RefreshCanonicalShopActions();
            try
            {
                if (generalShopCommerce.State == GeneralShopCommerceState.Unavailable ||
                    generalShopCommerce.State == GeneralShopCommerceState.SignInRequired || generalShopCommerce.State == GeneralShopCommerceState.Closed)
                    await generalShopCommerce.OpenAsync(canonicalShopOwner, CurrentCanonicalLobbyProfile.Revision);
                if (!CurrentCanonicalShopModal(ticket, loading)) return;
                if (generalShopCommerce.NeedsRecovery) { ShowCanonicalShopRecovery(); return; }
                await generalShopCommerce.InspectAsync(offerId);
                if (!CurrentCanonicalShopModal(ticket, loading)) return;
                var quote = generalShopCommerce.Quote;
                if (quote == null)
                { ShowCanonicalShopOfferFailure(offerId); return; }
                if (quote.Status != GuestShopStatus.Ready)
                {
                    ShowShopMessage(ShopStatusText(quote.Status)); canonicalShopModal = modal; return;
                }
                canonicalShopQuote = quote; DrawCanonicalShopQuote(quote);
            }
            catch (Exception)
            { if (CurrentCanonicalShopModal(ticket, loading)) ShowCanonicalShopOfferFailure(offerId); }
            finally
            {
                if (this != null && ticket == canonicalShopGeneration)
                { canonicalShopDetailBusy = false; RefreshCanonicalShopActions(); }
            }
        }
        void DrawCanonicalShopQuote(OnlineGeneralShopQuote quote)
        {
            if (!CurrentCanonicalShopContext() || !ReferenceEquals(quote, generalShopCommerce.Quote)) return;
            var snapshot = quote.Snapshot;
            DrawShopOfferSnapshot(snapshot, () => ShowCanonicalShopOdds(quote),
                (box, payment, top) => DrawCanonicalShopBuyButton(box, quote, snapshot, payment, top), CancelCanonicalShopDetail, true);
            canonicalShopModal = modal;
        }
        void ShowCanonicalShopOdds(OnlineGeneralShopQuote quote)
        {
            if (!CurrentCanonicalShopContext() || canonicalShopModal == null || modal != canonicalShopModal ||
                !ReferenceEquals(quote, generalShopCommerce.Quote)) return;
            // Same immutable quote as the confirmation. Opening/back performs no request or new roll.
            DrawShopOddsSnapshot(quote.Snapshot, () => DrawCanonicalShopQuote(quote), true); canonicalShopModal = modal;
        }
        void DrawCanonicalShopBuyButton(RectTransform box, OnlineGeneralShopQuote quote, GuestShopQuote snapshot, GuestShopPayment payment, float top)
        {
            bool tall = payment == GuestShopPayment.EarthAndSun && ShopNeedsTallCombinedPrice(snapshot.Offer);
            var buy = ShopButton(box, "Canonical shop confirm " + payment, new Rect(24, top, 444, tall ? 140 : 96),
                () => ConfirmCanonicalShopPurchase(quote, payment), true);
            // Funds/eligibility are evaluated by the server, never by a stale displayed wallet.
            buy.GetComponent<Button>().interactable = generalShopCommerce.CanConfirm;
            LobbyNumber(buy, GameText.Spanish ? "CONFIRMAR COMPRA" : "CONFIRM PURCHASE", new Rect(8, 4, 428, 36), 23, LobbyPaper);
            ShopPaymentPrice(buy, snapshot.Offer, payment, tall);
        }
        async void ConfirmCanonicalShopPurchase(OnlineGeneralShopQuote quote, GuestShopPayment payment)
        {
            if (!CurrentCanonicalShopContext() || canonicalShopModal == null || modal != canonicalShopModal ||
                canonicalShopDetailBusy || !ReferenceEquals(quote, canonicalShopQuote) || !generalShopCommerce.CanConfirm) return;
            var requested = canonicalShopModal; int ticket = canonicalShopGeneration;
            canonicalShopDetailBusy = true; canonicalShopCompleted = null; DisableCanonicalShopModal();
            try
            {
                await generalShopCommerce.ConfirmAsync(quote, payment);
                if (!CurrentCanonicalShopModal(ticket, requested)) return;
                if (canonicalShopCompleted != null) PresentCanonicalShopPurchase(canonicalShopCompleted, ticket);
                else if (generalShopCommerce.NeedsRecovery) ShowCanonicalShopRecovery();
                else ShowCanonicalShopPurchaseFailure();
            }
            catch (Exception)
            { if (CurrentCanonicalShopModal(ticket, requested)) ShowCanonicalShopRecovery(); }
            finally
            { if (this != null && ticket == canonicalShopGeneration) { canonicalShopDetailBusy = false; RefreshCanonicalShopActions(); } }
        }
        void DisableCanonicalShopModal()
        {
            if (canonicalShopModal != null && modal == canonicalShopModal)
                foreach (var button in canonicalShopModal.GetComponentsInChildren<Button>()) button.interactable = false;
            RefreshCanonicalShopActions();
        }
        void ShowCanonicalShopOfferFailure(string offerId)
        {
            var box = LobbyModal("Shop offer retry", GameText.Spanish ? "TIENDA" : "SHOP", 246, 460, CancelCanonicalShopDetail);
            canonicalShopModal = modal;
            LobbyNumber(box, GameText.Spanish ? "No pudimos preparar la oferta. Comprueba tu conexión y vuelve a intentarlo." :
                "Could not prepare the offer. Check your connection and try again.", new Rect(24, 104, 444, 166), 23, LobbyPaper);
            var retry = ShopButton(box, "Canonical shop inspect retry", new Rect(56, 330, 380, 76), () => InspectCanonicalShopOffer(offerId), true);
            LobbyNumber(retry, GameText.Spanish ? "REINTENTAR" : "RETRY", new Rect(8, 8, 364, 60), 25, LobbyPaper);
        }
        void ShowCanonicalShopPurchaseFailure()
        {
            ShowShopMessage(GameText.Spanish ? "No se pudo completar la compra. Revisa la oferta antes de volver a confirmar." :
                "The purchase could not be completed. Review the offer before confirming again."); canonicalShopModal = modal;
        }
        void ShowCanonicalShopRecovery()
        {
            if (!CurrentCanonicalShopContext()) return;
            var box = LobbyModal("Shop pending purchase", GameText.Spanish ? "COMPRA PENDIENTE" : "PURCHASE PENDING", 246, 470, CancelCanonicalShopDetail);
            canonicalShopModal = modal; canonicalShopQuote = null;
            LobbyNumber(box, GameText.Spanish ? "No pudimos confirmar la compra. Reintentar comprobará la misma compra y su premio." :
                "We could not confirm the purchase. Retry checks the same purchase and reward.", new Rect(24, 104, 444, 170), 23, LobbyPaper);
            var retry = ShopButton(box, "Canonical shop recover same purchase", new Rect(56, 340, 380, 76), RetryCanonicalShopPurchase, true);
            retry.GetComponent<Button>().interactable = !generalShopCommerce.Busy;
            LobbyNumber(retry, GameText.Spanish ? "REINTENTAR" : "RETRY", new Rect(8, 8, 364, 60), 25, LobbyPaper);
        }
        async void RetryCanonicalShopPurchase()
        {
            if (!CurrentCanonicalShopContext() || canonicalShopDetailBusy || generalShopCommerce.Busy || !generalShopCommerce.NeedsRecovery) return;
            int ticket = ++canonicalShopGeneration; canonicalShopDetailBusy = true; canonicalShopCompleted = null;
            var checkingBox = LobbyModal("Shop checking purchase", GameText.Spanish ? "TIENDA" : "SHOP", 266, 380, CancelCanonicalShopDetail);
            var requested = modal; canonicalShopModal = requested;
            LobbyNumber(checkingBox, GameText.Spanish ? "Comprobando tu compra…" : "Checking your purchase…", new Rect(24, 108, 444, 148), 25, LobbyPaper);
            try
            {
                await generalShopCommerce.RetryAsync();
                if (!CurrentCanonicalShopModal(ticket, requested)) return;
                if (canonicalShopCompleted != null) PresentCanonicalShopPurchase(canonicalShopCompleted, ticket);
                else if (generalShopCommerce.NeedsRecovery) ShowCanonicalShopRecovery();
                else { CloseCanonicalShopModal(); canonicalShopQuote = null; }
            }
            catch (Exception)
            { if (CurrentCanonicalShopModal(ticket, requested)) ShowCanonicalShopRecovery(); }
            finally
            { if (this != null && ticket == canonicalShopGeneration) { canonicalShopDetailBusy = false; RefreshCanonicalShopActions(); } }
        }
        void PresentCanonicalShopPurchase(OnlineGeneralShopPurchase result, int ticket)
        {
            if (!CurrentCanonicalShopContext()) return;
            canonicalShopCompleted = null; canonicalShopQuote = null;
            var receipt = result.Receipt; var offer = receipt.ShopReceipt.Offer;
            if (offer.Kind == GuestShopOfferKind.FactionMachine || offer.Kind == GuestShopOfferKind.FactionCase)
            {
                ShowPurchasedFactionCase(offer.WorldId, () =>
                {
                    if (!CurrentCanonicalShopModal(ticket, canonicalShopModal)) return;
                    PresentPaidShopReward(result, receipt);
                });
                canonicalShopModal = modal;
            }
            else PresentPaidShopReward(result, receipt);
        }
        void PresentPaidShopReward(OnlineGeneralShopPurchase result, GuestWalletEvent receipt)
        {
            ShowShopReward(receipt);
#if !ERONYA_BOT_BETA
            if(result.Status=="COMMITTED")CelebrateNewCharacter(receipt.ShopReceipt.CharacterId);
#endif
            canonicalShopModal = modal;
            // Never animate a historical amount as a new credit.
            if (result.Status == "COMMITTED" && string.IsNullOrEmpty(receipt.ShopReceipt.CharacterId))
                AnimateWalletRewards(result.Profile, receipt.ShopReceipt.RewardAmounts);
        }
        void CloseCanonicalShopModal()
        {
            var owned = canonicalShopModal; canonicalShopModal = null;
            if (owned != null && modal == owned) CloseModal();
        }
        void CancelCanonicalShopDetail()
        {
            ++canonicalShopGeneration; canonicalShopDetailBusy = false; canonicalShopQuote = null; canonicalShopCompleted = null;
            CloseCanonicalShopModal(); generalShopCommerce?.Leave();
            if (CurrentCanonicalShopContext()) _ = generalShopCommerce.OpenAsync(canonicalShopOwner, CurrentCanonicalLobbyProfile.Revision);
        }
        void EndCanonicalShopPage()
        {
            ++canonicalShopGeneration; canonicalShopDetailBusy = false; canonicalShopQuote = null; canonicalShopCompleted = null;
            CloseCanonicalShopModal(); generalShopCommerce?.Leave();
            canonicalShopSurface = null; canonicalShopStatus = canonicalShopRetryText = null; canonicalShopRetry = null;
            canonicalShopOwner = null; canonicalShopInspectButtons.Clear();
        }
        void UpdateGeneralShopCommerce()
        {
            generalShopCommerce?.ValidateCurrent();
            if (canonicalShopSurface == null) return;
            if (applicationPaused)
            {
                if (!canonicalShopSuspended)
                { canonicalShopSuspended = true; ++canonicalShopGeneration; canonicalShopDetailBusy = false; CloseCanonicalShopModal(); generalShopCommerce?.Leave(); }
                return;
            }
            if (!CurrentCanonicalShopContext()) { EndCanonicalShopPage(); return; }
            if (canonicalShopSuspended)
            { canonicalShopSuspended = false; _ = generalShopCommerce.OpenAsync(canonicalShopOwner, CurrentCanonicalLobbyProfile.Revision); }
            if (canonicalShopModal != null && (modal != canonicalShopModal || !canonicalShopModal.gameObject.activeInHierarchy))
                CancelCanonicalShopDetail();
            if (canonicalShopDirty) { canonicalShopDirty = false; RefreshCanonicalShopActions(); }
        }
        void DisposeGeneralShopCommerce()
        { EndCanonicalShopPage(); generalShopCommerce?.Dispose(); generalShopCommerce = null; }
    }
}
