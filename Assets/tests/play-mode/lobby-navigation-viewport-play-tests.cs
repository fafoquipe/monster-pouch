using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class LobbyNavigationViewportPlayTests
{
    LocalGameUI ui;EronyaMapTestAccount account;Vector2Int originalSize;
    MethodInfo resize;bool playback;
    [UnitySetUp] public IEnumerator Load()
    {
        originalSize=new Vector2Int(Screen.width,Screen.height);
        resize=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null).GetMethod("Resize");
        playback=LobbyAnimationDirector.PlaybackEnabled;LobbyAnimationDirector.PlaybackEnabled=false;
        account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.RenderPage();}
        account?.Dispose();LobbyAnimationDirector.PlaybackEnabled=playback;
        resize?.Invoke(null,new object[]{originalSize.x+"x"+originalSize.y});yield return null;
    }
    [UnityTest] public IEnumerator LandscapeTabsAndHeldDragKeepOneBackdropAndClipAdjacentControls()
    {yield return Exercise(1280,720);}
    [UnityTest] public IEnumerator PortraitTabsAndHeldDragKeepOneBackdropAndClipAdjacentControls()
    {yield return Exercise(393,852);}
    IEnumerator Exercise(int width,int height)
    {
        resize.Invoke(null,new object[]{width+"x"+height});
        for(int frame=0;frame<120&&(Screen.width!=width||Screen.height!=height);frame++)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));
        yield return null;yield return null;
        ui.OpenHome();yield return new WaitForSecondsRealtime(.5f);
        AssertSettled(2);yield return Capture(width+"-before");
        var layout=ui.CanvasRoot.sizeDelta;var cameraRect=ui.GameCamera.rect;
        // Invoke the same dock control the player presses, then inspect its first
        // rendered transition frame rather than only the settled destination.
        Find("Menu navigation").GetComponentsInChildren<Button>()[1].onClick.Invoke();
        yield return null;Canvas.ForceUpdateCanvases();AssertTransition();
        yield return Capture(width+"-tab");
        yield return new WaitForSecondsRealtime(.4f);AssertSettled(1);
        var gesture=ui.CanvasRoot.GetComponent<MenuSwipeGesture>();
        float pixels=ui.CanvasRoot.rect.width*ui.CanvasRoot.GetComponentInParent<Canvas>().scaleFactor;
        var pointer=new PointerEventData(EventSystem.current){pointerId=57,pressPosition=new Vector2(width*.5f,height*.5f),eligibleForClick=true};
        pointer.position=pointer.pressPosition+new Vector2(-pixels*.2f,0);
        gesture.OnBeginDrag(pointer);gesture.OnDrag(pointer);yield return null;
        Canvas.ForceUpdateCanvases();AssertTransition();Assert.AreEqual(1,ui.MenuTab);Assert.IsFalse(pointer.eligibleForClick);
        Assert.IsFalse(Find("Page").GetComponent<CanvasGroup>().blocksRaycasts);
        yield return Capture(width+"-held-drag");
        gesture.OnEndDrag(pointer);yield return new WaitForSecondsRealtime(.5f);AssertSettled(1);
        // Commit another gesture through the real event handler and retain the
        // selected destination after cancellation and immediate tab input.
        pointer.position=pointer.pressPosition+new Vector2(-pixels*.4f,0);
        gesture.OnBeginDrag(pointer);gesture.OnDrag(pointer);Assert.AreEqual(1,ui.MenuTab,"A held drag cannot commit.");
        gesture.OnEndDrag(pointer);yield return new WaitForSecondsRealtime(.5f);AssertSettled(2);
        yield return Capture(width+"-after");
        ui.BeginMenuSwipe(new Vector2(pixels*.2f,0));ui.CancelMenuSwipe();yield return null;AssertSettled(2);
        Find("Menu navigation").GetComponentsInChildren<Button>()[1].onClick.Invoke();
        ui.OpenHome();yield return new WaitForSecondsRealtime(.5f);AssertSettled(2);
        Assert.AreEqual(layout,ui.CanvasRoot.sizeDelta);Assert.AreEqual(cameraRect,ui.GameCamera.rect);
    }
    [UnityTest] public IEnumerator Qa15HomeButtonsKeepTheirOpacityDuringDragAndPreview()
    {
        ui.OpenHome();yield return new WaitForSecondsRealtime(.5f);AssertSettled(2);
        float pixels=ui.CanvasRoot.rect.width*ui.CanvasRoot.GetComponentInParent<Canvas>().scaleFactor;
        var home=Find("Page");var dock=Find("Menu navigation");
        var buttons=home.GetComponentsInChildren<Button>().Concat(dock.GetComponentsInChildren<Button>())
            .Where(b=>b.IsInteractable() && b.targetGraphic!=null).ToArray();
        Assert.IsTrue(buttons.Any(b=>b.transform.IsChildOf(home)));
        var alphas=buttons.Select(b=>b.targetGraphic.canvasRenderer.GetAlpha()).ToArray();
        EventSystem.current.SetSelectedGameObject(buttons[0].gameObject);
        Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(pixels*.45f,0)));
        foreach(float delta in new[]{.45f,-.35f,.45f})
        {
            ui.UpdateMenuSwipe(new Vector2(pixels*delta,0));
            yield return new WaitForSecondsRealtime(.25f);
            Assert.IsNull(EventSystem.current.currentSelectedGameObject);
            foreach(var root in new[]{home,dock,Find("Menu swipe preview")})
            {
                var group=root.GetComponent<CanvasGroup>();Assert.IsFalse(group.blocksRaycasts);
                Assert.IsTrue(group.interactable);Assert.AreEqual(1f,group.alpha,.001f);
            }
            for(int i=0;i<buttons.Length;i++)
            {
                Assert.True(buttons[i].IsInteractable(),buttons[i].name);
                Assert.AreEqual(alphas[i],buttons[i].targetGraphic.canvasRenderer.GetAlpha(),.005f,buttons[i].name);
            }
        }
        ui.EndMenuSwipe(new Vector2(pixels*.45f,0));yield return new WaitForSecondsRealtime(.5f);AssertSettled(1);
        Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(-pixels*.6f,0)));
        yield return new WaitForSecondsRealtime(.25f);
        var incoming=Find("Menu swipe preview");
        Assert.False(incoming.GetComponent<CanvasGroup>().blocksRaycasts);
        Assert.True(incoming.GetComponentsInChildren<Button>().Any(b=>b.IsInteractable()));
        var faces=incoming.GetComponentsInChildren<LobbyControlFace>()
            .Where(f=>f.name=="Lobby trophies" || f.name=="Selected battle mode" || f.name=="Lobby cases" || f.name=="BATALLA").ToArray();
        Assert.GreaterOrEqual(faces.Length,3);
        foreach(var face in faces)Assert.AreEqual(1f,face.canvasRenderer.GetAlpha(),.005f,face.name);
        ui.EndMenuSwipe(new Vector2(-pixels*.6f,0));yield return new WaitForSecondsRealtime(.5f);AssertSettled(2);
        foreach(var face in faces)
        {
            Assert.True(face.gameObject.activeInHierarchy);
            Assert.AreEqual(1f,face.canvasRenderer.GetAlpha(),.005f,face.name);
            Assert.AreEqual(1f,face.canvasRenderer.GetInheritedAlpha(),.005f,face.name);
        }
    }
    [UnityTest] public IEnumerator Qa19HomeRenderedUnderMapGateRetainsOpaqueEnabledControls()
    {
        ui.OpenHome();yield return new WaitForSecondsRealtime(.5f);
        var root=ui.CanvasRoot;
        var gate=root.GetComponent<CanvasGroup>();if(gate==null)gate=root.gameObject.AddComponent<CanvasGroup>();
        bool wasInteractive=gate.interactable,wasBlocking=gate.blocksRaycasts;
        try
        {
            gate.interactable=false;gate.blocksRaycasts=false;
            ui.RenderPage();yield return new WaitForSecondsRealtime(.2f);
            var faces=root.GetComponentsInChildren<LobbyControlFace>().Where(f=>
                f.name=="Lobby trophies"||f.name=="Selected battle mode"||f.name=="Lobby cases").ToArray();
            Assert.AreEqual(3,faces.Length);
            foreach(var f in faces)Assert.IsFalse(f.GetComponent<Button>().IsInteractable(),f.name);
            gate.interactable=true;gate.blocksRaycasts=true;
            yield return null;yield return new WaitForSecondsRealtime(.2f);
            Canvas.ForceUpdateCanvases();
            foreach(var f in faces)
            {
                Assert.IsTrue(f.GetComponent<Button>().IsInteractable(),f.name);
                Assert.AreEqual(1f,f.canvasRenderer.GetAlpha(),.004f,f.name);
                Assert.AreEqual(1f,f.canvasRenderer.GetInheritedAlpha(),.004f,f.name);
                Assert.AreEqual(Color.white,f.canvasRenderer.GetColor(),f.name);
            }
        }
        finally{gate.interactable=wasInteractive;gate.blocksRaycasts=wasBlocking;}
    }
    [UnityTest] public IEnumerator HeldDragFollowsBeyondThresholdReversesAndChoosesOnlyOnRelease()
    {
        ui.OpenHome();yield return new WaitForSecondsRealtime(.5f);AssertSettled(2);
        float pixels=ui.CanvasRoot.rect.width*ui.CanvasRoot.GetComponentInParent<Canvas>().scaleFactor;
        Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(pixels*.2f,0)));
        foreach(float fraction in new[]{.2f,1f/3f,.7f,.95f})
        {
            ui.UpdateMenuSwipe(new Vector2(pixels*fraction,0));
            yield return new WaitForSecondsRealtime(.4f);
            Assert.AreEqual(2,ui.MenuTab,"Holding past either threshold must not select a tab.");
            Assert.AreEqual(ui.CanvasRoot.rect.width*fraction,Find("Page").anchoredPosition.x,.02f);
        }
        ui.UpdateMenuSwipe(new Vector2(-pixels*.7f,0));yield return null;
        Assert.AreEqual(2,ui.MenuTab);Assert.AreEqual(-ui.CanvasRoot.rect.width*.7f,Find("Page").anchoredPosition.x,.02f);
        ui.EndMenuSwipe(new Vector2(pixels*.2f,0));yield return new WaitForSecondsRealtime(.5f);AssertSettled(2);
        Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(-pixels*.7f,0)));
        ui.EndMenuSwipe(new Vector2(-pixels*.7f,0));yield return new WaitForSecondsRealtime(.5f);AssertSettled(3);
        Assert.AreEqual("plaza",ui.MenuPage);Assert.IsNotNull(Find("Plaza native"));
        Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(-pixels*.7f,0)));
        yield return new WaitForSecondsRealtime(.4f);Assert.AreEqual(3,ui.MenuTab,"Held Plaza-to-challenges drag cannot commit.");
        ui.EndMenuSwipe(new Vector2(-pixels*.7f,0));yield return new WaitForSecondsRealtime(.5f);AssertSettled(4);
        Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(pixels*.9f,0)));ui.CancelMenuSwipe();yield return null;AssertSettled(4);
        Assert.IsTrue(ui.BeginMenuSwipe(new Vector2(-pixels*.9f,0)));
        Assert.LessOrEqual(Mathf.Abs(Find("Page").anchoredPosition.x),ui.CanvasRoot.rect.width*.12f+.02f);
        ui.EndMenuSwipe(new Vector2(-pixels*.9f,0));yield return new WaitForSecondsRealtime(.5f);AssertSettled(4);
    }
    void AssertTransition()
    {
        var viewport=Find("Menu transition viewport");Assert.IsNotNull(viewport.GetComponent<RectMask2D>());
        Assert.AreEqual(ui.CanvasRoot.rect.width,viewport.rect.width,.02f);
        var clipBounds=Bounds(viewport);var portraitBounds=Bounds(ui.CanvasRoot);
        Assert.AreEqual(0,clipBounds.yMin,1);Assert.AreEqual(Screen.height,clipBounds.yMax,1);
        Assert.AreEqual(portraitBounds.xMin,clipBounds.xMin,1);Assert.AreEqual(portraitBounds.xMax,clipBounds.xMax,1);
        var content=Find("Menu transition content");Assert.AreSame(viewport,content.parent);
        Assert.Less(Vector2.Distance(portraitBounds.min,Bounds(content).min),.02f,"The tall mask must not shift the portrait origin.");
        Assert.Less(Vector2.Distance(portraitBounds.max,Bounds(content).max),.02f);
        Assert.AreEqual(portraitBounds.yMin,Bounds(Find("Page")).yMin,.02f);
        Assert.AreEqual(portraitBounds.yMax,Bounds(Find("Page")).yMax,.02f);
        var background=Find("Menu transition background");Assert.AreSame(ui.CanvasRoot,background.parent);
        Assert.IsEmpty(viewport.GetComponentsInChildren<RectTransform>().Where(t=>t.name=="Menu background"));
        Assert.AreSame(ui.CanvasRoot,Find("Menu navigation").parent);
        var clip=Bounds(viewport);int checkedOutside=0;
        foreach(var graphic in viewport.GetComponentsInChildren<MaskableGraphic>())
        {
            var bounds=Bounds(graphic.rectTransform);
            if(bounds.width<=0||bounds.height<=0||bounds.Overlaps(clip))continue;
            Assert.IsTrue(graphic.maskable,graphic.name+" must respect the transition masks");
            Assert.AreSame(viewport.GetComponent<Mask>(),graphic.GetComponentsInParent<Mask>().Last(mask=>mask.transform==viewport));
            Assert.IsFalse(viewport.GetComponent<Mask>().showMaskGraphic);
            checkedOutside++;
        }
        Assert.Greater(checkedOutside,0,"The real adjacent page must exercise offscreen control clipping.");
    }
    void AssertSettled(int tab)
    {
        Canvas.ForceUpdateCanvases();Assert.AreEqual(tab,ui.MenuTab);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Menu transition viewport"||t.name=="Menu transition background"||t.name=="Outgoing menu"||t.name=="Menu swipe preview"));
        var page=Find("Page");Assert.AreSame(ui.CanvasRoot,page.parent);Assert.AreEqual(Vector2.zero,page.anchoredPosition);
        var input=page.GetComponent<CanvasGroup>();
        Assert.IsTrue(input==null||input.blocksRaycasts);Assert.IsTrue(input==null||input.interactable);
        Assert.AreEqual(1,page.GetComponentsInChildren<RectTransform>().Count(t=>t.name=="Menu background"));
        var tabs=Find("Menu navigation").GetComponentsInChildren<Button>();
        Assert.AreEqual(5,tabs.Length);Assert.IsTrue(tabs.All(b=>b.IsInteractable()));
        Assert.AreEqual(tab==0?"shop":tab==1?"decks":tab==3?"plaza":tab==4?"challenges":"home",ui.MenuPage);
        Assert.IsFalse(tabs.Single(b=>b.name=="nav-PLAZA").GetComponentsInChildren<LobbyPictogram>().Any(p=>p.LockFill.HasValue));
        Assert.Greater(Find("Menu navigation").GetSiblingIndex(),page.GetSiblingIndex(),"The restored page must remain behind the dock.");
    }
    RectTransform Find(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name==name);
    static Rect Bounds(RectTransform rect){var corners=new Vector3[4];rect.GetWorldCorners(corners);return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);}
    IEnumerator Capture(string name)
    {
        string directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_LOBBY_CAPTURES");
        if(string.IsNullOrEmpty(directory))directory=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","navigation-viewport");
        Directory.CreateDirectory(directory);ScreenCapture.CaptureScreenshot(Path.Combine(directory,"lobby-navigation-"+name+".png"));
        yield return null;yield return null;
    }
}
