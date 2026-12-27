using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class FirstWeekRewardCapturePlayTests
{
    EronyaMapTestAccount account;InteractionCaptureGameView view;LocalGameUI ui;LocalGuestProfileStore store;string id;
    bool languageSaved,oldSpanish,languagePresent;string oldLanguage;
    [UnityTearDown] public IEnumerator Cleanup() {
        if(ui!=null)ui.CloseModal();account?.Dispose();view?.RestoreSelection();
        if(languageSaved){GameText.SetLanguage(oldSpanish);if(languagePresent)PlayerPrefs.SetString("monster-pouch.language",oldLanguage);else PlayerPrefs.DeleteKey("monster-pouch.language");PlayerPrefs.Save();}
        if(view!=null)yield return view.WaitForRestoration();
    }
    IEnumerator Open(int width,int height) {
        languageSaved=true;oldSpanish=GameText.Spanish;languagePresent=PlayerPrefs.HasKey("monster-pouch.language");oldLanguage=PlayerPrefs.GetString("monster-pouch.language");GameText.SetLanguage(width==540);
        account=new EronyaMapTestAccount(wins:0);view=new InteractionCaptureGameView();yield return view.Open(width,height);
        string directory=(string)typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride",BindingFlags.NonPublic|BindingFlags.Static).GetValue(null);
        store=new LocalGuestProfileStore(directory);id=store.Reload().ProfileId;
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+20;while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
    }
    void Show()=>typeof(LocalGameUI).GetMethod("ShowLobbyDailyGift",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(ui,null);
    Button Claim()=>ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Claim daily gift");
    IEnumerator Capture(string label) {
        yield return new WaitForEndOfFrame();string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_FIRST_WEEK_CAPTURES");
        if(string.IsNullOrEmpty(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/daily-gift-redesign");
        Directory.CreateDirectory(folder);string path=Path.Combine(folder,label+"-"+Screen.width+"x"+Screen.height+".png");ScreenCapture.CaptureScreenshot(path);
        for(int n=0;n<45;n++){yield return null;if(n>1&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path)&&new FileInfo(path).Length>64,path);TestContext.WriteLine(path);
    }
    IEnumerator Verify(int width,int height) {
        yield return Open(width,height);Show();yield return null;
        var cards=ui.CanvasRoot.GetComponentsInChildren<LobbyControlFace>().Where(i=>i.name.StartsWith("First week day ")).ToArray();Assert.AreEqual(7,cards.Length);
        Assert.IsTrue(Claim().interactable);Assert.IsTrue(cards.Single(c=>c.name=="First week day 1").raycastTarget);
        Assert.IsFalse(ui.CanSelectTrophyBoard(CardTableTheme.FromMapId("classic")));
        foreach(var card in cards)Assert.IsFalse(card.GetComponentsInChildren<Text>().Any(t=>t.text.Contains("Earthkens")||t.text.Contains("Sunkens")||t.text.Contains("Saturnkens")||t.text.Contains("Playground")),"Reward cards use only icons and amounts.");
        yield return Capture("day1-calendar");
        DateTime today=DateTime.UtcNow.Date;
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(id,1,today.AddDays(-2)).Status);
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(id,2,today.AddDays(-1)).Status);
        Show();yield return null;yield return Capture("day3-calendar");Claim().onClick.Invoke();yield return null;
        var art=ui.CanvasRoot.GetComponentsInChildren<CasePouchGraphic>().Single(g=>g.name=="First week articulated case");
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/blue"),art.Artwork);Assert.IsTrue(art.HasAuthoredPoses);
        var flow=ui.CanvasRoot.GetComponentsInChildren<CaseOpeningController>().Single();flow.Tap();yield return null;
        Assert.AreEqual(3,store.Reload().FirstWeekClaimedDays);Assert.AreEqual(1500,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(1500,store.Reload().FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(GuestFirstWeekStatus.AlreadyApplied,store.ClaimFirstWeek(id,3,today).Status);
        yield return Capture("day3-opening");
        float until=Time.realtimeSinceStartup+8;while(flow!=null&&!flow.PresentationComplete&&Time.realtimeSinceStartup<until)yield return null;
        Show();yield return null;Assert.IsFalse(Claim().interactable);yield return Capture("day3-claimed");
        // Reopen from the durable receipt rather than granting another result after interruption.
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        until=Time.realtimeSinceStartup+20;while(LoadingArtworkScreen.IsBlocking&&Time.realtimeSinceStartup<until)yield return null;
        Show();yield return null;Assert.IsFalse(Claim().interactable);Assert.AreEqual(3,store.Reload().FirstWeekClaimedDays);
    }
    [UnityTest] public IEnumerator CalendarAndOpening540x960()=>Verify(540,960);
    [UnityTest] public IEnumerator CalendarAndOpening1080x2400()=>Verify(1080,2400);
    [UnityTest] public IEnumerator ContinuingFactionGiftIsDurableAndReopensWithoutAnotherReward() {
        yield return Open(540,960);DateTime today=DateTime.UtcNow.Date;
        for(int day=1;day<=7;day++)Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(id,day,today.AddDays(day-8)).Status);
        Show();yield return null;Assert.IsTrue(Claim().interactable);yield return Capture("daily-faction-available");
        Claim().onClick.Invoke();yield return null;
        var saved=store.Reload();Assert.AreEqual(1,saved.DailyGiftClaimedCount);
        Assert.AreEqual("naturalis",saved.LastDailyGift.Pouch.WorldId);Assert.AreEqual(5,saved.FreeBalance(PermanentCurrency.Saturncoins));
        var before=JsonUtility.ToJson(saved);var opening=ui.CanvasRoot.GetComponentsInChildren<CaseOpeningController>().Single();
        var art=ui.CanvasRoot.GetComponentsInChildren<CasePouchGraphic>().Single(g=>g.name=="Daily faction articulated case");
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/naturalis"),art.Artwork);Assert.IsTrue(art.HasAuthoredPoses);
        yield return Capture("daily-faction-opening");
        Show();yield return null;Assert.IsFalse(Claim().interactable);yield return Capture("daily-faction-claimed");
        var replay=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Daily faction gift");
        replay.onClick.Invoke();yield return null;Assert.AreEqual(before,JsonUtility.ToJson(store.Reload()));
        yield return Capture("daily-faction-reward");
        Show();yield return null;Assert.IsFalse(Claim().interactable);
    }

    [UnityTest] public IEnumerator SeventhDayUnlockIsUsableAfterReload() {
        yield return Open(540,960);DateTime today=DateTime.UtcNow.Date;
        for(int day=1;day<=6;day++)Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(id,day,today.AddDays(day-7)).Status);
        Show();yield return null;yield return Capture("day7-calendar");Claim().onClick.Invoke();yield return null;
        Assert.IsTrue(store.Reload().OwnsFirstWeekPlayground);Assert.IsTrue(ui.CanSelectTrophyBoard(CardTableTheme.FromMapId("classic")));
        ui.ShowMapSkins();yield return null;yield return Capture("day7-map-gallery");
        ui.SelectTableSkin(CardTableTheme.FromMapId("classic"));
        float until=Time.realtimeSinceStartup+10;while(ui.MapTransitionActive&&Time.realtimeSinceStartup<until)yield return null;
        Assert.AreEqual("classic",CardTableTheme.MapId(CardTableTheme.Current));
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        Assert.IsTrue(ui.CanSelectTrophyBoard(CardTableTheme.FromMapId("classic")));Assert.AreEqual("classic",CardTableTheme.MapId(CardTableTheme.Current));
        Show();yield return null;Assert.IsFalse(Claim().interactable);yield return Capture("day7-completed");
    }
}
