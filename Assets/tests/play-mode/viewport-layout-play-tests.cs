using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class ViewportLayoutPlayTests
{
    LocalGameUI ui;
    EronyaMapTestAccount account;
    [UnitySetUp] public IEnumerator Setup()
    {
        // This is a populated-menu layout fixture, independent of human onboarding.
        account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        ui.OpenHome();yield return new WaitForSecondsRealtime(.3f);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Starter selection"),"Use the isolated populated menu, not onboarding artwork.");
        Assert.AreEqual(1,ui.CanvasRoot.GetComponentsInChildren<Button>().Count(b=>b.name=="Lobby resource Earthkens"),"The real header must be present before measuring its safe-area margin.");
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.CloseModal();ui.Match.Menu();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}
        yield return null;account?.Dispose();account=null;ui=null;
    }
    [UnityTest] public IEnumerator PortraitCompositionAndPixelSamplingStayRegisteredAfterResizing()
    {
        var safeAreas=new[]{
            new Rect(0,0,Screen.width,Screen.height),
            new Rect(Screen.width*.2f,Screen.height*.03f,Screen.width*.6f,Screen.height*.94f),
            new Rect(Screen.width*.05f,Screen.height*.2f,Screen.width*.9f,Screen.height*.6f)};
        Vector2? deckFoot=null;
        foreach(var safe in safeAreas)
        {
            Apply(safe);ui.OpenHome();yield return new WaitForSecondsRealtime(.3f);
            var hero=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Choose featured Monster");
            // A taller safe screen may move hero and pedestal together vertically.
            // Keep their scale, central alignment, foot contact and clear controls.
            Assert.AreEqual(new Vector2(224,230),hero.sizeDelta);
            Assert.AreEqual(270,hero.anchoredPosition.x+hero.rect.width*.5f,.01f);
            var artwork=LobbyArtwork.Find(LobbyThemeSelection.Id);
            var pedestal=ScreenRect(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Home character pedestal"));
            var figure=ScreenRect(hero);
            var foot=new Vector2(Mathf.Lerp(pedestal.xMin,pedestal.xMax,artwork.PedestalFootAnchor.x),Mathf.Lerp(pedestal.yMax,pedestal.yMin,artwork.PedestalFootAnchor.y));
            Assert.Less(Vector2.Distance(foot,new Vector2(figure.center.x,figure.yMin)),1,"Hero stays on the pedestal after safe-area changes.");
            var controls=ScreenRect(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Selected battle mode"));
            var shadow=ScreenRect(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Home pedestal ground shadow"));
            Assert.Greater(shadow.yMin,controls.yMax,"Pedestal clears battle controls.");
            foreach(var button in ui.CanvasRoot.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("Lobby ",System.StringComparison.Ordinal)))
                Assert.IsFalse(ScreenRect((RectTransform)button.transform).Overlaps(figure),button.name+" clears the hero.");
            CheckArtworkSamplingAndCrop();
            var p=ui.GameCamera.WorldToScreenPoint(Vector3.zero);
            float dx=(ui.GameCamera.WorldToScreenPoint(Vector3.right)-p).magnitude;
            float dy=(ui.GameCamera.WorldToScreenPoint(Vector3.up)-p).magnitude;
            Assert.AreEqual(dx,dy,.1f);
            ui.OpenDecks();yield return new WaitForSecondsRealtime(.3f);
            var shelf=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="deck-monster");
            if(deckFoot.HasValue)Assert.AreEqual(deckFoot.Value,shelf.anchoredPosition);
            deckFoot=shelf.anchoredPosition;
        }
    }
    [UnityTest] public IEnumerator InsetSafeAreaKeepsControlsSafeAndArtworkInsidePortrait()
    {
        // Asymmetric notch, tall/narrow and wide/short safe bounds exercise both
        // fit axes while keeping header and navigation attached to the applied area.
        var safeAreas=new[]{
            new Rect(Screen.width*.13f,Screen.height*.11f,Screen.width*.72f,Screen.height*.81f),
            new Rect(Screen.width*.24f,Screen.height*.02f,Screen.width*.52f,Screen.height*.96f),
            new Rect(Screen.width*.04f,Screen.height*.21f,Screen.width*.92f,Screen.height*.62f)};
        foreach(var safe in safeAreas)
        {
            Apply(safe);ui.OpenHome();yield return new WaitForSecondsRealtime(.3f);
            CheckEdges(safe);
            var resource=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Lobby resource Earthkens");
            float scale=ScreenRect(ui.CanvasRoot).height/PortraitViewport.Height;
            Assert.AreEqual(10*scale,safe.yMax-ScreenRect((RectTransform)resource.transform).yMax,1,
                "The resource touch area follows the applied top inset, not a separate Screen.safeArea snapshot.");
            ui.OpenDecks();yield return new WaitForSecondsRealtime(.3f);CheckEdges(safe);
            var names=ui.Match.Config.Units.Select(u=>u.DisplayName.ToUpperInvariant()).ToArray();
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>names.Contains(t.text)),"Shelf names must not cover the figures.");
        }
    }
    [UnityTest] public IEnumerator RelayoutKeepsTheAnonymousMarkerOnItsCell()
    {
        ui.Match.StartMatch("bugaloo",new[]{"stein"},1905);yield return null;
        var view=Object.FindFirstObjectByType<OpponentEchoView>();
        var size=view.Renderer.bounds.size;
        var cell = view.SnapshotPosition;
        Vector3 foot=ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(cell.x,cell.y));
        Vector3 boardCenter = Object.FindFirstObjectByType<CardTableArena>().BoardWorldBounds.center;
        var safeAreas=new[]{
            new Rect(Screen.width*.04f,Screen.height*.2f,Screen.width*.91f,Screen.height*.64f),
            new Rect(Screen.width*.23f,Screen.height*.02f,Screen.width*.52f,Screen.height*.96f),
            new Rect(0,0,Screen.width,Screen.height)};
        Vector2 markerPoint=default;
        foreach(var safe in safeAreas)
        {
            Apply(safe);yield return null;
            var scenery=Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Single(c=>c.name=="Full screen scenery");
            var arena = PortraitViewport.ArenaPixels(new Vector2(Screen.width, Screen.height), safe);
            Assert.IsTrue(scenery.enabled);
            Assert.Less(Vector2.Distance(arena.min, scenery.pixelRect.min), 1.1f);
            Assert.Less(Vector2.Distance(arena.max, scenery.pixelRect.max), 1.1f);
            AssertSharedSceneRegistration(scenery,boardCenter);
            Assert.That(Vector3.Distance(foot,view.FootPosition),Is.LessThan(1e-4f),"Relayout must retain the foot anchor within Canvas/world rounding precision.");
            Assert.That(Vector3.Distance(size,view.Renderer.bounds.size),Is.LessThan(1e-4f),"Relayout must retain contact dimensions within transform rounding precision.");
            markerPoint = ui.GameCamera.WorldToScreenPoint(foot);
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r => r.name.StartsWith("echo-")));
        }
        Assert.IsTrue(ui.BeginBoardPointer(markerPoint));
        yield return new WaitForSecondsRealtime(PointerGesture.HoldDuration + .15f);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r => r.name == "Inspection shade"));
        ui.EndBoardPointer(markerPoint);
    }

    [UnityTest] public IEnumerator WideArenaMarginsBlockInputAndRestoreTheLobby()
    {
        var gameView = new InteractionCaptureGameView();
        try
        {
            yield return gameView.Open(960, 540);
            ui.Match.StartMatch("bugaloo", new[]{"stein"}, 1905);
            yield return null;
            ui.RenderPage();
            float deadline = Time.realtimeSinceStartup + 8;
            while (ui.MapTransitionActive && Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse(ui.MapTransitionActive);
            var safe = new Rect(72, 8, 872, 524);
            Apply(safe);
            Canvas.ForceUpdateCanvases();
            // GraphicRaycaster skips graphics until the native canvas has drawn
            // them. A layout rebuild alone does not assign the render depth.
            yield return null;
            var margins = ui.transform.Find("Arena side margins");
            Assert.IsTrue(margins.gameObject.activeInHierarchy);
            var arena = PortraitViewport.ArenaPixels(new Vector2(Screen.width, Screen.height), safe);
            var left = (RectTransform)margins.Find("Left blue margin");
            var right = (RectTransform)margins.Find("Right blue margin");
            Assert.AreEqual(arena.xMin, ScreenRect(left).xMax, 1);
            Assert.AreEqual(arena.xMax, ScreenRect(right).xMin, 1);
            foreach (var bar in new[]{left, right})
            {
                var point = ScreenRect(bar).center;
                var hits = new List<RaycastResult>();
                var graphic = bar.GetComponent<Image>();
                var pointer = new PointerEventData(EventSystem.current) { position = point, displayIndex = graphic.canvas.targetDisplay };
                EventSystem.current.RaycastAll(pointer, hits);
                Assert.IsNotEmpty(hits, $"{bar.name} at {point}: bounds={ScreenRect(bar)}, depth={graphic.depth}, culled={graphic.canvasRenderer.cull}, raycast={graphic.raycastTarget}, enabled={graphic.canvas.GetComponent<GraphicRaycaster>().isActiveAndEnabled}, registered={GraphicRegistry.GetRaycastableGraphicsForCanvas(graphic.canvas).Contains(graphic)}");
                Assert.AreSame(bar.gameObject, hits[0].gameObject);
                Assert.IsNull(ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerDownHandler), "A margin press must never dispatch to the board.");
                Assert.IsFalse(ui.BeginBoardPointer(point));
                Assert.IsTrue(ui.BeginBoardPointer(ui.GameCamera.pixelRect.center));
                ui.MoveBoardPointer(point);
                Assert.IsTrue(ui.BeginBoardPointer(ui.GameCamera.pixelRect.center), "Leaving the interactive portrait cancels the captured press.");
                ui.CancelBoardPointer();
            }
            Assert.Greater(ui.GameCamera.pixelRect.xMin, arena.xMin);
            Assert.Less(ui.GameCamera.pixelRect.xMax, arena.xMax);
            ui.Match.Menu();
            ui.RenderPage();
            yield return null;
            Assert.IsFalse(margins.gameObject.activeInHierarchy);
            var lobbyHits = new List<RaycastResult>();
            var lobbyPointer = new PointerEventData(EventSystem.current) { position = new Vector2(40, Screen.height * .5f) };
            EventSystem.current.RaycastAll(lobbyPointer, lobbyHits);
            Assert.IsNotEmpty(lobbyHits, "The full-width lobby should receive input in the former margin.");
            Assert.IsTrue(lobbyHits[0].gameObject.transform.IsChildOf(ui.CanvasRoot));
        }
        finally { gameView.RestoreSelection(); }
        yield return gameView.WaitForRestoration();
    }
    void Apply(Rect safe)=>typeof(LocalGameUI).GetMethod("ApplyViewportLayout",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,new object[]{safe});
    void AssertSharedSceneRegistration(Camera scenery,Vector3 boardCenter)
    {
        var lens=ui.GameCamera;
        var projection=lens.GetComponent<BoardVisualProjection>();
        Assert.IsNotNull(projection);Assert.IsTrue(projection.IsProjected);
        var bounds=Object.FindFirstObjectByType<CardTableArena>().BoardWorldBounds;
        // A portrait painting is authored in preparation coordinates. Ground
        // cutouts use the explicit warp; the main camera's environment shader
        // cancels that warp. Raw world points are not the same painted landmark.
        foreach(float u in new[]{0f,.5f,1f})foreach(float v in new[]{0f,.5f,1f})
        {
            var ground=new Vector3(Mathf.Lerp(bounds.xMin,bounds.xMax,u),Mathf.Lerp(bounds.yMin,bounds.yMax,v),boardCenter.z);
            Assert.Less(Vector2.Distance(lens.WorldToScreenPoint(ground),
                scenery.WorldToScreenPoint(projection.SceneryGroundWarp.MultiplyPoint(ground))),1.1f,
                "A ground cutout stays registered with its board cell after relayout.");
        }
        var painting=ui.Match.Mapper.GetComponent<NationArenaScenery>().EnvironmentRenderer;
        Assert.IsNotNull(painting);
        var compensation=painting.sharedMaterial.GetMatrix("_BoardWorldUnwarp");
        foreach(float u in new[]{0f,.5f,1f})foreach(float v in new[]{0f,.5f,1f})
        {
            var landmark=new Vector3(Mathf.Lerp(painting.bounds.min.x,painting.bounds.max.x,u),
                Mathf.Lerp(painting.bounds.min.y,painting.bounds.max.y,v),painting.bounds.center.z);
            Assert.Less(Vector2.Distance(lens.WorldToScreenPoint(compensation.MultiplyPoint(landmark)),
                scenery.WorldToScreenPoint(landmark)),1.1f,
                "Both cameras sample the same painted landmark after relayout.");
        }
    }
    static Rect ScreenRect(RectTransform rect)
    {
        var corners=new Vector3[4];rect.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
    }
    void CheckEdges(Rect safe)
    {
        var root=ScreenRect(ui.CanvasRoot);Assert.Less(Vector2.Distance(root.center,safe.center),1);
        var background=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Menu background");
        Assert.LessOrEqual(ScreenRect(background).yMin,root.yMin+1);
        Assert.GreaterOrEqual(ScreenRect(background).yMax,root.yMax-1);
        Assert.Less(Vector2.Distance(ui.GameCamera.pixelRect.center,root.center),1);
        var backdrop=ui.CanvasRoot.parent.GetComponentsInChildren<Image>().Single(i=>i.name=="Full screen menu background");
        bool painted=ui.CanvasRoot.GetComponentsInChildren<Image>().Any(i=>i.name=="Painted lobby artwork");
        Assert.IsNull(backdrop.sprite);Assert.AreEqual(painted?Color.black:PixelScenery.MarginColor,backdrop.color);
        Assert.Less(Vector2.Distance(ScreenRect(backdrop.rectTransform).min,Vector2.zero),1);
        Assert.Less(Vector2.Distance(ScreenRect(backdrop.rectTransform).max,new Vector2(Screen.width,Screen.height)),1);
        Assert.Less(Vector2.Distance(Vector2.zero,ScreenRect(background).min),1);
        Assert.Less(Vector2.Distance(new Vector2(Screen.width,Screen.height),ScreenRect(background).max),1,"Scenery must cover the physical display.");
        foreach(var button in ui.CanvasRoot.GetComponentsInChildren<Button>())
        {
            var bounds=ScreenRect((RectTransform)button.transform);
            Assert.GreaterOrEqual(bounds.xMin,safe.xMin-1,button.name);Assert.LessOrEqual(bounds.xMax,safe.xMax+1,button.name);
            Assert.GreaterOrEqual(bounds.yMin,safe.yMin-1,button.name);Assert.LessOrEqual(bounds.yMax,safe.yMax+1,button.name);
        }
    }

    void CheckArtworkSamplingAndCrop()
    {
        Canvas.ForceUpdateCanvases();
        var images=ui.CanvasRoot.GetComponentsInChildren<Image>();
        var painted=images.SingleOrDefault(i=>i.name=="Painted lobby artwork");
        var square=images.SingleOrDefault(i=>i.name=="Square scenery");
        Assert.IsTrue((painted!=null)^(square!=null),"Exactly one current artwork renderer must exist.");
        if(painted!=null)
        {
            var artwork=LobbyArtwork.Find(LobbyThemeSelection.Id);
            Assert.IsNotNull(artwork);Assert.AreSame(artwork.Background,painted.sprite);
            Assert.IsTrue(painted.preserveAspect);Assert.IsTrue(painted.material.shader.isSupported);
            Assert.AreEqual(FilterMode.Bilinear,painted.sprite.texture.filterMode,"Modern painted artwork keeps its approved smooth sampling.");
            Assert.AreEqual(1,painted.sprite.texture.mipmapCount,"No mip chain may soften the painted artwork.");
            Assert.IsFalse(painted.material.HasProperty("_PixelSize"),"The painted drawing must not inherit the legacy block filter.");
            var frame=ScreenRect(painted.rectTransform);var source=painted.sprite.rect.size;
            float coveredWidth=Mathf.Min(Screen.width,Screen.height*(21f/9f));
            float expectedScale=Mathf.Max(Screen.height/source.y,coveredWidth/source.x);
            Assert.AreEqual(source.x*expectedScale,frame.width,1,"No extra zoom/crop beyond the physical-display cover policy.");
            Assert.AreEqual(source.y*expectedScale,frame.height,1);
            Assert.AreEqual(frame.width/source.x,frame.height/source.y,.001f,"Keep the authored aspect without stretching.");
            Assert.AreEqual(Screen.width*.5f,frame.center.x,1,"Cover remains horizontally centered on the physical display.");
            Assert.GreaterOrEqual(frame.center.y,Screen.height*.5f-1,"Ground clearance may only lift the backdrop.");
            var navigation=ScreenRect(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Navigation"));
            Assert.LessOrEqual(frame.yMin,navigation.yMax+.6f,"Grounding may uncover only the opaque navigation strip.");
            Assert.GreaterOrEqual(frame.yMax,Screen.height-1,"The lifted painting still covers the top physical edge.");
            Assert.GreaterOrEqual(frame.height,Screen.height-1);Assert.GreaterOrEqual(frame.width,coveredWidth-1);
            float cropX=Mathf.Max(0,frame.width-Screen.width)/frame.width;
            float cropY=Mathf.Max(0,frame.height-Screen.height)/frame.height;
            TestContext.WriteLine("painted source="+source+" screenFrame="+frame+" croppedSourceFraction x="+cropX+" y="+cropY);
        }
        else
        {
            Assert.AreEqual("MonsterPouch/PortraitPixelScenery",square.material.shader.name);
            Assert.IsTrue(square.material.shader.isSupported);Assert.AreEqual(1,square.material.GetFloat("_PixelSize"),"Preserve native pixel art; no additional block filter.");
            var crop=square.material.GetVector("_CropRect");var source=square.sprite.rect.size;
            Assert.AreEqual(crop.z*source.x/1440,crop.w*source.y/1440,.00001f,"Legacy artwork must keep native proportions while cropping.");
            Assert.AreEqual(.5f,crop.x+crop.z*.5f,.00001f);Assert.AreEqual(.5f,crop.y+crop.w*.5f,.00001f);
        }
    }
}

