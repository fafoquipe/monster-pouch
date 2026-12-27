using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Run only in the disposable profile created by MonsterPouchNationNativePreview.Begin.
public static class MapPanoramaReview
{
    const BindingFlags Private = BindingFlags.Static | BindingFlags.NonPublic;
    static readonly Vector2Int[] Sizes = { new Vector2Int(1080,2340), new Vector2Int(768,1024), new Vector2Int(1280,720) };
    static readonly string[] Maps = { "naturalis","aquarion","geothar","volkanar","aireola","royal","classic","lounge","casino-night" };
    static string Folder { get; set; }
    static string state = "Idle";
    public static string Status() => state;
    enum Pass { Acceptance, Baseline, Pilot }
    public static string Run() => Start(Pass.Acceptance);
    public static string RunBaseline() => Start(Pass.Baseline);
    public static string RunPilot() => Start(Pass.Pilot);
    static string Start(Pass pass)
    {
        if (state.StartsWith("Running") || !MonsterPouchNationNativePreview.Status().StartsWith("Ready;"))
            throw new InvalidOperationException("An idle review and a ready disposable preview are required.");
        var ui = Object.FindFirstObjectByType<LocalGameUI>();
        Folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Logs/local-validation/map-panorama",
            pass.ToString().ToLowerInvariant()));
        Directory.CreateDirectory(Folder);
        state = "Running";
        File.WriteAllText(Path.Combine(Folder,"status.txt"),state);
        var gameView=UnityEditor.EditorWindow.GetWindow(typeof(UnityEditor.EditorWindow).Assembly.GetType("UnityEditor.GameView"));
        gameView.Focus();
        ui.StartCoroutine(Guard(Capture(ui,pass)));
        return state;
    }

    static IEnumerator Guard(IEnumerator work)
    {
        while (true)
        {
            bool more;
            try { more = work.MoveNext(); }
            catch (Exception error)
            {
                state = "Failed " + state + "\n" + error.GetBaseException();
                File.WriteAllText(Path.Combine(Folder,"status.txt"), state);
                Debug.LogException(error);
                yield break;
            }
            if (!more) yield break;
            yield return work.Current;
        }
    }

    [Serializable] sealed class Sample
    {
        public string map, phase, resource, lightCell, darkCell, panoramaShader;
        public int width, height, cellCount;
        public Rect safeArea, artworkScreen, boardWorld, boardScreen, gameViewport;
        public Vector2 cellSize, actorScale;
        public float cameraSize, nativeAspect, visibleWidth;
        public float maxGridFrameErrorPx, maxCameraDifferencePx, centerCameraDifferencePx, maxPointerErrorPx, topToBottomWidth;
        public int pointerChecks, pointerMisses;
        public bool sceneryDrawsGrid;
        public Vector2[] frameCrossings;
    }

    [Serializable] sealed class Pose
    {
        public string pose, hero;
        public Rect silhouette, cell, shadow;
        public Vector2 ground, foot, cellCenter;
        public Vector2Int coordinates;
        public bool measuredSilhouette;
    }
    [Serializable] sealed class Sides { public Pose near, far; }

    static Rect Between(Vector2 a, Vector2 b) => Rect.MinMaxRect(a.x,a.y,b.x,b.y);
    static Rect Project(Camera camera, Bounds b)
    {
        Vector2 lo=camera.WorldToScreenPoint(b.min), hi=lo;
        for(int y=0;y<2;y++)
        for(int x=0;x<2;x++)
        {
            Vector2 p=camera.WorldToScreenPoint(new Vector3(x==0?b.min.x:b.max.x,y==0?b.min.y:b.max.y,b.center.z));
            lo=Vector2.Min(lo,p); hi=Vector2.Max(hi,p);
        }
        return Between(lo,hi);
    }

    // A baseline may precede installation of the production inverse. Resolve the
    // normal input API once and call exactly the same implementation when available.
    static readonly MethodInfo inverseMethod=typeof(LocalGameUI).Assembly.GetType("MonsterPouch.Local.BoardVisualProjection")
        ?.GetMethod("ScreenToWorldPlane",BindingFlags.Public|BindingFlags.Static);
    static readonly Func<Camera,Vector2,float,Vector3> inverse=inverseMethod==null?null:
        (Func<Camera,Vector2,float,Vector3>)Delegate.CreateDelegate(typeof(Func<Camera,Vector2,float,Vector3>),inverseMethod);

    static SpriteRenderer[] BodyParts(UnitPresentation view) => (SpriteRenderer[])typeof(UnitPresentation)
        .GetProperty("GeometryParts",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(view);

    // New animation drawings may precede the baked alpha table. Read only their
    // body/feet sprites, excluding independent shadow, health and effects renderers.
    static bool SourceSilhouette(Camera camera,UnitPresentation view,out Rect bounds)
    {
        Vector2 lo=Vector2.positiveInfinity, hi=Vector2.negativeInfinity;
        foreach(var part in BodyParts(view).Where(p=>p!=null && p.enabled && p.sprite!=null))
        {
            var sprite=part.sprite;
            string file=UnityEditor.AssetDatabase.GetAssetPath(sprite.texture);
            if(!File.Exists(file)) { bounds=default; return false; }
            var image=new Texture2D(2,2,TextureFormat.RGBA32,false);
            try
            {
                if(!image.LoadImage(File.ReadAllBytes(file))) { bounds=default; return false; }
                Vector2 sourceScale=new Vector2((float)image.width/sprite.texture.width,(float)image.height/sprite.texture.height);
                Rect rect=sprite.rect;
                var rgba=image.GetPixels32();
                int x0=Mathf.RoundToInt(rect.xMin*sourceScale.x), x1=Mathf.RoundToInt(rect.xMax*sourceScale.x);
                int y0=Mathf.RoundToInt(rect.yMin*sourceScale.y), y1=Mathf.RoundToInt(rect.yMax*sourceScale.y);
                for(int y=y0;y<y1;y++) for(int x=x0;x<x1;x++)
                {
                    if(rgba[y*image.width+x].a<20) continue;
                    Vector2 offset=new Vector2((x+.5f)/sourceScale.x-rect.x,(y+.5f)/sourceScale.y-rect.y)-sprite.pivot;
                    if(part.flipX) offset.x=-offset.x;
                    if(part.flipY) offset.y=-offset.y;
                    Vector2 screen=camera.WorldToScreenPoint(part.transform.TransformPoint(offset/sprite.pixelsPerUnit));
                    lo=Vector2.Min(lo,screen); hi=Vector2.Max(hi,screen);
                }
            }
            finally { Object.DestroyImmediate(image); }
        }
        bool found=lo.x<=hi.x;
        bounds=found?Between(lo,hi):default;
        return found;
    }

    static Pose MeasurePose(LocalGameUI ui,string id,string pose,UnitPresentation view)
    {
        if(!view.TryGetPresentationAnchors(out var anchors)) throw new InvalidOperationException("Missing actor anchors: "+id);
        var camera=ui.GameCamera;
        bool measured=view.TryVisibleWorldBounds(out var silhouette);
        Rect visible=measured?Project(camera,silhouette):default;
        if(!measured) measured=SourceSilhouette(camera,view,out visible);
        return new Pose { hero=id, pose=pose, measuredSilhouette=measured,
            coordinates=anchors.OccupiedCell.Coordinates, cellCenter=camera.WorldToScreenPoint(ui.Match.Mapper.GetWorldPosition(anchors.OccupiedCell)),
            silhouette=visible, cell=Project(camera,anchors.OccupiedCellWorldBounds),
            shadow=Project(camera,view.ContactShadowRenderer.bounds), ground=camera.WorldToScreenPoint(anchors.GroundWorldPosition),
            foot=camera.WorldToScreenPoint(anchors.FootPivotWorldPosition) };
    }

    static void SaveFrame(string name,object data)
    {
        var image=ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(Folder,name+".png"),image.EncodeToPNG()); }
        finally { Object.Destroy(image); }
        File.WriteAllText(Path.Combine(Folder,name+".json"),JsonUtility.ToJson(data,true));
    }

    static void MeasureRegistration(LocalGameUI ui, NationArenaScenery scenery, Sample sample)
    {
        var meshes = scenery.GetComponentsInChildren<MeshFilter>();
        var grid = meshes.Single(m=>m.name=="Nation uniform playable cells");
        var border = meshes.Single(m=>m.name=="Nation continuous environment");
        var camera = ui.GameCamera;
        var outer = ui.GetComponentsInChildren<Camera>(true).Single(c=>c.name=="Full screen scenery");
        var pad = grid.sharedMesh.vertices;
        var frame = border.sharedMesh.vertices;
        sample.sceneryDrawsGrid=(outer.cullingMask & (1<<grid.gameObject.layer))!=0;
        Vector2 Paint(int x,int y) => camera.WorldToScreenPoint(border.transform.TransformPoint(frame[(y+2)*11+x+2]));
        sample.topToBottomWidth = Vector2.Distance(Paint(0,0),Paint(6,0))/Vector2.Distance(Paint(0,10),Paint(6,10));
        sample.frameCrossings=new Vector2[77];
        for(int row=0;row<=10;row++)
            for(int column=0;column<=6;column++)
                sample.frameCrossings[row*7+column]=Paint(column,row);
        var boardCenter=border.transform.TransformPoint(frame[7*11+5]);
        sample.centerCameraDifferencePx=Vector2.Distance(camera.WorldToScreenPoint(boardCenter),outer.WorldToScreenPoint(boardCenter));
        var mapper=ui.Match.Mapper;
        for(int y=0;y<10;y++)
        for(int x=0;x<6;x++)
        {
            int start=(y*6+x)*16;
            Vector2 center=Vector2.zero;
            for(int dy=0;dy<=1;dy++)
            for(int dx=0;dx<=1;dx++)
            {
                var world=grid.transform.TransformPoint(pad[start+12*dy+3*dx]);
                Vector2 pixel=camera.WorldToScreenPoint(world);
                sample.maxGridFrameErrorPx=Mathf.Max(sample.maxGridFrameErrorPx,Vector2.Distance(pixel,Paint(x+dx,y+dy)));
                sample.maxCameraDifferencePx=Mathf.Max(sample.maxCameraDifferencePx,Vector2.Distance(pixel,outer.WorldToScreenPoint(world)));
                center+=pixel*.25f;
            }
            var expected=ui.Match.Board.GetCell(mapper.Flipped?5-x:x,mapper.Flipped?9-y:y);
            // Exercise the same pixel-to-world calculation as pointer input. Probe
            // the four inner corners as well as the center of every rendered tile.
            foreach(var offset in new[]{0,3,12,15,-1})
            {
                Vector2 p=center;
                if(offset>=0) p=Vector2.Lerp(center,camera.WorldToScreenPoint(grid.transform.TransformPoint(pad[start+offset])),.93f);
                var world=inverse!=null?inverse(camera,p,0):camera.ScreenToWorldPoint(new Vector3(p.x,p.y,-camera.transform.position.z));
                if(!mapper.TryGetCell(world,out var hit)||hit!=expected) sample.pointerMisses++;
                sample.maxPointerErrorPx=Mathf.Max(sample.maxPointerErrorPx,Vector2.Distance(p,camera.WorldToScreenPoint(world)));
                sample.pointerChecks++;
            }
        }
    }
    static IEnumerator Capture(LocalGameUI ui,Pass pass)
    {
        var fixture = typeof(MonsterPouchNationNativePreview);
        var sizes=pass==Pass.Pilot?new[]{Sizes[0],Sizes[2]}:pass==Pass.Baseline?new[]{Sizes[0]}:Sizes;
        foreach (var size in sizes)
        {
            MonsterPouchNationNativePreview.Resize(size.x + "x" + size.y);
            float deadline = Time.realtimeSinceStartup + 45;
            while (Screen.width != size.x || Screen.height != size.y || LoadingArtworkScreen.IsBlocking)
            {
                if (Time.realtimeSinceStartup > deadline) throw new TimeoutException("Game View or loading overlay");
                yield return null;
            }
            foreach (string id in pass==Pass.Acceptance ? Maps : new[]{"naturalis"})
            foreach (bool arena in pass==Pass.Pilot ? new[]{true} : new[] { false, true })
            {
                var sample = new Sample { map=id, phase=arena?"partida":"lobby", width=size.x, height=size.y, safeArea=Screen.safeArea };
                string name = id + "-" + sample.phase + "-" + size.x + "x" + size.y;
                state = "Running " + name;
                File.WriteAllText(Path.Combine(Folder,"status.txt"), state);
                var style = CardTableTheme.FromMapId(id);
                fixture.GetMethod(arena?"ShowBattle":"ShowLobby",Private).Invoke(null,
                    arena?new object[]{style,"bugaloo",false}:new object[]{style,"bugaloo"});
                yield return null;
                yield return new WaitForSecondsRealtime(.4f);
                Canvas.ForceUpdateCanvases();
                yield return new WaitForEndOfFrame();
                var camera = ui.GameCamera;
                sample.gameViewport=camera.pixelRect;
                var board = ui.Match.Mapper.GetComponent<CardTableArena>();
                sample.boardWorld = board.BoardWorldBounds;
                sample.boardScreen = Between(camera.WorldToScreenPoint(sample.boardWorld.min), camera.WorldToScreenPoint(sample.boardWorld.max));
                sample.cellSize = ui.Match.Mapper.CellSize;
                sample.cameraSize = camera.orthographicSize;
                Sprite sprite;
                if (arena)
                {
                    var scenery = board.GetComponent<NationArenaScenery>();
                    var paint = scenery.GetComponentsInChildren<SpriteRenderer>().Single(r=>r.name=="Painted arena panorama");
                    sprite = paint.sprite;
                    sample.panoramaShader=paint.sharedMaterial!=null?paint.sharedMaterial.shader.name:"missing";
                    if (scenery.Artwork.EnvironmentPlate != sprite || scenery.Artwork.NationId != id ||
                        scenery.TileCount != 60) throw new InvalidOperationException("Wrong board binding or incomplete grid.");
                    var outer=ui.GetComponentsInChildren<Camera>(true).Single(c=>c.name=="Full screen scenery");
                    sample.artworkScreen = Project(outer,paint.bounds);
                    sample.cellCount = scenery.TileCount;
                    sample.lightCell = ColorUtility.ToHtmlStringRGB(scenery.Artwork.Light);
                    sample.darkCell = ColorUtility.ToHtmlStringRGB(scenery.Artwork.Dark);
                    MeasureRegistration(ui,scenery,sample);
                    var owned = ui.Match.Player.Monster;
                    if (owned?.Definition.Id != "bugaloo" || !ui.Match.Actors.TryGetValue(owned,out var actor))
                        throw new InvalidOperationException("The comparison hero is missing.");
                    var view = actor.GetComponent<UnitPresentation>();
                    if (view == null || view.Renderer == null || !BodyParts(view).Any(p=>p!=null && p.enabled && p.sprite!=null))
                        throw new InvalidOperationException("The comparison hero is not visible.");
                    sample.actorScale = view.Renderer.transform.lossyScale;
                }
                else
                {
                    var paint = ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Painted lobby artwork");
                    sprite = paint.sprite;
                    if (sprite!=LobbyArtwork.Find(id).Background) throw new InvalidOperationException("Wrong lobby binding.");
                    var corners = new Vector3[4]; paint.rectTransform.GetWorldCorners(corners);
                    sample.artworkScreen = Between(corners[0],corners[2]);
                }
                sample.resource = UnityEditor.AssetDatabase.GetAssetPath(sprite);
                sample.nativeAspect = sprite.rect.width/sprite.rect.height;
                sample.visibleWidth = sample.width/sample.artworkScreen.width;
                if (!sample.resource.Contains("/ScenePanoramas/") ||
                    Mathf.Abs(sample.nativeAspect - sample.artworkScreen.width/sample.artworkScreen.height) > .005f)
                    throw new InvalidOperationException("Unexpected art or distorted panorama: " + sample.resource);
                SaveFrame(name,sample);
                if(arena && size==Sizes[0] && pass!=Pass.Pilot)
                {
                    fixture.GetMethod("ShowBattle",Private).Invoke(null,new object[]{style,"bugaloo",true});
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    var actors=ui.Match.Actors.Where(a=>a.Value!=null && a.Value.IsAlive && a.Value.CurrentCell!=null)
                        .Select(a=>MeasurePose(ui,a.Key.Definition.Id,"combate",a.Value.GetComponent<UnitPresentation>()))
                        .OrderBy(a=>a.ground.y).ToArray();
                    if(actors.Length<2) throw new InvalidOperationException("Both sides must be deployed: "+id);
                    SaveFrame(id+"-combate-"+size.x+"x"+size.y,new Sides { near=actors[0], far=actors[actors.Length-1] });
                }
            }
        }
        if(pass==Pass.Pilot)
        {
            state="Complete 2";
            File.WriteAllText(Path.Combine(Folder,"status.txt"),state);
            yield break;
        }
        MonsterPouchNationNativePreview.Resize("1080x2340");
        float resizeDeadline = Time.realtimeSinceStartup + 45;
        while (Screen.width != 1080 || Screen.height != 2340)
        {
            if (Time.realtimeSinceStartup > resizeDeadline) throw new TimeoutException("Mobile pose sample resize.");
            yield return null;
        }
        MonsterPouchNationNativePreview.Kazuru("naturalis");
        foreach (string pose in new[]{"idle","lift","land","arrived"})
        {
            MonsterPouchNationNativePreview.HopSample(pose);
            yield return new WaitForEndOfFrame();
            var view = ui.Match.Actors[ui.Match.Player.Monster].GetComponent<UnitPresentation>();
            var sample=MeasurePose(ui,"kazuru",pose,view);
            string name = "kazuru-" + pose + "-1080x2340";
            SaveFrame(name,sample);
        }
        state = pass==Pass.Baseline ? "Complete 3 + 4 poses" : "Complete 54 + 9 combat + 4 poses";
        File.WriteAllText(Path.Combine(Folder,"status.txt"),state);
    }
}
