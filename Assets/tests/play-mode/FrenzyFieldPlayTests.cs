using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class FrenzyFieldPlayTests
{
    LocalGameUI ui;
    InteractionCaptureGameView view;
    EronyaMapTestAccount account;
    bool languageSaved, spanish;
    string language;
    const string LanguageKey = "monster-pouch.language";

    [UnitySetUp] public IEnumerator SetUp()
    {
        languageSaved = PlayerPrefs.HasKey(LanguageKey);
        language = PlayerPrefs.GetString(LanguageKey);
        spanish = GameText.Spanish;
        account = new EronyaMapTestAccount(0);
        GameText.SetLanguage(true);
        CardTableTheme.Select(TableStyle.Naturalis);
        view = new InteractionCaptureGameView();
        yield return view.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);
        ui.Match.enabled = false;
        yield return WaitForMap();
        ui.CloseModal();
    }

    [UnityTearDown] public IEnumerator TearDown()
    {
        if (ui != null)
        {
            ui.CloseModal();
            ui.Match.Menu();
            yield return null;
        }
        account?.Dispose();
        GameText.SetLanguage(spanish);
        if (languageSaved) PlayerPrefs.SetString(LanguageKey,language);
        else PlayerPrefs.DeleteKey(LanguageKey);
        PlayerPrefs.Save();
        view?.RestoreSelection();
        if (view != null) yield return view.WaitForRestoration();
    }

    IEnumerator WaitForMap()
    {
        float deadline = Time.realtimeSinceStartup + 40;
        while ((LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive) && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive);
    }

    void StartRound(float window)
    {
        var match = ui.Match;
        // Exercise only this scene's runtime configuration. An eight-second fixture keeps both teams on the field.
        Assert.IsFalse(ReferenceEquals(Resources.Load<MatchConfig>("MonsterPouch/MatchConfig"), match.Config));
        match.Config.Frenzy.Enabled = true;
        match.Config.Frenzy.DurationSeconds = window;
        Assert.IsTrue(match.StartMatch("alveyr",new[]{"palista"},10429,"naturalis","naturalis"), match.Notice);
        match.Ready();
        Assert.AreEqual(MatchPhase.Combat,match.Phase);
        typeof(CombatSimulation).GetProperty("TimeoutTickLimit",BindingFlags.Instance|BindingFlags.NonPublic)
            .SetValue(match.Simulation,80);
    }

    Transform Widget(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>()
        .FirstOrDefault(r => r.name == name);
    FrenzyFieldGraphic Field => Object.FindFirstObjectByType<FrenzyFieldGraphic>();
    string CaptureDirectory => Path.GetFullPath(Path.Combine(Application.dataPath,"..","Logs","frenzy-field"));

    IEnumerator Capture(string name)
    {
        yield return null;
        yield return null;
        Canvas.ForceUpdateCanvases();
        Directory.CreateDirectory(CaptureDirectory);
        string path = Path.Combine(CaptureDirectory,name+".png");
        var previous = File.GetLastWriteTimeUtc(path);
        ScreenCapture.CaptureScreenshot(path);
        for (int frame=0; frame<180; frame++)
        {
            yield return null;
            if (File.Exists(path) && File.GetLastWriteTimeUtc(path) > previous && new FileInfo(path).Length > 1024) yield break;
        }
        Assert.Fail("Missing GameView capture: "+path);
    }

    [UnityTest] public IEnumerator ClockFieldAndParticlesFollowTheRound()
    {
        var match = ui.Match;
        StartRound(5);
        match.Advance(2.91f);
        yield return Capture("01-naturalis-antes");
        Assert.IsFalse(match.Simulation.Frenzy.IsActive);
        Assert.IsNull(Field);
        Assert.IsNull(Widget("Frenzy clock"));

        match.Advance(.40f);
        yield return Capture("02-naturalis-entrada");
        Assert.IsTrue(match.Simulation.Frenzy.IsActive);
        var field = Field;
        Assert.IsNotNull(field);
        Assert.IsFalse(field.raycastTarget);
        Assert.AreEqual("5",Widget("Clock").GetComponentsInChildren<Text>().Single(t=>t.text!="FRENESÍ").text);
        Assert.IsNull(Widget("Frenzy clock"));
        var timer=Widget("Clock").GetComponentsInChildren<Text>().Single();
        Assert.Greater(timer.color.r,2*timer.color.g);
        Assert.AreEqual(0,ui.GetComponent<PhaseCountdownHud>().VisibleNumber);
        var mesh = field.canvasRenderer.GetMesh();
        Assert.Greater(mesh.vertexCount,50);
        var vertices = mesh.vertices;
        var arena = match.Mapper.GetComponent<CardTableArena>();
        var interior = arena.BoardWorldBounds;
        float margin = match.Mapper.CellSize.x*.30f;
        for (int i=0;i<vertices.Length;i++)
        {
            var world = field.transform.TransformPoint(vertices[i]);
            Assert.IsFalse(world.x>interior.xMin+margin && world.x<interior.xMax-margin &&
                world.y>interior.yMin+margin && world.y<interior.yMax-margin,"Frenzy geometry entered the play area.");
        }
        float elapsed = match.Simulation.PresentationElapsed;
        Widget("Battle pause").GetComponent<Button>().onClick.Invoke();
        match.Advance(1.4f);
        yield return Capture("03-naturalis-pausa");
        Assert.IsTrue(match.Paused);
        Assert.AreEqual(elapsed,match.Simulation.PresentationElapsed);
        CollectionAssert.AreEqual(vertices,field.canvasRenderer.GetMesh().vertices);
        Widget("CONTINUAR").GetComponent<Button>().onClick.Invoke();
        Assert.IsFalse(match.Paused);
        match.Advance(1.21f);
        yield return Capture("04-naturalis-reanudacion");
        Assert.Greater(match.Simulation.PresentationElapsed,elapsed);
        Assert.IsFalse(vertices.SequenceEqual(field.canvasRenderer.GetMesh().vertices));
        Assert.IsTrue(Widget("Clock").GetComponentsInChildren<Text>().Any(t=>t.text=="4"));

        foreach (TableStyle style in Enum.GetValues(typeof(TableStyle)))
        {
            if (style == TableStyle.Naturalis) continue;
            CardTableTheme.Select(style);
            ui.RenderPage();
            yield return WaitForMap();
            yield return Capture("mapa-"+CardTableTheme.MapId(style));
            Assert.IsTrue(field.isActiveAndEnabled);
        }

        CardTableTheme.Select(TableStyle.Naturalis);
        ui.RenderPage();
        yield return WaitForMap();
        match.Advance(4);
        Assert.AreEqual(MatchPhase.RoundResult,match.Phase);
        match.Advance(.75f);
        yield return Capture("05-naturalis-fin");
        Assert.IsNull(Field);
        Assert.IsNull(Widget("Frenzy clock"));
    }

    [UnityTest] public IEnumerator EditedWindowAndEarlyVictoryUseSimulationState()
    {
        var match = ui.Match;
        StartRound(2);
        match.Advance(5.91f);
        yield return null; yield return null;
        Assert.IsFalse(match.Simulation.Frenzy.IsActive);
        Assert.IsNull(Field);
        match.Advance(.13f);
        yield return null; yield return null;
        Assert.IsTrue(match.Simulation.Frenzy.IsActive);
        Assert.IsNotNull(Field);
        foreach (var unit in match.Actors.Values.Where(a=>a.Side==match.RivalSide)) unit.ApplyDamage(unit.CurrentHealth);
        match.Advance(.2f);
        yield return null; yield return null;
        Assert.AreEqual(MatchPhase.RoundResult,match.Phase);
        Assert.IsNull(Field);
        Assert.IsNull(Widget("Frenzy clock"));
    }

    void MakeDecisive()
    {
        typeof(MatchController).GetProperty("PlayerWins").SetValue(ui.Match,ui.Match.WinsToWin-1);
        typeof(MatchController).GetProperty("BotWins").SetValue(ui.Match,ui.Match.WinsToWin-1);
    }

    [UnityTest] public IEnumerator DecisiveAmbientStartsInCombatAndKeepsTheRealFrenzyClock()
    {
        var match = ui.Match;
        match.Config.Frenzy.Enabled = true; match.Config.Frenzy.DurationSeconds = 5;
        Assert.IsTrue(match.StartMatch("alveyr",new[]{"palista"},10429,"naturalis","naturalis"),match.Notice);
        MakeDecisive();
        yield return null; yield return null;
        Assert.AreEqual(MatchPhase.Preparation,match.Phase); Assert.IsNull(Field); Assert.IsNull(Widget("Frenzy clock"));
        match.Ready();
        typeof(CombatSimulation).GetProperty("TimeoutTickLimit",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(match.Simulation,80);
        yield return null; yield return null;
        var field = Field; Assert.IsNotNull(field); Assert.IsFalse(match.Simulation.Frenzy.IsActive);
        Assert.IsNull(Widget("Frenzy clock"),"Ambient intensity must not advertise a gameplay frenzy.");
        match.Advance(2.91f); yield return null; yield return null;
        Assert.AreSame(field,Field); Assert.IsNull(Widget("Frenzy clock"));
        match.Advance(.4f); yield return null; yield return null;
        Assert.IsTrue(match.Simulation.Frenzy.IsActive); Assert.AreSame(field,Field);
        Assert.IsNull(Widget("Frenzy clock"));
        var timer=Widget("Clock").GetComponentsInChildren<Text>().Single();
        Assert.Greater(timer.color.r,2*timer.color.g);
        foreach (var unit in match.Actors.Values.Where(a=>a.Side==match.RivalSide)) unit.ApplyDamage(unit.CurrentHealth);
        match.Advance(.2f); yield return null; yield return null;
        Assert.AreEqual(MatchPhase.MatchResult,match.Phase); Assert.IsNull(Field); Assert.IsNull(Widget("Frenzy clock"));
    }

    [UnityTest] public IEnumerator DecisiveVictoryBeforeFrenzyClearsAmbientAndNewMatchStartsClean()
    {
        StartRound(5); MakeDecisive(); yield return null; yield return null;
        Assert.IsNotNull(Field); Assert.IsFalse(ui.Match.Simulation.Frenzy.IsActive); Assert.IsNull(Widget("Frenzy clock"));
        foreach (var unit in ui.Match.Actors.Values.Where(a=>a.Side==ui.Match.RivalSide)) unit.ApplyDamage(unit.CurrentHealth);
        ui.Match.Advance(.2f); yield return null; yield return null;
        Assert.IsNull(Field); Assert.IsNull(Widget("Frenzy clock"));
        ui.Match.Menu(); StartRound(5); yield return null; yield return null;
        Assert.IsFalse(FrenzyFieldGraphic.IsDecisiveScore(ui.Match.PlayerWins,ui.Match.BotWins,ui.Match.WinsToWin));
        Assert.IsNull(Field); Assert.IsNull(Widget("Frenzy clock"));
    }
}


// Geometry contracts independent of scene, screenshots and account preferences.
public sealed class FrenzyGeometryTests
{
    [Test] public void CellGrainKeepsEstablishedMaterialAndBilinearFiltering()
    {
        var obj = new GameObject("Cell grain material", typeof(NationArenaScenery));
        var art = ScriptableObject.CreateInstance<MonsterPouch.Gameplay.Presentation.NationBoardArtwork>();
        var grain = new Texture2D(8, 8, TextureFormat.RGBA32, false, true);
        try
        {
            var scenery = obj.GetComponent<NationArenaScenery>();
            typeof(NationArenaScenery).GetField("artwork", BindingFlags.Instance|BindingFlags.NonPublic).SetValue(scenery, art);
            var method = typeof(NationArenaScenery).GetMethod("CellMaterial", BindingFlags.Instance|BindingFlags.NonPublic);
            var legacy = (Material)method.Invoke(scenery, null);
            art.BoardCellGrain = grain; grain.filterMode = FilterMode.Point;
            var material = (Material)method.Invoke(scenery, null);
            Assert.AreSame(grain, material.mainTexture); Assert.AreEqual(FilterMode.Bilinear, grain.filterMode);
            Assert.AreEqual(0, material.GetFloat("_PixelSize")); Assert.AreEqual(1, material.GetFloat("_Saturation"));
            Assert.AreSame(legacy.shader, material.shader);
            art.BoardCellGrain = null; Assert.AreSame(legacy, method.Invoke(scenery, null));
        }
        finally { Object.DestroyImmediate(obj); Object.DestroyImmediate(art); Object.DestroyImmediate(grain); }
    }

    [Test] public void FissurePropertyBlockSurvivesZoomAndEnvironmentRebuild()
    {
        var board = new GameObject("Projection board", typeof(Camera));
        var side = new GameObject("Projection scenery", typeof(Camera));
        var old = new GameObject("Environment", typeof(SpriteRenderer));
        var replacement = new GameObject("Rebuilt environment", typeof(SpriteRenderer));
        var texture = new Texture2D(4,4);
        var material = Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial");
        try
        {
            var camera = board.GetComponent<Camera>(); camera.orthographic = true;
            side.GetComponent<Camera>().orthographic = true;
            var renderer = old.GetComponent<SpriteRenderer>(); renderer.sharedMaterial = material;
            var block = new MaterialPropertyBlock(); block.SetTexture("_BoardFissureTex", texture);
            block.SetVector("_BoardGroundUV",new Vector4(.2f,.4f,.15f,.46f)); renderer.SetPropertyBlock(block);
            BoardVisualProjection.SetMap(camera,"volkanar",new Rect(-3,-5,6,10),true,renderer);
            BoardVisualProjection.Connect(camera,side.GetComponent<Camera>());
            camera.orthographicSize *= 1.2f; camera.GetComponent<BoardVisualProjection>().Refresh();
            renderer.GetPropertyBlock(block);
            Assert.AreSame(texture,block.GetTexture("_BoardFissureTex"));
            Assert.AreEqual(new Vector4(.2f,.4f,.15f,.46f),block.GetVector("_BoardGroundUV"));
            Assert.IsTrue(renderer.sharedMaterial.IsKeywordEnabled("BOARD_GROUND_FISSURES"));
            var rebuilt = replacement.GetComponent<SpriteRenderer>(); rebuilt.sharedMaterial = material; rebuilt.SetPropertyBlock(block);
            BoardVisualProjection.SetMap(camera,"volkanar",new Rect(-3,-5,6,10),true,rebuilt);
            rebuilt.GetPropertyBlock(block); Assert.AreSame(texture,block.GetTexture("_BoardFissureTex"));
            Assert.IsTrue(rebuilt.sharedMaterial.IsKeywordEnabled("BOARD_GROUND_FISSURES"));
            rebuilt.SetPropertyBlock(null); camera.GetComponent<BoardVisualProjection>().Refresh();
            Assert.IsFalse(rebuilt.sharedMaterial.IsKeywordEnabled("BOARD_GROUND_FISSURES"));
        }
        finally
        {
            Object.DestroyImmediate(board); Object.DestroyImmediate(side); Object.DestroyImmediate(old);
            Object.DestroyImmediate(replacement); Object.DestroyImmediate(texture);
        }
    }

    static readonly Rect Bounds = new Rect(-3, -5, 6, 10);
    static UnityEngine.UI.VertexHelper Geometry(FrenzyFieldGraphic field)
    {
        var mesh = new UnityEngine.UI.VertexHelper();
        typeof(FrenzyFieldGraphic).GetMethod("OnPopulateMesh", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(field, new object[] { mesh });
        return mesh;
    }

    static string Signature(UnityEngine.UI.VertexHelper mesh)
    {
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < mesh.currentVertCount; i++)
        {
            var vertex = new UIVertex(); mesh.PopulateUIVertex(ref vertex, i);
            text.Append(vertex.position.ToString("F5")).Append(vertex.color.ToString());
        }
        return text.ToString();
    }

    [Test] public void DormantCracksStayOnInternalSeamsAndDoNotCaptureInput()
    {
        var obj = new GameObject("Crack contract", typeof(RectTransform), typeof(FrenzyFieldGraphic));
        try
        {
            var field = obj.GetComponent<FrenzyFieldGraphic>(); field.raycastTarget = false;
            field.PresentAmbient(Bounds);
            using (var mesh = Geometry(field))
            {
                Assert.Greater(mesh.currentVertCount, 1500); Assert.Less(mesh.currentVertCount, 4000);
                for (int i = 0; i < mesh.currentVertCount; i++)
                {
                    var vertex = new UIVertex(); mesh.PopulateUIVertex(ref vertex, i);
                    var point = obj.transform.TransformPoint(vertex.position);
                    float dx = Mathf.Abs(point.x - Mathf.Round(point.x));
                    float dy = Mathf.Abs(point.y - Mathf.Round(point.y));
                    Assert.LessOrEqual(Mathf.Min(dx, dy), .0201f, "Dormant crack left the cell seam.");
                    Assert.That(point.x, Is.InRange(-3.02f, 3.02f));
                    Assert.That(point.y, Is.InRange(-5.02f, 5.02f));
                    Assert.LessOrEqual(vertex.color.a, 123);
                }
                Assert.IsFalse(field.raycastTarget);
            }
        }
        finally { Object.DestroyImmediate(obj); }
    }

    [TestCase(TableStyle.Naturalis)] [TestCase(TableStyle.Aquarion)] [TestCase(TableStyle.Aireola)]
    [TestCase(TableStyle.Geothar)] [TestCase(TableStyle.Volkanar)] [TestCase(TableStyle.CampoReal)]
    [TestCase(TableStyle.GrandCasaHotel)] [TestCase(TableStyle.CasinoNight)] [TestCase(TableStyle.Default)]
    public void SimulationAgeControlsPauseProgressionAndReset(TableStyle style)
    {
        var obj = new GameObject("Frenzy contract", typeof(RectTransform), typeof(FrenzyFieldGraphic));
        try
        {
            var field = obj.GetComponent<FrenzyFieldGraphic>();
            field.Present(Bounds, style, 1, 15);
            string initial;
            using (var mesh = Geometry(field)) { initial = Signature(mesh); Assert.Less(mesh.currentVertCount, 7000); }
            field.Present(Bounds, style, 1, 15);
            using (var mesh = Geometry(field)) Assert.AreEqual(initial, Signature(mesh), "Pause must freeze visual time.");
            field.Present(Bounds, style, 12, 15);
            using (var mesh = Geometry(field))
            {
                Assert.AreNotEqual(initial, Signature(mesh)); Assert.Less(mesh.currentVertCount, 7000);
                for (int i = 0; i < mesh.currentVertCount; i++)
                {
                    var vertex = new UIVertex(); mesh.PopulateUIVertex(ref vertex, i);
                    var point = obj.transform.TransformPoint(vertex.position);
                    Assert.IsFalse(float.IsNaN(point.x) || float.IsInfinity(point.x));
                    Assert.IsFalse(float.IsNaN(point.y) || float.IsInfinity(point.y));
                    bool edge = Mathf.Abs(point.x) >= 2.70f || Mathf.Abs(point.y) >= 4.70f;
                    bool seam = style == TableStyle.Volkanar &&
                        Mathf.Min(Mathf.Abs(point.x - Mathf.Round(point.x)), Mathf.Abs(point.y - Mathf.Round(point.y))) <= .0351f;
                    Assert.IsTrue(edge || seam, "Effect covered the centre of a playable cell.");
                }
            }
            field.Present(Bounds, style, 1, 15);
            using (var mesh = Geometry(field)) Assert.AreEqual(initial, Signature(mesh), "A new round must reset particles and heat.");
        }
        finally { Object.DestroyImmediate(obj); }
    }
    [TestCase(TableStyle.Naturalis)] [TestCase(TableStyle.Aquarion)] [TestCase(TableStyle.Aireola)]
    [TestCase(TableStyle.Geothar)] [TestCase(TableStyle.Volkanar)]
    public void DecisiveBoundaryKeepsIdenticalGeometryAndHeat(TableStyle style)
    {
        var obj = new GameObject("Decisive join",typeof(RectTransform),typeof(FrenzyFieldGraphic));
        try
        {
            var field = obj.GetComponent<FrenzyFieldGraphic>();
            field.PresentDecisive(Bounds,style,3,0,5,false,3); string before;
            float heat = field.CellHeat;
            using (var mesh = Geometry(field)) before = Signature(mesh);
            field.PresentDecisive(Bounds,style,3,0,5,true,3);
            using (var mesh = Geometry(field)) Assert.AreEqual(before,Signature(mesh),"No phase or geometry reset at frenzy entry.");
            Assert.AreEqual(heat,field.CellHeat);
            field.PresentDecisive(Bounds,style,0,0,5,false,3);
            if (style==TableStyle.Volkanar) Assert.Greater(field.CellHeat,0,"Decisive combat begins with faint heat.");
        }
        finally { Object.DestroyImmediate(obj); }
    }

    [Test] public void VolkanarHeatPreservesCheckerContrastAndResetsExactly()
    {
        var obj = new GameObject("Cell heat contract", typeof(NationArenaScenery));
        var artwork = ScriptableObject.CreateInstance<MonsterPouch.Gameplay.Presentation.NationBoardArtwork>();
        artwork.NationId = "volkanar";
        try
        {
            var scenery = obj.GetComponent<NationArenaScenery>();
            var root = new GameObject("Cells"); root.transform.SetParent(obj.transform, false);
            var mesh = new Mesh(); mesh.vertices = new[] { Vector3.zero, Vector3.right };
            var baseline = new[] { new Color(.62f,.65f,.68f,1), new Color(.30f,.32f,.36f,1) };
            var hot = baseline.Select(c => FrenzyFieldGraphic.EmberCellTint(c, 1)).ToArray();
            mesh.colors = baseline;
            foreach (var pair in new[] {
                new System.Collections.Generic.KeyValuePair<string,object>("drawingRoot",root),
                new System.Collections.Generic.KeyValuePair<string,object>("artwork",artwork),
                new System.Collections.Generic.KeyValuePair<string,object>("cellMesh",mesh),
                new System.Collections.Generic.KeyValuePair<string,object>("coolCellColors",baseline),
                new System.Collections.Generic.KeyValuePair<string,object>("hotCellColors",hot),
                new System.Collections.Generic.KeyValuePair<string,object>("workingCellColors",new Color[2]) })
                typeof(NationArenaScenery).GetField(pair.Key,BindingFlags.Instance|BindingFlags.NonPublic).SetValue(scenery,pair.Value);
            scenery.SetFrenzyHeat(.25f); var early = mesh.colors;
            scenery.SetFrenzyHeat(.9f); var late = mesh.colors;
            Assert.Greater(late[0].r,early[0].r); Assert.Less(late[0].g,early[0].g); Assert.Less(late[0].b,early[0].b);
            Assert.Greater(late[0].r-late[1].r,.20f,"Keep the two checker tones legible.");
            scenery.SetFrenzyHeat(0); CollectionAssert.AreEqual(baseline,mesh.colors,"Restore the exact cached colours.");
            scenery.SetFrenzyHeat(1); scenery.SetVisible(false); CollectionAssert.AreEqual(baseline,mesh.colors);
            scenery.SetVisible(true); scenery.SetFrenzyHeat(.8f); artwork.NationId = "naturalis";
            scenery.SetFrenzyHeat(1); CollectionAssert.AreEqual(baseline,mesh.colors,"Changing maps clears the Volkanar tint.");
        }
        finally { Object.DestroyImmediate(obj); Object.DestroyImmediate(artwork); }
    }

}
