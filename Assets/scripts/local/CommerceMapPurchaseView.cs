using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed class CommerceMapPurchaseView : MonoBehaviour
    {
        public GooglePlayShopService Service;
        public string MapId;
        public bool LocalFunds;
        public Button Purchase;
        public Text Caption, PaidBalance;
        float nextRefresh;
        // Kept for serialized compatibility. There is deliberately no network polling.
        public bool MaintainInventory;
        void Update()
        {
            if(Time.unscaledTime>=nextRefresh){nextRefresh=Time.unscaledTime+1;Refresh();}
        }
        void Start() { if(Service!=null)Service.Changed += Refresh; Refresh(); }
        void Refresh()
        {
            if(Service==null)return;
            bool known=Service.InventoryKnown;
            if(PaidBalance!=null)PaidBalance.text="SATURNKENS: "+
                (known?Service.PaidSaturnkens.ToString(System.Globalization.CultureInfo.InvariantCulture):"—");
            if(string.IsNullOrEmpty(MapId))return;
            bool owned=Service.HasRemoteMap(MapId),checking=Service.CheckingInventory;
            // Unknown is a CHECK action, never a price or permission to debit.
            if(Purchase!=null)Purchase.interactable=!Service.Busy && !checking &&
                (!known || owned || Service.CanPurchaseMapLocally(MapId) && Service.CanSpendPaid(20));
            if(Caption!=null)Caption.text=!known?(checking?"…":(GameText.Spanish?"COMPROBAR":"CHECK")):
                owned?(GameText.Spanish?"USAR":"USE"):
                Service.CanPurchaseMapLocally(MapId)?"20":(GameText.Spanish?"NO DISPONIBLE":"UNAVAILABLE");
        }
        void OnDestroy() { if(Service!=null)Service.Changed-=Refresh; }
    }
}
