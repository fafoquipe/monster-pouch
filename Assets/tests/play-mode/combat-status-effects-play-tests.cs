using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class CombatStatusEffectsPlayTests
{
    LocalGameUI ui;CombatStatusEffects fx;
    [UnitySetUp] public IEnumerator Setup()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        Assert.IsTrue(ui.Match.StartMatch("anuik",new[]{"atong","flo"}));ui.Match.Ready();
        fx=ui.GetComponent<CombatStatusEffects>();Assert.IsNotNull(fx);
    }
    [UnityTearDown] public IEnumerator Cleanup(){ui.Match.Pause(false);ui.Match.Menu();yield return null;}
    void Invoke(string name,params object[] args)=>typeof(CombatStatusEffects).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(fx,args);
    [UnityTest] public IEnumerator CharacterControlEffectsStayVisibleTogetherAndResetCleanly()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];
        var view=unit.GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();
        yield return null;yield return null;
        // Sample the brief Popow lift using the presentation clock. Two native
        // frames may outlast the entire rise/fall, especially on the first load.
        view.enabled=false;
        var advance=typeof(MonsterPouch.Gameplay.Presentation.UnitPresentation)
            .GetMethod("AdvancePresentation",BindingFlags.Instance|BindingFlags.NonPublic);
        void StepView(float dt)=>advance.Invoke(view,new object[]{dt});
        StepView(0);
        var restingColor=view.Renderer.color;
        float restingHeight=view.VisualRoot.localPosition.y;
        var settings=MonsterPouch.Gameplay.Presentation.ImpactPresentationSettings.Current;
        float rise=settings!=null?settings.PopowRise:.10f;
        float fall=settings!=null?settings.PopowFall:.14f;
        float height=settings!=null?settings.PopowHeightInCells:.32f;
        var cell=unit.CurrentCell;var position=unit.transform.position;
        var type=typeof(MonsterPouch.Gameplay.Units.BattleUnit);
        // Apply a timed personal stun so the same combat snapshot supplies the HUD icon.
        var simulation=ui.Match.Simulation;
        var privateInstance=BindingFlags.Instance|BindingFlags.NonPublic;
        var actorClock=typeof(CombatSimulation).GetMethod("Clock",privateInstance).Invoke(simulation,new object[]{unit});
        Assert.IsNotNull(actorClock);
        typeof(CombatSimulation).GetMethod("Stun",privateInstance).Invoke(simulation,new object[]{actorClock,30,"electric"});
        Assert.IsTrue(unit.IsStunned,"The combat actor must have a live stun before sampling its three visual layers.");
        type.GetProperty("IsPopowStunned").SetValue(unit,true);
        type.GetProperty("IsElectrocuted").SetValue(unit,true);
        type.GetProperty("IsSlowed").SetValue(unit,true);
        type.GetProperty("SlowEffectId").SetValue(unit,"jazar-radiation");
        StepView(rise*.5f);StepView(0);
        Invoke("LateUpdate");
        yield return null;yield return null; // Let the real HUD reconcile while the sampled body pose is held.
        float expectedLift=Mathf.Abs(ui.Match.Mapper.CellSize.y)*
            MonsterPouch.Gameplay.Presentation.ImpactPresentationSettings.Lift(rise*.5f,rise,fall,height);
        Assert.Greater(expectedLift,0,"The configured Popow lift must be visible at the sampled age.");
        Assert.That(view.VisualRoot.localPosition.y,Is.EqualTo(restingHeight+expectedLift).Within(.025f),
            "Popow lift must coexist with electric tint and radiation bubbles.");
        Assert.Less(view.Renderer.color.r,.35f);
        Assert.AreSame(cell,unit.CurrentCell);Assert.AreEqual(position,unit.transform.position);
        var roots=ui.CanvasRoot.GetComponentsInChildren<RectTransform>();
        foreach(var name in new[]{"fx-stun","fx-popow-stun","fx-electric-stun"})
            Assert.IsFalse(roots.Any(r=>r.name==name),"Stun uses its HUD circle: "+name);
        Assert.IsTrue(roots.Any(r=>r.name=="status-"+RuleEffectSymbolCatalog.StatusId(RuleEffectId.Stun)),
            "The timed personal stun must keep its shared status badge while the electric body effect is playing.");
        Assert.IsTrue(roots.Any(r=>r.name=="fx-toxic"));
        var toxic=roots.Single(r=>r.name=="fx-toxic").GetComponentsInChildren<UnityEngine.UI.Image>().Where(i=>i.enabled).ToArray();
        Assert.AreEqual(6,toxic.Length);
        Assert.IsTrue(toxic.All(i=>i.sprite.name=="status-radiation-bubble"||i.sprite.name=="status-radiation-pop"));
        Assert.IsTrue(toxic.Any(i=>i.color.a>.1f),"The coexisting bubbles must actually be visible.");
        float liftedHeight=view.VisualRoot.localPosition.y;
        StepView(0);Assert.AreEqual(liftedHeight,view.VisualRoot.localPosition.y,"A zero presentation delta must freeze the lift.");
        StepView(rise+fall);StepView(0);Invoke("LateUpdate");
        Assert.That(view.VisualRoot.localPosition.y,Is.EqualTo(restingHeight).Within(.025f),"The lift is one rise/fall, not a loop for the whole stun.");
        Assert.Less(view.Renderer.color.r,.35f);
        Assert.AreEqual(1,Active("toxic",unit).Length,"Ending the Popow lift must preserve the independent radiation state.");
        unit.ResetForCombat();StepView(0);Invoke("LateUpdate");yield return null;yield return null;
        Assert.IsFalse(unit.IsPopowStunned||unit.IsElectrocuted);Assert.IsNull(unit.SlowEffectId);
        Assert.AreEqual(restingColor,view.Renderer.color,"Reset must restore the current artwork's resting tint.");
        // Reset removes the transient lift and retains the current artwork's idle anchor.
        Assert.That(view.VisualRoot.localPosition.y,Is.EqualTo(restingHeight).Within(.025f));
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="fx-toxic"));
    }
    [UnityTest] public IEnumerator HealSequenceUsesOneActualHealthPulsePausesAndReusesItsObjects()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];
        Invoke("Healed",unit,0);Assert.Zero(Active("heal",unit).Length);
        Invoke("Healed",unit,10);yield return null;
        var image=EffectRoot("heal",unit).GetComponentsInChildren<UnityEngine.UI.Image>().Single(i=>i.enabled);
        Assert.IsTrue(image.sprite.name.StartsWith("heal_"));Assert.AreEqual(Vector2.one*.5f,image.rectTransform.pivot);
        int count=fx.CreatedEffectCount;var sprite=image.sprite;
        ui.Match.Pause(true);yield return new WaitForSecondsRealtime(.15f);
        Assert.AreSame(sprite,image.sprite);ui.Match.Pause(false);
        yield return new WaitForSeconds(.9f);Assert.Zero(Active("heal",unit).Length);
        Invoke("Healed",unit,10);Assert.AreEqual(count,fx.CreatedEffectCount);
        ui.Match.Menu();yield return null;Assert.AreEqual(0,fx.ActiveEffectCount);
    }
    [UnityTest] public IEnumerator StatusMarkersFollowStateAndCriticalHasDedicatedBurst()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];
        typeof(MonsterPouch.Gameplay.Units.BattleUnit).GetProperty("IsSlowed").SetValue(unit,true);
        yield return null;
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="fx-slow"));
        Invoke("Critical",unit,unit);Invoke("ResetAttack",unit);yield return null;
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="fx-critical"));
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="fx-reset"));
        unit.ResetForCombat();yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="fx-slow"));
        fx.enabled=false;Assert.AreEqual(0,fx.ActiveEffectCount);
        Invoke("Healed",unit,10);Assert.AreEqual(0,fx.ActiveEffectCount);
    }

    const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
    object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Private).GetValue(ui.Match.Simulation))
        .Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
    object Core(string method,params object[] values)
    {
        var info=typeof(CombatSimulation).GetMethod(method,Private);Assert.NotNull(info,method);
        var parameters=info.GetParameters();var args=new object[parameters.Length];
        for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:parameters[i].DefaultValue;
        return info.Invoke(ui.Match.Simulation,args);
    }
    object Kind(string id)=>System.Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),id);
    void Periodic(BattleUnit unit,string id)=>Core("EronyaPeriodic",Clock(unit),Clock(unit),Kind(id),"vfx-fixture-"+id,1,30,10);
    object[] Active(string kind,BattleUnit actor)=>((IEnumerable)typeof(CombatStatusEffects).GetField("active",Private).GetValue(fx))
        .Cast<object>().Where(e=>(string)e.GetType().GetField("Kind").GetValue(e)==kind &&
            (BattleUnit)e.GetType().GetField("Actor").GetValue(e)==actor).ToArray();
    RectTransform EffectRoot(string kind,BattleUnit actor)
    {var effect=Active(kind,actor).Single();return (RectTransform)effect.GetType().GetField("Root").GetValue(effect);}

    void AssertWorldOrbit(BattleUnit unit)
    {
        var view=unit.GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();
        Assert.AreEqual(1,Active("haste",unit).Length);
        var root=view.FigureDepth;
        var far=root.Find("furia-lejana").GetComponent<SpriteRenderer>();
        var near=root.Find("furia-cercana").GetComponent<SpriteRenderer>();
        Assert.IsTrue(far.enabled&&near.enabled);
        Assert.IsTrue(far.sprite.name.StartsWith("rage-far_"));Assert.IsTrue(near.sprite.name.StartsWith("rage-near_"));
        Assert.AreEqual(far.sprite.name.Substring(9),near.sprite.name.Substring(10));
        Assert.Less(far.sortingOrder,view.Renderer.sortingOrder);Assert.Greater(near.sortingOrder,view.Renderer.sortingOrder);
        var shadow=view.ContactShadowRenderer.bounds;
        Assert.That(Vector2.Distance(shadow.center,near.transform.position),Is.LessThan(.005f));
        Assert.That(Vector2.Distance(shadow.center,far.transform.position),Is.LessThan(.005f));
        Assert.That(near.sprite.rect.width/near.sprite.pixelsPerUnit*near.transform.lossyScale.x,
            Is.EqualTo(shadow.extents.x*1.38f*352/128).Within(.01f));
    }

    void FreezeFighters()
    {
        foreach(var actor in ui.Match.Actors.Values)
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,true);
        ui.Match.Pause(true);
    }

    void VerifyMetal(BattleUnit unit,string key,System.Action afterArrival=null)
    {
        var view=unit.GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();
        Invoke("LateUpdate");Assert.AreEqual(1,Active(key,unit).Length);
        var pop=view.FigureDepth.Find(key+"-aplicacion").GetComponent<SpriteRenderer>();
        var sparks=view.FigureDepth.Find(key).GetComponent<SpriteRenderer>();
        Assert.IsTrue(pop.enabled&&sparks.enabled);
        ui.Match.Simulation.Step(.30f);Invoke("LateUpdate");var held=pop.sprite;
        Assert.IsTrue(held.name.StartsWith(key+"-aplicacion_"));
        Invoke("LateUpdate");Assert.AreSame(held,pop.sprite);
        ui.Match.Simulation.Step(.53f);Invoke("LateUpdate");Assert.IsTrue(pop.enabled);Assert.AreNotSame(held,pop.sprite);
        ui.Match.Simulation.Step(.50f);Invoke("LateUpdate");Assert.IsFalse(pop.enabled);
        afterArrival?.Invoke();
        ui.Match.Simulation.Step(.48f);Invoke("LateUpdate");
        Assert.IsFalse(pop.enabled,"The arrival must not repeat during the active status.");
        Assert.IsTrue(sparks.enabled);Assert.IsTrue(sparks.sprite.name.StartsWith(key+"_"));
        var block=new MaterialPropertyBlock();view.Renderer.GetPropertyBlock(block);
        string tint=key=="mirror"?"_SharedMirror":"_SharedGuard";
        Assert.Greater(block.GetFloat(tint),.5f);
        ui.Match.Simulation.Step(5f);Invoke("LateUpdate");
        Assert.Zero(Active(key,unit).Length);
        Assert.IsFalse(sparks.enabled);view.Renderer.GetPropertyBlock(block);Assert.Zero(block.GetFloat(tint));
    }

    [UnityTest] public IEnumerator ImmovableShieldRetractsWhileItsStateKeepsTheGoldAndGlints()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];FreezeFighters();
        ui.Match.Simulation.Step(2f);Invoke("LateUpdate");
        Core("ApplyRulePayload",Clock(unit),Clock(unit),new EffectPayload{Effect=RuleEffectId.Immovable,DurationSeconds=3},unit.UnitId+"-gold-fixture");
        VerifyMetal(unit,"immovable");yield return null;
    }

    [UnityTest] public IEnumerator MaraMirrorRetractsOnceOnTheProtectedAllyAndStaysGoneAfterAHit()
    {
        ui.Match.Menu();Assert.IsTrue(ui.Match.StartMatch("anuik",new[]{"protectora-del-mausoleo"}));
        ui.Match.Player.AddCombatCoins(100);
        var origin=ui.Match.Actors[ui.Match.Player.Monster].CurrentCell;
        var cell=ui.Match.Board.GetAllCells().Where(c=>c.OccupiedBy==null&&ui.Match.Config.IsDeploymentLegal(ui.Match.Player.Side,c.Coordinates))
            .OrderBy(c=>Mathf.Abs(c.X-origin.X)+Mathf.Abs(c.Y-origin.Y)).First();
        var slot=Enumerable.Range(0,ui.Match.Player.Offers.Count).First(i=>ui.Match.Player.Offers[i]?.UnitId=="protectora-del-mausoleo");
        Assert.IsTrue(ui.Match.BuyAndPlace(slot,ui.Match.Player.Offers[slot].Token,cell));ui.Match.Ready();yield return null;
        var unit=ui.Match.Actors[ui.Match.Player.Monster];
        var mara=ui.Match.Actors.Values.First(a=>a.Side==unit.Side&&a.BaseStats.DefinitionId=="protectora-del-mausoleo");
        var enemy=ui.Match.Actors.Values.First(a=>a.Side!=unit.Side);
        FreezeFighters();
        var planType=typeof(CombatSimulation).GetNestedType("EronyaCastPlan",BindingFlags.NonPublic);
        var plan=System.Activator.CreateInstance(planType);
        planType.GetField("EffectId").SetValue(plan,"protectora-del-mausoleo-sello-ancestral");
        planType.GetField("Target").SetValue(plan,mara);
        Core("EronyaGeotharResolveCast",Clock(mara),plan);
        VerifyMetal(unit,"mirror",()=>{
            var basic=System.Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Basic");
            Core("EronyaDealDamage",Clock(enemy),Clock(unit),2f,"mirror-fixture-basic",basic);Core("EronyaFlushPackets");
            Invoke("LateUpdate");Assert.Zero(Active("mirror",enemy).Length);Assert.Zero(Active("notice:mirror",enemy).Length);
        });
        yield return null;
    }

    [UnityTest] public IEnumerator RealSnapshotsAnimateTogetherFreezeCleanseAndRetireDuringPause()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];
        foreach(var id in new[]{"Burn","Poison","Regeneration"})Periodic(unit,id);
        Core("EronyaApplyStatus",Clock(unit),Clock(unit),Kind("AttackSpeed"),"vfx-haste",.2f,30);
        ui.Match.Pause(true);Invoke("LateUpdate");
        foreach(var kind in new[]{"burn","poison","haste"})Assert.AreEqual(1,Active(kind,unit).Length,kind);
        Assert.Zero(Active("regeneration",unit).Length,"Regeneration draws only on actual settled healing pulses.");
        var particles=EffectRoot("poison",unit).GetComponentsInChildren<UnityEngine.UI.Image>().Where(i=>i.enabled).ToArray();
        var positions=particles.Select(i=>i.rectTransform.anchoredPosition).ToArray();
        Assert.AreEqual(1,particles.Length);Assert.IsTrue(particles[0].sprite.name.StartsWith("poison_"));
        var floors=Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None)
            .Where(r=>new[]{"floor-burn","floor-poison","floor-regeneration","floor-haste"}.Contains(r.name));
        Assert.IsTrue(floors.All(r=>!r.enabled),"No generic blue state floor ring.");
        yield return new WaitForSecondsRealtime(.12f);Invoke("LateUpdate");
        CollectionAssert.AreEqual(positions,particles.Select(i=>i.rectTransform.anchoredPosition).ToArray());
        Core("EronyaCleanse",Clock(unit),true);Invoke("LateUpdate");
        Assert.Zero(Active("burn",unit).Length);Assert.Zero(Active("poison",unit).Length);
        Assert.IsTrue(ui.Match.Simulation.CaptureStatusFrame(unit).Statuses.Any(s=>s.Id=="regeneration"),"Cleansing damage must not remove regeneration.");
        unit.ResetForCombat();Invoke("LateUpdate");
        Assert.Zero(Active("regeneration",unit).Length);Assert.Zero(Active("haste",unit).Length);
    }

    [UnityTest] public IEnumerator CloneHasItsOwnVisualAndDeathAndRoundEndClearWithoutLeakingToItsOwner()
    {
        var owner=ui.Match.Actors[ui.Match.Player.Monster];
        Assert.IsTrue((bool)Core("CreateAnikuClone",Clock(owner)));
        var clone=ui.Match.Actors.Values.Single(u=>u.UnitId.StartsWith(owner.UnitId+"/clone-"));
        Periodic(clone,"Poison");Periodic(owner,"Regeneration");
        ui.Match.Pause(true);Invoke("LateUpdate");
        Assert.AreEqual(1,Active("poison",clone).Length);Assert.Zero(Active("poison",owner).Length);
        Assert.IsTrue(ui.Match.Simulation.CaptureStatusFrame(owner).Statuses.Any(s=>s.Id=="regeneration"));
        clone.ApplyDamage(10000);Invoke("LateUpdate");
        Assert.Zero(Active("poison",clone).Length);Assert.IsTrue(ui.Match.Simulation.CaptureStatusFrame(owner).Statuses.Any(s=>s.Id=="regeneration"));
        ui.Match.Menu();Invoke("LateUpdate");Assert.Zero(fx.ActiveEffectCount);
        yield return null;
    }

    [UnityTest] public IEnumerator DelayedObservationUsesCoreAgeRefreshReusesTheViewAndExpiryRemovesIt()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];
        foreach(var actor in ui.Match.Actors.Values)
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor,true);
        Core("EronyaPeriodic",Clock(unit),Clock(unit),Kind("Poison"),"vfx-short-poison",1,4,1);
        ui.Match.Simulation.Step(.2f);ui.Match.Pause(true);Invoke("LateUpdate");
        var effect=Active("poison",unit).Single();var root=EffectRoot("poison",unit);
        Assert.AreEqual(.2f,(float)effect.GetType().GetField("Age").GetValue(effect),.001f);
        Core("EronyaPeriodic",Clock(unit),Clock(unit),Kind("Poison"),"vfx-short-poison",1,4,1);
        Invoke("LateUpdate");Assert.AreSame(root,EffectRoot("poison",unit));
        Assert.AreEqual(1,Active("poison",unit).Length);
        ui.Match.Pause(false);ui.Match.Simulation.Step(.5f);Invoke("LateUpdate");
        Assert.Zero(Active("poison",unit).Length);
        yield return null;
    }

    [Test] public void RadiationCyclesHaveNewOriginsPerBodyAndPopNoHigherThanFivePercentAboveTheHead()
    {
        var first=StatusBodyParticles.Sample("toxic","first",1,0,.2f);
        var other=StatusBodyParticles.Sample("toxic","second",1,0,.2f);
        Assert.AreNotEqual(first.Position,other.Position);
        Assert.AreEqual(first.Position,StatusBodyParticles.Sample("toxic","first",1,0,.2f).Position);
        bool popped=false;float minEnd=1,maxEnd=-1;
        for(int i=0;i<6;i++)for(int step=0;step<900;step++)
        {
            var p=StatusBodyParticles.Sample("toxic","first",1,i,step*.01f);
            Assert.LessOrEqual(p.Position.y+p.Size*.5f,.5501f);
            if(p.Sprite=="radiation-pop"){popped=true;minEnd=Mathf.Min(minEnd,p.Position.y);maxEnd=Mathf.Max(maxEnd,p.Position.y);}
        }
        Assert.IsTrue(popped);Assert.Greater(maxEnd-minEnd,.1f);
        Assert.AreNotEqual(first.Position,StatusBodyParticles.Sample("toxic","first",1,0,2.2f).Position);
        Assert.AreNotEqual(first.Position,StatusBodyParticles.Sample("toxic","first",2,0,.2f).Position);
        var random=Random.state;StatusBodyParticles.Sample("toxic","first",1,0,3);Assert.AreEqual(random,Random.state);
    }

    [TestCase("poison","drop",false)][TestCase("regeneration","plus",true)]
    [TestCase("burn","flame",true)][TestCase("haste","wisp",true)]
    public void SpecificStatusParticlesHaveTheRequestedDirectionAndShape(string kind,string shape,bool rises)
    {
        var early=StatusBodyParticles.Sample(kind,"body",1,0,.2f);
        var late=StatusBodyParticles.Sample(kind,"body",1,0,.5f);
        Assert.AreEqual(shape,early.Sprite);
        Assert.AreEqual(rises,late.Position.y>early.Position.y);
        if(kind=="haste"){Assert.Greater(early.Color.b,early.Color.g);Assert.Less(early.Color.a,.4f);}
    }

    [UnityTest] public IEnumerator OnlyChocolatePulseEventsLaunchTsumiFireworksAndTheirClockPauses()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];
        var documented=ui.GetComponent<DocumentedBattleEffects>();Assert.NotNull(documented);
        var area=typeof(DocumentedBattleEffects).GetMethod("AreaEffect",Private);
        area.Invoke(documented,new object[]{unit,"vfx-unrelated",new[]{unit.CurrentCell}});
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="tsu-gum-fireworks"));
        area.Invoke(documented,new object[]{unit,"tsu-chocolate",new[]{unit.CurrentCell}});
        var root=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="tsu-gum-fireworks");
        Assert.AreEqual(24,root.GetComponentsInChildren<UnityEngine.UI.Image>().Count(i=>i.name=="firework-spark"));
        ui.Match.Pause(true);
        var images=root.GetComponentsInChildren<UnityEngine.UI.Image>();
        var positions=images.Select(i=>i.rectTransform.anchoredPosition).ToArray();
        yield return new WaitForSecondsRealtime(.12f);
        CollectionAssert.AreEqual(positions,images.Select(i=>i.rectTransform.anchoredPosition).ToArray());
        Assert.Zero(Active("burn",unit).Length,"Chocolate does not pretend to apply a generic burn state.");
        ui.Match.Menu();yield return null;yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="tsu-gum-fireworks"));
    }
    [UnityTest] public IEnumerator SharedDisarmDamageAndCadenceFollowCoreWithoutInventingMovement()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];
        Core("EronyaSetAttackBlocked",Clock(unit),"blotun-disarm",30);
        Core("EronyaApplyStatus",Clock(unit),Clock(unit),Kind("AttackSpeed"),"attack-only",.3f,30);
        Core("EronyaApplyStatus",Clock(unit),Clock(unit),Kind("Damage"),"kazuru-boost",6f,30);
        ui.Match.Pause(true);Invoke("LateUpdate");
        foreach(var pair in new[]{("disarm","disarm_"),("attack-up","damage_")})
        {
            Assert.AreEqual(1,Active(pair.Item1,unit).Length);
            var image=EffectRoot(pair.Item1,unit).GetComponentsInChildren<UnityEngine.UI.Image>().Single(i=>i.enabled);
            Assert.IsTrue(image.sprite.name.StartsWith(pair.Item2));
        }
        AssertWorldOrbit(unit);
        Assert.Zero(Active("move-haste",unit).Length,"An attack-only buff does not animate faster footsteps.");
        int health=unit.CurrentHealth;Invoke("LateUpdate");Assert.AreEqual(health,unit.CurrentHealth);
        typeof(BattleUnit).GetProperty("IsUnderground").SetValue(unit,true);Invoke("LateUpdate");
        foreach(var kind in new[]{"disarm","haste","attack-up"})Assert.IsFalse(EffectRoot(kind,unit).gameObject.activeSelf);
        unit.ResetForCombat();Invoke("LateUpdate");Assert.Zero(Active("disarm",unit).Length);Assert.Zero(Active("attack-up",unit).Length);
        yield return null;
    }

    [UnityTest] public IEnumerator RecycledSequenceRestoresParticleGeometry()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];Invoke("Healed",unit,10);
        yield return new WaitForSeconds(.9f);Invoke("ResetAttack",unit);
        var image=EffectRoot("reset",unit).GetComponentsInChildren<UnityEngine.UI.Image>().First(i=>i.enabled);
        Assert.AreEqual(Vector2.one*.5f,image.rectTransform.pivot);Assert.IsFalse(image.preserveAspect);
        Assert.Greater(image.rectTransform.sizeDelta.x,0);Assert.AreEqual(Vector3.one,image.rectTransform.localScale);
    }
    [UnityTest] public IEnumerator MoonkenFlashUsesTheDisplayedFifthFrameAndEmitsOncePerGeneration()
    {
        ui.Match.Menu();Assert.IsTrue(ui.Match.StartMatch("kazuru",new[]{"blotan"}));
        ui.Match.Player.AddCombatCoins(100);
        int slot=Enumerable.Range(0,ui.Match.Player.Offers.Count).First(i=>ui.Match.Player.Offers[i]?.UnitId=="blotan");
        var offer=ui.Match.Player.Offers[slot];Assert.IsTrue(ui.Match.BuyAndPlace(slot,offer.Token,ui.Match.Board.GetCell(1,8)));
        ui.Match.Ready();yield return null;
        var unit=ui.Match.Actors.Values.First(u=>u.BaseStats.DefinitionId=="blotan");
        var view=unit.GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();view.enabled=false;
        int generations=0;string emitted=null;
        ui.Match.AbilityUsed+=(actor,id)=>{if(actor==unit&&(id=="blotan-income"||id=="blotun-moonken-generation")){generations++;emitted=id;}};
        // Keep units alive and stationary while the real passive reaches its configured income tick.
        foreach(var actor in ui.Match.Actors.Values)
        {var clock=Clock(actor);clock.GetType().GetField("NextMove").SetValue(clock,99999);clock.GetType().GetField("NextAttack").SetValue(clock,99999);}
        for(int i=0;i<350&&generations==0;i++)ui.Match.Simulation.Step(.1f);
        Assert.AreEqual(1,generations,"The actual simulation must produce and relay an income event.");
        var advance=typeof(MonsterPouch.Gameplay.Presentation.UnitPresentation).GetMethod("AdvancePresentation",Private);
        Assert.IsFalse(view.IsUsingAbility,"Income must use Passive, not a Super.");
        float duration=(float)typeof(MonsterPouch.Gameplay.Presentation.UnitPresentation).GetField("reactionDuration",Private).GetValue(view);
        advance.Invoke(view,new object[]{duration*.50f});
        Assert.IsTrue(view.TryGetMoonkenCoinAnchor(out int frame,out var point));Assert.AreEqual(4,frame);
        Invoke("LateUpdate");Assert.AreEqual(1,Active("moonken-flash",unit).Length);
        var effect=Active("moonken-flash",unit).Single();
        Assert.That(Vector3.Distance(point,(Vector3)effect.GetType().GetField("Anchor").GetValue(effect)),Is.LessThan(.001f));
        effect.GetType().GetField("Age").SetValue(effect,.1f);
        Invoke("SharedAbilityUsed",unit,emitted);Invoke("UpdateMoonkenFlashes");
        Assert.AreEqual(.1f,(float)effect.GetType().GetField("Age").GetValue(effect));
        var image=EffectRoot("moonken-flash",unit).GetComponentsInChildren<UnityEngine.UI.Image>().Single(i=>i.enabled);
        Assert.IsTrue(image.sprite.name.StartsWith("moonkenFlash_"));Assert.AreEqual(Vector2.one*.5f,image.rectTransform.pivot);
        yield return null;
    }

    [UnityTest] public IEnumerator KazuruDamageGlowFollowsTheActualSupportReleaseAndEachRecipient()
    {
        ui.Match.Menu();Assert.IsTrue(ui.Match.StartMatch("kazuru",new[]{"blotan"}));ui.Match.Player.AddCombatCoins(100);
        const string effect="kazuru-rising-rings";
        var preparation=ui.Match.Actors[ui.Match.Player.Monster];var origin=preparation.CurrentCell;
        var area=preparation.BaseStats.AreaFor(effect);
        bool Reaches(MonsterPouch.Gameplay.Board.BoardCell cell)=>area?.IsEdited==true?
            AbilityAreaResolver.Contains(area,cell.X-origin.X,cell.Y-origin.Y):
            Mathf.Max(Mathf.Abs(cell.X-origin.X),Mathf.Abs(cell.Y-origin.Y))<=Mathf.RoundToInt(preparation.BaseStats.AbilityValue(effect,"width",3))/2;
        var destination=ui.Match.Board.GetAllCells().Where(c=>c.OccupiedBy==null&&ui.Match.Config.IsDeploymentLegal(ui.Match.Player.Side,c.Coordinates)&&Reaches(c))
            .OrderBy(c=>Mathf.Abs(c.X-origin.X)+Mathf.Abs(c.Y-origin.Y)).FirstOrDefault();
        Assert.NotNull(destination,"No legal ally cell in the effective Kazuru area at "+origin.Coordinates+"; area="+JsonUtility.ToJson(area));
        int slot=Enumerable.Range(0,ui.Match.Player.Offers.Count).First(i=>ui.Match.Player.Offers[i]?.UnitId=="blotan");
        var offer=ui.Match.Player.Offers[slot];Assert.IsTrue(ui.Match.BuyAndPlace(slot,offer.Token,destination));
        ui.Match.Ready();yield return null;
        var source=ui.Match.Actors[ui.Match.Player.Monster];var ally=ui.Match.Actors.Values.Single(u=>u.BaseStats.DefinitionId=="blotan"&&u.Side==source.Side);
        foreach(var actor in ui.Match.Actors.Values)
        {var clock=Clock(actor);clock.GetType().GetField("NextMove").SetValue(clock,99999);clock.GetType().GetField("NextAttack").SetValue(clock,99999);}
        var simulation=ui.Match.Simulation;simulation.Step(ui.Match.Config.OpeningAbilityWindowSeconds+.1f);
        int areaEvents=0;string areaKind=null;MonsterPouch.Gameplay.Board.BoardCell[] reached=null;
        ui.Match.AreaEffect+=(actor,id,cells)=>{if(actor==source&&(id==effect||id=="edited-area:"+effect)){areaEvents++;areaKind=id;reached=cells.ToArray();}};
        var statuses=new System.Collections.Generic.List<MonsterPouch.Gameplay.Status.ActiveStatus>();
        bool Boosted(BattleUnit actor){simulation.CollectStatuses(actor,statuses);return statuses.Any(s=>s.Id=="attack-up");}
        string Diagnostic()=>"source="+source.BaseStats.DefinitionId+"@"+source.CurrentCell.Coordinates+" ally="+ally.BaseStats.DefinitionId+"@"+ally.CurrentCell.Coordinates+
            " area="+JsonUtility.ToJson(area)+" event="+areaKind+" cells="+(reached==null?"none":string.Join(";",reached.Select(c=>c.Coordinates.ToString())))+" elapsed="+simulation.Elapsed;
        Assert.IsFalse(Boosted(source),"Caster must start without another damage grant. "+Diagnostic());
        Assert.IsFalse(Boosted(ally),"Beneficiary must start without another damage grant. "+Diagnostic());
        source.AddEnergy(source.BaseStats.EnergyMax);
        for(int i=0;i<100&&areaEvents==0;i++)simulation.Step(CombatSimulation.TickDuration);
        Assert.AreEqual(1,areaEvents,"Wait for the actual support release. "+Diagnostic());
        Assert.Contains(ally.CurrentCell,reached,"Actual area must reach the deployed beneficiary. "+Diagnostic());
        Assert.IsTrue(Boosted(source),"The real release must grant damage to its caster. "+Diagnostic());
        Assert.IsTrue(Boosted(ally),"The reached ally must receive the settled damage grant. "+Diagnostic());
        Debug.Log("Kazuru VFX settled: "+Diagnostic());
        Invoke("LateUpdate");
        foreach(var actor in new[]{source,ally})
        {
            Assert.AreEqual(1,Active("attack-up",actor).Length);
            var image=EffectRoot("attack-up",actor).GetComponentsInChildren<UnityEngine.UI.Image>().Single(i=>i.enabled);
            StringAssert.StartsWith("damage_",image.sprite.name);
        }
        foreach(var enemy in ui.Match.Actors.Values.Where(u=>u.Side!=source.Side))Assert.Zero(Active("attack-up",enemy).Length);
        if(areaKind=="kazuru-rising-rings")Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="kazuru-rising-rings"));
        yield return null;
    }

    [UnityTest] public IEnumerator SettledRegenerationNotifiesOnlyActualHealingAndDoesNotDuplicateHeal()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];unit.ApplyDamage(20);
        var notices=new System.Collections.Generic.List<string>();
        ui.Match.Simulation.VisualEffectResolved+=(target,id)=>{if(target==unit)notices.Add(id);};
        Core("EronyaHealPersistent",Clock(unit),Clock(unit),10,"receipt-regen");Core("EronyaSettlePackets");
        Assert.AreEqual(1,notices.Count(id=>id=="regen"));Assert.AreEqual(1,Active("notice:regen",unit).Length);
        Assert.Zero(Active("heal",unit).Length,"The Healed relay must not draw a second pulse over the settled notice.");
        Core("EronyaHeal",Clock(unit),Clock(unit),100,"receipt-heal");Core("EronyaSettlePackets");
        int emitted=notices.Count;Assert.AreEqual(unit.BaseStats.MaxHealth,unit.CurrentHealth);
        Core("EronyaHealPersistent",Clock(unit),Clock(unit),10,"receipt-full");Core("EronyaSettlePackets");
        Assert.AreEqual(emitted,notices.Count,"Full health produces no regeneration pulse.");
        yield return null;
    }

    [Test] public void SharedTintMakesOrangeVioletPreservesShadowsAndGivesGoldPriority()
    {
        var source=new Color(1,.48f,.06f,.7f);
        var violet=MonsterPouch.Gameplay.Presentation.UnitPresentation.SharedStatusColor(source,true,false);
        Assert.Greater(violet.b,violet.r);Assert.Greater(violet.b,violet.g);Assert.AreEqual(source.a,violet.a);
        var dark=MonsterPouch.Gameplay.Presentation.UnitPresentation.SharedStatusColor(new Color(source.r*.4f,source.g*.4f,source.b*.4f,source.a),true,false);
        Assert.That(dark.r,Is.EqualTo(violet.r*.4f).Within(.0001f));Assert.That(dark.b,Is.EqualTo(violet.b*.4f).Within(.0001f));
        var gold=MonsterPouch.Gameplay.Presentation.UnitPresentation.SharedStatusColor(source,true,true);
        Assert.Greater(gold.r,gold.b);Assert.Greater(gold.g,gold.b);
        Assert.AreEqual(gold,MonsterPouch.Gameplay.Presentation.UnitPresentation.SharedStatusColor(source,false,true));
        Assert.AreEqual(source,MonsterPouch.Gameplay.Presentation.UnitPresentation.SharedStatusColor(source,false,false));
    }
    [UnityTest] public IEnumerator AttackMovementAndBothUseSeparateChannelsWithMovementOnlyTint()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];var clock=Clock(unit);
        var view=unit.GetComponent<MonsterPouch.Gameplay.Presentation.UnitPresentation>();ui.Match.Pause(true);
        foreach(int mode in new[]{1,2,3})
        {
            bool attack=(mode&1)!=0,movement=(mode&2)!=0;
            Core("EronyaRemoveEffect",clock,"speed-matrix");
            if(attack)Core("EronyaApplyStatus",clock,clock,Kind("AttackSpeed"),"speed-matrix",.3f,30);
            clock.GetType().GetField("ExternalMoveBonus").SetValue(clock,movement?.15f:0);
            Invoke("LateUpdate");
            Assert.AreEqual(attack?1:0,Active("haste",unit).Length);Assert.AreEqual(movement?1:0,Active("move-haste",unit).Length);Assert.Zero(Active("enrage",unit).Length);
            var block=new MaterialPropertyBlock();view.Renderer.GetPropertyBlock(block);
            Assert.That(block.GetFloat("_SharedEnrage"),Is.EqualTo(movement?.60f:0).Within(.001f));
            if(attack)AssertWorldOrbit(unit);
            if(movement)Assert.IsTrue(EffectRoot("move-haste",unit).GetComponentsInChildren<UnityEngine.UI.Image>().Single(i=>i.enabled).sprite.name.StartsWith("moveUp_"));
        }
        Core("EronyaRemoveEffect",clock,"speed-matrix");clock.GetType().GetField("ExternalMoveBonus").SetValue(clock,0f);Invoke("LateUpdate");
        Assert.Zero(Active("haste",unit).Length);Assert.Zero(Active("move-haste",unit).Length);
        yield return null;
    }
    [UnityTest] public IEnumerator FrequentHeartsCoalesceWithoutRestartingTheAscent()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];Invoke("Healed",unit,10);
        var first=Active("heal",unit).Single();first.GetType().GetField("Age").SetValue(first,.4f);
        Invoke("Healed",unit,5);Assert.AreSame(first,Active("heal",unit).Single());
        Assert.AreEqual(.4f,(float)first.GetType().GetField("Age").GetValue(first));
        Assert.AreEqual(.80f,(float)first.GetType().GetField("Duration").GetValue(first));
        yield return null;
    }
    [UnityTest] public IEnumerator AntiHealPulsesOnAcceptedApplicationsWithoutAContinuousAura()
    {
        var unit=ui.Match.Actors[ui.Match.Player.Monster];var clock=Clock(unit);
        Core("ApplyAntiHeal",clock,.5f,50);Invoke("LateUpdate");
        Assert.Zero(Active("anti-heal",unit).Length);Assert.AreEqual(1,Active("notice:antiheal",unit).Length);
        var effect=Active("notice:antiheal",unit).Single();Assert.AreEqual(.8f,(float)effect.GetType().GetField("Duration").GetValue(effect));
        effect.GetType().GetField("Age").SetValue(effect,.4f);Core("ApplyAntiHeal",clock,.2f,20);
        Assert.AreEqual(.4f,(float)effect.GetType().GetField("Age").GetValue(effect),"A rejected weaker application must not replay the heart.");
        Core("ApplyAntiHeal",clock,.5f,60);Assert.AreEqual(0,(float)effect.GetType().GetField("Age").GetValue(effect));
        yield return new WaitForSeconds(.9f);Assert.Zero(Active("notice:antiheal",unit).Length);
        unit.ApplyDamage(20);int before=unit.CurrentHealth;Core("Heal",clock,10);Core("EronyaSettlePackets");
        Assert.AreEqual(before+5,unit.CurrentHealth,"The real fifty-percent healing block survives after the visual heart is gone.");
    }

}
