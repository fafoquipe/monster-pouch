using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Prepared in staging. Root runs these in the native Game view after integrating the hook.
[Explicit("Chief only: visual fixture with a disposable local account. No deployed service or Android proof.")]
public sealed class BattleEntryRoundAnnouncementPlayTests
{
    EronyaMapTestAccount account;
    LocalGameUI ui;
    InteractionCaptureGameView view;
    float oldTimeScale;
    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    object Call(string name,params object[] args)=>typeof(LocalGameUI).GetMethod(name,Private).Invoke(ui,args);
    T Field<T>(string name)=>(T)typeof(LocalGameUI).GetField(name,Private).GetValue(ui);
    RoundAnnouncement Banner=>ui.GetComponentsInChildren<RoundAnnouncement>(true).SingleOrDefault();
    string ArenaId()=>Object.FindFirstObjectByType<NationArenaScenery>().Artwork.NationId;

    [UnitySetUp] public IEnumerator Load()
    {
        oldTimeScale=Time.timeScale;Time.timeScale=1;
        account=new EronyaMapTestAccount(wins:50);
        string guestDirectory=(string)typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        var guestStore=new MonsterPouch.Gameplay.Profiles.LocalGuestProfileStore(guestDirectory);
        string guestId=guestStore.Reload().ProfileId;
        for(int day=1;day<=7;day++)Assert.AreEqual(MonsterPouch.Gameplay.Profiles.GuestFirstWeekStatus.Claimed,
            guestStore.ClaimFirstWeek(guestId,day,DateTime.UtcNow.Date.AddDays(day-8)).Status);
        Assert.IsTrue(guestStore.Reload().OwnsFirstWeekPlayground);
        CardTableTheme.Select(TableStyle.Default);
        view=new InteractionCaptureGameView();yield return view.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.OpenDecks();yield return null;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        MatchEntryLoadingScreen.Current?.Dismiss();
        if(ui!=null)
        {
            ui.CloseModal();ui.Match.Menu();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);
        }
        yield return null;account?.Dispose();Time.timeScale=oldTimeScale;
        view.RestoreSelection();yield return view.WaitForRestoration();
    }
    IEnumerator Resize(int width,int height)
    {
#if UNITY_EDITOR
        var preview=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        preview.GetMethod("Resize",BindingFlags.Public|BindingFlags.Static).Invoke(null,new object[]{width+"x"+height});
#else
        Screen.SetResolution(width,height,FullScreenMode.Windowed);
#endif
        float until=Time.realtimeSinceStartup+10;
        while((Screen.width!=width||Screen.height!=height)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));
        yield return null;yield return null;Canvas.ForceUpdateCanvases();
    }
    IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();view.RepaintForCapture();yield return null;
        string directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrEmpty(directory))directory=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","battle-entry-round");
        Directory.CreateDirectory(directory);string path=Path.Combine(directory,name+".png");ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<45;i++){view.RepaintForCapture();yield return null;if(i>1&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path)&&new FileInfo(path).Length>64,path);TestContext.WriteLine(path);
    }
    static Rect Bounds(RectTransform rect)
    {
        var points=new Vector3[4];rect.GetWorldCorners(points);
        return Rect.MinMaxRect(points.Min(p=>p.x),points.Min(p=>p.y),points.Max(p=>p.x),points.Max(p=>p.y));
    }
    static void InsideSafe(RectTransform rect)
    {
        var actual=Bounds(rect);var safe=Screen.safeArea;
        Assert.That(actual.xMin,Is.GreaterThanOrEqualTo(safe.xMin-.1f));Assert.That(actual.xMax,Is.LessThanOrEqualTo(safe.xMax+.1f));
        Assert.That(actual.yMin,Is.GreaterThanOrEqualTo(safe.yMin-.1f));Assert.That(actual.yMax,Is.LessThanOrEqualTo(safe.yMax+.1f));
    }
    static void Tap(Button target)
    {
        Vector2 point=Bounds(target.GetComponent<RectTransform>()).center;
        var data=new PointerEventData(EventSystem.current){position=point,button=PointerEventData.InputButton.Left};
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);Assert.IsNotEmpty(hits);
        var handler=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);Assert.AreSame(target.gameObject,handler);
        ExecuteEvents.Execute(handler,data,ExecuteEvents.pointerDownHandler);ExecuteEvents.Execute(handler,data,ExecuteEvents.pointerUpHandler);ExecuteEvents.Execute(handler,data,ExecuteEvents.pointerClickHandler);
    }

    [UnityTest] public IEnumerator ArtworkCancelAndStatusFit320_540_AndLandscapeWithNavigationDisabled()
    {
        foreach(var size in new[]{new Vector2Int(320,568),new Vector2Int(540,960),new Vector2Int(960,540)})
        {
            yield return Resize(size.x,size.y);bool nav=EventSystem.current.sendNavigationEvents;int cancelled=0;
            var screen=MatchEntryLoadingScreen.Show("Esperando rival…",()=>cancelled++,true);
            yield return null;Canvas.ForceUpdateCanvases();
            Assert.IsFalse(EventSystem.current.sendNavigationEvents);
            var button=screen.GetComponentsInChildren<Button>().Single();InsideSafe(button.GetComponent<RectTransform>());
            Assert.GreaterOrEqual(Bounds(button.GetComponent<RectTransform>()).height,44);
            foreach(var label in screen.GetComponentsInChildren<Text>())InsideSafe(label.rectTransform);
            Assert.AreSame(Resources.Load<Sprite>(LoadingArtworkScreen.ResourcePath),screen.GetComponentsInChildren<Image>().Single(i=>i.name=="Match loading artwork").sprite);
            yield return Capture("battle-wait-"+size.x+"x"+size.y);
            Tap(button);screen.RequestCancellation();Assert.AreEqual(1,cancelled);Assert.IsFalse(button.interactable);
            Assert.IsTrue(screen.StatusText.Contains(GameText.Spanish?"cancelación":"cancellation"));
            screen.Dismiss();Assert.AreEqual(nav,EventSystem.current.sendNavigationEvents);yield return null;
        }
    }
    [UnityTest] public IEnumerator AuthorityHandoffReusesCanvasAndFadeIsIdempotentUnscaledAndRecoverable()
    {
        bool nav=EventSystem.current.sendNavigationEvents;
        var screen=MatchEntryLoadingScreen.Show("Waiting",()=>{},true);
        Assert.AreSame(screen,MatchEntryLoadingScreen.Show("Preparing"));Assert.IsFalse(screen.CanCancel);
        Assert.AreEqual(1,screen.GetComponents<CanvasGroup>().Length);
        int presented=0;screen.PreparedViewPresented+=()=>presented++;
        Time.timeScale=0;screen.BeginFadeToPreparedMatch();screen.BeginFadeToPreparedMatch();
        Assert.IsFalse(MatchEntryLoadingScreen.IsBlocking);Assert.IsFalse(screen.GetComponent<CanvasGroup>().blocksRaycasts);
        Assert.AreEqual(nav,EventSystem.current.sendNavigationEvents,"Real preparation is usable as soon as fade begins.");
        // Drive an intermediate visual frame deterministically; a long editor frame can
        // legitimately skip the whole 0.2s fade, so a wall-clock sleep cannot sample it.
        typeof(MatchEntryLoadingScreen).GetField("readyFrame",Private).SetValue(screen,Time.frameCount-1);
        typeof(MatchEntryLoadingScreen).GetField("fadeAt",Private).SetValue(screen,Time.realtimeSinceStartupAsDouble-.08);
        typeof(MatchEntryLoadingScreen).GetMethod("LateUpdate",Private).Invoke(screen,null);
        Assert.IsTrue(screen.IsFading);Assert.Less(screen.GetComponent<CanvasGroup>().alpha,1);Assert.AreEqual(0,presented);
        Assert.AreSame(screen,MatchEntryLoadingScreen.Show("Revalidating"));
        Assert.IsFalse(screen.IsFading);Assert.AreEqual(1,screen.GetComponent<CanvasGroup>().alpha);
        screen.BeginFadeToPreparedMatch();screen.BeginFadeToPreparedMatch();
        float until=Time.realtimeSinceStartup+2;
        while(MatchEntryLoadingScreen.Current==screen&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsNull(MatchEntryLoadingScreen.Current);Assert.AreEqual(nav,EventSystem.current.sendNavigationEvents);Assert.AreEqual(1,presented);
        Assert.AreEqual(0,Time.timeScale,"Presentation must not change the gameplay clock.");Time.timeScale=1;
    }
    [UnityTest] public IEnumerator OfflineArtworkPrecedesAvailabilityAndFadesOnlyAfterTheRealBoardIsPrepared()
    {
        var flow=(IEnumerator)Call("EnterOfflineMatchWithLoading");
        try
        {
            Assert.IsTrue(flow.MoveNext());Assert.IsNull(flow.Current);
            Assert.IsTrue(MatchEntryLoadingScreen.IsBlocking);Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
        }
        finally{(flow as IDisposable)?.Dispose();}
        Assert.IsFalse(MatchEntryLoadingScreen.IsBlocking);Assert.IsFalse(Field<bool>("enteringOfflineMatch"));yield return null;
        var previousGuard=ServiceEntryGuard.Current;Coroutine owned=null;IEnumerator activeFlow=null;bool sawFade=false;
        try
        {
            // Explicit Editor fixture: retain the real offline path, bypass service/network availability only.
            typeof(ServiceEntryGuard).GetProperty("Current").SetValue(null,null);
            activeFlow=(IEnumerator)Call("EnterOfflineMatchWithLoading");owned=ui.StartCoroutine(activeFlow);
            Assert.IsTrue(MatchEntryLoadingScreen.IsBlocking);
            float until=Time.realtimeSinceStartup+5;
            while(MatchEntryLoadingScreen.Current!=null&&Time.realtimeSinceStartup<until)
            {
                if(MatchEntryLoadingScreen.Current.IsFading)
                {sawFade=true;Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);Assert.IsNotNull(ui.Match.Player);}
                yield return null;
            }
            Assert.IsNull(MatchEntryLoadingScreen.Current);Assert.IsTrue(sawFade);Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
        }
        finally
        {
            if(owned!=null)ui.StopCoroutine(owned);(activeFlow as IDisposable)?.Dispose();
            typeof(ServiceEntryGuard).GetProperty("Current").SetValue(null,previousGuard);
        }
    }
    [UnityTest] public IEnumerator ErrorCleanupRestoresNavigationAcrossAnEventSystemReplacement()
    {
        var previous=EventSystem.current;bool navigation=previous.sendNavigationEvents;
        var screen=MatchEntryLoadingScreen.Show("Checking");previous.gameObject.SetActive(false);
        var replacement=new GameObject("Entry replacement events",typeof(EventSystem));var next=replacement.GetComponent<EventSystem>();
        next.sendNavigationEvents=true;EventSystem.current=next;
        try
        {
            yield return null;Assert.IsFalse(next.sendNavigationEvents);Assert.AreEqual(navigation,previous.sendNavigationEvents);
            screen.Dismiss();Assert.IsTrue(next.sendNavigationEvents);Assert.IsNull(MatchEntryLoadingScreen.Current);
        }
        finally
        {
            if(screen!=null)screen.Dismiss();Object.Destroy(replacement);previous.gameObject.SetActive(true);EventSystem.current=previous;
        }
        yield return null;
    }
    [UnityTest] public IEnumerator OnlineArtworkPrecedesFactoryAwaitAndCancelFailureReturnsToUsableUI()
    {
        var online=Field<OnlineRoom>("online");var pending=new TaskCompletionSource<OnlineCanonicalDuelSession>();
        bool factorySawArtwork=false;bool nav=EventSystem.current.sendNavigationEvents;
        online.CanonicalSessionFactory=cancel=>{factorySawArtwork=MatchEntryLoadingScreen.IsBlocking;return pending.Task;};
        ui.OpenAutomaticDuel();Assert.IsTrue(factorySawArtwork);var screen=MatchEntryLoadingScreen.Current;Assert.NotNull(screen);
        Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);Assert.IsTrue(screen.CanCancel);
        yield return null;Canvas.ForceUpdateCanvases();
        Tap(screen.GetComponentsInChildren<Button>().Single());
        Assert.AreEqual(AutomaticDuelState.Cancelling,online.DuelState);Assert.IsTrue(MatchEntryLoadingScreen.IsBlocking);
        pending.SetException(new InvalidOperationException("fixture unavailable"));
        float until=Time.realtimeSinceStartup+3;while(online.CanonicalDuelPending&&Time.realtimeSinceStartup<until)yield return null;
        Assert.AreEqual(AutomaticDuelState.Failed,online.DuelState);Assert.IsFalse(MatchEntryLoadingScreen.IsBlocking);
        Assert.AreEqual(nav,EventSystem.current.sendNavigationEvents);Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name==(GameText.Spanish?"REINTENTAR":"RETRY")));
        Call("CancelDuelSearch");yield return null;Assert.IsFalse(MatchEntryLoadingScreen.IsBlocking);
    }
    void StartDisposableMatch(string rivalMap="royal")
    {
        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"atori"},261210,localMap:"classic",rivalMap:rivalMap));
        Time.timeScale=0;ui.RenderPage();
    }
    void RequestNextRound()
    {
        typeof(MatchController).GetProperty("Phase").SetValue(ui.Match,MatchPhase.RoundResult);
        ui.Match.NextRound();
    }
    IEnumerator FinishIris()
    {
        float until=Time.realtimeSinceStartup+6;
        while(ui.MapTransitionActive&&Time.realtimeSinceStartup<until)
        {
            Assert.IsTrue(Banner==null||!Banner.Visible,"No round announcement during close/hold/open.");
            ui.RenderPage();yield return null;
        }
        Assert.IsFalse(ui.MapTransitionActive);yield return null;
    }
    static void AssertIllustration(Image image,string name,int maximum)
    {
        Assert.NotNull(image);Assert.IsTrue(image.enabled);Assert.IsFalse(image.raycastTarget);
        Assert.IsTrue(image.preserveAspect);Assert.NotNull(image.sprite);
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/Lobby/"+name),image.sprite);
        var texture=image.sprite.texture;
        Assert.AreEqual(FilterMode.Bilinear,texture.filterMode,name);
        Assert.LessOrEqual(Mathf.Max(texture.width,texture.height),maximum,name);
    }
    void AssertReadableBoard(int round)
    {
        Canvas.ForceUpdateCanvases();
        var board=Banner.GetComponentInChildren<Image>();
        AssertIllustration(board,"RoundBoard",1024);InsideSafe(board.rectTransform);
        var title=board.GetComponentInChildren<Text>();
        Assert.AreEqual("ROUND "+round,title.text);Assert.IsFalse(title.raycastTarget);
        Assert.AreSame(Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular"),title.font);
        Assert.AreEqual(1,title.cachedTextGenerator.lineCount);Assert.Greater(title.cachedTextGenerator.vertexCount,0);
        Assert.GreaterOrEqual(title.cachedTextGenerator.characterCountVisible,title.text.Length);
        var bounds=Bounds(board.rectTransform);var label=Bounds(title.rectTransform);
        Assert.AreEqual(3f,bounds.width/bounds.height,.035f);
        Assert.AreEqual(bounds.center.x,label.center.x,1f);
        Assert.AreEqual(bounds.yMin+.45f*bounds.height,label.center.y,1f);
        foreach(string name in new[]{"enemyRoundHud","roundClockRect","roundLabelRect","battlePauseRect"})
        {
            var hud=Field<RectTransform>(name);
            if(hud!=null&&hud.gameObject.activeInHierarchy)Assert.IsFalse(bounds.Overlaps(Bounds(hud)),name);
        }
    }
    [UnityTest] public IEnumerator RoundCardsSwapOnlyTheWinningFlagAtStampContact()
    {
        yield return Resize(540,960);StartDisposableMatch();
        var m=ui.Match;
        // Seek the result view with a disposable score. No simulation, receipt or reward.
        typeof(MatchController).GetProperty("Phase").SetValue(m,MatchPhase.RoundResult);
        typeof(MatchController).GetProperty("LastRoundWinner").SetValue(m,m.LocalSide);
        typeof(MatchController).GetProperty("PlayerWins").SetValue(m,1);
        var elapsed=typeof(MatchController).GetProperty("RoundResultElapsed");
        float duration=m.Config.RoundUI.StampDuration;
        elapsed.SetValue(m,m.RoundStampStartTime+duration*(LocalGameUI.RoundStampContactProgress-.01f));
        ui.RenderPage();
        var flags=ui.CanvasRoot.GetComponentsInChildren<RoundFlagIcon>();
        Assert.AreEqual(2*m.WinsToWin,flags.Length);
        foreach(var flag in flags){Assert.IsFalse(flag.Won);AssertIllustration(flag,"RoundFlagPending",512);}
        var stamp=Field<RoundFlagIcon>("roundStampFlag");Assert.NotNull(stamp);
        var slot=stamp.rectTransform.sizeDelta;
        elapsed.SetValue(m,m.RoundStampStartTime+duration*(LocalGameUI.RoundStampContactProgress+.01f));
        Call("UpdateRoundTransition");
        Assert.AreSame(stamp,flags.Single(f=>f.Won));Assert.AreEqual(slot,stamp.rectTransform.sizeDelta);
        foreach(var flag in flags)AssertIllustration(flag,flag==stamp?"RoundFlagWon":"RoundFlagPending",512);
        elapsed.SetValue(m,m.RoundStampStartTime+duration);ui.RenderPage();
        AssertIllustration(ui.CanvasRoot.GetComponentsInChildren<RoundFlagIcon>().Single(f=>f.Won),"RoundFlagWon",512);
        // MatchController advances on unscaled time. Freeze only this disposable capture.
        m.enabled=false;
        try{yield return Capture("round-flags-after-stamp");}
        finally{m.enabled=true;}
    }
    [UnityTest] public IEnumerator CasualPeerKeepsOriginalIntroductionAndPreparationClock()
    {
        var m=ui.Match;
        Assert.IsTrue(m.StartOnlineMatch(MonsterPouch.Gameplay.Board.BoardSide.Blue,"bugaloo",new[]{"atori"},
            "popow",new[]{"atori"},261216,"classic","royal"));
        Time.timeScale=0;ui.RenderPage();
        typeof(MatchController).GetProperty("Phase").SetValue(m,MatchPhase.RoundResult);
        Assert.IsTrue(m.NextOnlineRound(m.Round));yield return FinishIris();
        Assert.IsTrue(Banner.Visible);Assert.AreEqual(1.12f,Banner.PresentationDuration,.001f);
        m.Advance(2);Assert.AreEqual(0,m.OnlinePhaseTicks);Assert.AreEqual(40f,m.Remaining);
        yield return new WaitForSecondsRealtime(Banner.PresentationDuration+.1f);
        Assert.IsFalse(Banner.Visible);Assert.IsFalse(m.RoundIntroductionPending);
    }
    [UnityTest] public IEnumerator Round2And3FinishAnnouncementBeforePreparationTimeAndActionsStart()
    {
        yield return Resize(540,960);StartDisposableMatch();Assert.IsTrue(Banner==null||!Banner.Visible);
        for(int round=2;round<=3;round++)
        {
            RequestNextRound();Assert.IsTrue(ui.MapTransitionActive);yield return FinishIris();
            Assert.AreEqual(round,ui.Match.Round);Assert.AreEqual(round==2?"royal":"classic",ArenaId());
            var banner=Banner;Assert.NotNull(banner);Assert.IsTrue(banner.Visible);Assert.AreEqual("ROUND "+round,banner.Title);
            Assert.AreEqual(1.6f,banner.PresentationDuration,.001f);
            Assert.AreEqual(round-1,banner.PresentationCount);Assert.IsTrue(ui.Match.RoundIntroductionPending);
            Assert.AreEqual(40f,ui.Match.Remaining,"The iris and ROUND consume no preparation time.");
            ui.Match.Advance(2f);ui.Match.Ready();
            Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);Assert.AreEqual(40f,ui.Match.Remaining);
            Assert.IsFalse(ui.Match.SetReady(true),"Ready is unavailable during ROUND.");
            Assert.IsFalse(ui.CanvasRoot.GetComponent<CanvasGroup>().interactable);
            Assert.IsFalse(banner.GetComponentInChildren<CanvasGroup>().blocksRaycasts);Assert.IsEmpty(banner.GetComponentsInChildren<GraphicRaycaster>());
            var ribbon=banner.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Round announcement ribbon");InsideSafe(ribbon);
            yield return new WaitForSecondsRealtime(RoundAnnouncement.EnterSeconds+.08f);
            AssertReadableBoard(round);
            Assert.GreaterOrEqual(banner.GetComponentInChildren<CanvasGroup>().alpha,.95f,"Capture must show the readable hold, not the transparent entry frame.");
            yield return Capture("round-"+round+"-after-map");
            for(int i=0;i<3;i++){ui.RenderPage();yield return null;}Assert.AreEqual(round-1,banner.PresentationCount);
            yield return new WaitForSecondsRealtime(RoundAnnouncement.Duration);Assert.IsFalse(banner.Visible);
            Assert.IsFalse(ui.Match.RoundIntroductionPending);Assert.IsTrue(ui.CanvasRoot.GetComponent<CanvasGroup>().interactable);
            ui.Match.Advance(.25f);Assert.Less(ui.Match.Remaining,40f,"Preparation starts after the banner disappears.");
        }
    }
    [UnityTest] public IEnumerator AuthoritativeRoundInstallContinuationKeepsCurtainOwnerAndNewMap()
    {
        var m=ui.Match;const string id="1234567890abcdef1234567890abcdef";
        using(var replay=new Bo5MatchReplay(m.Config,417,
            new Bo5Loadout{Monster="bugaloo",Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted},
            new Bo5Loadout{Monster="sepora",Whelps=new[]{"tsu"},Access=AbilityAccessSnapshot.Unrestricted},
            id,EronyaMechanics.Version,EronyaAbilityParameters.Signature,new string('a',64),"mp-test-v2","fixture-epoch"))
        {
            var input=new Bo5RoundInput{InputId="round-1",Round=1,PreparationTicks=0};
            Assert.IsTrue(m.InstallAuthorityPreparation(replay.CreatePreparationView(input),0,0,417,
                MonsterPouch.Gameplay.Board.BoardSide.Blue,id,"classic","royal"));
            Time.timeScale=0;ui.RenderPage();Assert.IsTrue(m.StartAuthorityCombat(1));
            for(int i=0;i<1000&&m.Phase==MatchPhase.Combat;i++)m.Advance(.1f);
            Assert.AreEqual(MatchPhase.RoundResult,m.Phase);
            for(int i=0;i<2000&&!m.AuthorityPresentationComplete;i++)m.Advance(.1f);
            Assert.IsTrue(m.AuthorityPresentationComplete);
            var receipt=replay.RunRound(input);var next=replay.CreatePreparationView(new Bo5RoundInput{InputId="round-2",Round=2,PreviousResultTicks=receipt.ResultTicks,PreparationTicks=0});
            int generation=Field<int>("roundMapTransitionGeneration");
            async Task RecoverAsLiveSession()
            {
                Assert.IsTrue(await m.TransitionAuthorityPreparationAsync(next,receipt.BlueWins,receipt.RedWins,417,
                    MonsterPouch.Gameplay.Board.BoardSide.Blue,id,"classic","royal"));
                m.EnsureRoundIntroduction();
            }
            var recovery=RecoverAsLiveSession();Assert.IsFalse(recovery.IsCompleted);
            yield return FinishIris();Assert.IsTrue(recovery.IsCompleted);Assert.IsFalse(recovery.IsFaulted);
            Assert.AreEqual(generation+1,Field<int>("roundMapTransitionGeneration"),"The continuation cannot replace the active curtain owner.");
            Assert.AreEqual("royal",ArenaId());Assert.AreEqual(2,m.Round);Assert.IsTrue(Banner.Visible);Assert.AreEqual("ROUND 2",Banner.Title);
            Assert.AreEqual(1,Banner.PresentationCount);Assert.IsTrue(m.RoundIntroductionPending);Assert.AreEqual(40f,m.Remaining);
            Assert.AreEqual(1.6f,Banner.PresentationDuration,.001f);
            Assert.AreEqual(0,m.OnlinePhaseTicks);
            yield return new WaitForSecondsRealtime(RoundAnnouncement.Duration+.1f);
            Assert.IsFalse(Banner.Visible);Assert.IsFalse(m.RoundIntroductionPending);
            Assert.AreEqual(0,m.OnlinePhaseTicks);Assert.AreEqual(40f,m.Remaining);
            // A delayed request arriving after the server opens must not hide playable time.
            m.SetAuthorityAvailability(false,true,25);m.EnsureRoundIntroduction();
            yield return null;yield return null;
            Assert.IsFalse(Banner.Visible);Assert.IsFalse(m.RoundIntroductionPending);
            Assert.AreEqual(1,Banner.PresentationCount);Assert.IsTrue(ui.CanvasRoot.GetComponent<CanvasGroup>().interactable);
        }
    }
    [UnityTest] public IEnumerator ColdPendingIntroductionWaitsForLoadingFadeAndRunsBeforePreparation()
    {
        StartDisposableMatch("classic");typeof(MatchController).GetProperty("Round").SetValue(ui.Match,2);
        var loading=MatchEntryLoadingScreen.Show("Recuperando partida");
        ui.Match.EnsureRoundIntroduction();Assert.IsTrue(ui.Match.RoundIntroductionPending);
        for(int i=0;i<3;i++)yield return null;
        Assert.IsTrue(Banner==null||!Banner.Visible);ui.Match.Advance(2f);Assert.AreEqual(40f,ui.Match.Remaining);
        loading.BeginFadeToPreparedMatch();float until=Time.realtimeSinceStartup+5;
        while((Banner==null||!Banner.Visible)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsNull(MatchEntryLoadingScreen.Current);Assert.IsTrue(Banner.Visible);Assert.AreEqual("ROUND 2",Banner.Title);
        ui.Match.EnsureRoundIntroduction();Assert.AreEqual(1,Banner.PresentationCount);Assert.AreEqual(40f,ui.Match.Remaining);
        Assert.IsFalse(ui.CanvasRoot.GetComponent<CanvasGroup>().interactable);
        yield return new WaitForSecondsRealtime(RoundAnnouncement.Duration+.1f);
        Assert.IsFalse(Banner.Visible);Assert.IsFalse(ui.Match.RoundIntroductionPending);Assert.IsTrue(ui.CanvasRoot.GetComponent<CanvasGroup>().interactable);
        ui.Match.Advance(.25f);Assert.Less(ui.Match.Remaining,40f);
    }
    [UnityTest] public IEnumerator SameMapRoundsStillAnnounceAndMenuOrSkippedRoundCancelsTheBanner()
    {
        StartDisposableMatch("classic");RequestNextRound();yield return FinishIris();
        Assert.AreEqual("classic",ArenaId());Assert.AreEqual("ROUND 2",Banner.Title);Assert.IsTrue(Banner.Visible);
        ui.Match.Menu();Assert.IsFalse(Banner.Visible);Assert.IsFalse(ui.MapTransitionActive);
        StartDisposableMatch();RequestNextRound();ui.Match.Menu();yield return new WaitForSecondsRealtime(MapIrisTransition.Duration+.2f);
        Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);Assert.IsFalse(Banner.Visible);
        StartDisposableMatch();RequestNextRound();
        float until=Time.realtimeSinceStartup+4;while(ui.Match.Round<2&&Time.realtimeSinceStartup<until)yield return null;
        typeof(MatchController).GetProperty("Round").SetValue(ui.Match,3);yield return FinishIris();Assert.IsFalse(Banner.Visible);
    }
    [UnityTest] public IEnumerator LateCombatRecoverySkipsAnnouncementAndDestructionClearsPendingPresentation()
    {
        StartDisposableMatch();RequestNextRound();
        float until=Time.realtimeSinceStartup+4;while(ui.Match.Round<2&&Time.realtimeSinceStartup<until)yield return null;
        typeof(MatchController).GetMethod("BeginCombat",Private).Invoke(ui.Match,null);
        Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase);Assert.NotNull(ui.Match.Simulation);
        yield return FinishIris();Assert.IsTrue(Banner==null||!Banner.Visible);
        ui.Match.Menu();StartDisposableMatch();RequestNextRound();
        Object.Destroy(ui.gameObject);yield return null;Assert.IsFalse(Object.FindObjectsByType<RoundAnnouncement>(FindObjectsSortMode.None).Any(b=>b.Visible));
        Assert.IsFalse(MatchEntryLoadingScreen.IsBlocking);
    }
    [UnityTest] public IEnumerator RoundRibbonFitsCompactAndLandscapeAfterTheIris()
    {
        foreach(var size in new[]{new Vector2Int(320,568),new Vector2Int(960,540)})
        {
            yield return Resize(size.x,size.y);StartDisposableMatch();RequestNextRound();yield return FinishIris();
            Assert.IsTrue(Banner.Visible);InsideSafe(Banner.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Round announcement ribbon"));
            yield return new WaitForSecondsRealtime(RoundAnnouncement.EnterSeconds+.08f);
            Assert.GreaterOrEqual(Banner.GetComponentInChildren<CanvasGroup>().alpha,.95f);
            AssertReadableBoard(2);
            yield return Capture("round-2-"+size.x+"x"+size.y);ui.Match.Menu();Time.timeScale=1;
        }
    }
}
