using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // Visual access belongs only to the explicitly isolated AllContent account.
        // This is compiled to false in release and never writes paid ownership.
        bool DevelopmentMapPreviewAllowed
        {
            get
            {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
                return DevelopmentAccountActive && TrophyProfileReady && AndroidDeveloperContent.IsUnlocked(guestProfile);
#else
                return false;
#endif
            }
        }
        // Authority is chosen by the session, independently of the purchase flag.
        // A disabled endpoint never gives a canonical account a guest debit path.
        bool PremiumMapCanonicalContext => UsesCanonicalLobbyProfile || GooglePlayShopService.Instance.RemoteCommerceConfigured;
        bool CanonicalMapAccountCurrent => !UsesCanonicalLobbyProfile ||
            !string.IsNullOrEmpty(GooglePlayShopService.Instance.CommerceAccountId) &&
            CurrentCanonicalLobbyProfile?.UserId=="ugs:"+GooglePlayShopService.Instance.CommerceAccountId;
        bool HasCurrentCanonicalPremiumMap(string id) => CanonicalMapAccountCurrent && GooglePlayShopService.Instance.HasRemoteMap(id);
        internal static bool PremiumMapAccess(bool preview,bool canonical,bool guestOwned,bool remoteOwned) =>
            preview || (canonical?remoteOwned:guestOwned);
        internal static bool GuestMapPurchaseAllowed(bool canonical,bool remoteConfigured) => !canonical && !remoteConfigured;
        RectTransform mapDetail;
        Rect MapGalleryVisibleRect()
        {
            Vector2 lower=ToCanvas(Vector2.zero),upper=ToCanvas(new Vector2(Screen.width,Screen.height));
            return Rect.MinMaxRect(lower.x,upper.y,upper.x,lower.y);
        }
        // Each miniature lives in a collection card; browsing never equips a map.
        void RenderMapGallery(RectTransform parent)
        {
            var commerce=GooglePlayShopService.Instance;
            if(!DevelopmentMapPreviewAllowed && commerce.RemoteCommerceConfigured)_=commerce.PrepareAsync();
            var bounds=MenuRect(new Rect(16,158,508,682+menuExtraHeight),0);
            var viewport=HitArea(parent,"Map gallery viewport",bounds);viewport.GetComponent<Image>().color=Color.clear;
            viewport.gameObject.AddComponent<RectMask2D>();
            var content=Panel(viewport,"Map gallery content",new Rect(0,0,bounds.width,1),Color.clear,false);
            var scroll=viewport.gameObject.AddComponent<MenuCollectionScroll>();scroll.Owner=this;
            scroll.viewport=viewport;scroll.content=content;scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=32;scroll.inertia=true;
            const int columns=3;const float gap=12;
            float width=(bounds.width-(columns-1)*gap)/columns,art=width-16,row=art+94;
#if !ERONYA_BOT_BETA
            row+=28;
#endif
            RectTransform selectedItem=null;
            for(int i=0;i<SelectableStyles.Length;i++)
            {
                var style=SelectableStyles[i];string id=CardTableTheme.MapId(style);bool available=CanSelectTrophyBoard(style),selected=CardTableTheme.Current==style;
                var item=HitArea(content,"Skin "+id,new Rect(i%columns*(width+gap),i/columns*row,width,row-gap));
                var hit=item.gameObject.AddComponent<Button>();hit.targetGraphic=item.GetComponent<Image>();hit.transition=Selectable.Transition.None;
                hit.onClick.AddListener(()=>ShowMapDetail(style));hit.name="map-choice-"+id;
                if(selected)selectedItem=item;
                // Keep the stable cell name as a parent for scroll position and native QA.
                item.name="Skin "+id;
                item.GetComponent<Image>().color=selected?new Color32(250,247,233,255):new Color32(244,245,239,255);
                // Share the character collection's soft contour, without adding another artwork asset.
                var colors=RosterCharacterCard.NameColors(id);
                float bandTop=art+16;
                Panel(item,"Map name band "+id,new Rect(0,bandTop,width,row-gap-bandTop),
                    Color.Lerp(new Color32(231,235,229,255),colors.Background,.3f),false);
                Panel(item,"Map card divider "+id,new Rect(8,bandTop,width-16,1),new Color32(196,205,198,255),false);
                FactionImage(item,CardTableTheme.MiniWorld(style),new Rect(8,8,art,art),"map-miniature-"+id);
                var image=item.Find("map-miniature-"+id).GetComponent<Image>();
                image.gameObject.AddComponent<AbilityAvailabilityVisual>().Configure(()=>CanSelectTrophyBoard(style),artwork:new Graphic[]{image});
                var nameLabel=Label(item,CardTableTheme.Name(style),new Rect(8,bandTop+4,width-16,56),22,new Color32(37,53,59,255),FontStyle.Bold);
                nameLabel.resizeTextForBestFit=true;nameLabel.resizeTextMinSize=18;nameLabel.resizeTextMaxSize=22;
                nameLabel.lineSpacing=1;nameLabel.supportRichText=false;
#if !ERONYA_BOT_BETA
                DrawCosmeticQualityBadge(item,CosmeticQuality.Collector,new Rect(8,bandTop+62,width-16,24),GameText.Spanish);
#endif
                DrawMapGalleryLock(item,id,available,width);
                FactionCardContour.Configure(item,selected?(Color)new Color32(102,171,133,255):new Color32(164,179,169,255),false);
            }
            content.sizeDelta=new Vector2(bounds.width,Mathf.Max(bounds.height,Mathf.CeilToInt(SelectableStyles.Length/3f)*row));
            Canvas.ForceUpdateCanvases();scroll.verticalNormalizedPosition=1;
            float overflow=content.rect.height-viewport.rect.height;
            if(overflow>0)scroll.verticalNormalizedPosition=1-Mathf.Clamp01((-selectedItem.anchoredPosition.y+selectedItem.rect.height-viewport.rect.height)/overflow);
        }
        internal static int MapGalleryColumns(float width,float pixelsPerUnit)=>3;
        void DrawMapGalleryLock(Transform parent,string id,bool available,float cardWidth)
        {
            if(available)return;
            // One neutral silver symbol for every access rule. Requirements and
            // prices remain in the existing detail sheet; browsing never equips.
            var icon=Panel(parent,"Map silver lock "+id,new Rect(cardWidth-50,6,44,44),Color.clear,false)
                .gameObject.AddComponent<MapGallerySilverLock>();
            icon.raycastTarget=false;
        }
        void CloseMapDetail()
        {
            if(mapDetail==null)return;mapDetail.gameObject.SetActive(false);Destroy(mapDetail.gameObject);mapDetail=null;
        }
        void ShowMapDetail(TableStyle style)
        {
            CloseMapDetail();string id=CardTableTheme.MapId(style);bool available=CanSelectTrophyBoard(style);
            var commerce=GooglePlayShopService.Instance;
            if(!DevelopmentMapPreviewAllowed && GuestPremiumMaps.Known(id) && commerce.RemoteCommerceConfigured)_=commerce.PrepareAsync();
            var visible=MapGalleryVisibleRect();mapDetail=Panel(modal,"Map detail shade",visible,new Color(0,0,0,.35f));
            mapDetail.gameObject.AddComponent<Button>().onClick.AddListener(CloseMapDetail);
#if !ERONYA_BOT_BETA
            var frame=MenuRect(new Rect(96,260,348,414),.5f);frame.position-=visible.position;
#else
            var frame=MenuRect(new Rect(96,260,348,386),.5f);frame.position-=visible.position;
#endif
            var box=Panel(mapDetail,"Map detail "+id,frame,new Color32(241,242,237,255));
            box.gameObject.AddComponent<Button>().transition=Selectable.Transition.None;
            DismissOnOutside(box,CloseMapDetail);
            FactionImage(box,CardTableTheme.MiniWorld(style),new Rect(88,12,172,172),"Map detail miniature");
            FitLobbyAmount(Label(box,CardTableTheme.Name(style),new Rect(16,190,316,52),25,new Color32(37,53,59,255),FontStyle.Bold),25);
#if !ERONYA_BOT_BETA
            DrawCosmeticQualityBadge(box,CosmeticQuality.Collector,new Rect(20,246,308,24),GameText.Spanish);
#endif
            string requirement=available?(GameText.Spanish?"DISPONIBLE":"AVAILABLE"):MapGalleryRequirement(style,false);
#if !ERONYA_BOT_BETA
            var label=Label(box,requirement,new Rect(20,276,308,46),18,new Color32(66,78,80,255),FontStyle.Bold);label.name="map-requirement-"+id;
#else
            var label=Label(box,requirement,new Rect(20,248,308,46),18,new Color32(66,78,80,255),FontStyle.Bold);label.name="map-requirement-"+id;
#endif
            label.font=headingFont??font;label.fontStyle=FontStyle.Normal;
            FitLobbyAmount(label,18);
            if(!available && GuestPremiumMaps.Known(id))
            {
#if !ERONYA_BOT_BETA
                var buy=GameButton(box,GuestPremiumMaps.Price.ToString(),new Rect(20,338,308,58),()=>ActOnPremiumMap(style),false,28);
#else
                var buy=GameButton(box,GuestPremiumMaps.Price.ToString(),new Rect(20,310,308,58),()=>ActOnPremiumMap(style),false,28);
#endif
                buy.name="buy-premium-map-"+id;
                SetRect(buy.GetComponentInChildren<Text>().rectTransform,new Rect(8,7,242,44));
                HeaderImage(buy,"saturnken",new Rect(256,7,44,44));
                var service=GooglePlayShopService.Instance;
                if(PremiumMapCanonicalContext)
                {
                    var binding=buy.gameObject.AddComponent<CommerceMapPurchaseView>();
                    binding.Service=service;binding.MapId=id;binding.Purchase=buy.GetComponent<Button>();
                    binding.Caption=buy.GetComponentInChildren<Text>();
                    binding.LocalFunds=guestProfile!=null && guestProfile.FreeBalance(PermanentCurrency.Saturncoins)>=GuestPremiumMaps.Price;
                }
                box.gameObject.AddComponent<StyleSelectorTouchTargets>().Refresh();
                return;
            }
            bool equipped=CardTableTheme.Current==style;
            bool remoteOnly=!DevelopmentMapPreviewAllowed && GuestPremiumMaps.Known(id) && PremiumMapCanonicalContext;
#if !ERONYA_BOT_BETA
            var use=GameButton(box,equipped?"":(GameText.Spanish?"USAR":"USE"),new Rect(38,338,272,58),
#else
            var use=GameButton(box,equipped?"":(GameText.Spanish?"USAR":"USE"),new Rect(38,310,272,58),
#endif
                ()=>{if(remoteOnly)ActOnPremiumMap(style);else SelectTableSkin(style);},false,21);
            if(remoteOnly)
            {
                var binding=use.gameObject.AddComponent<CommerceMapPurchaseView>();
                binding.Service=commerce;binding.MapId=id;binding.Purchase=use.GetComponent<Button>();
                binding.Caption=use.GetComponentInChildren<Text>();
                binding.LocalFunds=guestProfile!=null && guestProfile.FreeBalance(PermanentCurrency.Saturncoins)>=GuestPremiumMaps.Price;
            }
            if(equipped)PixelBorder(use,new Color32(102,171,133,255),2);
            use.name="use-style-"+style;use.GetComponent<Button>().interactable=available;
            box.gameObject.AddComponent<StyleSelectorTouchTargets>().Refresh();
        }
        void ActOnPremiumMap(TableStyle style)
        {
            if(DevelopmentMapPreviewAllowed){SelectTableSkin(style);return;}
            var service=GooglePlayShopService.Instance;
            if(service.RemoteCommerceConfigured && !service.InventoryKnown)
            {
                // A CHECK click only refreshes; a separate confirmation can debit.
                _=service.PrepareAsync();return;
            }
            if(HasCurrentCanonicalPremiumMap(CardTableTheme.MapId(style)))SelectTableSkin(style);
            else CommitPremiumMap(style);
        }
        string PaidMapRequestKey(string id)=>"paid:"+GooglePlayShopService.Instance.CommerceAccountId+":"+id;
        readonly Dictionary<string,string> pendingMapRequests=new Dictionary<string,string>();
        bool mapPurchaseBusy;
        async void CommitPremiumMap(TableStyle style)
        {
            if(mapPurchaseBusy)return;
            var service=GooglePlayShopService.Instance;
            if(DevelopmentMapPreviewAllowed){SelectTableSkin(style);return;}
            if(PremiumMapCanonicalContext && (!service.RemoteCommerceConfigured || !CanonicalMapAccountCurrent))
            {
                ShowLobbyNotice(CardTableTheme.Name(style),GameText.Spanish?"Compra no disponible para esta cuenta.":"Purchase unavailable for this account.");
                return;
            }
            if(service.RemoteCommerceConfigured)
            {
                mapPurchaseBusy=true;
                try
                {
                    // Prepare performs one shared fresh inventory read, including
                    // confirmation with earned local currency; no second GET.
                    var gestureOwner=service.CommerceAccountId;
                    if(string.IsNullOrEmpty(gestureOwner))return;
                    await service.PrepareAsync(forceInventory:true);
                    if(this==null || service.CommerceAccountId!=gestureOwner || !CanonicalMapAccountCurrent)return;
                    string id=CardTableTheme.MapId(style);
                    if(HasCurrentCanonicalPremiumMap(id)){SelectTableSkin(style);return;}
                    // Unknown ownership or a suspended entitlement must never be
                    // interpreted as permission to debit the local wallet again.
                    if(!service.CanPurchaseMapLocally(id))
                    {
                        ShowLobbyNotice(CardTableTheme.Name(style),GameText.Spanish?
                            "No se pudo confirmar la disponibilidad de este mapa. Revisa tu cuenta y conexión.":
                            "We could not confirm this map's availability. Check your account and connection.");
                        return;
                    }
                }
                catch(Exception)
                {
                    if(this!=null)ShowLobbyNotice(CardTableTheme.Name(style),GameText.Spanish?
                        "No se pudo verificar la disponibilidad. No se inició un nuevo cobro.":
                        "Availability could not be verified. No new charge was started.");
                    return;
                }
                finally{mapPurchaseBusy=false;}
            }
            CommitConfirmedPremiumMap(style);
        }
        void CommitConfirmedPremiumMap(TableStyle style)
        {
            if(mapPurchaseBusy)return;
            if(DevelopmentMapPreviewAllowed){SelectTableSkin(style);return;}
            // Configured server commerce owns every map debit, including earned
            // Saturnkens. A local snapshot can never become a spending fallback.
            if(!GuestMapPurchaseAllowed(UsesCanonicalLobbyProfile,GooglePlayShopService.Instance.RemoteCommerceConfigured) || pendingMapRequests.ContainsKey(PaidMapRequestKey(CardTableTheme.MapId(style))) || UsePaidPremiumMapBalance())
            { CommitPaidPremiumMap(style);return; }
            mapPurchaseBusy=true;
            string id=CardTableTheme.MapId(style);
            try
            {
                if(!ReloadGuestAvailability() || !TrophyProfileReady)return;
                if(!pendingMapRequests.TryGetValue(id,out var request))
                {request=Guid.NewGuid().ToString("N");pendingMapRequests.Add(id,request);}
                var result=guestProfileStore.PurchasePremiumMap(request,id,PermanentCurrency.Saturncoins);
                ReloadGuestAvailability();
                pendingMapRequests.Remove(id);
                if(result.Status==GuestMapPurchaseStatus.Purchased || result.Status==GuestMapPurchaseStatus.AlreadyApplied || result.Status==GuestMapPurchaseStatus.AlreadyOwned)
                {CloseMapDetail();ShowTableSkins();ShowMapDetail(style);}
                else ShowLobbyNotice(CardTableTheme.Name(style),result.Status==GuestMapPurchaseStatus.InsufficientFunds?
                    (GameText.Spanish?"Saldo insuficiente.":"Insufficient balance."):
                    (GameText.Spanish?"No se pudo confirmar la compra.":"The purchase could not be confirmed."));
            }
            catch(Exception error) when(VendingStorageError(error))
            {
                var box=LobbyModal("Premium map retry",GameText.Spanish?"COMPRA PENDIENTE":"PURCHASE UNCONFIRMED",270,420,CloseModal);
                LobbyNumber(box,GameText.Spanish?"No pudimos confirmar el guardado. Reintentar comprobará la misma compra.":"We could not confirm the save. Retry checks the same purchase.",new Rect(24,100,444,132),24,LobbyPaper);
                var retry=LobbyButton(box,"Premium map retry same receipt",new Rect(56,270,380,86),()=>CommitPremiumMap(style),true);
                LobbyNumber(retry,GameText.Spanish?"REINTENTAR":"RETRY",new Rect(8,8,364,70),26,LobbyInk);
            }
            finally{mapPurchaseBusy=false;}
        }
        bool UsePaidPremiumMapBalance()
        {
            try { return GooglePlayShopService.Instance.RemoteCommerceConfigured &&
                GooglePlayShopService.Instance.CanSpendPaid(GuestPremiumMaps.Price); }
            catch(Exception error) when(VendingStorageError(error)) { return false; }
        }
        async void CommitPaidPremiumMap(TableStyle style)
        {
            if(mapPurchaseBusy)return;
            var service=GooglePlayShopService.Instance;
            if(!service.RemoteCommerceConfigured || !CanonicalMapAccountCurrent || !service.CanSpendPaid(GuestPremiumMaps.Price))return;
            mapPurchaseBusy=true;
            string id=CardTableTheme.MapId(style), key=PaidMapRequestKey(id);
            try
            {
                if(!pendingMapRequests.TryGetValue(key,out var request))
                {request=Guid.NewGuid().ToString("N");pendingMapRequests.Add(key,request);}
                var result=await service.SpendPaidAsync(request,"map."+id);
                if(result.status!="COMMITTED" && result.status!="ALREADY_APPLIED" && result.status!="ALREADY_OWNED")
                    throw new InvalidOperationException("Commerce result unavailable.");
                pendingMapRequests.Remove(key);
                CloseMapDetail();ShowTableSkins();ShowMapDetail(style);
            }
            catch(Exception)
            {
                // Preserve the same receipt on ambiguous failures. The server's unique
                // entitlement also prevents a second debit after an application restart.
                ShowLobbyNotice(CardTableTheme.Name(style),GameText.Spanish?
                    "No se pudo confirmar. Actualiza la tienda y vuelve a comprobar la misma compra.":
                    "Could not confirm. Refresh the shop and check the same purchase again.");
            }
            finally{mapPurchaseBusy=false;}
        }
        string MapGalleryRequirement(TableStyle style,bool available)
        {
            if(available)return "";
            if(CardTableTheme.MapId(style)=="classic")return GameText.Spanish?"PRIMERA SEMANA · DÍA 7":"FIRST WEEK · DAY 7";
            var threshold=TrophyBoardThreshold(style);
            if(GuestPremiumMaps.Known(CardTableTheme.MapId(style)))
                return GameText.Spanish?"EXCLUSIVO":"EXCLUSIVE";
            if(!threshold.HasValue)
                return GameText.Spanish?"Requisitos por definir":"Requirements to be defined";
            if(!TrophyProfileReady)return GameText.Spanish?"Progreso no disponible":"Progress unavailable";
            return LobbyAccountSummary.Number(threshold.Value)+(GameText.Spanish?" COPAS":" TROPHIES");
        }
    }

    // Map-only graphic: all locked maps use the same silver body and shackle.
    // It is vector UI, introduces no artwork asset and never intercepts a tap.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MapGallerySilverLock : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var outline=new Color32(53,64,74,255);
            var silver=new Color32(194,204,215,255);
            var shine=new Color32(239,244,249,255);
            void Plate(float x,float y,float w,float h,float radius,Color fill,Color highlight)
                =>LobbyControlFace.Round(mesh,new Rect(x,y,w,h),radius,fill,highlight);
            Plate(15,26,34,31,14,outline,outline);
            Plate(19,29,26,24,11,silver,shine);
            Plate(24,27,16,20,7,outline,outline);
            Plate(8,6,48,31,8,outline,outline);
            Plate(12,10,40,23,5,silver,shine);
            Plate(29,16,6,11,3,outline,outline);
            Rect rect=rectTransform.rect;float scale=Mathf.Min(rect.width,rect.height)/64f;
            var vertex=new UIVertex();
            for(int i=0;i<mesh.currentVertCount;i++)
            {
                mesh.PopulateUIVertex(ref vertex,i);
                vertex.position=(Vector3)rect.center+(vertex.position-new Vector3(32,32))*scale;
                mesh.SetUIVertex(vertex,i);
            }
        }
    }

    // Continue covering the physical display when a desktop window or canvas scale changes.
    public sealed class MapGalleryBackdrop : MonoBehaviour
    {
        RectTransform lastParent;
        Matrix4x4 lastParentMatrix;
        Rect lastParentRect,lastBounds;
        int lastWidth,lastHeight;
        bool layoutKnown;
        void OnEnable(){layoutKnown=false;}
        void LateUpdate()
        {
            var rect=(RectTransform)transform;var parent=rect.parent as RectTransform;
            if(parent==null){layoutKnown=false;return;}
            var matrix=parent.localToWorldMatrix;var parentRect=parent.rect;
            int width=Screen.width,height=Screen.height;
            // Exact geometry keys also observe safe-area/scale changes and every
            // moving swipe frame. Do not use hasChanged: other views share it.
            if(layoutKnown&&lastParent==parent&&lastWidth==width&&lastHeight==height&&
                lastParentRect.Equals(parentRect)&&lastParentMatrix.Equals(matrix))return;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,Vector2.zero,null,out var lower);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,new Vector2(width,height),null,out var upper);
            var bounds=new Rect(lower.x-parentRect.xMin,parentRect.yMax-upper.y,upper.x-lower.x,upper.y-lower.y);
            if(!layoutKnown||!lastBounds.Equals(bounds))LocalGameUI.SetRect(rect,bounds);
            lastParent=parent;lastParentMatrix=matrix;lastParentRect=parentRect;
            lastWidth=width;lastHeight=height;lastBounds=bounds;layoutKnown=true;
        }
    }
}
