// Integración propuesta en Assets/tests/play-mode/pinny-release-visibility-play-tests.cs.
// La corrutina real avanza de forma determinista. Las aserciones observan Image y
// SpriteRenderer, sin medir píxeles de pantalla, FPS, audio ni daño visual.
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
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class PinnyReleaseVisibilityPlayTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    sealed class Attempt
    {
        public CombatAttackPresentationSnapshot Shot;
        public IEnumerator Flight;
    }
    readonly List<Attempt> shots = new List<Attempt>();
    GameObject root;
    MatchConfig config;
    CombatSimulation sim;
    MatchController match;
    BoardManager board;
    BoardWorldMapper mapper;
    BattleUnit pinny, target;
    RectTransform canvas;
    DocumentedBattleEffects effects;
    CombatStatusEffects contacts;
    CharacterDefinition character;
    object actor;
    GameObject Child(string id, params Type[] components)
    {
        var go = new GameObject(id, components);
        go.transform.SetParent(root.transform, false);
        return go;
    }
    BattleUnit Add(UnitDefinition definition, BoardSide side, int x, bool max)
    {
        var owned = new OwnedUnit(definition);
        if(max) owned.Tricks[1] = true;
        var unit = Child(definition.Id).AddComponent<WhelpUnit>();
        unit.Initialize(definition.Id, side, UnitStats.FromDefinition(definition,owned), false);
        typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(unit,true);
        Assert.IsTrue(board.TryOccupyCell(unit,x,5));
        unit.transform.position = new Vector3(x-2,0,0);
        return unit;
    }
    void Set(string key,object value) => typeof(MatchController).GetProperty(key).SetValue(match,value);
    void Begin(bool stress)
    {
        root = new GameObject("pinny-play-probe");
        board = root.AddComponent<BoardManager>();
        board.BuildBoard();
        mapper = root.AddComponent<BoardWorldMapper>();
        mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
        var d = DocumentedRoster.CreateBugui();
        // Same isolated speed/stack fixture as DecemberCombatAdjustmentsTests.
        if(stress) d.ProjectileSpeed=100;
        var dummy = new UnitDefinition{Id="pinny-target",MaxHealth=1000000,Damage=0,AttackInterval=100,MoveInterval=100};
        pinny = Add(d,BoardSide.Blue,2,stress);
        target = Add(dummy,BoardSide.Red,3,false);
        config = ScriptableObject.CreateInstance<MatchConfig>();
        config.Units = new[]{d,dummy};
        sim = new CombatSimulation(board,713);
        sim.ConfigureRuleEffects(config);
        sim.Begin(new[]{pinny,target});
        typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(pinny,false);
        actor = typeof(CombatSimulation).GetMethod("Clock",Hidden).Invoke(sim,new object[]{pinny});
        if(stress)
        {
            var trigger = typeof(CombatSimulation).GetMethod("RuleTrigger",Hidden);
            var args = trigger.GetParameters().Select(p=>p.DefaultValue).ToArray();
            args[0]=actor;
            args[1]=EffectTrigger.BasicHits;
            for(int i=0;i<2000;i++) trigger.Invoke(sim,args);
        }
        match = Child("match").AddComponent<MatchController>();
        match.enabled=false;
        Set("Board",board); Set("Mapper",mapper); Set("Simulation",sim); Set("Phase",MatchPhase.Combat);
        canvas = Child("canvas",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();
        canvas.sizeDelta=new Vector2(540,960);
        var camera=Child("camera").AddComponent<Camera>();
        camera.orthographic=true; camera.enabled=false; camera.transform.position=new Vector3(0,0,-10);
        character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/bugui/Character");
        Assert.NotNull(character);
        var owner=Child("presenters");
        contacts=owner.AddComponent<CombatStatusEffects>();
        contacts.Configure(match,canvas,camera);
        effects=owner.AddComponent<DocumentedBattleEffects>();
        effects.Configure(match,canvas,camera,new ProjectileVisualRegistry(new[]{character}));
        // No MatchController.Begin: only this listener advances the producer.
        var flight=typeof(DocumentedBattleEffects).GetMethod("Flight",Hidden);
        sim.Attacked+=(source,victim,projectile)=>{
            if(source!=pinny)return;
            Assert.IsTrue(projectile);
            var shot=sim.CurrentAttackPresentation;
            Assert.Greater(shot.PreparationSeconds,0);
            var routine=(IEnumerator)flight.Invoke(effects,new object[]{source,victim,shots.Count,
                CombatSimulation.GetImpactDelay(source,victim),-1f,shot,null});
            Assert.IsTrue(routine.MoveNext(),"First yield waits for the actual release.");
            contacts.TrackContactFlight(shot,true,null);
            shots.Add(new Attempt{Shot=shot,Flight=routine});
        };
        for(int i=0;i<300&&shots.Count==0;i++)sim.Step(.01f);
        Assert.AreEqual(1,shots.Count);
        Assert.Zero(Drawings());
    }
    int Drawings() => canvas.GetComponentsInChildren<Image>().Count(im=>
        im.name=="documented-projectile-bugui" && im.isActiveAndEnabled && im.sprite!=null &&
        im.color.a>0 && im.rectTransform.sizeDelta.sqrMagnitude>0);
    [TearDown] public void Cleanup()
    {
        sim?.Stop();
        foreach(var shot in shots)(shot.Flight as IDisposable)?.Dispose();
        shots.Clear();
        if(root!=null)Object.DestroyImmediate(root);
        if(config!=null)Object.DestroyImmediate(config);
    }
    [TestCase(.02f,2)]
    [TestCase(.25f,25)]
    public void EveryReleasedBasicGetsASeparateFirstDrawing(float step,int expected)
    {
        Begin(true);
        sim.Step(step);
        var ready=shots.Where(x=>x.Shot.EmittedAtSeconds+x.Shot.PreparationSeconds<=sim.PrecisionElapsed+.00001f).ToArray();
        Assert.AreEqual(expected,ready.Select(x=>x.Shot.EmissionId).Distinct().Count());
        int health=target.CurrentHealth;
        int yielded=ready.Count(x=>x.Flight.MoveNext());
        TestContext.WriteLine($"emitted={shots.Count} released={ready.Length} yielded={yielded} sprites={Drawings()}");
        Assert.AreEqual(expected,Drawings());
        Assert.AreEqual(expected,yielded);
        Assert.AreEqual(health,target.CurrentHealth);
        sim.Step(.25f);
        foreach(var item in ready)Assert.IsFalse(item.Flight.MoveNext(),"No second catch-up sample.");
    }
    [Test] public void PinnyStackDoesNotStartASecondBodyAnimationOrAnExtraPulse()
    {
        Begin(false);
        var view=pinny.gameObject.AddComponent<UnitPresentation>();
        view.Configure(pinny,mapper,character.Visuals,character.Animations);
        var field=typeof(UnitPresentation).GetField("authoredReaction",Hidden);
        var pulse=typeof(UnitPresentation).GetField("abilityRemaining",Hidden);
        var prev=pulse.GetValue(view);
        int before=canvas.childCount;
        view.UseAbility("visual-passive");
        typeof(DocumentedBattleEffects).GetMethod("AbilityUsed",Hidden).Invoke(effects,new object[]{pinny,"visual-passive"});
        Assert.IsNull(field.GetValue(view));
        Assert.AreEqual(prev,pulse.GetValue(view));
        Assert.AreEqual(before,canvas.childCount);
        Assert.False(UnitPresentation.IsPinnyStackFeedback("cael","visual-passive"));
        Assert.False(UnitPresentation.IsPinnyStackFeedback("bugui","visual-trick-0"));
        Assert.False(view.IsAttacking);
    }
    [Test] public void ACompressedTailPreservesTheContactDrawing()
    {
        Begin(true);
        var view=pinny.gameObject.AddComponent<UnitPresentation>();
        view.Configure(pinny,mapper,character.Visuals,character.Animations);
        view.Attack(target.transform.position,true,CombatSimulation.GetImpactDelay(pinny,target));
        typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden).Invoke(view,new object[]{.02f});
        Assert.AreSame(character.Visuals.Animation(view.Facing).Attack[4],view.Renderer.sprite);
        Assert.IsFalse(view.IsAttacking,"Preserving a drawing must not lengthen the tail.");
    }
    [TestCase(false)]
    [TestCase(true)]
    public void ResetInSameRenderFrameRespectsTheActualRelease(bool after)
    {
        Begin(false);
        var first=shots.Single();
        sim.Step(first.Shot.PreparationSeconds+(after ? .01f : -.01f));
        typeof(CombatSimulation).GetMethod("InterruptAttack",Hidden).Invoke(sim,new[]{actor});
        typeof(CombatStatusEffects).GetMethod("UpdateContactFlights",Hidden).Invoke(contacts,null);
        Assert.AreEqual(after,first.Flight.MoveNext());
        Assert.AreEqual(after?1:0,Drawings());
        Assert.AreEqual(after?1:0,contacts.PendingContactFlightCount);
    }
    [Test] public void TargetGenerationChangeBeforeDrawingCancelsTheOldFlight()
    {
        Begin(false);
        var first=shots.Single();
        sim.Step(first.Shot.PreparationSeconds+.01f);
        target.ResetForCombat();
        Assert.IsFalse(first.Flight.MoveNext());
        Assert.Zero(Drawings());
    }
}
