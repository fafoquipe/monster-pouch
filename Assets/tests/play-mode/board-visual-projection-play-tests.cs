using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class BoardVisualProjectionPlayTests
{
    LocalGameUI ui;EronyaMapTestAccount account;InteractionCaptureGameView view;
#if UNITY_EDITOR
    Texture2D previewTexture;
    Sprite previewSprite, originalSprite;
    SpriteRenderer previewRenderer;
    MaterialPropertyBlock savedProperties;
    bool reviewingInstalledArt;
    bool ReviewingPlayground => previewRenderer != null && previewRenderer.sprite == (reviewingInstalledArt ? originalSprite : previewSprite);

    bool LoadRequestedPlaygroundPlate()
    {
        const string key="MonsterPouch.Preview.PlaygroundPlate";
        string path=UnityEditor.SessionState.GetString(key,"");
        UnityEditor.SessionState.EraseString(key);
        if(string.IsNullOrEmpty(path)) return false;
        var projection=ui.GameCamera.GetComponent<BoardVisualProjection>();
        projection.ArtworkReviewScale=UnityEditor.SessionState.GetFloat("MonsterPouch.Preview.PlaygroundScale",1f);
        UnityEditor.SessionState.EraseFloat("MonsterPouch.Preview.PlaygroundScale");
        projection.Refresh();
        previewRenderer=ui.Match.Mapper.GetComponent<NationArenaScenery>().EnvironmentRenderer;
        originalSprite=previewRenderer.sprite;
        savedProperties = new MaterialPropertyBlock();
        previewRenderer.GetPropertyBlock(savedProperties);
        reviewingInstalledArt = path == "@active";
        if (reviewingInstalledArt)
        {
            Assert.IsNotNull(savedProperties.GetTexture("_BoardGroundTex"));
            Assert.IsNotNull(savedProperties.GetTexture("_BoardDecorTex"));
            Assert.Greater(savedProperties.GetVector("_BoardGroundUV").x, 0f);
            return true;
        }
        var previewProperties = new MaterialPropertyBlock();
        previewRenderer.GetPropertyBlock(previewProperties);
        previewProperties.SetVector("_BoardGroundUV", Vector4.zero);
        previewRenderer.SetPropertyBlock(previewProperties);
        previewTexture=new Texture2D(2,2,TextureFormat.RGBA32,false);
        Assert.IsTrue(previewTexture.LoadImage(File.ReadAllBytes(path)),path);
        Assert.That((float)previewTexture.width/previewTexture.height,
            Is.EqualTo(originalSprite.bounds.size.x/originalSprite.bounds.size.y).Within(.002f));
        previewSprite=Sprite.Create(previewTexture,new Rect(0,0,previewTexture.width,previewTexture.height),
            Vector2.one*.5f,previewTexture.height/originalSprite.bounds.size.y,0,SpriteMeshType.FullRect);
        previewRenderer.sprite=previewSprite;
        return true;
    }
#endif
    [UnitySetUp]public IEnumerator Load()
    {
        account=new EronyaMapTestAccount(50);view=new InteractionCaptureGameView();yield return view.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        yield return Settled();
    }
    [UnityTearDown]public IEnumerator Cleanup()
    {
#if UNITY_EDITOR
        if(ReviewingPlayground)
        {
            previewRenderer.sprite=originalSprite;
            previewRenderer.SetPropertyBlock(savedProperties);
            ui.GameCamera.GetComponent<BoardVisualProjection>().ArtworkReviewScale=1f;
        }
        if(previewSprite!=null) Object.Destroy(previewSprite);
        if(previewTexture!=null) Object.Destroy(previewTexture);
#endif
        if(ui!=null){ui.CloseModal();ui.Match.Menu();}account?.Dispose();
        view?.RestoreSelection();if(view!=null)yield return view.WaitForRestoration();yield return null;
    }
    IEnumerator Settled()
    {
        // Match.Changed queues RenderPage; give Update time to start its iris first.
        yield return null;yield return null;
        float end=Time.realtimeSinceStartup+15;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<end)yield return null;
        yield return null;yield return null;Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
    }
    Vector2 Portrait(Vector3 world)
    {var at=ui.GameCamera.WorldToViewportPoint(world);return new Vector2(at.x*540,(1-at.y)*960);}
    IEnumerator VerifyCornerInput(string map)
    {
        var match=ui.Match;var owned=match.Player.Monster;
        var corners=match.Board.GetAllCells().Where(c=>(c.X==0||c.X==5)&&
            match.Config.IsDeploymentLegal(match.LocalSide,c.Coordinates)).ToArray();
        int lo=corners.Min(c=>c.Y),hi=corners.Max(c=>c.Y);
        foreach(var cell in corners.Where(c=>c.Y==lo||c.Y==hi))
        {
            Assert.IsTrue(match.Place(owned.Definition.Id,cell));ui.Select(owned);yield return null;
            var world=match.Mapper.GetWorldPosition(cell);var screen=ui.GameCamera.WorldToScreenPoint(world);
            Assert.IsTrue(match.Mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(ui.GameCamera,screen),out var hit));Assert.AreSame(cell,hit);
            ui.DragPreview(owned,screen);yield return null;
            var range=ui.CanvasRoot.GetComponentInChildren<AttackRangeGraphic>(true);
            Assert.IsNotNull(range);Assert.IsTrue(range.gameObject.activeSelf);Assert.AreEqual(cell.Coordinates,range.SourceCell);
            Assert.Less(Vector2.Distance(range.Source,Portrait(world)),.01f);
            var polygon=range.ProjectedBounds;Assert.IsNotNull(polygon);Assert.AreEqual(4,polygon.Length);
            int radius=UnitStats.FromDefinition(owned,match.Round).AttackRange;
            var a=match.Mapper.GetWorldPosition(match.Board.GetCell(Mathf.Max(0,cell.X-radius),Mathf.Max(0,cell.Y-radius)));
            var b=match.Mapper.GetWorldPosition(match.Board.GetCell(Mathf.Min(5,cell.X+radius),Mathf.Min(9,cell.Y+radius)));
            var half=new Vector3(Mathf.Abs(match.Mapper.CellSize.x),Mathf.Abs(match.Mapper.CellSize.y))*.5f;
            var min=Vector3.Min(a,b)-half;var max=Vector3.Max(a,b)+half;
            var expected=new[]{Portrait(new Vector3(min.x,max.y)),Portrait(new Vector3(max.x,max.y)),
                Portrait(new Vector3(max.x,min.y)),Portrait(new Vector3(min.x,min.y))};
            for(int i=0;i<4;i++)Assert.Less(Vector2.Distance(expected[i],polygon[i]),.01f,map+" corner "+i);
            ui.EndDragPreview();
        }
    }
    [UnityTest]public IEnumerator EveryLandscapePreservesItsPaintingAndProjectsTheRealBoardSelectionAndPointerRange()
    {
        foreach(string map in MapMiniatureArtwork.MapIds)
        {
            ui.Match.Menu();yield return Settled();
            Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"rosie"},961109,map,map));yield return Settled();
            var projection=ui.GameCamera.GetComponent<BoardVisualProjection>();Assert.IsNotNull(projection);Assert.AreEqual(map,projection.MapId);
            var arena=ui.Match.Mapper.GetComponent<CardTableArena>();var nation=arena.GetComponent<NationArenaScenery>();
            Assert.AreEqual(60,nation.TileCount);Assert.AreEqual(map,nation.Artwork.NationId);
            var painting=nation.GetComponentsInChildren<SpriteRenderer>().Single(r=>r.name=="Painted arena panorama");
            Assert.AreSame(nation.Artwork.EnvironmentPlate,painting.sprite);Assert.AreEqual(BoardVisualProjection.EnvironmentLayer,painting.gameObject.layer);
            Assert.AreEqual(BoardVisualProjection.ForMap(map).Convergence!=0,projection.IsProjected);
            if(projection.IsProjected)
            {
                Assert.AreEqual("MonsterPouch/BoardEnvironmentUnlit",painting.sharedMaterial.shader.name);
                Assert.IsTrue(painting.sharedMaterial.shader.isSupported);
                var vp=ui.GameCamera.projectionMatrix*ui.GameCamera.worldToCameraMatrix;
                var expectedVP=painting.sprite.rect.height > painting.sprite.rect.width ?
                    projection.SceneFraming*UnframedProjection(ui.GameCamera) : projection.Warp.inverse*vp;
                var compensation=painting.sharedMaterial.GetMatrix("_BoardWorldUnwarp");
                foreach(var corner in new[]{painting.sprite.bounds.min,painting.sprite.bounds.max,painting.sprite.bounds.center})
                {
                    var world=painting.transform.TransformPoint(corner);var point=new Vector4(world.x,world.y,world.z,1);
                    Assert.Less(Vector4.Distance(vp*compensation*point,expectedVP*point),.0001f,"Painted pixels must retain their original projection and homogeneous UV interpolation.");
                }
            }
            yield return VerifyCornerInput(map);
            string folder=Path.Combine("Logs","local-validation","board-projection");Directory.CreateDirectory(folder);
            yield return new WaitForEndOfFrame();var shot=ScreenCapture.CaptureScreenshotAsTexture();
            try{File.WriteAllBytes(Path.Combine(folder,map+".png"),shot.EncodeToPNG());}finally{Object.Destroy(shot);}
        }
    }
    [UnityTest] public IEnumerator CombatBoardIsCentredAndDoesNotResizeWhenHudRebuilds()
    {
        foreach (var size in new[] { new Vector2Int(540,960), new Vector2Int(720,1600) })
        {
            var device = new InteractionCaptureGameView();
            try
            {
                yield return device.Open(size.x,size.y);
                ui.Match.Menu();
                yield return Settled();
                Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"stein"},961124,"aquarion","aquarion"));
                yield return Settled();
                ui.Match.Ready();
                yield return WaitForCombatZoom();
                var bounds=ui.Match.Mapper.GetComponent<CardTableArena>().BoardWorldBounds;
                Rect Envelope()
                {
                    Vector2 topLeft=ui.GameCamera.WorldToScreenPoint(new Vector3(bounds.xMin,bounds.yMax));
                    Vector2 topRight=ui.GameCamera.WorldToScreenPoint(new Vector3(bounds.xMax,bounds.yMax));
                    Vector2 bottomLeft=ui.GameCamera.WorldToScreenPoint(new Vector3(bounds.xMin,bounds.yMin));
                    Vector2 bottomRight=ui.GameCamera.WorldToScreenPoint(new Vector3(bounds.xMax,bounds.yMin));
                    var lo=Vector2.Min(Vector2.Min(topLeft,topRight),Vector2.Min(bottomLeft,bottomRight));
                    var hi=Vector2.Max(Vector2.Max(topLeft,topRight),Vector2.Max(bottomLeft,bottomRight));
                    return Rect.MinMaxRect(lo.x,lo.y,hi.x,hi.y);
                }
                var before=Envelope();
                Assert.That(Vector2.Distance(before.center,ui.GameCamera.pixelRect.center),Is.LessThan(2f),size+" combat centre");
                yield return new WaitForEndOfFrame();
                var capture=ScreenCapture.CaptureScreenshotAsTexture();
                try
                {
                    string folder=System.IO.Path.Combine(Application.dataPath,"../Logs/local-validation/centrado-20261124");
                    System.IO.Directory.CreateDirectory(folder);
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder,$"combate-{size.x}x{size.y}.png"),capture.EncodeToPNG());
                }
                finally { Object.Destroy(capture); }
                ui.RenderPage();
                yield return null;yield return null;
                var after=Envelope();
                Assert.That(Vector2.Distance(before.size,after.size),Is.LessThan(.1f),"HUD rebuild must not resize the board");
                Assert.That(Vector2.Distance(before.center,after.center),Is.LessThan(.1f));
                foreach(var cell in ui.Match.Board.GetAllCells())
                {
                    var point=ui.GameCamera.WorldToScreenPoint(ui.Match.Mapper.GetWorldPosition(cell));
                    Assert.IsTrue(ui.Match.Mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(ui.GameCamera,point),out var hit));
                    Assert.AreSame(cell,hit,"Centring cannot change the 6x10 board coordinates");
                }
                ui.Match.Menu();
                yield return Settled();
            }
            finally { device.RestoreSelection(); }
            yield return device.WaitForRestoration();
        }
    }

    IEnumerator WaitForCombatZoom()
    {
        var projection = ui.GameCamera.GetComponent<BoardVisualProjection>();
        float deadline = Time.realtimeSinceStartup + 8f;
        while (!projection.CombatFramingComplete && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.IsTrue(projection.CombatFramingComplete, "The combat camera must reach its final pose.");
    }

    [UnityTest] public IEnumerator CasesClearBeforeZoomAndTheNextPreparationRestoresTheBoard()
    {
        Assert.IsTrue(ui.Match.StartMatch("bugaloo", new[]{"rosie"}, 961115, "classic", "classic"));
        yield return Settled();
        var camera = ui.GameCamera;
        var bounds = ui.Match.Mapper.GetComponent<CardTableArena>().BoardWorldBounds;
        float Height() => camera.WorldToScreenPoint(new Vector3(bounds.center.x, bounds.yMax)).y -
            camera.WorldToScreenPoint(new Vector3(bounds.center.x, bounds.yMin)).y;
        var folder = Path.Combine("Logs", "local-validation", "combat-zoom");
#if UNITY_EDITOR
        if(LoadRequestedPlaygroundPlate()) folder=Path.Combine("Logs","local-validation","playground-plate-preview");
#endif
        Directory.CreateDirectory(folder);
        void Capture(string name)
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            try { File.WriteAllBytes(Path.Combine(folder, name + ".png"), shot.EncodeToPNG()); }
            finally { Object.Destroy(shot); }
#if UNITY_EDITOR
            if(ReviewingPlayground)
            {
                var marginCamera=ui.GetComponentsInChildren<Camera>(true).Single(c=>c.name=="Full screen scenery");
                var artBounds=previewRenderer.bounds;
                var mesh=ui.Match.Mapper.GetComponent<NationArenaScenery>().RegisteredFrameRenderer.GetComponent<MeshFilter>();
                using(var output=File.CreateText(Path.Combine(folder,name+"-registro.csv")))
                {
                    void Point(string kind,Vector3 screen) => output.WriteLine(System.FormattableString.Invariant(
                        $"{kind},{screen.x:F3},{Screen.height-screen.y:F3}"));
                    Point("imagen-superior-izquierda",marginCamera.WorldToScreenPoint(new Vector3(artBounds.min.x,artBounds.max.y,artBounds.center.z)));
                    Point("imagen-inferior-derecha",marginCamera.WorldToScreenPoint(new Vector3(artBounds.max.x,artBounds.min.y,artBounds.center.z)));
                    foreach(var v in mesh.sharedMesh.vertices) Point("marco",camera.WorldToScreenPoint(mesh.transform.TransformPoint(v)));
                }
                if (reviewingInstalledArt)
                {
                    var ground = savedProperties.GetVector("_BoardGroundUV");
                    using (var output = File.CreateText(Path.Combine(folder,name+"-suelo.csv")))
                    {
                        foreach (var uv in new[]{Vector2.zero, Vector2.right, Vector2.up, Vector2.one})
                        {
                            var world = new Vector3((uv.x-ground.z)/ground.x,(uv.y-ground.w)/ground.y,0f);
                            var screen = camera.WorldToScreenPoint(world);
                            output.WriteLine(System.FormattableString.Invariant($"{uv.x},{uv.y},{screen.x:F4},{Screen.height-screen.y:F4}"));
                        }
                    }
                }
            }
#endif
        }
        RectTransform Part(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>(true).Last(t=>t.name==name);
        yield return new WaitForEndOfFrame();
        float initial = Height();
        var frame = ui.Match.Mapper.GetComponent<NationArenaScenery>().RegisteredFrameRenderer;
        float FarRimY() => camera.WorldToScreenPoint(frame.bounds.max).y;
        float preparationFarEdge = FarRimY();
        AssertFrameClearsHud(ui);
        Capture("preparacion");
        ui.Match.Ready();
        ui.RenderPage();
        Vector3 coins = Part("Battle resources").position, player = Part("Player round HUD").position;
        bool sawExit = false, sawClear = false, sawZoom = false;
        float deadline = Time.realtimeSinceStartup + 8f;
        var projection = camera.GetComponent<BoardVisualProjection>();
        while (!projection.CombatFramingComplete && Time.realtimeSinceStartup < deadline)
        {
            yield return new WaitForEndOfFrame();
            float alpha = Part("Shared brief").GetComponent<CanvasGroup>().alpha;
            Assert.AreEqual(alpha, Part("Bench drop").GetComponent<CanvasGroup>().alpha, .001f);
            Assert.AreEqual(coins, Part("Battle resources").position);
            Assert.AreEqual(player, Part("Player round HUD").position);
            if (alpha > 0f)
            {
                Assert.AreEqual(preparationFarEdge, FarRimY(), 1f, "Keep the preparation pose while either case is visible.");
                sawExit |= alpha < 1f;
                Assert.AreEqual(initial, Height(), .1f, "The board moved before both cases cleared.");
            }
            else if (!sawClear)
            {
                sawClear = true;
                Assert.AreEqual(initial, Height(), .1f, "Keep the original framing through the final fade frame.");
                Capture("maletines-retirados");
            }
            else if (!sawZoom && Height() > initial + .2f && !projection.CombatFramingComplete)
            {
                sawZoom = true;
                Capture("acercamiento");
                float partialHeight = Height();
                ui.Match.Pause(true);
                ui.RenderPage();
                yield return new WaitForSecondsRealtime(.15f);
                Assert.AreEqual(partialHeight, Height(), .1f);
                ui.Match.Pause(false);
                ui.RenderPage();
            }
        }
        Assert.IsTrue(sawExit && sawClear && sawZoom && projection.CombatFramingComplete);
        float enlarged = Height();
        Assert.Greater(enlarged, initial * 1.1f);
        AssertFrameClearsHud(ui);
        var screenRim = frame.bounds;
        float near = camera.WorldToViewportPoint(screenRim.min).y;
        float far = camera.WorldToViewportPoint(screenRim.max).y;
        // The immediate playable frame clears the controls above. Peripheral
        // medallions and transparent texture padding may now leave the aperture.
        Assert.Greater(far, near, "The frame retains a positive projected height.");
        Capture("combate");
        CheckStandingFigureAcrossRows();
        Debug.Log($"Combat zoom on {Screen.width}x{Screen.height}: board {initial:F1}px to {enlarged:F1}px.");
        for (int i=0; i<300 && ui.Match.Phase==MatchPhase.Combat; i++) ui.Match.Advance(1);
        Assert.AreEqual(MatchPhase.RoundResult, ui.Match.Phase);
        ui.Match.NextRound();
        ui.RenderPage();
        yield return new WaitForEndOfFrame();
        AssertFrameClearsHud(ui);
        Assert.AreEqual(initial, Height(), .1f, "The next preparation must regain its original framing.");
#if UNITY_EDITOR
        if (reviewingInstalledArt)
        {
            var referenceView = new InteractionCaptureGameView();
            try
            {
                yield return referenceView.Open(540,818);
                yield return Settled();
                Assert.That(camera.pixelRect.width, Is.EqualTo(Screen.width).Within(1f));
                Assert.That(camera.pixelRect.height, Is.EqualTo(Screen.height).Within(1f));
                AssertFrameClearsHud(ui);
                yield return new WaitForEndOfFrame();
                Capture("preparacion-540x818");
                ui.Match.Ready();
                ui.RenderPage();
                yield return WaitForCombatZoom();
                AssertFrameClearsHud(ui);
                yield return new WaitForEndOfFrame();
                Capture("combate-540x818");
            }
            finally { referenceView.RestoreSelection(); }
            yield return referenceView.WaitForRestoration();
        }
#endif
    }

    [UnityTest] public IEnumerator PlaygroundFiguresKeepRoyalProportionsWithoutChangingOtherMaps()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(MonsterPouch.Gameplay.Presentation.UnitPresentation);
        var apply = type.GetMethod("ApplyBoardFigureOffset",hidden);
        var baseline = type.GetField("boardBaseline",hidden);
        Assert.IsNotNull(apply); Assert.IsNotNull(baseline);
        var sample = new GameObject("Deterministic board figure");
        var cameraObject = new GameObject("Proportion reference camera");
        var texture = new Texture2D(20,30,TextureFormat.RGBA32,false);
        Sprite sprite = null;
        try
        {
            texture.SetPixels(Enumerable.Repeat(Color.white,20*30).ToArray()); texture.Apply();
            // Known opaque rectangle: width 2, height 3, feet at -0.75, crown at 2.25.
            // The off-centre pivot exercises the foot padding/offset compensation too.
            sprite = Sprite.Create(texture,new Rect(0,0,20,30),new Vector2(.5f,.25f),10,0,SpriteMeshType.FullRect);
            var mapper = sample.AddComponent<BoardWorldMapper>();
            mapper.Configure(null,null,new Vector2(2f,1.5f),Vector2.zero);
            var figure = sample.AddComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();
            figure.enabled = false;
            figure.Configure(null,mapper,null);
            figure.Renderer.sprite = sprite;
            var root = figure.VisualRoot;
            root.localPosition = new Vector3(.07f,.19f,0);
            root.localScale = new Vector3(1.2f,.9f,1);
            Vector3 posePosition = root.localPosition, poseScale = root.localScale;
            const float footPaddingOffset = .37f;
            baseline.SetValue(figure,footPaddingOffset);
            var shadow = figure.ContactShadowRenderer;
            var shadowBounds = shadow.bounds;
            Vector3 shadowPosition = shadow.transform.localPosition, shadowScale = shadow.transform.localScale;
            var camera = cameraObject.AddComponent<Camera>(); camera.enabled = false;
            camera.transform.position = new Vector3(0,0,-10);
            camera.orthographic = true; camera.pixelRect = new Rect(0,0,200,200);
            // Analytic reference is independent of production geometry and sprite catalogs.
            float footY = posePosition.y + footPaddingOffset - .75f*poseScale.y;
            float crownY = posePosition.y + footPaddingOffset + 2.25f*poseScale.y;
            foreach (string map in new[] { "royal","classic","naturalis","aquarion","geothar","volkanar","aireola","lounge","casino-night","classic","royal" })
            foreach (float commonScale in new[] { 1f,.91f })
            {
                // Synthetic anisotropy still exercises the generic compensation;
                // real playground framing is uniform and is checked below.
                float stretch = commonScale == 1f ? 1f : 1.23f;
                camera.projectionMatrix = Matrix4x4.Ortho(-5,5,-5/stretch,5/stretch,.1f,100);
                var lens = camera.projectionMatrix;
                mapper.UprightArtScale = new Vector2(commonScale,commonScale*lens.m00/lens.m11);
                // Production resets the authored pose before each application; preserve that
                // contract when alternating maps, without an animation clock or scene transition.
                root.localPosition = posePosition; root.localScale = poseScale;
                apply.Invoke(figure,null);
                string label = map+"/"+commonScale;
                Assert.Less(Vector3.Distance(root.localScale,new Vector3(poseScale.x,poseScale.y/stretch,poseScale.z)),.00001f,label+" root scale");
                Assert.Less(Vector3.Distance(root.localPosition,new Vector3(posePosition.x,(posePosition.y+footPaddingOffset)/stretch,posePosition.z)),.00001f,label+" root offset");
                var bounds = figure.Renderer.bounds;
                Assert.That(bounds.size.x,Is.EqualTo(2*poseScale.x).Within(.00001f),label+" original width");
                Assert.That(bounds.min.y,Is.EqualTo(footY/stretch).Within(.00001f),label+" feet");
                Assert.That(bounds.max.y,Is.EqualTo(crownY/stretch).Within(.00001f),label+" crown");
                Vector3 ground = camera.WorldToScreenPoint(Vector3.zero);
                float screenFoot = camera.WorldToScreenPoint(new Vector3(bounds.center.x,bounds.min.y,0)).y-ground.y;
                float screenCrown = camera.WorldToScreenPoint(new Vector3(bounds.center.x,bounds.max.y,0)).y-ground.y;
                Assert.That(screenFoot,Is.EqualTo(footY*20).Within(.001f),label+" projected feet");
                Assert.That(screenCrown-screenFoot,Is.EqualTo(3*poseScale.y*20).Within(.001f),label+" projected height");
                Assert.AreEqual(shadowPosition,shadow.transform.localPosition,label+" shadow anchor");
                Assert.AreEqual(shadowScale,shadow.transform.localScale,label+" shadow scale");
                Assert.AreEqual(shadowBounds,shadow.bounds,label+" shadow geometry");
                Assert.AreEqual(Vector3.zero,sample.transform.position,label+" ground anchor");
            }
        }
        finally
        {
            Object.Destroy(sample); Object.Destroy(cameraObject);
            if(sprite!=null) Object.Destroy(sprite);
            Object.Destroy(texture);
        }
        yield break;
    }

    [UnityTest] public IEnumerator PlaygroundBoardKeepsRoyalCellAndFigureProportionsAcrossScreenAspects()
    {
        var reference = new System.Collections.Generic.Dictionary<string, Vector2>();
        foreach (var size in new[] { new Vector2Int(1080,1920), new Vector2Int(540,818), new Vector2Int(812,1760) })
        {
            var device = new InteractionCaptureGameView();
            try
            {
                yield return device.Open(size.x,size.y);
                foreach (string map in new[] { "royal", "classic" })
                {
                    ui.Match.Menu(); yield return Settled();
                    Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[] { "stein" },961117,map,map));
                    yield return Settled();
                    var mapper = ui.Match.Mapper;
                    var lens = ui.GameCamera;
                    Vector2 cellSize = mapper.CellSize;
                    foreach (bool combat in new[] { false,true })
                    {
                        if (combat) { ui.Match.Ready(); yield return WaitForCombatZoom(); }
                        var projection = lens.GetComponent<BoardVisualProjection>();
                        projection.Refresh();
                        Assert.That(mapper.UprightArtScale.y,Is.EqualTo(mapper.UprightArtScale.x).Within(.000001f),map+" upright aspect");
                        Assert.AreEqual(cellSize,mapper.CellSize,map+" logical cell size");
                        Assert.AreEqual(60,ui.Match.Board.GetAllCells().Count());
                        foreach (int row in new[] { 0,5,9 }) foreach (int column in new[] { 0,2,5 })
                        {
                            var cell = ui.Match.Board.GetCell(column,row);
                            Vector3 ground = mapper.GetWorldPosition(cell);
                            float halfX = Mathf.Abs(cellSize.x)*.5f, halfY = Mathf.Abs(cellSize.y)*.5f;
                            // Actual cell edges, independent of the framing implementation.
                            Vector2 left = lens.WorldToScreenPoint(ground-Vector3.right*halfX);
                            Vector2 right = lens.WorldToScreenPoint(ground+Vector3.right*halfX);
                            Vector2 bottom = lens.WorldToScreenPoint(ground-Vector3.up*halfY);
                            Vector2 top = lens.WorldToScreenPoint(ground+Vector3.up*halfY);
                            float cellAspect = (top.y-bottom.y)/(right.x-left.x);
                            const float delta = .01f;
                            float dx = (lens.WorldToScreenPoint(ground+Vector3.right*delta).x-lens.WorldToScreenPoint(ground-Vector3.right*delta).x)/(2f*delta);
                            float dy = (lens.WorldToScreenPoint(ground+Vector3.up*delta).y-lens.WorldToScreenPoint(ground-Vector3.up*delta).y)/(2f*delta);
                            string key = size+"/"+combat+"/"+column+","+row;
                            var measured = new Vector2(cellAspect,dy/dx);
                            if (map == "royal") reference[key] = measured;
                            else
                            {
                                Assert.That(measured.x/reference[key].x,Is.EqualTo(1f).Within(.001f),key+" real cell aspect");
                                Assert.That(measured.y/reference[key].y,Is.EqualTo(1f).Within(.001f),key+" upright figure aspect");
                            }
                            Assert.IsTrue(mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(lens,lens.WorldToScreenPoint(ground)),out var hit));
                            Assert.AreSame(cell,hit);
                        }
                        AssertFrameClearsHud(ui);
                    }
                }
            }
            finally { device.RestoreSelection(); }
            yield return device.WaitForRestoration();
        }
    }

    [UnityTest] public IEnumerator AllNineMapsHaveTheSamePlayableCornersAndOpticalZoomInBothPhases()
    {
        Assert.AreEqual(9,MapMiniatureArtwork.MapIds.Count);
        foreach (var size in new[] { new Vector2Int(1080,1920), new Vector2Int(540,818), new Vector2Int(812,1760) })
        {
            var device = new InteractionCaptureGameView();
            var reference = new System.Collections.Generic.Dictionary<bool,Vector2[]>();
            try
            {
                yield return device.Open(size.x,size.y);
                // Cas Hotel is the measured composition reference. Every other nation,
                // including Parque and Aireola, must occupy these same physical pixels.
                foreach (string map in new[] { "lounge" }.Concat(MapMiniatureArtwork.MapIds.Where(id=>id!="lounge")))
                {
                    ui.Match.Menu(); yield return Settled();
                    Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[] { "stein" },961117,map,map));
                    yield return Settled();
                    var mapper = ui.Match.Mapper;
                    var lens = ui.GameCamera;
                    var bounds = mapper.GetComponent<CardTableArena>().BoardWorldBounds;
                    Vector2 logicalCell = mapper.CellSize;
                    Vector2[] prep = null;
                    foreach (bool combat in new[] { false,true })
                    {
                        if (combat) { ui.Match.Ready(); yield return WaitForCombatZoom(); }
                        lens.GetComponent<BoardVisualProjection>().Refresh();
                        var corners = new[] {
                            (Vector2)lens.WorldToScreenPoint(new Vector3(bounds.xMin,bounds.yMax)),
                            (Vector2)lens.WorldToScreenPoint(new Vector3(bounds.xMax,bounds.yMax)),
                            (Vector2)lens.WorldToScreenPoint(new Vector3(bounds.xMax,bounds.yMin)),
                            (Vector2)lens.WorldToScreenPoint(new Vector3(bounds.xMin,bounds.yMin)) };
                        string label = size+" "+map+" "+(combat?"combat":"preparation");
                        if (map == "lounge") reference[combat] = corners;
                        var expected = reference[combat];
                        for (int i=0;i<4;i++) Assert.LessOrEqual(Vector2.Distance(corners[i],expected[i]),1f,label+" corner "+i);
                        Assert.That(corners[1].x-corners[0].x,Is.EqualTo(expected[1].x-expected[0].x).Within(1f),label+" far width");
                        Assert.That(corners[2].x-corners[3].x,Is.EqualTo(expected[2].x-expected[3].x).Within(1f),label+" near width");
                        Assert.That(corners[0].y-corners[3].y,Is.EqualTo(expected[0].y-expected[3].y).Within(1f),label+" height");
                        Assert.AreEqual(logicalCell,mapper.CellSize,label+" logical cells");
                        Assert.AreEqual(60,ui.Match.Board.GetAllCells().Count());
                        foreach (var cell in ui.Match.Board.GetAllCells())
                        {
                            var world = mapper.GetWorldPosition(cell);
                            Assert.IsTrue(mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(lens,lens.WorldToScreenPoint(world)),out var hit));
                            Assert.AreSame(cell,hit,label+" corner input");
                        }
                        if (!combat) prep = corners;
                        else
                        {
                            float zoom = (corners[0].y-corners[3].y)/(prep[0].y-prep[3].y);
                            Assert.That(zoom,Is.EqualTo(1.12f).Within(.001f),label+" uniform optical approach");
                            Assert.That((corners[1].x-corners[0].x)/(prep[1].x-prep[0].x),Is.EqualTo(zoom).Within(.001f),label+" no width deformation");
                        }
                        if (size.x == 1080)
                        {
                            // Independently measured pre-change Cas Hotel capture.
                            // A final screen affine must magnify every pairwise
                            // displacement equally; its placement may fit the HUD.
                            var native = combat ? new[] { new Vector2(279.6557f,583.2958f),new Vector2(800.3443f,583.2958f),new Vector2(829.2715f,1348.9619f),new Vector2(250.7285f,1348.9619f) } :
                                new[] { new Vector2(307.5497f,562.3398f),new Vector2(772.4503f,562.3398f),new Vector2(798.2781f,1245.9703f),new Vector2(281.7220f,1245.9703f) };
                            Vector2 first = new Vector2(corners[0].x,Screen.height-corners[0].y);
                            for (int i=1;i<4;i++)
                            {
                                Vector2 actual = new Vector2(corners[i].x,Screen.height-corners[i].y) - first;
                                Assert.LessOrEqual(Vector2.Distance(actual,(native[i]-native[0])*1.4f),1.1f,label+" complete-scene optical zoom "+i);
                            }
                            Assert.That((corners[2].x-corners[3].x)/lens.pixelRect.width,
                                Is.GreaterThan(combat ? .73f : .65f),label+" useful phone board width");
                        }
                        AssertFrameClearsHud(ui);
                        CheckSharedSceneLayers();
#if UNITY_EDITOR
                        CheckWholeSceneOpticalAffine();
#endif
                    }
                }
            }
            finally { device.RestoreSelection(); }
            yield return device.WaitForRestoration();
        }
    }

#if UNITY_EDITOR
    void CheckWholeSceneOpticalAffine()
    {
        var lens=ui.GameCamera;
        var projection=lens.GetComponent<BoardVisualProjection>();
        var scenery=ui.GetComponentsInChildren<Camera>(true).Single(c=>c.name=="Full screen scenery");
        var painting=ui.Match.Mapper.GetComponent<NationArenaScenery>().EnvironmentRenderer;
        var mapper=ui.Match.Mapper;
        var logicalSize=mapper.CellSize;
        var logicalPositions=ui.Match.Board.GetAllCells().Select(mapper.GetWorldPosition).ToArray();
        Vector2 Pixel(Camera camera, Vector4 clip) => camera.pixelRect.min+Vector2.Scale(
            new Vector2(clip.x/clip.w,clip.y/clip.w)*.5f+Vector2.one*.5f,camera.pixelRect.size);
        Vector2[] Snapshot()
        {
            var points=new System.Collections.Generic.List<Vector2>();
            var boardVP=lens.projectionMatrix*lens.worldToCameraMatrix;
            var sceneryVP=scenery.projectionMatrix*scenery.worldToCameraMatrix;
            foreach(var world in logicalPositions) points.Add(lens.WorldToScreenPoint(world));
            foreach(var actor in ui.Match.Actors.Values) points.Add(lens.WorldToScreenPoint(actor.transform.position));
            var compensation=painting.sharedMaterial.GetMatrix("_BoardWorldUnwarp");
            foreach(float u in new[]{0f,.5f,1f})
            foreach(float v in new[]{0f,.5f,1f})
            {
                var paintedPoint=new Vector4(Mathf.Lerp(painting.bounds.min.x,painting.bounds.max.x,u),
                    Mathf.Lerp(painting.bounds.min.y,painting.bounds.max.y,v),painting.bounds.center.z,1);
                points.Add(Pixel(lens,boardVP*compensation*paintedPoint));
                points.Add(Pixel(scenery,sceneryVP*paintedPoint));
                var ground=new Vector4((u-.5f)*20f,(v-.5f)*20f,0,1);
                points.Add(Pixel(scenery,sceneryVP*projection.SceneryGroundWarp*ground));
            }
            return points.ToArray();
        }
        float saved=projection.ArtworkReviewSceneZoom;
        try
        {
            projection.ArtworkReviewSceneZoom=1f;projection.Refresh();
            var before=Snapshot();
            projection.ArtworkReviewSceneZoom=1.4f;projection.Refresh();
            var after=Snapshot();
            Assert.AreEqual(before.Length,after.Length);
            Vector2 translation=after[0]-before[0]*1.4f;
            for(int i=1;i<after.Length;i++)
                Assert.Less(Vector2.Distance(after[i],before[i]*1.4f+translation),1.1f,
                    projection.MapId+" "+ui.Match.Phase+" scene landmark "+i);
            Assert.AreEqual(logicalSize,mapper.CellSize,"Optical zoom changed logical cell size.");
            CollectionAssert.AreEqual(logicalPositions,ui.Match.Board.GetAllCells().Select(mapper.GetWorldPosition).ToArray());
        }
        finally { projection.ArtworkReviewSceneZoom=saved;projection.Refresh(); }
    }
#endif

    // Compare physical pixels from the two independently configured cameras,
    // including points beyond the board where the separate scenery is visible.
    void CheckSharedSceneLayers()
    {
        var lens = ui.GameCamera;
        var scenery = ui.GetComponentsInChildren<Camera>(true).Single(c=>c.name=="Full screen scenery");
        var projection = lens.GetComponent<BoardVisualProjection>();
        var nation = ui.Match.Mapper.GetComponent<NationArenaScenery>();
        var bounds = ui.Match.Mapper.GetComponent<CardTableArena>().BoardWorldBounds;
        var boardVP = lens.projectionMatrix * lens.worldToCameraMatrix;
        var sceneryVP = scenery.projectionMatrix * scenery.worldToCameraMatrix;
        var painting = nation.EnvironmentRenderer;
        var compensation = painting.sharedMaterial.GetMatrix("_BoardWorldUnwarp");
        Vector2 Pixel(Camera camera, Vector4 clip) => camera.pixelRect.min + Vector2.Scale(
            new Vector2(clip.x/clip.w,clip.y/clip.w)*.5f+Vector2.one*.5f,camera.pixelRect.size);
        foreach (float u in new[]{-.4f,0f,.5f,1f,1.4f})
        foreach (float v in new[]{-.4f,0f,.5f,1f,1.4f})
        {
            var ground = new Vector4(bounds.xMin+u*bounds.width,bounds.yMin+v*bounds.height,0,1);
            Vector2 boardPixel = Pixel(lens,boardVP*ground);
            Vector2 cutoutPixel = Pixel(scenery,sceneryVP*projection.SceneryGroundWarp*ground);
            Assert.Less(Vector2.Distance(boardPixel,cutoutPixel),1.1f,"A ground cutout slipped relative to the board.");
            var paintedPoint = new Vector4(Mathf.LerpUnclamped(painting.bounds.min.x,painting.bounds.max.x,u),
                Mathf.LerpUnclamped(painting.bounds.min.y,painting.bounds.max.y,v),painting.bounds.center.z,1);
            Vector2 fromBoard = Pixel(lens,boardVP*compensation*paintedPoint);
            Vector2 fromScenery = Pixel(scenery,sceneryVP*paintedPoint);
            Assert.Less(Vector2.Distance(fromBoard,fromScenery),1.1f,"The painting changed position between cameras.");
        }
    }

    void CheckStandingFigureAcrossRows()
    {
        var mapper = ui.Match.Mapper;
        var lens = ui.GameCamera;
        var actor = ui.Match.Actors[ui.Match.Player.Monster];
        var figure = actor.GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();
        var shadow = figure.ContactShadowRenderer;
        Vector3 origin = actor.transform.position;
        bool originalSide = mapper.Flipped;
        float width = Mathf.Abs(mapper.CellSize.x);
        float Span(Vector3 left, Vector3 right) => lens.WorldToScreenPoint(right).x - lens.WorldToScreenPoint(left).x;
        try
        {
            foreach (bool flipped in new[] { false, true })
            {
                mapper.Flipped = flipped;
                Vector3 start = mapper.GetWorldPosition(ui.Match.Board.GetCell(2, 0));
                Vector3 end = mapper.GetWorldPosition(ui.Match.Board.GetCell(2, BoardManager.Height - 1));
                float firstCell = 0, firstFigure = 0, firstShadow = 0, lastRatio = 1;
                for (int step = 0; step <= 72; step++)
                {
                    Vector3 ground = Vector3.Lerp(start, end, step / 72f);
                    actor.transform.position = ground;
                    float cell = Span(ground - Vector3.right*width*.5f, ground + Vector3.right*width*.5f);
                    float figureWidth = Span(actor.transform.TransformPoint(Vector3.left*.5f), actor.transform.TransformPoint(Vector3.right*.5f));
                    var contact = shadow.bounds;
                    float shadowWidth = Span(contact.center - Vector3.right*contact.extents.x, contact.center + Vector3.right*contact.extents.x);
                    Assert.Less(Vector2.Distance(lens.WorldToScreenPoint(ground),lens.WorldToScreenPoint(contact.center)), .6f);
                    if (step == 0) { firstCell = cell; firstFigure = figureWidth; firstShadow = shadowWidth; continue; }
                    float ratio = cell / firstCell;
                    Assert.AreEqual(ratio, figureWidth / firstFigure, .001f);
                    Assert.AreEqual(ratio, shadowWidth / firstShadow, .001f);
                    Assert.That((ratio - lastRatio) * (flipped ? 1 : -1), Is.InRange(.0001f,.002f));
                    lastRatio = ratio;
                }
                Assert.That(flipped ? 1 / lastRatio : lastRatio, Is.InRange(.90f, .92f));
            }
        }
        finally { mapper.Flipped = originalSide; actor.transform.position = origin; }
    }

    [UnityTest] public IEnumerator MeasuredFramingTracksBothRoundPhasesAcrossPhoneTabletAndLandscape()
    {
        string folder = Path.Combine("Logs", "local-validation", "perspectiva-20261115");
        Directory.CreateDirectory(folder);
        foreach (var size in new[]{new Vector2Int(720,1280),new Vector2Int(720,1440),new Vector2Int(720,1600),
                     new Vector2Int(768,1024),new Vector2Int(750,1200),new Vector2Int(960,540),
                     new Vector2Int(700,1440),new Vector2Int(1096,1440),
                     new Vector2Int(1080,1920),new Vector2Int(2160,3840),new Vector2Int(812,1760)})
        {
            var device = new InteractionCaptureGameView();
            try
            {
                yield return device.Open(size.x,size.y);
                ui.Match.Menu();
                yield return Settled();
                Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"rosie"},961115,"naturalis","naturalis"));
                yield return Settled();
                var bounds=ui.Match.Mapper.GetComponent<CardTableArena>().BoardWorldBounds;
                var lens=ui.GameCamera;
                float farBefore=0, nearBefore=0;
                Vector2 anchorBefore=default;
                Matrix4x4 preparedScene = Matrix4x4.identity;
                foreach(bool combat in new[]{false,true})
                {
                    if (combat) { ui.Match.Ready(); yield return WaitForCombatZoom(); }
                    Assert.AreEqual(combat?MonsterPouch.Gameplay.Match.MatchPhase.Combat:MonsterPouch.Gameplay.Match.MatchPhase.Preparation,ui.Match.Phase);
                    var painting=ui.Match.Mapper.GetComponent<NationArenaScenery>().EnvironmentRenderer;
                    Vector2 tl=lens.WorldToScreenPoint(new Vector3(bounds.xMin,bounds.yMax));
                    Vector2 tr=lens.WorldToScreenPoint(new Vector3(bounds.xMax,bounds.yMax));
                    Vector2 bl=lens.WorldToScreenPoint(new Vector3(bounds.xMin,bounds.yMin));
                    Vector2 br=lens.WorldToScreenPoint(new Vector3(bounds.xMax,bounds.yMin));
                    if (!combat)
                    {
                        anchorBefore=tl;
                        preparedScene=lens.GetComponent<BoardVisualProjection>().SceneFraming;
                    }
                    if (painting.sprite.rect.height > painting.sprite.rect.width)
                        CheckPortraitPainting(painting,anchorBefore,tl,combat?(tl.y-bl.y)/(farBefore-nearBefore):1f,preparedScene);
                    float ratio=(tr.x-tl.x)/(br.x-bl.x);
                    Assert.That(ratio,Is.InRange(combat ? .825f : .895f,.905f),size.ToString());
                    Assert.IsTrue(lens.pixelRect.Contains(tl)&&lens.pixelRect.Contains(br));
                    foreach(var cell in ui.Match.Board.GetAllCells())
                    {
                        var point=lens.WorldToScreenPoint(ui.Match.Mapper.GetWorldPosition(cell));
                        Assert.IsTrue(ui.Match.Mapper.TryGetCell(BoardVisualProjection.ScreenToWorldPlane(lens,point),out var hit));
                        Assert.AreSame(cell,hit);
                    }
                    if(combat)
                    {
                        Assert.That((tl.y-bl.y)/(farBefore-nearBefore),Is.InRange(1.10f,1.25f));
                        AssertFrameClearsHud(ui);
                    }
                    else { farBefore=tl.y;nearBefore=bl.y; AssertFrameClearsHud(ui); }
                    string prefix=Path.Combine(folder,size.x+"x"+size.y+(combat?"-combate":"-preparacion"));
                    File.WriteAllText(prefix+".txt",System.FormattableString.Invariant($"fondo/frente={ratio:F4}\naltura/pantalla={(tl.y-bl.y)/size.y:F4}\nancho frontal/pantalla={(br.x-bl.x)/size.x:F4}\n"));
                    yield return new WaitForEndOfFrame();
                    var frame=ScreenCapture.CaptureScreenshotAsTexture();
                    try { File.WriteAllBytes(prefix+".png",frame.EncodeToPNG()); } finally { Object.Destroy(frame); }
                }
            }
            finally { device.RestoreSelection(); }
            yield return device.WaitForRestoration();
        }
    }

    public static void AssertFrameClearsHud(LocalGameUI game)
    {
        var lens=game.GameCamera;
        var nation=game.Match.Mapper.GetComponent<NationArenaScenery>();
        var frame=nation.GetComponentsInChildren<MeshFilter>().Single(mesh=>mesh.name=="Nation continuous environment");
        var corners=new Vector3[4];
        var controls=game.CanvasRoot.GetComponentsInChildren<RectTransform>();
        float minY=lens.pixelRect.yMin, maxY=lens.pixelRect.yMax;
        string lowerControl = game.Match.Phase == MatchPhase.Preparation ? "Brief tray" : "Battle resources";
        foreach(string name in new[]{lowerControl,"Player round HUD","Enemy round HUD","Clock","Eronya tiebreak token"})
        {
            var control=controls.SingleOrDefault(item=>item.name==name);
            if(control==null && (name=="Eronya tiebreak token" || name=="Player round HUD" && game.Match.Phase==MatchPhase.Preparation)) continue;
            Assert.IsNotNull(control,name);
            control.GetWorldCorners(corners);
            if(name==lowerControl || name=="Player round HUD")
                minY=Mathf.Max(minY,RectTransformUtility.WorldToScreenPoint(null,corners[1]).y);
            else maxY=Mathf.Min(maxY,RectTransformUtility.WorldToScreenPoint(null,corners[0]).y);
        }
        var viewport=lens.pixelRect;
        float margin=8f*viewport.width/540f;
        // Use the actual mesh along every playable edge. Peripheral ornament
        // rows and transparent padding no longer determine the size of the world.
        // The physical eight-pixel guard independently verifies space for the
        // adjoining rail and taps, without reusing the camera's fit envelope.
        var boardBounds=game.Match.Mapper.GetComponent<CardTableArena>().BoardWorldBounds;
        int checkedVertices=0;
        foreach(var vertex in frame.sharedMesh.vertices)
        {
            Vector3 world=frame.transform.TransformPoint(vertex);
            const float epsilon=.001f;
            if (world.x<boardBounds.xMin-epsilon || world.x>boardBounds.xMax+epsilon ||
                world.y<boardBounds.yMin-epsilon || world.y>boardBounds.yMax+epsilon) continue;
            checkedVertices++;
            Vector3 point=lens.WorldToScreenPoint(world);
            string label=nation.Artwork.NationId+" "+game.Match.Phase+" "+point;
            Assert.That(point.x,Is.InRange(viewport.xMin+margin,viewport.xMax-margin),label);
            Assert.That(point.y,Is.InRange(minY+margin,maxY-margin),label);
        }
        Assert.GreaterOrEqual(checkedVertices,24,"The actual frame must still surround the complete 6x10 board.");
    }


    static Matrix4x4 UnframedProjection(Camera camera)
    {
        float half=camera.orthographicSize, width=half*camera.aspect;
        return Matrix4x4.Ortho(-width,width,-half,half,camera.nearClipPlane,camera.farClipPlane)*camera.worldToCameraMatrix;
    }

    static Vector2 TransformPixel(Camera camera, Matrix4x4 affine, Vector2 pixel)
    {
        var viewport=camera.pixelRect;
        Vector2 uv=new Vector2((pixel.x-viewport.xMin)/viewport.width,(pixel.y-viewport.yMin)/viewport.height);
        Vector3 clip=affine.MultiplyPoint(new Vector3(uv.x*2-1,uv.y*2-1));
        return viewport.min+Vector2.Scale((Vector2)clip*.5f+Vector2.one*.5f,viewport.size);
    }

    void CheckPortraitPainting(SpriteRenderer painting,Vector2 prepAnchor,Vector2 currentAnchor,float zoom,Matrix4x4 preparedScene)
    {
        var camera=ui.GameCamera;
        var scenery=ui.GetComponentsInChildren<Camera>(true).Single(c=>c.name=="Full screen scenery");
        var unwarped=camera.projectionMatrix*camera.worldToCameraMatrix*painting.sharedMaterial.GetMatrix("_BoardWorldUnwarp");
        var coverage=painting.sharedMaterial.GetVector("_BoardPaintingCoverage");
        Rect play=camera.pixelRect, outer=scenery.pixelRect;
        Vector2 source=painting.sprite.rect.size;
        Vector2 picture=source*Mathf.Min(play.width/source.x,play.height/source.y);
        foreach (float u in new[]{0f,.5f,1f})
        foreach (float v in new[]{0f,.5f,1f})
        {
            var bounds=painting.bounds;
            var world=new Vector4(Mathf.Lerp(bounds.min.x,bounds.max.x,u),Mathf.Lerp(bounds.min.y,bounds.max.y,v),bounds.center.z,1);
            var clip=unwarped*world;
            var actual=play.min+Vector2.Scale(new Vector2(clip.x,clip.y)/clip.w*.5f+Vector2.one*.5f,play.size);
            var prepared=play.center+Vector2.Scale(new Vector2(u-.5f,v-.5f),picture);
            var enlargedPrepared=TransformPixel(camera,preparedScene,prepared);
            var expected=currentAnchor+(enlargedPrepared-prepAnchor)*zoom;
            Assert.Less(Vector2.Distance(actual,expected),1.05f,"A painted landmark slipped relative to the board.");
            Assert.Less(Vector2.Distance(scenery.WorldToScreenPoint(world),expected),1.05f,"The two cameras sample different parts of the painting.");
        }
        Vector2 centre=currentAnchor+(TransformPixel(camera,preparedScene,play.center)-prepAnchor)*zoom;
        Vector2 outerHalf=Vector2.Scale(picture,new Vector2(coverage.x,coverage.y))*(.5f*zoom*preparedScene.m00);
        Assert.LessOrEqual((centre-outerHalf).x,outer.xMin+1.05f);
        Assert.LessOrEqual((centre-outerHalf).y,outer.yMin+1.05f);
        Assert.GreaterOrEqual((centre+outerHalf).x,outer.xMax-1.05f);
        Assert.GreaterOrEqual((centre+outerHalf).y,outer.yMax-1.05f);
    }

    [UnityTest] public IEnumerator PortraitLandmarksFollowTheBoardThroughoutZoomAndImpact()
    {
        var match=ui.Match;
        Assert.IsTrue(match.StartMatch("bugaloo",new[]{"rosie"},961115,"naturalis","naturalis"));
        yield return Settled();
        var arena=match.Mapper.GetComponent<CardTableArena>();
        var nation=arena.GetComponent<NationArenaScenery>();
        var original=nation.Artwork;
        var temp=Object.Instantiate(original);
        var texture=new Texture2D(90,160);
        var sprite=Sprite.Create(texture,new Rect(0,0,90,160),Vector2.one*.5f,100,0,SpriteMeshType.FullRect);
        var camera=ui.GameCamera;var projection=camera.GetComponent<BoardVisualProjection>();
        try
        {
            temp.EnvironmentPlate=sprite;
            nation.Configure(arena,camera,temp);nation.SetVisible(true);
            var painting=nation.EnvironmentRenderer;
            BoardVisualProjection.SetMap(camera,temp.NationId,arena.BoardWorldBounds,true,painting,nation.RegisteredFrameRenderer);
            var b=arena.BoardWorldBounds;
            Vector2 Far() => camera.WorldToScreenPoint(new Vector3(b.xMin,b.yMax));
            Vector2 Near() => camera.WorldToScreenPoint(new Vector3(b.xMin,b.yMin));
            var prepFar=Far(); float prepHeight=prepFar.y-Near().y;
            var preparedScene=projection.SceneFraming;
            void Check()
            {
                var far=Far();
                CheckPortraitPainting(painting,prepFar,far,(far.y-Near().y)/prepHeight,preparedScene);
                CheckSharedSceneLayers();
            }
            Check();
            match.Ready();
            float end=Time.realtimeSinceStartup+10f;
            while(!projection.CombatFramingComplete && Time.realtimeSinceStartup<end)
            { yield return new WaitForEndOfFrame(); Check(); }
            Assert.IsTrue(projection.CombatFramingComplete);
            Assert.Greater(Far().y-Near().y,prepHeight*1.1f);
            projection.SetShakeOffset(new Vector2(.19f,-.14f));projection.Refresh();
            Check();
        }
        finally
        {
            projection.SetShakeOffset(Vector2.zero);
            nation.Configure(arena,camera,original);nation.SetVisible(true);
            BoardVisualProjection.SetMap(camera,original.NationId,arena.BoardWorldBounds,true,nation.EnvironmentRenderer,nation.RegisteredFrameRenderer);
            Object.Destroy(temp);Object.Destroy(sprite);Object.Destroy(texture);
        }
    }

    [UnityTest]public IEnumerator FlippedOpponentPerspectiveUsesTheSameInverseAndProjectedCornerRange()
    {
        Assert.IsTrue(ui.Match.StartOnlineMatch(BoardSide.Red,"bugaloo",new[]{"rosie"},"popow",new[]{"atori"},961110,"naturalis","naturalis"));
        yield return Settled();Assert.IsTrue(ui.Match.Mapper.Flipped);yield return VerifyCornerInput("naturalis-red");
    }
}
