using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Real scene and production UI, with the existing disposable-account fixture.
public sealed class EconomyCalendarNativePlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    LobbyRedesignPlayTests fixture;
    LocalGameUI ui;
    object Field(string name)=>typeof(LobbyRedesignPlayTests).GetField(name,Hidden).GetValue(fixture);
    object Call(string name,params object[] args)=>typeof(LocalGameUI).GetMethod(name,Hidden).Invoke(ui,args);
    [SetUp]public void Setup(){fixture=new LobbyRedesignPlayTests();fixture.Setup();}
    [UnityTearDown]public IEnumerator Cleanup()
    {
        if(fixture!=null)yield return fixture.Cleanup();
    }
    [UnityTest]public IEnumerator ClaimedWelcomeKeepsAmountsAndCountdownOnBothPortraitSizes()
    {
        var fixtureStore=(LocalGuestProfileStore)typeof(LobbyRedesignPlayTests).GetProperty("Store",Hidden).GetValue(fixture);
        fixtureStore.OpenOrCreate(false);
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try {
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,fixtureStore.ChooseStarter(config,"cael"));
            foreach(string module in new[]{GuestTutorialModules.FirstContact,GuestTutorialModules.SimpleCombat})
                Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,fixtureStore.CompleteTutorialModule(module));
        } finally {Object.Destroy(config);}
        yield return (IEnumerator)typeof(LobbyRedesignPlayTests).GetMethod("Load",Hidden).Invoke(fixture,new object[]{false});
        ui=(LocalGameUI)Field("ui");
        var store=(LocalGuestProfileStore)typeof(LobbyRedesignPlayTests).GetProperty("Store",Hidden).GetValue(fixture);
        store.ClaimTutorialPouch(ui.Match.Config,(GuestPouchRoomConfiguration)Call("PouchRoomConfiguration"));
        store.OpenTutorialPouch(ui.Match.Config);
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.ProgressionCollection,ui.Match.Config));
        string id=store.Reload().ProfileId;
        DateTime first=DateTime.UtcNow.Date.AddDays(-5).AddMinutes(1);
        yield return (IEnumerator)typeof(LobbyRedesignPlayTests).GetMethod("Resize",Hidden).Invoke(fixture,new object[]{540,960});
        for(int day=1;day<=6;day++)
        {
            var result=store.ClaimFirstWeek(ui.Match.Config,id,day,first.AddDays(day-1));
            Assert.AreEqual(GuestFirstWeekStatus.Claimed,result.Status);
            typeof(LocalGameUI).GetField("guestProfile",Hidden).SetValue(ui,store.Reload());
            Assert.DoesNotThrow(()=>Call("ShowLobbyDailyGift"),"Reopening claimed day "+day);
            yield return null;yield return null;
            var texts=ui.CanvasRoot.GetComponentsInChildren<Text>(true).Where(t=>t.gameObject.activeInHierarchy).Select(t=>t.text).ToArray();
            Assert.IsTrue(texts.Contains("500"));Assert.IsTrue(texts.Contains("1500"));
            if(day>=3)Assert.GreaterOrEqual(texts.Count(t=>t=="1000"),2,"Day 3 must show both committed currencies after native reload.");
        }
        string before=File.ReadAllText(Path.Combine((string)typeof(LobbyRedesignPlayTests).GetProperty("GuestDirectory",Hidden).GetValue(fixture),"guest-profile.json"));
        foreach(var size in new[]{new Vector2Int(540,960),new Vector2Int(1080,2400)})
        {
            yield return (IEnumerator)typeof(LobbyRedesignPlayTests).GetMethod("Resize",Hidden).Invoke(fixture,new object[]{size.x,size.y});
            Call("UpdateLayout");Call("ShowLobbyDailyGift");
            yield return null;yield return null;Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
            var texts=ui.CanvasRoot.GetComponentsInChildren<Text>(true).Where(t=>t.gameObject.activeInHierarchy).ToArray();
            Assert.IsTrue(texts.Any(t=>t.text.Contains("h ")&&t.text.Contains("m ")),"Visible time remaining is required.");
            var button=ui.CanvasRoot.GetComponentsInChildren<Button>(true).Single(b=>b.name=="Claim daily gift"&&b.gameObject.activeInHierarchy);
            Assert.IsFalse(button.interactable,"Today's claimed reward must not be claimable again.");
            var corners=new Vector3[4];button.GetComponent<RectTransform>().GetWorldCorners(corners);
            Assert.GreaterOrEqual(corners[0].y,0);Assert.LessOrEqual(corners[2].y,Screen.height);
            string folder=Path.GetFullPath(Path.Combine("Logs","local-validation","economy-20261202"));Directory.CreateDirectory(folder);
            var frame=ScreenCapture.CaptureScreenshotAsTexture();
            try{Assert.AreEqual(size.x,frame.width);Assert.AreEqual(size.y,frame.height);File.WriteAllBytes(Path.Combine(folder,"welcome-clock-"+size.x+"x"+size.y+".png"),frame.EncodeToPNG());}
            finally{Object.Destroy(frame);}
        }
        Assert.AreEqual(before,File.ReadAllText(Path.Combine((string)typeof(LobbyRedesignPlayTests).GetProperty("GuestDirectory",Hidden).GetValue(fixture),"guest-profile.json")),"Opening/resizing timers must not grant a reward.");
    }
}
