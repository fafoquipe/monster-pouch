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
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Requires the astra-posicion-visible anchor contract. Real scene/renderer and native pixels;
// controlled fixture events, not autonomous AI or visual approval. Never queues damage from VFX.
public sealed class ProjectileVisibleTargetNativePlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    LocalGameUI ui; BattleUnit target,source; UnitPresentation view;
    EronyaMapTestAccount account; InteractionCaptureGameView capture;
    GameObject emitterObject; string directory;
    object Call(string method,params object[] values)
    {
        var info=typeof(CombatSimulation).GetMethod(method,Hidden);Assert.NotNull(info,method);
        var ps=info.GetParameters();var args=new object[ps.Length];
        for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:ps[i].DefaultValue;
        return info.Invoke(ui.Match.Simulation,args);
    }
    void Effect(RuleEffectId effect,float duration,float amount=0)=>Call("ApplyRulePayload",Call("Clock",source),Call("Clock",target),
        new EffectPayload{Effect=effect,DurationSeconds=duration,Amount=amount},"projectile-visible-target-fixture");
    void Sample(float delta)
    {
        var simulation=ui.Match.Simulation;float before=simulation.Elapsed;
        Assert.False(simulation.Finished,"The disposable QA round must survive the target's death.");
        simulation.Step(delta);
        Assert.False(simulation.Finished,"A surviving ally on each side must keep the flight clock running.");
        Assert.Greater(simulation.Elapsed,before,"A requested fixture step must advance the actual simulation clock.");
        typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden).Invoke(view,new object[]{delta});
    }
    // Selected Whelps are shop inventory, not deployed allies. Build two symmetric
    // disposable pouches so killing the victim cannot end one side's round early.
    PouchState CapturePouch(BoardSide side)
    {
        var pieces=new[]{"atong","flo"};
        var pouch=new PouchState(ui.Match.Config,961126,"cael",side,pieces,AbilityAccessSnapshot.Unrestricted);
        pouch.BeginPreparation(1);pouch.AddCombatCoins(500);
        for(int pass=0;pass<20&&pieces.Any(id=>!pouch.Owned.ContainsKey(id));pass++)
        {
            for(int i=0;i<pouch.Offers.Count;i++)
            {
                var offer=pouch.Offers[i];
                if(offer!=null&&!pouch.Owned.ContainsKey(offer.UnitId))Assert.True(pouch.TryBuy(i,offer.Token,out _));
            }
            if(pieces.Any(id=>!pouch.Owned.ContainsKey(id)))Assert.True(pouch.TryReroll(pouch.OfferVersion,out _));
        }
        Assert.True(pieces.All(id=>pouch.Owned.ContainsKey(id)),"The fixture must actually acquire its surviving allies.");
        int column=0;
        foreach(var owned in pouch.Owned.Values)
            Assert.True(pouch.TrySetLocation(owned.Definition.Id,UnitLocation.Field,new Vector2Int(column++,side==BoardSide.Blue?8:1),out _));
        return pouch;
    }
    Image[] Terminals()=>ui.CanvasRoot.GetComponentsInChildren<Image>().Where(i=>i.name=="aquarion-area").ToArray();
    bool OwnsEffectRoot(DocumentedBattleEffects renderer,RectTransform effectRoot)
        =>((System.Collections.Generic.HashSet<RectTransform>)typeof(DocumentedBattleEffects)
            .GetField("impactVisuals",Hidden).GetValue(renderer)).Contains(effectRoot);
    bool InFlight()=>ui.CanvasRoot.GetComponentsInChildren<Image>().Any(i=>i.name=="aquarion-flight");
    [UnityTest,Explicit("Native main-scene QA after merging both anchor and projectile deliveries.")]
    public IEnumerator CaptureHeldAndLethalPushBlue()=>Run(BoardSide.Blue);
    [UnityTest,Explicit("Native main-scene QA after merging both anchor and projectile deliveries.")]
    public IEnumerator CaptureHeldAndLethalPushRed()=>Run(BoardSide.Red);

    IEnumerator Run(BoardSide side)
    {
        account=new EronyaMapTestAccount(0);capture=new InteractionCaptureGameView();yield return capture.Open(540,960);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        Assert.True(ui.Match.StartMatch("cael",new[]{"atong","flo"},961126));
        typeof(MatchController).GetMethod("ClearActors",Hidden).Invoke(ui.Match,null);
        typeof(MatchController).GetProperty("Player").SetValue(ui.Match,CapturePouch(BoardSide.Blue));
        typeof(MatchController).GetProperty("Bot").SetValue(ui.Match,CapturePouch(BoardSide.Red));
        typeof(MatchController).GetMethod("SyncActors",Hidden).Invoke(ui.Match,null);
        ui.Match.Ready();
        float deadline=Time.realtimeSinceStartup+25;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.False(LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive);
        var actors=ui.Match.Actors.Values.ToArray();
        foreach(var team in new[]{BoardSide.Blue,BoardSide.Red})
            Assert.GreaterOrEqual(actors.Count(a=>a.Side==team&&a.IsAlive),2,"Both sides need a survivor after the fixture's lethal hit.");
        foreach(var actor in actors)typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,true);
        target=actors.First(a=>a.Side==side&&a.GetComponent<UnitPresentation>()!=null);
        source=actors.First(a=>a.Side!=side);
        foreach(var actor in actors)ui.Match.Board.ReleaseUnit(actor);
        for(int i=0;i<actors.Length;i++)Assert.True(ui.Match.Board.TryOccupyCell(actors[i],i%6,9-i/6));
        Assert.True(ui.Match.Board.TryRepositionUnit(source,ui.Match.Board.GetCell(4,6)));
        Assert.True(ui.Match.Board.TryRepositionUnit(target,ui.Match.Board.GetCell(2,5)));
        foreach(var actor in actors)actor.GetComponent<UnitPresentation>()?.SnapToCell();
        view=target.GetComponent<UnitPresentation>();view.enabled=false;
        directory=Path.GetFullPath("Logs/local-validation/astra-projectile-target/"+side+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));Directory.CreateDirectory(directory);
        Assert.True(ui.Match.Board.TryReserveCell(target,ui.Match.Board.GetCell(3,5)));
        view.Move(ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(2,5)),ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(3,5)),1);
        // Root during flight, after the actual hero's anticipation phase.
        var hop=TileHopProfile.For(view.FigureId);Sample(hop.Prepare+hop.Air*.5f);Effect(RuleEffectId.RootVines,2);Sample(.2f);
        Assert.True(view.TryGetPresentationAnchors(out var held));
        Assert.Greater(Vector3.Distance(held.GroundWorldPosition,ui.Match.Mapper.GetWorldPosition(target.CurrentCell)),.05f,"Fixture must actually stop between cells.");
        var tracker=ProjectileVisualTarget.Center(target);
        Assert.Less(Vector3.Distance(tracker.Sample(),Vector3.Lerp(held.FootPivotWorldPosition,held.HeadWorldPosition,.5f)),.001f);
        // Contact rotates with the drawn body; the upright health-bar point is independent.
        var savedRotation=view.VisualRoot.rotation;var hudBefore=view.VitalsHeadWorldPosition;
        view.VisualRoot.rotation=Quaternion.AngleAxis(78,Vector3.forward)*savedRotation;
        Assert.Less(Vector3.Distance(tracker.Sample(),(view.VisualRoot.position+view.VisibleHeadWorldPosition)*.5f),.001f);
        Assert.That(Vector3.Distance(tracker.Sample(),view.VisualRoot.position),Is.EqualTo(Vector3.Distance(view.VisualRoot.position,view.VisibleHeadWorldPosition)*.5f).Within(.001f));
        Assert.AreEqual(hudBefore,view.VitalsHeadWorldPosition);
        view.VisualRoot.rotation=savedRotation;tracker.Sample();

        // Emit an immutable presentation through the real documented renderer. No damage/super is queued.
        emitterObject=new GameObject("controlled-drayven-visual-emitter");
        var stats=new UnitStats(100,1,range:1,attackInterval:100,moveInterval:100);
        typeof(UnitStats).GetField("definitionId",Hidden).SetValue(stats,"drayven");
        typeof(UnitStats).GetField("usesDocumentedRules",Hidden).SetValue(stats,true);
        var emitter=emitterObject.AddComponent<WhelpUnit>();emitter.Initialize("fixture-emitter",source.Side,stats);emitter.transform.position=source.transform.position;
        const float travel=1.5f;float arrivalAt=ui.Match.Simulation.Elapsed+travel;
        var emission=typeof(CombatAttackPresentationSnapshot).GetConstructors(Hidden).Single().Invoke(new object[]{emitter,target,"drayven-marea-del-norte",true,900002L,travel,null,null});
        var context=typeof(CombatSimulation).GetProperty("CurrentAttackPresentation");
        var renderer=Object.FindFirstObjectByType<DocumentedBattleEffects>();Assert.NotNull(renderer);
        context.SetValue(ui.Match.Simulation,emission);
        try{typeof(DocumentedBattleEffects).GetMethod("Attacked",Hidden).Invoke(renderer,new object[]{emitter,target,false});}
        finally{context.SetValue(ui.Match.Simulation,null);}
        yield return null;Assert.True(InFlight());
        var emittedFlight=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="aquarion-flight");
        var flightRoot=(RectTransform)emittedFlight.transform.parent;
        Assert.True(OwnsEffectRoot(renderer,flightRoot),"The captured flight starts as a registered runtime effect.");
        yield return Shot("launch-held-target",tracker);
        Sample(.3f);yield return null;Assert.True(InFlight());yield return Shot("trajectory-held-target",tracker);
        Effect(RuleEffectId.Push,.6f,1);Sample(.15f);yield return null;
        target.ApplyDamage(100000);ui.Match.Board.ReleaseUnit(target);view.Die();
        Assert.False(target.IsAlive);Assert.True(view.TryGetPresentationAnchors(out _));
        yield return Shot("death-during-push",tracker);
        Sample(.2f);yield return null;Assert.True(InFlight());
        Assert.True(view.TryGetPresentationAnchors(out var dying));
        Assert.Less(Vector3.Distance(tracker.Sample(),Vector3.Lerp(dying.FootPivotWorldPosition,dying.HeadWorldPosition,.5f)),.001f);
        yield return Shot("trajectory-lethal-push",tracker);
        Sample(.25f);yield return null;yield return Shot("push-landing",tracker);
        Sample(.3f);yield return null;yield return Shot("last-visible-contact",tracker);
        // Cross the captured release+travel boundary, then hold only the presentation
        // clock while capturing its short (.38 s) terminal. GPU/file latency cannot
        // consume the observation window, and round termination cannot fake arrival.
        Sample(Mathf.Max(CombatSimulation.TickDuration,arrivalAt-ui.Match.Simulation.Elapsed+CombatSimulation.TickDuration));
        Assert.GreaterOrEqual(ui.Match.Simulation.Elapsed,arrivalAt);
        ui.Match.Pause(true);
        for(int frame=0;frame<3&&Terminals().Length==0;frame++)yield return null;
        var terminal=Terminals();
        Assert.AreEqual(1,terminal.Length,"One captured Drayven orb owns one terminal; no ground-cell duplicate.");
        Assert.True(DrayvenWaterVisuals.Available);
        var center=(Vector2)typeof(DocumentedBattleEffects).GetMethod("Point",Hidden).Invoke(renderer,new object[]{tracker.Sample()});
        var image=terminal[0];
        var opaqueCenter=image.rectTransform.anchoredPosition-ProjectileVisualSizing.CenterOffset(image,null);
        Assert.Less(Vector2.Distance(center,opaqueCenter),1.1f,"Opaque terminal centre follows the same victim, including a lethal push.");
        // The terminal is created after ReleaseEffect has removed the old root
        // from its owner and queued Destroy. A hierarchy query in this coroutine
        // turn can still see that queued object; it is not an active flight owner.
        int terminalFrame=Time.frameCount;
        bool registered=OwnsEffectRoot(renderer,flightRoot),pendingDestroy=emittedFlight!=null;
        string lifecycle="Terminal frame="+terminalFrame+"\nRegistered flight root="+registered+
            "\nFlight object pending destroy="+pendingDestroy+"\nElapsed="+ui.Match.Simulation.Elapsed;
        File.WriteAllText(Path.Combine(directory,"flight-retirement.txt"),lifecycle);
        Assert.False(registered,"Runtime must release its flight root before starting the terminal.");
        // Let Unity finish this frame's deferred destruction with timeScale > 0.
        // Match remains disabled, so the simulation clock cannot advance here.
        // Pause again at the render boundary to hold the short terminal for PNGs.
        float arrivalElapsed=ui.Match.Simulation.Elapsed;
        ui.Match.Pause(false);
        yield return new WaitForEndOfFrame();
        ui.Match.Pause(true);
        lifecycle+="\nRender boundary frame="+Time.frameCount+"\nFlight destroyed="+(emittedFlight==null)+
            "\nRoot destroyed="+(flightRoot==null)+"\nRemaining flights="+
            ui.CanvasRoot.GetComponentsInChildren<Image>().Count(i=>i.name=="aquarion-flight");
        File.WriteAllText(Path.Combine(directory,"flight-retirement.txt"),lifecycle);
        Assert.AreEqual(arrivalElapsed,ui.Match.Simulation.Elapsed,"The render boundary must not advance combat.");
        Assert.True(emittedFlight==null&&flightRoot==null,"Queued flight and root must be destroyed at the render boundary.");
        Assert.False(InFlight(),"No flight may persist after deferred destruction has been processed.");
        Assert.AreEqual(1,Terminals().Length,"The single terminal must survive its capture boundary.");
        yield return Shot("flight-end",tracker);
        yield return Shot("terminal-body-centre",tracker);
        ui.Match.Pause(false);
        float retirementDeadline=Time.realtimeSinceStartup+2;
        while(Terminals().Length>0&&Time.realtimeSinceStartup<retirementDeadline)yield return null;
        Assert.AreEqual(0,Terminals().Length,"The terminal must retire after its original short lifetime, without replay.");
        var retained=tracker.Sample();view.gameObject.SetActive(false);target.transform.position+=Vector3.one*10;
        Assert.AreEqual(retained,tracker.Sample(),"Retired view cannot snap to logical/root fallback.");
        File.WriteAllText(Path.Combine(directory,"scope.txt"),"Native screenshots require review. Controlled root/push and renderer emission; lethal damage belongs to the fixture. No actual projectile impact was invented. Pair with CaptureRosterAndRealEvents for authoritative contacts and animations. Both teams use the same scenario; no visual approval is inferred from presence assertions.");
    }
    IEnumerator Shot(string name,ProjectileVisualTarget tracker)
    {
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
        var shot=ScreenCapture.CaptureScreenshotAsTexture();
        try{Assert.AreEqual(540,shot.width);Assert.AreEqual(960,shot.height);File.WriteAllBytes(Path.Combine(directory,name+".png"),shot.EncodeToPNG());}
        finally{Object.Destroy(shot);}
        File.WriteAllText(Path.Combine(directory,name+".txt"),"Elapsed="+ui.Match.Simulation.Elapsed+"\nFinished="+ui.Match.Simulation.Finished+"\nTarget="+target.UnitId+"\nLast visible contact="+tracker.Sample()+"\nLogical="+target.CurrentCell?.Coordinates+"\nAlive="+target.IsAlive+"\nDeathFinished="+view.DeathFinished);
    }
    [UnityTearDown]public IEnumerator Cleanup()
    {
        if(emitterObject!=null)Object.Destroy(emitterObject);if(ui!=null){ui.Match.Pause(false);ui.Match.Menu();}
        account?.Dispose();if(capture!=null){capture.RestoreSelection();yield return capture.WaitForRestoration();}
    }
}
