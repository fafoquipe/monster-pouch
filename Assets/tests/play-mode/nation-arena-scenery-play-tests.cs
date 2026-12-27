using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class NationArenaSceneryPlayTests
{
    Scene scene;
    GameObject root;
    BoardManager board;
    BoardWorldMapper mapper;
    CardTableArena arena;
    Camera camera;
    Sprite frameSprite;
    NationArenaScenery scenery;

    [UnitySetUp] public IEnumerator Setup()
    {
        // Isolated cosmetic fixture: no LocalGameUI, profile, PlayerPrefs writes or match start.
        scene = SceneManager.CreateScene("Nation scenery fixture");
        root = new GameObject("Nation fixture"); SceneManager.MoveGameObjectToScene(root, scene);
        board = root.AddComponent<BoardManager>(); mapper = root.AddComponent<BoardWorldMapper>();
        mapper.Configure(board, root.transform, new Vector2(1.4f, -1.2f), new Vector2(-3.5f, 5.4f));
        var cameraObject = new GameObject("Nation fixture camera"); SceneManager.MoveGameObjectToScene(cameraObject, scene);
        cameraObject.transform.SetParent(root.transform); camera = cameraObject.AddComponent<Camera>();
        camera.orthographic = true; camera.orthographicSize = 12.2f; camera.aspect = 540f / 960;
        camera.transform.position = new Vector3(0, 0, -10); camera.enabled = false;
        var frame = new GameObject("table-frame", typeof(SpriteRenderer)); SceneManager.MoveGameObjectToScene(frame, scene);
        frame.transform.SetParent(root.transform); frame.transform.localScale = new Vector3(10.4f, 14, 1);
        frameSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(.5f, .5f), Texture2D.whiteTexture.width);
        frame.GetComponent<SpriteRenderer>().sprite = frameSprite;
        arena = root.AddComponent<CardTableArena>();
        SetField("board", board); SetField("mapper", mapper); SetField("arenaCamera", camera); SetField("applied", true);
        scenery = root.AddComponent<NationArenaScenery>();
        yield return null;
    }
    void SetField(string name, object value) => typeof(CardTableArena).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(arena, value);
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if (root != null) Object.Destroy(root);
        if (frameSprite != null) Object.Destroy(frameSprite);
        yield return null;
        if (scene.IsValid() && scene.isLoaded) yield return SceneManager.UnloadSceneAsync(scene);
    }

    [TestCase(false)] [TestCase(true)]
    public void PaintedCanvasVerticesMatchNativeInverseTransformWithNestedTransforms(bool nested)
    {
        var art = CardTableTheme.NationArtwork(TableStyle.Naturalis);
        scenery.Configure(arena, camera, art);
        var parent = new GameObject("Registered mesh transform parent");
        parent.transform.SetParent(root.transform, false);
        var target = new GameObject("Registered mesh transform target");
        target.transform.SetParent(parent.transform, false);
        var mesh = new Mesh();
        try
        {
            if(nested)
            {
                parent.transform.localPosition = new Vector3(2.1f,-1.3f,.2f);
                parent.transform.localRotation = Quaternion.Euler(0,0,17);
                parent.transform.localScale = new Vector3(1.17f,.83f,1);
                target.transform.localPosition = new Vector3(-.4f,.3f,0);
                target.transform.localRotation = Quaternion.Euler(0,0,-13);
                target.transform.localScale = new Vector3(-.8f,1.2f,1);
            }
            var source = new Rect(.13f,.07f,.72f,.8f);
            var placement = new Rect(-.035f,.02f,1.1f,.95f);
            typeof(NationArenaScenery).GetMethod("FillPaintedCanvasMesh",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(scenery,new object[]{mesh,target.transform,source,placement,art.PaintedBoardQuad});
            var vertices = mesh.vertices;
            Assert.AreEqual(33*65,vertices.Length);
            var inverse = NationArenaScenery.PaintedCanvasToBoard(art.PaintedBoardQuad);
            var boardBounds = arena.BoardWorldBounds;
            float maxError = 0;
            // Reference the previous native Transform operation for every lattice
            // point, including rotations, non-uniform scale and mirrored parents.
            for(int row=0;row<=64;row++)
                for(int column=0;column<=32;column++)
                {
                    float u=column/32f,v=row/64f;
                    var mapped=inverse.MultiplyPoint(new Vector3(source.x+u*source.width,source.y+v*source.height,0));
                    float x=placement.x+mapped.x*placement.width;
                    float topDownY=1-placement.y-(1-mapped.y)*placement.height;
                    var world=new Vector3(boardBounds.xMin+x*boardBounds.width,boardBounds.yMax-topDownY*boardBounds.height,0);
                    var expected=target.transform.InverseTransformPoint(world);
                    maxError=Mathf.Max(maxError,Vector3.Distance(expected,vertices[row*33+column]));
                }
            Assert.LessOrEqual(maxError,.0001f,"Cached matrix must preserve every registered vertex.");
        }
        finally
        {
            Object.DestroyImmediate(mesh);
            Object.DestroyImmediate(parent);
        }
    }

    [Test] public void RegisteredFramesUseBilinearSamplingWhenMagnified()
    {
        Material frameMaterial = null;
        foreach (TableStyle style in System.Enum.GetValues(typeof(TableStyle)))
        {
            var art = CardTableTheme.NationArtwork(style);
            scenery.Configure(arena, camera, art);
            frameMaterial = scenery.GetComponentsInChildren<MeshRenderer>(true)
                .Select(renderer => renderer.sharedMaterial)
                .Single(material => material.mainTexture == art.RegisteredFrame);
            Assert.AreEqual(FilterMode.Bilinear, art.RegisteredFrame.filterMode, art.NationId);
            Assert.AreEqual(0f, frameMaterial.GetFloat("_PixelSize"), art.NationId);
        }

        // Measure an edge between two texels in the actual shader. The two samples
        // straddling its centre should blend only for the painted frames.
        var sample = new Texture2D(2, 1, TextureFormat.RGBA32, false, true);
        var probe = new Texture2D(64, 4, TextureFormat.RGBA32, false, true);
        var target = RenderTexture.GetTemporary(64, 4, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
        var material = new Material(frameMaterial);
        var previous = RenderTexture.active;
        try
        {
            sample.SetPixels(new[]{Color.black, Color.white});
            sample.Apply(); sample.filterMode = FilterMode.Bilinear; sample.wrapMode = TextureWrapMode.Clamp;
            material.mainTexture = sample;
            material.SetVector("_CropRect", new Vector4(0,0,1,1));
            foreach (float block in new[]{0f, 1f})
            {
                material.SetFloat("_PixelSize", block);
                RenderTexture.active = target; GL.Clear(false, true, Color.black);
                GL.PushMatrix();
                try
                {
                    GL.LoadOrtho();
                    Assert.IsTrue(material.SetPass(0));
                    GL.Begin(GL.QUADS); GL.Color(Color.white);
                    GL.TexCoord2(0,0); GL.Vertex3(0,0,0);
                    GL.TexCoord2(1,0); GL.Vertex3(1,0,0);
                    GL.TexCoord2(1,1); GL.Vertex3(1,1,0);
                    GL.TexCoord2(0,1); GL.Vertex3(0,1,0);
                    GL.End();
                }
                finally { GL.PopMatrix(); }
                probe.ReadPixels(new Rect(0,0,64,4),0,0); probe.Apply();
                float left = probe.GetPixel(31,2).r, right = probe.GetPixel(32,2).r;
                if (block == 0)
                {
                    Assert.That(left, Is.InRange(.15f,.85f));
                    Assert.That(right - left, Is.InRange(.001f,.18f));
                }
                else
                {
                    Assert.Less(left,.03f); Assert.Greater(right,.97f);
                }
            }
        }
        finally
        {
            RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
            Object.Destroy(material); Object.Destroy(probe); Object.Destroy(sample);
        }
    }

    [UnityTest] public IEnumerator NineOriginalEnvironmentsKeepRealCellCentersAndNeverInterceptBoardInput()
    {
        Vector2 cellSize = mapper.CellSize, offset = mapper.BoardOffset;
        Vector3 cameraPosition = camera.transform.position; float size = camera.orthographicSize;
        string preference = PlayerPrefs.GetString(CardTableTheme.PreferenceKey, "");
        foreach (string id in new[] { "naturalis", "aquarion", "geothar", "volkanar", "royal", "casino-night", "lounge", "classic", "aireola" })
        {
            var art = Resources.Load<NationBoardArtwork>("MonsterPouch/Styles/Nations/" + id);
            Assert.IsNotNull(art, id); Assert.AreEqual(id, art.NationId);
            Assert.IsNotNull(art.Miniature); Assert.IsNotNull(art.LobbyBackground);
            Assert.IsNotNull(art.CombatPanorama);
            Assert.IsNotNull(art.CombatPortrait, id + " needs a composition that retains its environment on phones.");
            Assert.AreNotSame(art.CombatPanorama.texture, art.Miniature.texture, "The supplied miniature is distinct from combat artwork.");
            Assert.AreSame(art.CombatPanorama.texture, art.LobbyBackground.texture, "The lobby crop must not duplicate the bitmap.");
            scenery.Configure(arena, camera, art);
            if (id == "naturalis") Assert.IsFalse(scenery.IsVisible, "Configure must not activate a map on its own.");
            scenery.SetVisible(true); yield return null;
            Assert.AreEqual(60, scenery.TileCount);
            Assert.IsTrue(scenery.UsesContinuousArtwork);
            Assert.IsEmpty(scenery.GetComponentsInChildren<Collider>());
            Assert.IsEmpty(scenery.GetComponentsInChildren<Collider2D>());
            // Decorative overlays such as Volkanar's dormant seams may draw over the scene,
            // but every Graphic must allow pointer input to reach the board underneath.
            foreach(var graphic in scenery.GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
                Assert.IsFalse(graphic.raycastTarget,id+" scenery intercepts board input: "+graphic.name);
            Assert.AreEqual(2, scenery.GetComponentsInChildren<MeshRenderer>().Length);
            foreach (bool flipped in new[] { false, true })
            {
                mapper.Flipped = flipped;
                AssertOpaqueGrid(scenery, arena, mapper);
                AssertPaintedApronIsOutsidePlay(id);
            }
            mapper.Flipped = false;
            var environment = scenery.GetComponentsInChildren<MeshFilter>().Single(r => r.name == "Nation continuous environment");
            Assert.IsTrue(scenery.UsesPaintedGrid);
            Assert.AreEqual(0, art.GridLine.a, "Do not draw a second grid over the original.");
            Assert.IsFalse(scenery.GetComponentsInChildren<SpriteRenderer>().Any(r => r.name.StartsWith("Nation grid ")));
            AssertPaintedIntersectionsMatchLogicalCorners(environment, art);
            if (art.FrameMasksPlayablePath)
            {
                var path = scenery.GetComponentsInChildren<MeshRenderer>().Single(r => r.name == "Nation uniform playable cells");
                Assert.Less(scenery.EnvironmentRenderer.sortingOrder, path.sortingOrder, id);
                Assert.Greater(environment.GetComponent<MeshRenderer>().sortingOrder, path.sortingOrder, id);
            }
            var active = scenery.ActiveCombatArtwork;
            Assert.AreSame(Screen.width < Screen.height ? art.CombatPortrait : art.CombatPanorama, active);
            Assert.AreEqual(cellSize, mapper.CellSize); Assert.AreEqual(offset, mapper.BoardOffset);
            AssertPaintedApronIsOutsidePlay(id);
            Assert.AreEqual(cameraPosition, camera.transform.position); Assert.AreEqual(size, camera.orthographicSize);
            Assert.AreEqual(preference, PlayerPrefs.GetString(CardTableTheme.PreferenceKey, ""));
        }
        Assert.AreNotSame(Resources.Load<NationBoardArtwork>("MonsterPouch/Styles/Nations/aireola").CombatPanorama,
            Resources.Load<NationBoardArtwork>("MonsterPouch/Styles/Nations/royal").CombatPanorama);
    }

    void AssertPaintedIntersectionsMatchLogicalCorners(MeshFilter environment, NationBoardArtwork art)
    {
        var mesh = environment.sharedMesh; var vertices = mesh.vertices; var uv = mesh.uv;
        Assert.AreEqual(77, art.PaintedGrid.Length);
        Assert.AreEqual(165, vertices.Length, "The full original is one connected mesh, including its border.");
        var sprite = scenery.ActiveCombatArtwork; var source = sprite.textureRect;
        var logical = arena.BoardPortraitBounds;
        for (int row = 0; row <= 10; row++) for (int column = 0; column <= 6; column++)
        {
            int index = (row + 2) * 11 + column + 2;
            var actual = arena.PortraitPoint(environment.transform.TransformPoint(vertices[index]));
            var expected = new Vector2(logical.xMin + column * logical.width / 6, logical.yMin + row * logical.height / 10);
            Assert.Less(Vector2.Distance(expected, actual), .0001f, art.NationId + " painted crossing " + column + "," + row);
            var pixel = new Vector2((uv[index].x * sprite.texture.width - source.x) / source.width,
                (source.yMax - uv[index].y * sprite.texture.height) / source.height);
            if (art.FrameMasksPlayablePath && art.RegisteredOpening.width > 0)
            {
                Assert.That(uv[index].x, Is.EqualTo(Mathf.Lerp(art.RegisteredOpening.xMin, art.RegisteredOpening.xMax,
                    column / 6f)).Within(.000001f), "An open rim has no X displacement or shear.");
                if (row == 0 || row == 10)
                    Assert.That(1 - uv[index].y, Is.EqualTo(row == 0 ? art.RegisteredOpening.yMin : art.RegisteredOpening.yMax).Within(.000001f));
            }
            else Assert.Less(Vector2.Distance(art.PaintedGrid[row * 7 + column], pixel), .000001f);
        }
        if (art.FrameMasksPlayablePath && art.RegisteredOpening.width > 0)
        {
            float unitsPerTexel = arena.BoardWorldBounds.width / (art.RegisteredOpening.width * art.RegisteredFrame.width);
            for (int row = 0; row < 14; row++)
            for (int col = 0; col < 10; col++)
            {
                int i = row * 11 + col;
                var here = environment.transform.TransformPoint(vertices[i]);
                var right = environment.transform.TransformPoint(vertices[i + 1]) - here;
                var down = environment.transform.TransformPoint(vertices[i + 11]) - here;
                Assert.Less(Mathf.Abs(right.y) + Mathf.Abs(down.x), .00001f, "Rim quads must be orthogonal everywhere.");
                Assert.That(right.x / ((uv[i+1].x-uv[i].x)*art.RegisteredFrame.width),
                    Is.EqualTo(unitsPerTexel).Within(.00001f), "A horizontal ornament changed width.");
                Assert.That(uv[i].y-uv[i+11].y, Is.GreaterThan(0), "A vertical UV strip folded.");
                if (row < 4 || row >= 10)
                    Assert.That(-down.y / ((uv[i].y-uv[i+11].y)*art.RegisteredFrame.height),
                        Is.EqualTo(unitsPerTexel).Within(.00001f), "Corner, crown and lower ornaments must have uniform scale.");
            }
        }
        AssertOpaqueGrid(scenery, arena, mapper);
    }

    public static void AssertOpaqueGrid(NationArenaScenery scenery, CardTableArena arena, BoardWorldMapper mapper)
    {
        var pads = scenery.GetComponentsInChildren<MeshFilter>().Where(r => r.name == "Nation uniform playable cells").ToArray();
        Assert.AreEqual(1, pads.Length, "One opaque mesh for all playable cells.");
        Assert.IsFalse(scenery.GetComponentsInChildren<SpriteRenderer>().Any(r => r.name.StartsWith("Nation tile ")));
        var pad = pads[0]; var mesh = pad.sharedMesh; var vertices = mesh.vertices;
        Assert.AreEqual(60 * 16, vertices.Length); Assert.AreEqual(60 * 54, mesh.triangles.Length);
        Assert.IsTrue(mesh.colors.All(c => c.a == 1), "No baked checkerboard may show through.");
        Assert.AreEqual(18, pad.GetComponent<MeshRenderer>().sortingOrder);
        var cellMaterial=pad.GetComponent<MeshRenderer>().sharedMaterial;
        var grain=scenery.Artwork.BoardCellGrain;
        Assert.AreSame(grain!=null?grain:Texture2D.whiteTexture,cellMaterial.mainTexture);
        if(grain!=null)
        {
            Assert.AreEqual(FilterMode.Bilinear,grain.filterMode);
            Assert.AreEqual(0,cellMaterial.GetFloat("_PixelSize"));
            Assert.AreEqual(1,cellMaterial.GetFloat("_Saturation"));
            Assert.AreEqual(vertices.Length,mesh.uv.Length);
            foreach(var uv in mesh.uv)
            {
                Assert.That(uv.x,Is.InRange(.5f/grain.width-.000001f,1-.5f/grain.width+.000001f));
                Assert.That(uv.y,Is.InRange(.5f/grain.height-.000001f,1-.5f/grain.height+.000001f));
            }
        }
        var bounds = arena.BoardWorldBounds;
        var mappedCells = new System.Collections.Generic.HashSet<BoardCell>();
        for (int tile = 0; tile < 60; tile++)
        {
            var world = vertices.Skip(tile * 16).Take(16).Select(pad.transform.TransformPoint).ToArray();
            float left = world.Min(p => p.x), right = world.Max(p => p.x);
            float bottom = world.Min(p => p.y), top = world.Max(p => p.y);
            Assert.That(left, Is.GreaterThanOrEqualTo(bounds.xMin - .00001f));
            Assert.That(right, Is.LessThanOrEqualTo(bounds.xMax + .00001f));
            Assert.That(bottom, Is.GreaterThanOrEqualTo(bounds.yMin - .00001f));
            Assert.That(top, Is.LessThanOrEqualTo(bounds.yMax + .00001f));
            Assert.That(right - left, Is.EqualTo(Mathf.Abs(mapper.CellSize.x)).Within(.00001f));
            Assert.That(top - bottom, Is.EqualTo(Mathf.Abs(mapper.CellSize.y)).Within(.00001f));
            var center = new Vector3((left + right) * .5f, (top + bottom) * .5f);
            Assert.IsTrue(mapper.TryGetCell(center, out var cell)); Assert.IsTrue(mappedCells.Add(cell));
            Assert.Less(Vector3.Distance(center, mapper.GetWorldPosition(cell)), .00001f);
            float area = 0; var triangles = mesh.triangles;
            for (int i = tile * 54; i < (tile + 1) * 54; i += 3)
            {
                var a = pad.transform.TransformPoint(vertices[triangles[i]]);
                var b = pad.transform.TransformPoint(vertices[triangles[i + 1]]);
                var c = pad.transform.TransformPoint(vertices[triangles[i + 2]]);
                float signed = Vector3.Cross(b - a, c - a).z;
                Assert.Greater(signed, 0, "No folded or degenerate tile triangles.");
                area += signed * .5f;
            }
            Assert.That(area, Is.EqualTo((right - left) * (top - bottom)).Within(.00001f));
            if (tile % 6 < 5)
                for (int row = 0; row < 4; row++)
                    Assert.AreEqual(vertices[tile * 16 + row * 4 + 3], vertices[(tile + 1) * 16 + row * 4], "Shared column edge has no gap.");
            if (tile / 6 < 9)
                for (int column = 0; column < 4; column++)
                    Assert.AreEqual(vertices[tile * 16 + 12 + column], vertices[(tile + 6) * 16 + column], "Shared row edge has no gap.");
        }
        Assert.AreEqual(60, mappedCells.Count);
        Assert.That(pad.GetComponent<MeshRenderer>().bounds.min.x, Is.EqualTo(bounds.xMin).Within(.00001f));
        Assert.That(pad.GetComponent<MeshRenderer>().bounds.max.x, Is.EqualTo(bounds.xMax).Within(.00001f));
        Assert.That(pad.GetComponent<MeshRenderer>().bounds.min.y, Is.EqualTo(bounds.yMin).Within(.00001f));
        Assert.That(pad.GetComponent<MeshRenderer>().bounds.max.y, Is.EqualTo(bounds.yMax).Within(.00001f));
    }

    void AssertPaintedApronIsOutsidePlay(string id)
    {
        // The continuous painting extends past the grid. Those extra strips never
        // become partial rows/columns or selectable cells, including near corners.
        var bounds = arena.BoardWorldBounds;
        float inset = Mathf.Min(Mathf.Abs(mapper.CellSize.x), Mathf.Abs(mapper.CellSize.y)) * .01f;
        for (int column = 0; column < BoardManager.Width; column++)
        {
            float x = bounds.xMin + (column + .5f) * bounds.width / BoardManager.Width;
            Assert.IsTrue(mapper.TryGetCell(new Vector3(x, bounds.yMin + inset), out _), id + " bottom playable edge");
            Assert.IsTrue(mapper.TryGetCell(new Vector3(x, bounds.yMax - inset), out _), id + " top playable edge");
            Assert.IsFalse(mapper.TryGetCell(new Vector3(x, bounds.yMin - inset), out _), id + " bottom decorative apron");
            Assert.IsFalse(mapper.TryGetCell(new Vector3(x, bounds.yMax + inset), out _), id + " top decorative apron");
        }
        for (int row = 0; row < BoardManager.Height; row++)
        {
            float y = bounds.yMin + (row + .5f) * bounds.height / BoardManager.Height;
            Assert.IsTrue(mapper.TryGetCell(new Vector3(bounds.xMin + inset, y), out _), id + " left playable edge");
            Assert.IsTrue(mapper.TryGetCell(new Vector3(bounds.xMax - inset, y), out _), id + " right playable edge");
            Assert.IsFalse(mapper.TryGetCell(new Vector3(bounds.xMin - inset, y), out _), id + " left decorative apron");
            Assert.IsFalse(mapper.TryGetCell(new Vector3(bounds.xMax + inset, y), out _), id + " right decorative apron");
        }
    }

    [UnityTest] public IEnumerator ReconfigureAndCameraViewportChangesPreserveTheRegisteredComposition()
    {
        var art = Resources.Load<NationBoardArtwork>("MonsterPouch/Styles/Nations/naturalis");
        scenery.Configure(arena, camera, art); scenery.SetVisible(true);
        var originalTiles = scenery.GetComponentsInChildren<MeshFilter>().Select(r => r.GetInstanceID()).ToArray();
        var originalGrid = arena.BoardPortraitBounds;
        scenery.Configure(arena, camera, art);
        CollectionAssert.AreEqual(originalTiles, scenery.GetComponentsInChildren<MeshFilter>().Select(r => r.GetInstanceID()).ToArray());
        var originalMesh = scenery.GetComponentsInChildren<MeshFilter>().Single(r => r.name == "Nation continuous environment").sharedMesh;
        var originalVertices = originalMesh.vertices;
        camera.aspect = 16f / 9; yield return null;
        Assert.AreEqual(originalGrid, arena.BoardPortraitBounds); Assert.AreEqual(60, scenery.TileCount);
        var mesh = scenery.GetComponentsInChildren<MeshFilter>().Single(r => r.name == "Nation continuous environment").sharedMesh;
        var active = scenery.ActiveCombatArtwork;
        var source = active.textureRect; var tex = active.texture;
        foreach (Vector2 uv in mesh.uv)
        {
            Assert.That(uv.x, Is.InRange(source.xMin / tex.width, source.xMax / tex.width));
            Assert.That(uv.y, Is.InRange(source.yMin / tex.height, source.yMax / tex.height));
        }
        Assert.Greater(mesh.bounds.size.x, arena.BoardWorldBounds.width);
        Assert.Greater(mesh.bounds.size.y, arena.BoardWorldBounds.height);
        Assert.AreSame(Screen.width < Screen.height ? art.CombatPortrait : art.CombatPanorama, active,
            "The desktop game viewport also has portrait dimensions; only the display selects the composition.");
        CollectionAssert.AreEqual(originalVertices, mesh.vertices, "Widening the camera must not move or distort painted corners.");
        camera.aspect = 32f / 9; yield return null;
        CollectionAssert.AreEqual(originalVertices, mesh.vertices, "Ultrawide uses outer atmosphere instead of enlarging the courtyard.");
        foreach(var viewport in new[]{new Rect(.341796875f,0,.31640625f,1),new Rect(0,.09f,1,.82f),new Rect(.42f,0,.16f,1)})
        {
            camera.rect=viewport;yield return null;
            CollectionAssert.AreEqual(originalVertices,mesh.vertices,"Viewport changes must not stretch ANY painted vertex, including the outside strips.");
            AssertPaintedIntersectionsMatchLogicalCorners(scenery.GetComponentsInChildren<MeshFilter>().Single(r => r.name == "Nation continuous environment"),art);
            Assert.AreEqual(originalGrid,arena.BoardPortraitBounds);
        }
        scenery.SetVisible(false); Assert.IsFalse(scenery.IsVisible);
        scenery.Configure(arena, camera, art); Assert.IsFalse(scenery.IsVisible);
        scenery.SetVisible(true); Assert.IsTrue(scenery.IsVisible);
    }
}

public sealed class RegisteredFramePathPlayTests
{
    LocalGameUI ui;
    EronyaMapTestAccount account;

    [UnitySetUp] public IEnumerator Setup()
    {
        account = new EronyaMapTestAccount(50);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);
        ui.Match.enabled = false;
        yield return Settle();
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        try { if (ui != null) { ui.CloseModal(); ui.Match.Menu(); } }
        finally { account?.Dispose(); }
        yield return null;
    }

    IEnumerator Settle()
    {
        yield return null;
        yield return null;
        float until = Time.realtimeSinceStartup + 30;
        while ((LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive) && Time.realtimeSinceStartup < until)
            yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        Assert.IsFalse(ui.MapTransitionActive);
    }

    [UnityTest] public IEnumerator FourPathCornersStayUnderEachRegisteredRimAcrossBothRoundPhases()
    {
        int maps = 0;
        foreach (string id in MapMiniatureArtwork.MapIds)
        {
            var art = Resources.Load<NationBoardArtwork>("MonsterPouch/Styles/Nations/" + id);
            if (!art.FrameMasksPlayablePath) continue;
            maps++;
            ui.Match.Menu();
            yield return Settle();
            Assert.IsTrue(ui.Match.StartMatch("bugaloo", new[]{"rosie"}, 961115, id, id), id);
            yield return Settle();
            var arena = ui.Match.Mapper.GetComponent<CardTableArena>();
            var scenery = ui.Match.Mapper.GetComponent<NationArenaScenery>();
            var meshes = scenery.GetComponentsInChildren<MeshFilter>();
            var frame = meshes.Single(m => m.name == "Nation continuous environment");
            var path = meshes.Single(m => m.name == "Nation uniform playable cells");
            Assert.AreSame(art.RegisteredFrame, frame.GetComponent<MeshRenderer>().sharedMaterial.mainTexture, id);
            Assert.Less(scenery.EnvironmentRenderer.sortingOrder, path.GetComponent<MeshRenderer>().sortingOrder, id);
            Assert.Less(path.GetComponent<MeshRenderer>().sortingOrder, frame.GetComponent<MeshRenderer>().sortingOrder, id);
            var frameVertices = frame.sharedMesh.vertices;
            var pathVertices = path.sharedMesh.vertices;
            var bounds = arena.BoardWorldBounds;
            foreach (bool combat in new[]{false,true})
            {
                if (combat)
                {
                    ui.Match.Ready();
                    yield return new WaitForSeconds(.65f);
                    Assert.AreEqual(MonsterPouch.Gameplay.Match.MatchPhase.Combat, ui.Match.Phase, id);
                }
                foreach (int row in new[]{0,10})
                foreach (int col in new[]{0,6})
                {
                    int frameIndex = (row + 2) * 11 + col + 2;
                    int cell = Mathf.Min(row,9)*6 + Mathf.Min(col,5);
                    int pathIndex = cell*16 + (row == 0 ? 0 : 12) + (col == 0 ? 0 : 3);
                    Vector2 a = ui.GameCamera.WorldToScreenPoint(frame.transform.TransformPoint(frameVertices[frameIndex]));
                    Vector2 b = ui.GameCamera.WorldToScreenPoint(path.transform.TransformPoint(pathVertices[pathIndex]));
                    Vector2 expected = ui.GameCamera.WorldToScreenPoint(new Vector3(col == 0 ? bounds.xMin : bounds.xMax,
                        row == 0 ? bounds.yMax : bounds.yMin));
                    string location = $"{id}, {ui.Match.Phase}, corner {col},{row}";
                    Assert.Less(Vector2.Distance(a,expected), .45f, location + " rim misses logical corner");
                    Assert.Less(Vector2.Distance(b,expected), .45f, location + " path protrudes at logical corner");
                }
            }
        }
        Assert.Greater(maps,0,"Enable at least one reviewed open frame for this test.");
    }
}
