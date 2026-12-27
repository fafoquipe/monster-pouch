using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI : MonoBehaviour
    {
        public Sprite MoonIcon, RerollIcon, BriefArt, BenchArt, ClosedBriefArt;
        [Header("Sell feedback")]
        [SerializeField, Min(.1f)] float sellMoonkenTravelDuration=.58f;
        [SerializeField, Range(0,.15f)] float sellMoonkenStagger=.045f;
        [SerializeField, Min(.05f)] float currencyPunchDuration=.24f;
        [SerializeField, Range(1f,1.4f)] float currencyPunchScale=1.22f;
        public MatchController Match { get; private set; }
        public string SelectedId { get; private set; }
        OwnedUnit selectedOwned;
        public OwnedUnit SelectedOwned => SelectedId==null||Match?.Player==null?null:
            selectedOwned!=null&&selectedOwned.Definition.Id==SelectedId&&Match.Player.Owns(selectedOwned)
                ?selectedOwned:Match.Player.FindOwned(SelectedId,false);
        public Camera GameCamera { get; private set; }
        public RectTransform CanvasRoot { get; private set; }
        UnitArtCatalog art;
        MatchConfig visualConfig;
        bool ownsArtCatalog;
        ProjectileArtCatalog projectileArt;
        ProjectileVisualRegistry projectileVisuals;
        Font font;
        PhaseCountdownHud phaseCountdown;
        Font headingFont;
        Font symbolFont;
        Sprite briefDisplay, briefBodySprite, briefLidSprite;
        RectTransform briefLid, briefContents;
        CanvasGroup briefContentsGroup;
        Image briefBodyImage, briefLidImage, briefClosedImage;
        float briefOpen, briefTarget;
        int lastBriefRound;
        PouchState shownPouch;
        bool rerollBusy, rerollClosing;
        PouchOffer[] closingDuelOffers;
        int[] closingDuelPrices;
        int closingDuelVersion;
        bool refreshClosedOffers;
        bool useClosingOffers=>rerollClosing && closingDuelOffers!=null && Match.AuthorityControlled && briefOpen>.4f;
        int rerollSequence;
        int selectedOfferSlot=-1;
        long selectedOfferToken;
        public float BriefOpenAmount => briefOpen;
        public bool BriefReady => Match.Phase==MatchPhase.Preparation && !Match.Paused && !Match.OnlineReady && !rerollBusy && briefOpen>=.999f
            && !MapTransitionActive && !roundMapTransitionPending && !Match.RoundIntroductionPending;
        public int SelectedOfferSlot => selectedOfferSlot;
        RectTransform briefDrop, benchDrop, dragGhost, currencyCounter, currencyIcon;
        float currencyPopStarted=-1,currencyPopInitialScale=1;
        PouchState currencyPopPlayer;
        int currencyPopRound;
        RectTransform page,effects,activeModal;
        RectTransform modal
        {
            get=>activeModal;
            set
            {
                if(activeModal!=value&&!renderingMenuPreview)EndCharacterSkinCommerceDetail();
                activeModal=value;
                if(phaseCountdown!=null)phaseCountdown.Suppressed=value!=null||MapTransitionActive||(Match!=null&&Match.IsTraining);
            }
        }
        CanvasScaler canvasScaler;
        RectTransform fullCanvas;
        Rect lastSafeArea;
        Vector2Int lastScreen;
        Text clockText, currencyText;
        int displayedMoonkens;
        string chosen = "bugaloo";
        readonly HashSet<string> chosenWhelps = new HashSet<string>(StringComparer.Ordinal);
        public IReadOnlyCollection<string> SelectedWhelps => chosenWhelps;
        OwnedUnit inspected;
        System.Action refreshAbilityPurchase;
        // A draft can only decorate its own actor in its existing cell. Never
        // pass the temporary unit to eligibility, input or simulated combat.
        OwnedUnit VisibleUpgrade(OwnedUnit source)
        {
            if(source==null || Match==null || !(Match.AuthorityPlacementPreview is PouchState draft) ||
                source.Location!=UnitLocation.Field || Match.Player==null ||
                !Match.Player.Owned.TryGetValue(source.Definition.Id,out var original) || !ReferenceEquals(original,source) ||
                !draft.Owned.TryGetValue(source.Definition.Id,out var shown) ||
                shown.Location!=source.Location || shown.Deployment!=source.Deployment ||
                (EquippedTrickMask(source)==EquippedTrickMask(shown) && source.HasMonsterUpgrade==shown.HasMonsterUpgrade))
                return source;
            return shown;
        }
        bool inspectedEnemy;
        Text inspectStats;
        readonly BattleInfoText.RowCache inspectionTextCache = new BattleInfoText.RowCache();
        readonly Dictionary<BattleUnit, UnitPresentation> visuals = new Dictionary<BattleUnit, UnitPresentation>();
        readonly Dictionary<BattleUnit, RectTransform> bars = new Dictionary<BattleUnit, RectTransform>();
        readonly Dictionary<BattleUnit,(OwnedUnit owned,UnitVitalsUI vitals,UnitStatusBadges statuses)> barViews = new Dictionary<BattleUnit,(OwnedUnit,UnitVitalsUI,UnitStatusBadges)>();
        RectTransform vitalsRoot;
        readonly List<(RectTransform rect,float screenY,int identity)> vitalsDepth = new List<(RectTransform,float,int)>();
        readonly List<GameObject> highlights = new List<GameObject>();
        readonly PointerGesture boardGesture = new PointerGesture();
        OwnedUnit pressedUnit;
        bool pressedEnemy, boardGrabbed, rebuild;
        Vector2 lastPointer;
        AudioSource audioSource;
        EronyaMusicPlayer musicPlayer;
        AudioSource koSource;
        AudioSource selectionSource;
        int soundSequence;
        bool resolvingDrag;
        readonly Dictionary<string, AudioClip> sounds = new Dictionary<string, AudioClip>();
        Color ink = new Color(.045f,.085f,.12f, .96f), gold = new Color(1,.79f,.33f), cyan = new Color(.40f,.91f,.91f);

#if ERONYA_BOT_BETA
        BetaInternetGate betaInternetGate;
        bool PlayUpdateBlocksActions => betaInternetGate != null && betaInternetGate.Blocking;
        bool CanShowBetaConnection() => !contentViewReady || Match == null ||
            (Match.Phase == MatchPhase.Menu && !EconomyTutorialActive);
#else
        PlayUpdateGate playUpdateGate;
        ServiceStatusGate serviceStatusGate;
        bool PlayUpdateBlocksActions => (serviceStatusGate != null && serviceStatusGate.Blocking) || (playUpdateGate != null && playUpdateGate.Blocking);
#endif
        bool contentViewReady;
        async void Awake()
        {
#if !ERONYA_BOT_BETA
            OnlineAuthorityTransport.BeginScene();
#endif
#if ERONYA_BOT_BETA
            betaInternetGate=gameObject.AddComponent<BetaInternetGate>();
            await betaInternetGate.WaitForStartupAsync(CanShowBetaConnection);
            if (this == null || !isActiveAndEnabled) return;
#endif
            if (!await StartupAgeGate.WaitForEligibilityAsync(transform) || this == null || !isActiveAndEnabled) return;
#if ERONYA_BOT_BETA
            await betaInternetGate.WaitForStartupAsync(CanShowBetaConnection);
            if (this == null || !isActiveAndEnabled) return;
            AdMobRewardedProvider.RefreshConsentForKnownAge();
#else
            AdMobRewardedProvider.RefreshConsentForKnownAge();
            playUpdateGate=gameObject.AddComponent<PlayUpdateGate>();
            System.Func<bool> acceptedMatch=()=>contentViewReady && Match!=null && (Match.Phase!=MatchPhase.Menu || Match.OnlineAdmissionPrepared || EconomyTutorialActive || online!=null && online.AdmissionPending);
            playUpdateGate.DeferForActiveMatch=acceptedMatch;
            serviceStatusGate=gameObject.AddComponent<ServiceStatusGate>();
            serviceStatusGate.DeferForActiveMatch=acceptedMatch;
            serviceStatusGate.InitializeForPlayer(playUpdateGate);
            playUpdateGate.InitializeForPlayer();
            if(!await serviceStatusGate.WaitForStartupAsync())return;
            if(!await playUpdateGate.WaitForEntryAsync())return;
            await Updates.ContentUpdateClient.InitializeAsync();
            if (this == null) return;
            if(!await playUpdateGate.WaitForEntryAsync())return;
            if (!InitializeGoogleRecoveryForStartup()) return;
#endif
            SetupGuestProfile();
            if(!ProfileReadyForStartup){ShowProfileStartupFailure(RetryProfileStartup);return;}
            ContinuePlayerStartup();
        }
        void ContinuePlayerStartup()
        {
            if(!AdMobRewardedProvider.HasEligibleAgeChoice||playerStartupContinued||!ProfileReadyForStartup||PlayUpdateBlocksActions)return;
            playerStartupContinued=true;
            ClearProfileStartupFailure();
            MobileFrameRatePolicy.Initialize();
            originalSleepTimeout=Screen.sleepTimeout;
#if UNITY_ANDROID && !UNITY_EDITOR
            Screen.orientation=ScreenOrientation.Portrait;
            Screen.autorotateToLandscapeLeft=Screen.autorotateToLandscapeRight=false;
            Screen.autorotateToPortraitUpsideDown=false;
            Screen.fullScreenMode=FullScreenMode.FullScreenWindow;
            Screen.fullScreen=true;
#endif
            symbolFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            // A simple sans serif keeps small numbers (especially 5/S) legible in the HUD.
            font = Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold")??symbolFont;
            headingFont=Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular")??font;
            if(font.material.mainTexture!=null)font.material.mainTexture.filterMode=FilterMode.Bilinear;
            // Display the original transparent artwork at usable size, without its empty margin.
            if(BriefArt!=null)
            {
                briefDisplay=Sprite.Create(BriefArt.texture,new Rect(112,306,1024,640),new Vector2(.5f,.5f),100);
                // Two non-destructive slices of the original case share its hinge.
                briefBodySprite=Sprite.Create(BriefArt.texture,new Rect(112,306,1024,458),new Vector2(.5f,.5f),100);
                briefLidSprite=Sprite.Create(BriefArt.texture,new Rect(112,764,1024,182),new Vector2(.5f,.5f),100);
            }
            InitializeBattleBriefArtwork();
            var sceneBrief=GameObject.Find("briefcase");
            if(sceneBrief!=null && sceneBrief.TryGetComponent<SpriteRenderer>(out var briefRenderer))briefRenderer.enabled=false;
            art = Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt");
            projectileArt = Resources.Load<ProjectileArtCatalog>("MonsterPouch/ProjectileArt");
            Match = GetComponent<MatchController>();
            if (Match == null) Match = gameObject.AddComponent<MatchController>();
            var config = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
            if (config == null) config = MatchConfig.CreateDefault();
            visualConfig=config;
            var board = FindFirstObjectByType<BoardManager>();
            var mapper = FindFirstObjectByType<BoardWorldMapper>();
            GameCamera = Camera.main != null ? Camera.main : FindFirstObjectByType<Camera>();
            CardTableArena.Apply(board,mapper,GameCamera);
            Match.Configure(config,board,mapper);
            GameCamera?.GetComponent<BoardVisualProjection>()?.BindMatch(Match, this);
            Match.SelectedLocalMap = () => CardTableTheme.MapId(CardTableTheme.Current);
            Match.CurrentLocalTrophies = () => AccountTrophies;
            Match.LocalBotSettings = Resources.Load<BotPreparationConfig>("MonsterPouch/BotPreparation")?.Settings;
            projectileVisuals = new ProjectileVisualRegistry(config.Characters);
            if(art!=null&&config.Characters!=null&&config.Characters.Length>0){art=art.ForCharacters(config.Characters);ownsArtCatalog=true;}
            foreach (var prototype in FindObjectsByType<PrototypeUnitSpawner>(FindObjectsSortMode.None)) prototype.enabled = false;
            chosen = PlayerPrefs.GetString(LocalAccountPreferences.Key("monster-pouch.monster"),"bugaloo");
            if(config.Get(chosen)==null || !config.Get(chosen).IsMonster)chosen="bugaloo";
            string savedTeam=PlayerPrefs.GetString(LocalAccountPreferences.Key("monster-pouch.whelps"),"");
            if(!config.TryResolveWhelpSelection(string.IsNullOrEmpty(savedTeam)?null:savedTeam.Split(','),out var teamIds,out _))
                config.TryResolveWhelpSelection(null,out teamIds,out _);
            foreach(string id in teamIds)chosenWhelps.Add(id);
            BuildCanvas(); BuildSounds();
            Match.RoundTransitionRequested += BeginRoundMapTransition;
            Match.RoundIntroductionRequested += BeginRecoveredRoundIntroduction;
            Match.Changed += CancelRoundMapTransitionOnMenu;
            Match.Changed += RetireCommittedDuelSearch;
            Match.Changed += HandlePlacementMatchChanged;
            Match.Changed += EnsureRoundArrivalsScheduled;
            Match.PlacementExchanged += AnimatePlacementExchange;
            Match.ActorCreated += CreateVisual;
            Match.Displaced += HandleDisplaced;
            Match.Moved += (actor,from,to) => { if (visuals.TryGetValue(actor,out var v)) v.Move(Match.Mapper.GetWorldPosition(from), Match.Mapper.GetWorldPosition(to), Match.Simulation?.MovementSecondsRemaining(actor)??actor.BaseStats.MoveInterval); };
            Match.MovementTimingChanged += (actor,seconds) => { if(visuals.TryGetValue(actor,out var view))view.RetimeOrdinaryMovement(seconds); };
            Match.Teleported += (actor,from,to) => { if(visuals.TryGetValue(actor,out var view))view.SnapToCell(); };
            Match.DashStarted += (actor,from,through,to,width,duration) =>
            {
                if (visuals.TryGetValue(actor,out var view))
                    view.Dash(Match.Mapper.GetWorldPosition(from), Match.Mapper.GetWorldPosition(through), Match.Mapper.GetWorldPosition(to), duration);
            };
            Match.FlowerCastStarted += (actor,cell,duration) =>
            {
                if (visuals.TryGetValue(actor,out var view)) view.PrepareFlower(duration);
            };
            Match.Attacked += (actor,target,projectile) =>
            {
                float delay=CombatSimulation.GetImpactDelay(actor,target);
                if (visuals.TryGetValue(actor,out var v)) v.Attack(target.transform.position,projectile,delay);
                if (projectile && !DocumentedBattleEffects.HandlesProjectile(actor)) StartCoroutine(Projectile(actor,target,delay));
            };
            Match.Died += actor => { if (visuals.TryGetValue(actor,out var v)) v.Die(); };
            Match.ProjectileBounced += (actor,origin,target,duration) => StartCoroutine(ReboundProjectile(actor,origin,target,duration));
            Match.Reviving += (actor,duration) => { if(visuals.TryGetValue(actor,out var v))v.BeginRevive(duration); };
            Match.Revived += actor => { if(visuals.TryGetValue(actor,out var v))v.Revive(); StartCoroutine(ImpactEffect(actor,actor,false)); };
            Match.Impacted += (actor,target,damage) => { if(damage>0&&visuals.TryGetValue(target,out var hitView))hitView.Hit(); }; // Contact art has one owner: DocumentedBattleEffects -> shared pool.
            Match.AbilityUsed += (actor,kind) => { if(visuals.TryGetValue(actor,out var abilityView))abilityView.UseAbility(kind); };
            // Lethal contacts use the same settled impact; do not replay a second, enlarged clip.
            Match.MoonkenDeliveryStarted += MoonkensProduced;
            Match.Sound += PlaySound;
            gameObject.AddComponent<DocumentedBattleEffects>().Configure(Match,CanvasRoot,GameCamera,projectileVisuals);
            gameObject.AddComponent<CombatStatusEffects>().Configure(Match,CanvasRoot,GameCamera);
            gameObject.AddComponent<CombatCharacterAnimationFeedback>().Configure(Match,GameCamera);
            SetupCharacterSkinEffects();
            SetupOnline();
            SetupCharacterSkinCommerce();
#if !ERONYA_BOT_BETA
            SetupCanonicalLobbyProjection();
#endif
            phaseCountdown=gameObject.AddComponent<PhaseCountdownHud>();
            phaseCountdown.Configure(Match,CanvasRoot,GameCamera,headingFont??font);
            gameObject.AddComponent<RoundUpgradeReveal>().Configure(this);
            SetupNotices();
            SetupProgression();
            RenderPage();
            contentViewReady = true;
            Updates.ContentUpdateClient.GameplayActive = () => this != null && Match != null &&
                (Match.Phase != MatchPhase.Menu || online != null && (online.Active || online.Busy || online.DuelPending));
            LoadingArtworkScreen.RevealReadyView(this);
        }
        void BuildCanvas()
        {
            GameObject go = new GameObject("Monster Pouch UI",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(GraphicRaycaster));
            go.transform.SetParent(transform,false); var canvas = go.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder=100;
            canvasScaler = go.GetComponent<CanvasScaler>(); canvasScaler.uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;
            canvas.pixelPerfect=false;
            fullCanvas=go.GetComponent<RectTransform>();
            CanvasRoot=Panel(fullCanvas,"Safe portrait",new Rect(0,0,540,960),Color.clear,false);
            CanvasRoot.anchorMin=CanvasRoot.anchorMax=CanvasRoot.pivot=new Vector2(.5f,.5f);
            CanvasRoot.gameObject.AddComponent<MenuSwipeGesture>().Configure(this);
            BuildEdgeToEdgeBackdrop();
            UpdateLayout();
            var boardInput=HitArea(CanvasRoot,"Board input",new Rect(0,0,540,960));
            boardInput.gameObject.AddComponent<BoardPointerGesture>().Configure(this);
            // This stays behind menu controls and survives page replacement. Empty
            // areas and transitions still route drags to the parent MenuSwipeGesture.
            menuSwipeSurface=HitArea(CanvasRoot,"Menu swipe surface",new Rect(0,0,540,960));
            page=Panel(CanvasRoot,"Page",new Rect(0,0,540,960),Color.clear,false);
            effects=Panel(CanvasRoot,"Effects",new Rect(0,0,540,960),Color.clear,false);
            var events=FindFirstObjectByType<EventSystem>();
            if(events==null) new GameObject("EventSystem",typeof(EventSystem),typeof(InputSystemUIInputModule));
            else if(events.GetComponent<InputSystemUIInputModule>()==null) { var old=events.GetComponent<BaseInputModule>(); if(old!=null) Destroy(old); events.gameObject.AddComponent<InputSystemUIInputModule>(); }
        }
        public void RenderPage()
        {
            // Duel starts on a server deadline, even if an inspection is open.
            // Retire just the old preparation sheet. Combat taps can reopen it.
            if(Match.AuthorityControlled && entrancePhase==MatchPhase.Preparation &&
                Match.Phase==MatchPhase.Combat && inspected!=null && modal!=null)CloseModal();
            if(TryRefreshPreparationPage())return;
            DisposeRangeForecast();
            int? restoreBriefSlot=compactCabinet!=null&&!briefDrawerClosing?(int?)collectionPickerSlot:null;
            float restoreBriefProgress=briefDrawerProgress;
            if(restoreBriefSlot.HasValue)CloseModal();
            ClearEconomyTutorialReturn();
            if(!EconomyTutorialActive)economyTutorialModule=null;
            rebuild=false;
            ApplyRoundMap();
            UpdateScreenAwakePolicy();
            ClearMenuNavigation();
            LeavePlazaView();
            UpdateEdgeToEdgeVisibility();
            EndDragPreview();
            ResetRoundTransitionReferences();
            foreach(Transform child in page){child.gameObject.SetActive(false);Destroy(child.gameObject);}
            clockText=currencyText=null;currencyCounter=currencyIcon=null;
            foreach(var bar in bars.Values) if(bar!=null) Destroy(bar.gameObject); bars.Clear();barViews.Clear();
            vitalsRoot=null;vitalsDepth.Clear();
            foreach(var pair in visuals.ToList()) if(pair.Key==null) visuals.Remove(pair.Key);
            if(Match.Phase==MatchPhase.RoundResult||Match.Phase==MatchPhase.MatchResult)
                foreach(var v in visuals.Values)if(v!=null)v.Freeze();
            if(Match.Phase==MatchPhase.Menu){CloseBankContents();RenderMenu();} else RenderGame();
            if(restoreBriefSlot.HasValue&&Match.Phase==MatchPhase.Menu&&menuPage=="decks")OpenCharacterPicker(restoreBriefSlot.Value,browsingShelf,false,restoreBriefProgress);
            RenderOpponentEchoes();
            AnimatePageEntrance();
            RefreshHighlights();
            RefreshPlacementExchangeVisibility();
            RememberPreparationPage();
        }
        void RenderMenu()
        {
            if(ModernMenu){RenderModernMenu();return;}
            selectedOfferSlot=-1;lastBriefRound=0;shownPouch=null;briefOpen=briefTarget=0;
            rerollSequence++;rerollBusy=rerollClosing=false;
            Panel(page,"Menu shade",new Rect(0,0,540,960),new Color(.025f,.055f,.085f,.88f));
            Label(page,"CAS HOTEL",new Rect(50,35,440,23),13,cyan);
            Label(page,"MONSTER POUCH",new Rect(25,65,490,63),39,gold,FontStyle.Bold);
            Label(page,"CHOOSE YOUR MONSTER",new Rect(50,140,440,25),15,cyan);
            var monsters=Match.Config.Units.Where(d=>d!=null&&d.IsMonster).ToArray();
            float monsterWidth=(480-12*Mathf.Max(0,monsters.Length-1))/Mathf.Max(1,monsters.Length);
            for(int i=0;i<monsters.Length;i++)
            {
                string id=monsters[i].Id;float x=30+i*(monsterWidth+12);
                var card=Panel(page,id,new Rect(x,183,monsterWidth,200),chosen==id?new Color(.19f,.36f,.37f):ink);
                if(chosen==id)PixelBorder(card,new Color32(102,171,133,255),2);
                SelectionFigure(card,id,new Rect(7,12,monsterWidth-14,132));
                Label(card,Match.Config.Get(id).DisplayName,new Rect(3,148,monsterWidth-6,28),17,Color.white,FontStyle.Bold);
                var button=card.gameObject.AddComponent<Button>(); button.onClick.AddListener(()=>{chosen=id;PlayerPrefs.SetString(LocalAccountPreferences.Key("monster-pouch.monster"),id);PlaySound("UI_heroe_equipar");RenderPage();});
                if(chosen!=id)Label(card,"SELECT",new Rect(3,176,monsterWidth-6,18),11,cyan);
            }
            Label(page,GameText.AbilityName(Match.Config.Get(chosen)?.BaseAbility),new Rect(35,390,470,26),15,gold);
            Label(page,"YOUR WHELPS  ·  "+chosenWhelps.Count+" SELECTED",new Rect(35,430,470,28),18,cyan);
            Label(page,"Tap to add or remove from your team",new Rect(35,463,470,23),13,Color.white);
            var collection=Match.Config.Units.Where(d=>d!=null&&!d.IsMonster&&art?.Get(d.Id)?.Portrait!=null).ToArray();
            for(int i=0;i<collection.Length;i++)
            {
                var definition=collection[i];string id=definition.Id;
                int countInRow=Mathf.Min(4,collection.Length-(i/4)*4);
                float rowLeft=(540-countInRow*116+8)/2f;
                var card=Panel(page,"loadout-"+id,new Rect(rowLeft+(i%4)*116,501+(i/4)*135,108,124),chosenWhelps.Contains(id)?new Color(.14f,.27f,.29f):ink);
                if(chosenWhelps.Contains(id))PixelBorder(card,gold,2);
                SelectionFigure(card,id,new Rect(14,6,80,78));
                Label(card,definition.DisplayName,new Rect(3,84,102,20),15,Color.white);
                Label(card,chosenWhelps.Contains(id)?"IN TEAM":"ADD",new Rect(3,106,102,15),10,chosenWhelps.Contains(id)?gold:cyan);
                card.gameObject.AddComponent<Button>().onClick.AddListener(()=>ToggleWhelp(id));
            }
            Label(page,"Your selected Whelps will appear in the Brief.",new Rect(35,777,470,30),13,Color.white);
            var battle=Button(page,"BATTLE THE BOT",new Rect(60,820,420,56),()=>{if(!PrepareCurrentDeckForMatch()){RenderPage();return;}SelectedId=null;CloseModal();SaveTeam();StartCoroutine(EnterOfflineMatchWithLoading());},gold,ink);
            battle.name="JUGAR CONTRA BOT";
            Button(page,"How to play",new Rect(60,895,198,40),ShowHelp,new Color(.15f,.26f,.30f),Color.white,15);
            Button(page,"Sound",new Rect(282,895,198,40),ShowAudio,new Color(.15f,.26f,.30f),Color.white,15);
        }
        public void ToggleWhelp(string id)
        {
            var next=new HashSet<string>(chosenWhelps,StringComparer.Ordinal);
            if(!next.Remove(id))next.Add(id);
            if(!Match.Config.TryResolveWhelpSelection(next,out var ids,out var reason))Match.Reject(reason);
            else {chosenWhelps.Clear();foreach(string selected in ids)chosenWhelps.Add(selected);SaveTeam();PlaySound(chosenWhelps.Contains(id)?"UI_seleccionar":"UI_deseleccionar");}
            RenderPage();
        }
        void SaveTeam(){PlayerPrefs.SetString(LocalAccountPreferences.Key("monster-pouch.whelps"),string.Join(",",chosenWhelps.OrderBy(id=>id,StringComparer.Ordinal)));}
        void RenderGame()
        {
            if(RenderFirstContactTutorial()||RenderGuidedTutorial())return;
            RenderRoundHud();
            RenderBrief();
            foreach(var pair in Match.Actors) CreateBar(pair.Value,pair.Key);
            if(Match.Phase==MatchPhase.RoundResult || Match.Phase==MatchPhase.MatchResult) RenderRoundTransition();
            // Keep this above the result's full-screen hit surface. Draw the icon
            // directly so mobile font atlases cannot drop the pause glyph.
            if(!Match.IsOnline&&!Match.OnlineAdmissionPrepared)
            {
                var pause=MatchButton(page, "Battle pause", new Rect(253,3,68,68), new Rect(12,9,44,44),
                    new Color32(33,54,67,244), new Color32(17,30,42,235),
                    () => ClickWithSound(ShowPause, "UI_panel_abrir"), out var pauseFace);
                HudPlate(pauseFace, "Pause left bar", new Rect(13,12,7,21), Color.white, 3.5f);
                HudPlate(pauseFace, "Pause right bar", new Rect(25,12,7,21), Color.white, 3.5f);
                battlePauseRect=(RectTransform)pause.transform;
                LayoutBattlePause(BattleSafePageRect());
            }
        }
        void RenderBrief()
        {
            bool prep=Match.Phase==MatchPhase.Preparation;
            if(shownPouch!=Match.Player || lastBriefRound!=Match.Round)
            {
                shownPouch=Match.Player;lastBriefRound=Match.Round;briefOpen=0;selectedOfferSlot=-1;
                rerollSequence++;rerollBusy=rerollClosing=false;
            }
            briefTarget=prep&&!rerollClosing?1:0;
            refreshClosedOffers=useClosingOffers && Match.Player.OfferVersion!=closingDuelVersion;
            // Share only this synchronous layout pass. A new render or HUD tick
            // samples the current page, safe area and camera aperture again.
            Rect safe=BattleSafePageRect();
            MeasureBattleTray(safe);
            var tray=Panel(page,"Brief tray",BattleTrayRect(safe),Color.clear,false);
            battleTrayRoot=tray;
            var body=Panel(tray,"Brief body",new Rect(0,TrayBriefBodyTop,BriefCaseWidth,trayOfferHeight),Color.clear,false);
            briefBodyImage=body.gameObject.AddComponent<Image>();briefBodyImage.sprite=briefBodySprite;briefBodyImage.raycastTarget=false;
            briefLid=Panel(tray,"Brief lid",new Rect(0,0,BriefCaseWidth,trayLidHeight),Color.clear,false);
            briefLid.pivot=new Vector2(.5f,0);briefLid.anchoredPosition=new Vector2(BriefCaseWidth*.5f,-TrayBriefBodyTop);
            briefLidImage=briefLid.gameObject.AddComponent<Image>();briefLidImage.sprite=briefLidSprite;briefLidImage.raycastTarget=false;
            briefDrop=HitArea(tray,"Brief drop",new Rect(0,TrayCaseTop,BriefCaseWidth,trayLidHeight+trayOfferHeight));
            briefContents=Panel(tray,"Brief contents",new Rect(0,0,BriefCaseWidth,TrayCaseBottom),Color.clear,false);
            briefContentsGroup=briefContents.gameObject.AddComponent<CanvasGroup>();
            for(int slot=0;slot<3;slot++)
            {
                OwnedUnit stored=null;
                foreach(var unit in Match.Player.Owned.Values)
                    if(unit.Location==UnitLocation.Brief && unit.BriefSlot==slot){stored=unit;break;}
                var offer=useClosingOffers?closingDuelOffers[slot]:Match.Player.Offers[slot];
                // Hide only the consumed copy, without making the candidate actionable.
                if (Match.AuthorityPlacementPreview is PouchState projection)
                {
                    if (projection.Offers[slot]==null) offer=null;
                    if (stored!=null && (!projection.Owned.TryGetValue(stored.Definition.Id,out var next) ||
                        next.Location!=UnitLocation.Brief || next.BriefSlot!=slot)) stored=null;
                }
                string id=stored?.Definition.Id??offer?.UnitId;
                float x=BattleBriefSlotCenter(slot)-72;
                float figureFeet=TrayBriefBodyTop+trayOfferHeight*.55f;
                var card=HitArea(briefContents,"brief-slot-"+slot,new Rect(x,figureFeet-trayPortraitHeight,144,trayPortraitHeight+BriefOfferCostSize-6));
                bool selected=id!=null&&(stored!=null?SelectedId==id && selectedOfferSlot<0:selectedOfferSlot==slot && selectedOfferToken==offer.Token);
                // The original velvet compartments stay visible around complete figures.
                if(selected)HudPlate(card,"Selected figure",new Rect(15,trayPortraitHeight-3,114,3),gold,1.5f);
                if(id==null)continue;
                card.name=stored!=null?"brief-"+id:"offer-"+slot;
                var trayArt=BattleBriefArt(id,CharacterUiArtwork.GetCharacter(id)?.Visuals??art?.Get(id));
                var figureBounds=FitBattleBriefPortrait(trayArt,new Rect(-2,0,148,trayPortraitHeight),true,out var measured);
                Figure(card,id,figureBounds,false,frozen:trayArt,measuredIdle:measured);
                float priceTop=trayPortraitHeight-20;
                if(stored!=null)
                {
                    Label(card,Stars(stored.TrickCount),new Rect(8,priceTop,128,22),13,gold);
                    AddUnitGesture(card,stored,false);
                }
                else
                {
                    int price=useClosingOffers?closingDuelPrices[slot]:Match.Player.GetOfferCost(slot);
                    // Use the same coin and outlined value as the Moonken counter.
                    // Restore the original bottom price row, aligned to the right of the well.
                    var priceTag=MoonkenCost(card,price,new Rect(144-BriefOfferCostSize,trayPortraitHeight-6,BriefOfferCostSize,BriefOfferCostSize));
                    priceTag.name="Offer price";
                    if(price<0)priceTag.GetComponentInChildren<Text>().text="—";
                    if(Match.Player.Owned.TryGetValue(id,out var own) && own.TrickCount>0)
                        Label(card,Stars(own.TrickCount),new Rect(8,priceTop-9,128,20),10,gold);
                    card.gameObject.AddComponent<BriefOfferGesture>().Configure(this,slot,offer.Token,id);
                }
            }
            float closedHeight=BriefCaseWidth*BattleClosedBriefAspect;
            var closed=Panel(tray,"Brief closed",new Rect(0,TrayCaseBottom-closedHeight,BriefCaseWidth,closedHeight),Color.clear,false);
            briefClosedImage=closed.gameObject.AddComponent<Image>();briefClosedImage.sprite=BattleClosedBriefArt;briefClosedImage.preserveAspect=true;briefClosedImage.raycastTarget=false;
            RenderBank(tray);
            var bounds=prep?PreparationCounterRect(false):new Rect(0,0,CombatMoonkenDiameter,CombatMoonkenDiameter);
            var resources=Panel(tray,"Battle resources",bounds,Color.clear,false);
            currencyCounter=resources;
            Image(resources,MoonIcon,new Rect(Vector2.zero,bounds.size));
            currencyIcon=resources.Find("Art") as RectTransform;
            if(currencyIcon!=null)currencyIcon.name="Moonkens icon";
            displayedMoonkens=Match.Player.Coins;
            currencyText=BattleCounterNumber(resources,displayedMoonkens,bounds.width,MoonkenOutline);
            ApplySharedBriefLayout(tray,safe);
            if(!prep){ApplyBriefPose();return;}
            int offerVersion=Match.Player.OfferVersion;
            var rerollDock=Panel(tray,"Reroll dock",PreparationCounterRect(true),Color.clear,false);
            RenderRerollButton(rerollDock,new Rect(Vector2.zero,rerollDock.rect.size),offerVersion);
            float readyHeight=ReadyButtonHeight;
            RenderReadyButton(tray,readyHeight);
            // Keep the original 54.72/60.8 tap target inside the footer, independently of the victory flags.
            float tapHeight = safe.height < 1080 ? 54.72f : 60.8f;
            readyButton.GetComponent<Image>().raycastPadding = new Vector4(0,0,0,readyHeight-tapHeight);
            SetRect(readyButton.transform as RectTransform,new Rect(396,TrayFooterTop+TrayFooterHeight-10-readyHeight,100,readyHeight));
            ApplyBriefPose();
        }
        // Same registered feet and authored art as before, with a genuinely larger
        // allocation. Fit the complete breathing envelope instead of masking equipment.
        Rect BattleBriefPortraitBounds(string id,Rect baseline,bool centerDrawing=false)
        {
            return FitBattleBriefPortrait(BattleBriefArt(id,CharacterUiArtwork.GetCharacter(id)?.Visuals??art?.Get(id)),baseline,centerDrawing,out _);
        }
        Rect FitBattleBriefPortrait(UnitArt data,Rect baseline,bool centerDrawing,out PlayableMenuIdle playable)
        {
            playable=new PlayableMenuIdle(data,false);
            if(playable.Reference==null)return baseline;
            float scale=playable.Fit(baseline,data?.GetBriefScale()??1);
            if(scale<=0)return baseline;
            float limit=Mathf.Min(1,baseline.width/(playable.Width*scale),baseline.height/(playable.Height*scale));
            Vector2 size=baseline.size*limit;
            var fitted=new Rect(baseline.center.x-size.x*.5f,baseline.yMax-size.y,size.x,size.y);
            if(centerDrawing)
            {
                // Center the visible drawing, preserving its registered feet height and scale.
                playable.Sample(0,out _,out bool mirror,out var visible);
                float offset=(visible.center.x-playable.SourceFeet.x)*playable.Fit(fitted,data?.GetBriefScale()??1);
                fitted.x+=mirror?offset:-offset;
            }
            return fitted;
        }
        void UpdateBriefMotion()
        {
            if(!Match.Paused)briefOpen=Mathf.MoveTowards(briefOpen,briefTarget,Time.unscaledDeltaTime/.32f);
            ApplyBriefPose();
        }
        void ApplyBriefPose()
        {
            if(briefContentsGroup==null||briefLid==null)return;
            float open=Mathf.SmoothStep(0,1,briefOpen);
            briefLid.sizeDelta=new Vector2(BriefCaseWidth,trayLidHeight);
            briefLid.anchoredPosition=new Vector2(BriefCaseWidth*.5f,-TrayBriefBodyTop);
            briefLid.localRotation=Quaternion.Euler((1-open)*180,0,0);
            float closed=BattleClosedBriefArt==null?0:1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.05f,.4f,open));
            briefClosedImage.color=new Color(1,1,1,closed);
            briefBodyImage.color=briefLidImage.color=new Color(1,1,1,1-closed);
            float reveal=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.45f,1,open));
            briefContentsGroup.alpha=bankExpanded?0:reveal;
            briefContentsGroup.blocksRaycasts=BriefReady&&!bankExpanded;
            briefContents.anchoredPosition=new Vector2(0,-(1-reveal)*12);
            briefContents.localScale=new Vector3(1,Mathf.Lerp(.94f,1,reveal),1);
        }
        public void RequestReroll(int version)
        {
            if(!BriefReady||!TutorialAllows(TutorialAction.Reroll))return;
            StartRerollFeedback();
            CloseBankContents();
            if(Match.Player.Rerolls<=0){Match.Reroll(version);return;}
            selectedOfferSlot=-1;SelectedId=null;CancelBoardPointer();
            if(Match.AuthorityControlled)
            {
                if(Match.PreparationLocked||Match.Player.OfferVersion!=version)return;
                StartCoroutine(CycleDuelBrief(version,++rerollSequence));
            }
            else StartCoroutine(CycleBrief(version,++rerollSequence));
        }
        IEnumerator CycleDuelBrief(int version,int sequence)
        {
            var owner=Match.Player;int round=Match.Round;
            bool SameTurn()=>sequence==rerollSequence && owner==Match.Player && Match.Round==round &&
                Match.AuthorityControlled && Match.Phase==MatchPhase.Preparation;
            // Send on tap. Preserve all old cards while the lid moves, even on
            // a fast response. Only a receipt can change offers or charge a reroll.
            closingDuelVersion=version;refreshClosedOffers=false;
            closingDuelOffers=owner.Offers.ToArray();
            closingDuelPrices=new[]{owner.GetOfferCost(0),owner.GetOfferCost(1),owner.GetOfferCost(2)};
            rerollBusy=rerollClosing=true;briefTarget=0;
            bool queued=Match.Reroll(version);
            if(queued)
            {
                while(SameTurn() && briefOpen>0)yield return null;
                // A lost connection must not strand the player behind a closed lid.
                float until=Time.realtimeSinceStartup+1.5f;
                while(SameTurn() && Match.AuthorityCommandPending && Time.realtimeSinceStartup<until)yield return null;
            }
            if(sequence!=rerollSequence)yield break;
            closingDuelOffers=null;closingDuelPrices=null;rerollClosing=false;
            if(SameTurn())
            {
                if(refreshClosedOffers)rebuild=true;
                briefTarget=1;
                while(SameTurn() && briefOpen<1)yield return null;
            }
            if(sequence==rerollSequence){rerollBusy=false;briefTarget=Match.Phase==MatchPhase.Preparation?1:0;}
        }
        IEnumerator CycleBrief(int version,int sequence)
        {
            var owner=Match.Player;int round=Match.Round;
            rerollBusy=rerollClosing=true;briefTarget=0;
            while(briefOpen>0 && Match.Player==owner && Match.Round==round && Match.Phase==MatchPhase.Preparation)yield return null;
            if(sequence==rerollSequence && Match.Player==owner && Match.Round==round && Match.Phase==MatchPhase.Preparation)
            {
                while(Match.Paused)yield return null;
                if(TutorialAllows(TutorialAction.Reroll))Match.Reroll(version);rerollClosing=false;briefTarget=1;
                while(briefOpen<1 && Match.Player==owner && Match.Round==round && Match.Phase==MatchPhase.Preparation)yield return null;
            }
            if(sequence==rerollSequence){rerollBusy=rerollClosing=false;briefTarget=Match.Phase==MatchPhase.Preparation?1:0;}
        }
        bool CurrentOffer(int slot,long token,out PouchOffer offer)
        {
            offer=Match.Player!=null && slot>=0 && slot<3?Match.Player.Offers[slot]:null;
            return !bankExpanded && offer!=null && offer.Token==token;
        }
        partial void ObserveTutorialOfferInspection(string unitId);
        partial void ObserveTutorialOfferUpgrade(OwnedUnit owned);

        public void SelectOffer(int slot,long token)
        {
            if(!TutorialAllowsOffer(slot,token,TutorialAction.Upgrade))return;
            if(!BriefReady||!CurrentOffer(slot,token,out var offer))return;
            if(Match.Player.Owned.TryGetValue(offer.UnitId,out var owned))
            {
                var offerCard=page.GetComponentsInChildren<RectTransform>().FirstOrDefault(item=>item.name=="offer-"+slot);
                Vector2 from=UpgradePortraitCenter(offerCard,Vector2.zero);
                int before=EquippedTrickMask(owned);
                if(Match.Buy(slot,token))
                {
                    if(Match.IsTraining)ObserveTutorialOfferUpgrade(owned);
                    StartCoroutine(UpgradeStar(from,owned,before));
                }
                selectedOfferSlot=-1;SelectedId=offer.UnitId;selectedOwned=owned;return;
            }
            PlaySound("UI_mini_seleccionar");
            selectedOfferSlot=slot;selectedOfferToken=token;SelectedId=offer.UnitId;selectedOwned=null;
            rebuild=true;
        }
        public void InspectOffer(int slot,long token)
        {
            if(!TutorialAllowsOffer(slot,token,TutorialAction.InspectOffer))return;
            if(!BriefReady||!CurrentOffer(slot,token,out var offer))return;
            ShowInspection(Match.Player.Owned.TryGetValue(offer.UnitId,out var owned)?owned:new OwnedUnit(Match.Config.Get(offer.UnitId)),false);
            if(Match.IsTraining)ObserveTutorialOfferInspection(offer.UnitId);
        }
        public void PreviewOffer(int slot,long token,Vector2 screen)
            => PreviewOffer(slot,token,screen,screen);
        internal void PreviewOffer(int slot,long token,Vector2 screen,Vector2 finger)
        {
            if(!TutorialAllowsOffer(slot,token,TutorialAction.Buy)){EndDragPreview();return;}
            if(!BriefReady||!CurrentOffer(slot,token,out var offer)){EndDragPreview();return;}
            var definition=Match.Config.Get(offer.UnitId);
            if (heldOffer == null || heldOffer.Definition != definition) heldOffer = new OwnedUnit(definition);
            int cost=Match.Player.GetOfferCost(slot);
            ShowPlacementDrag(heldOffer,screen,finger,cost>=0&&cost<=Match.Player.Coins);
        }
        public void DropOffer(int slot,long token,Vector2 screen)
        {
            if(!TutorialAllowsOfferDrop(slot,token,screen))return;
            EndDragPreview();
            if(!BriefReady||!CurrentOffer(slot,token,out var offer))return;
            bool bank=IsBankReceptionPoint(screen);
            if(!InBattleInteractionViewport(screen)||(!bank&&(Contains(briefDrop,screen)||IsBriefGapReturnPoint(screen))))
            {if(resolvingDrag)PlaySound("UI_soltar_invalido");return;}
            BoardCell cell=null;
            if(!bank && !Match.Mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(GameCamera, screen),out cell))
            {Match.Reject("Elige una casilla de tu campo o el banco.");return;}
            Match.Player.Owned.TryGetValue(offer.UnitId,out var existing);
            int before=EquippedTrickMask(existing);
            if(Match.BuyAndPlace(slot,token,cell,bank))
            {
                SelectedId=offer.UnitId;selectedOfferSlot=-1;
                selectedOwned=Match.Player.FindOwned(offer.UnitId,bank);
                if(!bank&&existing!=null)StartCoroutine(UpgradeStar(releaseLightOrigin??ToCanvas(screen),existing,before));
            }
        }
        internal float BoardHeaderBottom => Mathf.Max(114f, 64f + RoundHudSettings.enemyPanelPosition.y,
            88f + RoundHudSettings.timerPositionOffset.y, 41f + RoundHudSettings.roundLabelPositionOffset.y);

        void CreateVisual(BattleUnit actor, OwnedUnit owned)
        {
            var v=actor.gameObject.AddComponent<UnitPresentation>();
            string summonerId=Match.SummonerCharacterId(actor,owned);
            float summonScale=visualConfig?.Characters?.FirstOrDefault(c=>c!=null&&c.Id==summonerId)?.Animations?.SummonScaleFor(summonerId)??1;
            var presentationArt=CharacterSkinArtForActor(actor,owned,art?.Get(owned.Definition.Id));
            v.Configure(actor,Match.Mapper,presentationArt,summonScale:summonScale);
            ConfigureCharacterSkinActor(v,actor);visuals[actor]=v;
            if(actor.Side==Match.LocalSide)v.SetAlliedContact();else v.SetRivalContact(true);
            v.BindCloneAppearance(()=>Match.Simulation?.IsCloneOrHologram(actor)==true);
            v.BindDisplacementClock(()=>Match.Simulation?.PresentationElapsed??float.NaN,()=>Match.Simulation?.Elapsed??float.NaN);
            // Classic actors also expose opening Flash preparation through this sampler.
            v.BindActionPreparation(()=>Match.Simulation?.CaptureActionPreparation(actor)??default,owned.Definition.BaseAbility?.EffectId);
            v.BindDagataTiming(()=>Match.Simulation?.PresentationElapsed??float.NaN,()=>Match.Simulation?.CaptureDagataJump(actor)??default);
            if(Match.Phase==MatchPhase.Combat)CreateBar(actor,owned);
        }
        void CreateBar(BattleUnit actor,OwnedUnit owned)
        {
            if(bars.TryGetValue(actor,out var existing)&&existing!=null)return;
            if(vitalsRoot==null)
            {
                vitalsRoot=Panel(page,"Unit vitals",new Rect(0,0,540,960),Color.clear,false);
                vitalsRoot.SetAsFirstSibling();
            }
            var bar=Panel(vitalsRoot,"health-"+actor.UnitId,new Rect(0,0,52,28),Color.clear,false);
            var display=bar.gameObject.AddComponent<UnitVitalsUI>();display.Refresh(actor,owned,0,Match.LocalSide);
            var statuses=bar.gameObject.AddComponent<UnitStatusBadges>();
            barViews[actor]=(owned,display,statuses);
            bars[actor]=bar;
        }
        void Update()
        {
#if !ERONYA_BOT_BETA
            if (SessionBlocksPlay()) return;
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
            var touch=Touchscreen.current;
            bool quiet=contentViewReady && Match!=null && Match.Phase==MatchPhase.Menu &&
                !LoadingArtworkScreen.IsBlocking && !MatchEntryLoadingScreen.IsBlocking && !MapTransitionActive &&
                (online==null || online.DuelState==AutomaticDuelState.Failed || !online.DuelPending && !online.AdmissionPending) &&
                (touch==null || !touch.primaryTouch.press.isPressed && !touch.primaryTouch.press.wasReleasedThisFrame) &&
                (Mouse.current==null || !Mouse.current.leftButton.isPressed);
            MobileFrameRatePolicy.MenuFrame(quiet,Time.unscaledDeltaTime);
#endif
            UpdateCanonicalLobbyProjection();
            if(menuTab==3||plazaEntered)UpdatePlazaSession();
            UpdateCharacterSkinCommerce();
            if(PlayUpdateBlocksActions)return;
            if(!contentViewReady&&LoadingArtworkScreen.Current!=null)
                LoadingArtworkScreen.Current.ConnectionUnavailable=Updates.ContentUpdateClient.Busy&&Application.internetReachability==NetworkReachability.NotReachable;
            if (!contentViewReady) return;
            if(lastScreen.x!=Screen.width||lastScreen.y!=Screen.height||lastSafeArea!=Screen.safeArea)UpdateLayout();
            UpdateMapTransitionInput();
            if(rebuild && !HoldingPreparationTray)RenderPage();
            EnsureRoundArrivalsScheduled();
            UpdateOpponentEchoes();
            UpdateRoundHud();
            if(phaseCountdown!=null)phaseCountdown.Suppressed=modal!=null||MapTransitionActive||Match.IsTraining;
            UpdateRoundTransition();
            refreshAbilityPurchase?.Invoke();
            if(inspectStats!=null && inspected!=null)inspectStats.text=GameText.Resolve(StatsText(inspected));
            UpdateBriefMotion();
            UpdateRerollFeedback();
            UpdateCurrencyPop();
            UpdateBankMotion();
            UpdateReadyMotion();
            if(!LoadingArtworkScreen.IsBlocking && !MatchEntryLoadingScreen.IsBlocking && !MapTransitionActive)UpdateOnlineKeyboard();
            UpdateBoardGesture();
            UpdateGuidedTutorial();
            if(!TutorialRestricted && !LoadingArtworkScreen.IsBlocking && !MatchEntryLoadingScreen.IsBlocking && !MapTransitionActive && !StarterSelectionOpen && Keyboard.current!=null && Keyboard.current.escapeKey.wasPressedThisFrame)
            { if(menuTab==3 && Match.Phase==MatchPhase.Menu && modal==null)
              {if(PlazaModalOpen)ClosePlazaSheet();else if(PlazaAllowsSwipe)NavigateMenu(2);return;}
              if(modal!=null){if(Match.Paused)Match.Pause(false);PlaySound("UI_panel_cerrar");CloseModal();}else if(!Match.IsOnline&&Match.Phase!=MatchPhase.Menu)ShowPause(); }
        }
        void UpdateLayout()
        {
            lastScreen=new Vector2Int(Screen.width,Screen.height);lastSafeArea=Screen.safeArea;
            Rect safe=lastSafeArea.width>0?lastSafeArea:new Rect(0,0,Screen.width,Screen.height);
            ApplyViewportLayout(safe);
        }
        void LateUpdate()
        {
            if(PlayUpdateBlocksActions)return;
            if (!contentViewReady) return;
            if(dragGhost!=null && (!UnitHoldAllowed||Match.Phase!=MatchPhase.Preparation||Match.PreparationLocked||Match.OnlineReady))
                EndDragPreview();
            UpdateRoundHealthFlights();
            UpdateAttackRangePreview();
            UpdateBoardSelectionFeedback();
            UpdateModalScreenShield();
            RefreshTutorialControlGates();
            RaiseMenuNavigation();
            vitalsDepth.Clear();
            foreach(var pair in bars)
            {
                var actor=pair.Key;var bar=pair.Value;if(actor==null||bar==null)continue;
                bool tiebreakVitals=Match.UsesHealthTiebreaker && Match.Simulation?.HealthSummary!=null &&
                    (Match.Phase==MatchPhase.RoundResult || Match.Phase==MatchPhase.MatchResult);
                bool alive=actor.IsAlive && !actor.IsUnderground && !actor.IsReviving &&
                    (Match.Phase==MatchPhase.Preparation || Match.Phase==MatchPhase.Combat || tiebreakVitals);
                alive &= !visuals.TryGetValue(actor,out var waitingView) || waitingView==null || !waitingView.IsWaitingForArrival;
                bar.gameObject.SetActive(alive);if(!alive)continue;
                Vector3 head=visuals.TryGetValue(actor,out var view)&&view!=null
                    ? view.VitalsHeadWorldPosition : actor.transform.position;
                Vector2 p=ToCanvas(GameCamera.WorldToScreenPoint(head));
                // The rider and the host each keep their own authored anchor, including in flight.
                float bottom=0;
                if(barViews.TryGetValue(actor,out var cached))
                {
                    cached.vitals.Refresh(actor,VisibleUpgrade(cached.owned),Match.Paused?0:Time.deltaTime,Match.LocalSide);
                    cached.statuses.Refresh(Match.Phase==MatchPhase.Combat?Match.Simulation:null,actor);
                    var rider=actor.MikoRider;
                    var foreground=rider!=null&&visuals.TryGetValue(rider,out var riding)&&riding!=null&&
                        !riding.IsFullyHidden?riding:null;
                    cached.vitals.PlaceBehindRider(foreground!=null?foreground.Renderer:null,GameCamera,
                        foreground!=null&&foreground.IsInterpolatingPose);
                    bottom=cached.vitals.BottomEdge;
                }
                SetRect(bar,new Rect(p.x-26,p.y-3-(28-bottom),52,28));
                vitalsDepth.Add((bar,GameCamera.WorldToScreenPoint(actor.transform.position).y,actor.GetInstanceID()));
            }
            // Only reorder complete HUD blocks inside their own layer; never raise them above modals.
            vitalsDepth.Sort((a,b)=>{int order=b.screenY.CompareTo(a.screenY);return order!=0?order:a.identity.CompareTo(b.identity);});
            for(int i=0;i<vitalsDepth.Count;i++)
                if(vitalsDepth[i].rect.GetSiblingIndex()!=i)vitalsDepth[i].rect.SetSiblingIndex(i);
        }
        public void Select(OwnedUnit owned,bool enemy=false)
        {
            if(!TutorialAllowsUnit(owned,enemy,false))return;
            if(IsUndergroundCombatUnit(owned) || TrySelectCombatUnit(owned))return;
            if(Match.Actors.TryGetValue(owned,out var selectedActor)&&selectedActor.IsCombatSummon){ShowInspection(owned,enemy);return;}
            if(enemy){ShowInspection(owned,true);return;}
            // Inspecting an actor on the board does not change the contents of
            // the case. Preserve the existing gestures and the animated lid.
            bool fieldTap=Match.AuthorityControlled && Match.Phase==MatchPhase.Preparation &&
                owned.Location==UnitLocation.Field && selectedOfferSlot<0 &&
                (SelectedOwned==null || SelectedOwned.Location==UnitLocation.Field);
            selectedOfferSlot=-1;
            CloseBankContents();
            SelectedId=owned.Definition.Id;selectedOwned=owned;PlaySound(owned.Definition.IsMonster?"UI_heroe_seleccionar":"UI_mini_seleccionar");
            if(fieldTap)RefreshHighlights();else rebuild=true;
        }
        void AddUnitGesture(RectTransform card,OwnedUnit owned,bool enemy)
        {
            var g=card.gameObject.AddComponent<UnitCardGesture>();g.Configure(this,owned,enemy);
        }
        public void Drop(OwnedUnit owned,Vector2 screen)
        {
            if(!TutorialAllowsDrop(owned,screen))return;
            EndDragPreview();
            if(Match.Phase!=MatchPhase.Preparation||Match.Paused||owned==null)return;
            if(!InBattleInteractionViewport(screen)){if(resolvingDrag)PlaySound("UI_soltar_invalido");return;}
            if(!Match.Player.Owns(owned))return;
            SelectedId=owned.Definition.Id;selectedOwned=owned;
            if(IsBankReceptionPoint(screen)){Match.Store(owned,true);return;}
            if(Contains(briefDrop,screen)||IsBriefGapReturnPoint(screen)||(bankExpanded&&Contains(bankReturnDrop,screen)))
            {
                if(!BriefReady){Match.Reject("Espera a que se abra el Brief.");return;}
                Vector2 soldFrom=ToCanvas(RectTransformUtility.WorldToScreenPoint(null,
                    briefBodyImage.rectTransform.TransformPoint(briefBodyImage.rectTransform.rect.center)));
                int coinsBefore=Match.Player.Coins;
                int expectedRefund=owned.SaleRefund;
                // The large Brief is the sell destination for both field and bank troops.
                if(Match.Sell(owned))
                {
                    SelectedId=null;CloseBankContents();
                    if(Match.AuthorityControlled && expectedRefund>0)
                        StartCoroutine(ConfirmedSaleMoonkens(soldFrom,owned,coinsBefore,expectedRefund));
                    else if(Match.Player.Coins>coinsBefore)
                        StartCoroutine(SellMoonkens(soldFrom,Match.Player.Coins-coinsBefore));
                }
                return;
            }
            if(Match.Mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(GameCamera, screen),out var cell))
            {
                var primary=owned.Location==UnitLocation.Bench?Match.Player.FindOwned(owned.Definition.Id,false):null;
                bool fuses=primary!=null&&primary!=owned&&primary.Location==UnitLocation.Field;
                int before=EquippedTrickMask(primary);
                if(Match.Place(owned,cell))
                {
                    CloseBankContents();
                    if(fuses)StartCoroutine(UpgradeStar(releaseLightOrigin??ToCanvas(screen),primary,before));
                }
            }
            else if(resolvingDrag)PlaySound("UI_soltar_invalido");
            rebuild=true;
        }
        static bool Contains(RectTransform target,Vector2 screen)=>target!=null&&RectTransformUtility.RectangleContainsScreenPoint(target,screen,null);
        internal bool InBoardViewport(Vector2 screen) => GameCamera != null && GameCamera.pixelRect.Contains(screen);
        // Tray controls can lie below the centered camera on tall safe displays.
        // Their gestures use the visible UI aperture; board pointer picking keeps
        // its existing camera-only guard and all placement validation is unchanged.
        internal bool InBattleInteractionViewport(Vector2 screen)
        {
            if(InBoardViewport(screen))return true;
            if(page==null)return false;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(page,screen,null,out var point);
            point=new Vector2(point.x-page.rect.xMin,page.rect.yMax-point.y);
            return BattleSafePageRect().Contains(point);
        }
        public void DragPreview(OwnedUnit owned,Vector2 screen)
            => ShowPlacementDrag(owned,screen,screen,true);
        internal void ShowPlacementDrag(OwnedUnit owned,Vector2 screen,Vector2 finger,bool affordable)
        {
            if(!UnitHoldAllowed||Match.Phase!=MatchPhase.Preparation||Match.PreparationLocked||Match.OnlineReady||owned==null){EndDragPreview();return;}
            if(dragGhost==null)
            {
                PlaySound("UI_arrastrar_inicio");
                CreatePlacementDrag(owned);
            }
            if(TryResolveBriefReception(screen,out var reception))screen=reception;
            PreviewBankDrop(owned,screen);
            PreviewAttackRange(owned,screen);
            PosePlacementDrag(owned,ToCanvas(finger),affordable);
            UpdateBoardSelectionFeedback();
        }
        public void EndDragPreview(){rangeDragUnit=null;rangeDragCell=null;EndBankDrag();ClearPlacementDrag();UpdateBoardSelectionFeedback();}
        TutorialInputStamp? boardTutorialContext;
        public bool BeginBoardPointer(Vector2 pos)
        {
            if(!InBoardViewport(pos)||!UnitHoldAllowed||boardGesture.Active)return false;
            CancelPendingBriefTap();
            // A new press owns its source; no preview from an earlier gesture survives it.
            EndDragPreview();
            boardGrabbed=false;
            pressedUnit=HitUnit(pos,out pressedEnemy);
            if(TutorialRestricted&&!TutorialAllowsUnit(pressedUnit,pressedEnemy,false)&&!TutorialAllowsUnit(pressedUnit,pressedEnemy,true)){pressedUnit=null;return false;}
            boardTutorialContext=TutorialInputContext;
            boardGesture.Begin(pos,Time.unscaledTime);lastPointer=pos;
            if(pressedUnit!=null)UpdateUnitHoldProgress(boardGesture,pos);
            return true;
        }
        public void MoveBoardPointer(Vector2 pos)
        {
            if(!boardGesture.Active)return;
            if (!InBoardViewport(pos) && !(boardGrabbed && InBattleInteractionViewport(pos)))
            { CancelBoardPointer(); return; }
            lastPointer=pos;
            UpdateBoardGesture();
        }
        bool CanGrabPressedBoardUnit => pressedUnit != null && !pressedEnemy && TutorialAllowsUnit(pressedUnit,false,true) &&
            Match.Phase == MatchPhase.Preparation && !Match.PreparationLocked && !Match.OnlineReady &&
            Match.Player.Owns(pressedUnit) && pressedUnit.Location == UnitLocation.Field &&
            !pressedUnit.IsPositionLocked(Match.Round);

        Vector2 lastGrabPoint;
        void UpdateBoardGesture()
        {
            if(!boardGesture.Active)return;
            if(!TutorialContextValid(boardTutorialContext)||!UnitHoldAllowed || IsUndergroundCombatUnit(pressedUnit) ||
                (boardGrabbed && !CanGrabPressedBoardUnit)){CancelBoardPointer();return;}
            var gesture=boardGesture.Move(lastPointer,Time.unscaledTime);
            // The field uses a hold to pick up an owned figure. The shared recognizer
            // still serves inspection holds in the Brief/bank without changing them.
            if(CanGrabPressedBoardUnit && (boardGrabbed || boardGesture.Dragging || gesture==GestureResult.Hold))
            {
                // InputSystem dispatches movement independently of Update.
                // Keep checking validity and hold time, but draw a point once.
                if(boardGrabbed&&dragGhost!=null&&lastGrabPoint==lastPointer&&!rangePreviewDirty)return;
                lastGrabPoint=lastPointer;
                boardGrabbed=true;
                HideUnitHoldProgress(boardGesture);
                DragPreview(pressedUnit,lastPointer);
            }
            else if(pressedUnit!=null)UpdateUnitHoldProgress(boardGesture,lastPointer);
        }
        public void EndBoardPointer(Vector2 pos)
        {
            if(boardGesture.Active)
            {
                // The last movement and release can arrive during the same frame.
                MoveBoardPointer(pos);
                var result=boardGesture.End();
                if(boardGrabbed)result=GestureResult.Drag;
                if(result==GestureResult.Tap)
                {
                    if(pressedUnit!=null)
                    {
                        var unit=pressedUnit;bool enemy=pressedEnemy;
                        Select(unit,enemy);
                        if(modal==null)ShowInspectionFromGuidedTutorialTap(unit,enemy);
                    }
                    else if(!TutorialRestricted&&selectedOfferSlot>=0)DropOffer(selectedOfferSlot,selectedOfferToken,pos);
                    else if(!TutorialRestricted&&SelectedOwned is OwnedUnit owned)DropWithGuidedTutorialGesture(owned,pos,result);
                }
                else if(result==GestureResult.Drag && CanGrabPressedBoardUnit)ReleasePreparationDrag(()=>DropWithGuidedTutorialGesture(pressedUnit,pos,result),HeldCenterAtRelease(pos));
            }
            CancelBoardPointer();
        }
        internal bool BoardPointerActive => boardGesture.Active;
        public void CancelBoardPointer()
        {boardGesture.Cancel();boardGrabbed=false;pressedUnit=null;pressedEnemy=false;HideUnitHoldProgress(boardGesture);EndDragPreview();}
        OwnedUnit HitUnit(Vector2 screen,out bool enemy)
        {
            if(Match.Phase==MatchPhase.Preparation)
            {
                // Placement targets belong to cells, even when another figure overlaps
                // them or an exchange temporarily hides their destination renderer.
                var world=BoardVisualProjection.ScreenToWorldPlane(GameCamera, screen);
                if(Match.Mapper.TryGetCell(world,out var cell)&&cell.OccupiedBy!=null)
                    foreach(var pair in Match.Actors)
                        if(ReferenceEquals(pair.Value,cell.OccupiedBy)&&pair.Value.IsAlive&&pair.Value.Side==Match.LocalSide)
                        {enemy=false;return pair.Key;}
                var visibleOwn = HitVisibleOwnSprite(screen);
                if(visibleOwn != null) { enemy=false; return visibleOwn; }
                // Anonymous preparation circles have no inspection target or character identity.
                if(!Match.IsTraining){enemy=false;return null;}
            }
            enemy=false;OwnedUnit best=null;float min=45*GameCamera.pixelRect.height/PortraitViewport.Height;
            foreach(var pair in Match.Actors)
            {
                if(pair.Value==null||!pair.Value.IsAlive||pair.Value.IsUnderground)continue;
                Vector2 point=GameCamera.WorldToScreenPoint(pair.Value.transform.position+Vector3.up*.45f);
                float distance=Vector2.Distance(screen,point);if(distance<min){min=distance;best=pair.Key;enemy=pair.Value.Side!=Match.LocalSide;}
            }
            return best;
        }
        static Vector2 InputPosition()
        {
            if(Touchscreen.current!=null && (Touchscreen.current.primaryTouch.press.isPressed||Touchscreen.current.primaryTouch.press.wasReleasedThisFrame))return Touchscreen.current.primaryTouch.position.ReadValue();
            return Mouse.current!=null?Mouse.current.position.ReadValue():Vector2.zero;
        }
        public Vector2 ToCanvas(Vector2 screen)
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(CanvasRoot,screen,null,out var local);
            return new Vector2(local.x+CanvasRoot.rect.width/2,CanvasRoot.rect.height/2-local.y);
        }
        void RefreshHighlights()
        {
            rangePreviewDirty=true;
            // Keep clearing any retired cell contours while preserving the physical
            // board and the single landing-cell light used by the placement preview.
            foreach(var h in highlights)if(h!=null){h.SetActive(false);Destroy(h);}highlights.Clear();
        }
        public void ShowInspection(OwnedUnit owned,bool enemy)
        {
            if(BattleTutorial&&!TutorialAllowsUnit(owned,enemy,false)&&!(TutorialAllows(TutorialAction.InspectOffer)&&owned?.Definition.Id==guidedWhelpId))return;
            if(owned==null||Match?.Phase==MatchPhase.Menu&&!CanInspectCollectionCharacter(owned.Definition))return;
            if(owned.Definition.UsesDocumentedRules){ShowDocumentedInspection(owned,enemy);return;}
            CloseModal();inspected=owned;inspectedEnemy=enemy;
            bool summoned=Match.Actors.TryGetValue(owned,out var inspectedActor)&&inspectedActor.IsCombatSummon;
            modal=Panel(CanvasRoot,"Inspection shade",new Rect(0,0,540,960),new Color(0,0,0,.55f));
            var box=Panel(modal,"Unit sheet",new Rect(28,158,484,680),ink);
            DismissOnOutside(box,CloseModal);
            var summonSprite = summoned && owned.Definition.Id == "dummy"
                ? inspectedActor.GetComponent<UnitPresentation>()?.Renderer?.sprite : null;
            if (summonSprite != null) Image(box,summonSprite,new Rect(15,15,90,94));
            else Portrait(box,owned.Definition.Id,new Rect(15,15,90,94));
            Label(box,owned.Definition.DisplayName+(enemy?" · OPPONENT":""),new Rect(113,26,344,40),27,gold,FontStyle.Bold,TextAnchor.MiddleLeft);
            inspectStats=Label(box,StatsText(owned),new Rect(24,113,436,88),17,Color.white,FontStyle.Normal,TextAnchor.MiddleLeft);
            Label(box,"ABILITY · "+GameText.AbilityName(owned.Definition.BaseAbility),new Rect(24,214,436,30),16,cyan,FontStyle.Bold,TextAnchor.MiddleLeft);
            DescriptionLabel(box,GameText.AbilityDescriptionContent(owned.Definition.BaseAbility,owned.Definition),new Rect(24,243,436,61),16,Color.white,FontStyle.Normal,TextAnchor.UpperLeft);
            int row=0;
            if(owned.Definition.IsMonster&&!AbilityBalance.IsRetiredArmorEffect(owned.Definition.MonsterUpgrade?.EffectId??owned.Definition.MonsterUpgrade?.Id))
            {
                var trick=owned.Definition.MonsterUpgrade;
                if(!enemy||owned.HasMonsterUpgrade)Label(box,(owned.HasMonsterUpgrade?"◆ ":"")+GameText.AbilityName(trick),new Rect(24,324,436,30),20,gold,FontStyle.Bold,TextAnchor.MiddleLeft);
                if(!enemy||owned.HasMonsterUpgrade)DescriptionLabel(box,GameText.AbilityDescriptionContent(trick,owned.Definition),new Rect(24,365,436,103),17,Color.white,FontStyle.Normal,TextAnchor.UpperLeft);
                if(!enemy&&owned.HasMonsterUpgrade)
                    Label(box,GameText.Spanish?"Trick adquirido":"Trick purchased",new Rect(24,488,436,35),17,cyan);
                if(!enemy && !owned.HasMonsterUpgrade && Match.Phase==MatchPhase.Preparation)
                {
                    var upgrade=Button(box,"TRICK · "+trick.Cost+" MOONKENS",new Rect(94,542,296,45),()=>{Match.UpgradeMonster();ShowInspection(owned,false);},gold,ink,16,null);
                    SetMoonkenButtonCost(upgrade,"TRICK",trick.Cost);
                }
                else if(!enemy&&!owned.HasMonsterUpgrade)
                    MoonkenCost(box,trick.Cost,new Rect(218,488,48,48));
            }
            else if(summoned)
                Label(box,"SUMMONED BY KAYON\n\nThis Dummy fights for this round, then disappears.",new Rect(24,324,436,128),17,cyan,FontStyle.Normal,TextAnchor.UpperLeft);
            else if(!owned.Definition.IsMonster)foreach(int i in owned.Definition.TrickDisplayOrder())
            {
                if(enemy&&!owned.Tricks[i])continue;
                int index=i;var trick=owned.Definition.Tricks[i];if(trick==null||AbilityBalance.IsRetiredArmorEffect(trick.EffectId??trick.Id))continue;float y=316+row*90;
                Label(box,(owned.Tricks[i]?"★ ":"☆ ")+GameText.AbilityName(trick),new Rect(24,y,318,25),17,owned.Tricks[i]?gold:Color.white,FontStyle.Bold,TextAnchor.MiddleLeft);
                DescriptionLabel(box,GameText.AbilityDescriptionContent(trick,owned.Definition),new Rect(24,y+28,418,55),14,new Color(.86f,.92f,.94f),FontStyle.Normal,TextAnchor.UpperLeft);
                if(!enemy&&owned.Copies>0&&!owned.Tricks[i]&&Match.Phase==MatchPhase.Preparation&&Match.Player.Offers.Any(o=>o!=null&&o.UnitId==owned.Definition.Id))
                {
                    var choice=Button(box,"",new Rect(352,y,107,32),()=>{Match.ChooseTrick(owned.Definition.Id,index);ShowInspection(owned,false);},new Color(.22f,.36f,.38f),gold,12,null);
                    SetMoonkenButtonCost(choice,"",owned.NextTrick==i?null:(int?)trick.Cost);
                    if(owned.NextTrick==i)PixelBorder(choice,new Color32(102,171,133,255),2);
                }
                row++;
            }
            var close=Button(box,GameText.Close,new Rect(24,614,436,43),CloseModal,new Color(.19f,.31f,.35f),Color.white,17,"UI_panel_cerrar");
            close.name="CERRAR";
        }
        string StatsText(OwnedUnit owned)
        {
            Match.Actors.TryGetValue(owned,out var actor);
            bool spanish=GameText.Spanish;
            if(actor!=null&&Match.Phase!=MatchPhase.Preparation&&Match.Phase!=MatchPhase.Menu)
            {
                if(Match.Simulation!=null)return inspectionTextCache.Format(owned,Match.Simulation.CaptureBattleStats(actor),spanish);
                var current=actor.BaseStats;
                return inspectionTextCache.Rows(owned,actor,actor.CombatResetVersion,actor.PreciseHealth,actor.RoundBaseHealth,current.Attack,actor.RoundBaseDamage,
                    current.AttackInterval>0?1m/(decimal)current.AttackInterval:0,actor.RoundBaseAttacksPerSecond,actor.Energy,current.EnergyMax,spanish);
            }
            var stats=UnitStats.FromDefinition(owned.Definition,owned,true);
            float aps=stats.AttackInterval>0?1f/stats.AttackInterval:0;
            return inspectionTextCache.Rows(owned,null,0,stats.MaxHealth,stats.MaxHealth,stats.Attack,stats.Attack,(decimal)aps,aps,0,stats.EnergyMax,spanish);
        }
        bool BattleMenuOpen=>modal!=null&&(modal.name=="Pause"||modal.name=="Help"||modal.name=="Audio");
        void ShowPause()
        {
            if(TutorialRestricted)return;
            if(Match.IsOnline||Match.OnlineAdmissionPrepared||Match.Phase==MatchPhase.Menu)return;
            Match.Pause(true);
            CloseModal();modal=Panel(CanvasRoot,"Pause",new Rect(0,0,540,960),new Color(.02f,.055f,.08f,.95f));
            Label(modal,"PAUSED",new Rect(40,230,460,64),46,gold,FontStyle.Bold);
            var resume=Button(modal,"CONTINUE",new Rect(64,352,412,64),()=>{CloseModal();Match.Pause(false);},gold,ink);
            resume.name="CONTINUAR";
            Button(modal,"How to play",new Rect(64,440,412,64),ShowHelp,new Color(.17f,.29f,.33f),Color.white);
            Button(modal,"Sound",new Rect(64,528,412,64),ShowAudio,new Color(.17f,.29f,.33f),Color.white);
            var back=Button(modal,"BACK TO MENU",new Rect(64,640,412,64),()=>{CloseModal();SelectedId=null;Match.Menu();},new Color(.25f,.16f,.20f),Color.white);
            back.name="VOLVER AL MENÚ";
        }
        void ShowHelp()
        {
            CloseModal();modal=Panel(CanvasRoot,"Help",new Rect(0,0,540,960),new Color(.025f,.065f,.09f,.97f));
            Label(modal,"YOUR FIRST MATCH",new Rect(64,100,412,56),30,gold,FontStyle.Bold);
            var help=Label(modal,GameText.FirstMatchHelp,new Rect(64,184,412,518),18,Color.white,FontStyle.Normal,TextAnchor.UpperLeft);
            help.resizeTextForBestFit=true;help.resizeTextMinSize=14;help.resizeTextMaxSize=18;
            if(Match.Phase==MatchPhase.Menu)
            {
                var tutorial=Button(modal,GameText.Spanish?"TUTORIAL Y PRÁCTICA":"TUTORIAL AND PRACTICE",new Rect(64,716,412,68),ShowTutorialReviewMenu,ink,Color.white,19);
                tutorial.name="Open tutorial review";
            }
            Button(modal,"GOT IT",new Rect(64,800,412,68),()=>{CloseModal();if(Match.Phase!=MatchPhase.Menu)ShowPause();else OpenHome();},gold,ink);
        }
        void ShowAudio()
        {
            CloseModal();modal=Panel(CanvasRoot,"Audio",new Rect(0,0,540,960),new Color(.025f,.065f,.09f,.97f));
            Label(modal,GameText.Sound,new Rect(40,199,460,60),40,gold,FontStyle.Bold);
            var body=Panel(modal,"Audio channels",new Rect(40,288,460,232),new Color32(240,239,225,255),false);
            ShowVolumeSliders(body);
            string muteEffects=audioSource.volume>0
                ? (GameText.Spanish?"SILENCIAR EFECTOS":"MUTE EFFECTS")
                : (GameText.Spanish?"ACTIVAR EFECTOS":"UNMUTE EFFECTS");
            Button(modal,muteEffects,new Rect(100,540,340,60),()=>
            {
                bool enable=audioSource.volume<=0;
                SetVolume(enable ? .7f : 0f);
                if(enable)PlaySound("UI_interruptor_on");
                ShowAudio();
            },new Color(.18f,.3f,.34f),Color.white,17,null);
            Button(modal,GameText.Back,new Rect(64,636,412,64),()=>{CloseModal();if(Match.Phase!=MatchPhase.Menu)ShowPause();else ShowSettings();},gold,ink,soundId:"UI_volver");
        }
        void SetVolume(float volume){audioSource.volume=koSource.volume=selectionSource.volume=Mathf.Clamp01(volume);PlayerPrefs.SetFloat("monster-pouch.volume",audioSource.volume);PlayerPrefs.Save();}
        public void CloseModal(){if(TutorialRestricted)tutorialInputEpoch++;refreshAbilityPurchase=null;RestoreBriefCabinet();if(modal!=null){modal.gameObject.SetActive(false);Destroy(modal.gameObject);}modal=null;inspected=null;inspectStats=null;inspectionTextCache.Clear();CancelBoardPointer();HideAllUnitHoldProgress();}
        void BuildSounds()
        {
            musicPlayer=gameObject.AddComponent<EronyaMusicPlayer>();
            foreach (var clip in Resources.LoadAll<AudioClip>("MonsterPouch/Sfx/Round"))
                sounds.Add(clip.name,clip);
            audioSource=gameObject.AddComponent<AudioSource>();audioSource.volume=PlayerPrefs.GetFloat("monster-pouch.volume",.65f);audioSource.playOnAwake=false;
            foreach (var clip in Resources.LoadAll<AudioClip>("MonsterPouch/Sfx/Reborn"))
                sounds.Add(clip.name,clip);
            foreach (var clip in Resources.LoadAll<AudioClip>("MonsterPouch/Sfx/UiRevised"))
                sounds[clip.name]=clip;
            koSource=gameObject.AddComponent<AudioSource>();
            koSource.playOnAwake=false;
            koSource.volume=audioSource.volume;
            koSource.priority=64;
            selectionSource=gameObject.AddComponent<AudioSource>();
            selectionSource.playOnAwake=false;
            selectionSource.volume=audioSource.volume;
            var combatSounds=gameObject.AddComponent<CombatSfxPlayer>();
            combatSounds.Configure(Match,()=>audioSource.volume);
            var frenzyAlarm=gameObject.AddComponent<FrenzyAlarmPlayer>();
            frenzyAlarm.Configure(Match,()=>audioSource.volume);
            var roundResults=gameObject.GetComponent<RoundResultAudioPlayer>();
            if(roundResults==null)roundResults=gameObject.AddComponent<RoundResultAudioPlayer>();
            roundResults.Configure(Match,()=>audioSource.volume);
            musicPlayer.Configure(Match, () => online != null && online.LastVerifiedRound == Match.Round,
                () => audioSource.volume > 0f && (audioSource.isPlaying || koSource.isPlaying || combatSounds.IsPlaying || frenzyAlarm.IsPlaying),
                () => this!=null && isActiveAndEnabled && contentViewReady && page!=null && page.gameObject.activeInHierarchy && !StarterSelectionOpen && !tutorialLaunchQueued);
            var hit=Resources.Load<AudioClip>("MonsterPouch/Sfx/Combat/blotan_hit");
            if(hit!=null)sounds["hit"]=hit;
        }
        void PlaySound(string id)
        {
            if (id == null || audioSource == null) return;
            if (id == "round-flag" && Match.UsesHealthTiebreaker) return;
            if (id == "round-flag") id = Match.LastRoundWinner == Match.LocalSide ? "flag-local" : "flag-rival";
            if (id == "button") id = "UI_tap_suave";
            if (id == "reject") id = resolvingDrag ? "UI_soltar_invalido" : "UI_error";
            if (resolvingDrag && id == "UI_mini_colocar") id = "UI_soltar_valido";
            if (!sounds.TryGetValue(id,out var clip)) return;
            soundSequence++;
            if (id.StartsWith("KO_", StringComparison.Ordinal))
            {
                koSource.clip = clip;
                koSource.Play();
            }
            else if (id == "UI_mini_seleccionar" || id == "UI_heroe_seleccionar" ||
                     id == "UI_seleccionar" || id == "UI_deseleccionar")
            {
                selectionSource.PlayOneShot(clip);
                if (selectionSource.volume > 0f) musicPlayer.SelectionPlayed(clip.length);
            }
            else
            {
                float gain = id == "flag-local" || id == "flag-rival" ? .43f : 1f;
                audioSource.PlayOneShot(clip,gain);
            }
        }

        void ClickWithSound(Action action,string fallback)
        {
            // A synchronous purchase, rejection or other outcome owns its click.
            int before=soundSequence;
            action();
            if (soundSequence==before) PlaySound(fallback);
        }

        Vector2? releaseLightOrigin;
        internal void ReleasePreparationDrag(Action release,Vector2? origin=null)
        {
            resolvingDrag=true;
            releaseLightOrigin=origin;
            try { release(); }
            finally { resolvingDrag=false;releaseLightOrigin=null; }
        }

        internal void PlayListStep() => PlaySound("UI_lista_scroll");
        void OnDestroy()
        {
            ClearPendingPlacement();
            DisposeRangeForecast();
            ForgetPlazaIdentity();
            DisposeCanonicalLobbyProjection();
            DisposeCharacterSkinCommerce();
            DisposeCharacterSkinEffects();
            CharacterSkinRuntime.Clear();
            DisposeMatchEntryPresentation();
            CancelRoundMapTransition();
            RestoreMapTransitionInput();
            if(Match!=null)
            {
                Match.RoundTransitionRequested -= BeginRoundMapTransition;
                Match.RoundIntroductionRequested -= BeginRecoveredRoundIntroduction;
                Match.Changed -= CancelRoundMapTransitionOnMenu;
            }
            if(placementGlow!=null){Destroy(placementGlow.texture);Destroy(placementGlow);}
            if(placementRibbon!=null){Destroy(placementRibbon.texture);Destroy(placementRibbon);}
            if (!contentViewReady) return;
            Updates.ContentUpdateClient.GameplayActive = null;
            DisposeBoardSelectionFeedback();
            DisposeNotices();
            if(online!=null)online.MatchCompletedVerified-=RecordVerifiedTrophyMatch;
#if UNITY_ANDROID && !UNITY_EDITOR
            MobileFrameRatePolicy.MenuFrame(false,0);
#endif
            Screen.sleepTimeout=originalSleepTimeout;
            if(ownsArtCatalog&&art!=null)Destroy(art);
            if(Match!=null)Match.Changed-=UpdateProgression;
            CancelPlacementExchange();
            if(Match!=null)
            {
                Match.Sound -= PlaySound;
                Match.Changed -= RetireCommittedDuelSearch;
                Match.Changed -= HandlePlacementMatchChanged;
                Match.Changed -= EnsureRoundArrivalsScheduled;
                Match.PlacementExchanged -= AnimatePlacementExchange;
            }
            if(briefDisplay!=null)Destroy(briefDisplay);
            if(briefBodySprite!=null)Destroy(briefBodySprite);
            if(briefLidSprite!=null)Destroy(briefLidSprite);
            ReleaseBattleBriefArtwork();
        }
        IEnumerator Projectile(BattleUnit actor,BattleUnit target,float impactDelay)
        {
            var style=ProjectileFor(actor);
            if(style==null||style.Flight.Length==0)yield break;
            var simulation=Match.Simulation;
            bool charged=simulation!=null&&simulation.IsNextHitLethal(actor);
            float windup=CombatSimulation.GetAttackWindup(actor),t=0;
            float released=simulation.Elapsed+windup;
            int attackVersion=actor.AttackResetVersion;
            while(simulation.Elapsed+.00001f<released&&Match.Phase==MatchPhase.Combat&&Match.Simulation==simulation&&actor!=null&&actor.AttackResetVersion==attackVersion)yield return null;
            if(Match.Phase!=MatchPhase.Combat||Match.Simulation!=simulation||actor==null||target==null||actor.AttackResetVersion!=attackVersion)yield break;
            Vector3 from=new ProjectileVisualTarget(actor,Vector3.up*.5f).Sample();
            var endpoint=ProjectileVisualTarget.Center(target);
            var sprite=NewEffect("projectile-"+style.UnitId);t=0;float travel=Mathf.Max(.1f,impactDelay-windup);
            var heading=new ProjectileFlightHeading();
            Vector3 FlightWorld(float phase,Vector3 end)
            {
                var p=Vector3.Lerp(from,end,phase);
                if(style.UnitId=="anuik")p.y+=Mathf.Sin(phase*Mathf.PI)*.18f;
                return p;
            }
            while(simulation.Elapsed-released<travel&&Match.Phase==MatchPhase.Combat&&Match.Simulation==simulation&&endpoint.IsCurrent)
            {
                t=ProjectileFlightRendering.TimelineElapsed(simulation,released,travel);
                Vector3 end=endpoint.Sample();
                float phase=Mathf.Clamp01(t/travel);
                Vector3 position=FlightWorld(phase,end);
                DrawEffect(sprite,style,style.Flight[Mathf.FloorToInt(t*16)%style.Flight.Length],position,charged?1.35f:1);
                SizeProjectile(sprite, actor, charged ? "charged" : "flight", position);
                var tangent=heading.HasSample ? Vector2.zero : ProjectileCanvasPoint(FlightWorld(Mathf.Min(1,phase+.001f),end))-ProjectileCanvasPoint(FlightWorld(Mathf.Max(0,phase-.001f),end));
                sprite.rectTransform.localRotation=Quaternion.Euler(0,0,heading.Sample(ProjectileCanvasPoint(position),tangent));
                    OwnAttackFxRuntime.ApplyBound(sprite,actor.BaseStats.DefinitionId,"attack","flight",heading.Direction,phase,source:actor);
                yield return null;
            }
            if(sprite!=null)Destroy(sprite.gameObject);
        }
        ProjectileArt ProjectileFor(BattleUnit actor)
        {
            if(actor==null)return null;
            foreach(var pair in Match.Actors)
                if(pair.Value==actor)return projectileArt?.Get(pair.Key.Definition.Id);
            return null;
        }
        Image NewEffect(string name)
        {
            var rect=Panel(effects,name,new Rect(0,0,1,1),Color.clear,false);
            rect.pivot=new Vector2(.5f,.5f);
            var sprite=rect.gameObject.AddComponent<Image>();sprite.raycastTarget=false;sprite.preserveAspect=true;
            return sprite;
        }
        Vector2 ProjectileCanvasPoint(Vector3 world)
        {
            var p=ToCanvas(GameCamera.WorldToScreenPoint(world));
            return new Vector2(p.x,-p.y);
        }
        void DrawEffect(Image image,ProjectileArt style,Sprite frame,Vector3 position,float scale)
        {
            if(image==null||frame==null)return;
            image.sprite=frame;
            Vector2 point=ToCanvas(GameCamera.WorldToScreenPoint(position));
            image.rectTransform.anchoredPosition=new Vector2(Mathf.Round(point.x),-Mathf.Round(point.y));
            image.rectTransform.sizeDelta=ProjectileFlightRendering.CatalogFrame(frame,style,scale).Size;
        }
        IEnumerator ImpactEffect(BattleUnit actor,BattleUnit target,bool lethal)
        {
            var style=ProjectileFor(actor);
            if(style==null||style.Impact.Length==0||target==null)yield break;
            var simulation=Match.Simulation;
            var endpoint=ProjectileVisualTarget.Center(target);
            Vector3 position=endpoint.Sample();
            var effect=NewEffect((lethal?"fatal-":"impact-")+style.UnitId);
            float elapsed=0,duration=lethal?.44f:.32f;
            while(elapsed<duration&&Match.Simulation==simulation&&Match.Phase!=MatchPhase.Menu)
            {
                elapsed+=Time.deltaTime;
                position=endpoint.Sample();
                int frame=Mathf.Min(style.Impact.Length-1,Mathf.FloorToInt(elapsed/duration*style.Impact.Length));
                DrawEffect(effect,style,style.Impact[frame],position,lethal?1.8f:1);
                    OwnAttackFxRuntime.ApplyBound(effect,actor.BaseStats.DefinitionId,"attack","impact",target.transform.position-actor.transform.position,elapsed/duration);
                yield return null;
            }
            if(effect!=null)Destroy(effect.gameObject);
        }
        IEnumerator UpgradeStar(Vector2 from,OwnedUnit target,int before)
        {
            if(target.Location==UnitLocation.Field)
            {
                // The receipt updates the original unit in place. Use its private
                // projected trick for the flight so it has the same icon as local play.
                var artSource=target;
                if(Match.AuthorityPlacementPreview is PouchState preview &&
                    preview.Owned.TryGetValue(target.Definition.Id,out var staged) &&
                    staged.Location==UnitLocation.Field && staged.Deployment==target.Deployment)
                    artSource=staged;
                yield return FieldUpgradeLight(from,target,NewTrickArtwork(artSource,before));
                yield break;
            }
            var star=Label(effects,"★",new Rect(from.x,from.y,30,30),28,gold);float t=0;
            var player=Match.Player;
            while(t<.6f&&Match.Player==player&&Match.Phase==MatchPhase.Preparation)
            {
                t+=Time.deltaTime;
                Vector2 end=UpgradeStarDestination(target,from);
                Vector2 p=Vector2.Lerp(from,end,Mathf.SmoothStep(0,1,t/.6f));
                SetRect(star.rectTransform,new Rect(p.x-15,p.y-15,30,30));yield return null;
            }
            if(star!=null)Destroy(star.gameObject);
        }
        Vector2 UpgradeStarDestination(OwnedUnit target,Vector2 fallback)
        {
            if(target.Location==UnitLocation.Field&&Match.Actors.TryGetValue(target,out var actor)&&actor!=null)
            {
                return FieldBody(target,WorldToPortrait(actor.transform.position+Vector3.up)).center;
            }
            return UpgradePortraitCenter(StorageExchangeCard(target,target.Location,target.BriefSlot,false),fallback);
        }
        Vector2 UpgradePortraitCenter(RectTransform card,Vector2 fallback)
        {
            if(card==null)return fallback;
            var portrait=card.GetComponentsInChildren<Image>().FirstOrDefault(item=>item.name=="Art");
            var rect=portrait!=null?portrait.rectTransform:card;
            return ToCanvas(RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center)));
        }
        IEnumerator SellMoonkens(Vector2 from,int amount,MoonkenDelivery delivery=null)
        {
            var owner=Match.Player;int round=Match.Round;
            int count=delivery!=null?Mathf.Clamp(amount,1,7):Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(1,amount)*.75f),3,7);
            // Match the HUD artwork throughout the flight, without shrinking at the end.
            Vector2 size=currencyIcon!=null?currencyIcon.rect.size:Vector2.one*CombatMoonkenDiameter;
            var chips=new RectTransform[count];
            for(int i=0;i<count;i++)
            {
                chips[i]=Panel(effects,"Sold Moonken",new Rect(from-size*.5f,size),Color.clear,false);
                if(MoonIcon!=null)
                {
                    var image=chips[i].gameObject.AddComponent<Image>();image.sprite=MoonIcon;image.preserveAspect=true;image.raycastTarget=false;
                }
                else Label(chips[i],"●",new Rect(Vector2.zero,size),Mathf.RoundToInt(size.y*.9f),gold,FontStyle.Bold);
            }
            float travel=delivery?.TravelDuration??Mathf.Max(.1f,sellMoonkenTravelDuration),stagger=delivery!=null?0:Mathf.Max(0,sellMoonkenStagger),elapsed=0;
            while(elapsed<travel+stagger*(count-1)&&Match.Player==owner&&
                (delivery!=null?!delivery.Canceled&&Match.Phase!=MatchPhase.Menu:Match.Round==round&&Match.Phase==MatchPhase.Preparation))
            {
                elapsed=delivery!=null?Mathf.Max(0,delivery.Elapsed-delivery.ShineDuration):elapsed+(Match.Paused?0:Time.unscaledDeltaTime);
                Vector2 target=CurrencyTarget();
                Rect safe=BattleSafePageRect();
                for(int i=0;i<count;i++)
                {
                    if(chips[i]==null)continue;
                    float t=Mathf.Clamp01((elapsed-i*stagger)/travel);
                    float eased=1-Mathf.Pow(1-t,3);
                    Vector2 spread=new Vector2((i-(count-1)*.5f)*14,Mathf.Sin(i*2.1f)*8);
                    Vector2 p=Vector2.Lerp(from+spread,target,eased);
                    p.y-=Mathf.Sin(t*Mathf.PI)*(34+i%2*8);
                    p=KeepMoonkenVisible(p,size.x*.5f,safe);
                    SetRect(chips[i],new Rect(p-size*.5f,size));
                    if(t>=1)
                    {
                        chips[i].gameObject.SetActive(false);Destroy(chips[i].gameObject);chips[i]=null;
                        PopCurrencyIcon();
                    }
                }
                yield return null;
            }
            foreach(var chip in chips)if(chip!=null)Destroy(chip.gameObject);
        }
        Vector2 CurrencyTarget()
        {
            RectTransform target=currencyIcon!=null?currencyIcon:currencyCounter;
            if(target==null)return new Vector2(411,CardTableArena.BriefTop+86+BankColumnOffset);
            return ToCanvas(RectTransformUtility.WorldToScreenPoint(null,target.TransformPoint(target.rect.center)));
        }
        void PopCurrencyIcon()
        {
            currencyPopInitialScale=currencyIcon!=null?currencyIcon.localScale.x:1;
            currencyPopStarted=Time.unscaledTime;currencyPopPlayer=Match.Player;currencyPopRound=Match.Round;
            UpdateCurrencyPop();
        }
        void UpdateCurrencyPop()
        {
            if(currencyText!=null&&Match.Player!=null&&displayedMoonkens!=Match.Player.Coins)
            {
                displayedMoonkens=Match.Player.Coins;
                currencyText.text=displayedMoonkens.ToString();
            }
            if(currencyIcon==null)return;
            bool current=currencyPopStarted>=0&&Match.Player==currencyPopPlayer&&Match.Round==currencyPopRound&&Match.Phase!=MatchPhase.Menu;
            float t=current?Mathf.Clamp01((Time.unscaledTime-currencyPopStarted)/Mathf.Max(.05f,currencyPunchDuration)):1;
            float peak=Mathf.Max(1,currencyPunchScale);
            float scale=t<.25f?Mathf.Lerp(currencyPopInitialScale,peak,Mathf.SmoothStep(0,1,t/.25f)):
                Mathf.Lerp(peak,1,Mathf.SmoothStep(0,1,(t-.25f)/.75f));
            // Scale about the icon's own center; the number and landing point remain fixed.
            currencyIcon.localScale=Vector3.one*scale;
        }
        static string Stars(int n)=>new string('★',Mathf.Clamp(n,0,3));
        public RectTransform Panel(Transform parent,string name,Rect rect,Color color,bool raycast=true)
        {
            var go=new GameObject(name,typeof(RectTransform));go.transform.SetParent(parent,false);var rt=go.GetComponent<RectTransform>();SetRect(rt,rect);
            if(color.a>0){var image=go.AddComponent<Image>();image.color=color;image.raycastTarget=raycast;if(raycast&&color.a>.8f&&rect.height<800)PixelBorder(rt,Color.Lerp(color,new Color(.70f,.49f,.22f),.48f),2);}return rt;
        }
        RectTransform HitArea(Transform parent,string name,Rect rect)
        {
            var rt=Panel(parent,name,rect,Color.clear,false);
            var hit=rt.gameObject.AddComponent<Image>();hit.color=Color.clear;hit.raycastTarget=true;hit.canvasRenderer.cullTransparentMesh=false;return rt;
        }
        void PixelBorder(RectTransform parent,Color color,int thickness)
        {
            float w=parent.rect.width,h=parent.rect.height;
            // Rectangular strips keep the controls on the same hard pixel grid as the artwork.
            foreach(var edge in new[]{new Rect(2,0,w-4,thickness),new Rect(2,h-thickness,w-4,thickness),new Rect(0,2,thickness,h-4),new Rect(w-thickness,2,thickness,h-4)})
                Panel(parent,"Pixel edge",edge,color,false);
            Panel(parent,"Pixel shade",new Rect(3,h-4,w-6,2),new Color(0,0,0,.28f),false);
        }
        public static void SetRect(RectTransform rt,Rect rect)
        {rt.anchorMin=rt.anchorMax=new Vector2(0,1);rt.pivot=new Vector2(0,1);rt.anchoredPosition=new Vector2(rect.x,-rect.y);rt.sizeDelta=new Vector2(rect.width,rect.height);}
        Text DescriptionLabel(Transform parent,PlayerDescriptionContent text,Rect rect,int size,Color color,FontStyle style=FontStyle.Normal,TextAnchor align=TextAnchor.MiddleCenter)
        {
            var viewport=HitArea(parent,"Description viewport",rect);viewport.gameObject.AddComponent<RectMask2D>();
            var label=Label(viewport,"",new Rect(0,0,rect.width,rect.height),size,color,style,align);
            PlayerDescriptionFormatter.Set(label,text,ink);
            label.rectTransform.sizeDelta=new Vector2(rect.width,Mathf.Max(rect.height,label.preferredHeight+4));
            var scroll=viewport.gameObject.AddComponent<ScrollRect>();scroll.viewport=viewport;scroll.content=label.rectTransform;scroll.horizontal=false;scroll.movementType=ScrollRect.MovementType.Clamped;
            viewport.GetComponent<Image>().raycastTarget=true;return label;
        }
        Text Label(Transform parent,string text,Rect rect,int size,Color color,FontStyle style=FontStyle.Normal,TextAnchor align=TextAnchor.MiddleCenter)
        {
            var rt=Panel(parent,"Text",rect,Color.clear,false);var label=rt.gameObject.AddComponent<Text>();label.font=style==FontStyle.Bold&&size>=16?headingFont:font;label.fontSize=Mathf.Max(10,size);label.color=color;label.fontStyle=FontStyle.Normal;label.text=GameText.Resolve(text);label.alignment=align;label.raycastTarget=false;label.horizontalOverflow=HorizontalWrapMode.Wrap;label.verticalOverflow=VerticalWrapMode.Truncate;label.lineSpacing=1.12f;label.alignByGeometry=false;return label;
        }
        RectTransform Button(Transform parent,string text,Rect rect,Action action,Color background,Color foreground,int size=20,string soundId="UI_tap_suave")
        {
            bool lobby = Match!=null && Match.Phase==MatchPhase.Menu;
            var rt = lobby && background.a>.1f ? HitArea(parent,text,rect) : Panel(parent,text,rect,background);
            var b=rt.gameObject.AddComponent<Button>();
            b.onClick.AddListener(()=>InvokeTutorialControl(rt,action,soundId));
            var c=b.colors;c.highlightedColor=new Color(1,1,1,.9f);c.pressedColor=new Color(.72f,.8f,.8f);b.colors=c;
            if(background.a>.1f)RetroButtonMotion.Attach(rt,b,Color.Lerp(background,new Color(.35f,.32f,.29f),.2f),true);
            Label(rt,text,new Rect(6,3,rect.width-12,rect.height-6),size,foreground,FontStyle.Bold);
            return rt;
        }
        void Image(Transform parent,Sprite sprite,Rect rect,Color? color=null)
        {
            if(sprite==null)return;
            var rt=Panel(parent,"Art",rect,Color.clear,false);
            // PreserveAspect uses the RectTransform pivot to distribute spare space.
            // Keep the same rectangle, but fit the visible sprite around its center.
            rt.pivot=new Vector2(.5f,.5f);
            rt.anchoredPosition=new Vector2(rect.x+rect.width*.5f,-rect.y-rect.height*.5f);
            var im=rt.gameObject.AddComponent<Image>();im.sprite=sprite;im.preserveAspect=true;im.raycastTarget=false;im.color=color??Color.white;
            if(sprite.name.StartsWith("anuik-",StringComparison.Ordinal))im.material=Resources.Load<Material>("MonsterPouch/AnuikContourUI");
        }
        // Compatibility name for existing roster/offer slots. Character icons are
        // reserved for PlayerAvatarGraphic in profile customization.
        void Portrait(Transform parent,string id,Rect rect,Color? color=null)
            =>Figure(parent,id,rect,false,color:color);
        void SelectionFigure(Transform parent,string id,Rect rect,Color? color=null)
            =>Figure(parent,id,rect,false,context:LobbyArtworkContext.CharacterSelection,color:color);
    }

    // A persistent surface below the other UI captures the entire board gesture.
    // EventSystem preserves the press origin and routes mouse and touch identically.
    public sealed class BoardPointerGesture : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IEndDragHandler
    {
        LocalGameUI ui;int? pointer;
        public void Configure(LocalGameUI owner){ui=owner;}
        public void OnPointerDown(PointerEventData e)
        {
            if(ui==null)return;
            // The owner may have cancelled for a modal/phase/disable without a pointer-up.
            if(!ui.BoardPointerActive)pointer=null;
            if(pointer==null && e.button==PointerEventData.InputButton.Left && ui.BeginBoardPointer(e.position))pointer=e.pointerId;
        }
        void Update()
        {if(ui!=null&&!ui.UnitHoldAllowed&&(pointer!=null||ui.BoardPointerActive))OnDisable();}
        public void OnDrag(PointerEventData e){if(pointer==e.pointerId)ui.MoveBoardPointer(e.position);}
        public void OnPointerUp(PointerEventData e){if(pointer==e.pointerId){ui.EndBoardPointer(e.position);pointer=null;}}
        public void OnEndDrag(PointerEventData e){if(pointer==e.pointerId){ui.CancelBoardPointer();pointer=null;}}
        void OnDisable(){if(ui!=null)ui.CancelBoardPointer();pointer=null;}
        void OnApplicationFocus(bool focused){if(!focused)OnDisable();}
        void OnApplicationPause(bool paused){if(paused)OnDisable();}
    }

    public sealed class BriefOfferGesture : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IEndDragHandler
    {
        LocalGameUI ui;int slot;long token;Vector2 position;int? pointer;TutorialInputStamp? tutorialContext;
        readonly PointerGesture gesture=new PointerGesture();
        readonly BriefDragSnap briefSnap=new BriefDragSnap();
        public string UnitId { get; private set; }
        public void Configure(LocalGameUI owner,int offerSlot,long offerToken,string id)
        {ui=owner;slot=offerSlot;token=offerToken;UnitId=id;}
        public void OnPointerDown(PointerEventData e)
        {
            if(pointer!=null||ui==null||!ui.UnitHoldAllowed||!ui.BriefReady||e.button!=PointerEventData.InputButton.Left)return;
            if(!ui.TutorialMayPressOffer(slot,token))return;
            tutorialContext=ui.TutorialInputContext;
            ui.BeginBriefOfferPress(slot,token);
            briefSnap.Begin(ui,e.position);
            pointer=e.pointerId;position=e.position;gesture.Begin(position,Time.unscaledTime);ui.TrackPreparationPress(gesture);ui.UpdateUnitHoldProgress(gesture,position);
        }
        public void OnDrag(PointerEventData e)
        {if(pointer!=e.pointerId)return;Advance(e.position);if(gesture.Dragging)ui.PreviewOffer(slot,token,briefSnap.Resolve(ui,position),position);}
        void Update(){if(gesture.Active)Advance(position);}
        void Advance(Vector2 next)
        {
            if(ui==null||!ui.InBattleInteractionViewport(next)||!ui.UnitHoldAllowed||!ui.BriefReady||!ui.TutorialContextValid(tutorialContext)){Cancel();return;}
            position=next;var result=gesture.Move(position,Time.unscaledTime);ui.UpdateUnitHoldProgress(gesture,position);
            if(gesture.Dragging||result==GestureResult.Hold)ui.CancelPendingBriefTap();
            if(result==GestureResult.Hold&&tutorialContext==null)ui.InspectOffer(slot,token);
        }
        public void OnPointerUp(PointerEventData e)
        {
            if(pointer!=e.pointerId)return;
            Advance(e.position);if(pointer!=e.pointerId)return;var result=gesture.End();var drop=briefSnap.Resolve(ui,e.position);briefSnap.Cancel();
            var origin=ui.HeldCenterAtRelease(e.position);
            pointer=null;ui.HideUnitHoldProgress(gesture);ui.EndDragPreview();
            if(result==GestureResult.Tap)ui.TapBriefOffer(slot,token);
            else if(result==GestureResult.Drag)ui.ReleasePreparationDrag(()=>ui.DropOffer(slot,token,drop),origin);
        }
        public void OnEndDrag(PointerEventData e){if(pointer==e.pointerId)Cancel();}
        void Cancel()
        {
            bool pending=gesture.Active||pointer!=null;gesture.Cancel();briefSnap.Cancel();pointer=null;
            if(ui!=null){ui.HideUnitHoldProgress(gesture);if(pending){ui.CancelPendingBriefTap();ui.EndDragPreview();}}
        }
        void OnDisable(){Cancel();}
        void OnApplicationFocus(bool focused){if(!focused)Cancel();}
        void OnApplicationPause(bool paused){if(paused)Cancel();}
    }

    public sealed class UnitCardGesture : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IDragHandler, IEndDragHandler
    {
        LocalGameUI ui;OwnedUnit unit;bool enemy;Vector2 position;int? pointer;TutorialInputStamp? tutorialContext;readonly PointerGesture gesture=new PointerGesture();
        readonly BriefDragSnap briefSnap=new BriefDragSnap();
        public void Configure(LocalGameUI owner,OwnedUnit owned,bool rival){ui=owner;unit=owned;enemy=rival;}
        public void OnPointerDown(PointerEventData e)
        {
            if(pointer!=null||ui==null||!ui.UnitHoldAllowed||e.button!=PointerEventData.InputButton.Left)return;
            if(!ui.TutorialAllowsUnit(unit,enemy,false)&&!ui.TutorialAllowsUnit(unit,enemy,true))return;
            tutorialContext=ui.TutorialInputContext;
            ui.CancelPendingBriefTap();
            briefSnap.Begin(ui,e.position,!enemy&&(unit.Location==UnitLocation.Brief||unit.Location==UnitLocation.Bench&&ui.BankExpanded));
            pointer=e.pointerId;position=e.position;gesture.Begin(position,Time.unscaledTime);ui.TrackPreparationPress(gesture);ui.UpdateUnitHoldProgress(gesture,position);
        }
        public void OnDrag(PointerEventData e)
        {if(pointer!=e.pointerId)return;Advance(e.position);if(gesture.Dragging&&!enemy)ui.ShowPlacementDrag(unit,briefSnap.Resolve(ui,e.position),e.position,ui.CanPreviewOwnedPlacement(unit));}
        void Update(){if(gesture.Active)Advance(position);}
        void Advance(Vector2 next)
        {
            if(ui==null||!ui.InBattleInteractionViewport(next)||!ui.UnitHoldAllowed||!ui.TutorialContextValid(tutorialContext)){Cancel();return;}
            position=next;var result=gesture.Move(position,Time.unscaledTime);ui.UpdateUnitHoldProgress(gesture,position);
            if(result==GestureResult.Hold&&tutorialContext==null)ui.ShowInspection(unit,enemy);
        }
        public void OnPointerUp(PointerEventData e)
        {
            if(pointer!=e.pointerId)return;
            Advance(e.position);if(pointer!=e.pointerId)return;var result=gesture.End();bool returned=briefSnap.ReturnedToBrief(ui,e.position);
            var drop=briefSnap.Resolve(ui,e.position);var origin=ui.HeldCenterAtRelease(e.position);briefSnap.Cancel();pointer=null;ui.HideUnitHoldProgress(gesture);ui.EndDragPreview();
            if(result==GestureResult.Tap){if(!ui.TryOpenBankUnit(unit,enemy))ui.TapUnitCard(unit,enemy);}
            else if(result==GestureResult.Drag&&!enemy&&!returned)ui.ReleasePreparationDrag(()=>ui.DropWithGuidedTutorialGesture(unit,drop,result),origin);
        }
        public void OnEndDrag(PointerEventData e){if(pointer==e.pointerId)Cancel();}
        void Cancel()
        {
            bool pending=gesture.Active||pointer!=null;gesture.Cancel();briefSnap.Cancel();pointer=null;
            if(ui!=null){ui.HideUnitHoldProgress(gesture);if(pending)ui.EndDragPreview();}
        }
        void OnDisable(){Cancel();}
        void OnApplicationFocus(bool focused){if(!focused)Cancel();}
        void OnApplicationPause(bool paused){if(paused)Cancel();}
    }
}
