using System;
using System.Collections;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

// Capture-only fixture. No production code, imported art, camera lens or combat rule is changed.
public sealed class FinalMobileMapCombatCapturePlayTests
{
    const int Seed=961115;
    const int HalfTickSteps=64; // Identical 3.2 authoritative seconds on all maps.
    static readonly string[] Maps={"classic","royal","naturalis","aquarion","geothar","volkanar","aireola","lounge","casino-night"};
    LocalGameUI ui;
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    string folder;

    [UnitySetUp]public IEnumerator Load()
    {
        account=new EronyaMapTestAccount(50);
        view=new InteractionCaptureGameView();yield return view.Open(1080,1920);
        yield return WaitForForeignScreens();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        folder=Path.GetFullPath(Path.Combine("Logs","local-validation","mapas-final-celular"));Directory.CreateDirectory(folder);
        yield return Settled();
    }
    [UnityTearDown]public IEnumerator Restore()
    {
        try{if(ui!=null){ui.EndDragPreview();ui.CloseModal();ui.Match.Menu();}account?.Dispose();}
        finally{view?.RestoreSelection();}
        if(view!=null)yield return view.WaitForRestoration();yield return null;
    }
    IEnumerator Settled()
    {
        // A queued RenderPage must get its first frame before checking the iris.
        yield return null;yield return null;
        float deadline=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);yield return null;
    }
    void Deploy(string id,int x,int y)
    {
        if(ui.Match.Player.Owned.ContainsKey(id))
        {Assert.IsTrue(ui.Match.Place(id,ui.Match.Board.GetCell(x,y)),id);return;}
        int slot=Enumerable.Range(0,ui.Match.Player.Offers.Count).First(i=>ui.Match.Player.Offers[i]?.UnitId==id);
        var offer=ui.Match.Player.Offers[slot];
        Assert.IsTrue(ui.Match.BuyAndPlace(slot,offer.Token,ui.Match.Board.GetCell(x,y)),id);
    }
    [UnityTest]public IEnumerator CaptureNineMapsAt1080x1920DuringNaturalCombat() => CaptureMaps(Maps);

    [UnityTest]public IEnumerator CaptureBothCasinoFramesInCombat() => CaptureMaps(new[] {"casino-night", "lounge"});

    [Serializable] sealed class GridOnScreen
    {
        public string map, phase;
        public int screenWidth, screenHeight;
        public Vector2 farLeft, farRight, nearRight, nearLeft, steinCellCenter;
        public float farWidth, nearWidth, height;
    }

    readonly System.Collections.Generic.List<GridOnScreen> grids = new System.Collections.Generic.List<GridOnScreen>();

    void MeasurePlayableArea(string id, string phase)
    {
        var bounds = ui.Match.Mapper.GetComponent<CardTableArena>().BoardWorldBounds;
        Vector2 Pixel(float x, float y)
        {
            Vector3 point = ui.GameCamera.WorldToScreenPoint(new Vector3(x,y,0));
            return new Vector2(point.x,Screen.height-point.y);
        }
        var grid = new GridOnScreen {
            map=id, phase=phase, screenWidth=Screen.width, screenHeight=Screen.height,
            farLeft=Pixel(bounds.xMin,bounds.yMax), farRight=Pixel(bounds.xMax,bounds.yMax),
            nearRight=Pixel(bounds.xMax,bounds.yMin), nearLeft=Pixel(bounds.xMin,bounds.yMin)
        };
        grid.farWidth=grid.farRight.x-grid.farLeft.x;
        grid.nearWidth=grid.nearRight.x-grid.nearLeft.x;
        grid.height=grid.nearLeft.y-grid.farLeft.y;
        var steinGround=ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(1,8));
        grid.steinCellCenter=Pixel(steinGround.x,steinGround.y);
        grids.Add(grid);
        string path=Path.Combine(folder,"medidas-tableros");
        Directory.CreateDirectory(path);
        File.WriteAllText(Path.Combine(path,id+"-"+phase+".json"),JsonUtility.ToJson(grid,true));
    }

    [Serializable] sealed class Cutout
    {
        public string name, texture;
        public Vector2[] corners;
    }
    [Serializable] sealed class FrameMesh
    {
        public Vector2[] vertices, uv;
        public int[] triangles;
        public float[] w;
        public string texture;
    }
    [Serializable] sealed class Framing
    {
        public int width, height;
        public Vector2[] board;
        public Cutout[] pieces;
        public FrameMesh frame_mesh;
    }
    void SaveOrnamentFraming(string map, string phase, Texture2D shot)
    {
        var scenery = ui.Match.Mapper.GetComponent<NationArenaScenery>();
        var group = scenery.GetComponentsInChildren<UnityEngine.Rendering.SortingGroup>()
            .Single(g => g.name == "Nation artwork pieces");
        Vector2 Project(Vector3 world)
        {
            var pixel = ui.GameCamera.WorldToScreenPoint(world);
            return new Vector2(pixel.x, Screen.height-pixel.y);
        }
        Vector2[] Quad(Vector3 min, Vector3 max, Transform parent)
        {
            var points = new[] {new Vector3(min.x,max.y,0),new Vector3(max.x,max.y,0),
                new Vector3(max.x,min.y,0),new Vector3(min.x,min.y,0)};
            return points.Select(pos => Project(parent == null ? pos : parent.TransformPoint(pos))).ToArray();
        }
        var board = ui.Match.Mapper.GetComponent<CardTableArena>().BoardWorldBounds;
        var view = new Framing {width=Screen.width,height=Screen.height,board=Quad(board.min,board.max,null),
            pieces=group.GetComponentsInChildren<SpriteRenderer>().Select(piece => new Cutout {
                name=piece.name,texture=piece.sprite.texture.name,corners=Quad(piece.sprite.bounds.min,piece.sprite.bounds.max,piece.transform)
            }).ToArray()};
        Assert.AreEqual(scenery.Artwork.ArtworkPieces.Length,view.pieces.Length);
        var rim = scenery.RegisteredFrameRenderer.GetComponent<MeshFilter>();
        var mesh = rim.sharedMesh;
        var worldVertices=mesh.vertices.Select(v=>rim.transform.TransformPoint(v)).ToArray();
        var vp=ui.GameCamera.projectionMatrix*ui.GameCamera.worldToCameraMatrix;
        view.frame_mesh = new FrameMesh {
            vertices=worldVertices.Select(Project).ToArray(),uv=mesh.uv,triangles=mesh.triangles,
            w=worldVertices.Select(v=>(vp*new Vector4(v.x,v.y,v.z,1)).w).ToArray()
        };
#if UNITY_EDITOR
        view.frame_mesh.texture = UnityEditor.AssetDatabase.GetAssetPath(scenery.Artwork.RegisteredFrame);
#endif
        string groupFolder = map == "aireola" ? "aireola-encuadre" : "cas-hotel-encuadre";
        string dir = Path.GetFullPath(Path.Combine("Logs","local-validation",groupFolder));
        Directory.CreateDirectory(dir);
        // Unity JSON cannot serialize jagged arrays. Store the actual on-screen HUD rectangles as JSON arrays.
        var hud = ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Where(r =>
            r.gameObject.activeInHierarchy && new[] {"Enemy round HUD","Player round HUD","Clock","Brief tray","Battle resources","Eronya tiebreak token"}.Contains(r.name));
        var boxes = hud.Select(r => {
            var corners = new Vector3[4]; r.GetWorldCorners(corners);
            var pts = corners.Select(v=>(Vector2)RectTransformUtility.WorldToScreenPoint(null,v)).ToArray();
            return string.Format(System.Globalization.CultureInfo.InvariantCulture,"[{0:F2},{1:F2},{2:F2},{3:F2}]",
                pts.Min(v=>v.x),Screen.height-pts.Max(v=>v.y),pts.Max(v=>v.x),Screen.height-pts.Min(v=>v.y));
        });
        string json=JsonUtility.ToJson(view,true);
        json=json.Substring(0,json.LastIndexOf('}'))+",\"hud\":["+string.Join(",",boxes)+"]}";
        File.WriteAllText(Path.Combine(dir,phase+".json"),json);
        File.WriteAllBytes(Path.Combine(dir,phase+".png"),shot.EncodeToPNG());
    }

    const float CaptureDeadlineSeconds = 120f;

    static bool ForeignScreenActive() =>
        Object.FindObjectsByType<ProgressionRoadScreen>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)
            .Any(screen=>screen.gameObject.activeInHierarchy) ||
        Object.FindObjectsByType<BoardProgressionScreen>(FindObjectsInactive.Exclude,FindObjectsSortMode.None)
            .Any(screen=>screen.gameObject.activeInHierarchy);

    static IEnumerator WaitForForeignScreens()
    {
        float deadline=Time.realtimeSinceStartup+CaptureDeadlineSeconds;
        while(ForeignScreenActive() && Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(ForeignScreenActive(),"Another workflow's progression screen remained active; it was left untouched.");
    }

    // Sparse interiors of the native 1080x1920 BOT / Ronda 1 glyphs, in top-left
    // image coordinates. Validated against the six road-screen false captures and
    // the three actual combat captures. These are checks only, never image edits.
    static readonly Vector2Int[] BotInk = { new Vector2Int(57,123), new Vector2Int(60,123), new Vector2Int(63,123), new Vector2Int(66,123), new Vector2Int(81,123), new Vector2Int(84,123), new Vector2Int(87,123), new Vector2Int(90,123), new Vector2Int(102,123), new Vector2Int(105,123), new Vector2Int(108,123), new Vector2Int(111,123), new Vector2Int(57,126), new Vector2Int(60,126), new Vector2Int(66,126), new Vector2Int(69,126), new Vector2Int(78,126), new Vector2Int(81,126), new Vector2Int(87,126), new Vector2Int(90,126), new Vector2Int(93,126), new Vector2Int(105,126), new Vector2Int(108,126), new Vector2Int(57,129), new Vector2Int(60,129), new Vector2Int(69,129), new Vector2Int(78,129), new Vector2Int(90,129), new Vector2Int(93,129), new Vector2Int(105,129), new Vector2Int(108,129), new Vector2Int(57,132), new Vector2Int(60,132), new Vector2Int(63,132), new Vector2Int(66,132), new Vector2Int(78,132), new Vector2Int(93,132), new Vector2Int(105,132), new Vector2Int(108,132), new Vector2Int(57,135), new Vector2Int(60,135), new Vector2Int(69,135), new Vector2Int(78,135), new Vector2Int(93,135), new Vector2Int(105,135), new Vector2Int(108,135), new Vector2Int(57,138), new Vector2Int(60,138) };
    static readonly Vector2Int[] RoundInk = { new Vector2Int(1045,38), new Vector2Int(913,41), new Vector2Int(1030,41), new Vector2Int(1045,41), new Vector2Int(913,44), new Vector2Int(988,44), new Vector2Int(1036,44), new Vector2Int(910,47), new Vector2Int(991,47), new Vector2Int(907,50), new Vector2Int(934,50), new Vector2Int(952,50), new Vector2Int(967,50), new Vector2Int(988,50), new Vector2Int(1009,50), new Vector2Int(1036,50), new Vector2Int(919,53), new Vector2Int(937,53), new Vector2Int(955,53), new Vector2Int(976,53), new Vector2Int(991,53), new Vector2Int(1036,53), new Vector2Int(913,56), new Vector2Int(934,56), new Vector2Int(958,56), new Vector2Int(988,56), new Vector2Int(1036,56), new Vector2Int(916,59), new Vector2Int(943,59), new Vector2Int(967,59), new Vector2Int(991,59), new Vector2Int(1012,59), new Vector2Int(910,62), new Vector2Int(934,62), new Vector2Int(958,62), new Vector2Int(988,62), new Vector2Int(1009,62), new Vector2Int(907,65), new Vector2Int(925,65), new Vector2Int(943,65), new Vector2Int(979,65), new Vector2Int(991,65), new Vector2Int(1009,65), new Vector2Int(1039,65) };
    static readonly Vector2Int[] ClockInk = { new Vector2Int(914,113), new Vector2Int(923,113), new Vector2Int(944,113), new Vector2Int(953,113), new Vector2Int(962,113), new Vector2Int(914,116), new Vector2Int(923,116), new Vector2Int(932,116), new Vector2Int(950,116), new Vector2Int(959,116), new Vector2Int(911,119), new Vector2Int(920,119), new Vector2Int(929,119), new Vector2Int(947,119), new Vector2Int(956,119), new Vector2Int(965,119), new Vector2Int(929,122), new Vector2Int(959,122), new Vector2Int(926,125), new Vector2Int(956,125), new Vector2Int(926,128), new Vector2Int(956,128), new Vector2Int(923,131), new Vector2Int(953,131), new Vector2Int(962,131), new Vector2Int(926,134), new Vector2Int(956,134), new Vector2Int(920,137), new Vector2Int(953,137), new Vector2Int(917,140), new Vector2Int(950,140), new Vector2Int(959,140), new Vector2Int(920,143), new Vector2Int(953,143), new Vector2Int(911,146), new Vector2Int(920,146), new Vector2Int(929,146), new Vector2Int(953,146), new Vector2Int(914,149), new Vector2Int(923,149), new Vector2Int(932,149), new Vector2Int(953,149), new Vector2Int(917,152), new Vector2Int(926,152), new Vector2Int(947,152), new Vector2Int(956,152) };

    static readonly Vector2Int[] RoundDark = { new Vector2Int(903,40), new Vector2Int(984,43), new Vector2Int(939,46), new Vector2Int(966,46), new Vector2Int(1002,46), new Vector2Int(903,49), new Vector2Int(993,49), new Vector2Int(915,52), new Vector2Int(1032,52), new Vector2Int(963,55), new Vector2Int(1032,55), new Vector2Int(963,58), new Vector2Int(1032,58), new Vector2Int(972,61), new Vector2Int(1017,61), new Vector2Int(948,64), new Vector2Int(930,67), new Vector2Int(996,67), new Vector2Int(921,70), new Vector2Int(954,70), new Vector2Int(981,70), new Vector2Int(1005,70), new Vector2Int(1041,70) };

    static bool White(Color32 pixel) => pixel.r>=240 && pixel.g>=240 && pixel.b>=240;
    static bool SparseInkVisible(Color32[] pixels, Vector2Int[] points)
    {
        int hits=0;
        foreach(var point in points)if(White(pixels[(1919-point.y)*1080+point.x]))hits++;
        return hits*10>=points.Length*9;
    }
    static bool OutlineVisible(Color32[] pixels, Vector2Int[] points)
    {
        int hits=0;
        foreach(var point in points)
        {
            var pixel=pixels[(1919-point.y)*1080+point.x];
            if(pixel.r<160 && pixel.g<160 && pixel.b<160)hits++;
        }
        return hits*10>=points.Length*9;
    }
    static bool CaptureHasNativeHud(Texture2D shot, bool combat)
    {
        if(shot==null || shot.width!=1080 || shot.height!=1920)return false;
        var pixels=shot.GetPixels32();
        if(!SparseInkVisible(pixels,BotInk) || !SparseInkVisible(pixels,RoundInk) ||
            !OutlineVisible(pixels,RoundDark))return false;
        // The preparation countdown differs from the frozen combat countdown.
        // Require real clock ink in both phases, and the exact 3.2s glyphs in combat.
        int clockInk=0;
        for(int y=103;y<158;y++)for(int x=901;x<973;x++)if(White(pixels[(1919-y)*1080+x]))clockInk++;
        return clockInk>=300 && (!combat || SparseInkVisible(pixels,ClockInk));
    }

    IEnumerator CaptureVisibleFrame(string map, string phase, Action<Texture2D> save)
    {
        var player=ui.Match.Player;
        var simulation=ui.Match.Simulation;
        var expectedPhase=ui.Match.Phase;
        float elapsed=simulation==null ? 0 : simulation.Elapsed;
        float deadline=Time.realtimeSinceStartup+CaptureDeadlineSeconds;
        int attempts=0;
        while(Time.realtimeSinceStartup<deadline)
        {
            // Only this fixture advances its disabled MatchController. Waiting for
            // another screen must never restart the match or advance simulation.
            Assert.IsFalse(ui.Match.enabled,map+" automatic simulation unexpectedly enabled");
            Assert.AreSame(player,ui.Match.Player,map+" match changed during capture");
            Assert.AreSame(simulation,ui.Match.Simulation,map+" simulation changed during capture");
            Assert.AreEqual(expectedPhase,ui.Match.Phase,map+" phase changed during capture");
            if(simulation!=null)Assert.That(simulation.Elapsed,Is.EqualTo(elapsed).Within(.001f),map+" simulation advanced while waiting");
            if(ForeignScreenActive() || LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive)
            {yield return null;continue;}
            Canvas.ForceUpdateCanvases();
            yield return new WaitForEndOfFrame();
            if(ForeignScreenActive() || LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive)continue;
            Assert.AreSame(player,ui.Match.Player,map+" match changed while rendering");
            Assert.AreSame(simulation,ui.Match.Simulation,map+" simulation changed while rendering");
            Assert.AreEqual(expectedPhase,ui.Match.Phase,map+" phase changed while rendering");
            if(simulation!=null)Assert.That(simulation.Elapsed,Is.EqualTo(elapsed).Within(.001f),map+" simulation advanced while rendering");
            var shot=ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                attempts++;
                if(!CaptureHasNativeHud(shot,phase=="combate"))continue;
                if(phase=="preparacion")
                {
                    var rects=ui.CanvasRoot.GetComponentsInChildren<RectTransform>();
                    Assert.IsTrue(rects.Any(r=>r.name=="Brief tray" && r.gameObject.activeInHierarchy),map+" real preparation brief");
                    Assert.IsTrue(rects.Any(r=>r.name=="Battle resources" && r.gameObject.activeInHierarchy),map+" real preparation resources");
                }
                BoardVisualProjectionPlayTests.AssertFrameClearsHud(ui);
                MeasurePlayableArea(map,phase);
                // Both artifacts come from this one verified native ScreenCapture.
                if(map=="aireola" || map=="lounge")SaveOrnamentFraming(map,phase,shot);
                save?.Invoke(shot);
                Debug.Log("Map capture accepted: "+map+" / "+phase+"; attempts="+attempts+"; simulation="+elapsed);
                yield break;
            }
            finally{Object.Destroy(shot);}
        }
        Assert.Fail(map+" / "+phase+" has no unobstructed native HUD frame after "+CaptureDeadlineSeconds+"s ("+attempts+" screenshots). Other screens were left untouched.");
    }

    IEnumerator CaptureMaps(string[] requested)
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.LockReloadAssemblies();
        try
        {
            yield return RenderMaps(requested);
        }
        finally
        {
            UnityEditor.EditorApplication.UnlockReloadAssemblies();
        }
#else
        yield return RenderMaps(requested);
#endif
    }

    IEnumerator RenderMaps(string[] requested)
    {
        grids.Clear();
        File.WriteAllText(Path.Combine(folder,"conditions.txt"),
            "Native ScreenCapture, 1080x1920; seed961115; round1; Blue Bugaloo(2,7), Stein(1,8), Rosie(4,8); same seeded native bot; 64 half-ticks=3.2 simulation seconds rendered at natural cadence. No selection, range preview, modal or map transition. Gameplay rules and camera remain production defaults.\n");
        foreach(string id in requested)
        {
            yield return WaitForForeignScreens();
            ui.Match.Menu();yield return Settled();ui.CloseModal();
            Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"stein","rosie"},Seed,id,id),id);
            yield return Settled();
            int formationCost=ui.Match.Config.Get("stein").BaseCost+ui.Match.Config.Get("rosie").BaseCost;
            ui.Match.Player.AddCombatCoins(Mathf.Max(0,formationCost-ui.Match.Player.Coins));
            Deploy("bugaloo",2,7);Deploy("stein",1,8);Deploy("rosie",4,8);
            ui.EndDragPreview();ui.CloseModal();
            yield return CaptureVisibleFrame(id,"preparacion",null);
            ui.Match.Ready();Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase,id);
            // Advance real simulation through its public API while allowing ordinary
            // animation, HUD, camera easing, lighting and VFX frames to render normally.
            for(int step=0;step<HalfTickSteps;step++)
            {
                Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase,id+" ended before the common capture point");
                ui.Match.Advance(CombatSimulation.TickDuration*.5f);
                yield return new WaitForSecondsRealtime(CombatSimulation.TickDuration*.5f);
            }
            Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase,id);
            Assert.That(ui.Match.Simulation.Elapsed,Is.EqualTo(3.2f).Within(.001f),id);
            Assert.IsFalse(ui.MapTransitionActive);Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
            Assert.AreEqual(new Vector2Int(1080,1920),new Vector2Int(Screen.width,Screen.height));
            var alive=ui.Match.Actors.Values.Where(a=>a!=null&&a.IsAlive).ToArray();
            Assert.IsTrue(alive.Any(a=>a.Side==BoardSide.Blue)&&alive.Any(a=>a.Side==BoardSide.Red),id+" needs living figures on both sides");
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<AttackRangeGraphic>(true).Any(g=>g.isActiveAndEnabled),"No selected range in final image.");
            var scenery=ui.Match.Mapper.GetComponent<NationArenaScenery>();Assert.AreEqual(id,scenery.Artwork.NationId);
            yield return CaptureVisibleFrame(id,"combate",frame=>
                File.WriteAllBytes(Path.Combine(folder,id+".png"),frame.EncodeToPNG()));
            string actors=string.Join("\n",alive.OrderBy(a=>a.Side).ThenBy(a=>a.name).Select(a=>
                a.Side+" "+a.name+" cell="+a.CurrentCell?.Coordinates+" hp="+a.CurrentHealth));
            File.WriteAllText(Path.Combine(folder,id+".txt"),"map="+id+"\nseed="+Seed+"\nphase="+ui.Match.Phase+
                "\nsimulationSeconds="+ui.Match.Simulation.Elapsed.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+"\n"+actors);
        }
        Assert.AreEqual(requested.Length,requested.Count(id=>File.Exists(Path.Combine(folder,id+".png"))));
        foreach (string phase in new[] {"preparacion","combate"})
        {
            var samples=grids.Where(g=>g.phase==phase).ToArray();
            Assert.AreEqual(requested.Length,samples.Length);
            foreach (var sample in samples)
            {
                string context=sample.map+" / "+phase;
                Assert.That(sample.farWidth,Is.EqualTo(samples[0].farWidth).Within(1f),context+" far width");
                Assert.That(sample.nearWidth,Is.EqualTo(samples[0].nearWidth).Within(1f),context+" near width");
                Assert.That(sample.height,Is.EqualTo(samples[0].height).Within(1f),context+" height");
            }
        }
    }
}
