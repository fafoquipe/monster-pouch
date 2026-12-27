using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class TutorialEconomyPlayTests
{
    static readonly PropertyInfo[] Overrides=new[]{"GuestProfileDirectoryOverride","ProgressionDirectoryOverride","DeckDirectoryOverride"}
        .Select(n=>typeof(LocalGameUI).GetProperty(n,BindingFlags.Static|BindingFlags.NonPublic)).ToArray();
    readonly string[] keys={"monster-pouch.language","monster-pouch.progress.v1","monster-pouch.decks.v1","monster-pouch.monster","monster-pouch.whelps"};
    string directory;string[] prior,saved;bool[] existed;bool spanish;
    LocalGameUI ui;MatchConfig catalogue;InteractionCaptureGameView view;
    string Guest=>Path.Combine(directory,"Guest");
    string Primary=>Path.Combine(Guest,"guest-profile.json");
    LocalGuestProfileStore Store=>new LocalGuestProfileStore(Guest);

    [UnitySetUp] public IEnumerator Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"MonsterPouchTutorialEconomyPlay",Guid.NewGuid().ToString("N"));
        prior=Overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        Overrides[0].SetValue(null,Guest);Overrides[1].SetValue(null,Path.Combine(directory,"Progress"));Overrides[2].SetValue(null,Path.Combine(directory,"Decks"));
        saved=keys.Select(PlayerPrefs.GetString).ToArray();existed=keys.Select(PlayerPrefs.HasKey).ToArray();spanish=GameText.Spanish;
        foreach(string key in keys)PlayerPrefs.DeleteKey(key);GameText.SetLanguage(true);
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        var profile=Store.OpenOrCreate(false);
        Assert.IsEmpty(profile.WalletEvents);
        foreach(PermanentCurrency currency in Enum.GetValues(typeof(PermanentCurrency)))
            Assert.AreEqual(0L,profile.FreeBalance(currency));
        // The ordered collection and road modules belong to existing v2 profiles.
        // The current starter selector creates the three-step quick introduction.
        Assert.IsTrue(StarterRoster.TryBuild("bugaloo",catalogue,out var deck));
        profile.StarterSelections.Add(new StarterSelection{ReceiptId=StarterRoster.CurrentReceiptId,
            TimestampUtc=DateTime.UtcNow.ToString("O"),Deck=deck});
        profile.OnboardingStage=GuestOnboardingStage.Tutorial;
        typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(Store,new object[]{profile});
        foreach(string module in GuestTutorialModules.OrderedIds.TakeWhile(id=>id!=GuestTutorialModules.ProgressionCollection))
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,Store.CompleteTutorialModule(module));
        Assert.AreEqual(GuestTutorialModules.ProgressionCollection,Store.Reload().NextTutorialModuleId);
        Assert.IsEmpty(Store.Reload().AbilityUnlocks,"Training completion cannot grant permanent upgrades.");
        view=new InteractionCaptureGameView();yield return view.Open();yield return Load();yield return Resize(393,852);
    }
    IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||MatchEntryLoadingScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);ui.Match.Menu();ui.CloseModal();ui.RenderPage();yield return null;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        var previousUI=ui;ui=null;
        if(previousUI!=null){previousUI.CloseModal();previousUI.Match.Menu();previousUI.gameObject.SetActive(false);Object.Destroy(previousUI.gameObject);}
        yield return null;Assert.IsTrue(previousUI==null,"Destroy the old UI before its account is removed.");
        for(int i=0;i<Overrides.Length;i++)Overrides[i].SetValue(null,prior[i]);
        GameText.SetLanguage(spanish);
        for(int i=0;i<keys.Length;i++){if(existed[i])PlayerPrefs.SetString(keys[i],saved[i]);else PlayerPrefs.DeleteKey(keys[i]);}PlayerPrefs.Save();
        if(catalogue!=null)Object.Destroy(catalogue);
        view?.RestoreSelection();if(view!=null)yield return view.WaitForRestoration();
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchTutorialEconomyPlay"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(directory);Assert.IsTrue(target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(target))Directory.Delete(target,true);
    }
    object Call(string name,params object[] args)=>typeof(LocalGameUI).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,args);
    Button Button(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Last(b=>b.name==name&&b.gameObject.activeInHierarchy);
    RectTransform Rect(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(r=>r.name==name&&r.gameObject.activeInHierarchy);
    void Click(string name)
    {
        var button=Button(name);Assert.IsTrue(button.IsInteractable(),name);
        button.onClick.Invoke();
    }
    void OnlyStep(string expected,params string[] names)
    {
        string before=File.ReadAllText(Primary);
        foreach(string name in names)
        {
            var button=Button(name);
            Assert.AreEqual(name==expected,button.IsInteractable(),name);
            var gate=button.GetComponent<TutorialControlGate>();
            Assert.IsNotNull(gate,name);
            Assert.AreEqual(name==expected,gate.IsRaycastLocationValid(Vector2.zero,null),name);
            if(name!=expected)button.onClick.Invoke(); // A stale callback must also be rejected.
        }
        Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.IsTrue(Button(expected).IsInteractable());
    }
    void CollectionStep(string expected)=>OnlyStep(expected,"Tutorial blue pouch","Tutorial deck",
        "Tutorial collection","Tutorial abilities","Tutorial wallet","Continue economy tutorial");
    IEnumerator Claim(bool capture=false)
    {
        Assert.IsTrue(ui.StartNextTutorial());yield return null;yield return null;
        CollectionStep("Tutorial blue pouch");
        if(capture)yield return Capture("collection-guide-393x852");
        Click("Tutorial blue pouch");yield return null;yield return null;
        var profile=Store.Reload();
        Assert.IsTrue(string.IsNullOrEmpty(profile.TutorialPouches.Single().OpenedUtc));
        Assert.IsEmpty(profile.WalletEvents);Assert.IsEmpty(profile.TutorialMenuVisits);
        Assert.IsTrue(Button("Tap selected case").IsInteractable());
        if(capture)yield return Capture("blue-pouch-393x852");
    }
    IEnumerator OpenOnce()
    {
        var pouch=Store.Reload().TutorialPouches.Single();
        var flow=Button("Tap selected case").GetComponent<CaseOpeningController>();
        Assert.IsFalse(flow.Committed);Assert.AreEqual(0,flow.TapCount);
        yield return CaseOpeningTestInput.Tap(ui);
        Assert.IsTrue(flow.Committed);Assert.AreEqual(1,flow.TapCount);
        string committed=File.ReadAllText(Primary);
        flow.Tap();Assert.AreEqual(1,flow.TapCount);Assert.AreEqual(committed,File.ReadAllText(Primary));
        float deadline=Time.realtimeSinceStartup+12;
        while(!ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name=="Continue tutorial reward"&&b.IsInteractable())
            &&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(Button("Continue tutorial reward").IsInteractable());
        var earned=Store.Reload();var opened=earned.TutorialPouches.Single();
        Assert.AreEqual(pouch.Id,opened.Id);Assert.AreEqual(pouch.ResourceRoll,opened.ResourceRoll);
        Assert.IsFalse(string.IsNullOrEmpty(opened.OpenedUtc));Assert.IsTrue(string.IsNullOrEmpty(opened.CharacterId));
        var receipt=earned.WalletEvents.Single();Assert.AreEqual(pouch.Id,receipt.Id);
        Assert.AreEqual(GuestWalletEventKind.FreeCredit,receipt.Kind);
        int end=0;var expected=pouch.Configuration.Resources.First(row=>(end+=row.Chances)>pouch.ResourceRoll);
        var amount=receipt.Amounts.Single();
        Assert.AreEqual(expected.Currency,amount.Currency);Assert.AreEqual(expected.Amount,amount.Amount);
        Assert.AreEqual(amount.Amount,earned.FreeBalance(amount.Currency));
        Assert.AreEqual("+"+amount.Amount,Rect("Pouch room reward amount").GetComponent<Text>().text);
        Assert.IsEmpty(earned.Pouches);Assert.IsEmpty(earned.PouchVictories);
        Assert.AreEqual(GuestTutorialModules.ProgressionCollection,earned.NextTutorialModuleId);
    }
    IEnumerator ToDeck()
    {
        Click("Continue tutorial reward");yield return null;yield return null;
        CollectionStep("Tutorial deck");
    }

    [UnityTest] public IEnumerator CollectionStepsAndReadOnlyRoadCompleteInOrderAndPersistOnce()
    {
        yield return Claim(true);yield return OpenOnce();
        yield return Capture("blue-pouch-reward-393x852");
        yield return ToDeck();
        Click("Tutorial deck");yield return null;
        CollectionAssert.AreEqual(new[]{"deck"},Store.Reload().TutorialMenuVisits);
        Click("Return to economy tutorial");yield return null;yield return null;
        CollectionStep("Tutorial collection");Click("Tutorial collection");yield return null;
        CollectionAssert.AreEqual(new[]{"deck","collection"},Store.Reload().TutorialMenuVisits);
        Click("Return to economy tutorial");yield return null;yield return null;
        // Existing v2 inventories receive their three already owned Tricks per character on load.
        // Inspection may record a visit but must never grant or spend anything.
        var beforeAbility=Store.Reload();
        var owned=beforeAbility.AbilityUnlocks.Select(x=>x.ReceiptId).ToArray();
        Assert.AreEqual(beforeAbility.GetOwnedCharacterIds().Count()*3,owned.Length);
        CollectionStep("Tutorial abilities");Click("Tutorial abilities");yield return null;
        Button("skill-slot--2").onClick.Invoke();yield return null;
        Assert.IsFalse(Store.Reload().TutorialMenuVisits.Contains("ability"));
        Click("ability-0");yield return null;
        CollectionAssert.AreEqual(new[]{"deck","collection","ability"},Store.Reload().TutorialMenuVisits);
        CollectionAssert.AreEqual(owned,Store.Reload().AbilityUnlocks.Select(x=>x.ReceiptId));
        CollectionAssert.AreEqual(beforeAbility.WalletEvents.Select(x=>x.Id),Store.Reload().WalletEvents.Select(x=>x.Id));
        Click("character-details-back");yield return null;yield return null;
        CollectionStep("Tutorial wallet");Click("Tutorial wallet");yield return null;
        var wallet=Store.Reload();
        CollectionAssert.AreEqual(new[]{"deck","collection","ability","wallet"},wallet.TutorialMenuVisits);
        Assert.IsTrue(wallet.TutorialCollectionReady);
        var balances=Rect("Tutorial wallet").GetComponentsInChildren<Text>().Select(t=>t.text).ToArray();
        Assert.Contains(wallet.WalletEvents.Single().Amounts.Single().Amount.ToString(),balances);
        Assert.AreEqual(2,balances.Count(value=>value=="0"));
        yield return Capture("tutorial-wallet-393x852");
        Click("Continue tutorial wallet");yield return null;yield return null;
        CollectionStep("Continue economy tutorial");Click("Continue economy tutorial");yield return null;yield return null;
        Assert.AreEqual(GuestTutorialModules.FirstMachine,Store.Reload().NextTutorialModuleId);
        Assert.IsFalse(Store.Reload().TutorialMachineReady);
        OnlyStep("Tutorial trophy road","Tutorial trophy road","Continue road tutorial");
        yield return Resize(1280,720);Call("ShowEconomyTutorial");yield return null;yield return null;
        yield return Capture("road-guide-1280x720");
        Click("Tutorial trophy road");yield return null;
        var road=Object.FindFirstObjectByType<ProgressionRoadScreen>();Assert.IsNotNull(road);
        var visited=Store.Reload();Assert.IsTrue(visited.TutorialMachineReady);
        Assert.AreEqual(GuestTutorialModules.FirstMachine,visited.NextTutorialModuleId);
        Assert.IsTrue(string.IsNullOrEmpty(visited.TutorialMachineReceiptId));
        string preview=File.ReadAllText(Primary);
        // Exercise a reached milestone in the view without granting trophies to the account.
        var snapshot=road.State;var first=snapshot.Rewards.First();
        snapshot.Trophies=snapshot.HighestTrophies=first.Trophies;first.Status=RoadRewardStatus.Claimable;
        road.Present(snapshot,true);yield return null;
        var buttons=road.GetComponentsInChildren<Button>();
        CollectionAssert.AreEquivalent(new[]{"Close road","Resume tutorial"},buttons.Select(b=>b.name).ToArray());
        yield return Capture("tutorial-road-preview-1280x720");
        var resume=buttons.Single(b=>b.name=="Resume tutorial");Assert.IsTrue(resume.IsInteractable());
        resume.onClick.Invoke();yield return null;yield return null;
        Assert.IsTrue(road==null);Assert.AreEqual(preview,File.ReadAllText(Primary));
        OnlyStep("Continue road tutorial","Tutorial trophy road","Continue road tutorial");
        Click("Continue road tutorial");yield return null;
        var done=Store.Reload();Assert.AreEqual(GuestTutorialModules.FirstBo5,done.NextTutorialModuleId);
        Assert.AreEqual(1,done.CompletedTutorialModules.Count(id=>id==GuestTutorialModules.FirstMachine));
        Assert.AreEqual(1,done.WalletEvents.Count);Assert.AreEqual(0L,done.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(visited.Trophies,done.Trophies);
        string committed=File.ReadAllText(Primary);yield return Load();
        Assert.IsFalse(ui.StartNextTutorial());Assert.AreEqual(committed,File.ReadAllText(Primary));
        Call("ShowTutorialReviewMenu");yield return null;
        Click("Review tutorial "+GuestTutorialModules.ProgressionCollection);yield return null;yield return null;
        CollectionStep("Continue economy tutorial");
        Assert.AreEqual(committed,File.ReadAllText(Primary));Call("ExitEconomyTutorial");yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name=="Return to economy tutorial"));
    }
    [UnityTest] public IEnumerator UnopenedCaseSurvivesInterruptionAndReplayingTheReceiptCannotCreditTwice()
    {
        yield return Claim();
        string claimed=File.ReadAllText(Primary);var pouch=Store.Reload().TutorialPouches.Single();
        var odds=GuestCaseOdds.ForSelected(Store.Reload(),ui.Match.Config,pouch.Id);
        Assert.IsTrue(odds.IsTutorial);Assert.AreEqual(0m,odds.CharacterPercentage);
        Assert.AreEqual(100m,odds.Rows.Sum(r=>r.Percentage));
        CollectionAssert.AreEqual(new[]{"Tap selected case"},Rect("Case opening").GetComponentsInChildren<Button>().Select(b=>b.name).ToArray());
        Call("ExitEconomyTutorial");yield return null;
        Assert.AreEqual(claimed,File.ReadAllText(Primary));
        yield return Claim();Assert.AreEqual(claimed,File.ReadAllText(Primary));
        yield return OpenOnce();
        string committed=File.ReadAllText(Primary);
        Call("ShowTutorialPouch");yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Pouch room reward amount"));
        Assert.AreEqual(committed,File.ReadAllText(Primary));
        Assert.AreEqual(1,Store.Reload().WalletEvents.Count(e=>e.Id==pouch.Id));
    }
    [UnityTest,Platform("Win")] public IEnumerator OpeningFailureKeepsOneTapRetryAndReloadPreservesTheSameGift()
    {
        yield return Claim();
        string claimed=File.ReadAllText(Primary);var pouch=Store.Reload().TutorialPouches.Single();
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            var flow=Button("Tap selected case").GetComponent<CaseOpeningController>();
            for(int retry=0;retry<2;retry++)
            {
                yield return CaseOpeningTestInput.Tap(ui);
                Assert.AreEqual(0,flow.TapCount);Assert.IsFalse(flow.Committed);
                Assert.IsTrue(Button("Tap selected case").IsInteractable());
                Assert.AreEqual(claimed,File.ReadAllText(Primary));
                Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name=="Continue tutorial reward"));
            }
        }
        Call("ExitEconomyTutorial");yield return Load();yield return Claim();
        var resumed=Store.Reload().TutorialPouches.Single();
        Assert.AreEqual(pouch.Id,resumed.Id);Assert.AreEqual(pouch.ResourceRoll,resumed.ResourceRoll);
        Assert.AreEqual(JsonUtility.ToJson(pouch.Configuration),JsonUtility.ToJson(resumed.Configuration));
        yield return OpenOnce();yield return ToDeck();
    }
    [UnityTest,Platform("Win")] public IEnumerator MenuVisitFailureCannotMarkProgressAndRetryPreservesTheErrorUntilItSaves()
    {
        yield return Claim();yield return OpenOnce();yield return ToDeck();
        string committed=File.ReadAllText(Primary);
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            Click("Tutorial deck");yield return null;
            Assert.IsTrue(Button("Retry economy tutorial").IsInteractable());Assert.IsEmpty(Store.Reload().TutorialMenuVisits);
            Click("Retry economy tutorial");yield return null;
            Assert.IsTrue(Button("Retry economy tutorial").IsInteractable());Assert.IsEmpty(Store.Reload().TutorialMenuVisits);
            Assert.AreEqual(committed,File.ReadAllText(Primary));
        }
        Click("Retry economy tutorial");yield return null;yield return null;
        CollectionAssert.AreEqual(new[]{"deck"},Store.Reload().TutorialMenuVisits);
        CollectionStep("Tutorial collection");
        Assert.AreEqual(1,Store.Reload().WalletEvents.Count);
        Assert.AreEqual(GuestTutorialModules.ProgressionCollection,Store.Reload().NextTutorialModuleId);
    }

    IEnumerator Resize(int width,int height)
    {
#if UNITY_EDITOR
        var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        type.GetMethod("Resize",BindingFlags.Public|BindingFlags.Static).Invoke(null,new object[]{width+"x"+height});
#else
        Screen.SetResolution(width,height,FullScreenMode.Windowed);
#endif
        for(int frame=0;frame<120&&(Screen.width!=width||Screen.height!=height);frame++)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));
        yield return null;yield return null;Call("UpdateLayout");ui.RenderPage();yield return null;
    }
    IEnumerator Capture(string name)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_TUTORIAL_ECONOMY_CAPTURES");
        if(string.IsNullOrEmpty(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","tutorial-economy");
        Directory.CreateDirectory(folder);string path=Path.Combine(folder,name+"-"+Path.GetFileName(directory)+".png");
        float settle=Time.realtimeSinceStartup+.3f;while(Time.realtimeSinceStartup<settle)yield return null;
        Canvas.ForceUpdateCanvases();yield return null;yield return null;int width=Screen.width,height=Screen.height;
        ScreenCapture.CaptureScreenshot(path);
        for(int frame=0;frame<120;frame++){yield return null;if(frame>1&&File.Exists(path)&&new FileInfo(path).Length>24)break;}
        Assert.IsTrue(File.Exists(path),"The native tutorial capture must be written.");byte[] bytes=File.ReadAllBytes(path);Assert.Greater(bytes.Length,24);
        Assert.AreEqual(width,(bytes[16]<<24)|(bytes[17]<<16)|(bytes[18]<<8)|bytes[19]);
        Assert.AreEqual(height,(bytes[20]<<24)|(bytes[21]<<16)|(bytes[22]<<8)|bytes[23]);
    }
}
