using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class LobbyHeaderStatusPlayTests
{
    // Reuse the isolated Cael profile, scene and native GameView of the missions fixture.
    MissionTutorialListPlayTests scene;
    LocalGameUI ui;
    LocalGuestProfileStore store;
    GuestPouchRoomConfiguration config;
    string primary;

    [UnitySetUp] public IEnumerator SetUp()
    {
        scene=new MissionTutorialListPlayTests();
        yield return scene.Setup();
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);
        string directory=(string)typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        Assert.IsNotEmpty(directory);
        primary=Path.Combine(directory,"guest-profile.json");
        store=new LocalGuestProfileStore(directory);
        config=GuestEconomyConfig.LoadDefault().CreatePouchConfiguration();
        Complete(GuestTutorialModules.FirstContact);
        Complete(GuestTutorialModules.SimpleCombat);
        store.ClaimTutorialPouch(ui.Match.Config,config);
        store.OpenTutorialPouch(ui.Match.Config);
        Complete(GuestTutorialModules.ProgressionCollection);
        ui.CloseModal();ui.RenderPage();
        yield return null;yield return null;
    }

    [UnityTearDown] public IEnumerator TearDown()
    {
        if(scene!=null)yield return scene.Cleanup();
    }

    void Complete(string id)=>Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(id,ui.Match.Config),id);
    Button Find(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name==name);
    static Color32 Fill(Button button)=>(Color32)button.GetComponent<LobbyControlFace>().Fill;

    void CheckHeader(string expected,bool pending,bool unopened)
    {
        Canvas.ForceUpdateCanvases();
        var missions=Find("Lobby missions");var cases=Find("Lobby cases");var trophies=Find("Lobby trophies");
        var a=(RectTransform)cases.transform;var b=(RectTransform)trophies.transform;
        Assert.AreEqual(88f,a.rect.height);Assert.AreEqual(b.rect.height,a.rect.height);
        var ac=new Vector3[4];var bc=new Vector3[4];a.GetWorldCorners(ac);b.GetWorldCorners(bc);
        Assert.AreEqual(bc[0].y,ac[0].y,.01f);Assert.AreEqual(bc[1].y,ac[1].y,.01f);
        Assert.Greater(ac[0].x,bc[2].x);
        var label=cases.GetComponentInChildren<Text>();
        Assert.AreEqual(expected,label.text);Assert.IsFalse(label.raycastTarget);
        var art=cases.transform.Find("Art").GetComponent<Image>();
        var blue=Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/blue");
        Assert.IsNotNull(blue);Assert.AreSame(blue,art.sprite);Assert.IsTrue(art.preserveAspect);Assert.IsFalse(art.raycastTarget);
        Assert.AreEqual(pending?new Color32(255,205,74,255):Fill(trophies),Fill(missions));
        Assert.AreEqual(unopened?new Color32(111,216,124,255):Fill(trophies),Fill(cases));
        Assert.AreEqual(unopened?new Color32(32,46,60,255):new Color32(255,248,227,255),(Color32)label.color);
        Assert.IsTrue(missions.IsInteractable()&&cases.IsInteractable());
        Assert.AreSame(cases.GetComponent<LobbyControlFace>(),cases.targetGraphic);
    }

    [UnityTest] public IEnumerator PendingMinisAndUnopenedVictoryRefreshTheSameButtonsAfterOverlays()
    {
        CheckHeader("ESTUCHES",true,false);
        var entry=Find("Lobby cases");var missions=Find("Lobby missions");
        var now=DateTime.UtcNow;
        var earned=store.RecordPouchVictory(ui.Match.Config,config,new GuestPouchVictoryRequest{
            MatchId="header-test",SourceModeId="bot",Completed=true,Won=true,CompletedUtc=now},now);
        Assert.AreEqual(GuestPouchRoomStatus.Granted,earned.Status);
        string before=File.ReadAllText(primary);
        entry.onClick.Invoke();yield return null;
        Assert.IsNotNull(Find("Pouch room slot 0"));
        Find("Close pouch room").onClick.Invoke();yield return null;
        Assert.AreSame(entry,Find("Lobby cases"));CheckHeader("ESTUCHES",true,true);
        yield return Capture("es-missions-cases");
        Assert.AreEqual(before,File.ReadAllText(primary));

        var opened=store.OpenPouch(ui.Match.Config,config,earned.VictoryReceipt.PouchId,"header-open",DateTime.UtcNow);
        Assert.AreEqual(GuestPouchRoomStatus.Opened,opened.Status);
        Assert.IsTrue(opened.Snapshot.Slots[0].Opened,"An occupied slot is not an unopened prize.");
        foreach(var id in GuestTutorialModules.CharacterMiniIds)Complete(id);
        missions.onClick.Invoke();yield return null;ui.CloseModal();yield return null;
        CheckHeader("ESTUCHES",true,false);
        store.RecordTutorialProgressionVisit();Complete(GuestTutorialModules.FirstMachine);
        before=File.ReadAllText(primary);
        missions.onClick.Invoke();yield return null;ui.CloseModal();yield return null;
        Assert.AreSame(missions,Find("Lobby missions"));CheckHeader("ESTUCHES",false,false);
        Assert.AreEqual(before,File.ReadAllText(primary),"Viewing completed lessons cannot duplicate rewards.");
    }

    [UnityTest] public IEnumerator OtherRewardsStayGreenAcrossCancelledAndCommittedHomePreviews()
    {
        GameText.SetLanguage(false);
        var grant=store.GrantEconomyReward(ui.Match.Config,GuestEconomyConfig.LoadDefault(),"header-extra",
            Array.Empty<PlayerMachineAmount>(),new[]{new GuestEconomyPouchSpec{ProductId="general"}},DateTime.UtcNow);
        Assert.AreEqual(GuestPouchRoomStatus.Granted,grant.Status);
        string id=grant.Profile.EconomyPouches.Single().Instance.Id;
        ui.OpenDecks();yield return new WaitForSecondsRealtime(.55f);
        Assert.AreEqual(1,ui.MenuTab);
        var delta=new Vector2(-ui.CanvasRoot.rect.width*ui.CanvasRoot.GetComponentInParent<Canvas>().scaleFactor*.7f,0);
        Assert.IsTrue(ui.BeginMenuSwipe(delta));yield return null;
        CheckHeader("CASES",true,true);
        ui.CancelMenuSwipe();yield return null;Assert.AreEqual(1,ui.MenuTab);
        Assert.IsTrue(ui.BeginMenuSwipe(delta));yield return null;
        var preview=Find("Lobby cases");
        ui.EndMenuSwipe(delta);yield return new WaitForSecondsRealtime(.55f);
        Assert.AreEqual(2,ui.MenuTab);Assert.AreSame(preview,Find("Lobby cases"));
        CheckHeader("CASES",true,true);
        yield return Capture("en-other-rewards");
        Assert.AreEqual(GuestPouchRoomStatus.Opened,store.OpenEconomyPouch(ui.Match.Config,id,"header-extra-open",DateTime.UtcNow).Status);
        preview.onClick.Invoke();yield return null;Find("Close pouch room").onClick.Invoke();yield return null;
        Assert.AreSame(preview,Find("Lobby cases"));CheckHeader("CASES",true,false);
    }

    IEnumerator Capture(string name)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_HEADER_CAPTURES");
        if(string.IsNullOrEmpty(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","qa16-header");
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,name+"-"+Guid.NewGuid().ToString("N")+".png");
        yield return new WaitForSecondsRealtime(.32f);Canvas.ForceUpdateCanvases();yield return null;
        Assert.AreEqual(1,Find("Lobby cases").GetComponentInChildren<Text>().cachedTextGenerator.lineCount);
        ScreenCapture.CaptureScreenshot(path);
        for(int f=0;f<120;f++){yield return null;if(f>1&&File.Exists(path)&&new FileInfo(path).Length>24)break;}
        Assert.IsTrue(File.Exists(path));Assert.Greater(new FileInfo(path).Length,24);
    }
}
