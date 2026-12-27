using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Prepared in staging; only jefatura executes Unity. Insets are injected into the
// real runtime layout, then real screen-space corners/masks/raycasts are measured.
public sealed class LobbySafeEdgesPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    LocalGameUI ui;
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    bool playback;
    string evidence;

    [SetUp] public void Setup()
    {
        playback=LobbyAnimationDirector.PlaybackEnabled;LobbyAnimationDirector.PlaybackEnabled=false;
        account=new EronyaMapTestAccount(0);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}
        yield return null;
        account?.Dispose();LobbyAnimationDirector.PlaybackEnabled=playback;
        view?.RestoreSelection();yield return null;if(view!=null)yield return view.WaitForRestoration();
    }

    [UnityTest,Timeout(180000)] public IEnumerator Phone16x9(){yield return Exercise(540,960,new Rect(0,0,540,960));}
    [UnityTest,Timeout(180000)] public IEnumerator Phone19x5Notch(){yield return Exercise(393,852,new Rect(0,34,393,759));}
    [UnityTest,Timeout(180000)] public IEnumerator Phone20x9Notch(){yield return Exercise(1080,2400,new Rect(0,66,1080,2238));}
    [UnityTest,Timeout(180000)] public IEnumerator ShortPortraitAsymmetric(){yield return Exercise(720,960,new Rect(24,24,672,888));}
    [UnityTest,Timeout(180000)] public IEnumerator TabletPortrait(){yield return Exercise(768,1024,new Rect(0,20,768,984));}
    [UnityTest,Timeout(180000)] public IEnumerator LandscapeAsymmetricNotch(){yield return Exercise(1280,720,new Rect(80,24,1176,656));}

    IEnumerator Exercise(int width,int height,Rect safe)
    {
        view=new InteractionCaptureGameView();yield return view.Open(width,height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        typeof(LocalGameUI).GetMethod("ApplyViewportLayout",Hidden).Invoke(ui,new object[]{safe});
        ui.OpenHome();ui.RenderPage();yield return Settle();
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_LOBBY_SAFE_CAPTURES")??Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/lobby-safe-edges");
        evidence=Path.Combine(folder,DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+width+"x"+height);Directory.CreateDirectory(evidence);
        var screen=new Vector2(width,height);
        Rect fitted=PortraitViewport.Fit(screen,safe,out float scale);
        var originalRoot=Bounds(ui.CanvasRoot);var originalCamera=ui.GameCamera.pixelRect;
        var originalProjection=ui.GameCamera.projectionMatrix;
        AssertRect(fitted,originalRoot,1.1f,"unchanged fitted portrait");AssertRect(fitted,originalCamera,1.1f,"unchanged board camera");
        Assert.AreEqual(new Vector2(540,960),ui.CanvasRoot.sizeDelta);
        AssertHomeEdges(safe,scale);AssertDock(safe,scale);
        yield return Capture("home");

        // Reparenting into the taller mask must preserve every page corner Y.
        // Both committed directions and both cancellations exercise that origin.
        foreach(float direction in new[]{1f,-1f})
        {
            ui.OpenHome();yield return Settle();
            Rect pageBefore=Bounds(Find("Page"));Rect headerBefore=Bounds(Find("Lobby resource Earthkens"));
            float pixels=540*scale;
            Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(direction*pixels*.2f,0)));
            yield return null;Canvas.ForceUpdateCanvases();
            Assert.AreEqual(2,ui.MenuTab);AssertShift(pageBefore,Bounds(Find("Page")),direction*pixels*.2f);
            AssertShift(headerBefore,Bounds(Find("Lobby resource Earthkens")),direction*pixels*.2f);
            AssertTransitionOrigin(originalRoot);Assert.IsFalse(Find("Page").GetComponent<CanvasGroup>().blocksRaycasts);
            var visibleHeader=Find("Lobby resource Earthkens").GetComponentsInChildren<Graphic>().First(g=>g.name=="Slim button face");
            Assert.IsFalse(visibleHeader.canvasRenderer.cull,"Safe-edge controls must still render while partially visible during a swipe.");
            AssertNoButtonHit(Bounds(Find("Lobby settings")).center);
            ui.CancelMenuSwipe();yield return Settle();
            Assert.AreEqual(2,ui.MenuTab);AssertRect(pageBefore,Bounds(Find("Page")),.03f,"cancel restores global corners");
            AssertRect(headerBefore,Bounds(Find("Lobby resource Earthkens")),.03f,"cancel restores header corners");
            AssertHomeEdges(safe,scale);RaycastButton(Find("Lobby resource Earthkens"));

            Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(direction*pixels*.4f,0)));
            yield return null;Canvas.ForceUpdateCanvases();Assert.AreEqual(2,ui.MenuTab,"Held drag cannot select a tab.");
            AssertShift(pageBefore,Bounds(Find("Page")),direction*pixels*.4f);AssertTransitionOrigin(originalRoot);
            ui.EndMenuSwipe(new Vector2(direction*pixels*.4f,0));yield return Settle();
            Assert.AreEqual(direction>0?1:3,ui.MenuTab);AssertRect(pageBefore,Bounds(Find("Page")),.03f,"release restores page origin");
            AssertDock(safe,scale);AssertBoardUnchanged(originalRoot,originalCamera,originalProjection);
        }

        // All five tabs remain visible and available, including the private Plaza.
        foreach(int tab in new[]{0,1,2,3,4})
        {
            ui.NavigateMenu(tab);yield return Settle();Assert.AreEqual(tab,ui.MenuTab);
            AssertDock(safe,scale);AssertBoardUnchanged(originalRoot,originalCamera,originalProjection);
            RaycastButton(Find("Menu navigation").GetComponentsInChildren<Button>().First(b=>b.IsInteractable()).transform as RectTransform);
        }

        // A cancelled horizontal gesture must preserve the real shop list instance
        // and vertical position, without dispatching any inspect/purchase click.
        ui.NavigateMenu(0);yield return Settle();
        var scroll=Find("Page").GetComponentsInChildren<ScrollRect>().FirstOrDefault();Assert.IsNotNull(scroll,"Exercise the live shop scroll.");
        scroll.verticalNormalizedPosition=.37f;scroll.StopMovement();yield return null;
        Vector2 scrollBefore=scroll.content.anchoredPosition;
        Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(-540*scale*.2f,0)));yield return null;
        ui.CancelMenuSwipe();yield return Settle();
        Assert.AreSame(scroll,Find("Page").GetComponentsInChildren<ScrollRect>().First());
        Assert.Less(Vector2.Distance(scrollBefore,scroll.content.anchoredPosition),.05f);
        AssertBoardUnchanged(originalRoot,originalCamera,originalProjection);
        ui.OpenHome();yield return Settle();AssertHomeEdges(safe,scale);AssertDock(safe,scale);
        File.WriteAllText(Path.Combine(evidence,"geometry.txt"),"screen="+screen+"; safe="+safe+"; fitted="+fitted+"; scale="+scale+
            "; header="+Bounds(Find("Lobby resource Earthkens"))+"; dock="+Bounds(Find("Navigation"))+
            "; battle="+Bounds(Find("BATALLA"))+"; camera="+ui.GameCamera.pixelRect);
    }

    void AssertHomeEdges(Rect safe,float scale)
    {
        foreach(string name in new[]{"Lobby resource Earthkens","Lobby resource Sunkens","Lobby news","Lobby settings"})
        {
            var rect=Bounds(Find(name));AssertInsideSafe(rect,safe,name);
            Assert.AreEqual(10*scale,safe.yMax-rect.yMax,1,name+" top safe margin");
        }
        var mode=Bounds(Find("Selected battle mode"));var play=Bounds(Find("BATALLA"));var events=Bounds(Find("Locked event"));
        var dock=Bounds(Find("Navigation"));var hero=Find("Choose featured Monster");
        foreach(var pair in new[]{new KeyValuePair<string,Rect>("mode",mode),new KeyValuePair<string,Rect>("play",play),new KeyValuePair<string,Rect>("event",events),new KeyValuePair<string,Rect>("hero",Bounds(hero))})
            AssertInsideSafe(pair.Value,safe,pair.Key);
        Assert.AreEqual(8*scale,play.yMin-dock.yMax,1,"battle block gap above dock background");
        Assert.AreEqual(8*scale,mode.yMin-play.yMax,1,"mode and battle gap");
        Assert.Greater(mode.xMin,events.xMax);Assert.Greater(play.xMin,events.xMax);
        Assert.AreEqual(new Vector2(224,230),hero.sizeDelta,"Hero keeps its approved bounds.");
        foreach(var button in Find("Page").GetComponentsInChildren<Button>())
            if(button.name.StartsWith("Lobby ",StringComparison.Ordinal))Assert.IsFalse(Bounds((RectTransform)button.transform).Overlaps(Bounds(hero)),button.name+" clears the hero");
        var shadow=Bounds(Find("Home pedestal ground shadow"));Assert.Greater(shadow.yMin,mode.yMax,"Pedestal remains above battle controls.");
        foreach(var tab in Find("Menu navigation").GetComponentsInChildren<Button>())
            Assert.IsFalse(Bounds((RectTransform)tab.transform).Overlaps(play),"Raised tab must not cover battle.");
        var art=LobbyArtwork.Find(LobbyThemeSelection.Id);var pedestal=Bounds(Find("Home character pedestal"));var figure=Bounds(hero);
        var foot=new Vector2(Mathf.Lerp(pedestal.xMin,pedestal.xMax,art.PedestalFootAnchor.x),Mathf.Lerp(pedestal.yMax,pedestal.yMin,art.PedestalFootAnchor.y));
        Assert.Less(Vector2.Distance(foot,new Vector2(figure.center.x,figure.yMin)),1,"Feet retain pedestal contact.");
    }
    void AssertDock(Rect safe,float scale)
    {
        var tabs=Find("Menu navigation").GetComponentsInChildren<Button>();Assert.AreEqual(5,tabs.Length);
        foreach(var tab in tabs)
        {
            var rect=Bounds((RectTransform)tab.transform);AssertInsideSafe(rect,safe,tab.name);
            Assert.AreEqual(safe.yMin,rect.yMin,1,tab.name+" reaches the bottom safe edge");
        }
        for(int i=1;i<tabs.Length;i++)Assert.GreaterOrEqual(Bounds((RectTransform)tabs[i].transform).xMin,Bounds((RectTransform)tabs[i-1].transform).xMax);
        Assert.IsTrue(tabs.All(t=>t.IsInteractable()),"All private QA tabs, including Plaza, receive input.");
        Assert.AreEqual(104*scale,Bounds(Find("Navigation")).yMax-safe.yMin,1);
    }
    void AssertTransitionOrigin(Rect original)
    {
        var viewport=Find("Menu transition viewport");var clip=Bounds(viewport);
        Assert.AreEqual(0,clip.yMin,1);Assert.AreEqual(Screen.height,clip.yMax,1);
        Assert.AreEqual(original.xMin,clip.xMin,.03f);Assert.AreEqual(original.xMax,clip.xMax,.03f);
        Assert.IsNotNull(viewport.GetComponent<Mask>());Assert.IsNotNull(viewport.GetComponent<RectMask2D>());
        AssertRect(original,Bounds(Find("Menu transition content")),.03f,"inner portrait origin");
    }
    void AssertBoardUnchanged(Rect root,Rect camera,Matrix4x4 projection)
    {
        AssertRect(root,Bounds(ui.CanvasRoot),.03f,"root stays fixed");AssertRect(camera,ui.GameCamera.pixelRect,.03f,"board camera stays fixed");
        Assert.AreEqual(projection,ui.GameCamera.projectionMatrix);Assert.AreEqual(new Vector2(540,960),ui.CanvasRoot.sizeDelta);
    }
    static void AssertInsideSafe(Rect rect,Rect safe,string name)
    {
        Assert.GreaterOrEqual(rect.xMin,safe.xMin-1,name);Assert.LessOrEqual(rect.xMax,safe.xMax+1,name);
        Assert.GreaterOrEqual(rect.yMin,safe.yMin-1,name);Assert.LessOrEqual(rect.yMax,safe.yMax+1,name);
    }
    static void AssertShift(Rect before,Rect after,float x)
    {
        AssertRect(new Rect(before.position+new Vector2(x,0),before.size),after,.04f,"horizontal swipe preserves global corner Y");
    }
    static void AssertRect(Rect expected,Rect actual,float tolerance,string message)
    {
        Assert.LessOrEqual(Vector2.Distance(expected.min,actual.min),tolerance,message+" min");
        Assert.LessOrEqual(Vector2.Distance(expected.max,actual.max),tolerance,message+" max");
    }
    static Rect Bounds(RectTransform rect)
    {
        var corners=new Vector3[4];rect.GetWorldCorners(corners);return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
    }
    void RaycastButton(RectTransform rect)
    {
        var hits=Hits(Bounds(rect).center);Assert.IsNotEmpty(hits,rect.name);
        Assert.AreSame(rect.GetComponent<Button>(),hits[0].gameObject.GetComponentInParent<Button>(),rect.name+" receives the settled tap");
    }
    void AssertNoButtonHit(Vector2 point)
    {
        Assert.IsFalse(Hits(point).Any(h=>h.gameObject.GetComponentInParent<Button>()!=null),"A held swipe must block button raycasts.");
    }
    static List<RaycastResult> Hits(Vector2 point)
    {
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=point},hits);return hits;
    }
    RectTransform Find(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name==name);
    static IEnumerator Settle(){yield return new WaitForSecondsRealtime(.5f);Canvas.ForceUpdateCanvases();yield return null;}
    IEnumerator Capture(string name){ScreenCapture.CaptureScreenshot(Path.Combine(evidence,name+".png"));yield return null;yield return null;}
}
