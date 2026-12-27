using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        Sprite InspectionPortrait(OwnedUnit owned,bool enemy,bool collection)
        {
            var id=owned.Definition.Id;
            CharacterSkin skin=null;
            if(!collection)
            {
                // A deployed unit keeps its own verified appearance, including an uncostumed rival.
                if(Match.Actors.TryGetValue(owned,out var actor)&&actor!=null)
                    skin=actor.GetComponent<CharacterSkinBinding>()?.Skin;
                else if(!enemy)skin=PlacementSkin(id);
            }
            return (skin?.CharacterId==id?CharacterSkinArtwork.Icon(skin):null)??
                CharacterCombatPortraits.Get(id)??CharacterUiArtwork.Portrait(id);
        }
        void ShowAbilityCard(OwnedUnit owned,bool enemy,bool collection,int initialSelection=-1,Action returnToPreview=null)
        {
            if(Match.Phase==MatchPhase.Menu&&(owned==null||!CanInspectCollectionCharacter(owned.Definition)))return;
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
            double qa14Sheet=UnityEngine.Time.realtimeSinceStartupAsDouble;
#endif
            CloseModal();inspected=owned;inspectedEnemy=enemy;
            Action close=returnToPreview??CloseModal;
            modal=Panel(CanvasRoot,collection?"Character details":"Inspection shade",new Rect(0,0,540,960),new Color(.01f,.04f,.09f,collection?.65f:.10f));
            if (collection && Match.Phase == MatchPhase.Menu) LobbyModalFrost.Attach(modal);
            if(!TutorialRestricted)modal.gameObject.AddComponent<Button>().onClick.AddListener(()=>close());
            float top=collection?264:0;
            // Match rows use the lobby glyphs and reserve space in preparation
            // as well as combat, so the sheet does not move when stats go live.
            float statsOffset=collection?16:212;
            float sheetHeight=556+top+statsOffset;
            // Keep all ability rows and the footer above the existing menu navigation.
            float sheetY=collection?Mathf.Min(110,LobbyFooterTop-12-sheetHeight):Mathf.Min(374,944-sheetHeight);
            var box=BluePanel(modal,"Unit sheet",new Rect(16,sheetY,508,sheetHeight),paper);
            DismissOnOutside(box,close);
            AnimateSheet(box);
            if(!TutorialRestricted)box.gameObject.AddComponent<Button>().transition=Selectable.Transition.None;
            if(collection)
            {
                var stage=BluePanel(box,"Figure stage",new Rect(12,12,484,240),new Color(.07f,.36f,.58f));
                // Public character previews display only the authored idle.
                // Lobby gestures remain available in their own lobby/QA paths.
                Figure(stage,owned.Definition.Id,new Rect(132,8,220,224),true);
            }
            var baseTile=BluePanel(box,"Base ability",new Rect(12,top+12,68,68),brightBlue);
            var portrait=InspectionPortrait(owned,enemy,collection);
            Image(baseTile,portrait,new Rect(4,4,60,60));
#if !ERONYA_BOT_BETA
            if(collection)LeaderBadgeArtwork.Place(baseTile,owned.Definition,new Rect(-4,43,29,27));
#endif
            Label(box,owned.Definition.DisplayName.ToUpperInvariant(),new Rect(92,top+14,324,31),26,Color.black,FontStyle.Bold,TextAnchor.MiddleLeft);
            if(collection)
            {
                var stats=MonsterPouch.Gameplay.Units.UnitStats.FromDefinition(owned.Definition,owned,false);
                var info=Label(box,BattleInfoText.Summary(stats,GameText.Spanish),
                    new Rect(92,top+48,324,40),17,Color.black,FontStyle.Normal,TextAnchor.UpperLeft);
                info.name="Character base stats";
            }
            else MatchStatRows(box,owned,top+96);
            GameButton(box,returnToPreview==null?"×":"‹",new Rect(428,top+12,68,68),()=>close(),false,28).name=returnToPreview==null?"CERRAR":"character-details-back";
            top+=statsOffset;
            var detail=BluePanel(box,"Selected ability",new Rect(260,top+176,236,252),new Color(.75f,.90f,1));
            var detailIcon=Panel(detail,"Illustration",new Rect(10,10,56,56),Color.clear,false);
            var title=Label(detail,"",new Rect(76,8,148,60),20,Color.black,FontStyle.Bold,TextAnchor.MiddleLeft);
            var viewport=HitArea(detail,"Description viewport",new Rect(12,80,212,160));
            viewport.gameObject.AddComponent<RectMask2D>();
            var description=Label(viewport,"",new Rect(0,0,212,160),20,Color.black,FontStyle.Normal,TextAnchor.UpperLeft);
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();scroll.viewport=viewport;scroll.content=description.rectTransform;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;
            viewport.GetComponent<Image>().raycastTarget=true;
            var status=Label(box,"",new Rect(12,top+520,484,24),14,Color.black,FontStyle.Normal,TextAnchor.MiddleCenter);
            status.name="Ability purchase status";
            // Unity can materialize an absent serializable optional ability as an
            // empty object. Only real effect identities get a passive tile.
            bool hasPassive=owned.Definition.PassiveAbility!=null&&
                (!string.IsNullOrWhiteSpace(owned.Definition.PassiveAbility.EffectId)||!string.IsNullOrWhiteSpace(owned.Definition.PassiveAbility.Id))&&
                !AbilityBalance.IsRetiredArmorEffect(owned.Definition.PassiveAbility.EffectId??owned.Definition.PassiveAbility.Id);
            // Martio's orbit is configured on an ability asset, but is performed by his basic attack.
            bool hasBase=owned.Definition.BaseAbility!=null&&owned.Definition.BaseAbility.EffectId!="martio-orbits"&&
                (!string.IsNullOrWhiteSpace(owned.Definition.BaseAbility.EffectId)||!string.IsNullOrWhiteSpace(owned.Definition.BaseAbility.Id))&&
                !AbilityBalance.IsRetiredArmorEffect(owned.Definition.BaseAbility.EffectId??owned.Definition.BaseAbility.Id);
            int selected=Mathf.Clamp(initialSelection,-3,2);float lastTap=-10;
            if(selected==-3&&!hasPassive)selected=-1;
            if(selected>=0&&AbilityBalance.IsRetiredArmorEffect(owned.Definition.Tricks[selected]?.EffectId??owned.Definition.Tricks[selected]?.Id))selected=-1;
            if(selected==-1&&!hasBase)selected=-2;
            var skillTiles=new System.Collections.Generic.Dictionary<int,RectTransform>();
            var cards=new RectTransform[3];
            var shownPrices=new long[3];
            var checkmarks=new Text[3];
            var prices=new RectTransform[3];
            OwnedUnit shown=collection||enemy ? owned : VisibleUpgrade(owned);
            bool projecting=!ReferenceEquals(shown,owned);
            int drawnMask=EquippedTrickMask(shown);
            bool liveCard=!collection && !enemy && Match.AuthorityControlled &&
                Match.Phase==MatchPhase.Preparation && Match.Player!=null && Match.Player.Owns(owned);
            void DrawBadge(int index)
            {
                var tile=cards[index];
                bool has=shown.Tricks[index];
                if(has && checkmarks[index]==null)
                {
                    var check=Label(tile,"✓",new Rect(188,18,40,40),25,blueFrame,FontStyle.Bold);
                    check.font=symbolFont;check.name="Equipped trick";checkmarks[index]=check;
                }
                if(!has && !enemy && prices[index]==null)
                    prices[index]=MoonkenCost(tile,shownPrices[index],new Rect(188,18,40,40));
                if(checkmarks[index]!=null)
                {
                    checkmarks[index].color=projecting&&!owned.Tricks[index]?(Color)new Color32(163,102,10,255):blueFrame;
                    checkmarks[index].gameObject.SetActive(has);
                }
                if(prices[index]!=null)
                {
                    prices[index].gameObject.SetActive(!has);
                    if(!has)prices[index].GetComponentInChildren<Text>(true).text=shownPrices[index].ToString();
                }
            }
            int shownHeroTrick=owned.ActiveHeroTrick;
            bool permanentCollection=collection&&!enemy&&Match!=null&&Match.Phase==MatchPhase.Menu&&
                guestProfile?.CollectionMode==GuestCollectionMode.StarterInventory;
            GuestAbilityPurchaseResult permanentPreview=null;
            RectTransform buy=null;
            buy=GameButton(box,"",new Rect(12,top+440,484,68),()=>Purchase(),true,18,soundId:collection?"UI_confirmar":null);
            buy.name="ability-upgrade";
            if(enemy)buy.gameObject.SetActive(false);
            bool ShowPurchaseState(int index)=>index>=0&&Match!=null&&Match.Phase!=MatchPhase.Menu;
            bool replacingHeroTrick = !collection && !enemy && owned.Definition.IsMonster && shown.TrickCount > 0;
            bool CanPurchase(int index,out int slot)
            {
                slot=-1;
                return index>=0&&!AbilityBalance.IsRetiredArmorEffect(owned.Definition.Tricks[index]?.EffectId??owned.Definition.Tricks[index]?.Id)&&!collection&&!enemy&&Match!=null&&Match.CanPurchaseAbility(owned,index,out slot);
            }
            void RefreshPurchaseStatus(int index,bool canPurchase)
            {
                if(liveCard && Match.AuthorityCommandPending){status.text="";return;}
                status.text=GameText.Resolve(collection?"Explora sus habilidades":enemy?"Habilidades del rival":
                    index<0?"":
                    owned.Tricks[index] && owned.ReplacementMoves>0 ?
                        (GameText.Spanish?"Movimientos esta preparación: ":"Moves this preparation: ")+owned.ReplacementMoves:
                    owned.Tricks[index]?(GameText.Spanish?"Trick adquirido":"Trick purchased"):
                    canPurchase && replacingHeroTrick?(GameText.Spanish?"Sin reembolso. +1 movimiento en esta preparación.":"No refund. +1 move this preparation."):
                    canPurchase?(GameText.Spanish?"Pulsa COMPRAR TRICK":"Tap BUY TRICK"):
                    Match?.PurchaseAbilityUnavailableReason(owned,index)??"Mejora ya adquirida o no disponible.");
            }
            bool InspectPurchase(int index)
            {
                bool can=CanPurchase(index,out _);
                // The eligibility callback runs on refresh, even if the bool remains false.
                // A changed budget/phase must not leave a stale reason on the selected card.
                if(!permanentCollection&&selected==index)RefreshPurchaseStatus(index,can);
                return can;
            }
            void Purchase()
            {
                if(TutorialRestricted)return;
                if(permanentCollection)
                {
                    if(selected>=0)ConfirmPermanentAbility(owned,selected,returnToPreview);
                    return;
                }
                if(!CanPurchase(selected,out int slot))return;
                if(owned.Definition.IsMonster && (owned.ActiveHeroTrick!=shownHeroTrick || owned.TrickPrice(selected)!=shownPrices[selected]))
                {
                    if(liveCard)RefreshLiveCard();else ShowAbilityCard(owned,false,false,selected);
                    return;
                }
                int before=EquippedTrickMask(owned);
                Vector2 origin=ToCanvas(RectTransformUtility.WorldToScreenPoint(null,buy.TransformPoint(buy.rect.center)));
                bool bought;
                if(owned.Definition.IsMonster)bought=Match.UpgradeMonster(selected);
                else
                {
                    bought=Match.BuyTrick(owned.Definition.Id,selected,slot,Match.Player.Offers[slot].Token);
                }
                if(bought)
                {
                    StartCoroutine(UpgradeStar(origin,owned,before));
                    if(liveCard)RefreshLiveCard();else ShowAbilityCard(owned,false,false,selected);
                }
            }
            void RefreshLiveCard()
            {
                var next=VisibleUpgrade(owned);
                int mask=EquippedTrickMask(next);
                if(ReferenceEquals(next,shown) && mask==drawnMask && shownHeroTrick==owned.ActiveHeroTrick)return;
                shown=next;drawnMask=mask;projecting=!ReferenceEquals(shown,owned);
                replacingHeroTrick=owned.Definition.IsMonster && shown.TrickCount>0;
                shownHeroTrick=owned.ActiveHeroTrick;
                for(int i=0;i<cards.Length;i++)
                {
                    if(cards[i]==null)continue;
                    shownPrices[i]=owned.TrickPrice(i);
                    DrawBadge(i);
                    cards[i].GetComponent<MatchAbilityLock>().Refresh();
                    cards[i].GetComponent<AbilityAvailabilityVisual>().Refresh();
                }
                // Preserve the current sheet, scroll offset and animation on
                // preview, receipt or rollback. Buttons always check the real seat.
                Preview(selected,false);
            }
            void Preview(int index,bool changeDetail=true)
            {
                if(changeDetail)
                {
                    var ability=index==-3?owned.Definition.PassiveAbility:index<0?owned.Definition.BaseAbility:owned.Definition.Tricks[index];
                    bool basic=index==-2;
                    title.text=basic?GameText.BasicAttackName(owned.Definition):GameText.AbilityName(ability);
                    PlayerDescriptionFormatter.Set(description,collection?
                        (basic?BasicAttackDetailContent(owned):AbilityDetailContent(owned,ability)):
                        (basic?MatchAbilitySummaries.BasicContent(owned,GameText.Spanish):MatchAbilitySummaries.Content(ability,owned.Definition,GameText.Spanish)),new Color(.75f,.90f,1));
                    description.rectTransform.sizeDelta=new Vector2(212,Mathf.Max(160,description.preferredHeight+4));
                    scroll.verticalNormalizedPosition=1;
                    foreach(Transform child in detailIcon){child.gameObject.SetActive(false);Destroy(child.gameObject);}
                    if(basic)AbilityIllustration(detailIcon,AbilityUiCatalog.Get(owned.Definition.Id+"/basic"),owned.Definition.Id+"/basic",owned.Definition.Id,new Rect(0,0,56,56));
                    else AbilityIllustration(detailIcon,ability,owned.Definition.Id,new Rect(0,0,56,56));
                }
                foreach(var pair in skillTiles)pair.Value.GetComponent<Image>().color=pair.Key==index?new Color(1,.84f,.38f):new Color(.62f,.83f,1);
                for(int j=0;j<3;j++)if(cards[j]!=null)cards[j].GetComponent<Image>().color=
                    j==index?new Color(1,.84f,.38f):shown.Tricks[j]?new Color(.58f,.87f,.72f):new Color(.62f,.83f,1);
                bool locked=replacingHeroTrick&&index>=0&&!shown.Tricks[index]&&shown.RequiredHeroTrick>=0&&shown.RequiredHeroTrick!=index;
                bool active=index>=0&&shown.Tricks[index];
                if(collection&&index>=0&&OwnsCollectionCharacter(owned.Definition)&&!ObserveEconomyTutorialView("ability"))return;
                if(permanentCollection&&index>=0)permanentPreview=PreviewPermanentAbility(owned.Definition,index);
                else permanentPreview=null;
                var availability=detailIcon.GetComponent<AbilityAvailabilityVisual>()??detailIcon.gameObject.AddComponent<AbilityAvailabilityVisual>();
                if(!changeDetail)availability.Refresh();
                else availability.Configure(()=>permanentCollection?CanReviewPermanentAbility(permanentPreview):InspectPurchase(index),can=>buy.GetComponent<Button>().interactable=can,
                    ()=>ShowPurchaseState(index));
                if(permanentCollection)
                {
                    SetPermanentAbilityButton(buy,index,permanentPreview);
                    status.text=index<0?(GameText.Spanish?"Habilidad base automática":"Automatic base ability"):
                        PermanentAbilityStatus(permanentPreview?.Status);
                }
                else
                {
                    string caption = projecting && active && !owned.Tricks[index] ? (GameText.Spanish?"MEJORANDO":"UPGRADING") :
                        active ? (GameText.Spanish?"TRICK ACTIVO":"ACTIVE TRICK") :
                        locked ? (GameText.Spanish?"BLOQUEADO":"LOCKED") :
                        index<0 ? (GameText.Spanish?"HABILIDAD":"ABILITY") :
                        collection||enemy ? "TRICK" : replacingHeroTrick ? (GameText.Spanish?"CAMBIAR TRICK":"REPLACE TRICK") :
                        (GameText.Spanish?"COMPRAR TRICK":"BUY TRICK");
                    SetMoonkenButtonCost(buy,caption,index>=0&&!active?(long?)shownPrices[index]:null);
                    RefreshPurchaseStatus(index,CanPurchase(index,out _));
                }
            }
            int trickRow=0;
            foreach(int i in owned.Definition.TrickDisplayOrder())
            {
                int index=i;var ability=owned.Definition.Tricks[i];if(ability==null||AbilityBalance.IsRetiredArmorEffect(ability.EffectId??ability.Id))continue;
                var tile=BluePanel(box,"ability-"+i,new Rect(12,top+176+trickRow++*88,236,76),new Color(.62f,.83f,1));cards[i]=tile;
                var illustration=AbilityIllustration(tile,ability,owned.Definition.Id,new Rect(8,12,52,52));
                // Only the illustration reflects affordability; labels, costs and the card keep their colors.
                var artwork=illustration.GetComponentsInChildren<Graphic>();
                Label(tile,GameText.AbilityName(ability),new Rect(68,8,114,60),17,Color.black,FontStyle.Bold,TextAnchor.MiddleLeft);
                shownPrices[i]=owned.TrickPrice(i);
                if(permanentCollection)PermanentAbilityBadge(tile,owned.Definition,ability.Id,new Rect(188,18,40,40));
                else DrawBadge(i);
                if(!collection)MatchLockIcon(tile,new Rect(200,0,28,28),()=>!shown.Tricks[index]&&!CanPurchase(index,out _));
                if (!collection && index == 2 && ability.EffectId == BrolReworkDefinition.Grove)
                    BindBrolInspectionClock(owned, tile);
                tile.gameObject.AddComponent<Button>().onClick.AddListener(()=>{
                    if(!TutorialControlReady(tile))return;
                    float now=Time.unscaledTime;bool confirm=selected==index&&now-lastTap<=.65f;
                    bool changedSelection=selected!=index;
                    selected=index;lastTap=now;Preview(index,changedSelection);if(confirm&&!collection)Purchase();
                });
                tile.gameObject.AddComponent<AbilityAvailabilityVisual>().Configure(()=>CanPurchase(index,out _),
                    purchaseStateVisible:()=>ShowPurchaseState(index),artwork:artwork);
            }
            void SkillTile(int index,string caption,TrickDefinition ability,int position,int count)
            {
                float width=(484-(count-1)*8f)/count;
                var tile=BluePanel(box,"skill-slot-"+index,new Rect(12+position*(width+8),top+88,width,76),new Color(.62f,.83f,1));
                skillTiles[index]=tile;
                if(index==-2)AbilityIllustration(tile,AbilityUiCatalog.Get(owned.Definition.Id+"/basic"),owned.Definition.Id+"/basic",owned.Definition.Id,new Rect(6,10,52,52));
                else AbilityIllustration(tile,ability,owned.Definition.Id,new Rect(6,10,52,52));
                Label(tile,caption,new Rect(64,8,width-70,60),16,Color.black,FontStyle.Bold,TextAnchor.MiddleLeft);
                tile.gameObject.AddComponent<Button>().onClick.AddListener(()=>{if(!TutorialControlReady(tile))return;selected=index;lastTap=-10;Preview(index);});
            }
            int skillCount=1+(hasPassive?1:0)+(hasBase?1:0);
            SkillTile(-2,GameText.BasicAttackName(owned.Definition),null,0,skillCount);
            if(hasPassive)SkillTile(-3,GameText.AbilityName(owned.Definition.PassiveAbility),owned.Definition.PassiveAbility,1,skillCount);
            if(hasBase)SkillTile(-1,GameText.AbilityName(owned.Definition.BaseAbility),owned.Definition.BaseAbility,skillCount-1,skillCount);
            baseTile.gameObject.AddComponent<Button>().onClick.AddListener(()=>{if(!TutorialControlReady(baseTile))return;selected=-2;lastTap=-10;Preview(-2);});
            baseTile.gameObject.AddComponent<AbilityAvailabilityVisual>().Configure(()=>false,purchaseStateVisible:()=>false);
            Preview(selected);
            if(liveCard)refreshAbilityPurchase=RefreshLiveCard;
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
            UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log,UnityEngine.LogOption.NoStacktrace,null,"[EronyaQA] Sheet {0}ms",
                (int)((UnityEngine.Time.realtimeSinceStartupAsDouble-qa14Sheet)*1000));
#endif
        }
        Sprite MenuItem(string id)=>Resources.Load<Sprite>("MonsterPouch/UI/MenuItems/"+id);
    }
}
