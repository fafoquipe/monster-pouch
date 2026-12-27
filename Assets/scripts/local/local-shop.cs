using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        readonly Dictionary<string,GuestShopRequest> pendingShopRequests=new Dictionary<string,GuestShopRequest>(StringComparer.Ordinal);
        bool shopBusy;
        internal static GuestShopCatalogue ShopCatalogueOverride {get;set;}
        GuestShopCatalogue LoadShopCatalogue()
        {
            var config=ShopCatalogueOverride??GuestEconomyConfig.LoadDefault().CreateShopCatalogue(Match.Config);
            if(config==null||!config.EnabledForLocalPlay)throw new InvalidDataException("Shop catalogue is unavailable.");
            config.Validate(Match.Config);return config.Snapshot();
        }
        int shopSection;
        readonly Dictionary<string,float> shopScrollOffsets=new Dictionary<string,float>(StringComparer.Ordinal);
        static readonly Color ShopDark=new Color32(22,26,33,255);
        static readonly Color ShopCard=new Color32(43,49,59,255);
        static readonly Color ShopMuted=new Color32(178,189,197,255);
        void RenderShopRoom() => RenderShopRoomCore(false);
        void ShopHeading(float top)
        {
            // The sign has transparent margins above and below its 4:1 silhouette.
            var sign=Panel(page,"Shop awning",new Rect(102,top,336,84),Color.clear,false);
            var sprite=Resources.Load<Sprite>("MonsterPouch/UI/Lobby/shop-toy-awning");
            Image(sign,sprite,new Rect(0,-14,336,112));
            var title=LobbyNumber(sign,GameText.Spanish?"TIENDA":"SHOP",new Rect(42,34,252,42),32,sprite!=null?LobbyInk:LobbyPaper);
            title.name="Shop title";FitLobbyAmount(title,32,24);
        }
        Text ShopBalance(PermanentCurrency currency,long value,int index,float top,bool canonical)
        {
            var balance=BluePanel(page,"Shop wallet "+currency,new Rect(24+index*166,top,160,66),new Color32(34,40,48,255));
            HeaderImage(balance,VendingCurrencyIcon(currency),new Rect(63,3,34,34));
            // Fit in thirds of a canvas unit so a refreshed, grouped Int64 still
            // gets one complete line. The top-left pivot keeps the inset fixed.
            const int precision=3;
            var amount=LobbyNumber(balance,LobbyAccountSummary.Number(value),new Rect(4,37,152*precision,26*precision),22*precision,LobbyPaper);
            amount.name=canonical?"Canonical shop amount "+index:"Shop wallet amount "+currency;
            amount.rectTransform.localScale=Vector3.one/precision;
            FitLobbyAmount(amount,22*precision,10*precision);
            return amount;
        }
        void RenderShopRoomCore(bool canonical)
        {
            if(canonical)PrepareCanonicalShopPage();
            Backdrop(homeBackground);
            ShadeBriefScenery();
            float top=LobbyTop+6;
            ShopHeading(top);
            try
            {
                if(!canonical)
                {
                    ReadLobbyDailyGifts();
                    if(dailyGiftError!=null||guestProfileStore==null||guestProfile==null)throw new InvalidDataException("Shop wallet is unavailable.");
                }
                var serverProfile=canonical?CurrentCanonicalLobbyProfile:null;
                if(canonical&&serverProfile==null)throw new InvalidDataException("Shop account is unavailable.");
                long Balance(PermanentCurrency currency)=>canonical?
                    (currency==PermanentCurrency.Earthcoins?serverProfile.Earthkens:currency==PermanentCurrency.Suncoins?serverProfile.Sunkens:serverProfile.EarnedSaturnkens):guestProfile.FreeBalance(currency);
                if(canonical)canonicalShopAmounts=new Text[3];
                var config=LoadShopCatalogue();
                var currencies=new[]{PermanentCurrency.Earthcoins,PermanentCurrency.Suncoins,PermanentCurrency.Saturncoins};
                for(int i=0;i<currencies.Length;i++)
                {
                    var amount=ShopBalance(currencies[i],Balance(currencies[i]),i,top+92,canonical);
                    if(canonical)canonicalShopAmounts[i]=amount;
                }
                float tabsTop=top+168;
                string[] tabs=GameText.Spanish?new[]{"MÁQUINAS","ESTUCHES","RECURSOS"}:new[]{"MACHINES","CASES","RESOURCES"};
                for(int i=0;i<tabs.Length;i++)
                {
                    int selected=i;
                    var tab=ShopButton(page,"Shop tab "+i,new Rect(24+i*166,tabsTop,160,48),()=>{shopSection=selected;RenderPage();},shopSection==i);
                    FitLobbyAmount(LobbyNumber(tab,tabs[i],new Rect(4,4,152,40),18,LobbyPaper),18);
                }
                var offers=config.Offers.Where(o=>shopSection==0?o.Kind==GuestShopOfferKind.FactionMachine:
                    shopSection==1?o.Kind==GuestShopOfferKind.FactionCase:o.Kind==GuestShopOfferKind.ResourcePack).ToArray();
                // Only resource packs show prices on cards. Case layout is independent of cost.
                bool wide=false;
                if(shopSection==2)
                {
                    using var amountMeasure=new TextGenerator();
                    wide=offers.Any(o=>ShopNeedsWideCardMeasured(o,amountMeasure));
                }
                int columns=wide?1:2;
                float viewportTop=tabsTop+62+(canonical?52:0);
                float visibleHeight=Mathf.Max(1,LobbyFooterTop-viewportTop-8);
                float rowHeight=shopSection!=2?296:wide?436:366;
                float productsTop=Mathf.CeilToInt(offers.Length/(float)columns)*rowHeight;
                bool showPremium=shopSection==2;
#if ERONYA_BOT_BETA
                showPremium=false;
#endif
                float height=Mathf.Max(visibleHeight,productsTop+(showPremium?570:0));
                VendingScroll(page,"Shop",new Rect(24,viewportTop,492,visibleHeight),out var content,height);
                var pending=!canonical&&shopSection==0?(ReadShopMachineUnlocks(guestProfile.ProfileId).Pending??new List<string>()):new List<string>();
                int firstPending=Array.FindIndex(offers,o=>pending.Contains(o.Id));
                string scrollKey=(canonical?serverProfile.UserId:guestProfile.ProfileId)+":"+shopSection;
                float restoreOffset;
                // Reveal the newly available cabinet even when its row starts below the fold.
                if(firstPending>=0)content.anchoredPosition=new Vector2(0,Mathf.Clamp((firstPending/columns)*rowHeight,0,height-visibleHeight));
                else if(shopScrollOffsets.TryGetValue(scrollKey,out restoreOffset))
                    content.anchoredPosition=new Vector2(0,Mathf.Clamp(restoreOffset,0,height-visibleHeight));
                shopScrollOffsets[scrollKey]=content.anchoredPosition.y;
                var shopScroll=content.GetComponentInParent<ScrollRect>();
                shopScroll.onValueChanged.AddListener(_=>shopScrollOffsets[scrollKey]=content.anchoredPosition.y);
#if ERONYA_BOT_BETA
                for(int i=0;i<offers.Length;i++)ShopProductCard(content,config,offers[i],i,pending.Contains(offers[i].Id),wide,canonical);
#else
                var quotes=canonical?null:guestProfileStore.PreviewShopBatch(Match.Config,config,
                    offers.Select(o=>o.Id).ToArray(),PouchRoomConfiguration());
                for(int i=0;i<offers.Length;i++)ShopProductCard(content,config,offers[i],i,pending.Contains(offers[i].Id),wide,canonical,quotes?[i]);
#endif
                if(showPremium)ShopPremiumProducts(content,productsTop);
                if(canonical)BeginCanonicalShopPage(tabsTop+54);
            }
            catch(Exception error) when(VendingStorageError(error))
            {
                LobbyNumber(page,GameText.Spanish?"No se pudo cargar la tienda. Tus recursos se conservan.":"The shop could not load. Your resources are preserved.",new Rect(42,300,456,170),26,LobbyPaper);
            }
        }
        RectTransform ShopButton(Transform parent,string name,Rect bounds,Action action,bool selected=false)
        {
            var button=LobbyButton(parent,name,bounds,action);
            var face=button.GetComponent<LobbyControlFace>();face.Fill=selected?new Color32(90,106,112,255):new Color32(51,62,70,255);
            face.Edge=new Color32(25,31,38,255);face.Shine=new Color32(123,137,141,255);
            return button;
        }
        bool ShopNeedsWideCard(GuestShopOffer offer)
        {
            using(var measure=new TextGenerator())return ShopNeedsWideCardMeasured(offer,measure);
        }
        bool ShopNeedsWideCardMeasured(GuestShopOffer offer,TextGenerator measure)
        {
            if(offer.Kind==GuestShopOfferKind.FactionMachine)return false;
            if(!LobbyMeasuredLineFits(measure,font,offer.SaturnCost.ToString(CultureInfo.InvariantCulture),113,18))return true;
            return offer.Kind==GuestShopOfferKind.FactionCase&&
                (!LobbyMeasuredLineFits(measure,font,offer.EarthCost.ToString(CultureInfo.InvariantCulture),65,18)||
                 !LobbyMeasuredLineFits(measure,font,offer.SunCost.ToString(CultureInfo.InvariantCulture),55,18));
        }
#if ERONYA_BOT_BETA
        void ShopProductCard(Transform parent,GuestShopCatalogue catalogue,GuestShopOffer offer,int index,bool pendingReveal=false,bool wide=false,bool canonical=false)
#else
        void ShopProductCard(Transform parent,GuestShopCatalogue catalogue,GuestShopOffer offer,int index,bool pendingReveal=false,bool wide=false,bool canonical=false,GuestShopQuote previewQuote=null)
#endif
        {
            // Canonical cards are presentation only: no PreviewShop, eligibility/pity guess or per-card RPC.
#if ERONYA_BOT_BETA
            var quote=canonical?null:guestProfileStore.PreviewShop(Match.Config,catalogue,offer.Id,PouchRoomConfiguration());
#else
            var quote=canonical?null:previewQuote??guestProfileStore.PreviewShop(Match.Config,catalogue,offer.Id,PouchRoomConfiguration());
#endif
            bool machine=offer.Kind==GuestShopOfferKind.FactionMachine;
            bool faction=machine||offer.Kind==GuestShopOfferKind.FactionCase;
            bool locked=canonical?CurrentCanonicalLobbyProfile.HighestTrophies<offer.RequiredTrophies:quote.Status==GuestShopStatus.Locked;
            float cardWidth=wide?492:240;
            var card=BluePanel(parent,"Shop offer "+offer.Id,new Rect(wide?0:(index%2)*252,(wide?index:index/2)*(faction?296:wide?436:366),cardWidth,faction?284:wide?424:354),ShopCard);
            var art=BluePanel(card,"Shop product artwork",new Rect((cardWidth-224)*.5f,8,224,220),new Color32(63,76,82,255));
            art.gameObject.AddComponent<RectMask2D>();
            if(faction)
            {
                if(machine)
                {
                    bool reveal=!locked&&pendingReveal;
                    var cabinet=ShopMachineImage(art,offer,new Rect(20,8,184,210),locked||reveal);
                    if(locked&&cabinet!=null)ShopMachineChains(cabinet,offer,new Rect(0,0,cabinet.sizeDelta.x,cabinet.sizeDelta.y));
                    else if(reveal&&cabinet!=null)PlayShopMachineUnlock(cabinet,offer);
                }
                else Image(art,CaseArtwork(GuestPouchKind.Faction,offer.WorldId,null),new Rect(28,24,168,172),locked?new Color32(99,108,120,255):Color.white);
                if(locked&&!machine)LobbyLock(art,new Rect(86,82,52,60));
            }
            else
            {
                HeaderImage(art,VendingCurrencyIcon(offer.Resources[0].Currency),new Rect(60,48,104,104));
                FitLobbyAmount(LobbyNumber(art,offer.Resources[0].Amount.ToString(CultureInfo.InvariantCulture),new Rect(6,162,212,42),30,LobbyPaper),30);
            }
            if(machine&&!locked&&quote!=null)
            {
                var cycle=HudPlate(card,"Shop machine cycle badge",new Rect(174,14,52,26),ShopDark,6);
                LobbyNumber(cycle,quote.MachineAttemptsInCycle+"/5",new Rect(2,1,48,24),14,LobbyPaper).name="Shop machine cycle "+offer.Id;
            }
            if(!faction)FitLobbyAmount(LobbyNumber(card,ShopOfferName(offer),new Rect(8,232,cardWidth-16,40),19,LobbyPaper),19);
            var view=ShopButton(card,"Shop inspect "+offer.Id,new Rect(8,faction?232:wide?372:304,cardWidth-16,44),()=>
            {if(canonical)InspectCanonicalShopOffer(offer.Id);else if(locked)ShowShopUnlockToast(offer.RequiredTrophies);else ShowShopOffer(offer.Id);});
            var inspect=view.GetComponent<Button>();
            inspect.interactable=canonical||quote.Status==GuestShopStatus.Ready||locked;
            if(canonical)canonicalShopInspectButtons.Add(inspect);
            if(locked)
            {
                LobbyLock(view,new Rect(faction?18:(cardWidth-42)*.5f,8,26,28));
                if(faction)LobbyNumber(view,GameText.Spanish?"COMPRAR":"BUY",new Rect(48,6,164,32),18,LobbyPaper);
                var hit=HitArea(art,"Shop locked machine tap",new Rect(0,0,224,220));
                var lockedTap=hit.gameObject.AddComponent<Button>();
                lockedTap.onClick.AddListener(()=>{if(canonical)InspectCanonicalShopOffer(offer.Id);else ShowShopUnlockToast(offer.RequiredTrophies);});
                if(canonical)canonicalShopInspectButtons.Add(lockedTap);
            }
            else if(machine&&quote!=null&&quote.Status==GuestShopStatus.NoEligibleCharacters)
                LobbyNumber(view,GameText.Spanish?"COMPLETA":"COMPLETE",new Rect(4,6,216,32),17,ShopMuted);
            else if(faction)LobbyNumber(view,GameText.Spanish?"COMPRAR":"BUY",new Rect(4,6,216,32),18,inspect.interactable?LobbyPaper:ShopMuted);
            else ShopCurrencyAmount(view,PermanentCurrency.Saturncoins,offer.SaturnCost,wide?new Rect(12,6,cardWidth-40,32):new Rect(68,6,150,32),LobbyPaper);
        }
        void ShopPremiumProducts(Transform content,float top)
        {
            var service=GooglePlayShopService.Instance;
            var panel=BluePanel(content,"Shop Saturn real money",new Rect(0,top,492,554),ShopCard);
            LobbyNumber(panel,"SATURNKENS",new Rect(16,10,460,42),25,LobbyPaper);
            var paid=LobbyNumber(panel,"",new Rect(16,52,460,30),19,LobbyPaper);
            paid.name="Shop paid Saturn balance";FitLobbyAmount(paid,19);
            LobbyNumber(panel,GameText.Spanish?"Ganados arriba · Comprados: mapas compatibles":"Earned above · Purchased: compatible maps only",
                new Rect(16,84,460,44),16,ShopMuted).name="Shop paid balance scope";
            var balanceObserver=panel.gameObject.AddComponent<CommerceMapPurchaseView>();
            balanceObserver.Service=service;balanceObserver.PaidBalance=paid;
            var asset=Resources.Load<TextAsset>("MonsterPouch/Economy/SaturnProducts");
            var products=JsonUtility.FromJson<ShopSaturnProductCatalogue>(asset.text);products.Validate();
            for(int i=0;i<products.Products.Length;i++)
            {
                var product=products.Products[i];
                var card=BluePanel(panel,"Play product "+product.ProductId,new Rect(12+(i%2)*240,140+(i/2)*164,228,154),new Color32(36,45,55,255));
                ShopCurrencyAmount(card,PermanentCurrency.Saturncoins,product.Saturnkens,new Rect(8,16,212,48),LobbyPaper);
                var buy=ShopButton(card,"Buy "+product.ProductId,new Rect(8,88,212,54),()=>ConfirmEconomyIap(product.ProductId),true);
                var price=LobbyNumber(buy,"",new Rect(4,4,204,46),20,LobbyPaper);
                FitLobbyAmount(price,20);
                var binding=card.gameObject.AddComponent<ShopPurchaseView>();binding.Service=service;binding.ProductId=product.ProductId;
                binding.Price=price;binding.Purchase=buy.GetComponent<Button>();
            }
            var status=LobbyNumber(panel,"",new Rect(16,472,460,48),18,ShopMuted);
            FitLobbyAmount(status,18);
            var observer=panel.gameObject.AddComponent<ShopPurchaseView>();observer.Service=service;observer.Status=status;observer.StatusText=PurchaseStatusText;
            var retry=ShopButton(panel,"Refresh Google Play purchases",new Rect(128,520,236,30),()=>{_=service.PrepareAsync(forceInventory:true);});
            LobbyNumber(retry,GameText.Spanish?"ACTUALIZAR":"REFRESH",new Rect(4,2,228,26),16,LobbyPaper);
            _=service.PrepareAsync();
        }

        static string ShopOfferName(GuestShopOffer offer)=>(offer.Kind==GuestShopOfferKind.FactionMachine||offer.Kind==GuestShopOfferKind.FactionCase)?
            BriefCollectionFilter.Label(offer.WorldId,GameText.Spanish):(GameText.Spanish?"RECURSOS":"RESOURCES");
        RectTransform ShopMachineImage(Transform parent,GuestShopOffer offer,Rect bounds,bool locked=false)
        {
            var sprite=Resources.Load<Sprite>("MonsterPouch/Vending/Factions/"+offer.WorldId)??
                CaseArtwork(GuestPouchKind.Faction,offer.WorldId,null);
            if(sprite==null)return null;
            float scale=Mathf.Min(bounds.width/sprite.rect.width,bounds.height/sprite.rect.height);
            var size=sprite.rect.size*scale;
            var cabinet=Panel(parent,"Shop machine art "+offer.WorldId,
                new Rect(bounds.x+(bounds.width-size.x)*.5f,bounds.y+(bounds.height-size.y)*.5f,size.x,size.y),Color.clear,false);
            var image=cabinet.gameObject.AddComponent<Image>();image.sprite=sprite;image.preserveAspect=true;image.raycastTarget=false;
            image.color=locked?new Color32(99,108,120,255):Color.white;
            // Wraps disappear behind the cabinet silhouette, not at the edges of its card.
            if(locked)cabinet.gameObject.AddComponent<Mask>().showMaskGraphic=true;
            return cabinet;
        }
        // Only presentation: costs and odds continue to come from the existing quote/rules.
        void ShopCurrencyAmount(Transform parent,PermanentCurrency currency,long amount,Rect bounds,Color color)
        {
            float size=Mathf.Min(38,bounds.height);
            HeaderImage(parent,VendingCurrencyIcon(currency),new Rect(bounds.x,bounds.y+(bounds.height-size)/2,size,size));
            var label=LobbyNumber(parent,amount.ToString(CultureInfo.InvariantCulture),new Rect(bounds.x+size+5,bounds.y,bounds.width-size-5,bounds.height),bounds.height<36?18:21,color,TextAnchor.MiddleLeft);
            label.name="Shop price "+currency;FitLobbyAmount(label,bounds.height<36?18:21);
        }
        void ShopSoftPrice(Transform parent,GuestShopOffer offer,Rect bounds,Color color)
        {
            if(bounds.height>60)
            {
                ShopCurrencyAmount(parent,PermanentCurrency.Earthcoins,offer.EarthCost,new Rect(bounds.x,bounds.y,bounds.width,40),color);
                LobbyNumber(parent,"+",new Rect(bounds.x,bounds.y+44,24,40),20,color);
                ShopCurrencyAmount(parent,PermanentCurrency.Suncoins,offer.SunCost,new Rect(bounds.x+28,bounds.y+44,bounds.width-28,40),color);
                return;
            }
            float width=(bounds.width-20)/2;
            ShopCurrencyAmount(parent,PermanentCurrency.Earthcoins,offer.EarthCost,new Rect(bounds.x,bounds.y,width,bounds.height),color);
            LobbyNumber(parent,"+",new Rect(bounds.x+width,bounds.y,20,bounds.height),20,color);
            ShopCurrencyAmount(parent,PermanentCurrency.Suncoins,offer.SunCost,new Rect(bounds.x+width+20,bounds.y,width,bounds.height),color);
        }
        void ShowShopOffer(string offerId)
        {
            try
            {
                var catalogue=LoadShopCatalogue();var quote=guestProfileStore.PreviewShop(Match.Config,catalogue,offerId,PouchRoomConfiguration());
                if(quote.Status!=GuestShopStatus.Ready){ShowShopMessage(ShopStatusText(quote.Status));return;}
                DrawShopOfferSnapshot(quote,()=>ShowShopOdds(quote.Offer.Id),
                    (box,payment,top)=>ShopBuyButton(box,catalogue,quote,payment,top),CloseModal);
            }
            catch(Exception error) when(VendingStorageError(error)){ShowShopMessage(GameText.Spanish?"No se pudo preparar la compra.":"The purchase could not be prepared.");}
        }
        void ShowShopOdds(string offerId)
        {
            try
            {
                var catalogue=LoadShopCatalogue();var quote=guestProfileStore.PreviewShop(Match.Config,catalogue,offerId,PouchRoomConfiguration());
                if(quote.Status!=GuestShopStatus.Ready){ShowShopMessage(ShopStatusText(quote.Status));return;}
                DrawShopOddsSnapshot(quote,()=>ShowShopOffer(offerId));
            }
            catch(Exception error) when(VendingStorageError(error)){ShowShopMessage(GameText.Spanish?"No se pudieron leer los premios.":"The rewards could not be read.");}
        }
        // Shared drawing only; callers choose the validated quote and explicit purchase route.
        void DrawShopOfferSnapshot(GuestShopQuote quote,Action odds,Action<RectTransform,GuestShopPayment,float> buy,Action close,bool canonical=false)
        {
            var offer=quote.Offer;
            var box=LobbyModal("Shop confirmation "+offer.Id,ShopOfferName(offer),64,832,close);
            bool machine=offer.Kind==GuestShopOfferKind.FactionMachine;
            bool faction=machine||offer.Kind==GuestShopOfferKind.FactionCase;
            if(machine)ShopMachineImage(box,offer,new Rect(96,88,300,360));
            else if(faction)Image(box,CaseArtwork(GuestPouchKind.Faction,offer.WorldId,null),new Rect(96,122,300,300));
            else
            {
                HeaderImage(box,VendingCurrencyIcon(offer.Resources[0].Currency),new Rect(166,154,160,160));
                LobbyNumber(box,offer.Resources[0].Amount.ToString(CultureInfo.InvariantCulture),new Rect(96,330,300,66),42,LobbyPaper);
            }
            var info=LobbyButton(box,"Shop odds info",new Rect(408,92,60,60),odds,true);
            LobbyNumber(info,"i",new Rect(6,4,48,50),31,LobbyInk);
            if(machine)LobbyNumber(box,(canonical?(GameText.Spanish?"Intentos: ":"Attempts: ")+quote.MachineAttemptsInCycle:quote.MachineAttemptsInCycle+" / 5")+" · "+(GameText.Spanish?"Personaje garantizado en ":"Character guaranteed in ")+quote.DrawsUntilGuaranteedCharacter+
                (GameText.Spanish?(quote.DrawsUntilGuaranteedCharacter==1?" extracción":" extracciones"):(quote.DrawsUntilGuaranteedCharacter==1?" draw":" draws")),new Rect(24,444,444,78),19,ShopMuted);
            if(offer.Kind==GuestShopOfferKind.FactionCase&&!quote.PoolExhausted)
                LobbyNumber(box,GameText.Spanish?"ELIGE UNA OPCIÓN DE PAGO":"CHOOSE ONE PAYMENT OPTION",new Rect(24,452,444,38),17,ShopMuted);
            if(offer.Kind==GuestShopOfferKind.FactionCase&&quote.PoolExhausted)
                LobbyNumber(box,GameText.Spanish?"Colección completa: este estuche sólo dará recursos.":"Collection complete: this case will only give resources.",new Rect(24,438,444,56),19,ShopMuted).name="Shop completed faction notice";
            if(machine)buy(box,GuestShopPayment.EarthAndSun,550);
            if(offer.Kind==GuestShopOfferKind.FactionCase)
            {
                buy(box,GuestShopPayment.Earth,500);
                buy(box,GuestShopPayment.Sun,610);
            }
            buy(box,GuestShopPayment.Saturn,offer.Kind==GuestShopOfferKind.FactionCase?720:machine?(ShopNeedsTallCombinedPrice(offer)?718:674):550);
        }
        void DrawShopOddsSnapshot(GuestShopQuote quote,Action backAction,bool canonical=false)
        {
            var box=LobbyModal("Shop odds "+quote.Offer.Id,GameText.Spanish?"PREMIOS":"REWARDS",64,832,backAction);
            var nominal=CompleteEconomyAmountRows(quote.Offer.EconomyTable,quote.NominalOdds);
            var effective=CompleteEconomyAmountRows(quote.Offer.EconomyTable,quote.Odds);
            VendingScroll(box,"Shop odds rows",new Rect(18,94,456,602),out var content,EconomyOddsHeight(nominal,effective));
            decimal next=quote.Odds.Where(r=>!string.IsNullOrEmpty(r.CharacterId)).Sum(r=>r.Percentage);
            decimal ordinary=(quote.Offer.EconomyTable?.CharacterBasisPoints??quote.Offer.CharacterChanceBasisPoints)/100m;
            DrawEconomyOdds(content,nominal,effective,
                quote.Offer.Kind==GuestShopOfferKind.FactionMachine&&canonical?
                (GameText.Spanish?"Próxima: personaje ":"Next: character ")+CasePercent(next)+"\n"+
                    (GameText.Spanish?"Personaje garantizado en ":"Character guaranteed in ")+quote.DrawsUntilGuaranteedCharacter+
                    (GameText.Spanish?(quote.DrawsUntilGuaranteedCharacter==1?" extracción":" extracciones"):(quote.DrawsUntilGuaranteedCharacter==1?" draw":" draws")):
                quote.Offer.Kind==GuestShopOfferKind.FactionMachine?
                quote.MachineAttemptsInCycle+" / 5 · "+(GameText.Spanish?"Próxima: personaje ":"Next: character ")+CasePercent(next)+
                    (GameText.Spanish?"\nQuinta: 100% · media del ciclo: ":"\nFifth: 100% · cycle average: ")+CasePercent((4*ordinary+100)/5):
                    (GameText.Spanish?"Las categorías agotadas se convierten en EK o SK.":"Exhausted categories convert into EK or SK."));
            var back=LobbyButton(box,"Shop odds back",new Rect(60,724,372,76),backAction,true);
            LobbyNumber(back,GameText.Spanish?"VOLVER":"BACK",new Rect(8,8,356,60),25,LobbyInk);
        }
        void ShopOddsCard(Transform parent,int index,string name,PermanentCurrency? currency,long amount,decimal percentage)
        {
            var card=BluePanel(parent,name,new Rect((index%2)*230,(index/2)*184,220,174),new Color(.055f,.13f,.2f,.98f));
            if(currency.HasValue)
            {
                HeaderImage(card,VendingCurrencyIcon(currency.Value),new Rect(75,12,70,70));
                FitLobbyAmount(LobbyNumber(card,amount.ToString(CultureInfo.InvariantCulture),new Rect(8,86,204,38),26,LobbyPaper),26);
            }
            else
            {
                // Generic category only; never reveal any character identity, portrait or silhouette.
                LobbyNumber(card,"?",new Rect(70,8,80,70),50,LobbyGold);
                LobbyNumber(card,GameText.Spanish?"PERSONAJE NUEVO":"NEW CHARACTER",new Rect(8,80,204,48),19,LobbyPaper);
            }
            LobbyNumber(card,CasePercent(percentage),new Rect(12,132,196,30),17,LobbyPaper).name="Shop odds percentage";
        }
        bool ShopNeedsTallCombinedPrice(GuestShopOffer offer)=>
            !LobbySingleLineFits(font,offer.EarthCost.ToString(CultureInfo.InvariantCulture),97,18)||
            !LobbySingleLineFits(font,offer.SunCost.ToString(CultureInfo.InvariantCulture),97,18);
        void ShopBuyButton(RectTransform box,GuestShopCatalogue catalogue,GuestShopQuote quote,GuestShopPayment payment,float top)
        {
            bool enough=GuestShopRules.Costs(quote.Offer,payment).All(c=>guestProfile.FreeBalance(c.Currency)>=c.Amount);
            bool tall=payment==GuestShopPayment.EarthAndSun&&ShopNeedsTallCombinedPrice(quote.Offer);
            var buy=ShopButton(box,"Shop buy "+payment,new Rect(24,top,444,tall?140:96),()=>CommitShop(catalogue,quote,payment),true);
            buy.GetComponent<Button>().interactable=enough&&!shopBusy;
            LobbyNumber(buy,enough?(GameText.Spanish?"CONFIRMAR COMPRA":"CONFIRM PURCHASE"):(GameText.Spanish?"RECURSOS INSUFICIENTES":"INSUFFICIENT RESOURCES"),new Rect(8,4,428,36),enough?23:19,LobbyPaper);
            ShopPaymentPrice(buy,quote.Offer,payment,tall);
        }
        void ShopPaymentPrice(RectTransform buy,GuestShopOffer offer,GuestShopPayment payment,bool tall)
        {
            if(payment==GuestShopPayment.EarthAndSun)
            {
                ShopSoftPrice(buy,offer,tall?new Rect(12,46,420,84):new Rect(72,46,300,42),LobbyPaper);
                return;
            }
            var cost=GuestShopRules.Costs(offer,payment)[0];
            ShopCurrencyAmount(buy,cost.Currency,cost.Amount,new Rect(12,46,420,42),LobbyPaper);
        }
        void CommitShop(GuestShopCatalogue catalogue,GuestShopQuote quote,GuestShopPayment payment)
        {
            if(shopBusy)return;shopBusy=true;
            if(modal!=null)foreach(var button in modal.GetComponentsInChildren<Button>())button.interactable=false;
            string key=quote.Offer.Id+":"+payment;
            try
            {
                if(!pendingShopRequests.TryGetValue(key,out var request))
                {request=quote.Request(Guid.NewGuid().ToString("N"),payment);pendingShopRequests.Add(key,request);}
                var result=guestProfileStore.PurchaseShop(Match.Config,catalogue,request,PouchRoomConfiguration());
                if(result.Status==GuestShopStatus.Committed||result.Status==GuestShopStatus.AlreadyApplied)
                {
                    guestProfile=result.Profile;pendingShopRequests.Remove(key);RefreshDeckAvailability();RenderPage();
#if ERONYA_BOT_BETA
                    if(result.Receipt.ShopReceipt.Offer.Kind==GuestShopOfferKind.FactionMachine||result.Receipt.ShopReceipt.Offer.Kind==GuestShopOfferKind.FactionCase)
                        ShowPurchasedFactionCase(result.Receipt.ShopReceipt.Offer.WorldId,()=>ShowShopReward(result.Receipt));
                    else ShowShopReward(result.Receipt);
#else
                    void RevealPurchase()
                    {
                        ShowShopReward(result.Receipt);
                        if(result.Status==GuestShopStatus.Committed)CelebrateNewCharacter(result.Receipt.ShopReceipt.CharacterId);
                    }
                    if(result.Receipt.ShopReceipt.Offer.Kind==GuestShopOfferKind.FactionMachine||result.Receipt.ShopReceipt.Offer.Kind==GuestShopOfferKind.FactionCase)
                        ShowPurchasedFactionCase(result.Receipt.ShopReceipt.Offer.WorldId,RevealPurchase);
                    else RevealPurchase();
#endif
                }
                else
                {pendingShopRequests.Remove(key);ShowShopMessage(ShopStatusText(result.Status));}
            }
            catch(Exception error) when(VendingStorageError(error))
            {
                // The identity survives an ambiguous I/O result. Retry asks the store for that same receipt.
                var box=LobbyModal("Shop retry",GameText.Spanish?"COMPRA PENDIENTE":"PURCHASE UNCONFIRMED",270,420,CloseModal);
                LobbyNumber(box,GameText.Spanish?"No pudimos confirmar el guardado. Reintentar comprobará la misma compra.":"We could not confirm the save. Retry checks the same purchase.",new Rect(24,100,444,132),24,LobbyPaper);
                var retry=LobbyButton(box,"Shop retry same receipt",new Rect(56,270,380,86),()=>CommitShop(catalogue,quote,payment),true);
                LobbyNumber(retry,GameText.Spanish?"REINTENTAR":"RETRY",new Rect(8,8,364,70),26,LobbyInk);
            }
            finally{shopBusy=false;}
        }
        void ShowShopReward(GuestWalletEvent wallet)
        {
            var receipt=wallet.ShopReceipt;
            bool character=!string.IsNullOrEmpty(receipt.CharacterId);
            ShowCaseRewardPresentation(character?new[]{receipt.CharacterId}:Array.Empty<string>(),receipt.RewardAmounts,
                ()=>{CloseModal();RenderPage();},character?(GameText.Spanish?"PERSONAJE DESBLOQUEADO":"CHARACTER UNLOCKED"):
                    (GameText.Spanish?"RECURSOS":"RESOURCES"),false,"Shop committed reward","Continue after shop reward");
        }
        void ShowShopMessage(string text)
        {
            var box=LobbyModal("Shop notice",GameText.Spanish?"TIENDA":"SHOP",266,380,CloseModal);
            LobbyNumber(box,text,new Rect(24,108,444,190),25,LobbyPaper);
        }
        static string ShopStatusText(GuestShopStatus status)=>status==GuestShopStatus.InsufficientFunds?
            (GameText.Spanish?"Necesitas todos los recursos del precio elegido.":"You need all resources in the chosen price."):
            status==GuestShopStatus.NoEligibleCharacters?(GameText.Spanish?"Colección de esta facción completa.":"Faction collection complete."):
            status==GuestShopStatus.Conflict?(GameText.Spanish?"Tu cuenta o el catálogo cambiaron. Revisa la oferta y vuelve a confirmar.":"Your account or catalogue changed. Review the offer and confirm again."):
            status==GuestShopStatus.RecoveryRequired?(GameText.Spanish?"Primero hay que recuperar el guardado.":"Your save needs recovery first."):
            (GameText.Spanish?"Esta compra no está disponible todavía.":"This purchase is not available yet.");
    }
}
