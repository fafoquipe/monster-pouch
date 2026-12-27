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
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Real scene, production Text meshes and disposable profile/view from the lobby suite.
public sealed class EronyaCountdownClockPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    LobbyRedesignPlayTests fixture;
    LocalGameUI ui;
    float originalScale;

    [SetUp] public void Setup()
    {
        originalScale=Time.timeScale;
        fixture=new LobbyRedesignPlayTests();
        fixture.Setup();
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            if(ui!=null && ui.Match.Paused) ui.Match.Pause(false);
            yield return fixture.Cleanup();
        }
        finally { Time.timeScale=originalScale; }
    }

    IEnumerator Load(bool legacy,int width,int height)
    {
        var type=typeof(LobbyRedesignPlayTests);
        yield return (IEnumerator)type.GetMethod("Load",Hidden).Invoke(fixture,new object[]{legacy});
        ui=(LocalGameUI)type.GetField("ui",Hidden).GetValue(fixture);
        ui.CloseModal();
        yield return (IEnumerator)type.GetMethod("Resize",Hidden).Invoke(fixture,new object[]{width,height});
    }

    RectTransform Row(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>()
        .Single(r=>r.name==name && r.gameObject.activeInHierarchy);

    static Rect Bounds(RectTransform row,RectTransform item,Vector3[] points)
    {
        var local=points.Select(p=>row.InverseTransformPoint(item.TransformPoint(p))).ToArray();
        return Rect.MinMaxRect(local.Min(p=>p.x),local.Min(p=>p.y),local.Max(p=>p.x),local.Max(p=>p.y));
    }

    // Check rendered triangles in one common coordinate space. Text.rect includes
    // the unused space on either side, precisely the gap this regression exposed.
    static Image Check(RectTransform row,Text text,bool trailing=false)
    {
        Canvas.ForceUpdateCanvases();
        var image=row.Find("Clock face").GetComponent<Image>();
        Assert.IsTrue(image.isActiveAndEnabled);
        Assert.IsFalse(image.raycastTarget || text.raycastTarget);
        Assert.IsTrue(image.preserveAspect);
        Assert.IsNotNull(image.sprite);
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/Lobby/eronya-alarm-clock"),image.sprite);
        Assert.LessOrEqual(image.sprite.texture.width,256);
        Assert.AreEqual(1,text.cachedTextGenerator.lineCount,text.text);
        var mesh=text.canvasRenderer.GetMesh();
        Assert.IsNotNull(mesh);
        var vertices=mesh.vertices;
        var indices=mesh.triangles;
        var visible=new System.Collections.Generic.List<Vector3>();
        for(int i=0;i<indices.Length;i+=3)
        {
            var a=vertices[indices[i]];
            var b=vertices[indices[i+1]];
            var c=vertices[indices[i+2]];
            if(Vector3.Cross(b-a,c-a).sqrMagnitude<.0001f) continue;
            visible.Add(a);visible.Add(b);visible.Add(c);
        }
        Assert.GreaterOrEqual(visible.Count,6*text.text.Count(c=>!char.IsWhiteSpace(c)),text.text);
        var glyphs=Bounds(row,text.rectTransform,visible.ToArray());
        var corners=new Vector3[4];
        image.rectTransform.GetLocalCorners(corners);
        var face=Bounds(row,image.rectTransform,corners);
        float gap=trailing ? face.xMin-glyphs.xMax : glyphs.xMin-face.xMax;
        Assert.That(gap,Is.InRange(.05f,5f),text.text);
        Assert.That(face.center.y,Is.EqualTo(glyphs.center.y).Within(3f),text.text);
        Assert.GreaterOrEqual(face.xMin,row.rect.xMin-.1f);
        Assert.LessOrEqual(face.xMax,row.rect.xMax+.5f);
        Assert.GreaterOrEqual(face.yMin,row.rect.yMin-.1f);
        Assert.LessOrEqual(face.yMax,row.rect.yMax+.1f);
        if(!trailing)
        {
            Assert.LessOrEqual(glyphs.xMax,row.rect.xMax+.1f);
            Assert.That((face.xMin+glyphs.xMax)*.5f,Is.EqualTo(row.rect.center.x).Within(3f),text.text);
        }
        return image;
    }

    static IEnumerator Capture(string name)
    {
        string directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrWhiteSpace(directory)) yield break;
        Directory.CreateDirectory(directory);
        string path=Path.Combine(directory,"qa16-clock-"+name+".png");
        var previous=File.GetLastWriteTimeUtc(path);
        Canvas.ForceUpdateCanvases();
        ScreenCapture.CaptureScreenshot(path);
        for(int frame=0;frame<150;frame++)
        {
            yield return null;
            if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)>previous&&new FileInfo(path).Length>1024) yield break;
        }
        Assert.Fail("Missing native clock capture "+path);
    }

    [UnityTest] public IEnumerator ChallengeFollowsBothLanguagesAndChangingDayWidths()
    {
        yield return Load(true,1080,2400);
        foreach(bool es in new[]{true,false})
        {
            GameText.SetLanguage(es);
            typeof(LocalGameUI).GetField("menuPage",Hidden).SetValue(ui,"challenges");
            ui.RenderPage();
            yield return null;yield return null;
            var row=Row("Challenge countdown");
            var text=row.Find("Time remaining").GetComponent<Text>();
            string active=es?"Termina en ":"Ends in ";
            string upcoming=es?"Próximo desafío: ":"Next challenge: ";
            Assert.IsTrue(text.text.StartsWith(active)||text.text.StartsWith(upcoming),text.text);
            var clock=Check(row,text);
            yield return Capture(es?"challenge-es":"challenge-en");
            string saved=text.text;
            text.text=active+EconomyCountdownFormat.DaysHours(TimeSpan.Zero);
            Assert.AreSame(clock,Check(row,text));
            float shortX=clock.rectTransform.anchoredPosition.x;
            text.text=upcoming+EconomyCountdownFormat.DaysHours(new TimeSpan(123,23,59,59));
            Assert.AreSame(clock,Check(row,text));
            Assert.Less(clock.rectTransform.anchoredPosition.x,shortX-10);
            text.text=saved;
        }
    }

    [UnityTest] public IEnumerator DailyGiftAndCaseRoomUseTheSameCompactArtwork()
    {
        var store=(LocalGuestProfileStore)typeof(LobbyRedesignPlayTests).GetProperty("Store",Hidden).GetValue(fixture);
        store.OpenOrCreate(false);
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try
        {
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(config,"cael"));
            foreach(string module in new[]{GuestTutorialModules.FirstContact,GuestTutorialModules.SimpleCombat})
                Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(module,config));
        }
        finally { Object.Destroy(config); }
        yield return Load(false,540,960);
        foreach(bool es in new[]{true,false})
        {
            GameText.SetLanguage(es);
            foreach(bool gift in new[]{true,false})
            {
                ui.CloseModal();
                typeof(LocalGameUI).GetMethod(gift?"ShowLobbyDailyGift":"ShowPouchRoom",Hidden).Invoke(ui,null);
                yield return null;yield return null;
                var row=Row(gift?"Daily gift countdown":"Pouch room daily countdown");
                var text=row.Find("Time remaining").GetComponent<Text>();
                StringAssert.Contains("h ",text.text);
                StringAssert.EndsWith("s",text.text);
                Check(row,text);
                yield return Capture((gift?"gift-":"cases-")+(es?"es":"en"));
            }
        }
    }

    [UnityTest] public IEnumerator AlarmTracksSecondsAndPauseAndStaysSingleAndRedInFrenzy()
    {
        yield return Load(true,540,960);
        var match=ui.Match;
        Assert.AreNotSame(Resources.Load<MatchConfig>("MonsterPouch/MatchConfig"),match.Config);
        match.Config.Frenzy.Enabled=true;
        match.Config.Frenzy.DurationSeconds=5;
        Assert.IsTrue(match.StartMatch("alveyr",new[]{"palista"},10429,"naturalis","naturalis"),match.Notice);
        yield return null;yield return null;
        float deadline=Time.realtimeSinceStartup+40;
        while((ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking||match.RoundIntroductionPending)
            && Time.realtimeSinceStartup<deadline) yield return null;
        Assert.AreEqual(MatchPhase.Preparation,match.Phase);
        var row=Row("Clock");
        var digits=row.GetComponentInChildren<Text>();
        var face=Check(row,digits,true);
        match.Advance(match.Remaining-9.87f);
        yield return null;yield return null;
        Assert.AreEqual("10",digits.text);
        Assert.AreSame(face,Check(row,digits,true));
        Assert.AreEqual(Vector3.one,face.transform.localScale);
        Assert.Greater(digits.color.r,digits.color.g);
        var hand=face.transform.Find("Minute hand");
        var rotation=hand.localRotation;
        var pulse=face.transform.localRotation;
        match.Pause(true);
        match.Advance(1);
        yield return null;yield return null;
        // Pause can rebuild the page. Inspect the visible clock in each state.
        row=Row("Clock");
        digits=row.GetComponentInChildren<Text>();
        face=Check(row,digits,true);
        hand=face.transform.Find("Minute hand");
        Assert.AreEqual("10",digits.text);
        Assert.AreEqual(rotation,hand.localRotation);
        Assert.AreEqual(pulse,face.transform.localRotation);
        match.Pause(false);
        match.Advance(1);
        yield return null;yield return null;
        row=Row("Clock");
        digits=row.GetComponentInChildren<Text>();
        face=Check(row,digits,true);
        hand=face.transform.Find("Minute hand");
        Assert.AreEqual("9",digits.text);
        Assert.That(Quaternion.Angle(rotation,hand.localRotation),Is.EqualTo(6).Within(.1f));
        Assert.AreEqual(Quaternion.identity,face.transform.localRotation);
        yield return Capture("alarm");

        // Same deterministic eight-second round used by FrenzyFieldPlayTests.
        match.Ready();
        Assert.AreEqual(MatchPhase.Combat,match.Phase);
        typeof(CombatSimulation).GetProperty("TimeoutTickLimit",Hidden).SetValue(match.Simulation,80);
        match.Advance(2.91f);
        yield return null;yield return null;
        row=Row("Clock");
        Check(row,row.GetComponentInChildren<Text>(),true);
        yield return Capture("combat");
        match.Advance(.40f);
        yield return null;yield return null;
        Assert.IsTrue(match.Simulation.Frenzy.IsActive);
        row=Row("Clock");
        Assert.IsNull(row.Find("Frenzy clock"));
        digits=row.GetComponentsInChildren<Text>().Single();
        Assert.AreEqual("5",digits.text);
        Assert.Greater(digits.color.r,2*digits.color.g);
        face=Check(row,digits,true);
        Assert.AreEqual(Vector3.one,face.transform.localScale);
        Assert.AreEqual(Quaternion.identity,face.transform.localRotation);
        var frame=face.rectTransform.rect.size;
        Assert.AreEqual(frame.x,frame.y,.01f);
        match.Advance(.3f);
        yield return null;yield return null;
        Assert.AreSame(face,Check(row,digits,true));
        Assert.AreEqual(frame,face.rectTransform.rect.size);
        yield return Capture("frenzy");
    }
}
