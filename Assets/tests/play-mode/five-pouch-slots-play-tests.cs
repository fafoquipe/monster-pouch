using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Start room/shop tests with a fully onboarded temporary guest. Closing the
// tutorial panel alone leaves its input filter on top of the next screen.
internal static class CaseRoomTestGuest
{
    public static void FinishTutorial(LocalGuestProfileStore store, MatchConfig catalogue)
    {
        var onboarding=store.Reload();
        Assert.AreEqual(GuestTutorialModules.ProgressionCollection,onboarding.NextTutorialModuleId);
        // A real new game commits the starter deck before entering the tutorial.
        // Use the same receipt in the isolated store, never a global save or an
        // unconfirmed roster that would open a conflict banner on top of the UI.
        var path=(string)typeof(LocalGameUI).GetProperty("DeckDirectoryOverride",
            BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        Assert.IsFalse(string.IsNullOrEmpty(path));
        var decks=new LocalDeckStore(path);
        decks.LoadOrImport(null,catalogue,onboarding.Starter.Deck.Monster,onboarding.Starter.Deck.Whelps);
        Assert.AreEqual(LocalDeckStore.StarterApplyResult.Applied,
            decks.ApplyStarterSelection(onboarding.ProfileId,onboarding.Starter,decks.Revision,catalogue));
        Assert.IsTrue(decks.HasConfirmedInventoryRoster(onboarding.ProfileId));
        store.ClaimTutorialPouch(catalogue,GuestEconomyConfig.LoadDefault().CreatePouchConfiguration("general"));
        store.OpenTutorialPouch(catalogue);
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,
            store.CompleteTutorialModule(GuestTutorialModules.ProgressionCollection,catalogue));
        var profile=store.Reload();
        Assert.AreEqual(GuestOnboardingStage.Complete,profile.OnboardingStage);
        Assert.IsTrue(profile.TutorialCollectionReady);
        Assert.IsEmpty(profile.PouchOpenings);
        Assert.IsEmpty(profile.Pouches);
    }

    public static IEnumerator Tap(Button button,bool staleCallback=false)
    {
        Assert.IsNotNull(button);
        var rect=(RectTransform)button.transform;
        var canvas=button.GetComponentInParent<Canvas>().rootCanvas;
        var camera=canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
        var pointer=new PointerEventData(EventSystem.current){pointerId=92,button=PointerEventData.InputButton.Left};
        var hits=new List<RaycastResult>();
        float deadline=Time.realtimeSinceStartup+5;
        do
        {
            Canvas.ForceUpdateCanvases();
            pointer.position=RectTransformUtility.WorldToScreenPoint(camera,rect.TransformPoint(rect.rect.center));
            EventSystem.current.RaycastAll(pointer,hits);
            if(button.IsInteractable()&&hits.Count>0&&hits[0].gameObject.GetComponentInParent<Button>()==button)break;
            yield return null;
        }while(Time.realtimeSinceStartup<deadline);
        Assert.IsTrue(button.IsActive()&&button.IsInteractable(),button.name);
        Assert.IsNotEmpty(hits,button.name);
        Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>(),
            button.name+" intercepted by "+hits[0].gameObject.name);
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);
        if(staleCallback)button.onClick.Invoke(); // Same listener after the owner has gone away.
        yield return null;
    }

    public static IEnumerator AwaitSingleTap(LocalGameUI ui)
    {
        var flow=ui.CanvasRoot.GetComponentsInChildren<CaseOpeningController>().Single();
        Assert.AreEqual(1,flow.TapCount);
        Assert.IsTrue(flow.Committed,"The first touch must commit before the animation starts.");
        Assert.IsEmpty(flow.transform.parent.GetComponentsInChildren<Text>());
        // Do not auto-tap an uncommitted case. Waiting must be sufficient.
        float deadline=Time.realtimeSinceStartup+10;
        while(flow!=null&&flow.isActiveAndEnabled&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsNull(ui.CanvasRoot.GetComponentInChildren<CaseOpeningController>());
    }
}

// Native UI acceptance tests. No real account, purchase service or scene save.
public sealed class FivePouchSlotsPlayTests
{
    const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
    static readonly PropertyInfo[] Overrides = new[] { "GuestProfileDirectoryOverride", "ProgressionDirectoryOverride", "DeckDirectoryOverride" }
        .Select(n => typeof(LocalGameUI).GetProperty(n, BindingFlags.Static | BindingFlags.NonPublic)).ToArray();
    readonly string[] keys = { "monster-pouch.language", "monster-pouch.player-name", CardTableTheme.PreferenceKey,
        CardTableTheme.LobbyPreferenceKey, "monster-pouch.progress.v1", "monster-pouch.decks.v1", "monster-pouch.monster", "monster-pouch.whelps" };
    string root, identity; string[] previous, saved; bool[] existed;
    bool preferencesCaptured, overridesCaptured, spanish;
    bool hadEffects, hadMusic; float effects, music;
    bool previousProvisional;int previousResetLimit;
    GuestCaseRewardSettings rewardSettings;bool savedProvisional;int savedResetLimit;
    MatchConfig catalogue; LocalGameUI ui; InteractionCaptureGameView view;
    string Guest => Path.Combine(root, "Guest");
    string Primary => Path.Combine(Guest, "guest-profile.json");
    LocalGuestProfileStore Store => new LocalGuestProfileStore(Guest);

    [SetUp] public void Setup()
    {
        previousProvisional=GuestPouchRoomPolicy.ProvisionalResetWithoutAd;previousResetLimit=GuestPouchRoomPolicy.ResetsPerUtcDay;
        rewardSettings=Resources.Load<GuestCaseRewardSettings>("MonsterPouch/Cases/CaseRewardSettings");
        Assert.IsNotNull(rewardSettings);savedProvisional=rewardSettings.PouchRoomProvisionalResetWithoutAd;savedResetLimit=rewardSettings.PouchRoomResetsPerUtcDay;
        root = Path.Combine(Path.GetTempPath(), "MonsterPouchFiveSlotsQA", Guid.NewGuid().ToString("N"));
        Assert.IsTrue(Overrides.All(p => p != null), "Account isolation hooks must exist before loading the scene.");
        previous = Overrides.Select(p => (string)p.GetValue(null)).ToArray(); overridesCaptured = true;
        Overrides[0].SetValue(null, Guest); Overrides[1].SetValue(null, Path.Combine(root, "Progress"));
        Overrides[2].SetValue(null, Path.Combine(root, "Decks"));
        saved = keys.Select(PlayerPrefs.GetString).ToArray(); existed = keys.Select(PlayerPrefs.HasKey).ToArray();
        spanish = GameText.Spanish;
        hadEffects = PlayerPrefs.HasKey("monster-pouch.volume"); effects = PlayerPrefs.GetFloat("monster-pouch.volume");
        hadMusic = PlayerPrefs.HasKey("monster-pouch.music-volume"); music = PlayerPrefs.GetFloat("monster-pouch.music-volume");
        preferencesCaptured = true;
        foreach (string key in keys) PlayerPrefs.DeleteKey(key);
        GameText.SetLanguage(true);
        catalogue = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        var profile = Store.OpenOrCreate(false); identity = profile.ProfileId;
        Assert.IsEmpty(profile.GetOwnedCharacterIds());
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected, Store.ChooseStarter(catalogue, "cael"));
        profile = Store.Reload();
        CollectionAssert.AreEquivalent(new[] { "cael", "arboreo", "guarda-veterano" }, profile.GetOwnedCharacterIds(), "Cael + Brol + Veldor use their stable catalogue IDs.");

        foreach (string module in new[] { GuestTutorialModules.FirstContact, GuestTutorialModules.SimpleCombat })
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed, Store.CompleteTutorialModule(module, catalogue));
        CaseRoomTestGuest.FinishTutorial(Store,catalogue);
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        PouchRewardedAdService.Register(null);
        // Restore isolation synchronously in finally even if a UI callback fails.
        try
        {
            if (ui != null) { ui.gameObject.SetActive(false); Object.Destroy(ui.gameObject); ui = null; }
            yield return null; // Finish OnDestroy while temporary directory overrides still apply.
        }
        finally
        {
            if(rewardSettings!=null){rewardSettings.PouchRoomProvisionalResetWithoutAd=savedProvisional;rewardSettings.PouchRoomResetsPerUtcDay=savedResetLimit;}
            GuestPouchRoomPolicy.ProvisionalResetWithoutAd=previousProvisional;GuestPouchRoomPolicy.ResetsPerUtcDay=previousResetLimit;
            view?.RestoreSelection();
            if (overridesCaptured) for (int i = 0; i < Overrides.Length; i++) Overrides[i].SetValue(null, previous[i]);
            if (preferencesCaptured)
            {
                if (identity != null)
                {
                    PlayerPrefs.DeleteKey(LobbyAvatarSelection.PreferenceKey(identity));
                    PlayerPrefs.DeleteKey("monster-pouch.lobby.mode." + identity);
                }
                GameText.SetLanguage(spanish);
                for (int i = 0; i < keys.Length; i++)
                    if (existed[i]) PlayerPrefs.SetString(keys[i], saved[i]); else PlayerPrefs.DeleteKey(keys[i]);
                if (hadEffects) PlayerPrefs.SetFloat("monster-pouch.volume", effects); else PlayerPrefs.DeleteKey("monster-pouch.volume");
                if (hadMusic) PlayerPrefs.SetFloat("monster-pouch.music-volume", music); else PlayerPrefs.DeleteKey("monster-pouch.music-volume");
                PlayerPrefs.Save();
            }
            if (catalogue != null) Object.Destroy(catalogue);
        }
        yield return null;
        // OnDestroy has finished before deleting the temporary account.
        string prefix = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MonsterPouchFiveSlotsQA")) + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(root);
        Assert.IsTrue(target.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        if (Directory.Exists(target)) Directory.Delete(target, true);
        if (view != null) yield return view.WaitForRestoration();
    }

    IEnumerator Load(int width, int height)
    {
        view = new InteractionCaptureGameView(); yield return view.Open(width, height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity"); yield return null; yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>(); Assert.IsNotNull(ui); ui.Match.enabled = false;
        float deadline = Time.realtimeSinceStartup + 15;
        while (LoadingArtworkScreen.IsBlocking && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        ui.Match.Menu(); ui.CloseModal(); Call("UpdateLayout"); ui.RenderPage(); yield return null;
        var config = (GuestPouchRoomConfiguration)Call("PouchRoomConfiguration");
        Assert.AreEqual(4, config.Version); Assert.AreEqual(200, config.BasicCharacterChanceBasisPoints);
    }
    object Call(string method, params object[] args)
    {
        var info = typeof(LocalGameUI).GetMethod(method, PrivateInstance);
        Assert.IsNotNull(info, method); return info.Invoke(ui, args);
    }
    Button FindButton(string name) => ui.CanvasRoot.GetComponentsInChildren<Button>().Last(b => b.name == name && b.gameObject.activeInHierarchy);
    RectTransform FindRect(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(r => r.name == name && r.gameObject.activeInHierarchy);
    Text[] Texts(Transform parent) => parent.GetComponentsInChildren<Text>().Where(t => t.gameObject.activeInHierarchy).ToArray();
    GuestPouchRoomConfiguration RoomConfiguration => (GuestPouchRoomConfiguration)Call("PouchRoomConfiguration");
    GuestPouchRoomResult Room => Store.ReadPouchRoom(catalogue,RoomConfiguration,DateTime.UtcNow);
    string Win(string id)
    {
        var now=DateTime.UtcNow;
        var result=Store.RecordPouchVictory(catalogue,RoomConfiguration,new GuestPouchVictoryRequest {MatchId=id,SourceModeId="bot",Completed=true,Won=true,CompletedUtc=now},now);
        Assert.AreEqual(GuestPouchRoomStatus.Granted,result.Status);return result.VictoryReceipt.PouchId;
    }
    void Open(string id)
    {Assert.AreEqual(GuestPouchRoomStatus.Opened,Store.OpenPouch(catalogue,RoomConfiguration,id,"open-"+id,DateTime.UtcNow).Status);}
    void CheckRoomGeometry()
    {
        Canvas.ForceUpdateCanvases();
        var panel=FindRect("Pouch room panel");
        var hit=FindRect("Close pouch room");
        var plate=FindRect("Case tray lining");
        var face=hit.GetComponentInChildren<RetroButtonFace>();
        Assert.IsNotNull(face);
        var cornersClose=new Vector3[4];
        face.rectTransform.GetWorldCorners(cornersClose);
        float bottom=plate.rect.yMax-plate.InverseTransformPoint(cornersClose[0]).y;
        Assert.LessOrEqual(bottom,64,"The visible patch must clear the seam at y=69.");
        Assert.GreaterOrEqual(hit.rect.height,66,"Do not shrink the close touch area.");
        Assert.IsFalse(hit.GetComponentInChildren<CaseCloseStitchGraphic>().raycastTarget);
        var slots=panel.GetComponentsInChildren<RectTransform>().Where(t=>t.name.StartsWith("Pouch room slot ",StringComparison.Ordinal)).ToArray();
        Assert.AreEqual(5,slots.Length,"Exactly five positions, without additional pages.");
        Assert.IsFalse(panel.GetComponentsInChildren<Button>().Any(b=>b.name.Contains("page")));
        var corners=new Vector3[4];
        var reset=panel.GetComponentsInChildren<RectTransform>().SingleOrDefault(t=>t.name=="Pouch room rewarded reset");
        if(reset!=null)reset.GetWorldCorners(corners);
        float resetTop=reset!=null?corners[2].y:float.NegativeInfinity;
        foreach(var slot in slots)
        {
            Assert.IsEmpty(slot.GetComponentsInChildren<Text>(true),"The tray shows artwork, not captions or receipts.");
            Assert.GreaterOrEqual(slot.rect.height,160);
            slot.GetWorldCorners(corners);
            Assert.Greater(corners[0].y,resetTop,"Reset button must not overlap any slot.");
            foreach(var p in corners)
            {
                var point=RectTransformUtility.WorldToScreenPoint(null,p);
                Assert.That(point.x,Is.InRange(-1,Screen.width+1));Assert.That(point.y,Is.InRange(-1,Screen.height+1));
            }
        }
    }
    void CheckSpent(int index)
    {
        var slot=FindRect("Pouch room slot "+index);
        Assert.IsNotNull(slot.Find("Pouch room spent "+index));
        Assert.IsEmpty(slot.GetComponentsInChildren<Button>(true));
        Assert.IsNull(slot.Find("Pouch room artwork "+index));
        Assert.IsNull(slot.Find("Case probabilities "+index));
    }
    [UnityTest] public IEnumerator Qa34SpentCasesAreInertBeforeAndAfterReturningFromOdds()
    {
        yield return Load(540,960);
        string spent=Win("spent"),ready=Win("ready");Open(spent);
        yield return Click("Lobby cases");
        CheckRoomGeometry();CheckSpent(0);
        Assert.AreEqual("1 / 5",FindRect("Pouch room capacity").GetComponent<Text>().text);
        var free=FindRect("Pouch room slot 2");
        Assert.IsNotNull(free.Find("Pouch room empty 2"));
        Assert.IsEmpty(free.GetComponentsInChildren<Button>(true));
        var picture=FindRect("Pouch room artwork 1");
        Assert.Greater(picture.rect.width,140);
        var saved=File.ReadAllText(Primary);
        yield return Click("Case probabilities 1");
        Assert.IsNotNull(FindRect("Selected case probabilities"));
        yield return Click("Close case probabilities");
        CheckSpent(0);
        Assert.AreEqual(saved,File.ReadAllText(Primary));
        Assert.AreEqual(ready,Room.Snapshot.Slots.Single(s=>s.CanOpen).PouchId);
        yield return Click("Pouch room slot 1");
        yield return CaseRoomTestGuest.AwaitSingleTap(ui);
        Assert.IsNotNull(FindRect("Pouch room reward"));
        Assert.AreEqual(2,Store.Reload().PouchOpenings.Count);
        Assert.AreEqual(ready,Store.Reload().PouchOpenings.Single(o=>o.PouchId!=spent).PouchId);
        string committed=File.ReadAllText(Primary);
        yield return Click("Continue after pouch reward");
        Assert.AreEqual(committed,File.ReadAllText(Primary));
        CheckSpent(0);CheckSpent(1);
        Assert.AreEqual("0 / 5",FindRect("Pouch room capacity").GetComponent<Text>().text);
        Assert.AreEqual(2,Store.Reload().PouchOpenings.Count);
    }
    IEnumerator Click(string name)=>CaseRoomTestGuest.Tap(FindButton(name));
    IEnumerator Capture(string state)
    {
        string folder=Path.GetFullPath(Path.Combine(Application.dataPath,"../Logs/local-validation/five-pouch-slots-captures"));Directory.CreateDirectory(folder);
        // Encode this frame before the next action can close or repaint the modal.
        yield return null;yield return null;Canvas.ForceUpdateCanvases();
        float ready=Time.realtimeSinceStartup+3;
        while(FindRect("Pouch room panel").GetComponentsInParent<CanvasGroup>().Any(g=>g.alpha<.99f)&&Time.realtimeSinceStartup<ready)yield return null;
        Assert.IsTrue(FindRect("Pouch room panel").GetComponentsInParent<CanvasGroup>().All(g=>g.alpha>=.99f));
        yield return new WaitForEndOfFrame();CheckRoomGeometry();
        var screenshot=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(folder,state+"-"+Screen.width+"x"+Screen.height+"-"+Path.GetFileName(root)+".png"),screenshot.EncodeToPNG());}
        finally{Object.Destroy(screenshot);}
    }
    sealed class VideoDouble:IPouchRewardedAdProvider
    {
        public bool IsAvailable=>true;
        public int Shows; public string Request;public Action<GuestPouchResetAdResult> Callback;
        public void Show(string requestId,Action<GuestPouchResetAdResult> completed){Shows++;Request=requestId;Callback=completed;}
        public void Finish(GuestPouchResetAdOutcome outcome,string receipt)
            =>Callback(new GuestPouchResetAdResult{RequestId=Request,ProviderId="qa-only",RewardReceiptId=receipt,Outcome=outcome});
    }
    [UnityTest] public IEnumerator FiveSlotsAndEarnedReset540x960()=>Scenario(540,960);
    [UnityTest] public IEnumerator FiveSlotsAndEarnedReset1080x2400()=>Scenario(1080,2400);
    [UnityTest] public IEnumerator DirectResetWithoutAd540x960()=>DirectScenario(540,960);
    [UnityTest] public IEnumerator DirectResetWithoutAd1080x2400()=>DirectScenario(1080,2400);
    IEnumerator DirectScenario(int width,int height)
    {
        yield return Load(width,height);ConfigureResets(true);
        GuestPouchRoomPolicy.ResetsPerUtcDay=10;
        var ids=Enumerable.Range(0,5).Select(i=>Win("direct-room-"+i)).ToArray();Open(ids[0]);Open(ids[2]);
        var video=new VideoDouble();PouchRewardedAdService.Register(video);
        Call("ShowPouchRoom");yield return null;CheckRoomGeometry();
        Assert.IsTrue(FindButton("Pouch room rewarded reset").interactable);
        Assert.IsTrue(Texts(FindRect("Pouch room rewarded reset")).Any(t=>t.text=="REINICIAR ESTUCHES"));
        CheckSpent(0);CheckSpent(2);
        Assert.AreEqual("3 / 5",FindRect("Pouch room capacity").GetComponent<Text>().text);
        yield return Capture("provisional-ready");yield return Click("Pouch room rewarded reset");
        Assert.AreEqual(0,video.Shows,"The explicit direct action never starts an ad, even with an available provider.");
        Assert.AreEqual(9,Room.Snapshot.ResetsRemaining);Assert.AreEqual(3,Room.Snapshot.EarnedCount);
        CollectionAssert.AreEquivalent(new[]{ids[1],ids[3],ids[4]},Room.Snapshot.Slots.Where(x=>x.PouchId!=null).Select(x=>x.PouchId));
        Assert.AreEqual(5,Room.Profile.Pouches.Count);Assert.AreEqual(1,Room.Profile.PouchRoomResetPreparations.Count);
        Assert.IsFalse(FindButton("Pouch room rewarded reset").interactable,"A second click with nothing opened cannot consume quota.");
        Assert.IsTrue(FindRect("Pouch room slot 4").Find("Pouch room empty 4")!=null);
        CheckRoomGeometry();yield return Capture("provisional-cleared");
        Call("BeginPouchRoomReset");Assert.AreEqual(9,Room.Snapshot.ResetsRemaining);
        Open(ids[1]);ConfigureResets(false);PouchRewardedAdService.Register(null);
        Call("ShowPouchRoom");yield return null;
        Assert.IsFalse(FindRect("Pouch room panel").GetComponentsInChildren<Button>().Any(b=>b.name=="Pouch room rewarded reset"));
        Call("BeginPouchRoomReset");Assert.AreEqual(9,Room.Snapshot.ResetsRemaining);Assert.AreEqual(3,Room.Snapshot.EarnedCount);
        ConfigureResets(true);GameText.SetLanguage(false);Call("ShowPouchRoom");yield return null;
        Assert.IsTrue(Texts(FindRect("Pouch room rewarded reset")).Any(t=>t.text=="RESET CASES"));
        yield return Capture("provisional-english");
    }
    void ConfigureResets(bool provisional)
    {
        // Use the isolated provisional policy only in this fixture. Daily limits
        // come from the live economy configuration and the asset is never saved.
        rewardSettings.PouchRoomProvisionalResetWithoutAd=provisional;rewardSettings.PouchRoomResetsPerUtcDay=10;rewardSettings.Apply();
    }
    IEnumerator Scenario(int width,int height)
    {
        PouchRewardedAdService.Register(null);yield return Load(width,height);
        ConfigureResets(false);
        var ids=Enumerable.Range(0,5).Select(i=>Win("room-"+i)).ToArray();Open(ids[0]);Open(ids[2]);
        Call("ShowPouchRoom");yield return null;CheckRoomGeometry();
        Assert.IsFalse(FindRect("Pouch room panel").GetComponentsInChildren<Button>().Any(b=>b.name=="Pouch room rewarded reset"));
        Assert.IsFalse(Texts(FindRect("Pouch room panel")).Any(t=>t.text.Contains("VÍDEO")||t.text.Contains("VIDEO")));
        Assert.AreEqual(5,Room.Snapshot.EarnedCount);Assert.AreEqual(10,Room.Snapshot.ResetsRemaining);
        yield return Capture("unavailable");
        var video=new VideoDouble();PouchRewardedAdService.Register(video);Call("ShowPouchRoom");yield return null;
        yield return Click("Pouch room rewarded reset");
        Assert.AreEqual(1,video.Shows);Assert.AreEqual(5,Room.Snapshot.EarnedCount,"An ad start grants nothing.");
        Assert.IsFalse(FindButton("Pouch room rewarded reset").interactable,"Double tap cannot start a second video.");
        video.Finish(GuestPouchResetAdOutcome.Cancelled,"cancel");yield return null;yield return null;
        Assert.AreEqual(10,Room.Snapshot.ResetsRemaining);Assert.AreEqual(5,Room.Snapshot.EarnedCount);
        yield return Click("Pouch room rewarded reset");Assert.AreEqual(2,video.Shows);
        video.Finish(GuestPouchResetAdOutcome.RewardEarned,"earned-once");yield return null;yield return null;
        Assert.AreEqual(3,Room.Snapshot.EarnedCount);Assert.AreEqual(9,Room.Snapshot.ResetsRemaining);
        CollectionAssert.AreEquivalent(new[]{ids[1],ids[3],ids[4]},Room.Snapshot.Slots.Where(s=>s.Kind!=GuestPouchKind.Empty).Select(s=>s.PouchId));
        video.Finish(GuestPouchResetAdOutcome.RewardEarned,"earned-once");yield return null;yield return null;
        Assert.AreEqual(9,Room.Snapshot.ResetsRemaining,"Repeated callback cannot consume a second reset.");
        CheckRoomGeometry();yield return Capture("cleared");
        Win("refill-a");Win("refill-b");Call("ShowPouchRoom");yield return null;
        Assert.AreEqual(5,Room.Snapshot.EarnedCount);CheckRoomGeometry();yield return Capture("refilled");
    }
}
