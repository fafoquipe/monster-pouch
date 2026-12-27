using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Native views of normally generated offers; no injected bag contents or altered character scales.
public sealed class BriefOfferCornerNativeCapturePlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    string folder,profilePath,profileBefore;
    float oldTimeScale;
    bool oldSpanish;
    readonly StringBuilder report=new StringBuilder();

    [SetUp] public void Setup()
    {
        oldTimeScale=Time.timeScale;oldSpanish=GameText.Spanish;GameText.SetLanguage(true);
        account=new EronyaMapTestAccount(0);
        string guest=(string)typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        profilePath=Path.Combine(guest,"guest-profile.json");
        folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_BRIEF_CORNER_CAPTURES");
        if(string.IsNullOrWhiteSpace(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","brief-restaurar-tamano-coste-20261126");
        folder=Path.GetFullPath(folder);Directory.CreateDirectory(folder);
        report.Clear();
    }

    [UnityTearDown] public IEnumerator Restore()
    {
        try
        {
            if(ui!=null){ui.CancelPendingBriefTap();ui.CloseModal();ui.Match.Pause(false);ui.Match.Menu();}
        }
        finally
        {
            try{account?.Dispose();}
            finally
            {
                account=null;Time.timeScale=oldTimeScale;GameText.SetLanguage(oldSpanish);view?.RestoreSelection();
                if(folder!=null)File.WriteAllText(Path.Combine(folder,TestContext.CurrentContext.Test.Name+".txt"),report.ToString());
            }
        }
        yield return null;
        if(view!=null)yield return view.WaitForRestoration();
    }

    [UnityTest,Timeout(180000)] public IEnumerator NativeBriefOffersAt540x960()=>Run(540,960);
    [UnityTest,Timeout(180000)] public IEnumerator NativeBriefOffersAt1080x2400()=>Run(1080,2400);

    IEnumerator Run(int width,int height)
    {
        Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType);
        view=new InteractionCaptureGameView();yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        float deadline=Time.realtimeSinceStartup+30;
        do{yield return null;ui=Object.FindFirstObjectByType<LocalGameUI>();}
        while((ui==null||ui.Match==null||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<deadline);
        Assert.IsNotNull(ui);Assert.IsNotNull(ui.Match);Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        ui.Match.enabled=false;ui.CloseModal();profileBefore=File.ReadAllText(profilePath);
        foreach(string id in new[]{width==540?"golem-tectonico":"arboreo"})
        {
            ui.Match.Menu();
            string[] roster=width==540?new[]{id}:new[]{"flo","guarda-veterano","arboreo"};
            int seed=261126;
            if(width!=540)
            {
                // Find the reference trio through normal deterministic offer generation.
                bool found=false;
                for(int candidate=261126;candidate<261382;candidate++)
                {
                    var pouch=new PouchState(ui.Match.Config,candidate,"bugaloo",MonsterPouch.Gameplay.Board.BoardSide.Blue,roster);
                    pouch.BeginPreparation(1);
                    if(pouch.Offers.Select(o=>o.UnitId).SequenceEqual(roster)){seed=candidate;found=true;break;}
                }
                Assert.IsTrue(found,"A natural seed must reproduce Floru, Veldor and Brol in reference order.");
            }
            Assert.IsTrue(ui.Match.StartMatch("bugaloo",roster,seed,width==540?"classic":"naturalis",width==540?"classic":"naturalis"),ui.Match.Notice);
            ui.RenderPage();yield return Settled();
            yield return Capture(width,height,id);
            Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
            Assert.AreEqual(3,ui.Match.Player.Offers.Count(o=>o!=null));
            if(width==540)foreach(var offer in ui.Match.Player.Offers)Assert.AreEqual(id,offer.UnitId);
            CheckOffers();
        }
        Assert.AreEqual(profileBefore,File.ReadAllText(profilePath),"The visual fixture must preserve the temporary profile and grant no rewards.");
        LogAssert.NoUnexpectedReceived();
    }

    IEnumerator Settled()
    {
        yield return null;yield return null;
        float deadline=Time.realtimeSinceStartup+30;
        while((!ui.BriefReady||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(ui.BriefReady);Assert.IsFalse(ui.MapTransitionActive);Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        yield return new WaitForSecondsRealtime(.6f);Canvas.ForceUpdateCanvases();
    }

    void CheckOffers()
    {
        var contents=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Brief contents"&&r.gameObject.activeInHierarchy);
        float portraitHeight=(float)typeof(LocalGameUI).GetField("trayPortraitHeight",Hidden).GetValue(ui);
        for(int slot=0;slot<3;slot++)
        {
            string id=ui.Match.Player.Offers[slot].UnitId;
            var original=(Rect)typeof(LocalGameUI).GetMethod("BattleBriefPortraitBounds",Hidden).Invoke(ui,new object[]{id,new Rect(-2,0,148,portraitHeight),true});
            var card=(RectTransform)contents.Find("offer-"+slot);
            Assert.IsNotNull(card);Assert.IsNotNull(card.GetComponent<BriefOfferGesture>());
            Assert.That(card.rect.width,Is.EqualTo(144).Within(.01f));
            Assert.That(card.rect.height,Is.EqualTo(portraitHeight+48).Within(.01f),"Keep the existing touch/drag surface.");
            var figure=(RectTransform)card.Find("Art");
            var drawing=figure.GetComponentInChildren<LobbyFrameGraphic>();
            Assert.IsTrue(drawing.UsesIllustratedIdle);Assert.AreSame(PlayableMenuIdle.Illustration(id),drawing.CurrentSprite);
            Assert.That(figure.rect.width,Is.EqualTo(original.width).Within(.01f));
            Assert.That(figure.rect.height,Is.EqualTo(original.height).Within(.01f));
            Assert.AreEqual(Vector3.one,figure.localScale);Assert.AreEqual(Vector3.one,drawing.transform.localScale);
            Rect shown=DrawingPixels(drawing),touch=Pixels(card),cost=Pixels((RectTransform)card.Find("Offer price"));
            float scale=touch.width/144;
            // Centres are 159.96 logical points apart. The drawing keeps 4 points to each well boundary.
            Assert.GreaterOrEqual(shown.xMin,touch.xMin-4.1f*scale,id+" leaves the left compartment edge");
            Assert.LessOrEqual(shown.xMax,touch.xMax+4.1f*scale,id+" leaves the right compartment edge");
            Assert.That(cost.width,Is.EqualTo(54*scale).Within(.1f));
            Assert.That(cost.xMax,Is.EqualTo(touch.xMax).Within(.1f));
            Assert.That(shown.center.x,Is.EqualTo(touch.center.x).Within(.1f),"Restore the original centred drawing.");
            Assert.Greater(cost.center.x,shown.center.x);Assert.Less(cost.center.y,shown.center.y);
            Assert.That(cost.yMin,Is.EqualTo(touch.yMin).Within(.1f),"The price stays inside the bottom of the existing gesture area.");
            var ready=(RectTransform)((Button)typeof(LocalGameUI).GetField("readyButton",Hidden).GetValue(ui)).transform;
            Assert.IsNotNull(ready);Assert.GreaterOrEqual(cost.yMin,Pixels(ready).yMax,"The bottom price row clears Ready.");
            var label=card.Find("Offer price").GetComponentInChildren<Text>();
            Assert.AreEqual(ui.Match.Player.GetOfferCost(slot).ToString(),label.text);
            Assert.GreaterOrEqual(label.fontSize,21);
            AssertHit(card,cost.center);AssertHit(card,touch.center);
            report.AppendLine(id+" slot="+slot+" figure="+shown+" touch="+touch+" cost="+cost+" font="+label.fontSize);
        }
    }

    static void AssertHit(RectTransform card,Vector2 point)
    {
        var pointer=new PointerEventData(EventSystem.current){position=point,button=PointerEventData.InputButton.Left};
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(pointer,hits);Assert.IsNotEmpty(hits);
        Assert.AreSame(card.gameObject,ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject),"The figure and cost centres still address the existing offer gesture.");
    }
    static Rect Pixels(RectTransform rect)
    {
        var corners=new Vector3[4];rect.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
    }
    static Rect DrawingPixels(LobbyFrameGraphic drawing)
    {
        var bounds=drawing.VisibleDrawingBounds;
        var min=drawing.transform.TransformPoint(new Vector3(bounds.xMin,bounds.yMin));
        var max=drawing.transform.TransformPoint(new Vector3(bounds.xMax,bounds.yMax));
        return Rect.MinMaxRect(min.x,min.y,max.x,max.y);
    }
    IEnumerator Capture(int width,int height,string id)
    {
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));
        string path=Path.Combine(folder,width+"x"+height+"-"+id+".png");
        if(File.Exists(path))File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        for(int frame=0;frame<120;frame++){yield return null;if(frame>=3&&File.Exists(path)&&new FileInfo(path).Length>24)break;}
        Assert.IsTrue(File.Exists(path),path);byte[] png=File.ReadAllBytes(path);Assert.Greater(png.Length,24);
        int Size(int index)=>(png[index]<<24)|(png[index+1]<<16)|(png[index+2]<<8)|png[index+3];
        Assert.AreEqual(width,Size(16));Assert.AreEqual(height,Size(20));report.AppendLine("capture="+path);
    }
}
