using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class MissionTutorialListPlayTests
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
        directory=Path.Combine(Path.GetTempPath(),"MonsterPouchMissionListPlay",Guid.NewGuid().ToString("N"));
        prior=Overrides.Select(p=>(string)p.GetValue(null)).ToArray();
        Overrides[0].SetValue(null,Guest);Overrides[1].SetValue(null,Path.Combine(directory,"Progress"));Overrides[2].SetValue(null,Path.Combine(directory,"Decks"));
        saved=keys.Select(PlayerPrefs.GetString).ToArray();existed=keys.Select(PlayerPrefs.HasKey).ToArray();spanish=GameText.Spanish;
        foreach(string key in keys)PlayerPrefs.DeleteKey(key);GameText.SetLanguage(true);
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        var profile=Store.OpenOrCreate(false);Assert.AreEqual(0L,profile.FreeBalance(PermanentCurrency.Saturncoins),"New profiles receive no Saturnkens welcome credit; the V1 constant only validates historical receipts.");
        Assert.Contains("cael",StarterRoster.QuickMonsters.ToArray(),"Use the current starter roster, not the historical Bugaloo/Popow roster.");
        Assert.IsTrue(StarterRoster.TryBuildQuick("cael",catalogue,out var starter),"Live catalogue must contain Cael, Brol and Veldor in the approved starter composition.");
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,Store.ChooseStarter(catalogue,"cael"));
        profile=Store.Reload();Assert.IsTrue(profile.QuickOnboarding);Assert.IsFalse(profile.HasLegacyAccess);
        Assert.AreEqual(GuestOnboardingStage.Tutorial,profile.OnboardingStage);
        Assert.AreEqual(GuestTutorialModules.FirstContact,profile.NextTutorialModuleId);
        Assert.AreEqual(starter.Monster,profile.Starter.Deck.Monster);CollectionAssert.AreEqual(starter.Whelps,profile.Starter.Deck.Whelps);
        view=new InteractionCaptureGameView();yield return view.Open();yield return Load();yield return Resize(393,852);
    }
    IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);
        yield return PresentationSettled();ui.Match.enabled=false;
        ui.Match.Menu();ui.CloseModal();ui.RenderPage();yield return PresentationSettled();
        Assert.IsTrue((bool)Call("ReloadGuestAvailability"),"Fixture must load its isolated committed profile.");
        Assert.AreEqual(MatchPhase.Menu,ui.Match.Phase);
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
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchMissionListPlay"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(directory);Assert.IsTrue(target.StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(target))Directory.Delete(target,true);
    }
    object Call(string name,params object[] args)=>typeof(LocalGameUI).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,args);

    Button Button(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Last(b=>b.name==name&&b.gameObject.activeInHierarchy);
    RectTransform Rect(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Last(r=>r.name==name&&r.gameObject.activeInHierarchy);
    Button[] MissionButtons()=>Rect("Mission tutorials content").GetComponentsInChildren<Button>(true)
        .Where(b=>b.name.StartsWith("Review tutorial ",StringComparison.Ordinal)).ToArray();
    [UnityTest] public IEnumerator ListsRealTutorialsDirectlyAndMovesSavedCompletionsWithoutWritingOnOpen()
    {
        string before=File.ReadAllText(Primary);Call("ShowLobbyMissions");yield return null;
        Assert.AreEqual(8,MissionButtons().Length);Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name=="Open existing tutorials"||b.name=="Open BO5 review"||b.name=="Review matches and rooms"));
        Assert.IsTrue(Button("Review tutorial "+GuestTutorialModules.FirstContact).interactable);
        Assert.IsFalse(Button("Review tutorial "+GuestTutorialModules.Positioning).interactable);
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,Store.CompleteTutorialModule(GuestTutorialModules.FirstContact,catalogue));
        Call("ShowTutorialReviewMenu");yield return null;
        Assert.AreEqual("Review tutorial "+GuestTutorialModules.FirstContact,MissionButtons().Last().name);
        Assert.IsTrue(Rect("Mission tutorials content").GetComponentsInChildren<Text>().Any(t=>t.text=="MISIONES COMPLETADAS"));
        before=File.ReadAllText(Primary);Call("ShowLobbyMissions");yield return null;Assert.AreEqual(before,File.ReadAllText(Primary));
        Button("Review tutorial "+GuestTutorialModules.FirstContact).onClick.Invoke();yield return null;
        Assert.IsTrue(ui.FirstContactTutorialActive);yield return PresentationSettled();Call("ExitFirstContactTutorial");yield return PresentationSettled();
        Assert.AreEqual(before,File.ReadAllText(Primary),"Replay and exit cannot issue a second completion or reward.");
    }
    [UnityTest] public IEnumerator NativePhoneAndTabletCapturesShowBothLanguagesAndScrollToCompletedSection()
    {
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,Store.CompleteTutorialModule(GuestTutorialModules.FirstContact,catalogue));
        int[] widths={540,1080,1200};int[] heights={960,2400,1600};
        for(int size=0;size<widths.Length;size++)
        {
            ui.CloseModal();GameText.SetLanguage(size!=1);
            yield return Resize(widths[size],heights[size]);
            Call("ShowLobbyMissions");yield return PresentationSettled();Canvas.ForceUpdateCanvases();yield return null;
            var scroll=Rect("Mission tutorials viewport").GetComponent<ScrollRect>();
            Assert.IsTrue(scroll.vertical);Assert.IsFalse(scroll.horizontal);Assert.Greater(scroll.content.rect.height,scroll.viewport.rect.height);
            var expected=Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/naturalis");Assert.IsNotNull(expected);
            Assert.AreSame(expected,Rect("Mission reward "+GuestTutorialModules.Positioning).GetComponent<Image>().sprite);
            Assert.AreSame(expected,Rect("Mission reward "+GuestTutorialModules.ProgressionCollection).GetComponent<Image>().sprite);
            yield return Capture("missions-top-"+widths[size]+"x"+heights[size]);
            scroll.StopMovement();scroll.verticalNormalizedPosition=0;Canvas.ForceUpdateCanvases();yield return null;yield return null;
            yield return Capture("missions-completed-"+widths[size]+"x"+heights[size]);
            var completed=Button("Review tutorial "+GuestTutorialModules.FirstContact).GetComponent<RectTransform>();
            var center=scroll.viewport.InverseTransformPoint(completed.TransformPoint(completed.rect.center));
            Assert.IsTrue(scroll.viewport.rect.Contains(center),"Completed missions remain reachable at the end of the native scroll.");
        }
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
        yield return null;yield return null;Call("UpdateLayout");ui.RenderPage();yield return PresentationSettled();
    }
    IEnumerator PresentationSettled()
    {
        float deadline=Time.realtimeSinceStartup+30f;int clear=0;
        while(clear<3&&Time.realtimeSinceStartup<deadline)
        {
            bool blocked=ui==null||ui.Match==null||ui.CanvasRoot==null||LoadingArtworkScreen.IsBlocking||
                MatchEntryLoadingScreen.IsBlocking||ui.MapTransitionActive;
            clear=blocked?0:clear+1;yield return null;
        }
        Assert.AreEqual(3,clear,"Wait for startup, match entry and map transitions before interacting or capturing.");
    }
    IEnumerator Capture(string name)
    {
        yield return PresentationSettled();Assert.IsNotNull(Rect("Lobby missions panel"));
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_MISSION_LIST_CAPTURES");
        if(string.IsNullOrEmpty(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","mission-list");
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
