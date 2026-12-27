using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

// Native evidence: original artificial samples plus real planted seeds through the live presenter.
public sealed class VeldorRootsNativeCapturePlayTests
{
    EronyaMapTestAccount account;InteractionCaptureGameView gameView;LocalGameUI ui;
    readonly System.Collections.Generic.List<GameObject> samples=new System.Collections.Generic.List<GameObject>();
    [UnitySetUp] public IEnumerator Setup()
    {
        account=new EronyaMapTestAccount(0);gameView=new InteractionCaptureGameView();yield return gameView.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float end=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<end)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
        Assert.IsTrue(ui.Match.StartMatch("popow",new[]{"guarda-veterano"},98211));
        int slot=Enumerable.Range(0,ui.Match.Player.Offers.Count).First(i=>ui.Match.Player.Offers[i]?.UnitId=="guarda-veterano");
        Assert.IsTrue(ui.Match.BuyAndPlace(slot,ui.Match.Player.Offers[slot].Token,ui.Match.Board.GetCell(2,7)),ui.Match.Notice);
        Assert.IsTrue(ui.Match.Actors.Values.Any(a=>a.BaseStats.DefinitionId=="guarda-veterano"));
        Assert.GreaterOrEqual(ui.Match.Actors.Count,2,"Veldor and the hero provide real scale/occlusion references.");
        yield return null;yield return null;
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        foreach(var root in samples)if(root!=null)Object.Destroy(root);samples.Clear();
        if(ui!=null){ui.Match.Menu();ui.gameObject.SetActive(false);Object.Destroy(ui.gameObject);}yield return null;
        account?.Dispose();if(gameView!=null){gameView.RestoreSelection();yield return gameView.WaitForRestoration();}
    }
    [UnityTest] public IEnumerator RootsAtThreeRowsRemainInsideTheRealBoardInCompactAndTallViews()
    {
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var presenter=Object.FindFirstObjectByType<DocumentedBattleEffects>();Assert.NotNull(presenter);
        var create=typeof(DocumentedBattleEffects).GetMethod("CreatePersistentGroundVisual",flags);
        var size=typeof(DocumentedBattleEffects).GetMethod("SizeGroundRoots",BindingFlags.Static|BindingFlags.NonPublic);
        var layout=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        foreach(var resolution in new[]{new Vector2Int(540,960),new Vector2Int(1080,2400)})
        {
            layout.GetMethod("Resize").Invoke(null,new object[]{resolution.x+"x"+resolution.y});
            float end=Time.realtimeSinceStartup+15;
            while((Screen.width!=resolution.x||Screen.height!=resolution.y)&&Time.realtimeSinceStartup<end)yield return null;
            Assert.AreEqual(resolution.x,Screen.width);Assert.AreEqual(resolution.y,Screen.height);
            yield return null;yield return null;
            var visuals=new System.Collections.Generic.List<object>();
            foreach(var coordinates in new[]{new Vector2Int(1,2),new Vector2Int(3,5),new Vector2Int(2,7),new Vector2Int(4,8)})
            {
                BoardCell cell=ui.Match.Board.GetCell(coordinates.x,coordinates.y);
                var visual=create.Invoke(presenter,new object[]{"veldor-roots",ui.Match.Mapper.GetWorldPosition(cell),ui.Match.Mapper.CellSize});
                visual.GetType().GetField("Age").SetValue(visual,.22f);size.Invoke(null,new[]{visual});
                visuals.Add(visual);
                var root=(GameObject)visual.GetType().GetField("Root").GetValue(visual);samples.Add(root);
                var sprite=root.GetComponent<SpriteRenderer>();Assert.NotNull(sprite.sprite);Assert.AreEqual(23,sprite.sortingOrder);
                Assert.LessOrEqual(sprite.bounds.size.x,Mathf.Abs(ui.Match.Mapper.CellSize.x)*.881f);
                Assert.LessOrEqual(sprite.bounds.size.y,Mathf.Abs(ui.Match.Mapper.CellSize.y)*.841f);
            }
            foreach(float age in new[]{0f,.11f,.22f})
            {
                foreach(var visual in visuals){visual.GetType().GetField("Age").SetValue(visual,age);size.Invoke(null,new[]{visual});}
                yield return new WaitForEndOfFrame();
                string folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/veldor-roots");Directory.CreateDirectory(folder);
                string label="roots-samples-"+Screen.width+"x"+Screen.height+"-"+Mathf.RoundToInt(age*1000)+"ms";
                var image=ScreenCapture.CaptureScreenshotAsTexture();
                try{File.WriteAllBytes(Path.Combine(folder,label+".png"),image.EncodeToPNG());}finally{Object.DestroyImmediate(image);}
                File.WriteAllText(Path.Combine(folder,label+".txt"),"Native manually sampled presentation, rows2/5/7/8 incl Veldor's tile; no trap gameplay claim. age="+age+" cellSize="+ui.Match.Mapper.CellSize);
            }
            foreach(var root in samples)Object.Destroy(root);samples.Clear();yield return null;
        }
    }

    [UnityTest] public IEnumerator RealPlantedSeedsRenderAboveTheFloorThenClearOnConsumptionAndRoundEnd()
    {
        const BindingFlags hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        var match=ui.Match;match.Ready();Assert.AreEqual(MatchPhase.Combat,match.Phase);
        foreach(var unit in match.Actors.Values)
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(unit,true);
        float deadline=Time.realtimeSinceStartup+20;
        while((ui.AreRoundArrivalsInProgress||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<deadline)
            yield return null;
        Assert.IsFalse(ui.AreRoundArrivalsInProgress||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking);
        match.Advance(1.1f);yield return null;
        var simulation=match.Simulation;
        var veldor=match.Actors.Values.Single(u=>u.Side==BoardSide.Blue&&u.BaseStats.DefinitionId=="guarda-veterano");
        var actor=((IEnumerable)typeof(CombatSimulation).GetField("actors",hidden).GetValue(simulation))
            .Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==veldor);
        var plant=typeof(CombatSimulation).GetMethod("PlantVeldorSeeds",hidden);
        var presenter=Object.FindFirstObjectByType<DocumentedBattleEffects>();Assert.NotNull(presenter);
        var ground=(IDictionary)typeof(DocumentedBattleEffects).GetField("persistentGround",hidden).GetValue(presenter);
        GameObject[] Roots()=>ground.Values.Cast<object>().Select(v=>(GameObject)v.GetType().GetField("Root").GetValue(v))
            .Where(r=>r!=null&&r.name=="ground-veldor-roots").ToArray();

        Assert.AreEqual(1,(int)plant.Invoke(simulation,new[]{actor}));
        var seed=simulation.GroundEffects.Single(e=>e.Kind=="veldor-roots");
        deadline=Time.realtimeSinceStartup+2;
        while(Roots().Length!=1&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.AreEqual(1,Roots().Length,"The simulation seed must reach RefreshGround without creating a visual manually.");
        yield return new WaitForSecondsRealtime(.3f);
        var root=Roots().Single();var sprite=root.GetComponent<SpriteRenderer>();
        Assert.NotNull(sprite.sprite);Assert.AreEqual("roots-toy-v1",sprite.sprite.name);
        Assert.That(Vector3.Distance(root.transform.position,match.Mapper.GetWorldPosition(seed.Cell)),Is.LessThan(.0001f));
        Assert.AreEqual(23,sprite.sortingOrder);Assert.Greater(sprite.sortingOrder,18,"Playable floor order.");
        foreach(var unit in match.Actors.Values)
        {
            var body=unit.GetComponent<UnitPresentation>()?.Renderer;
            if(body==null||!body.enabled)continue;
            Assert.AreEqual(body.sortingLayerID,sprite.sortingLayerID);
            Assert.Less(sprite.sortingOrder,body.sortingOrder,"Roots remain below the characters.");
        }
        Assert.LessOrEqual(sprite.bounds.size.x,Mathf.Abs(match.Mapper.CellSize.x)*.881f);
        Assert.LessOrEqual(sprite.bounds.size.y,Mathf.Abs(match.Mapper.CellSize.y)*.841f);
        var layout=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        foreach(var resolution in new[]{new Vector2Int(540,960),new Vector2Int(1080,2400)})
        {
            layout.GetMethod("Resize").Invoke(null,new object[]{resolution.x+"x"+resolution.y});
            deadline=Time.realtimeSinceStartup+15;
            while((Screen.width!=resolution.x||Screen.height!=resolution.y)&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.AreEqual(resolution.x,Screen.width);Assert.AreEqual(resolution.y,Screen.height);
            yield return null;yield return new WaitForEndOfFrame();
            string folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/veldor-roots");Directory.CreateDirectory(folder);
            var image=ScreenCapture.CaptureScreenshotAsTexture();
            try{File.WriteAllBytes(Path.Combine(folder,"roots-real-seed-"+Screen.width+"x"+Screen.height+".png"),image.EncodeToPNG());}
            finally{Object.DestroyImmediate(image);}
        }
        var enemy=match.Actors.Values.First(u=>u.Side==BoardSide.Red&&u.IsAlive&&!u.IsFlying&&!u.IsProtectedDuringJump);
        Assert.IsTrue(match.Board.TryRepositionUnit(enemy,seed.Cell));
        match.Advance(CombatSimulation.TickDuration);
        Assert.IsTrue(enemy.IsRooted);Assert.IsFalse(simulation.GroundEffects.Any(e=>e.Kind=="veldor-roots"));
        deadline=Time.realtimeSinceStartup+2;
        while(Roots().Length!=0&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsEmpty(Roots());yield return null;Assert.IsTrue(root==null,"Consumed seed must lose its floor visual.");

        Assert.AreEqual(1,(int)plant.Invoke(simulation,new[]{actor}));
        deadline=Time.realtimeSinceStartup+2;
        while(Roots().Length!=1&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.AreEqual(1,Roots().Length);root=Roots().Single();
        foreach(var unit in match.Actors.Values.Where(u=>u.Side==BoardSide.Red))unit.ApplyDamage(100000);
        match.Advance(CombatSimulation.TickDuration);
        Assert.AreEqual(MatchPhase.RoundResult,match.Phase);
        deadline=Time.realtimeSinceStartup+2;
        while(Roots().Length!=0&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsEmpty(Roots());yield return null;Assert.IsTrue(root==null,"Round result must remove every floor root.");
    }
}
