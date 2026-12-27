using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Real scene, real button wiring and full offline Bo5. Every account store is temporary.
public sealed class ChallengePracticePlayTests
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly string[] DirectoryNames = { "GuestProfileDirectoryOverride", "ProgressionDirectoryOverride", "DeckDirectoryOverride" };
    readonly string[] keys = { "monster-pouch.language", "monster-pouch.player-name", CardTableTheme.PreferenceKey,
        CardTableTheme.LobbyPreferenceKey, "monster-pouch.progress.v1", "monster-pouch.decks.v1", "monster-pouch.monster", "monster-pouch.whelps" };
    PropertyInfo[] directories; string[] oldDirectories, oldPreferences; bool[] hadPreferences;
    string root, identity, guestBefore, progressBefore, profileBefore;
    bool spanish, hadMusic, hadEffects, savedPreferences, savedDirectories;
    float music, effects;
    LocalGameUI ui; InteractionCaptureGameView view;
    IPouchRewardedAdProvider originalAdProvider;
    string Guest => Path.Combine(root, "Guest");
    string Progress => Path.Combine(root, "Progress");
    string GuestPrimary => Path.Combine(Guest, "guest-profile.json");
    string ProgressPrimary => Path.Combine(Progress, "progress.json");

    [UnitySetUp] public IEnumerator Setup()
    {
        originalAdProvider=PouchRewardedAdService.Provider;
        root = Path.Combine(Path.GetTempPath(), "MonsterPouchChallengePracticeQA", Guid.NewGuid().ToString("N"));
        directories = DirectoryNames.Select(n => typeof(LocalGameUI).GetProperty(n, BindingFlags.Static | BindingFlags.NonPublic)).ToArray();
        Assert.IsTrue(directories.All(p => p != null), "Isolation must exist before scene load.");
        oldDirectories = directories.Select(p => (string)p.GetValue(null)).ToArray(); savedDirectories = true;
        directories[0].SetValue(null, Guest); directories[1].SetValue(null, Progress);
        directories[2].SetValue(null, Path.Combine(root, "Decks"));
        oldPreferences = keys.Select(PlayerPrefs.GetString).ToArray(); hadPreferences = keys.Select(PlayerPrefs.HasKey).ToArray();
        spanish = GameText.Spanish;
        hadMusic = PlayerPrefs.HasKey("monster-pouch.music-volume"); music = PlayerPrefs.GetFloat("monster-pouch.music-volume");
        hadEffects = PlayerPrefs.HasKey("monster-pouch.volume"); effects = PlayerPrefs.GetFloat("monster-pouch.volume");
        savedPreferences = true;
        foreach (var key in keys) PlayerPrefs.DeleteKey(key);
        GameText.SetLanguage(true);
        identity = new LocalGuestProfileStore(Guest).OpenOrCreate(true).ProfileId;
        new LocalProgressStore(Progress).LoadOrImport("");
        var config = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try { new LocalDeckStore(Path.Combine(root, "Decks")).LoadOrImport(null, config, "popow", StarterRoster.Whelps); }
        finally { Object.Destroy(config); }
        view = new InteractionCaptureGameView(); yield return view.Open(1080, 2400);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity"); yield return null; yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>(); Assert.IsNotNull(ui); ui.Match.enabled = false;
        float deadline = Time.realtimeSinceStartup + 15;
        while (LoadingArtworkScreen.IsBlocking && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        ui.Match.Menu(); ui.CloseModal();
        Field("menuPage").SetValue(ui, "challenges"); Call("UpdateLayout"); ui.RenderPage(); yield return null;
        guestBefore = File.ReadAllText(GuestPrimary); progressBefore = File.ReadAllText(ProgressPrimary);
        profileBefore = JsonUtility.ToJson(new LocalGuestProfileStore(Guest).Reload());
        AssertNoRewards();
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            if (ui != null) { ui.gameObject.SetActive(false); Object.Destroy(ui.gameObject); ui = null; }
            yield return null;
        }
        finally
        {
            PouchRewardedAdService.Register(originalAdProvider);
            view?.RestoreSelection();
            if (savedDirectories) for (int i = 0; i < directories.Length; i++) directories[i].SetValue(null, oldDirectories[i]);
            if (savedPreferences)
            {
                if (identity != null)
                {
                    PlayerPrefs.DeleteKey(LobbyAvatarSelection.PreferenceKey(identity));
                    PlayerPrefs.DeleteKey("monster-pouch.lobby.mode." + identity);
                }
                GameText.SetLanguage(spanish);
                for (int i = 0; i < keys.Length; i++)
                    if (hadPreferences[i]) PlayerPrefs.SetString(keys[i], oldPreferences[i]); else PlayerPrefs.DeleteKey(keys[i]);
                if (hadMusic) PlayerPrefs.SetFloat("monster-pouch.music-volume", music); else PlayerPrefs.DeleteKey("monster-pouch.music-volume");
                if (hadEffects) PlayerPrefs.SetFloat("monster-pouch.volume", effects); else PlayerPrefs.DeleteKey("monster-pouch.volume");
                PlayerPrefs.Save();
            }
        }
        yield return null;
        if (root != null)
        {
            string prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MonsterPouchChallengePracticeQA")) + Path.DirectorySeparatorChar;
            Assert.IsTrue(Path.GetFullPath(root).StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
        if (view != null) yield return view.WaitForRestoration();
    }

    [UnityTest] public IEnumerator ChallengeEntryShowsLoadingBeforePreparationAndRejectsDoublePress()
    {
        yield return WaitForVisibleChallengePage();
        var button=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Play free challenge practice");
        button.onClick.Invoke();
        Assert.IsTrue(MatchEntryLoadingScreen.IsBlocking);
        var screen=MatchEntryLoadingScreen.Current;
        double began=Time.realtimeSinceStartupAsDouble;
        button.onClick.Invoke();
        Assert.AreSame(screen,MatchEntryLoadingScreen.Current);
        Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
        yield return null;yield return new WaitForEndOfFrame();
        Assert.IsTrue(MatchEntryLoadingScreen.IsBlocking);
        Assert.IsNotNull(screen.GetComponentsInChildren<Image>().Single(i=>i.name=="Match loading artwork").sprite);
        Assert.IsEmpty(screen.GetComponentsInChildren<FafoStudioIntro>(true));
        Assert.IsEmpty(screen.GetComponentsInChildren<AudioSource>(true));
        var folder=Path.Combine("Logs","local-validation","first-week-20261127");Directory.CreateDirectory(folder);
        var shot=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(folder,"challenge-loading-1080x2400.png"),shot.EncodeToPNG());}
        finally{Object.Destroy(shot);}
        float deadline=Time.realtimeSinceStartup+20;
        while(MatchEntryLoadingScreen.IsBlocking&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.GreaterOrEqual(Time.realtimeSinceStartupAsDouble-began,(double)MatchEntryLoadingScreen.OfflineMinimumVisibleSeconds);
        Assert.IsFalse(MatchEntryLoadingScreen.IsBlocking);
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
        Assert.IsTrue(ui.ChallengePracticeBattleActive);
        Assert.IsFalse((bool)Field("enteringOfflineMatch").GetValue(ui));
        AssertNoRewards();
    }

    [UnityTest] public IEnumerator ButtonStartsRealDuelAndReturnCredits20And20OnceAndCaptures1080x2400()
    {
        yield return StartFromButton();
        var match = ui.Match;
        for (int win = 1; win <= 3; win++)
        {
            match.Ready();
            for (int tick = 0; tick < 200 && match.Phase == MatchPhase.Combat; tick++)
            {
                foreach (var actor in match.Actors.Values.Concat(match.Simulation.CombatOnlyUnits)
                    .Where(a => a != null && a.IsAlive && a.Side == BoardSide.Red).Distinct().ToArray()) actor.ApplyDamage(actor.CurrentHealth);
                match.Advance(.1f); yield return null;
            }
            Assert.AreEqual(win, match.PlayerWins);
            if (win < 3) { match.Advance(match.RoundTransitionDuration + .1f); yield return null; }
        }
        Assert.AreEqual(MatchPhase.MatchResult, match.Phase);
        Assert.IsTrue(ui.ChallengePracticeBattleActive);
        Call("UpdateProgression"); Call("UpdateProgression");
        Assert.AreEqual(1, Run.Wins); Assert.AreEqual(0, Run.Losses); AssertVictoryReward(true);
        match.Advance(match.RoundTransitionDuration + 1); yield return null; yield return null;
        var actions = ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(r => r.name == "Match actions");
        var buttons = actions.GetComponentsInChildren<Button>();
        Assert.AreEqual(1, buttons.Length, "The integrated final result must expose only Volver.");
        Assert.AreEqual("Match return", buttons[0].name); buttons[0].onClick.Invoke(); yield return null; yield return null;
        Assert.AreEqual(MatchPhase.Menu, match.Phase);
        Assert.AreEqual("challenges", Field("menuPage").GetValue(ui)); Assert.IsFalse(ui.ChallengePracticeBattleActive);
        Call("UpdateProgression"); Assert.AreEqual(1, Run.Wins); Assert.AreEqual(0, Run.Losses); AssertVictoryReward(true);
        ui.RenderPage();
        yield return WaitForVisibleChallengePage();
        Assert.AreEqual(1080, Screen.width); Assert.AreEqual(2400, Screen.height);
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t => t.text.Contains("1 / 12")));
        string output = Path.Combine("Logs", "local-validation", "challenge-practice-20261126"); Directory.CreateDirectory(output);
        var capture = ScreenCapture.CaptureScreenshotAsTexture();
        try { Assert.AreEqual(1080, capture.width); Assert.AreEqual(2400, capture.height);
            File.WriteAllBytes(Path.Combine(output, "desafios-practica-1-victoria-1080x2400.png"), capture.EncodeToPNG()); }
        finally { Object.Destroy(capture); }
        yield return CaptureChallengeRewardPresentation(1080,2400);
        yield return CaptureChallengeRewardPresentation(540,960);
        yield return CaptureChallengeRewardPresentation(1200,1600);
    }

    IEnumerator CaptureChallengeRewardPresentation(int width,int height)
    {
#if UNITY_EDITOR
        var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        type.GetMethod("Resize",BindingFlags.Public|BindingFlags.Static).Invoke(null,new object[]{width+"x"+height});
#else
        Screen.SetResolution(width,height,FullScreenMode.Windowed);
#endif
        for(int frame=0;frame<120&&(Screen.width!=width||Screen.height!=height);frame++)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));
        Call("UpdateLayout");ui.RenderPage();yield return WaitForVisibleChallengePage();
        var scroll=ui.CanvasRoot.GetComponentsInChildren<ScrollRect>().Single(s=>s.name=="Challenge rewards viewport");
        string folder=Path.Combine("Logs","local-validation","challenge-icons-20261126");Directory.CreateDirectory(folder);
        foreach(var section in new[]{"top","bottom"})
        {
            scroll.verticalNormalizedPosition=section=="top"?1:0;Canvas.ForceUpdateCanvases();
            yield return null;yield return new WaitForEndOfFrame();
            var screenshot=ScreenCapture.CaptureScreenshotAsTexture();
            try{File.WriteAllBytes(Path.Combine(folder,"challenge-"+section+"-"+width+"x"+height+".png"),screenshot.EncodeToPNG());}
            finally{Object.Destroy(screenshot);}
        }
    }

    [UnityTest] public IEnumerator AbandoningStartedDuelCountsOneLossAndDoesNotAwardAnything()
    {
        yield return WaitForVisibleChallengePage();
        AssertChallengeLives(0);
        yield return StartFromButton();
        ui.Match.Menu(); yield return null;
        Call("UpdateProgression"); Call("UpdateProgression");
        Assert.AreEqual(0, Run.Wins); Assert.AreEqual(1, Run.Losses);
        Assert.AreEqual("challenges", Field("menuPage").GetValue(ui)); Assert.IsFalse(ui.ChallengePracticeBattleActive);
        AssertNoRewards();
        float deadline=Time.realtimeSinceStartup+30;
        while(((float[])Field("challengeLifeStarted").GetValue(ui))[0]<0&&Time.realtimeSinceStartup<deadline)yield return null;
        float started=((float[])Field("challengeLifeStarted").GetValue(ui))[0];
        Assert.GreaterOrEqual(started,0,"Returning after an actual loss must start one visible death.");
        yield return new WaitForSecondsRealtime(.35f);
        var dying=ChallengeLives()[0];
        Assert.IsFalse(dying.IsFinished);Assert.IsFalse(dying.transform.Find("Empty slot X").gameObject.activeSelf);
        var variant=dying.Variant;
        yield return CaptureChallengeLifeFrame("one-loss-moving");
        ui.RenderPage();yield return null;
        Assert.AreEqual(started,((float[])Field("challengeLifeStarted").GetValue(ui))[0],"A page rebuild must retain the death clock.");
        Assert.AreEqual(variant,ChallengeLives()[0].Variant);
        yield return WaitForVisibleChallengePage();
        deadline=Time.realtimeSinceStartup+4;
        while(!ChallengeLives()[0].IsFinished&&Time.realtimeSinceStartup<deadline)yield return null;
        AssertChallengeLives(1);AssertNoRewards();
        yield return CaptureChallengeLifeFrame("one-loss-red-x");
        yield return CaptureChallengeRewardPresentation(540,960);
        AssertChallengeLives(1);
        yield return CaptureChallengeRewardPresentation(1080,2400);
        AssertChallengeLives(1);
        Assert.AreEqual(started,((float[])Field("challengeLifeStarted").GetValue(ui))[0],"Resizing the screen must not replay the loss.");
    }

    ChallengeWoodenLife[] ChallengeLives()=>ui.CanvasRoot.GetComponentsInChildren<ChallengeWoodenLife>()
        .Where(l=>l.gameObject.activeInHierarchy).OrderBy(l=>l.name).ToArray();
    void AssertChallengeLives(int losses)
    {
        var lives=ChallengeLives();Assert.AreEqual(3,lives.Length);
        for(int i=0;i<3;i++)
        {
            var cross=lives[i].transform.Find("Empty slot X").GetComponent<Text>();
            Assert.AreEqual(i<losses,cross.gameObject.activeSelf);
            Assert.AreEqual(i>=losses,lives[i].transform.Find("Wooden body").GetComponent<Graphic>().enabled);
            Assert.AreEqual(new Color32(255,48,48,255),(Color32)cross.color);
        }
        var labels=ui.CanvasRoot.GetComponentsInChildren<Text>().Select(t=>t.text).ToArray();
        Assert.IsFalse(labels.Any(t=>t.Contains("Abandonar cuenta")||t.Contains("POR VICTORIA")||t.Contains("12 victorias · 3 derrotas")));
    }
    IEnumerator CaptureChallengeLifeFrame(string name)
    {
        yield return new WaitForEndOfFrame();
        string folder=Path.Combine("Logs","local-validation","challenge-wooden-lives-20261126");Directory.CreateDirectory(folder);
        var shot=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(folder,"challenge-"+name+"-"+Screen.width+"x"+Screen.height+".png"),shot.EncodeToPNG());}
        finally{Object.Destroy(shot);}
    }

    IEnumerator StartFromButton()
    {
        yield return WaitForVisibleChallengePage();
        var button = ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b => b.name == "Play free challenge practice");
        Assert.IsTrue(button.interactable); button.onClick.Invoke();
        float deadline = Time.realtimeSinceStartup + 20;
        while ((ui.Match.Phase == MatchPhase.Menu || (bool)Field("enteringOfflineMatch").GetValue(ui)) && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.AreEqual(MatchPhase.Preparation, ui.Match.Phase); Assert.IsTrue(ui.ChallengePracticeBattleActive);
        Assert.IsFalse(ui.Match.IsOnline); Assert.IsFalse(ui.Match.IsTraining);
        var online = ui.GetComponent<OnlineRoom>(); Assert.IsFalse(online.Active); Assert.IsFalse(online.Busy); Assert.IsFalse(online.DuelPending);
        AssertNoRewards();
    }
    IEnumerator WaitForVisibleChallengePage()
    {
        // RenderPage can start a full-screen map iris. Text existing underneath is
        // not evidence of a visible page. Wait for real rendered frames and input.
        float deadline = Time.realtimeSinceStartup + 30;
        int stableFrames = 0;
        var previous = new Vector3[4];
        Button lastButton = null;
        while (stableFrames < 4 && Time.realtimeSinceStartup < deadline)
        {
            yield return new WaitForEndOfFrame();
            Canvas.ForceUpdateCanvases();
            var button = ui.CanvasRoot.GetComponentsInChildren<Button>()
                .LastOrDefault(b => b.name == "Play free challenge practice" && b.gameObject.activeInHierarchy);
            bool clear = !LoadingArtworkScreen.IsBlocking && !MatchEntryLoadingScreen.IsBlocking && !ui.MapTransitionActive &&
                !Object.FindObjectsByType<MapIrisTransition>(FindObjectsSortMode.None).Any(t => t.gameObject.activeInHierarchy);
            bool ready = clear && ui.Match.Phase == MatchPhase.Menu && (string)Field("menuPage").GetValue(ui) == "challenges" &&
                button != null && button.IsActive() && button.IsInteractable() && ButtonIsVisibleAndReceivesRaycast(button);
            if (!ready) { stableFrames = 0; lastButton = null; continue; }
            var corners = new Vector3[4]; button.GetComponent<RectTransform>().GetWorldCorners(corners);
            bool unmoved = lastButton == button && Enumerable.Range(0, 4).All(i => Vector3.Distance(previous[i], corners[i]) < .25f);
            stableFrames = unmoved ? stableFrames + 1 : 1;
            lastButton = button; previous = corners;
        }
        Assert.AreEqual(4, stableFrames, "Challenge page never became stable, uncovered and clickable before capture.");
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking, "Startup overlay must be closed.");
        Assert.IsFalse(MatchEntryLoadingScreen.IsBlocking, "Match loading overlay must be closed.");
        Assert.IsFalse(ui.MapTransitionActive, "Map iris must be fully closed before screenshot.");
        Assert.IsFalse(Object.FindObjectsByType<MapIrisTransition>(FindObjectsSortMode.None).Any(t => t.gameObject.activeInHierarchy), "No active map overlay may remain.");
        Assert.IsNotNull(lastButton); Assert.IsTrue(ButtonIsVisibleAndReceivesRaycast(lastButton));
    }
    bool ButtonIsVisibleAndReceivesRaycast(Button button,bool opaque=true)
    {
        if (EventSystem.current == null) return false;
        float alpha = 1;
        for (Transform ancestor = button.transform; ancestor != null; ancestor = ancestor.parent)
            foreach (var group in ancestor.GetComponents<CanvasGroup>()) alpha *= group.alpha;
        if (alpha < .99f || button.targetGraphic == null || button.targetGraphic.canvasRenderer.cull || opaque && button.targetGraphic.color.a < .99f) return false;
        var rect = button.GetComponent<RectTransform>();
        var canvas = button.GetComponentInParent<Canvas>();
        var camera = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 center = RectTransformUtility.WorldToScreenPoint(camera, rect.TransformPoint(rect.rect.center));
        if (!new Rect(0, 0, Screen.width, Screen.height).Contains(center)) return false;
        var hits = new System.Collections.Generic.List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current) { position = center }, hits);
        return hits.Count > 0 && hits[0].gameObject.GetComponentInParent<Button>() == button;
    }
    void AssertNoRewards()
    {
        var before=JsonUtility.FromJson<LocalGuestProfile>(profileBefore);
        var after=new LocalGuestProfileStore(Guest).Reload();
        after.Challenges=before.Challenges;after.Revision=before.Revision;
        Assert.AreEqual(profileBefore,JsonUtility.ToJson(after),"Only durable challenge history may change; all balances, trophies, pouches and other receipts remain identical.");
        Assert.AreEqual(progressBefore, File.ReadAllText(ProgressPrimary), "XP and completed-match receipts must remain byte-identical.");
        foreach (string name in new[] { "pendingProgressAwards", "pendingPouchVictories", "pendingTrophyResults", "pendingMatchVictoryAwards" })
            Assert.AreEqual(0, ((ICollection)Field(name).GetValue(ui)).Count, "No new reward may enter " + name);
    }
    void AssertVictoryReward(bool practice)
    {
        var before = JsonUtility.FromJson<LocalGuestProfile>(profileBefore);
        var after = new LocalGuestProfileStore(Guest).Reload();
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins) + 20, after.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins) + 20, after.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Saturncoins), after.FreeBalance(PermanentCurrency.Saturncoins));
        var receipts = after.WalletEvents.Where(e => e.SourceId == GuestMatchVictoryReward.ApprovalId).ToArray();
        Assert.AreEqual(1, receipts.Length); Assert.AreEqual(2, receipts[0].Amounts.Length);
        if (practice)
        {
            after.WalletEvents.Remove(receipts[0]); after.Revision=before.Revision;after.Challenges=before.Challenges;
            Assert.AreEqual(profileBefore, JsonUtility.ToJson(after), "Only the universal20/20 receipt can change the profile in practice.");
            Assert.AreEqual(progressBefore, File.ReadAllText(ProgressPrimary), "Practice still gives no XP.");
            foreach (string name in new[] { "pendingProgressAwards", "pendingPouchVictories", "pendingTrophyResults", "pendingMatchVictoryAwards" })
                Assert.AreEqual(0, ((ICollection)Field(name).GetValue(ui)).Count, name);
        }
    }
    [UnityTest] public IEnumerator NormalBotFullVictoryCredits20And20OnceAcrossMenuAndFreshStore()
    {
        ui.Match.StartMatch("popow", 20261126); yield return null;
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
        for (int win = 1; win <= 3; win++)
        {
            ui.Match.Ready();
            for (int tick = 0; tick < 200 && ui.Match.Phase == MatchPhase.Combat; tick++)
            {
                foreach (var actor in ui.Match.Actors.Values.Concat(ui.Match.Simulation.CombatOnlyUnits)
                    .Where(a => a != null && a.IsAlive && a.Side == BoardSide.Red).Distinct().ToArray()) actor.ApplyDamage(actor.CurrentHealth);
                ui.Match.Advance(.1f); yield return null;
            }
            Assert.AreEqual(win, ui.Match.PlayerWins);
            if (win < 3) { ui.Match.Advance(ui.Match.RoundTransitionDuration + .1f); yield return null; }
        }
        Assert.AreEqual(MatchPhase.MatchResult, ui.Match.Phase);
        Call("UpdateProgression"); Call("UpdateProgression"); AssertVictoryReward(false);
        ui.Match.Menu(); yield return null; Call("UpdateProgression"); AssertVictoryReward(false);
    }
    [UnityTest] public IEnumerator PendingVictoryRetriesAfterStorageRecoversWhileMenuStaysIdle()
    {
        var store=(LocalGuestProfileStore)Field("guestProfileStore").GetValue(ui);
        var before=store.Reload();
        Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(new GuestMatchVictoryRequest{
            ProfileId=before.ProfileId,MatchId=Guid.NewGuid().ToString("N"),SourceModeId="bot",PlayerWins=3,OpponentWins=1}).Status);
        Field("matchVictoryJournalRetry").SetValue(ui,true);
        using(var locked=new FileStream(GuestPrimary,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            Call("RetryMatchVictoryRewards");
            Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins),store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
        }
        // No Match.Changed, menu navigation or manual retry after the disk becomes available.
        float deadline=Time.realtimeSinceStartup+15;
        while(store.Reload().FreeBalance(PermanentCurrency.Earthcoins)==before.FreeBalance(PermanentCurrency.Earthcoins)&&Time.realtimeSinceStartup<deadline)
            yield return new WaitForSecondsRealtime(.2f);
        var after=store.Reload();
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins)+20,after.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins)+20,after.FreeBalance(PermanentCurrency.Suncoins));
        Assert.IsFalse((bool)Field("matchVictoryJournalRetry").GetValue(ui));
        Assert.IsFalse((bool)Field("matchVictoryRetryScheduled").GetValue(ui));
        Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
    }

    [UnityTest] public IEnumerator ThreeEarnedAdsRestartAtZeroPreserveClaimsAndThenOfferOnlyTenSaturn()
    {
        var provider=new ChallengeAdFixture();PouchRewardedAdService.Register(provider);
        FailLocalChallenge(1);ui.RenderPage();yield return WaitForVisibleChallengePage();
        var claim=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Claim challenge reward 1");
        Assert.IsTrue(claim.interactable);claim.onClick.Invoke();yield return null;
        var store=new LocalGuestProfileStore(Guest);var balance=store.Reload().FreeBalance(PermanentCurrency.Earthcoins);
        Assert.AreEqual(100,balance-JsonUtility.FromJson<LocalGuestProfile>(profileBefore).FreeBalance(PermanentCurrency.Earthcoins));
        for(int reset=0;reset<3;reset++)
        {
            if(reset>0)FailLocalChallenge(0);
            ui.RenderPage();yield return WaitForVisibleChallengePage();
            yield return new WaitForSecondsRealtime(1.7f);AssertChallengeLives(3);
            var play=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Play free challenge practice");
            Assert.IsTrue(play.IsInteractable(),"Grey button must still offer restart.");
            Assert.AreEqual(new Color32(91,99,105,255),(Color32)play.GetComponent<LobbyControlFace>().Fill);
            var text=play.GetComponentsInChildren<Text>().Single();Assert.AreEqual("BATALLA",text.text);Assert.AreSame(Field("headingFont").GetValue(ui),text.font,"Use the existing thick display font, not synthetic bold.");Assert.AreEqual(TextAnchor.MiddleCenter,text.alignment);
            play.onClick.Invoke();yield return null;
            Assert.AreEqual(3,store.ReadChallenge(identity,DateTime.UtcNow).Progress.Current.Losses,"Opening the offer is not a reset.");
            var ad=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Restart challenge with one ad");
            yield return WaitForButtonSurface(ad);Assert.IsTrue(ad.interactable);ad.onClick.Invoke();yield return null;
            Assert.AreEqual(3,store.ReadChallenge(identity,DateTime.UtcNow).Progress.Current.Losses,"Starting a video grants nothing.");
            provider.Complete(GuestPouchResetAdOutcome.RewardEarned,true);yield return null;yield return null;
            var state=store.ReadChallenge(identity,DateTime.UtcNow);
            Assert.AreEqual(0,state.Progress.Current.Wins);Assert.AreEqual(0,state.Progress.Current.Losses);Assert.AreEqual(reset+1,state.AdRestartsUsed);
            CollectionAssert.Contains(state.Progress.ClaimedWins,1);
            Assert.AreEqual(balance,state.Profile.FreeBalance(PermanentCurrency.Earthcoins));
            Assert.AreEqual(0,state.Profile.FreeBalance(PermanentCurrency.Saturncoins));
            Assert.AreEqual(GuestChallengeStatus.AlreadyApplied,store.ClaimChallenge(identity,state.Window.Id,1,DateTime.UtcNow).Status);
            yield return WaitForVisibleChallengePage();AssertChallengeLives(0);
        }
        FailLocalChallenge(0);ui.RenderPage();yield return WaitForVisibleChallengePage();yield return new WaitForSecondsRealtime(1.7f);
        AssertChallengeLives(3);yield return CaptureChallengeLifeFrame("three-x-battle-grey");
        ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Play free challenge practice").onClick.Invoke();yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name=="Restart challenge with one ad"));
        var paid=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Restart challenge with Saturn");
        Assert.IsTrue(paid.GetComponentsInChildren<Text>().Any(t=>t.text=="10"));
        yield return WaitForButtonSurface(paid);yield return CaptureChallengeLifeFrame("restart-only-ten-saturn");
        paid.onClick.Invoke();yield return null;
        Assert.AreEqual(3,new LocalGuestProfileStore(Guest).ReadChallenge(identity,DateTime.UtcNow).Progress.Current.Losses,"Insufficient funds must not restart or remove claims.");
        Assert.AreEqual(3,provider.Shows);
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>t.text.Contains("suficientes Saturnkens")));
        // Isolated historical wallet fixture. No production credit API is added or bypassed by UI.
        var funded=store.Reload();funded.WalletEvents.Add(new GuestWalletEvent{
            Id="qa-challenge-funding",SourceId="qa-historical-credit",Kind=GuestWalletEventKind.FreeCredit,
            TimestampUtc=DateTime.UtcNow.ToString("O"),Amounts=new[]{new MonsterPouch.Gameplay.Machines.PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=20}}});
        funded.Revision++;typeof(LocalGuestProfileStore).GetMethod("Save",Private).Invoke(store,new object[]{funded});
        Call("ShowChallengeRestart");yield return null;
        paid=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Restart challenge with Saturn");
        yield return WaitForButtonSurface(paid);paid.onClick.Invoke();paid.onClick.Invoke();yield return null;
        var restarted=new LocalGuestProfileStore(Guest).ReadChallenge(identity,DateTime.UtcNow);
        Assert.AreEqual(0,restarted.Progress.Current.Wins);Assert.AreEqual(0,restarted.Progress.Current.Losses);
        Assert.AreEqual(3,restarted.AdRestartsUsed);Assert.AreEqual(5,restarted.Progress.Attempts.Count);
        Assert.AreEqual(10,restarted.Profile.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(1,restarted.Profile.WalletEvents.Count(e=>e.Kind==GuestWalletEventKind.ChallengeRestart));
        CollectionAssert.Contains(restarted.Progress.ClaimedWins,1);Assert.AreEqual(balance,restarted.Profile.FreeBalance(PermanentCurrency.Earthcoins));
        yield return WaitForVisibleChallengePage();AssertChallengeLives(0);
    }

    [UnityTest] public IEnumerator UnavailableAndCancelledAdsDoNotRestartOrConsumeAllowance()
    {
        var provider=new ChallengeAdFixture{Available=false};PouchRewardedAdService.Register(provider);
        FailLocalChallenge(0);ui.RenderPage();yield return WaitForVisibleChallengePage();
        Call("ShowChallengeRestart");yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Restart challenge with one ad").interactable);
        Assert.AreEqual(0,provider.Shows);
        provider.Available=true;Call("ShowChallengeRestart");yield return null;
        ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Restart challenge with one ad").onClick.Invoke();yield return null;
        provider.Complete(GuestPouchResetAdOutcome.Cancelled,true);yield return null;yield return null;
        var state=new LocalGuestProfileStore(Guest).ReadChallenge(identity,DateTime.UtcNow);
        Assert.AreEqual(3,state.Progress.Current.Losses);Assert.AreEqual(0,state.AdRestartsUsed);AssertNoRewards();
    }

    [UnityTest] public IEnumerator ResourceMilestonePouchesOpenAndCreditTheirExactBundleOnlyOnce()
    {
        FailLocalChallenge(9);ui.RenderPage();yield return WaitForVisibleChallengePage();
        var store=new LocalGuestProfileStore(Guest);
        foreach(int milestone in new[]{3,6,9})
        {
            var before=store.Reload();
            ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Claim challenge reward "+milestone).onClick.Invoke();yield return null;
            var tap=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Open challenge resource case");
            yield return WaitForButtonSurface(tap,false);
            Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins),store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
            for(int touch=0;touch<3;touch++){tap.onClick.Invoke();yield return null;}
            float deadline=Time.realtimeSinceStartup+10;
            while(ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>()!=null&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsNull(ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>(),"Reward presentation must finish the pouch opening.");
            var after=store.Reload();int amount=milestone==3?100:milestone==6?150:200;
            Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins)+amount,after.FreeBalance(PermanentCurrency.Earthcoins));
            Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins)+amount,after.FreeBalance(PermanentCurrency.Suncoins));
            var state=store.ReadChallenge(identity,DateTime.UtcNow);
            Assert.AreEqual(GuestChallengeStatus.AlreadyApplied,store.ClaimChallenge(identity,state.Window.Id,milestone,DateTime.UtcNow).Status);
            if(milestone==3)yield return CaptureChallengeLifeFrame("resource-case-reward");
            ui.CloseModal();ui.RenderPage();yield return WaitForVisibleChallengePage();
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Claim challenge reward "+milestone).interactable);
        }
    }

    IEnumerator WaitForButtonSurface(Button button,bool opaque=true)
    {
        float deadline=Time.realtimeSinceStartup+15;int stable=0;
        while(Time.realtimeSinceStartup<deadline&&stable<3)
        {
            Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
            bool ready=button!=null&&button.IsActive()&&button.IsInteractable()&&ButtonIsVisibleAndReceivesRaycast(button,opaque);
            stable=ready?stable+1:0;
        }
        if(stable<3)
        {
            yield return CaptureChallengeLifeFrame("touch-surface-failure");
            var hits=new System.Collections.Generic.List<RaycastResult>();
            string detail="button missing";
            if(button!=null)
            {
                var rect=button.GetComponent<RectTransform>();var canvas=button.GetComponentInParent<Canvas>();
                Vector2 point=RectTransformUtility.WorldToScreenPoint(canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera,rect.TransformPoint(rect.rect.center));
                EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},hits);
                detail=button.name+" active="+button.IsActive()+" enabled="+button.IsInteractable()+" point="+point+" culled="+button.targetGraphic.canvasRenderer.cull+" alpha="+button.targetGraphic.color.a+" groups="+string.Join(",",button.GetComponentsInParent<CanvasGroup>().Select(g=>g.name+":"+g.alpha+":"+g.blocksRaycasts))+" hits="+string.Join(",",hits.Take(8).Select(h=>h.gameObject.name));
            }
            Assert.Fail("Native touch surface did not settle: "+detail);
        }
    }

    void FailLocalChallenge(int wins)
    {
        var store=new LocalGuestProfileStore(Guest);var state=store.ReadChallenge(identity,DateTime.UtcNow);
        if(state.Progress==null)state=store.EnsureInitialChallengeEntry(identity,state.Window.Id,Guid.NewGuid().ToString("N"),DateTime.UtcNow);
        Assert.IsNotNull(state.Progress?.Current);
        string entry=state.Progress.Current.EntryId;
        for(int i=0;i<wins+3;i++)
        {
            var utc=DateTime.UtcNow;
            state=store.RecordLocalChallengeResult(identity,state.Window.Id,entry,Guid.NewGuid().ToString("N"),utc,utc,i<wins,utc);
            Assert.AreEqual(GuestChallengeStatus.Applied,state.Status);
        }
    }
    sealed class ChallengeAdFixture:IPouchRewardedAdProvider
    {
        public bool Available=true;public int Shows;string request;Action<GuestPouchResetAdResult> callback;
        public bool IsAvailable=>Available;
        public void Show(string id,Action<GuestPouchResetAdResult> done){Shows++;request=id;callback=done;}
        public void Complete(GuestPouchResetAdOutcome outcome,bool duplicate)
        {
            var result=new GuestPouchResetAdResult{RequestId=request,ProviderId="qa-challenge-provider",RewardReceiptId=Guid.NewGuid().ToString("N"),Outcome=outcome};
            callback(result);if(duplicate)callback(result);
        }
    }
    ChallengePracticeRun Run => (ChallengePracticeRun)Field("challengePractice").GetValue(ui);
    FieldInfo Field(string name) => typeof(LocalGameUI).GetField(name, Private);
    object Call(string method) => typeof(LocalGameUI).GetMethod(method, Private).Invoke(ui, null);
}
