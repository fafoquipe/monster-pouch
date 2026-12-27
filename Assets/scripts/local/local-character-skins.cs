using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // Commerce owns eligibility, payment and validated ownership refresh. Finish must run on
        // success AND failure. This layer never grants or auto-equips an entitlement.
        public Action<CharacterSkin,Action> RequestCharacterSkinPurchase;
        public Func<CharacterSkin,bool> CanPurchaseCharacterSkin;
        public Func<CharacterSkin,string> CharacterSkinPurchaseReason;
        readonly Dictionary<string,string> skinRackPreview=new Dictionary<string,string>(StringComparer.Ordinal);
        readonly HashSet<string> skinPurchasePending=new HashSet<string>(StringComparer.Ordinal);
        // Retained entry point: height of one collection card, not an embedded rack.
#if !ERONYA_BOT_BETA
        public static float CharacterSkinRackHeight(float width)=>Mathf.Clamp(width*.60f,250,300)+28;
#else
        public static float CharacterSkinRackHeight(float width)=>Mathf.Clamp(width*.60f,250,300);
#endif
        public static float CharacterSkinGalleryContentHeight(float width,int options)=>
            Mathf.Max(1,options)*(CharacterSkinRackHeight(width)+12)+148;

        // MenuCollectionScroll alone owns drag input; preview never equips or purchases.
        public RectTransform DrawCharacterSkinRack(RectTransform parent,string characterId,Rect rect,Action refreshDetails=null)
        {
            if(parent==null||!CharacterSkinSelection.KnownCharacter(characterId))return null;
            var definition=CharacterUiArtwork.GetCharacter(characterId);if(definition==null)return null;
            bool es=GameText.Spanish;var skin=CharacterSkinCatalog.ForCharacter(characterId);
            var equipped=CharacterSkinRuntime.Selection?.Selected(characterId);
            if(!skinRackPreview.TryGetValue(characterId,out var previewId))previewId=equipped?.Id??"";
            var preview=CharacterSkinCatalog.Find(previewId);if(preview?.CharacterId!=characterId)preview=null;
            float w=rect.width,cardHeight=CharacterSkinRackHeight(w),pad=12;
            int optionCount=skin==null?1:2;
            var ink=new Color32(37,53,59,255);
            var rack=Panel(parent,"Character skin rack "+characterId,rect,Color.clear,false);
            void Refresh()
            {
                if(rack==null||parent==null||!parent.gameObject.activeInHierarchy||Match?.Phase!=MatchPhase.Menu)return;
                var previous=rack;previous.gameObject.SetActive(false);Destroy(previous.gameObject);
                rack=DrawCharacterSkinRack(parent,characterId,rect,refreshDetails);
            }
            void Choose(string id){skinRackPreview[characterId]=id;Refresh();}
            void Thumb(int index,string id,Sprite sprite,string label,bool isEquipped)
            {
                bool isPreview=(preview?.Id??"")==id;
#if !ERONYA_BOT_BETA
                float y=index*(cardHeight+12),bandTop=cardHeight-96;
#else
                float y=index*(cardHeight+12),bandTop=cardHeight-68;
#endif
                var tile=HitArea(rack,"Skin thumbnail "+(id.Length==0?"base":id),new Rect(0,y,w,cardHeight));
                tile.GetComponent<Image>().color=isPreview?new Color32(250,247,233,255):new Color32(244,245,239,255);
                var button=tile.gameObject.AddComponent<Button>();button.targetGraphic=tile.GetComponent<Graphic>();
                button.transition=Selectable.Transition.None;button.onClick.AddListener(()=>Choose(id));
                var figure=Panel(tile,"Thumbnail artwork",new Rect(8,8,w-16,bandTop-16),Color.clear,false);
                figure.pivot=new Vector2(.5f,.5f);figure.anchoredPosition+=new Vector2(figure.rect.width*.5f,-figure.rect.height*.5f);
                var art=figure.gameObject.AddComponent<Image>();art.sprite=sprite;art.preserveAspect=true;art.raycastTarget=false;art.enabled=sprite!=null;
                var colors=RosterCharacterCard.NameColors(characterId);
#if !ERONYA_BOT_BETA
                Panel(tile,"Skin name band",new Rect(0,bandTop,w,96),Color.Lerp(new Color32(231,235,229,255),colors.Background,.3f),false);
#else
                Panel(tile,"Skin name band",new Rect(0,bandTop,w,68),Color.Lerp(new Color32(231,235,229,255),colors.Background,.3f),false);
#endif
                Panel(tile,"Skin card divider",new Rect(8,bandTop,w-16,1),new Color32(196,205,198,255),false);
                var caption=Label(tile,label,new Rect(12,bandTop+4,w-24,32),23,ink,FontStyle.Bold,TextAnchor.MiddleCenter);
                caption.name="Skin option name";caption.resizeTextForBestFit=true;caption.resizeTextMinSize=18;caption.resizeTextMaxSize=23;caption.raycastTarget=false;
#if !ERONYA_BOT_BETA
                var quality=CosmeticQualityPresentation.ForSkin(id);
                if(quality.HasValue)DrawCosmeticQualityBadge(tile,quality.Value,new Rect(12,bandTop+38,w-24,24),es);
#endif
                var state=Label(tile,isEquipped?(es?"EN USO":"EQUIPPED"):isPreview?(es?"SELECCIONADO":"SELECTED"):"",
#if !ERONYA_BOT_BETA
                    new Rect(12,bandTop+64,w-24,26),16,isEquipped?new Color32(50,108,74,255):ink,FontStyle.Bold,TextAnchor.MiddleCenter);
#else
                    new Rect(12,bandTop+36,w-24,26),16,isEquipped?new Color32(50,108,74,255):ink,FontStyle.Bold,TextAnchor.MiddleCenter);
#endif
                state.name="Skin equipped state";state.raycastTarget=false;
                FactionCardContour.Configure(tile,isPreview?(Color)new Color32(102,171,133,255):new Color32(164,179,169,255),false);
            }
            // All 44 BASE cards use the modern front illustration, regardless of equipped skin.
            Thumb(0,"",Resources.Load<Sprite>("MonsterPouch/UI/FrontIllustrations/"+characterId),"BASE",equipped==null);
            if(skin!=null)Thumb(1,skin.Id,CharacterSkinArtwork.Icon(skin),skin.Name(es),equipped?.Id==skin.Id);
            float actionTop=optionCount*(cardHeight+12);
            var nameLabel=Label(rack,preview?.Name(es)??(es?"Apariencia original":"Original appearance"),
                new Rect(pad,actionTop,w-pad*2,30),20,ink,FontStyle.Bold,TextAnchor.MiddleCenter);
            nameLabel.resizeTextForBestFit=true;nameLabel.resizeTextMinSize=16;nameLabel.resizeTextMaxSize=20;nameLabel.raycastTarget=false;
            bool isCurrent=(equipped?.Id??"")==(preview?.Id??"");
            bool owned=preview==null||CharacterSkinRuntime.Selection?.CanUse(preview)==true;
            bool pending=preview!=null&&skinPurchasePending.Contains(preview.Id);
            bool canBuy=preview!=null&&!owned&&!pending&&RequestCharacterSkinPurchase!=null&&CanPurchaseCharacterSkin?.Invoke(preview)==true;
            bool recover=preview!=null&&!owned&&skinCommerce?.NeedsPurchaseRecovery(preview)==true;
            bool retryRead=preview!=null&&!owned&&!pending&&!canBuy&&skinCommerce!=null&&!skinCommerce.Busy&&skinCommerce.View==null;
            string caption=isCurrent?(es?"EN USO":"EQUIPPED"):owned?(es?"USAR":"USE"):pending?(es?"PROCESANDO…":"PROCESSING…"):
                recover?(es?"REINTENTAR COMPRA":"RETRY PURCHASE"):retryRead?(es?"REINTENTAR":"RETRY"):
                (es?"COMPRAR · ":"BUY · ")+skin.DisplaySaturnkensPrice+" Saturnkens";
            string reason=preview!=null&&!owned&&!pending?CharacterSkinPurchaseReason?.Invoke(preview):null;
            var action=GameButton(rack,caption,new Rect(pad,actionTop+36,w-pad*2,54),()=>
            {
                if(Match?.Phase!=MatchPhase.Menu)return;
                if(retryRead)
                {
                    if(modal==skinCommerceDetail&&!PlayUpdateBlocksActions&&!applicationPaused)_=skinCommerce.RefreshAsync();
                    return;
                }
                if(preview==null||CharacterSkinRuntime.Selection?.CanUse(preview)==true)
                {
                    if(CharacterSkinRuntime.Select(characterId,preview?.Id??"")){if(refreshDetails!=null)RefreshCharacterSkinDetails(refreshDetails);else Refresh();}
                    return;
                }
                if(RequestCharacterSkinPurchase==null||CanPurchaseCharacterSkin?.Invoke(preview)!=true||!skinPurchasePending.Add(preview.Id))return;
                int ticket=skinDetailGeneration;bool finished=false;
                void Finish()
                {
                    if(finished)return;finished=true;
                    if(this==null||ticket!=skinDetailGeneration)return;
                    skinPurchasePending.Remove(preview.Id);
                    // Redraw only this live gallery; never reopen a closed/replaced detail.
                    if(parent!=null&&parent.gameObject.activeInHierarchy)Refresh();
                }
                Refresh();
                try{RequestCharacterSkinPurchase(preview,Finish);}catch(Exception){Finish();}
            },false,20);
            action.name="character-skin-action";
            action.GetComponent<Button>().interactable=!isCurrent&&!pending&&(owned?CharacterSkinRuntime.Selection!=null:canBuy||retryRead);
            var actionText=action.GetComponentInChildren<Text>();if(actionText!=null){actionText.resizeTextForBestFit=true;actionText.resizeTextMinSize=14;actionText.resizeTextMaxSize=20;}
            if(!string.IsNullOrWhiteSpace(reason))
            {
                var hint=Label(rack,reason,new Rect(pad,actionTop+94,w-pad*2,26),14,new Color32(66,78,80,255),FontStyle.Normal,TextAnchor.MiddleCenter);
                hint.resizeTextForBestFit=true;hint.resizeTextMinSize=11;hint.resizeTextMaxSize=14;hint.raycastTarget=false;
            }
#if ERONYA_BOT_BETA
            var amount=skinCommerce!=null?skinCommerce.View?.Profile.EarnedSaturnkens:BetaCharacterSkinBalance;
            if(amount.HasValue)
            {
                var balance=Label(rack,(es?"Saldo: ":"Balance: ")+amount.Value+" Saturnkens",
                    new Rect(pad,actionTop+122,w-pad*2,22),14,ink,FontStyle.Normal,TextAnchor.MiddleCenter);
                balance.name=skinCommerce==null?"Character skin local balance":"Character skin canonical balance";balance.raycastTarget=false;
#else
            var canonical=skinCommerce?.View;
            if(canonical!=null)
            {
                var balance=Label(rack,(es?"Saldo: ":"Balance: ")+canonical.Profile.EarnedSaturnkens+" Saturnkens",
                    new Rect(pad,actionTop+122,w-pad*2,22),14,ink,FontStyle.Normal,TextAnchor.MiddleCenter);
                balance.name="Character skin canonical balance";balance.raycastTarget=false;
#endif
                balance.resizeTextForBestFit=true;balance.resizeTextMinSize=11;balance.resizeTextMaxSize=14;
            }
            RegisterCharacterSkinCommerceRedraw(Refresh,refreshDetails);
            return rack;
        }

        RectTransform CharacterSkinGalleryButton(RectTransform parent,Rect rect,Action open)
        {
            var button=GameButton(parent,"",rect,open,false,20);
            button.name="character-skins-open-gallery";
            button.GetComponentInChildren<RetroButtonFace>(true).color=new Color32(35,62,91,255);
            // Center the square artwork on the moving face, above the fixed lower rim.
            float faceHeight=Mathf.Max(0,rect.height-4),side=Mathf.Min(rect.width,faceHeight);
            var bounds=new Rect((rect.width-side)*.5f,(faceHeight-side)*.5f,side,side);
            Panel(button,"Character skins hanger icon",bounds,Color.clear,false).gameObject.AddComponent<CharacterSkinHangerGraphic>();
            return button;
        }
        public void DrawCharacterSkinButton(RectTransform parent,string characterId,Rect rect,Action returnToDetails)
        {
            if(!CharacterSkinSelection.KnownCharacter(characterId))return;
            CharacterSkinGalleryButton(parent,rect,()=>ShowCharacterSkins(characterId,returnToDetails));
        }
        public void ShowCharacterSkins(string characterId,Action close)
        {
            if(!CharacterSkinSelection.KnownCharacter(characterId)||Match?.Phase!=MatchPhase.Menu||close==null)return;
            var definition=CharacterUiArtwork.GetCharacter(characterId);if(definition==null)return;
            CloseModal();
            modal=Panel(CanvasRoot,"Character skins",new Rect(0,0,540,960),Color.clear);
            Panel(modal,"Character skins surface",MapGalleryVisibleRect(),new Color32(219,224,224,255)).gameObject.AddComponent<MapGalleryBackdrop>();
            Label(modal,GameText.Spanish?"ASPECTOS":"SKINS",new Rect(24,LobbyTop+14,398,54),32,new Color32(37,53,59,255),FontStyle.Bold,TextAnchor.MiddleLeft);
            GameButton(modal,"‹",new Rect(444,LobbyTop+4,76,76),close,false,34,"UI_volver").name="character-skins-back";
            var name=Label(modal,definition.CreateRuntimeDefinition().DisplayName.ToUpperInvariant(),new Rect(24,LobbyTop+83,492,34),24,new Color32(37,53,59,255),FontStyle.Bold,TextAnchor.MiddleLeft);
            name.resizeTextForBestFit=true;name.resizeTextMinSize=18;name.resizeTextMaxSize=24;name.raycastTarget=false;
            // Use the same safe bounds as character details and the pinned footer.
            float top=LobbyTop+130;
            var bounds=new Rect(16,top,508,Mathf.Max(1,LobbyFooterTop-8-top));
            var viewport=HitArea(modal,"Character skins viewport",bounds);viewport.GetComponent<Image>().color=Color.clear;viewport.gameObject.AddComponent<RectMask2D>();
            float galleryHeight=CharacterSkinGalleryContentHeight(bounds.width,CharacterSkinCatalog.ForCharacter(characterId)==null?1:2);
            var content=Panel(viewport,"Character skins content",new Rect(0,0,bounds.width,Mathf.Max(bounds.height,galleryHeight)),Color.clear,false);
            var scroll=viewport.gameObject.AddComponent<MenuCollectionScroll>();scroll.Owner=this;scroll.viewport=viewport;scroll.content=content;scroll.horizontal=false;scroll.vertical=true;
            scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=32;scroll.inertia=true;
            BeginCharacterSkinCommerceDetail(modal);
            DrawCharacterSkinRack(content,characterId,new Rect(0,0,bounds.width,galleryHeight));
            Canvas.ForceUpdateCanvases();scroll.verticalNormalizedPosition=1;RaiseMenuNavigation();
        }
    }
}
