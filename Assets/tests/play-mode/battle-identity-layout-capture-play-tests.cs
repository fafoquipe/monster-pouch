using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Real scene/HUD, temporary account and no network connection or persistent rewards.
// Root runs this after integrating both common-HUD payloads; the board stays unchanged.
public sealed class BattleIdentityLayoutCapturePlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    const string NameKey="monster-pouch.player-name";
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    string folder,oldName,profilePath,profileBefore;
    bool hadName,oldSpanish;
    float oldTimeScale;
    readonly StringBuilder report=new StringBuilder();

    [SetUp] public void Setup()
    {
        report.Clear();
        hadName=PlayerPrefs.HasKey(NameKey);oldName=PlayerPrefs.GetString(NameKey);
        oldSpanish=GameText.Spanish;oldTimeScale=Time.timeScale;
        account=new EronyaMapTestAccount(0);
        PlayerPrefs.SetString(NameKey,"Fafo");GameText.SetLanguage(true);
        string guest=(string)typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        profilePath=Path.Combine(guest,"guest-profile.json");
        folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_IDENTITY_CAPTURES");
        if(string.IsNullOrWhiteSpace(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","hud-nombres-visibles-20261126");
        folder=Path.GetFullPath(folder);Directory.CreateDirectory(folder);
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            if(ui!=null){ui.CloseModal();ui.Match.Menu();}
            account?.Dispose();account=null;
        }
        finally
        {
            if(hadName)PlayerPrefs.SetString(NameKey,oldName);else PlayerPrefs.DeleteKey(NameKey);
            GameText.SetLanguage(oldSpanish);PlayerPrefs.Save();Time.timeScale=oldTimeScale;
            view?.RestoreSelection();
            if(folder!=null)File.WriteAllText(Path.Combine(folder,TestContext.CurrentContext.Test.Name+".txt"),report.ToString());
            if(folder!=null)Debug.Log("Battle identity HUD capture report: "+folder);
        }
        yield return null;
        if(view!=null)yield return view.WaitForRestoration();
    }

    [UnityTest,Timeout(300000)] public IEnumerator RealHudAt540x960()=>Run(540,960);
    [UnityTest,Timeout(300000)] public IEnumerator RealHudAt1080x2400()=>Run(1080,2400);
    [UnityTest,Timeout(300000)] public IEnumerator RealHudAt1536x2048Tablet()=>Run(1536,2048);

    IEnumerator Run(int width,int height)
    {
        Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType);
        view=new InteractionCaptureGameView();yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        float deadline=Time.realtimeSinceStartup+30;
        do {yield return null;ui=Object.FindFirstObjectByType<LocalGameUI>();}
        while((ui==null||ui.Match==null||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<deadline);
        Assert.IsNotNull(ui);Assert.IsNotNull(ui.Match);Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        ui.Match.enabled=false;ui.CloseModal();profileBefore=File.ReadAllText(profilePath);
        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"atori"},261126,"classic","classic"),ui.Match.Notice);
        yield return Settled();
        AssertLayout(false,0,0);
        yield return Capture(width,height,"offline-preparation-zero");

        Invoke("ToggleBankContents");yield return Settled();Assert.IsTrue(ui.BankExpanded);AssertLayout(false,0,0);
        yield return Capture(width,height,"offline-preparation-bank-open");
        Invoke("CloseBankContents");yield return Settled();

        // Play real completed rounds: local wins 1 and 3, rival wins 2.
        // Never mutate score properties or fabricate a round number for a capture.
        FinishRoundAndContinue(ui.Match.LocalSide);FinishRoundAndContinue(ui.Match.RivalSide);
        FinishRoundAndContinue(ui.Match.LocalSide);
        Assert.AreEqual(1,ui.Match.WonRoundAt(ui.Match.LocalSide,0).RoundNumber);
        Assert.AreEqual(3,ui.Match.WonRoundAt(ui.Match.LocalSide,1).RoundNumber);
        ui.Match.Ready();Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase);
        yield return Settled();AssertLayout(false,2,1);
        yield return Capture(width,height,"offline-combat-medals-rounds-1-and-3");
        float remainingBeforePause=ui.Match.Remaining;
        TouchPause();Assert.IsTrue(ui.Match.Paused);Assert.AreEqual(0,Time.timeScale);
        ui.CloseModal();ui.Match.Pause(false);yield return Settled();
        Assert.AreEqual(2,ui.Match.PlayerWins);Assert.AreEqual(1,ui.Match.BotWins);
        Assert.AreEqual(remainingBeforePause,ui.Match.Remaining,.001f,"Rendering and pausing must not advance the disabled match.");

        ui.Match.Menu();
        PlayerPrefs.SetString(NameKey,"WWWWWWWWWWWWWWWWWWWW");
        Assert.IsTrue(ui.Match.StartOnlineMatch(BoardSide.Red,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},261127));
        SetRivalName("Águila WWWWWWWWWWWWWW");
        FinishRoundAndContinue(ui.Match.RivalSide);FinishRoundAndContinue(ui.Match.LocalSide);
        FinishRoundAndContinue(ui.Match.RivalSide);ui.Match.SetOpponentReady(true);
        Assert.AreEqual(BoardSide.Red,ui.Match.LocalSide);
        Assert.AreEqual(2,ui.Match.WonRoundAt(ui.Match.LocalSide,0).RoundNumber);
        Assert.AreEqual(3,ui.Match.WonRoundAt(ui.Match.RivalSide,1).RoundNumber);
        ui.RenderPage();yield return Settled();AssertLayout(true,1,2);AssertLongNames();
        yield return Capture(width,height,"online-preparation-long-names");
        ui.Match.SetReady(true);
        Assert.IsTrue(ui.Match.RevealOpponent(new PreparationCommand[0],ui.Match.Round));
        Assert.IsTrue(ui.Match.StartOnlineCombat(ui.Match.Round));
        yield return Settled();AssertLayout(true,1,2);AssertLongNames();
        yield return Capture(width,height,"online-combat-long-names");
        ui.Match.Pause(true);Invoke("ShowPause");
        Assert.IsFalse(ui.Match.Paused);Assert.AreEqual(1,Time.timeScale);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Transform>(true).Any(t=>t.gameObject.activeInHierarchy&&
            (t.name=="Battle pause"||t.name=="Pause"||t.name=="VOLVER AL MENÚ")));
        // A local online simulation has no server reward receipt. This final
        // series exercises the actual round-3 trophy without granting XP/cases.
        ui.Match.Menu();PlayerPrefs.SetString(NameKey,"Fafo");
        Assert.IsTrue(ui.Match.StartOnlineMatch(BoardSide.Red,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},261128));
        SetRivalName("Rival");
        FinishRoundAndContinue(ui.Match.LocalSide);FinishRoundAndContinue(ui.Match.LocalSide);
        FinishRoundAndContinue(ui.Match.LocalSide,false);
        float contact=ui.Match.RoundStampStartTime+ui.Match.Config.RoundUI.StampDuration*LocalGameUI.RoundStampContactProgress;
        ui.Match.Advance(contact+.05f);ui.RenderPage();yield return Settled();AssertLayout(true,3,0);
        Assert.AreEqual(3,ui.Match.Round);
        var final=Node("Player round HUD").GetComponentsInChildren<RoundMedalGraphic>(true)[2];
        Assert.IsTrue(final.WonMatch);Assert.AreEqual(3,final.RoundNumber);
        Assert.IsFalse(final.transform.Find("Round number").gameObject.activeSelf,"The final trophy has no text.");
        yield return Capture(width,height,"online-round-3-final-trophy");
        Assert.AreEqual(profileBefore,File.ReadAllText(profilePath),"HUD fixtures must not change profile, trophies or inventory.");
        LogAssert.NoUnexpectedReceived();
    }

    IEnumerator Settled()
    {
        yield return null;yield return null;
        float deadline=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        // Allow the real page entrance and camera presentation to finish.
        yield return new WaitForSecondsRealtime(.6f);Canvas.ForceUpdateCanvases();
    }

    void FinishRoundAndContinue(BoardSide winner,bool continueToNextRound=true)
    {
        var match=ui.Match;match.Ready();
        if(match.IsOnline)
        {
            match.SetOpponentReady(true);
            Assert.IsTrue(match.RevealOpponent(Array.Empty<PreparationCommand>(),match.Round));
            Assert.IsTrue(match.StartOnlineCombat(match.Round));
        }
        Assert.AreEqual(MatchPhase.Combat,match.Phase);
        foreach(var actor in match.Actors.Values.Where(a=>a.RoundSide!=winner).ToArray())
            actor.ApplyDamage(actor.CurrentHealth+999);
        match.Advance(.1f);Assert.AreEqual(winner,match.LastRoundWinner);
        if(!continueToNextRound){Assert.AreEqual(MatchPhase.MatchResult,match.Phase);return;}
        Assert.AreEqual(MatchPhase.RoundResult,match.Phase,"This capture must not complete a match or award profile rewards.");
        if(match.IsOnline)Assert.IsTrue(match.NextOnlineRound(match.Round));else match.NextRound();
        Assert.AreEqual(MatchPhase.Preparation,match.Phase);
    }

    void SetRivalName(string value)
    {
        var online=(OnlineRoom)typeof(LocalGameUI).GetField("online",Hidden).GetValue(ui);
        Assert.IsNotNull(online);
        var field=typeof(OnlineRoom).GetField("opponent",Hidden);
        object packet=Activator.CreateInstance(field.FieldType,true);
        field.FieldType.GetField("playerName").SetValue(packet,value);
        field.FieldType.GetField("monster").SetValue(packet,"popow");
        field.SetValue(online,packet); // Public handshake data only; no live service.
    }

    void AssertLayout(bool online,int localWins,int rivalWins)
    {
        Canvas.ForceUpdateCanvases();
        Assert.IsNull(Optional("Eronya tiebreak token"),"The tiebreak token label was removed from the HUD.");
        Rect safe=Screen.safeArea;
        var scenery=(Camera)typeof(LocalGameUI).GetField("sceneryCamera",Hidden).GetValue(ui);
        Rect aperture=Rect.MinMaxRect(Mathf.Max(safe.xMin,scenery.pixelRect.xMin),safe.yMin,
            Mathf.Min(safe.xMax,scenery.pixelRect.xMax),safe.yMax);
        Rect board=BoardPixels();
        float canvasScale=ui.CanvasRoot.GetComponentInParent<Canvas>().scaleFactor;
        bool compact=safe.height/canvasScale<1080;
        float identityScale=compact?.72f:(ui.Match.Phase==MatchPhase.Preparation?.8f:1f);
        report.AppendLine("board="+board+";compact="+compact+";identityScale="+identityScale);
        foreach(bool local in new[]{false,true})
        {
            var root=Node(local?"Player round HUD":"Enemy round HUD");
            var portrait=(RectTransform)root.Find("Hero portrait");
            var label=root.Find("Player name").GetComponent<Text>();
            Rect face=Pixels(portrait),name=Pixels(label.rectTransform);
            float scale=face.width/76f;
            AssertInside(aperture,Pixels(root),root.name);
            Assert.AreEqual(new Vector2(232,76),root.rect.size);
            Assert.AreEqual(identityScale,root.localScale.x,.001f,"Both identities use the same scale.");
            Assert.AreEqual(new Vector2(76,76),portrait.rect.size);
            Assert.IsNotNull(portrait.GetComponent<LobbyControlFace>());
            Assert.AreEqual(new Vector2(64,64),((RectTransform)portrait.Find("Profile artwork")).rect.size);
            Assert.AreEqual(face.xMax+8*scale,name.xMin,.6f);
            Assert.AreEqual(face.yMin,name.yMin,.6f,"Name and avatar share their lower edge.");
            Assert.IsFalse(face.Overlaps(board),root.name+" avatar overlaps playable cells.");
            if(!local)
                Assert.AreEqual(safe.yMax-(compact?2:12)*canvasScale,face.yMax,.6f,"Rival follows the safe top.");
            Assert.AreEqual(FontStyle.Bold,label.fontStyle);
            label.cachedTextGenerator.Populate(label.text,label.GetGenerationSettings(label.rectTransform.rect.size));
            Assert.Greater(label.cachedTextGenerator.vertexCount,4,"The name must generate visible glyphs, including at fractional canvas scales.");
            Assert.That(label.fontSize,Is.InRange(24,32));
            Assert.AreEqual(Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold"),label.font);
            Assert.IsFalse(label.supportRichText);Assert.IsFalse(label.resizeTextForBestFit);
            Assert.LessOrEqual(label.preferredWidth,label.rectTransform.rect.width+.5f,"Name must fit as one line.");
            // Overflow is deliberate: validate the drawn glyphs, not the font's line box.
            Assert.AreEqual(VerticalWrapMode.Overflow,label.verticalOverflow);
            Rect glyphs=RenderedTextPixels(label);
            AssertInside(aperture,glyphs,root.name+" visible name");
            Assert.IsFalse(glyphs.Overlaps(board),root.name+" drawn name overlaps playable cells.");
            Assert.IsFalse(glyphs.Overlaps(face),root.name+" drawn name overlaps avatar.");
            Assert.IsFalse(name.Overlaps(board),root.name+" name overlaps playable cells.");
            Assert.IsEmpty(root.GetComponentsInChildren<RoundFlagIcon>(true),"Only the separate result presentation retains the old flag.");
            var medals=root.GetComponentsInChildren<RoundMedalGraphic>(true);
            Assert.AreEqual(ui.Match.WinsToWin,medals.Length);
            int expectedWins=local?localWins:rivalWins;
            Assert.AreEqual(expectedWins,medals.Count(m=>m.Won));
            float previousRight=face.xMax;
            for(int i=0;i<medals.Length;i++)
            {
                var medal=medals[i];Rect medalRect=Pixels(medal.rectTransform);
                var won=ui.Match.WonRoundAt(local?ui.Match.LocalSide:ui.Match.RivalSide,i);
                Assert.IsTrue(medal.gameObject.activeInHierarchy,"Empty impressions remain visible.");
                Assert.AreEqual(i<expectedWins?won.RoundNumber:0,medal.RoundNumber);
                Assert.AreEqual(i<expectedWins&&won.WonMatch,medal.WonMatch);
                Assert.AreEqual(new Vector2(30,38),medal.rectTransform.rect.size);
                Assert.IsFalse(medal.raycastTarget);
                Assert.Greater(medalRect.xMin,previousRight);previousRight=medalRect.xMax;
                Assert.AreEqual(face.yMax+(local?2*scale:0),medalRect.yMax,.6f);
                Assert.AreEqual(name.yMax+(local?4:2)*scale,medalRect.yMin,.6f,"Both rows sit above the name.");
                Assert.IsFalse(medalRect.Overlaps(glyphs),"Rendered name must clear the medals.");
                Assert.IsFalse(medalRect.Overlaps(name));AssertInside(aperture,medalRect,"Round medal");
            }
            foreach(string controlName in new[]{"Clock","Round label","Eronya tiebreak token","Battle pause","Battle resources","LISTO","Reroll"})
            {
                var control=Optional(controlName);if(control==null)continue;
                Assert.IsFalse(name.Overlaps(Pixels(control)),root.name+" name overlaps "+controlName);
                Assert.IsFalse(face.Overlaps(Pixels(control)),root.name+" avatar overlaps "+controlName);
            }
            if(ui.Match.Phase==MatchPhase.Preparation)
            {
                foreach(var control in ui.CanvasRoot.GetComponentsInChildren<RectTransform>())
                {
                    if(!control.gameObject.activeInHierarchy)continue;
                    bool isBrief=control.name=="Brief body"||control.name=="Brief lid"||control.name=="Offer price"||control.name=="Bench drop"||control.name=="Bank contents";
                    if(!isBrief)continue;
                    Assert.IsFalse(name.Overlaps(Pixels(control)),root.name+" name is hidden by "+control.name);
                    Assert.IsFalse(face.Overlaps(Pixels(control)),root.name+" avatar overlaps "+control.name);
                }
            }
            report.AppendLine(root.name+";name="+label.text+";size="+label.fontSize+";rect="+name+";medals="+medals.Count(m=>m.Won));
        }
        Assert.AreEqual(Pixels(Node("Round label")).xMax,Pixels(Node("Clock")).xMax,.6f,"Round and clock share their right edge.");
        Assert.GreaterOrEqual(Pixels(Node("Round label")).yMin,Pixels(Node("Clock")).yMax-.6f,"Round is above the clock.");
        var headerControls=new[]{"Clock","Round label","Eronya tiebreak token"}
            .Select(Optional).Where(r=>r!=null).ToArray();
        foreach(var control in headerControls)
        {
            Rect bounds=Pixels(control);AssertInside(aperture,bounds,control.name);
            Assert.IsFalse(bounds.Overlaps(board),control.name+" overlaps playable cells.");
            if(compact)Assert.GreaterOrEqual(bounds.yMin,safe.yMax-57*canvasScale,
                control.name+" must clear the existing compact corner ornament (top around 58).");
            foreach(var other in headerControls)
                if(control!=other)Assert.IsFalse(bounds.Overlaps(Pixels(other)),control.name+" overlaps "+other.name);
            var text=control.GetComponent<Text>();
            if(text!=null)Assert.LessOrEqual(text.preferredWidth,control.rect.width+.5f,control.name+" must fit one line.");
        }
        if(compact)Assert.GreaterOrEqual(Pixels(Node("Enemy round HUD")).yMin,safe.yMax-57*canvasScale,
            "Rival identity must clear the existing compact corner ornament.");
        var pause=Optional("Battle pause");Assert.AreEqual(!online,pause!=null);
        if(pause!=null)
        {
            Rect face=Pixels((RectTransform)pause.Find("Button face"));
            float scale=ui.CanvasRoot.GetComponentInParent<Canvas>().scaleFactor;
            Assert.AreEqual(safe.yMax-12*scale,face.yMax,.6f,"Pause follows the safe top.");
            AssertInside(aperture,Pixels(pause),"Pause touch target");
            foreach(var control in headerControls)
                Assert.IsFalse(Pixels(pause).Overlaps(Pixels(control)),control.name+" overlaps the pause hit target.");
            Assert.IsFalse(face.Overlaps(board));
            Assert.AreEqual(Node("Enemy round HUD").parent.parent,pause.parent,"Pause keeps its result-overlay sibling order.");
        }
    }

    void AssertLongNames()
    {
        foreach(string name in new[]{"Player round HUD","Enemy round HUD"})
        {
            var label=Node(name).Find("Player name").GetComponent<Text>();
            Assert.AreEqual(24,label.fontSize);Assert.IsTrue(label.text.EndsWith("…"),label.text);
        }
    }

    void TouchPause()
    {
        var button=Node("Battle pause").GetComponent<Button>();
        Rect face=Pixels((RectTransform)button.transform.Find("Button face"));
        var pointer=new PointerEventData(EventSystem.current){position=face.center,button=PointerEventData.InputButton.Left};
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);
        Assert.IsNotEmpty(hits);Assert.AreSame(button,hits[0].gameObject.GetComponentInParent<Button>());
        ExecuteEvents.Execute(button.gameObject,pointer,ExecuteEvents.pointerClickHandler);
    }

    Rect BoardPixels()
    {
        var b=ui.Match.Mapper.GetComponent<CardTableArena>().BoardWorldBounds;
        var p=new[]{new Vector3(b.xMin,b.yMin),new Vector3(b.xMin,b.yMax),new Vector3(b.xMax,b.yMin),new Vector3(b.xMax,b.yMax)}
            .Select(ui.GameCamera.WorldToScreenPoint).ToArray();
        return Rect.MinMaxRect(p.Min(v=>v.x),p.Min(v=>v.y),p.Max(v=>v.x),p.Max(v=>v.y));
    }
    static void AssertInside(Rect outer,Rect inner,string name)
    {
        Assert.GreaterOrEqual(inner.xMin,outer.xMin-.6f,name);Assert.LessOrEqual(inner.xMax,outer.xMax+.6f,name);
        Assert.GreaterOrEqual(inner.yMin,outer.yMin-.6f,name);Assert.LessOrEqual(inner.yMax,outer.yMax+.6f,name);
    }
    static Rect RenderedTextPixels(Text label)
    {
        var mesh=label.canvasRenderer.GetMesh();
        Assert.IsNotNull(mesh,"The name must have a rendered mesh.");
        Assert.Greater(mesh.vertexCount,0,"The name must have rendered vertices.");
        var vertices=mesh.vertices.Select(label.transform.TransformPoint).ToArray();
        return Rect.MinMaxRect(vertices.Min(v=>v.x),vertices.Min(v=>v.y),vertices.Max(v=>v.x),vertices.Max(v=>v.y));
    }
    static Rect Pixels(RectTransform rect)
    {
        var c=new Vector3[4];rect.GetWorldCorners(c);
        return Rect.MinMaxRect(c[0].x,c[0].y,c[2].x,c[2].y);
    }
    void Invoke(string method)=>typeof(LocalGameUI).GetMethod(method,Hidden|BindingFlags.Public).Invoke(ui,null);
    RectTransform Optional(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().LastOrDefault(r=>r.name==name&&r.gameObject.activeInHierarchy);
    RectTransform Node(string name){var result=Optional(name);Assert.IsNotNull(result,name);return result;}

    IEnumerator Capture(int width,int height,string stage)
    {
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));
        string path=Path.Combine(folder,width+"x"+height+"-"+stage+".png");
        if(File.Exists(path))File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        for(int frame=0;frame<120;frame++){yield return null;if(frame>=3&&File.Exists(path)&&new FileInfo(path).Length>24)break;}
        Assert.IsTrue(File.Exists(path),path);byte[] png=File.ReadAllBytes(path);Assert.Greater(png.Length,24);
        int Size(int i)=>(png[i]<<24)|(png[i+1]<<16)|(png[i+2]<<8)|png[i+3];
        Assert.AreEqual(width,Size(16));Assert.AreEqual(height,Size(20));
        report.AppendLine("capture="+path+";safe="+Screen.safeArea);
    }
}
