using System;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        LobbyAccountSummary lobbyAccountSummary;
        // Canonical summaries keep their exact ugs: identity; local summaries cannot override them.
        LobbyAccountSummary CurrentLobbyAccount=>UsesCanonicalLobbyProfile?canonicalLobby.Summary:
            guestProfile!=null&&lobbyAccountSummary?.ProfileId==guestProfile.ProfileId?lobbyAccountSummary:null;
        public void SetLobbyAccountSummary(LobbyAccountSummary summary)
        {
            if(summary!=null&&summary.ProfileId!=guestProfile?.ProfileId)throw new ArgumentException("The summary belongs to a different player.",nameof(summary));
            lobbyAccountSummary=summary;
            if(Match!=null&&Match.Phase==MatchPhase.Menu)RenderPage();
        }
        void RenderLobbyHeader()
        {
            if(!UsesCanonicalLobbyProfile)ReadLobbyDailyGifts();
            RefreshTrophyBoardAccess();
            // Safe display coordinates can extend above the board's fitted portrait.
            // The transition mask preserves this full vertical control area.
            float y=LobbyTop+10;
            // Reuse one scoped native measurer for the current presentation of both counters.
            using(var measure=new TextGenerator())
            {
                LobbyResourceMeasured("Earthkens","earthken",LobbyHeaderBalance(true),new Rect(12,y,168,76),measure);
                LobbyResourceMeasured("Sunkens","sunken",LobbyHeaderBalance(false),new Rect(188,y,168,76),measure);
            }
            var news=LobbySlimButton("Lobby news",new Rect(364,y,76,76),ShowLobbyNews);
            LobbyIcon(news,LobbyGlyph.News,new Rect(16,15,44,45));
            var settings=LobbySlimButton("Lobby settings",new Rect(448,y,80,76),ShowLobbyQuickMenu);
            LobbyIcon(settings,LobbyGlyph.Menu,new Rect(19,17,42,42));
            canonicalLocalGiftBadge=null;
            if(!UsesCanonicalLobbyProfile&&dailyGiftError==null&&(guestProfile?.CanClaimFirstWeek(DateTime.UtcNow)==true||guestProfile?.CanClaimDailyGift(DateTime.UtcNow)==true))
            {
                var badge=Panel(settings,"Gift available",new Rect(57,8,20,23),Color.clear,false);
                canonicalLocalGiftBadge=badge;
                var green=new Color32(166,215,128,255);
                Panel(badge,"Gift box",new Rect(0,7,20,16),green,false);
                Panel(badge,"Gift ribbon",new Rect(8,7,4,16),LobbyPaper,false);
                Panel(badge,"Gift bow left",new Rect(2,1,7,6),green,false);
                Panel(badge,"Gift bow right",new Rect(11,1,7,6),green,false);
            }

            float second=y+84;
            const float secondRowHeight=88;
            ProfileAvatar(page,SelectedProfileAvatar,new Rect(12,second+4,80,80),ShowBattleCard,soundId:"UI_panel_abrir");
            var trophies=LobbyButton(page,"Lobby trophies",new Rect(100,second,210,secondRowHeight),ShowLobbyTrophies,soundId:"UI_panel_abrir");
            canonicalLobbyTrophy=DrawLobbyPlayerHeader(trophies,font,PlayerDisplayName("Player One"),
                AccountTrophies,ResolveLobbyTrophyIcon(AccountTrophies));
            var missions=LobbyButton(page,"Lobby missions",new Rect(452,y+184,76,88),ShowLobbyMissions,soundId:"UI_panel_abrir");
            LobbyIcon(missions,LobbyGlyph.Missions,new Rect(9,11,58,65));

            var cases=LobbyButton(page,"Lobby cases",new Rect(332,second,196,secondRowHeight),ShowPouchRoom,soundId:"UI_panel_abrir");
            Image(cases,CaseArtwork(GuestPouchKind.Blue,null,null),new Rect(8,12,64,64));
            var label=Label(cases,GameText.Spanish?"ESTUCHES":"CASES",new Rect(74,12,114,64),22,LobbyPaper,FontStyle.Bold);
            FitLobbyAmount(label,22,16);
            BindLobbyHeaderStatus(missions.GetComponent<LobbyControlFace>(),cases.GetComponent<LobbyControlFace>(),label);
        }

        static bool HasPendingLobbyMissions(LocalGuestProfile profile)
        {
            var ids=GuestTutorialModules.OrderedIds;
            for(int i=0;i<ids.Count;i++)
                if(GuestTutorialModules.IsImplemented(ids[i])&&!LobbyTutorialMissions.Completed(profile,ids[i]))return true;
            return false;
        }

        // Each validated inventory has at most one opening per earned case. Opened
        // slots can still be occupied. The tutorial case belongs to its own lesson.
        static bool HasUnopenedLobbyCases(LocalGuestProfile profile)=>
            profile.Pouches.Count>profile.PouchOpenings.Count||
            profile.ProgressionPouches.Count>profile.ProgressionOpenings.Count||
            profile.EconomyPouches.Count>profile.EconomyOpenings.Count;

        void BindLobbyHeaderStatus(LobbyControlFace missions,LobbyControlFace cases,Text label)
        {
            var idle=(cases.Fill,cases.Edge,cases.Shine);
            LocalGuestProfile observed=null;
            long revision=-1;
            bool hadMissions=false,hadCases=false,observedOnline=false,observedPending=false;
            void Refresh()
            {
                var profile=guestProfileError==null&&guestProfileStore?.NeedsRecovery==false?guestProfile:null;
                bool online=UseCanonicalCases;
                bool onlinePending=online&&CanonicalCasesBadge();
                if(profile==observed&&(profile==null||profile.Revision==revision)&&observedOnline==online&&observedPending==onlinePending)return;
                observedOnline=online;observedPending=onlinePending;
                observed=profile;revision=profile?.Revision??-1;
                bool ready=profile!=null&&!profile.HasLegacyAccess&&profile.CollectionMode==GuestCollectionMode.StarterInventory&&profile.Starter!=null;
                bool pending=ready&&HasPendingLobbyMissions(profile);
                bool unopened=onlinePending||ready&&HasUnopenedLobbyCases(profile);
                if(pending!=hadMissions)
                {
                    hadMissions=pending;
                    missions.Fill=pending?LobbyGold:idle.Fill;
                    missions.Edge=pending?(Color)new Color32(115,78,38,255):idle.Edge;
                    missions.Shine=pending?(Color)new Color32(255,245,178,255):idle.Shine;
                    missions.SetVerticesDirty();
                }
                if(unopened!=hadCases)
                {
                    hadCases=unopened;
                    cases.Fill=unopened?(Color)new Color32(111,216,124,255):idle.Fill;
                    cases.Edge=unopened?(Color)new Color32(28,84,63,255):idle.Edge;
                    cases.Shine=unopened?(Color)new Color32(213,255,178,255):idle.Shine;
                    label.color=unopened?LobbyInk:LobbyPaper;
                    cases.SetVerticesDirty();
                }
            }
            // The same controls survive a committed swipe and modal dismissal.
            // Attach the observer to the view so a cancelled preview leaves no subscription.
            cases.gameObject.AddComponent<LobbyHeaderStatus>().Refresh=Refresh;
            Refresh();
        }
        // Presentation only: the account balance and saved display name are supplied
        // by the caller. Keep the existing button and its action.
        static Text DrawLobbyPlayerHeader(RectTransform box,Font bodyFont,string playerName,long trophies,Sprite icon)
        {
            Text TextSlot(string slotName,string content,Rect bounds,int size)
            {
                var go=new GameObject(slotName,typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));
                go.transform.SetParent(box,false);SetRect((RectTransform)go.transform,bounds);
                var text=go.GetComponent<Text>();text.font=bodyFont;text.text=content;text.fontSize=size;
                text.color=LobbyPaper;text.alignment=TextAnchor.MiddleCenter;text.raycastTarget=false;
                text.supportRichText=false;text.alignByGeometry=false;text.lineSpacing=1;
                text.horizontalOverflow=HorizontalWrapMode.Wrap;text.verticalOverflow=VerticalWrapMode.Truncate;
                return text;
            }
            var name=TextSlot("Lobby player name",playerName,new Rect(12,2,186,40),22);
            name.resizeTextForBestFit=true;name.resizeTextMinSize=16;name.resizeTextMaxSize=22;
            name.lineSpacing=.95f;

            const float iconSize=32,gap=8,maxAmountWidth=142;
            var amount=TextSlot("Lobby trophy amount",LobbyAccountSummary.Number(trophies),new Rect(0,44,maxAmountWidth,42),30);
            float amountWidth=Mathf.Clamp(Mathf.Ceil(amount.preferredWidth)+2,18,maxAmountWidth);
            float left=(box.rect.width-amountWidth-gap-iconSize)*.5f;
            SetRect(amount.rectTransform,new Rect(left,44,amountWidth,42));
            FitLobbyAmount(amount,30,16);
            var imageRoot=new GameObject("Lobby trophy icon",typeof(RectTransform),typeof(CanvasRenderer),typeof(Image));
            imageRoot.transform.SetParent(box,false);
            SetRect((RectTransform)imageRoot.transform,new Rect(left+amountWidth+gap,47,iconSize,iconSize));
            var image=imageRoot.GetComponent<Image>();image.sprite=icon;image.preserveAspect=true;image.raycastTarget=false;
            // Reserve the approved layout while an icon awaits visual approval/import.
            image.color=icon!=null?Color.white:Color.clear;
            return amount;
        }
        static void RefreshLobbyPlayerTrophy(Text amount,long trophies,Sprite icon)
        {
            const float iconSize=32,gap=8,maxAmountWidth=142;
            amount.text=LobbyAccountSummary.Number(trophies);
            float width=Mathf.Clamp(Mathf.Ceil(amount.preferredWidth)+2,18,maxAmountWidth);
            float left=(((RectTransform)amount.transform.parent).rect.width-width-gap-iconSize)*.5f;
            SetRect(amount.rectTransform,new Rect(left,44,width,42));FitLobbyAmount(amount,30,16);
            var imageRoot=amount.transform.parent.Find("Lobby trophy icon");
            if(imageRoot==null)return;
            SetRect((RectTransform)imageRoot,new Rect(left+width+gap,47,iconSize,iconSize));
            var image=imageRoot.GetComponent<Image>();image.sprite=icon;image.color=icon!=null?Color.white:Color.clear;
        }
        static Sprite ResolveLobbyTrophyIcon(long trophies)=>MonsterPouch.Local.Boards.TrophyPlatformArtwork.Trophy(MonsterPouch.Local.Boards.FactionTrophyProgress.For(trophies).Current);
        static string LobbyTrophyIconResource(long trophies)
        {
            var stages=GuestTrophyLadder.CreatePolicy().Stages;
            string id=stages[0].BoardId;
            foreach(var stage in stages)if(trophies>=stage.MinimumTrophies)id=stage.BoardId;
            return "MonsterPouch/UI/Progression/Trophies/"+id;
        }

        RectTransform LobbySlimButton(string name,Rect bounds,Action action)
        {
            // Keep the generous touch area while the visible plate is slimmer.
            var root=HitArea(page,name,bounds);
            var plate=Panel(root,"Slim button face",new Rect(0,16,bounds.width,44),Color.clear,false);
            var face=plate.gameObject.AddComponent<LobbyControlFace>();face.raycastTarget=false;
            var button=root.gameObject.AddComponent<Button>();
            face.Motion=RetroButtonMotion.Bind(root,button,face);
            button.onClick.AddListener(()=>ClickWithSound(action,"UI_panel_abrir"));return root;
        }
        static bool LobbySingleLineFits(Font bodyFont,string text,float width,int size)
        {
            using(var generator=new TextGenerator())return LobbyMeasuredLineFits(generator,bodyFont,text,width,size);
        }
        static bool LobbyMeasuredLineFits(TextGenerator generator,Font bodyFont,string text,float width,int size)
        {
            // Measure in canvas units, independently of the physical phone density.
            var settings=new TextGenerationSettings{font=bodyFont,fontSize=size,fontStyle=FontStyle.Normal,
                scaleFactor=1,lineSpacing=1,richText=false,horizontalOverflow=HorizontalWrapMode.Overflow,
                verticalOverflow=VerticalWrapMode.Overflow,generationExtents=new Vector2(10000,10000)};
            return generator.GetPreferredWidth(text,settings)<=width-2;
        }
        static void FitLobbyAmount(Text label,int size,int minimum=18)
        {
            label.supportRichText=false;label.lineSpacing=1;
            label.horizontalOverflow=HorizontalWrapMode.Wrap;label.verticalOverflow=VerticalWrapMode.Truncate;
            label.resizeTextForBestFit=true;label.resizeTextMinSize=Mathf.Min(minimum,size);label.resizeTextMaxSize=size;
        }
        void HeaderImage(Transform parent,string resource,Rect rect)
        {
            Image(parent,Resources.Load<Sprite>("MonsterPouch/UI/Lobby/Header/"+resource),rect);
        }
        void LobbyResource(string title,string icon,long? amount,Rect bounds)
        {
            using(var measure=new TextGenerator())LobbyResourceMeasured(title,icon,amount,bounds,measure);
        }
        void LobbyResourceMeasured(string title,string icon,long? amount,Rect bounds,TextGenerator measure)
        {
            var button=LobbySlimButton("Lobby resource "+title,bounds,OpenLobbyResourceSource);
            // Unknown is distinct from an actual zero; no balance is invented here.
            string number=amount.HasValue?LobbyAccountSummary.Number(amount):"—";
            bool stacked=!LobbyMeasuredLineFits(measure,font,number,86,18);
            if(stacked)SetRect((RectTransform)button.Find("Slim button face"),new Rect(0,2,bounds.width,72));
            int beforeIcon=button.childCount;
            HeaderImage(button,icon,stacked?new Rect(8,3,26,26):new Rect(5,20,36,36));
            var resourceIcon=button.childCount>beforeIcon?(RectTransform)button.GetChild(button.childCount-1):null;
            var value=LobbyNumber(button,number,stacked?new Rect(8,31,bounds.width-16,44):new Rect(45,20,86,36),stacked?20:24,LobbyPaper,stacked?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft);
            value.name="Lobby amount "+title;FitLobbyAmount(value,24);
            if(stacked)value.resizeTextMaxSize=20;
            var plus=Label(button,"+",stacked?new Rect(bounds.width-34,1,28,28):new Rect(133,20,29,36),26,LobbyPaper,FontStyle.Bold);
            var slot=new LobbyResourceDisplay{Root=button,Icon=resourceIcon,Plus=plus.rectTransform,Amount=value,Width=bounds.width};
            if(title=="Earthkens")canonicalLobbyEarth=slot;
            if(title=="Sunkens")canonicalLobbySun=slot;
        }
        void ShowLobbyNews(){PlaySound("UI_notificacion");ShowLobbyNotice(GameText.Spanish?"NOTICIAS":"NEWS",GameText.Spanish?"No hay noticias por ahora.":"No news yet.");}
        void ShowLobbyTrophies(){OpenProgressionRoad();}
        void ShowLobbyMissions()=>ShowMissionTutorials();
    }

    sealed class LobbyHeaderStatus : MonoBehaviour
    {
        internal Action Refresh;
        void LateUpdate()=>Refresh?.Invoke();
    }
}
