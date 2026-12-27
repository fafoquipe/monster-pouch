using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

// Native acceptance: temporary hierarchy and cloned resources. No scene/save/PlayerPrefs writes.
public sealed class StrongImpactFeedbackPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    GameObject root;BoardManager board;BoardWorldMapper mapper;CombatSimulation sim;MatchController match;
    CombatCharacterAnimationFeedback feedback;Camera camera;BattleUnit source,target,other;
    CharacterDefinition authored,clone;Dictionary<string,CharacterDefinition> artwork;
    Matrix4x4 originalProjection;
    GameObject Make(string name){var go=new GameObject(name);go.transform.SetParent(root.transform);return go;}
    void Set(string name,object value)=>typeof(MatchController).GetProperty(name).SetValue(match,value);
    void Emit(string name,params object[] args)=>((Delegate)typeof(MatchController).GetField(name,Hidden).GetValue(match))?.DynamicInvoke(args);
    object Core(string name,params object[] args)=>typeof(CombatSimulation).GetMethod(name,Hidden).Invoke(sim,args);
    object Clock(BattleUnit unit)=>Core("Clock",unit);
    void Render()=>typeof(CombatCharacterAnimationFeedback).GetMethod("LateUpdate",Hidden).Invoke(feedback,null);
    void Advance(float dt){sim.Step(dt);Render();}
    BattleUnit Unit(UnitDefinition definition,int x,int y,BoardSide side,params int[] tricks)
    {
        var owned=new OwnedUnit(definition);foreach(int i in tricks)owned.Tricks[i]=true;
        var unit=Make(definition.Id+x).AddComponent<WhelpUnit>();unit.Initialize(unit.name,side,UnitStats.FromDefinition(definition,owned));
        Assert.True(board.TryOccupyCell(unit,x,y));unit.transform.position=mapper.GetWorldPosition(unit.CurrentCell);return unit;
    }
    void Setup(string id,params int[] tricks)=>SetupSide(id,BoardSide.Blue,false,tricks);
    void SetupSide(string id,BoardSide side,bool authoredProfiles,params int[] tricks)
    {
        Cleanup();root=new GameObject("Strong impact native fixture");board=Make("board").AddComponent<BoardManager>();board.BuildBoard();
        mapper=Make("mapper").AddComponent<BoardWorldMapper>();mapper.Configure(board,null,new Vector2(1.4f,-1.17f),Vector2.zero);
        authored=CharacterUiArtwork.GetCharacter(id);Assert.NotNull(authored,id);clone=Object.Instantiate(authored);
        if(!authoredProfiles)clone.Animations=new CharacterAnimationSet(); // Exercise old serialized defaults without editing the resource.
        artwork=(Dictionary<string,CharacterDefinition>)typeof(CharacterUiArtwork).GetField("Characters",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);artwork[id]=clone;
        var definition=clone.CreateRuntimeDefinition();definition.Damage=10;definition.AttackWindup=.1f;definition.AttackHold=definition.AttackRecovery=0;
        definition.MoveInterval=definition.AttackInterval=100;definition.EnergyMax=100;definition.EnergyPerSecond=0;
        var enemy=side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue;
        source=Unit(definition,2,5,side,tricks);
        target=Unit(new UnitDefinition{Id="impact-target",MaxHealth=10000,Damage=0,MoveInterval=100,AttackInterval=100},3,5,enemy);
        other=Unit(new UnitDefinition{Id="impact-other",MaxHealth=10000,Damage=0,MoveInterval=100,AttackInterval=100},3,4,enemy);
        sim=new CombatSimulation(board,1,0);sim.Begin(new[]{source,target,other});
        foreach(var u in new[]{source,target,other}){var a=Clock(u);a.GetType().GetField("NextAttack").SetValue(a,99999);a.GetType().GetField("NextMove").SetValue(a,99999);}
        match=Make("match").AddComponent<MatchController>();match.enabled=false;
        Set("Board",board);Set("Mapper",mapper);Set("Simulation",sim);Set("Phase",MatchPhase.Combat);
        sim.AreaEffect+=(a,e,cells)=>Emit("AreaEffect",a,e,cells);
        sim.Impacted+=(a,b,n)=>Emit("Impacted",a,b,n);sim.CriticalImpacted+=(a,b)=>Emit("CriticalImpacted",a,b);
        sim.AbilityUsed+=(a,e)=>Emit("AbilityUsed",a,e);sim.Attacked+=(a,b,p)=>Emit("Attacked",a,b,p);
        camera=Make("camera").AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.orthographicSize=7;
        camera.transform.position=new Vector3(1,2,-10);originalProjection=camera.projectionMatrix;
        feedback=Make("feedback").AddComponent<CombatCharacterAnimationFeedback>();feedback.Configure(match,camera);
    }
    [TearDown] public void Cleanup()
    {
        sim?.Stop();sim=null;if(root!=null)Object.DestroyImmediate(root);root=null;
        if(clone!=null){if(artwork!=null)artwork[clone.Id]=authored;Object.DestroyImmediate(clone);}clone=null;
    }
    CombatImpactPresentationSnapshot Capture(string effect,bool ability=true,bool periodic=false,bool applied=true,BattleUnit victim=null)
        =>(CombatImpactPresentationSnapshot)Core("CaptureImpactPresentation",source,victim??target,effect,ability,periodic,applied,!ability&&!periodic);
    void Publish(CombatImpactPresentationSnapshot snapshot)
        =>Core("WithImpactPresentation",snapshot,(Action)(()=>Emit("Impacted",source,snapshot.Target,1)));
    void Basic(){Core("QueueBasicAttack",Clock(source),target);Advance(.1f);}

    [TestCase("canonero-del-orvek","canonero-del-orvek-bomba-de-crater")]
    [TestCase("korran","korran-bastion-imperial")]
    [TestCase("golem-tectonico","golem-tectonico-guardia-de-piedra")]
    public void ConfirmedHeavyContactsGroupPulseAndKeepCracksInsideEachCell(string id,string effect)
    {
        Setup(id);int hp=target.CurrentHealth;float energy=source.Energy;
        var hit=Capture(effect);Publish(hit);Publish(hit);Publish(Capture(effect,victim:other));
        Assert.AreEqual(1,feedback.ActivePulseCount);Assert.AreEqual(2,feedback.ActiveCrackCount);
        Assert.AreEqual(hp,target.CurrentHealth);Assert.AreEqual(energy,source.Energy);
        var crack=root.GetComponentsInChildren<Transform>().Single(t=>t.name=="strong-impact-cracks"&&t.position==mapper.GetWorldPosition(hit.Cell));
        foreach(var line in crack.GetComponentsInChildren<LineRenderer>())for(int j=0;j<line.positionCount;j++) {
            Assert.LessOrEqual(Mathf.Abs(line.GetPosition(j).x),Mathf.Abs(mapper.CellSize.x)*.5f);
            Assert.LessOrEqual(Mathf.Abs(line.GetPosition(j).y),Mathf.Abs(mapper.CellSize.y)*.5f);
        }
        var anchor=crack.position;target.transform.position+=Vector3.one*20;Assert.AreEqual(anchor,crack.position);
    }
    [TestCase(false)][TestCase(true)]
    public void NativeRobtronUsesRealCriticalSignalAndPerfectStrikeTrick(bool perfect)
    {
        Setup("atong",perfect?new[]{1}:Array.Empty<int>());
        Basic();Assert.AreEqual(perfect?1:0,feedback.ActivePulseCount);
        if(!perfect){Assert.Zero(feedback.ActiveCrackCount);Basic();Assert.AreEqual(1,feedback.ActivePulseCount);}
        Assert.AreEqual(1,feedback.ActiveCrackCount);
        Assert.AreEqual(perfect?9985:9975,target.CurrentHealth,"Presentation cannot change critical damage.");
    }
    [Test] public void NativeCriticalMissDoesNotShakeOrCrack()
    {
        Setup("atong",1);
        int impacts=0,criticals=0;
        sim.Impacted+=(actor,victim,amount)=>{if(actor==source)impacts++;};
        sim.CriticalImpacted+=(actor,victim)=>{if(actor==source)criticals++;};
        Core("QueueBasicAttack",Clock(source),target);
        Assert.AreEqual(1,sim.PendingImpactCount,"The fixture must queue a real attack before the target escapes.");
        var pending=((IEnumerable)typeof(CombatSimulation).GetField("pending",Hidden).GetValue(sim)).Cast<object>().Single();
        Assert.True((bool)pending.GetType().GetField("Critical").GetValue(pending),"Trick 2 must make this queued attack critical.");
        // Board columns are 0..Width-1. Column Width is outside the board.
        var escape=board.GetCell(BoardManager.Width-1,0);Assert.NotNull(escape);
        Assert.True(board.TryRepositionUnit(target,escape),"The target must move to a valid, free cell.");
        target.transform.position=mapper.GetWorldPosition(escape);
        Assert.False((bool)Core("CanReach",Clock(source),target),"The real range predicate must reject the escaped target.");
        // Sample through release: a pulse lasts only 0.1 s and could vanish before a single 0.4 s check.
        for(int frame=0;frame<16;frame++)
        {
            Advance(.025f);
            Assert.Zero(feedback.ActivePulseCount,"A missed critical cannot create a pulse at any observed frame.");
            Assert.Zero(feedback.ActiveCrackCount,"A missed critical cannot create cracks at any observed frame.");
            Assert.AreEqual(10000,target.CurrentHealth);
        }
        Assert.Zero(impacts);Assert.Zero(criticals);Assert.Zero(sim.PendingImpactCount);
        Assert.AreEqual(10000,other.CurrentHealth);Assert.AreEqual(originalProjection,camera.projectionMatrix);
    }
    [Test] public void NativeOrvekBombMakesOnePulseForSeveralRecipientsAndNoPulseAtCharge()
    {
        Setup("canonero-del-orvek");Emit("AbilityUsed",source,"canonero-del-orvek-bomba-de-crater");
        Assert.Zero(feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);
        Core("BrankoLaunch",Clock(source));
        Assert.Zero(feedback.ActivePulseCount);Assert.AreEqual(10000,target.CurrentHealth);
        for(int i=0;i<80&&target.CurrentHealth==10000;i++)Advance(.025f);
        Assert.AreEqual(1,feedback.ActivePulseCount);Assert.AreEqual(2,feedback.ActiveCrackCount);
        Assert.AreEqual(9985,target.CurrentHealth);Assert.AreEqual(9985,other.CurrentHealth);
    }
    [TestCase("martio","martio-explosion")][TestCase("martio","martio-orbits")]
    [TestCase("korran","basic")][TestCase("canonero-del-orvek","canonero-del-orvek")]
    [TestCase("atong","atong")]
    public void SmallExplosionsAndOrdinaryBasicsStayQuiet(string id,string effect)
    {
        Setup(id);Publish(Capture(effect,false));Assert.Zero(feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);
    }
    [TestCase("atong",BoardSide.Blue)][TestCase("atong",BoardSide.Red)]
    [TestCase("canonero-del-orvek",BoardSide.Blue)][TestCase("canonero-del-orvek",BoardSide.Red)]
    [TestCase("titanica",BoardSide.Blue)][TestCase("titanica",BoardSide.Red)]
    public void AuthoredImpactsMoveTheProjectedBoardOnContactAndRestoreBothCameras(string id,BoardSide side)
    {
        SetupSide(id,side,true,id=="titanica"?new[]{1}:Array.Empty<int>());
        camera.aspect=540f/960;camera.orthographicSize=12.2f;
        var scenery=Make("scenery").AddComponent<Camera>();scenery.enabled=false;scenery.orthographic=true;
        scenery.aspect=camera.aspect;scenery.orthographicSize=camera.orthographicSize;
        scenery.transform.position=camera.transform.position;
        BoardVisualProjection.SetMap(camera,"aquarion",new Rect(-3.9f,-5.5f,7.8f,11),true);
        BoardVisualProjection.Connect(camera,scenery);
        var projection=camera.GetComponent<BoardVisualProjection>();projection.BindMatch(match);
        Assert.True(projection.IsProjected);
        var boardBefore=camera.projectionMatrix;var sceneryBefore=scenery.projectionMatrix;
        var cameraPose=camera.transform.position;var targetPose=target.transform.position;
        var centre=camera.WorldToViewportPoint(Vector3.zero);
        var hud=new GameObject("HUD",typeof(RectTransform),typeof(Canvas));
        hud.transform.SetParent(root.transform,false);hud.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        var label=new GameObject("HUD counter",typeof(RectTransform)).GetComponent<RectTransform>();
        label.SetParent(hud.transform,false);label.anchoredPosition=new Vector2(17,-23);
        var labelPosition=label.position;
        if(id=="atong")
        {
            Basic();Assert.Zero(feedback.ActivePulseCount,"Ordinary hit");
            projection.Refresh();Assert.AreEqual(boardBefore,camera.projectionMatrix);
            Basic();
        }
        else
        {
            if(id=="titanica")Core("ReleaseTinaCharge",Clock(source),Clock(target));
            else Core("BrankoLaunch",Clock(source));
            Assert.Zero(feedback.ActivePulseCount,"Windup or projectile release");
            for(int i=0;i<80&&target.CurrentHealth==10000;i++)
            {
                Advance(.025f);
                if(target.CurrentHealth==10000)Assert.Zero(feedback.ActivePulseCount,"Before impact");
            }
        }
        Assert.Less(target.CurrentHealth,10000);Assert.AreEqual(1,feedback.ActivePulseCount);
        if(id=="titanica")
        {
            // The shipped Tina ability deals 30% of each target's maximum health.
            Assert.AreEqual(7000,target.CurrentHealth);Assert.AreEqual(7000,other.CurrentHealth);
            Assert.Zero(feedback.ActiveCrackCount,"Tina adds camera movement only.");
        }
        projection.Refresh();
        float delta=Vector2.Distance(centre,camera.WorldToViewportPoint(Vector3.zero));
        Assert.That(delta,Is.InRange(.0005f,.01f),"Visible but small on the first rendered frame");
        Assert.AreNotEqual(sceneryBefore,scenery.projectionMatrix);
        Assert.AreEqual(cameraPose,camera.transform.position);Assert.AreEqual(targetPose,target.transform.position);
        Assert.AreEqual(labelPosition,label.position);
        Advance(.15f);projection.Refresh();
        Assert.Zero(feedback.ActivePulseCount);Assert.AreEqual(boardBefore,camera.projectionMatrix);
        Assert.AreEqual(sceneryBefore,scenery.projectionMatrix);Assert.AreEqual(labelPosition,label.position);
    }
    [Test] public void TwoSimultaneousBrankoLandingsShareDamageAndDoNotAmplifyMotion()
    {
        SetupSide("canonero-del-orvek",BoardSide.Red,true,0);
        Core("BrankoLaunch",Clock(source));Assert.Zero(feedback.ActivePulseCount);
        for(int i=0;i<80&&target.CurrentHealth==10000;i++)Advance(.025f);
        Assert.AreEqual(9985,target.CurrentHealth);Assert.AreEqual(9985,other.CurrentHealth);
        Assert.AreEqual(2,feedback.ActivePulseCount,"Two rockets landed, even though only the first dealt damage.");
        var both=camera.projectionMatrix;
        SetupSide("canonero-del-orvek",BoardSide.Red,true);
        Core("BrankoLaunch",Clock(source));
        for(int i=0;i<80&&target.CurrentHealth==10000;i++)Advance(.025f);
        Assert.AreEqual(1,feedback.ActivePulseCount);Assert.AreEqual(both,camera.projectionMatrix);
    }
    [Test] public void EditedBombFootprintAndNormalAreaAreOneLandingAndRespectOptOut()
    {
        Setup("canonero-del-orvek");const string effect="canonero-del-orvek-bomba-de-crater";
        Emit("AreaEffect",source,"edited-area:canonero-del-orvek-horno-abierto",new[]{target.CurrentCell});
        Emit("AreaEffect",source,effect,new[]{target.CurrentCell});
        Publish(Capture(effect));Publish(Capture(effect,victim:other));
        Assert.AreEqual(1,feedback.ActivePulseCount);
        feedback.Configure(match,camera);clone.Animations.Main.OverrideImpactDefaults=true;
        Emit("AreaEffect",source,"edited-area:"+effect,new[]{target.CurrentCell});
        Publish(Capture(effect));Assert.Zero(feedback.ActivePulseCount);
    }
    [Test] public void InterruptedTinaChargeNeverMovesTheView()
    {
        SetupSide("titanica",BoardSide.Red,true,1);
        Core("ReleaseTinaCharge",Clock(source),Clock(target));
        var stun=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"Stun");
        // Cover the entire observation window, otherwise the first normal hit
        // after the interruption would be counted as damage from the charge.
        Assert.IsTrue((bool)Core("EronyaApplyStatus",Clock(target),Clock(source),stun,"fixture-stun",1f,200,System.Type.Missing));
        for(int i=0;i<60;i++)
        {
            Advance(.025f);Assert.Zero(feedback.ActivePulseCount);Assert.AreEqual(originalProjection,camera.projectionMatrix);
        }
        Assert.AreEqual(10000,target.CurrentHealth);Assert.AreEqual(10000,other.CurrentHealth);
    }
    [Test] public void GuardBasicAndUnappliedTinaContactsStayQuiet()
    {
        Setup("titanica");const string effect="tina-frost-charge";
        Emit("AbilityUsed",source,"tina-periodic-guard");
        Publish(Capture("basic",false));Publish(Capture(effect,applied:false));
        Publish(Capture(effect,periodic:true));Publish(Capture("tina-frost-impact"));
        Emit("AreaEffect",source,effect,new[]{target.CurrentCell});
        Assert.Zero(feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);
        clone.Animations.Main.OverrideImpactDefaults=true;
        Publish(Capture(effect));Assert.Zero(feedback.ActivePulseCount);
    }

    [Test] public void PeriodicUnappliedHealingAndLoadingNeverCreateFeedback()
    {
        Setup("canonero-del-orvek");const string effect="canonero-del-orvek-bomba-de-crater";
        Publish(Capture(effect,periodic:true));Publish(Capture(effect,applied:false));Emit("Healed",target,10);
        feedback.Configure(match,camera);Assert.Zero(feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);
        Set("Phase",MatchPhase.Preparation);Publish(Capture(effect));Assert.Zero(feedback.ActivePulseCount);
    }
    [Test] public void SavedFalseOverridesDefaultsAndEachActionRetainsIndependentControls()
    {
        Setup("canonero-del-orvek");const string effect="canonero-del-orvek-bomba-de-crater";
        clone.Animations.Main.OverrideImpactDefaults=true;
        clone.Animations=JsonUtility.FromJson<CharacterAnimationSet>(JsonUtility.ToJson(clone.Animations));
        Publish(Capture(effect));Assert.Zero(feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);
        clone.Animations.Main.ShakeOnImpact=true;Publish(Capture(effect));Assert.AreEqual(1,feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);
        clone.Animations.Basic.ShakeOnImpact=true;clone.Animations.Tricks[1].CrackOnImpact=true;
        var saved=JsonUtility.FromJson<CharacterAnimationSet>(JsonUtility.ToJson(clone.Animations));
        Assert.True(saved.Main.OverrideImpactDefaults);Assert.True(saved.Basic.ShakeOnImpact);Assert.False(saved.Tricks[0].ShakeOnImpact);Assert.True(saved.Tricks[1].CrackOnImpact);
        var old=JsonUtility.FromJson<CharacterActionAnimation>("{\"ShakeOnImpact\":true}");Assert.True(old.ImpactShake(false));
        old=JsonUtility.FromJson<CharacterActionAnimation>("{}");Assert.True(old.ImpactShake(true));
    }
    [Test] public void RealTrickAndBasicProfilesCanEnableContactAndDisableAgain()
    {
        Setup("martio");string effect=clone.CreateRuntimeDefinition().Tricks[1].EffectId;
        clone.Animations.Tricks[1].OverrideImpactDefaults=true;clone.Animations.Tricks[1].ShakeOnImpact=true;
        Publish(Capture(effect));Assert.AreEqual(1,feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);
        feedback.Configure(match,camera);clone.Animations.Tricks[1].ShakeOnImpact=false;Publish(Capture(effect));Assert.Zero(feedback.ActivePulseCount);
        clone.Animations.Basic.ShakeOnImpact=true;Publish(Capture("basic",false));Assert.AreEqual(1,feedback.ActivePulseCount);
    }
    [UnityTest] public IEnumerator SmoothProjectionFreezesAtPauseAndCleansAtPhaseResetAndDisable()
    {
        Setup("canonero-del-orvek");Publish(Capture("canonero-del-orvek-bomba-de-crater"));Advance(.025f);
        Assert.AreNotEqual(originalProjection,camera.projectionMatrix);var projection=camera.projectionMatrix;
        camera.transform.position+=new Vector3(.3f,.2f,0);var moved=camera.transform.position;Set("Paused",true);
        yield return null;yield return null;Render();Assert.AreEqual(projection,camera.projectionMatrix);Assert.AreEqual(moved,camera.transform.position);
        Set("Paused",false);Advance(.025f);Assert.AreNotEqual(projection,camera.projectionMatrix);
        Set("Phase",MatchPhase.RoundResult);Render();Assert.Zero(feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);Assert.AreEqual(originalProjection,camera.projectionMatrix);
        yield return null;Assert.False(root.GetComponentsInChildren<Transform>().Any(t=>t.name=="strong-impact-cracks"));
        Set("Phase",MatchPhase.Combat);Publish(Capture("canonero-del-orvek-bomba-de-crater"));Advance(.025f);feedback.enabled=false;
        Assert.AreEqual(originalProjection,camera.projectionMatrix);Assert.Zero(feedback.ActiveCrackCount);
    }
    [UnityTest] public IEnumerator CracksExpireAndReconfigureDoesNotReplayReceipts()
    {
        Setup("korran");Publish(Capture("korran-bastion-imperial"));Advance(.5f);yield return null;
        Assert.Zero(feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);Assert.AreEqual(originalProjection,camera.projectionMatrix);
        feedback.Configure(match,camera);Render();Assert.Zero(feedback.ActivePulseCount);Assert.Zero(feedback.ActiveCrackCount);
    }
    [Test] public void InvalidSavedShakeValuesStayFiniteAndCannotMoveCameraTransform()
    {
        Setup("korran");clone.Animations.Main.ShakeAmplitude=99;clone.Animations.Main.ShakeDuration=float.NaN;clone.Animations.Main.ShakeFrequency=float.PositiveInfinity;
        Publish(Capture("korran-bastion-imperial"));Advance(.025f);
        for(int i=0;i<16;i++)Assert.False(float.IsNaN(camera.projectionMatrix[i])||float.IsInfinity(camera.projectionMatrix[i]));
        Assert.AreEqual(new Vector3(1,2,-10),camera.transform.position);
    }
}
