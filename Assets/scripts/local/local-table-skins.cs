using System;
using UnityEngine;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Preserve the existing numeric values and saved identities.
    public enum TableStyle { Default=0, GrandCasaHotel=1, CampoReal=2, Naturalis=3, Aquarion=4, Geothar=5, Volkanar=6, CasinoNight=7, Aireola=8 }

    public static class CardTableTheme
    {
        public const string PreferenceKey="monster-pouch.map-skin";
        // Existing preferences remain exact; new players begin with Naturalis.
        public static TableStyle Current=>FromMapId(SavedMapId());
        static string SavedMapId()
        {
            var map=PlayerPrefs.GetString(LocalAccountPreferences.Key(PreferenceKey),"");
            if(KnownMap(map))return map;
            var lobby=PlayerPrefs.GetString(LocalAccountPreferences.Key(LobbyPreferenceKey),"");
            return KnownMap(lobby)?lobby:"naturalis";
        }
        public static void MigrateSelection()=>Select(Current);
        public static string MapId(TableStyle style)
        {
            switch(style)
            {
                case TableStyle.Default:return "classic";
                case TableStyle.GrandCasaHotel:return "lounge";
                case TableStyle.CasinoNight:return "casino-night";
                case TableStyle.Aireola:return "aireola";
                case TableStyle.CampoReal:return "royal";
                case TableStyle.Aquarion:return "aquarion";
                case TableStyle.Geothar:return "geothar";
                case TableStyle.Volkanar:return "volkanar";
                default:return "naturalis";
            }
        }
        public static bool KnownMap(string id)=>id=="classic"||id=="lounge"||id=="casino-night"||id=="royal"||
            id=="naturalis"||id=="aquarion"||id=="geothar"||id=="volkanar"||id=="aireola";
        public static TableStyle FromMapId(string id)
        {
            switch(id)
            {
                case "classic":return TableStyle.Default;
                case "lounge":return TableStyle.GrandCasaHotel;
                case "casino-night":return TableStyle.CasinoNight;
                case "aireola":return TableStyle.Aireola;
                case "royal":return TableStyle.CampoReal;
                case "aquarion":return TableStyle.Aquarion;
                case "geothar":return TableStyle.Geothar;
                case "volkanar":return TableStyle.Volkanar;
                default:return TableStyle.Naturalis;
            }
        }
        public static bool IsNation(TableStyle style)=>style==TableStyle.Naturalis||style==TableStyle.Aquarion||
            style==TableStyle.Geothar||style==TableStyle.Volkanar||style==TableStyle.Aireola;
        public static NationBoardArtwork NationArtwork(TableStyle style)=>
            Resources.Load<NationBoardArtwork>("MonsterPouch/Styles/Nations/"+MapId(style));
        public static Sprite MiniWorld(TableStyle style)=>MapMiniatureArtwork.Get(MapId(style));
        public static string Name(TableStyle style)=>style==TableStyle.GrandCasaHotel?"CASINO":
            style==TableStyle.CasinoNight?(GameText.Spanish?"TEMPLO INFINITO":"INFINITE TEMPLE"):
            style==TableStyle.Aireola?"AIREOLA":
            style==TableStyle.CampoReal?(GameText.Spanish?"CAMPO REAL":"ROYAL COURT"):
            style==TableStyle.Naturalis?"NATURALIS":style==TableStyle.Aquarion?"AQUARION":
            style==TableStyle.Geothar?"GEOTHAR":style==TableStyle.Volkanar?"VOLKANAR":
            (GameText.Spanish?"PARQUE DE JUEGOS":"PLAYGROUND");
        public const string LobbyPreferenceKey="monster-pouch.lobby-style";
        public static TableStyle Lobby=>Current;
        public static void SelectLobby(TableStyle style)=>LobbyThemeSelection.Select(MapId(style));
        public static bool IsLounge=>Lobby==TableStyle.GrandCasaHotel;
        public static bool IsRoyal=>Lobby==TableStyle.CampoReal;
        public static EnvironmentStyle LobbyDefinition=>EnvironmentStyle.Find(MapId(Lobby));
        public static Color Button=>LobbyDefinition!=null?LobbyDefinition.Button:RetroButtonMotion.Red;
        public static Color PrimaryButton=>LobbyDefinition!=null?LobbyDefinition.PrimaryButton:RetroButtonMotion.Gold;
        public static Color ButtonText=>LobbyDefinition!=null?LobbyDefinition.ButtonText:RetroButtonMotion.Cream;
        public static Color PrimaryButtonText=>LobbyDefinition!=null?LobbyDefinition.PrimaryButtonText:new Color(.18f,.16f,.14f);
        public static Color Border=>LobbyDefinition!=null?LobbyDefinition.Border:IsRoyal?new Color(.84f,.64f,.30f):IsLounge?new Color(.76f,.53f,.22f):new Color(.05f,.75f,1);
        public static Color Shine=>LobbyDefinition!=null?LobbyDefinition.Shine:IsRoyal?new Color(1,.91f,.63f,.8f):IsLounge?new Color(1,.86f,.49f,.7f):new Color(.4f,.89f,1,.9f);
        public static Color Primary=>IsRoyal?new Color(.98f,.76f,.32f):new Color(1,.72f,.05f);
        public static Color PrimaryBorder=>IsRoyal?new Color(1,.93f,.68f):new Color(1,.94f,.42f);
        public static void Select(bool lounge)=>Select(lounge?TableStyle.GrandCasaHotel:TableStyle.Default);
        public static void Select(TableStyle style)
        {
            PlayerPrefs.SetString(LocalAccountPreferences.Key(PreferenceKey),MapId(style));
            PlayerPrefs.SetString(LocalAccountPreferences.Key(LobbyPreferenceKey),MapId(style));
            PlayerPrefs.Save();
        }
    }

    public sealed partial class LocalGameUI
    {
        TableStyle? renderedArenaStyle,requestedArenaStyle;
        bool selectingMenuMap;
        MapIrisTransition mapTransition;
        bool roundMapTransitionPending;
        int roundMapTransitionGeneration;
        CanvasGroup mapInputGate;
        bool mapInputWasInteractive,mapInputWasBlocking;
        public bool MapTransitionActive=>mapTransition!=null&&mapTransition.IsRunning;
        void BlockMapTransitionInput()
        {
            if(mapInputGate!=null||CanvasRoot==null)return;
            mapInputGate=CanvasRoot.GetComponent<CanvasGroup>();
            if(mapInputGate==null)mapInputGate=CanvasRoot.gameObject.AddComponent<CanvasGroup>();
            mapInputWasInteractive=mapInputGate.interactable;mapInputWasBlocking=mapInputGate.blocksRaycasts;
            mapInputGate.interactable=false;mapInputGate.blocksRaycasts=false;
        }
        void RestoreMapTransitionInput()
        {
            if(mapInputGate!=null)
            {mapInputGate.interactable=mapInputWasInteractive;mapInputGate.blocksRaycasts=mapInputWasBlocking;}
            mapInputGate=null;
        }
        void UpdateMapTransitionInput()
        {
            UpdateRoundAnnouncementLifetime();
            if(MapTransitionActive)return;
            PresentPendingRoundAnnouncement();
            if(Match!=null&&Match.RoundIntroductionPending)return;
            roundMapTransitionPending=false;RestoreMapTransitionInput();
        }
        void CancelRoundMapTransitionOnMenu()
        {
            if(Match.Phase==MatchPhase.Menu)CancelRoundMapTransition();
        }
        void CancelRoundMapTransition()
        {
            roundMapTransitionGeneration++;
            CancelRoundAnnouncement();
            if(!roundMapTransitionPending)return;
            roundMapTransitionPending=false;
            if(mapTransition!=null)mapTransition.Cancel();
            requestedArenaStyle=renderedArenaStyle;RestoreMapTransitionInput();
        }
        void BeginRoundMapTransition(Action complete)
        {
            if(complete==null)return;
            if(this==null||!isActiveAndEnabled||CanvasRoot==null||Match.Phase!=MatchPhase.RoundResult)
            {complete();return;}
            if(roundMapTransitionPending)return;
            CancelRoundAnnouncement();
            var owner=Match;string session=owner.SessionId;int round=owner.Round;
            int generation=++roundMapTransitionGeneration;roundMapTransitionPending=true;
            var style=owner.IsTraining?CardTableTheme.Current:
                CardTableTheme.FromMapId(((round+1)&1)==1?owner.HostMap:owner.GuestMap);
            selectingMenuMap=false;requestedArenaStyle=style;
            StopMenuSlide();boardGesture.Cancel();EndDragPreview();BlockMapTransitionInput();
            if(mapTransition==null)mapTransition=MapIrisTransition.Create(transform);
            mapTransition.SetViewport(sceneryCamera.rect);
            mapTransition.Play(style,()=>
            {
                if(!roundMapTransitionPending||generation!=roundMapTransitionGeneration||
                    Match!=owner||owner.SessionId!=session||owner.Round!=round||owner.Phase!=MatchPhase.RoundResult)return;
                // The controller alone mutates the round. Changed may rebuild the
                // page here, but ApplyRoundMap cannot start another iris.
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
                double qa14RoundChange=UnityEngine.Time.realtimeSinceStartupAsDouble;
#endif
                complete();
                if(!roundMapTransitionPending||generation!=roundMapTransitionGeneration||
                    Match!=owner||owner.Phase==MatchPhase.Menu)return;
                SetArenaStyle(DisplayedArenaStyle);RenderPage();
#if UNITY_ANDROID && DEVELOPMENT_BUILD && !UNITY_EDITOR
                UnityEngine.Debug.LogFormat(UnityEngine.LogType.Log,UnityEngine.LogOption.NoStacktrace,null,"[EronyaQA] RoundChange {0}ms",
                    (int)((UnityEngine.Time.realtimeSinceStartupAsDouble-qa14RoundChange)*1000));
#endif
                if(owner.SessionId==session&&owner.Round==round+1&&owner.Phase==MatchPhase.Preparation)
                    QueueRoundAnnouncement(session,owner.Round,generation,DisplayedArenaStyle);
            });
        }
        public TableStyle DisplayedArenaStyle => Match.Phase==MatchPhase.Menu || Match.IsTraining
            ? CardTableTheme.Current : CardTableTheme.FromMapId(Match.RoundMap);
        void SetArenaStyle(TableStyle style)
        {
            var arena=FindFirstObjectByType<CardTableArena>();
            if(arena!=null)arena.SetTheme(style);
            renderedArenaStyle=style;requestedArenaStyle=style;
            UpdatePlaygroundAperture(Match.Phase == MatchPhase.Menu);
        }
        void ApplyRoundMap()
        {
            if(roundMapTransitionPending)return;
            var style=DisplayedArenaStyle;
            if(renderedArenaStyle==null){SetArenaStyle(style);return;}
            // Local selection preferences intentionally still describe the old visible scene.
            // Rebuilds must not replace its pending transition with that old preference.
            if(MapTransitionActive)
            {if(requestedArenaStyle==style || (selectingMenuMap && Match.Phase==MatchPhase.Menu))return;}
            else if(renderedArenaStyle==style){requestedArenaStyle=style;return;}
            TransitionMap(style,false);
        }
        void TransitionMap(TableStyle style,bool reopenSelector)=>BeginMapTransition(style,reopenSelector,false);
        void BeginMapTransition(TableStyle style,bool reopenSelector,bool saveSelection)
        {
            if(MapTransitionActive && requestedArenaStyle==style && selectingMenuMap==saveSelection)return;
            selectingMenuMap=saveSelection;BlockMapTransitionInput();
            requestedArenaStyle=style;StopMenuSlide();boardGesture.Cancel();EndDragPreview();
            if(mapTransition==null)mapTransition=MapIrisTransition.Create(transform);
            mapTransition.SetViewport(Match.Phase == MatchPhase.Menu ? new Rect(0, 0, 1, 1) : sceneryCamera.rect);
            mapTransition.Play(style,()=>
            {
                if(saveSelection)CardTableTheme.Select(style);
                SetArenaStyle(style);
                if(Match.Phase==MonsterPouch.Gameplay.Match.MatchPhase.Menu)
                {
                    LoadTableArtwork();RenderPage();
                    if(reopenSelector)ShowTableSkins();
                }
            });
        }

        void LoadTableArtwork()
        {
            var style=CardTableTheme.LobbyDefinition;
            // All nine selectable maps own their current artwork in the nation catalog.
            homeBackground=deckBackground=CardTableTheme.NationArtwork(CardTableTheme.Lobby)?.LobbyBackground;
            if(homeBackground==null)Debug.LogError("Missing map background: "+CardTableTheme.MapId(CardTableTheme.Lobby));
            blueFrame=CardTableTheme.IsRoyal?new Color(.30f,.13f,.10f):CardTableTheme.IsLounge?new Color(.035f,.19f,.20f):new Color(.03f,.15f,.43f);
            brightBlue=CardTableTheme.IsRoyal?new Color(.56f,.20f,.23f):CardTableTheme.IsLounge?new Color(.035f,.34f,.34f):new Color(.03f,.45f,.87f);
            if(style!=null){blueFrame=style.Panel;brightBlue=style.Accent;}
            paper=style!=null?style.Paper:CardTableTheme.IsRoyal?new Color(1,.96f,.86f):CardTableTheme.IsLounge?new Color(.98f,.95f,.86f):new Color(.87f,.97f,1);
        }

        static readonly TableStyle[] SelectableStyles={TableStyle.Default,TableStyle.GrandCasaHotel,TableStyle.CampoReal,
            TableStyle.Naturalis,TableStyle.Aquarion,TableStyle.Geothar,TableStyle.Volkanar,TableStyle.CasinoNight,TableStyle.Aireola};
        // Compatibility entry points all open the one player-facing MAPS gallery.
        public void ShowLobbySkins()=>ShowTableSkins();
        public void ShowMapSkins()=>ShowTableSkins();
        public void ShowTableSkins()
        {
            if(Match==null||Match.Phase!=MonsterPouch.Gameplay.Match.MatchPhase.Menu)return;
            ReloadGuestAvailability();RefreshTrophyBoardAccess();CloseModal();
            modal=Panel(CanvasRoot,"Map gallery",new Rect(0,0,540,960),Color.clear);
            Panel(modal,"Map gallery surface",MapGalleryVisibleRect(),new Color32(219,224,224,255)).gameObject.AddComponent<MapGalleryBackdrop>();
            var header=Panel(modal,"Map gallery header",MenuRect(new Rect(16,24,508,100),0),Color.clear,false);
            RenderCollectionTabs(header,true);
            GameButton(header,"×",new Rect(428,12,68,68),OpenDecks,false,30);
            Label(modal,GameText.Spanish?"ELIGE TU MAPA":"CHOOSE YOUR MAP",MenuRect(new Rect(24,110,492,34),0),24,new Color32(37,53,59,255),FontStyle.Bold,TextAnchor.MiddleLeft);
            RenderMapGallery(modal);modal.gameObject.AddComponent<StyleSelectorTouchTargets>().Refresh();RaiseMenuNavigation();
        }
        public void SelectLobbyStyle(TableStyle style)=>SelectTableSkin(style);
        public void SelectLobbyStyle(string id)
        {
            if(CardTableTheme.KnownMap(id))SelectTableSkin(CardTableTheme.FromMapId(id));
        }
        public void SelectTableSkin(bool lounge)=>SelectTableSkin(lounge?TableStyle.GrandCasaHotel:TableStyle.Default);
        public void SelectTableSkin(TableStyle style)=>SelectTableSkin(style,true);
        void SelectTableSkin(TableStyle style,bool reopenSelector)
        {
            if(Match.Phase!=MonsterPouch.Gameplay.Match.MatchPhase.Menu)return;
            if(!ReloadGuestAvailability()||!CanSelectTrophyBoard(style))return;
            if(renderedArenaStyle==style&&!MapTransitionActive)
            {CardTableTheme.Select(style);LoadTableArtwork();RenderPage();if(reopenSelector)ShowTableSkins();return;}
            BeginMapTransition(style,reopenSelector,true);
        }
    }

    // Quiet light variation belongs to the scenery, independent of character gestures.
    // It uses native geometry and never moves the podiums beneath the figures.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LobbyRoomAmbience:MaskableGraphic
    {
        float lastLight;
        protected override void Awake(){base.Awake();raycastTarget=false;}
        void Update()
        {
            float light=.075f+.009f*Mathf.Sin(Time.unscaledTime*.55f);
            if(Mathf.Abs(light-lastLight)<.0003f)return;
            lastLight=light;SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var r=rectTransform.rect;
            Glow(vh,r,new Vector2(40,165),new Vector2(48,72),lastLight);
            Glow(vh,r,new Vector2(500,165),new Vector2(48,72),lastLight);
        }
        static void Glow(VertexHelper vh,Rect r,Vector2 center,Vector2 radius,float alpha)
        {
            int start=vh.currentVertCount;
            var c=new Vector2(r.x+center.x,r.yMax-center.y);
            vh.AddVert(c,new Color(1,.78f,.38f,alpha),Vector2.zero);
            const int segments=32;
            for(int i=0;i<=segments;i++)
            {
                float t=i*Mathf.PI*2/segments;
                vh.AddVert(c+new Vector2(Mathf.Cos(t)*radius.x,Mathf.Sin(t)*radius.y),new Color(1,.78f,.38f,0),Vector2.zero);
                if(i>0)vh.AddTriangle(start,start+i,start+i+1);
            }
        }
    }
}
