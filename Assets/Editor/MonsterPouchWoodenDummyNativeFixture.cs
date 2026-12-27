using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Explicit operator only: no InitializeOnLoad, scene load, SaveAssets, play-mode entry or simulation advance.
public static class MonsterPouchWoodenDummyNativeFixture
{
    const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static readonly MethodInfo Advance = typeof(UnitPresentation).GetMethod("AdvancePresentation", Any);
    static readonly Vector2Int[] BoardDirections = { new Vector2Int(0,-1), new Vector2Int(1,-1), new Vector2Int(1,0), new Vector2Int(1,1),
        new Vector2Int(0,1), new Vector2Int(-1,1), new Vector2Int(-1,0), new Vector2Int(-1,-1) };
    static LocalGameUI ui;
    static GameObject root;
    static UnitPresentation view;
    static MonsterUnit actor;
    static UnitArt source;
    static BoardCell origin;
    static Coroutine coroutine;
    static string directory;
    static Report report;
    static readonly FrameTiming[] timing = new FrameTiming[1];

    [Serializable] sealed class Sample
    {
        public string Name, Png, Facing;
        public int Width, Height, EnabledBodyRenderers;
        public Vector3 ActorWorld, VisualLocal;
        public Color ContactTint;
        public bool CpuTimingAvailable, GpuTimingAvailable;
        public double CpuFrameMs, GpuFrameMs;
        public long AtlasRuntimeBytes;
    }
    [Serializable] sealed class Report
    {
        public string Status = "running", Error, Scope, StartedUtc, FinishedUtc;
        public bool Passed, QaObjectsRemoved;
        public bool ProductionAssetsWritten = false, SimulationAdvanced = false;
        public string AtlasFormat;
        public int AtlasWidth, AtlasHeight;
        public long AtlasRuntimeBytes;
        public List<Sample> Samples = new List<Sample>();
    }

    [MenuItem("Monster Pouch/QA/Wooden dummy/Capture frozen combat")]
    public static void RunCombat()
    {
        Begin("Native framebuffer of isolated visual-only summons in existing frozen QA battle. Not a damage/simulation/Android PASS.");
        try
        {
            RequireCombat();
            source = ((UnitArtCatalog)typeof(LocalGameUI).GetField("art", Any).GetValue(ui))?.Get("dummy");
            var owner = ui.Match.Config.Get("kayon");
            Check(source != null && owner != null && Advance != null, "Missing live dummy/Wudo catalog or AdvancePresentation.");
            for (int y = 5; y < 9 && origin == null; y++) for (int x = 1; x < 5; x++)
            {
                var cell = ui.Match.Board.GetCell(x, y);
                var right = ui.Match.Board.GetCell(x+1,y);
                var diag = ui.Match.Board.GetCell(x+1,y-1);
                if (Empty(cell) && Empty(right) && Empty(diag)) { origin = cell; break; }
            }
            Check(origin != null, "No empty visible route for the QA-only visual actor.");
            root = new GameObject("QA-WoodenDummy-Only") { hideFlags = HideFlags.DontSave };
            root.transform.SetParent(ui.Match.transform, false);
            actor = root.AddComponent<MonsterUnit>();
            var ownerStats = UnitStats.FromDefinition(owner, null, false);
            var stats = UnitStats.FromDefinition(WudoReworkDefinition.CreateDoll(ownerStats), null, false);
            actor.Initialize("qa-wooden-dummy-only", BoardSide.Blue, stats, true);
            // Anchor reference only. Never SetOccupant, add to Match.Actors, call CombatSimulation or issue damage.
            actor.SetCurrentCell(origin);
            view = root.AddComponent<UnitPresentation>(); view.enabled = false;
            Start(CombatSamples());
        }
        catch (Exception e) { Fail(e); throw; }
    }

    [MenuItem("Monster Pouch/QA/Wooden dummy/Capture lobby identity comparison")]
    public static void RunLobby()
    {
        Begin("Native lobby screenshot with temporary labelled QA comparison overlay: actual Duelo button beside new assembled summon. Does not claim the lobby naturally spawns this doll.");
        try
        {
            Check(ui.Match == null || ui.Match.Phase == MatchPhase.Menu, "Open the existing lobby; fixture does not navigate or change profiles.");
            root = new GameObject("QA-WoodenDummy-Lobby-Comparison", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler))
                { hideFlags = HideFlags.DontSave };
            var canvas = root.GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000;
            var scaler = root.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(540,960); scaler.matchWidthOrHeight = 0;
            var panel = new GameObject("QA comparison", typeof(RectTransform), typeof(Image));
            panel.transform.SetParent(root.transform, false); panel.GetComponent<Image>().color = new Color(.09f,.12f,.14f,.94f);
            panel.GetComponent<Image>().raycastTarget = false;
            var box = panel.GetComponent<RectTransform>(); box.anchorMin = box.anchorMax = new Vector2(.5f,.5f);
            box.sizeDelta = new Vector2(400,260);
            MakeImage(panel.transform, "Live Duelo button", Resources.Load<Sprite>("MonsterPouch/UI/BoardMenu/duelo-madera"), -95);
            MakeImage(panel.transform, "New summoned doll", WoodenDummyArt.LobbySprite, 95);
            var label = new GameObject("QA label", typeof(RectTransform), typeof(Text)); label.transform.SetParent(panel.transform,false);
            var text = label.GetComponent<Text>(); text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.text = "QA: BOTON DUELO  |  INVOCACION"; text.fontSize = 16; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
            label.GetComponent<RectTransform>().sizeDelta = new Vector2(390,30);
            label.GetComponent<RectTransform>().anchoredPosition = new Vector2(0,-108);
            // Validate the existing prop route also resolves the same resource, without changing any hero art.
            Check(LobbyRigAssets.Get("props", "wooden-dummy") == WoodenDummyArt.LobbySprite, "Shared lobby prop hunk missing.");
            Start(LobbySamples());
        }
        catch (Exception e) { Fail(e); throw; }
    }
    static void MakeImage(Transform parent, string name, Sprite sprite, float x)
    {
        Check(sprite != null, "Missing sprite: " + name);
        var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent,false);
        var image = go.GetComponent<Image>(); image.sprite = sprite; image.preserveAspect = true; image.raycastTarget = false;
        var rect = go.GetComponent<RectTransform>(); rect.sizeDelta = new Vector2(170,190); rect.anchoredPosition = new Vector2(x,12);
    }
    static IEnumerator LobbySamples()
    {
        yield return null; FrameTimingManager.CaptureFrameTimings(); yield return new WaitForEndOfFrame();
        Capture("lobby-button-reference-and-clean-doll");
    }
    static bool Empty(BoardCell cell) => cell != null && !cell.IsBlocked && cell.OccupiedBy == null && cell.ReservedBy == null;
    static void Begin(string scope)
    {
        Check(root == null && coroutine == null, "Fixture active; Cancel it before another run.");
        Check(Application.isPlaying && !EditorApplication.isCompiling, "Root must explicitly enter the existing isolated QA session.");
        Check(Screen.width == 540 && Screen.height == 960 || Screen.width == 1080 && Screen.height == 2400,
            "Set native Game view to 540x960 or 1080x2400 before Run. No resized/fabricated screenshots.");
        ui = Object.FindFirstObjectByType<LocalGameUI>(); Check(ui != null, "No live UI.");
        directory = Path.GetFullPath(Path.Combine(Application.dataPath,"../Logs/local-validation/wooden-dummy/" +
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Screen.width + "x" + Screen.height + "-" + Guid.NewGuid().ToString("N").Substring(0,6)));
        Directory.CreateDirectory(directory); report = new Report { Scope = scope, StartedUtc = DateTime.UtcNow.ToString("o") };
        var texture = Resources.Load<Texture2D>(WoodenDummyArt.ResourcePath);
        Check(texture != null && !texture.isReadable, "Atlas missing or retains a CPU pixel copy.");
        report.AtlasFormat = texture.format.ToString(); report.AtlasWidth = texture.width; report.AtlasHeight = texture.height;
        report.AtlasRuntimeBytes = Profiler.GetRuntimeMemorySizeLong(texture);
    }
    static void Start(IEnumerator steps)
    {
        AssemblyReloadEvents.beforeAssemblyReload += CancelForReload;
        EditorApplication.playModeStateChanged += PlayModeChanged;
        coroutine = ui.StartCoroutine(Drive(steps));
        if (report.Status != "running") coroutine = null;
    }
    static IEnumerator Drive(IEnumerator steps)
    {
        try
        {
            while (true)
            {
                bool next; object wait = null;
                try { next = steps.MoveNext(); if(next) wait = steps.Current; }
                catch(Exception e) { report.Error = e.ToString(); Debug.LogException(e); break; }
                if(!next) { report.Passed = true; break; }
                yield return wait;
            }
        }
        finally { (steps as IDisposable)?.Dispose(); Finish(); }
    }
    static IEnumerator CombatSamples()
    {
        Reset(4, false, false); Step(.06f);
        yield return Frame("arrival-quarter");
        Step(.20f); yield return Frame("arrival-settled");
        for(int team=0;team<2;team++) for(int d=0;d<8;d++)
        {
            Reset(d, team==1); yield return Frame("idle-" + team + "-" + d);
            int health = actor.CurrentHealth;
            Vector3 target = root.transform.position + (Vector3)WoodenDummyRigMotion.Direction((UnitFacing)d);
            view.Attack(target, false, .20f); Step(.10f);
            if(d==4 && team==0) yield return Frame("attack-coil-s");
            var committed = view.Facing; view.Face(BoardDirections[(d+4)%8]);
            Check(view.Facing == committed, "Target hint turned committed wooden strike.");
            Step(.10f); Check(view.AttackContactReached, "Visual contact misses supplied delay.");
            Check(actor.CurrentHealth==health, "Presentation mutated health.");
            yield return Frame("attack-contact-" + team + "-" + d);
            var before = view.VisualRoot.localPosition; var arm = view.VisualRoot.Find("body-rig");
            var rotation = arm.localRotation; Step(0);
            Check(view.VisualRoot.localPosition==before && arm.localRotation==rotation, "Zero-delta pause changed pose.");
            Step(.5f); Check(!view.IsAttacking, "Strike did not recover.");
        }
        foreach(var offset in new[]{new Vector2Int(1,0),new Vector2Int(1,-1)})
        {
            Reset(2,false); Vector3 start = root.transform.position;
            Vector3 end = ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(origin.X+offset.x,origin.Y+offset.y));
            view.Move(start,end,.8f); Step(.32f); yield return Frame("hop-prepare-"+offset.y);
            Step(.16f); yield return Frame("hop-air-"+offset.y);
            Step(.32f); Check(!view.IsMoving && Vector3.Distance(root.transform.position,end)<.0001f,"Hop failed to land.");
            yield return Frame("hop-land-"+offset.y);
        }
        Reset(3,false); view.Attack(root.transform.position+Vector3.right,false,.2f); Step(.10f); view.Die();
        Step(.16f); yield return Frame("death-interrupts-attack");
        view.SetFrozen(true); Step(.28f); yield return Frame("death-continues-at-round-end");
        Step(.3f); Check(view.DeathFinished,"Death unfinished after round freeze.");
        foreach(var renderer in view.VisualRoot.GetComponentsInChildren<SpriteRenderer>())
            Check(!renderer.enabled || renderer.color.a<=.001f,"Orphan rig after defeat.");
        yield return Frame("death-cleared");
        Reset(4,false); view.SetFullyHidden(true); Step(0);
        foreach(var renderer in view.VisualRoot.GetComponentsInChildren<SpriteRenderer>())
            Check(!renderer.enabled || renderer.forceRenderingOff,"Hidden dummy left visible arm.");
        view.SetFullyHidden(false); view.SetFrozen(true); Step(.5f);
        Check(!view.IsAttacking && !view.IsMoving,"Round-end did not settle.");
        yield return Frame("round-settled");
    }
    static IEnumerator Frame(string name)
    {
        RequireCombat(); FrameTimingManager.CaptureFrameTimings();
        yield return null; yield return new WaitForEndOfFrame(); Capture(name);
    }
    static void Reset(int direction,bool rival,bool settle=true)
    {
        RequireCombat(); root.transform.position=ui.Match.Mapper.GetWorldPosition(origin);
        view.Configure(actor,ui.Match.Mapper,source); view.enabled=false;
        if(rival)view.SetRivalContact(true);else view.SetAlliedContact();
        view.Face(BoardDirections[direction]); Step(settle?.3f:0);
        Check(WoodenDummyArt.IsWooden((UnitArt)typeof(UnitPresentation).GetField("art",Any).GetValue(view)),"Dummy rig conversion missing.");
        Check(view.Renderer.sprite.texture == WoodenDummyArt.LobbySprite.texture,"Unexpected texture.");
    }
    static void Step(float dt)=>Advance.Invoke(view,new object[]{dt});
    static void Capture(string name)
    {
        Texture2D image=ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            Check(image!=null&&image.width==Screen.width&&image.height==Screen.height,"No native framebuffer.");
            string path=Path.Combine(directory,name+".png"); File.WriteAllBytes(path,image.EncodeToPNG());
            int enabled=0;if(view!=null)foreach(var r in view.VisualRoot.GetComponentsInChildren<SpriteRenderer>())if(r.enabled)enabled++;
            uint count=FrameTimingManager.GetLatestTimings(1,timing);
            report.Samples.Add(new Sample{Name=name,Png=path,Width=image.width,Height=image.height,
                Facing=view!=null?view.Facing.ToString():"lobby",ActorWorld=view!=null?view.transform.position:Vector3.zero,
                VisualLocal=view!=null?view.VisualRoot.localPosition:Vector3.zero,EnabledBodyRenderers=enabled,
                ContactTint=view!=null?view.ContactShadowTint:Color.clear,AtlasRuntimeBytes=report.AtlasRuntimeBytes,
                CpuTimingAvailable=count>0&&timing[0].cpuFrameTime>0,GpuTimingAvailable=count>0&&timing[0].gpuFrameTime>0,
                CpuFrameMs=count>0?timing[0].cpuFrameTime:0,GpuFrameMs=count>0?timing[0].gpuFrameTime:0});
        }
        finally{if(image!=null)Object.DestroyImmediate(image);}
    }
    static void RequireCombat()
    {
        Check(Application.isPlaying&&!EditorApplication.isCompiling&&ui!=null&&ui.Match!=null&&!ui.Match.enabled&&
            !ui.Match.IsOnline&&!ui.Match.IsTraining&&ui.Match.Phase==MatchPhase.Combat&&!ui.MapTransitionActive&&
            !LoadingArtworkScreen.IsBlocking&&MonsterPouchNationNativePreview.Status().StartsWith("Ready; QA only;",StringComparison.Ordinal),
            "Requires the existing isolated frozen QA combat, never a live match or real profile.");
    }
    public static string Status()=>report==null?"Not run.":JsonUtility.ToJson(report,true);
    [MenuItem("Monster Pouch/QA/Wooden dummy/Cancel and remove QA objects")]
    public static void Cancel()
    {
        if(report!=null&&report.Status=="running")report.Error="Cancelled; not a PASS.";
        if(coroutine!=null&&ui!=null)ui.StopCoroutine(coroutine); Finish();
    }
    static void CancelForReload()=>Cancel();
    static void PlayModeChanged(PlayModeStateChange value){if(value==PlayModeStateChange.ExitingPlayMode)Cancel();}
    static void Fail(Exception e){if(report!=null)report.Error=e.ToString();Finish();}
    static void Check(bool test,string message){if(!test)throw new InvalidOperationException(message);}
    static void Finish()
    {
        AssemblyReloadEvents.beforeAssemblyReload-=CancelForReload;EditorApplication.playModeStateChanged-=PlayModeChanged;
        if(root!=null)Object.DestroyImmediate(root);
        root=null;view=null;actor=null;origin=null;coroutine=null;
        if(report==null||report.Status!="running")return;
        report.QaObjectsRemoved=true;report.FinishedUtc=DateTime.UtcNow.ToString("o");
        report.Status=report.Passed&&string.IsNullOrEmpty(report.Error)?"native-samples-awaiting-visual-review":"failed-or-cancelled";
        File.WriteAllText(Path.Combine(directory,"report.json"),JsonUtility.ToJson(report,true));
    }
}
