using System;
using System.Collections;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

// Capture-only fixture. No production code, imported art, camera lens or combat rule is changed.
public sealed class RoyalLiveCapturePlayTests
{
    const int Seed=961115;
    const int HalfTickSteps=64; // Identical 3.2 authoritative seconds on all maps.
    static readonly string[] Maps={"royal"};
    LocalGameUI ui;
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    string folder;

    [UnitySetUp]public IEnumerator Load()
    {
        account=new EronyaMapTestAccount(50);
        view=new InteractionCaptureGameView();yield return view.Open(1080,1920);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;
        folder=Path.GetFullPath(Path.Combine("Logs","local-validation","royal-en-juego"));Directory.CreateDirectory(folder);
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
    IEnumerator CaptureArtworkStages()
    {
        var scenery=ui.Match.Mapper.GetComponent<NationArenaScenery>();
        var group=scenery.GetComponentsInChildren<UnityEngine.Rendering.SortingGroup>()
            .Single(item=>item.name=="Nation artwork pieces");
        var pieces=group.GetComponentsInChildren<SpriteRenderer>().OrderBy(piece=>piece.sortingOrder).ToArray();
        Assert.AreEqual(scenery.Artwork.ArtworkPieces.Length,pieces.Length);
        Assert.Greater(pieces.Length,10);
        Assert.AreEqual(pieces.Length,pieces.Select(piece=>piece.sprite.texture).Distinct().Count());
        Assert.IsTrue(pieces.Any(piece=>piece.name=="Torre lateral de los estandartes"));
        Assert.IsTrue(pieces.Any(piece=>piece.name=="Fuente y balaustrada del paseo"));
        Assert.AreEqual(60,scenery.TileCount);
        try
        {
            foreach(var piece in pieces) piece.enabled=false;
            yield return new WaitForEndOfFrame();
            SaveStage("01-patio-y-tablero");
            foreach(var piece in pieces.TakeWhile(piece=>piece.name!="Cipreses del paseo oeste"))
                piece.enabled=true;
            yield return new WaitForEndOfFrame();
            SaveStage("02-palacio");
        }
        finally
        {
            foreach(var piece in pieces) piece.enabled=true;
        }
        yield return new WaitForEndOfFrame();
    }
    void SaveStage(string name)
    {
        var capture=ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(folder,name+".png"),capture.EncodeToPNG()); }
        finally { Object.Destroy(capture); }
    }
    [UnityTest]public IEnumerator CaptureRoyalPreparationAndNaturalCombat()
    {
        File.WriteAllText(Path.Combine(folder,"conditions.txt"),
            "Royal preparation and natural combat; native ScreenCapture, 1080x1920; board6x10; seed961115; round1; Blue Bugaloo(2,7), Stein(1,8), Rosie(4,8); same seeded native bot; 64 half-ticks=3.2 simulation seconds rendered at natural cadence. No selection, range preview, modal or map transition. Gameplay rules and camera remain production defaults.\n");
        foreach(string id in Maps)
        {
            ui.Match.Menu();yield return Settled();ui.CloseModal();
            Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"stein","rosie"},Seed,id,id),id);
            yield return Settled();
            int formationCost=ui.Match.Config.Get("stein").BaseCost+ui.Match.Config.Get("rosie").BaseCost;
            ui.Match.Player.AddCombatCoins(Mathf.Max(0,formationCost-ui.Match.Player.Coins));
            Deploy("bugaloo",2,7);Deploy("stein",1,8);Deploy("rosie",4,8);
            ui.EndDragPreview();ui.CloseModal();
            Assert.AreEqual(6,BoardManager.Width);Assert.AreEqual(10,BoardManager.Height);
            // Capture actual preparation framebuffer before combat is started.
            yield return Settled();
            Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
            yield return CaptureArtworkStages();
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<AttackRangeGraphic>(true).Any(g=>g.isActiveAndEnabled));
            Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
            BoardVisualProjectionPlayTests.AssertFrameClearsHud(ui);
            var preparation=ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                Assert.AreEqual(1080,preparation.width);Assert.AreEqual(1920,preparation.height);
                File.WriteAllBytes(Path.Combine(folder,"royal-preparation.png"),preparation.EncodeToPNG());
            }
            finally{Object.Destroy(preparation);}
            File.WriteAllText(Path.Combine(folder,"royal-preparation.txt"),"map=royal\nphase=Preparation\nseed="+Seed+"\nboard=6x10\nresolution=1080x1920\n");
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
            Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
            BoardVisualProjectionPlayTests.AssertFrameClearsHud(ui);
            var frame=ScreenCapture.CaptureScreenshotAsTexture();
            try
            {
                Assert.AreEqual(1080,frame.width);Assert.AreEqual(1920,frame.height);
                File.WriteAllBytes(Path.Combine(folder,id+"-combat.png"),frame.EncodeToPNG());
            }
            finally{Object.Destroy(frame);}
            string actors=string.Join("\n",alive.OrderBy(a=>a.Side).ThenBy(a=>a.name).Select(a=>
                a.Side+" "+a.name+" cell="+a.CurrentCell?.Coordinates+" hp="+a.CurrentHealth));
            File.WriteAllText(Path.Combine(folder,id+"-combat.txt"),"map="+id+"\nseed="+Seed+"\nphase="+ui.Match.Phase+
                "\nsimulationSeconds="+ui.Match.Simulation.Elapsed.ToString("F3",System.Globalization.CultureInfo.InvariantCulture)+"\n"+actors);
        }
        Assert.AreEqual(1,Maps.Count(id=>File.Exists(Path.Combine(folder,id+"-combat.png"))));
    }
    // Explicit bridge entry only. Uses reflection to preserve the existing PlayMode asmdef.
    public static string Run()
    {
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static;
        Type Find(string name)=>AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType(name)).First(t=>t!=null);
        var editor=Find("UnityEditor.EditorApplication");
        foreach(string state in new[]{"isCompiling","isUpdating","isPlayingOrWillChangePlaymode"})
            if((bool)editor.GetProperty(state,flags).GetValue(null))return "Editor ocupado: "+state;
        var api=Find("UnityEditor.TestTools.TestRunner.Api.TestRunnerApi");
        if((bool)api.GetMethod("IsRunActive",flags).Invoke(null,null))return "Editor ocupado: test activo";
        var filterType=Find("UnityEditor.TestTools.TestRunner.Api.Filter");
        var filter=Activator.CreateInstance(filterType);
        filterType.GetField("testMode").SetValue(filter,Enum.Parse(Find("UnityEditor.TestTools.TestRunner.Api.TestMode"),"PlayMode"));
        filterType.GetField("testNames").SetValue(filter,new[]{"RoyalLiveCapturePlayTests.CaptureRoyalPreparationAndNaturalCombat"});
        var filters=Array.CreateInstance(filterType,1);filters.SetValue(filter,0);
        var settingsType=Find("UnityEditor.TestTools.TestRunner.Api.ExecutionSettings");
        var settings=Activator.CreateInstance(settingsType,new object[]{filters});
        var runner=ScriptableObject.CreateInstance(api);
        return "guid="+api.GetMethod("Execute",new[]{settingsType}).Invoke(runner,new[]{settings})+"; output=Logs/local-validation/royal-en-juego";
    }
}
