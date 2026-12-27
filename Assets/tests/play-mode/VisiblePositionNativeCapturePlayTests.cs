using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Real main scene and real GameView pixels. Run only by the single Unity operator.
// Component scenarios intentionally deliver controlled movement/status events;
// they do not claim an autonomous matchmaking/AI or Android acceptance test.
public sealed class VisiblePositionNativeCapturePlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    LocalGameUI ui;
    BattleUnit target,source;
    UnitPresentation view;
    InteractionCaptureGameView capture;
    EronyaMapTestAccount account;
    int width,height;

    [UnityTest] public IEnumerator VisiblePosition540x960()=>Run(540,960);
    [UnityTest] public IEnumerator VisiblePosition1080x2400()=>Run(1080,2400);

    object Call(string method,params object[] values)
    {
        var info=typeof(CombatSimulation).GetMethod(method,Hidden);Assert.NotNull(info,method);
        var parameters=info.GetParameters();var args=new object[parameters.Length];
        for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:parameters[i].DefaultValue;
        return info.Invoke(ui.Match.Simulation,args);
    }
    object Clock(BattleUnit actor)=>Call("Clock",actor);
    void Effect(RuleEffectId effect,float duration,float amount=0)=>Call("ApplyRulePayload",Clock(source),Clock(target),
        new EffectPayload{Effect=effect,DurationSeconds=duration,Amount=amount},"native-visible-position");
    void Sample(float seconds)
    {
        ui.Match.Simulation.Step(seconds);
        typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden).Invoke(view,new object[]{seconds});
    }
    void BeginWalk()
    {
        var board=ui.Match.Board;var origin=board.GetCell(2,5);var destination=board.GetCell(3,5);
        Assert.True(board.TryRepositionUnit(target,origin));view.SnapToCell();
        Assert.True(board.TryReserveCell(target,destination));
        view.Move(ui.Match.Mapper.GetWorldPosition(origin),ui.Match.Mapper.GetWorldPosition(destination),1);
    }
    IEnumerator Run(int requestedWidth,int requestedHeight)
    {
        width=requestedWidth;height=requestedHeight;
        capture=new InteractionCaptureGameView();yield return capture.Open(width,height);
        account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        Assert.True(ui.Match.StartMatch("cael",new[]{"atong","flo"}));
        ui.Match.Player.AddCombatCoins(200);
        int targetColumn=2;
        foreach(string needed in new[]{"atong","flo"})
        {
            int slot=-1;
            for(int attempt=0;attempt<20&&slot<0;attempt++)
            {
                slot=Enumerable.Range(0,ui.Match.Player.Offers.Count).Where(i=>ui.Match.Player.Offers[i]?.UnitId==needed).DefaultIfEmpty(-1).First();
                if(slot<0)Assert.True(ui.Match.Reroll(ui.Match.Player.OfferVersion),ui.Match.Notice);
            }
            Assert.GreaterOrEqual(slot,0,"Acquire "+needed+"; membership in the pouch is not deployment.");
            Assert.True(ui.Match.BuyAndPlace(slot,ui.Match.Player.Offers[slot].Token,ui.Match.Board.GetCell(targetColumn++,6)),ui.Match.Notice);
        }
        ui.Match.Ready();
        float until=Time.realtimeSinceStartup+20;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.False(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive);
        var actors=ui.Match.Actors.Values.ToArray();
        Assert.True(actors.Any(a=>a.GetComponent<UnitPresentation>()?.FigureId=="atong"),"Deployed Atong target missing.");
        Assert.True(actors.Any(a=>a.GetComponent<UnitPresentation>()?.FigureId=="flo"),"Deployed Floru replacement missing.");
        foreach(var actor in actors)
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,true);
        target=actors.First(a=>a.GetComponent<UnitPresentation>()?.FigureId=="atong");
        source=actors.First(a=>a.Side!=target.Side);
        foreach(var actor in actors)ui.Match.Board.ReleaseUnit(actor);
        for(int i=0;i<actors.Length;i++)Assert.True(ui.Match.Board.TryOccupyCell(actors[i],i%6,9-i/6));
        Assert.True(ui.Match.Board.TryRepositionUnit(source,ui.Match.Board.GetCell(4,6)));
        foreach(var actor in actors)actor.GetComponent<UnitPresentation>().SnapToCell();
        view=target.GetComponent<UnitPresentation>();view.enabled=false;
        ui.Match.Pause(true);yield return null;

        foreach(var status in new[]{RuleEffectId.Stun,RuleEffectId.RootVines})
        foreach(float progress in new[]{.3f,.7f})
        {
            BeginWalk();var hop=TileHopProfile.For(view.FigureId);Sample(hop.Prepare+hop.Air*progress);var ground=view.VisibleGroundWorldPosition;
            yield return Capture(status+"-"+progress+"-before");
            Effect(status,.6f);Sample(0);
            Assert.True(view.IsHoldingVisiblePosition);Assert.Less(Vector3.Distance(ground,view.VisibleGroundWorldPosition),.001f);
            yield return Capture(status+"-"+progress+"-contact");
            Sample(.2f);yield return Capture(status+"-"+progress+"-settled");
            var paused=view.VisibleTargetWorldPosition;
            yield return new WaitForSecondsRealtime(.15f);Sample(0);
            Assert.Less(Vector3.Distance(paused,view.VisibleTargetWorldPosition),.001f);
            Sample(.7f);Sample(.3f);yield return Capture(status+"-"+progress+"-recovered");
        }

        // A personal rooted recipient follows a push; an unrelated terrain marker stays put.
        BeginWalk();var rootedHop=TileHopProfile.For(view.FigureId);Sample(rootedHop.Prepare+rootedHop.Air*.3f);Effect(RuleEffectId.RootVines,2);
        var statuses=Object.FindFirstObjectByType<CombatStatusEffects>();Assert.NotNull(statuses);
        typeof(CombatStatusEffects).GetMethod("HealArea",Hidden).Invoke(statuses,new object[]{ui.Match.Board.GetCell(1,4)});
        var effects=(IList)typeof(CombatStatusEffects).GetField("active",Hidden).GetValue(statuses);
        var terrain=effects.Cast<object>().Last(f=>(string)f.GetType().GetField("Kind").GetValue(f)=="heal-area");
        var terrainFloor=(SpriteRenderer)terrain.GetType().GetField("Floor").GetValue(terrain);
        var terrainPosition=terrainFloor.transform.position;
            Effect(RuleEffectId.Push,.6f,1);Sample(0);Assert.True(view.IsPresentingDisplacement);
            yield return Capture("push-nonlethal-start");Sample(.3f);yield return Capture("push-nonlethal-middle");
            Sample(.3f);Assert.False(view.IsPresentingDisplacement);yield return Capture("push-nonlethal-end");
            Assert.AreEqual(terrainPosition,terrainFloor.transform.position,"a real terrain HealArea stays at its cell");
        Sample(2);

        BeginWalk();Sample(.7f);
        Effect(RuleEffectId.Push,.6f,1);Sample(.2f);
        var beforeDeath=view.VisibleGroundWorldPosition;
        target.ApplyDamage(100000);ui.Match.Board.ReleaseUnit(target);view.Die();
        Assert.False(target.IsAlive);Assert.True(view.TryGetPresentationAnchors(out var anchors));
        Assert.IsNull(anchors.OccupiedCell);Assert.Less(Vector3.Distance(beforeDeath,anchors.GroundWorldPosition),.001f);
        yield return Capture("push-lethal-contact");Sample(.2f);yield return Capture("push-lethal-travel");
        Sample(.2f);yield return Capture("push-lethal-landing");Sample(.3f);yield return Capture("push-lethal-death");
        Sample(.4f);Assert.True(view.DeathFinished);
        target=actors.First(a=>a.GetComponent<UnitPresentation>()?.FigureId=="flo");
        view=target.GetComponent<UnitPresentation>();view.enabled=false;
        yield return MidStepDeathWithReleasedProjectile();
    }

    IEnumerator MidStepDeathWithReleasedProjectile()
    {
        // Same real renderer entry point as ProjectileArrivalRegressionPlayTests.
        // A captured visual emission does not queue damage or mutate the simulation.
        var sourceObject=new GameObject("native-fixture-released-drayven-projectile");
        try
        {
            var stats=new UnitStats(100,1,range:1,attackInterval:100,moveInterval:100);
            typeof(UnitStats).GetField("definitionId",Hidden).SetValue(stats,"drayven");
            typeof(UnitStats).GetField("usesDocumentedRules",Hidden).SetValue(stats,true);
            var emitter=sourceObject.AddComponent<WhelpUnit>();emitter.Initialize("fixture-drayven",source.Side,stats);
            emitter.transform.position=ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(4,6));
            BeginWalk();var flight=TileHopProfile.For(view.FigureId);Sample(flight.Prepare+flight.Air*.3f);var ground=view.VisibleGroundWorldPosition;
            var start=ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(2,5));
            var end=ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(3,5));
            Assert.Greater(Vector2.Distance(start,ground),.05f,"Death scenario must leave its origin.");
            Assert.Greater(Vector2.Distance(end,ground),.05f,"Death scenario must remain between cells.");
            var emission=typeof(CombatAttackPresentationSnapshot).GetConstructors(Hidden).Single().Invoke(
                new object[]{emitter,target,"drayven-marea-del-norte",true,900001L,1.2f,null,null});
            var context=typeof(CombatSimulation).GetProperty("CurrentAttackPresentation");
            var renderer=Object.FindFirstObjectByType<DocumentedBattleEffects>();Assert.NotNull(renderer);
            context.SetValue(ui.Match.Simulation,emission);
            try{typeof(DocumentedBattleEffects).GetMethod("Attacked",Hidden).Invoke(renderer,new object[]{emitter,target,false});}
            finally{context.SetValue(ui.Match.Simulation,null);}
            ui.Match.Pause(false);yield return null;
            Assert.True(ui.CanvasRoot.GetComponentsInChildren<Image>().Any(i=>i.name=="aquarion-flight"));
            yield return Capture("projectile-in-flight-walking-target");
            target.ApplyDamage(100000);ui.Match.Board.ReleaseUnit(target);view.Die();
            Assert.Less(Vector3.Distance(ground,view.VisibleGroundWorldPosition),.001f);
            Assert.True(view.TryGetPresentationAnchors(out _));
            yield return Capture("projectile-in-flight-midstep-death-contact");
            Sample(.2f);yield return null;yield return Capture("projectile-in-flight-midstep-death");
            Assert.True(ui.CanvasRoot.GetComponentsInChildren<Image>().Any(i=>i.name=="aquarion-flight"),"released flight survives logical death");
            Sample(.6f);yield return null;yield return Capture("projectile-in-flight-death-finished");
            Sample(.3f);yield return null;yield return Capture("projectile-last-visible-contact");
        }
        finally{Object.Destroy(sourceObject);ui.Match.Pause(true);}
    }

    IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
        var pixels=ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            Assert.AreEqual(width,pixels.width);Assert.AreEqual(height,pixels.height);
            string directory="Logs/local-validation/astra-posicion-visible/"+width+"x"+height;
            Directory.CreateDirectory(directory);
            string safe=name.Replace(',', '-').Replace('.', '-');
            File.WriteAllBytes(Path.Combine(directory,safe+".png"),pixels.EncodeToPNG());
            File.WriteAllText(Path.Combine(directory,safe+".json"),JsonUtility.ToJson(new AnchorEvidence{
                scenario=name,ground=view.VisibleGroundWorldPosition,visible=view.VisibleTargetWorldPosition,
                logicalCell=target.CurrentCell==null?"none":target.CurrentCell.X+","+target.CurrentCell.Y,
                alive=target.IsAlive,dying=view.IsDying,pushTail=view.IsFinishingLethalPush},true));
        }
        finally{Object.Destroy(pixels);}
    }
    [Serializable] sealed class AnchorEvidence
    {public string scenario,logicalCell;public Vector3 ground,visible;public bool alive,dying,pushTail;}

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null){ui.Match.Pause(false);ui.Match.Menu();}
        account?.Dispose();
        if(capture!=null){capture.RestoreSelection();yield return capture.WaitForRestoration();}
    }
}
