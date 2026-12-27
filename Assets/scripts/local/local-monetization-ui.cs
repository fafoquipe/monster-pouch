using System;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        bool RequestAdAgeChoice(Action resume)
        {
            // Age belongs to startup. A reward action never offers a different age.
            return !AdMobRewardedProvider.HasEligibleAgeChoice;
        }
        void ShowAdPrivacyOptions()
        {
            if (AdMobRewardedProvider.PrivacyOptionsRequired) {
                int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
                CloseModal(); AdMobRewardedProvider.ShowPrivacyOptions(() => {
                    if (this == null || !isActiveAndEnabled || !contentViewReady || modal != null ||
                        UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle != scene ||
                        Match == null || Match.Phase != MonsterPouch.Gameplay.Match.MatchPhase.Menu) return;
                    ShowSettings();
                });
            } else ShowLobbyNotice(GameText.Spanish ? "PRIVACIDAD" : "PRIVACY", GameText.Spanish ?
                "Las opciones de consentimiento aparecerán cuando estén disponibles para tu región." :
                "Consent options will appear when available for your region.");
        }
        string PurchaseStatusText(GooglePlayShopService.StoreStatus status)
        {
            switch(status) {
                case GooglePlayShopService.StoreStatus.Ready: return GameText.Spanish ? "Pago seguro con Google Play" : "Secure payment with Google Play";
                case GooglePlayShopService.StoreStatus.Loading: return GameText.Spanish ? "Conectando con Google Play…" : "Connecting to Google Play…";
                case GooglePlayShopService.StoreStatus.Processing: return GameText.Spanish ? "Verificando la compra…" : "Verifying purchase…";
                case GooglePlayShopService.StoreStatus.Completed: return GameText.Spanish ? "Compra guardada en tu cuenta." : "Purchase saved to your account.";
                case GooglePlayShopService.StoreStatus.Pending: return GameText.Spanish ? "Compra pendiente. Puedes volver a comprobarla." : "Purchase pending. You can check again.";
                case GooglePlayShopService.StoreStatus.SignInRequired: return GameText.Spanish ? "Conecta tu cuenta antes de comprar." : "Connect your account before purchasing.";
                case GooglePlayShopService.StoreStatus.Offline: return GameText.Spanish ? "Conéctate a Internet para comprar." : "Connect to the Internet to purchase.";
                case GooglePlayShopService.StoreStatus.Retry: return GameText.Spanish ? "No se pudo verificar. Reintentar." : "Couldn't verify. Try again.";
                case GooglePlayShopService.StoreStatus.Canceled: return GameText.Spanish ? "Compra cancelada." : "Purchase canceled.";
                default: return GameText.Spanish ? "Las compras con Google Play estarán disponibles próximamente." : "Google Play purchases will be available soon.";
            }
        }
    }
    public sealed class ShopPurchaseView : MonoBehaviour
    {
        public GooglePlayShopService Service;
        public string ProductId;
        public Text Price, Status;
        public Button Purchase;
        public Func<GooglePlayShopService.StoreStatus,string> StatusText;
        void Start() { Service.Changed += Refresh; Refresh(); }
        void Refresh()
        {
            if (Price != null) Price.text = Service.Status == GooglePlayShopService.StoreStatus.NotConfigured ?
                (GameText.Spanish ? "PRÓXIMAMENTE" : "COMING SOON") :
                Service.Price(ProductId) ?? (GameText.Spanish ? "PRÓXIMAMENTE" : "COMING SOON");
            if (Purchase != null) Purchase.interactable = Service.CanBuy(ProductId);
            if (Status != null) Status.text = StatusText(Service.Status);
        }
        void OnDestroy() { if (Service != null) Service.Changed -= Refresh; }
    }
}
