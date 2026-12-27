using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        const string DeckKey="monster-pouch.decks.v1";
        DeckLibrary decks;
        string menuPage="home";
        int collectionPickerSlot=-2;
        RectTransform collectionActions;
        Sprite homeBackground,deckBackground;
        Color blueFrame=new Color(.03f,.15f,.43f),brightBlue=new Color(.03f,.45f,.87f),paper=new Color(.87f,.97f,1);
        bool ModernMenu=>Match.Config.Units.Any(d=>d!=null&&d.UsesDocumentedRules);
        public int ActiveDeck=>decks?.Active??0;
        public string MenuPage=>menuPage;

        void LoadDecks()
        {
            CardTableTheme.MigrateSelection();
            LoadDeckStorage();
            ApplyDeck();
            LoadTableArtwork();
        }
        void ApplyDeck()
        {
            chosen=decks.Current.Monster;chosenWhelps.Clear();
            foreach(string id in decks.Current.Whelps)if(!string.IsNullOrEmpty(id))chosenWhelps.Add(id);
        }
        void PersistDeck()
        {
            SaveDeckStorage();
        }
        public void SelectDeck(int index)
        {
            if(Match.Phase!=MatchPhase.Menu||index<0||index>=DeckLibrary.DeckCount)return;
            if(briefDrawerClosing)return;
            decks.Active=index;ApplyDeck();PersistDeck();
            if(!RefreshOpenBriefAfterDeckChange()){CloseModal();RenderPage();}
        }
        public void OpenDecks(){NavigateMenu(1);}
        public void OpenHome(){NavigateMenu(2);}

        void RenderModernMenu()
        {
            if(decks==null)LoadDecks();
            LoadTableArtwork();
            if(RenderStarterSelection())return;
            RefreshDeckAvailability();
            CloseBankContents();
            selectedOfferSlot=-1;lastBriefRound=0;shownPouch=null;briefOpen=briefTarget=0;
            rerollSequence++;rerollBusy=rerollClosing=false;
            if(menuPage=="plaza"&&PlazaTabAvailable)RenderPlazaTab();else if(menuPage=="decks")RenderDeckRoom();else if(menuPage=="shop"||menuPage=="challenges")RenderComingSoon();else RenderHomeRoom();
            RenderNavigation();
            RenderDeckStorageNotice();
        }
        void Backdrop(Sprite sprite)
        {
            // Every menu page keeps the selected Home artwork and its original aspect.
            if(Match.Phase==MatchPhase.Menu&&RenderPaintedLobby())return;
            screenBackdrop.sprite=null;screenBackdrop.color=PixelScenery.MarginColor;
            Vector2 lower=ToCanvas(Vector2.zero),upper=ToCanvas(new Vector2(Screen.width,Screen.height));
            Rect visible=Rect.MinMaxRect(lower.x,upper.y,upper.x,lower.y);
            var root=Panel(page,"Menu background",visible,Color.clear,false);
            root.gameObject.AddComponent<RectMask2D>();
            var plane=Panel(root,"Square scenery",new Rect(-450-visible.x,-240-visible.y,1440,1440),Color.clear,false);
            var image=plane.gameObject.AddComponent<Image>();
            plane.gameObject.AddComponent<SquareSceneryView>().Configure(image,sprite);
        }

        RectTransform BluePanel(Transform parent,string name,Rect rect,Color? fill=null)
        {
            var rounded = HudPlate(parent, name, rect, fill ?? blueFrame, 17f);
            rounded.GetComponent<Image>().raycastTarget = true;
            var shadow = rounded.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(.03f, .07f, .11f, .38f);
            shadow.effectDistance = new Vector2(0, -3);
            return rounded;
        }

        RectTransform GameButton(Transform parent,string label,Rect rect,Action action,bool primary=false,int size=20,string soundId="UI_tap_suave")
        {
            var panel=Panel(parent,label,rect,Color.clear,false);
            var hit=panel.gameObject.AddComponent<Image>();hit.raycastTarget=true;
            var b=panel.gameObject.AddComponent<Button>();b.onClick.AddListener(()=>InvokeTutorialControl(panel,action,soundId));
            RetroButtonMotion.Attach(panel,b,primary?CardTableTheme.PrimaryButton:CardTableTheme.Button,true);
            var text=Label(panel,label,new Rect(6,6,rect.width-12,rect.height-12),size,primary?CardTableTheme.PrimaryButtonText:CardTableTheme.ButtonText,FontStyle.Bold);
            // A selected tab and a small caption use the same naturally heavy face.
            // Selection changes the button color, never its typeface or weight.
            text.font=headingFont??font;text.fontStyle=FontStyle.Normal;
            var shadow=text.gameObject.AddComponent<Shadow>();shadow.effectDistance=new Vector2(0,-1);shadow.effectColor=new Color(0,0,0,.16f);
            return panel;
        }
        void Figure(Transform parent,string id,Rect rect,bool groundAligned=true,bool animate=false,bool previewOnOpen=false,LobbyArtworkContext context=LobbyArtworkContext.Standard,Color? color=null,
            UnitArt frozen=null,PlayableMenuIdle measuredIdle=null)
        {
            var data=frozen??CharacterUiArtwork.GetCharacter(id)?.Visuals??art?.Get(id);
            rect=CharacterMenuFigureLayout.Frame(rect,id,data,groundAligned,parent.name);
            // The shared authored idle renderer is the primary path, even when
            // a character has no profile portrait. Fallback is full-body idle.
            var figure=Panel(parent,"Art",rect,Color.clear,false);
            var image=figure.gameObject.AddComponent<Image>();
            // Only the current tray card supplies its own freshly measured illustration.
            // Missing art and directional clips keep both original fallback paths.
            if(measuredIdle!=null&&!measuredIdle.MatchesIllustration(frozen,id))measuredIdle=null;
            image.sprite=measuredIdle?.Reference??CharacterSkinArtwork.Preview(CharacterSkinArtwork.Variant(data))??PlayableMenuIdle.FigureSprite(id,data);
            image.preserveAspect=true;
            image.raycastTarget=false;image.color=color??Color.white;
            image.enabled=image.sprite!=null;
            if(groundAligned)
            {
                // Keep the original idle portrait resting on the pedestal.
                image.rectTransform.pivot=new Vector2(.5f,0);
                image.rectTransform.anchoredPosition=new Vector2(rect.center.x,-rect.yMax);
            }
            bool useLobbyView=Match!=null&&Match.Phase==MatchPhase.Menu;
            if(animate)image.gameObject.AddComponent<LobbyPersonality>().Configure(id,rect.height,LobbyDirector,Match.Config.Get(id)?.IsMonster??false,previewOnOpen,context,useLobbyView);
            else
            {
                var shadow=new GameObject("Contact shadow",typeof(RectTransform));
                var shadowRect=(RectTransform)shadow.transform;shadowRect.SetParent(image.transform,false);
                shadowRect.anchorMin=Vector2.zero;shadowRect.anchorMax=Vector2.one;shadowRect.offsetMin=shadowRect.offsetMax=Vector2.zero;
                shadow.AddComponent<LobbyContactShadow>();
                var child=new GameObject("Original idle",typeof(RectTransform));
                var bounds=(RectTransform)child.transform;bounds.SetParent(image.transform,false);
                bounds.anchorMin=Vector2.zero;bounds.anchorMax=Vector2.one;bounds.offsetMin=bounds.offsetMax=Vector2.zero;
                var drawing=child.AddComponent<LobbyFrameGraphic>();
                drawing.color=color??Color.white;
                if(drawing.ConfigureFigure(id,false,context,useLobbyView,frozen,measuredIdle))image.enabled=false;else Destroy(child);
            }
        }
        void RenderHomeRoom()
        {
            if (!RenderPaintedLobby()) Backdrop(homeBackground);
            var characterBounds = LobbyCharacterWithGroundClearance();
            if (HasLobbyCharacter(chosen) && !RenderLobbyPedestal(new Vector2(characterBounds.center.x,characterBounds.yMax)))
                Pedestal(new Rect(142,characterBounds.yMax-7,256,36));
            RenderLobbyHeader();
            var pick=HitArea(page,"Choose featured Monster",characterBounds);
            if(!string.IsNullOrEmpty(chosen))Figure(pick,chosen,new Rect(12,0,200,230),true,true,context:LobbyArtworkContext.BattleHome);
            else Label(pick,GameText.Spanish?"CAMINO DE ERONYA":"ERONYA ROAD",new Rect(12,80,200,80),25,LobbyPaper,FontStyle.Bold);
            pick.gameObject.AddComponent<Button>().onClick.AddListener(()=>ClickWithSound(OpenDecks,"UI_heroe_seleccionar"));
            RenderLobbyBattleControls();
        }
        void StartChosenMatch()=>StartChosenMatchAfterLoad(null);
        void StartChosenMatchAfterLoad(System.Action onPrepared)
        {
            if(!PrepareCurrentDeckForMatch()){RenderPage();return;}
            SelectedId=null;CloseModal();StartCoroutine(EnterOfflineMatchWithLoading(onPrepared));
        }
        void RenderDeckRoom()
        {
            Backdrop(deckBackground);
            ShadeBriefScenery();
            var cabinet=Panel(page,"Brief cabinet",new Rect(0,0,540,850),Color.clear,false);
            cabinet.gameObject.AddComponent<LobbyCabinetPalette>();
            var bays=Panel(cabinet,"Display bays",new Rect(0,0,540,800),Color.clear,false);
            DisplayCabinet(cabinet,bays);
            var monster=HitArea(bays,"deck-monster",MenuRect(new Rect(162,189,216,122),291f/960));
            if(!string.IsNullOrEmpty(chosen))Figure(monster,chosen,CharacterMenuFigureLayout.ShelfFrame(216,true),true,context:LobbyArtworkContext.DeckShelf);
            else Label(monster,"+",new Rect(41,-3,134,105),48,Color.white,FontStyle.Bold);
            monster.gameObject.AddComponent<Button>().onClick.AddListener(()=>OpenShelfSlot(-1));
            for(int i=0;i<7;i++)
            {
                int slot=i;bool upper=i<4;float width=upper?116:145;
                float center=upper?84+i*124:new[]{100f,270f,440f}[i-4];
                float x=center-width*.5f;float y=upper?414:612;
                var hit=HitArea(bays,"deck-slot-"+i,MenuRect(new Rect(x,y,width,130),(y+98)/960));
                string id=decks.Current.Whelps[i];
                if(!string.IsNullOrEmpty(id))
                {
                    Figure(hit,id,CharacterMenuFigureLayout.ShelfFrame(width,false,upper),true,context:LobbyArtworkContext.DeckShelf);
                }
                else Label(hit,"+",new Rect(0,12,width,77),48,Color.white,FontStyle.Bold);
                hit.gameObject.AddComponent<Button>().onClick.AddListener(()=>OpenShelfSlot(slot));
            }
            DrawBriefCount(cabinet);
        }

        // This is shelf occupancy. A starter can play with fewer pieces than the shelf holds.
        const string BriefCountName="Brief required count";
        Rect BriefCountBounds=>MenuRect(new Rect(211,780,118,54),1);
        string BriefSlotCount=>decks.Current.Whelps.Count(id=>!string.IsNullOrEmpty(id))+"/"+MatchConfig.MaxWhelpTypes;

        void DrawBriefCount(RectTransform cabinet)
        {
            var plate=Panel(cabinet,BriefCountName,BriefCountBounds,Color.clear,false);
            var image=plate.gameObject.AddComponent<Image>();
            image.sprite=Resources.Load<Sprite>("MonsterPouch/UI/Lobby/brief-slot-count-plaque-v1");
            image.enabled=image.sprite!=null;image.preserveAspect=true;image.raycastTarget=false;
            var count=Label(plate,BriefSlotCount,new Rect(11,5,96,44),34,Color.white,FontStyle.Bold);
            count.name="Brief count value";
            count.alignByGeometry=true;count.lineSpacing=1;
            count.resizeTextForBestFit=true;count.resizeTextMinSize=24;count.resizeTextMaxSize=34;
        }
        void RenderNavigation()=>RenderDockedNavigation();
        public void OpenCollection(){ShowCollectionPage(collectionMonsters); }
        bool browsingShelf;
        void OpenShelfSlot(int slot)
        {
            if(briefDrawerClosing)return;
            PlaySound(slot==-1?"UI_heroe_seleccionar":"UI_mini_seleccionar");
            if(compactCabinet==null){collectionFaction=BriefCollectionFilter.All;collectionScrollOffset=0;}
            OpenCharacterPicker(slot,true);
        }
        public void OpenCharacterPicker(int slot)=>OpenCharacterPicker(slot,false);
        void OpenCharacterPicker(int slot,bool allCharacters,bool animateBrief=true,float initialBriefProgress=1)
        {
            if(Match.Phase!=MatchPhase.Menu||slot < -2||slot>=Match.Config.SelectionLimit)return;
            if(decks==null)LoadDecks();
            RefreshDeckAvailability();
            if(briefDrawerClosing)return;
            bool wasCompact=compactCabinet!=null;
            browsingShelf=allCharacters&&slot!=-2;
            if(collectionPickerSlot!=slot)collectionScrollOffset=0;
            collectionPickerSlot=slot;
            // A fixed deck slot determines its candidate type below; opening it
            // must not overwrite the library's Héroes/Cachorros browsing filter.
            if(wasCompact&&slot!=-2&&menuPage=="decks")
            {
                RefreshBriefDrawer(slot);
                return;
            }
            collectionActions=null;
            CloseModal();
            var cabinet=slot!=-2 && menuPage=="decks"
                ? page.GetComponentsInChildren<RectTransform>().FirstOrDefault(rt=>rt.name=="Brief cabinet"&&rt.gameObject.activeInHierarchy) : null;
            modal=Panel(CanvasRoot,"Character selection",new Rect(0,0,540,960),new Color(.005f,.045f,.13f,cabinet==null?.8f:.001f));
            if(cabinet!=null)
            {
                OpenBriefDrawer(cabinet,slot,!wasCompact&&animateBrief,initialBriefProgress);
                return;
            }
            var box=BluePanel(modal,"Collection panel",MenuRect(new Rect(16,24,508,806+menuExtraHeight),0),paper);
            if(slot==-2)RenderCollectionTabs(box,false);
            else GameButton(box,CharacterCatalogLabels.Group(slot==-1,GameText.Spanish).ToUpperInvariant(),new Rect(12,12,404,68),()=>{},true,22);
            GameButton(box,"×",new Rect(428,12,68,68),CloseModal,false,30,"UI_panel_cerrar");
            bool monsters=slot==-2?collectionMonsters:slot==-1;
            RenderCollectionFilters(box,slot,monsters);
            PopulateCollection(box,slot,monsters);
            RaiseMenuNavigation();
        }
        void ShowCollectionPage(bool monsters)
        {
            SetCollectionCategory(monsters);
            OpenCharacterPicker(-2);
        }
        void PopulateCollection(RectTransform box,int slot,bool monsters)
            =>PopulateFactionCollection(box,slot,monsters);
        void RenderCollectionTabs(RectTransform box,bool styles)
        {
            DrawShelfTabs(box,new Rect(12,12,404,68),false,styles?CollectionSection.Maps:CollectionSection.Characters);
        }
        void ShowCollectionInfo(UnitDefinition definition) => ShowAbilityCard(new OwnedUnit(definition),false,true);
        void ShowSettings()=>ShowLobbySettings();
    }
}
