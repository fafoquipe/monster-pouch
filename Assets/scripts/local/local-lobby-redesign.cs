using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        static readonly Color LobbyInk=new Color32(32,46,60,255);
        static readonly Color LobbyPaper=new Color32(255,248,227,255);
        static readonly Color LobbyGold=new Color32(255,205,74,255);
        // The board remains a fitted portrait; lobby chrome reaches the safe screen
        // edges even when those lie above 0 or below 960 in portrait coordinates.
        float LobbyTop=>LobbySafeCanvasBounds.yMin;
        float LobbyBottom=>LobbySafeCanvasBounds.yMax;
        float LobbyFooterTop=>LobbyBottom-104;
        string LobbyPreferenceKey(string suffix)=>"monster-pouch.lobby."+suffix+"."+(guestProfile?.ProfileId??"unavailable");
        public string SelectedLobbyMode
        {
#if ERONYA_BOT_BETA
            // Ignore a saved duel/friend selection without overwriting it for other builds.
            get => "bot";
#else
            get {var value=PlayerPrefs.GetString(LobbyPreferenceKey("mode"),"bot");return value=="duel"||value=="friend"?value:"bot";}
#endif
        }
        string[] AvailableProfileAvatars=>LobbyAvatarSelection.Available(guestProfile,Match.Config.Units);
        public string SelectedProfileAvatar=>LobbyAvatarSelection.Resolve(PlayerPrefs.GetString(LobbyAvatarSelection.PreferenceKey(guestProfile?.ProfileId),""),chosen,AvailableProfileAvatars);
        string LobbyModeName(string mode)=>mode=="duel"?(GameText.Spanish?"DUELO":"DUEL"):mode=="friend"?(GameText.Spanish?"CONTRA AMIGO":"WITH A FRIEND"):(GameText.Spanish?"CONTRA BOT":"VS BOT");

        static string ModeIcon(string mode)=>mode=="duel"?"duelo":mode=="friend"?"amistosa":"bot";

        void WoodenLobbyIcon(Transform parent,string symbol,Rect bounds)
        {
            Image(parent,Resources.Load<Sprite>("MonsterPouch/UI/BoardMenu/"+symbol+"-madera"),bounds);
        }

        RectTransform LobbyButton(Transform parent,string name,Rect bounds,Action click,bool primary=false,string soundId="UI_tap_suave")
        {
            var root=Panel(parent,name,bounds,Color.clear,false);
            var face=root.gameObject.AddComponent<LobbyControlFace>();
            if(primary){face.Fill=LobbyGold;face.Shine=new Color32(255,245,178,255);face.Edge=new Color32(115,78,38,255);}
            var button=root.gameObject.AddComponent<Button>();
            face.Motion=RetroButtonMotion.Bind(root,button,face);
            if(click==null){button.interactable=false;face.raycastTarget=false;}
            else button.onClick.AddListener(()=>InvokeTutorialControl(root,click,soundId));
            return root;
        }
        Text LobbyNumber(Transform parent,string text,Rect rect,int size,Color color,TextAnchor anchor=TextAnchor.MiddleCenter)
        {
            var label=Label(parent,text,rect,size,color,FontStyle.Normal,anchor);
            label.font=font;label.supportRichText=false;return label;
        }
        void LobbyLock(Transform parent,Rect rect,Color? fill=null)
        {
            var root=Panel(parent,"Locked",rect,Color.clear,false);
            LobbyIcon(root,LobbyGlyph.Lock,new Rect(0,0,rect.width,rect.height));
            if(fill.HasValue)root.GetComponentInChildren<LobbyPictogram>(true).LockFill=fill;
        }
        RectTransform ProfileAvatar(Transform parent,string id,Rect bounds,Action action=null,bool locked=false,bool selected=false,string soundId="UI_seleccionar")
        {
            var root=Panel(parent,"Player avatar "+(id??"none"),bounds,Color.clear,false);
            root.gameObject.AddComponent<LobbyControlFace>();
            var button=root.gameObject.AddComponent<Button>();button.transition=Selectable.Transition.None;
            button.onClick.AddListener(()=>ClickWithSound(action??(()=>{}),soundId));
            root.GetComponent<LobbyControlFace>().Fill=new Color32(144,173,153,255);
            if(selected){root.GetComponent<LobbyControlFace>().Edge=LobbyGold;root.GetComponent<LobbyControlFace>().Shine=LobbyGold;}
            var image=Panel(root,"Character face",new Rect(7,7,bounds.width-14,bounds.height-14),Color.clear,false).gameObject.AddComponent<PlayerAvatarGraphic>();
            if(!image.Configure(id))Label(root,"?",new Rect(8,8,bounds.width-16,bounds.height-16),32,LobbyPaper,FontStyle.Bold);
            if(locked){root.GetComponent<LobbyControlFace>().Fill=new Color32(96,106,116,255);image.color=new Color(.75f,.75f,.75f,1);root.gameObject.AddComponent<AbilityAvailabilityVisual>().Configure(()=>false,artwork:new Graphic[]{image});LobbyLock(root,new Rect(bounds.width-41,bounds.height-47,36,44));}
            if(selected)Label(root,"✓",new Rect(bounds.width-30,5,25,26),22,LobbyGold,FontStyle.Bold);
            root.GetComponent<Button>().interactable=action!=null;
            return root;
        }
        void RenderLobbyBattleControls()
        {
            float top=LobbyFooterTop-208;
            var events=LobbyButton(page,"Locked event",new Rect(18,top,112,186),()=>ShowLobbyNotice(GameText.Spanish?"EVENTO":"EVENT",GameText.Spanish?"Próximamente":"Coming soon"),soundId:"UI_bloqueado");
            var texture=Resources.Load<Texture2D>("MonsterPouch/UI/Lobby/event-duel-v1");
            if(texture!=null)
            {
                var artRoot=HudPlate(events,"Event artwork",new Rect(5,5,102,174),Color.white,10);
                artRoot.gameObject.AddComponent<Mask>().showMaskGraphic=false;
                var picture=Panel(artRoot,"Event illustration",new Rect(0,0,102,174),Color.clear,false);
                var image=picture.gameObject.AddComponent<RawImage>();image.texture=texture;image.raycastTarget=false;image.color=new Color(.65f,.65f,.65f,1);
                float cropWidth=(102f/176f)/((float)texture.width/texture.height);
                image.uvRect=new Rect((1-cropWidth)*.5f,0,cropWidth,1);
            }
            HudPlate(events,"Event caption shade",new Rect(5,146,102,33),new Color(.05f,.08f,.1f,.86f),10);
            LobbyLock(events,new Rect(70,9,36,44));
            Label(events,GameText.Spanish?"EVENTO":"EVENT",new Rect(3,149,106,32),22,LobbyPaper,FontStyle.Bold);
#if ERONYA_BOT_BETA
            var mode=HudPlate(page,"Bot battle mode",new Rect(142,top,380,84),new Color32(25,45,58,222),14);
#else
            var mode=LobbyButton(page,"Selected battle mode",new Rect(142,top,380,84),ShowBattleModes,soundId:"UI_panel_abrir");
#endif
            const float modeIconSize=53,modeGap=9,arrowInset=48;
            float maxNameWidth=mode.rect.width-2*arrowInset-modeIconSize-modeGap;
            var modeName=Label(mode,LobbyModeName(SelectedLobbyMode),new Rect(0,0,maxNameWidth,84),24,LobbyPaper,FontStyle.Bold);
            float nameWidth=Mathf.Min(maxNameWidth,Mathf.Ceil(modeName.preferredWidth)+4);
            float modeLeft=(mode.rect.width-modeIconSize-modeGap-nameWidth)*.5f;
            WoodenLobbyIcon(mode,ModeIcon(SelectedLobbyMode),new Rect(modeLeft,(84-modeIconSize)*.5f,modeIconSize,modeIconSize));
            SetRect(modeName.rectTransform,new Rect(modeLeft+modeIconSize+modeGap,0,nameWidth,84));
            FitLobbyAmount(modeName,24);
#if !ERONYA_BOT_BETA
            Label(mode,"▼",new Rect(340,23,30,38),20,LobbyPaper);
#endif
            bool tutorial=CanResumeTutorial;
#if !ERONYA_BOT_BETA
            if(!tutorial && SelectedLobbyMode=="duel")PrepareExistingDuelLobby();
#endif
            var play=LobbyButton(page,tutorial?(CanResumeFirstContactTutorial?"Resume first contact tutorial":"Resume tutorial"):"BATALLA",new Rect(142,top+92,380,108),()=>{if(tutorial)StartNextTutorial();else PlaySelectedLobbyMode();},true,"UI_tap_principal");
            var caption=Label(play,tutorial?(GameText.Spanish?"CONTINUAR TUTORIAL":"CONTINUE TUTORIAL"):GameText.Battle,new Rect(8,0,364,108),tutorial?25:42,LobbyInk,FontStyle.Bold);
            if (!tutorial)
            {
                const float iconSize=58, gap=9;
                float wordWidth=Mathf.Ceil(caption.preferredWidth)+4;
                float left=(play.rect.width-iconSize-gap-wordWidth)*.5f;
                WoodenLobbyIcon(play,ModeIcon(SelectedLobbyMode),new Rect(left,(108-iconSize)*.5f,iconSize,iconSize));
                SetRect(caption.rectTransform,new Rect(left+iconSize+gap,0,wordWidth,108));
            }
        }
        void PlaySelectedLobbyMode()
        {
#if ERONYA_BOT_BETA
            if(!enteringOfflineMatch)StartChosenMatch();
#else
            if(SelectedLobbyMode=="bot")StartChosenMatch();
            else if(SelectedLobbyMode=="duel")OpenAutomaticDuel();
            else OpenOnline();
#endif
        }
        void ShowLobbyBattleModes()
        {
#if !ERONYA_BOT_BETA
            var box=LobbyModal("Battle modes",GameText.Spanish?"MODO DE PARTIDA":"BATTLE MODE",272,416,CloseModal);
            string[] modes={"duel","bot","friend"};
            for(int i=0;i<modes.Length;i++)
            {
                string mode=modes[i];bool selected=SelectedLobbyMode==mode;
                var option=LobbyButton(box,"mode-"+mode,new Rect(16,88+i*108,460,96),()=>
                {
                    PlayerPrefs.SetString(LobbyPreferenceKey("mode"),mode);PlayerPrefs.Save();
                    if(mode=="duel")online?.PrimeDuelLatency();
                    CloseModal();RenderPage();
                    if(mode=="friend")OpenOnline();
                },selected,selected?"UI_panel_cerrar":"UI_modo_cambiar");
                WoodenLobbyIcon(option,ModeIcon(mode),new Rect(17,8,80,80));
                Label(option,LobbyModeName(mode),new Rect(112,0,334,96),27,selected?LobbyInk:LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
            }
#endif
        }
        RectTransform LobbyModal(string name,string title,float y,float height,Action close)
        {
            var box=RoomModal(name,title,y,height,close);
            var button=box.GetComponentInChildren<Button>();
            SetRect((RectTransform)button.transform,new Rect(396,2,84,84));
            var caption=button.GetComponentInChildren<Text>();SetRect(caption.rectTransform,new Rect(8,8,68,68));
            var heading=box.GetComponentsInChildren<Text>().First(t=>t!=caption);SetRect(heading.rectTransform,new Rect(20,16,366,48));
            return box;
        }
        void ShowLobbyNotice(string title,string message)
        {
            var box=LobbyModal("Lobby notice",title,320,284,CloseModal);
            LobbyNumber(box,message,new Rect(25,96,442,100),21,LobbyPaper);
        }
        public void ShowBattleCard()
        {
            ReloadGuestAvailability();
            var box=LobbyModal("Battle card",GameText.Spanish?"TARJETA DE BATALLA":"BATTLE CARD",155,642,CloseModal);
            var info=HudPlate(box,"Player information",new Rect(16,86,460,201),new Color32(248,241,221,255),14);
            ProfileAvatar(info,SelectedProfileAvatar,new Rect(14,17,124,124),ShowProfileAvatars,soundId:"UI_panel_abrir");
            LobbyNumber(info,GameText.Spanish?"CAMBIAR ICONO":"CHANGE ICON",new Rect(10,150,132,28),12,LobbyInk);
            var name=Label(info,PlayerDisplayName("Player One"),new Rect(155,15,291,46),28,LobbyInk,FontStyle.Bold,TextAnchor.MiddleLeft);name.supportRichText=false;
            name.resizeTextForBestFit=true;name.resizeTextMinSize=13;name.resizeTextMaxSize=28;
            LobbyNumber(info,(GameText.Spanish?"NIVEL ":"LEVEL ")+(progress!=null?progress.Level.ToString():"0"),new Rect(155,69,285,30),19,LobbyInk,TextAnchor.MiddleLeft);
            int needed=progressionConfig!=null&&progress!=null?progressionConfig.Requirement(progress.Level):100;
            Panel(info,"XP track",new Rect(155,111,284,12),LobbyInk,false);
            if(progress!=null)Panel(info,"XP progress",new Rect(157,113,280*Mathf.Clamp01((float)progress.Experience/Mathf.Max(1,needed)),8),new Color32(123,181,157,255),false);
            LobbyNumber(info,progress!=null?progress.Experience+" / "+needed+" XP":"0 XP",new Rect(155,137,285,30),19,LobbyInk,TextAnchor.MiddleLeft);
            LobbyNumber(info,GameText.Spanish?"VER PROGRESO":"VIEW PROGRESS",new Rect(155,172,285,20),12,LobbyInk,TextAnchor.MiddleLeft);
            var progressHit=HitArea(info,"Open player progression",new Rect(149,63,297,132));
            progressHit.gameObject.AddComponent<Button>().onClick.AddListener(()=>ClickWithSound(ShowProgression,"UI_panel_abrir"));
            BattleCardStat(box,"Collection",GameText.Spanish?"COLECCIÓN":"COLLECTION",Match.Config.Units.Count(d=>OwnsCollectionCharacter(d))+" / "+Match.Config.Units.Count(CanRevealCollectionCharacter),new Rect(16,304,222,108));
            BattleCardStat(box,"Matches",GameText.Spanish?"PARTIDAS":"MATCHES",progress!=null?progress.CompletedMatches.Count.ToString():"0",new Rect(254,304,222,108));
            var monster=HudPlate(box,"Featured Monster",new Rect(16,430,460,118),new Color32(248,241,221,255),14);
            Portrait(monster,chosen,new Rect(14,5,100,105));
            LobbyNumber(monster,GameText.Spanish?"MONSTER ACTUAL":"CURRENT MONSTER",new Rect(130,20,311,28),14,LobbyInk,TextAnchor.MiddleLeft);
            Label(monster,Match.Config.Get(chosen)?.DisplayName??chosen,new Rect(130,52,311,45),28,LobbyInk,FontStyle.Bold,TextAnchor.MiddleLeft);
            DrawPublicPlayerId(box);
        }
        void BattleCardStat(Transform parent,string name,string title,string value,Rect rect)
        {
            var panel=HudPlate(parent,name,rect,new Color32(248,241,221,255),14);
            LobbyNumber(panel,title,new Rect(8,11,rect.width-16,26),15,LobbyInk);
            LobbyNumber(panel,value,new Rect(8,44,rect.width-16,47),29,LobbyInk);
        }
        public void ShowProfileAvatars()
        {
            bool ready=ReloadGuestAvailability();var available=ready?AvailableProfileAvatars:Array.Empty<string>();
            var box=LobbyModal("Profile icons",GameText.Spanish?"ELIGE TU ICONO":"CHOOSE YOUR ICON",60,822,ShowBattleCard);
            LobbyNumber(box,GameText.Spanish?"Consigue al personaje y sus 3 Tricks permanentes.":"Obtain the character and all 3 permanent Tricks.",new Rect(18,80,456,49),17,LobbyPaper);
            LobbyNumber(box,(GameText.Spanish?"AVATARES: ":"AVATARS: ")+available.Length+" / "+Match.Config.Units.Count(CanRevealCollectionCharacter),new Rect(18,129,456,28),16,LobbyGold);
            var viewport=HitArea(box,"Avatar viewport",new Rect(16,165,460,634));viewport.gameObject.AddComponent<RectMask2D>();
            var units=Match.Config.Units.Where(CanRevealCollectionCharacter).OrderBy(d=>d.DisplayName,StringComparer.CurrentCultureIgnoreCase).ToArray();
            int rows=Mathf.CeilToInt((units.Length+1)/4f);
            var content=Panel(viewport,"Avatar content",new Rect(0,0,460,Mathf.Max(634,rows*144)),Color.clear,false);
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();scroll.viewport=viewport;scroll.content=content;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;scroll.scrollSensitivity=35;
            ProfileAvatar(content,LobbyAvatarSelection.DefaultId,new Rect(5,4,104,104),()=>SelectProfileAvatar(LobbyAvatarSelection.DefaultId),selected:SelectedProfileAvatar==LobbyAvatarSelection.DefaultId);
            LobbyNumber(content,GameText.Spanish?"NEUTRO":"NEUTRAL",new Rect(0,111,114,27),14,LobbyPaper);
            for(int i=0;i<units.Length;i++)
            {
                var unit=units[i];string id=unit.Id;int index=i+1;float x=(index%4)*115,y=(index/4)*144;bool unlocked=available.Contains(id,StringComparer.Ordinal);
                ProfileAvatar(content,id,new Rect(x+5,y+4,104,104),()=>{if(unlocked)SelectProfileAvatar(id);else ShowProfileAvatarRequirement(unit);},!unlocked,SelectedProfileAvatar==id,soundId:unlocked?"UI_seleccionar":"UI_bloqueado");
                LobbyNumber(content,units[i].DisplayName,new Rect(x,y+111,114,27),14,LobbyPaper);
            }
        }
        void ShowProfileAvatarRequirement(MonsterPouch.Gameplay.Match.UnitDefinition unit)
        {
            if(!CanRevealCollectionCharacter(unit))return;
            var box=LobbyModal("Avatar requirement",unit.DisplayName,268,408,ShowProfileAvatars);
            ProfileAvatar(box,unit.Id,new Rect(188,88,116,116),locked:true);
            int tricks=unit.Tricks?.Count(trick=>trick!=null&&guestProfile?.OwnsAbility(unit.Id,trick.Id)==true)??0;
            string detail=GameText.Spanish?"Consigue este personaje y sus 3 Tricks permanentes.":"Obtain this character and all 3 permanent Tricks.";
            detail+="\n"+(GameText.Spanish?"Personaje: ":"Character: ")+(OwnsCollectionCharacter(unit)?(GameText.Spanish?"obtenido":"owned"):(GameText.Spanish?"pendiente":"locked"));
            detail+="\nTricks: "+tricks+" / 3";
            LobbyNumber(box,detail,new Rect(24,220,444,150),20,LobbyPaper);
        }
        public bool SelectProfileAvatar(string id)
        {
            if(!ReloadGuestAvailability()||(id!=LobbyAvatarSelection.DefaultId&&!AvailableProfileAvatars.Contains(id,StringComparer.Ordinal)))return false;
            PlayerPrefs.SetString(LobbyAvatarSelection.PreferenceKey(guestProfile.ProfileId),id);PlayerPrefs.Save();
            CloseModal();RenderPage();ShowBattleCard();return true;
        }
        void RenderDockedNavigation()
        {
            menuNavigation=Panel(CanvasRoot,"Menu navigation",new Rect(0,0,540,960),Color.clear,false);
            Vector2 lower=ToCanvas(Vector2.zero),upper=ToCanvas(new Vector2(Screen.width,Screen.height));
            Panel(menuNavigation,"Navigation",new Rect(lower.x,LobbyFooterTop,upper.x-lower.x,lower.y-LobbyFooterTop),LobbyInk,false);
            HudPlate(menuNavigation,"Navigation edge",new Rect(lower.x,LobbyFooterTop,upper.x-lower.x,2),new Color32(91,133,142,255),1);
            string[] labels={GameText.Spanish?"TIENDA":"SHOP","BRIEF",GameText.Battle,"PLAZA",GameText.Spanish?"DESAFÍOS":"CHALLENGES"};
            string[] icons={"shop","brief","battle",null,"challenges"};
            for(int i=0;i<5;i++)
            {
                int index=i;bool plaza=index==3;bool selected=menuTab==index;float lift=selected?8:0;
                Action navigate=plaza&&!PlazaTabAvailable?null:()=>NavigateMenu(index);
                var tab=LobbyButton(menuNavigation,"nav-"+labels[i],new Rect(3+i*108,LobbyFooterTop+3-lift,102,101+lift),navigate,selected,selected?null:"UI_cambiar_pestana");
                var face=tab.GetComponent<LobbyControlFace>();
                if(!selected){face.Fill=new Color32(45,64,80,255);face.Edge=LobbyInk;face.Shine=new Color32(72,100,113,255);}
                if(plaza)
                {
                    Image(tab,Resources.Load<Sprite>("MonsterPouch/UI/Lobby/plaza-social"),new Rect(11,4,80,68+lift));
                    if(!PlazaTabAvailable)LobbyLock(tab,new Rect(71,3,28,28),new Color32(201,217,232,255));
                }
                else WoodenLobbyIcon(tab,icons[i],new Rect(11,4,80,68+lift));
                var label=Label(tab,labels[i],new Rect(1,75+lift,100,22),18,selected?LobbyInk:LobbyPaper);
                label.resizeTextForBestFit=true;label.resizeTextMinSize=13;label.resizeTextMaxSize=18;
            }
        }
    }
}
