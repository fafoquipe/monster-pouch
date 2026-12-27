using System.Linq;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        RectTransform bankContents,bankGroundShadow,bankContactShadow;
        Image bankClosedImage,bankLidImage;
        CanvasGroup bankContentsGroup;
        bool bankVisible,bankHover;
        float bankOpen,bankExpansion;
        bool bankExpanded;
        object bankExpansionOwner;
        int bankExpansionRound;
        Button bankToggleButton;
        RectTransform bankReturnDrop;
        Image bankEntryImage;
        public bool BankExpanded=>bankExpanded;
        int originalSleepTimeout=SleepTimeout.SystemSetting;
        bool applicationPaused;
        public float BankOpenAmount=>bankOpen;
        // Image.preserveAspect keeps this top-pivot sprite at its actual fitted height.
        // Align that artwork's base, not the taller invisible drop rectangle.
        float BankRestHeight=>ClosedBriefArt==null?70:Mathf.Min(70,130*ClosedBriefArt.rect.height/ClosedBriefArt.rect.width);
        float BankRestTop=>202-BankRestHeight;
        float BankColumnOffset=>BankRestTop-132;

        void UpdateScreenAwakePolicy()
        {
            Screen.sleepTimeout=!applicationPaused&&Match!=null&&Match.Phase!=MatchPhase.Menu
                ?SleepTimeout.NeverSleep:originalSleepTimeout;
        }
        void OnApplicationPause(bool paused)
        {
            bool resumed=applicationPaused&&!paused;
            applicationPaused=paused;
            if(paused)SuspendCharacterSkinCommerce();
            else
            {
                skinCommerce?.ValidateCurrent();
                if(resumed)RefreshDetachedLobbyOnResume();
            }
            UpdateScreenAwakePolicy();
        }

        void RenderBank(RectTransform tray)
        {
            if(bankExpansionOwner!=Match.Player||bankExpansionRound!=Match.Round||Match.Phase!=MatchPhase.Preparation)
            {
                bankExpansionOwner=Match.Player;bankExpansionRound=Match.Round;
                bankExpanded=false;bankExpansion=0;
            }
            Rect compact=new Rect(0,TrayBankTop,BattleBankWidth,trayBankHeight);
            Rect open=new Rect(0,TrayCaseTop,BriefCaseWidth,trayLidHeight+trayOfferHeight);
            benchDrop=HitArea(tray,"Bench drop",bankExpanded?open:compact);
            bankContents=null;bankContentsGroup=null;
            bankVisible=Match.Phase==MatchPhase.Preparation;
            bankOpen=bankVisible?1:0;
            RectTransform entry=bankExpanded?HitArea(tray,"Bank return to Brief",compact):benchDrop;
            bankReturnDrop=bankExpanded?entry:null;
            Image(entry,BattleBankSprite,new Rect(0,0,BattleBankWidth,trayBankHeight));
            bankEntryImage=entry.GetComponentsInChildren<Image>().Last();
            bankToggleButton=entry.gameObject.AddComponent<Button>();
            bankToggleButton.transition=Selectable.Transition.None;
            bankToggleButton.onClick.AddListener(()=>
            {
                if(!BriefReady||!TutorialControlReady(entry))return;
                if(bankExpanded){PlaySound("UI_panel_cerrar");CloseBankContents();}
                else ToggleBankContents();
            });
            ShowBankContents();
            ApplyBankPose();
        }
        RectTransform BankShadow(string name,Rect bounds,float opacity)
        {
            var shadow=Panel(benchDrop,name,bounds,Color.clear,false);
            var image=shadow.gameObject.AddComponent<Image>();
            image.sprite=MonsterPouch.Gameplay.Presentation.UnitPresentation.ContactShadowSprite;
            image.color=new Color(.025f,.02f,.035f,opacity);image.raycastTarget=false;
            return shadow;
        }
        public void ToggleBankContents()
        {
            // Compatibility entry point opens idempotently; the header button returns to offers.
            if(!BriefReady||bankExpanded||!TutorialAllows(TutorialAction.OpenBank))return;
            CancelPendingBriefTap();
            bankExpanded=true;bankExpansion=0;rebuild=true;
            PlaySound("UI_panel_abrir");
        }
        internal bool TryOpenBankUnit(OwnedUnit owned,bool enemy)
        {
            if(enemy||owned==null||owned.Location!=UnitLocation.Bench||bankExpanded||!BriefReady)return false;
            ToggleBankContents();return bankExpanded;
        }
        void ShowBankContents()
        {
            if(Match.Player==null||bankContents!=null||benchDrop==null)return;
            bankContents=Panel(benchDrop,"Bank contents",bankExpanded?
                new Rect(0,-TrayCaseTop,BriefCaseWidth,TrayCaseBottom):new Rect(0,0,BattleBankWidth,trayBankHeight),Color.clear,false);
            bankContentsGroup=bankContents.gameObject.AddComponent<CanvasGroup>();
            var pending=Match.AuthorityPlacementPreview;
            var stored=pending==null ? Match.Player.BankedUnits.ToArray() :
                Match.Player.BankedUnits.Where(x=>pending.BankedUnits.Any(y=>y.Definition.Id==x.Definition.Id)).ToArray();
            for(int i=0;i<MatchConfig.MaxBenchUnits;i++)
            {
                float figureFeet=TrayBriefBodyTop+trayOfferHeight*.55f;
                Rect bounds=bankExpanded?
                    new Rect(BattleBriefSlotCenter(i)-72,figureFeet-trayPortraitHeight,144,trayPortraitHeight+BriefOfferCostSize-6):
                    new Rect(i*108,i<stored.Length?trayBankHeight-108:0,108,i<stored.Length?108:trayBankHeight);
                var card=HitArea(bankContents,i<stored.Length?"bank-unit-"+stored[i].Definition.Id:"bank-empty-"+i,bounds);
                if(i>=stored.Length)continue;
                var owned=stored[i];
                if(bankExpanded)
                {
                    // Exactly the same source, box, context scale and feet as a Brief offer.
                    Portrait(card,owned.Definition.Id,BattleBriefPortraitBounds(owned.Definition.Id,new Rect(-2,0,148,trayPortraitHeight),true));
                }
                else
                {
                    // Enlarge only compact-bank figures, keeping the original feet line.
                    // The normal figure renderer preserves physique, front art and shadow.
                    Portrait(card,owned.Definition.Id,BattleBriefPortraitBounds(owned.Definition.Id,
                        new Rect(2,0,104,104),true));
                }
                AddUnitGesture(card,owned,false);
            }
        }
        internal bool CanPreviewOwnedPlacement(OwnedUnit owned)
        {
            if(owned==null||Match?.Player==null)return false;
            int price=Match.Player.GetDeploymentCost(owned);
            return price>=0&&price<=Match.Player.Coins;
        }
        void CloseBankContents()
        {
            bankVisible=Match!=null&&Match.Phase==MatchPhase.Preparation;
            if(!bankExpanded)return;
            bankExpanded=false;bankExpansion=0;rebuild=true;
        }
        void PreviewBankDrop(OwnedUnit owned,Vector2 screen)
        {
            bankHover=owned!=null&&!owned.Definition.IsMonster&&IsBankReceptionPoint(screen);
            if(bankExpanded&&bankEntryImage!=null&&owned!=null&&!owned.Definition.IsMonster)
                bankEntryImage.color=new Color(1,.62f,.53f,1);
            // Keep all three slots visible and their gesture source alive during drag.
        }
        void EndBankDrag()
        {
            bankHover=false;
            if(bankEntryImage!=null)bankEntryImage.color=Color.white;
            ApplyBankPose();
        }
        void UpdateBankMotion()
        {
            if(bankExpanded&&!Match.Paused)bankExpansion=Mathf.MoveTowards(bankExpansion,1,Time.unscaledDeltaTime/.16f);
            ApplyBankPose();
        }
        void ApplyBankPose()
        {
            if(bankContentsGroup==null)return;
            if(bankToggleButton!=null)bankToggleButton.interactable=BriefReady;
            float reveal=bankExpanded?Mathf.SmoothStep(0,1,bankExpansion):1;
            bankContentsGroup.alpha=reveal;
            bankContentsGroup.blocksRaycasts=BriefReady&&reveal>=.999f;
            if(bankExpanded)bankContents.anchoredPosition=new Vector2(0,TrayCaseTop-(1-reveal)*8);
        }
    }
}
