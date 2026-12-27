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
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Native actors, real resource art and production event/rendering path, without a profile or scene changes.
public sealed class CombatFluidityAndClonePlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    GameObject root;BoardManager board;BoardWorldMapper mapper;CombatSimulation sim;MatchController match;
    DocumentedBattleEffects effects;RectTransform canvas;BattleUnit source,target;CharacterDefinition character;
    object Clock(BattleUnit unit)=>typeof(CombatSimulation).GetMethod("Clock",Hidden).Invoke(sim,new object[]{unit});
    object Core(string name,params object[] args)=>typeof(CombatSimulation).GetMethod(name,Hidden).Invoke(sim,args);
    void View(string name,params object[] args)=>typeof(DocumentedBattleEffects).GetMethod(name,Hidden).Invoke(effects,args);
    GameObject Make(string name,params Type[] types){var go=new GameObject(name,types);go.transform.SetParent(root.transform,false);return go;}
    BattleUnit Unit(UnitDefinition definition,BoardSide side,int y,bool fan=false)
    {
        var owned=new OwnedUnit(definition);owned.Tricks[0]=fan;
        var unit=Make(side+"/"+definition.Id).AddComponent<MonsterUnit>();unit.Initialize(unit.name,side,UnitStats.FromDefinition(definition,owned));
        Assert.IsTrue(board.TryOccupyCell(unit,2,y));return unit;
    }
    void Setup(string id,BoardSide side,int distance=2,bool fan=false)
    {
        Cleanup();root=new GameObject("Native fluid combat fixture");board=Make("board").AddComponent<BoardManager>();board.BuildBoard();
        mapper=Make("mapper").AddComponent<BoardWorldMapper>();mapper.Configure(board,null,new Vector2(1.4f,-1.17f),Vector2.zero);
        character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(character,id);
        var definition=character.CreateRuntimeDefinition();definition.MaxHealth=100000;definition.AttackWindup=.1f;
        definition.AttackRange=10;definition.AttackInterval=definition.MoveInterval=1000;
        definition.EnergyMax=definition.EnergyPerSecond=definition.EnergyPerAttack=definition.EnergyOnDamage=0;
        int a=side==BoardSide.Blue?6:6-distance,b=side==BoardSide.Blue?6-distance:6;
        source=Unit(definition,side,a,fan);target=Unit(new UnitDefinition{Id="fixture-target",MaxHealth=100000,Damage=0,AttackInterval=1000,MoveInterval=1000},side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,b);
        source.transform.position=mapper.GetWorldPosition(source.CurrentCell);target.transform.position=mapper.GetWorldPosition(target.CurrentCell);
        sim=new CombatSimulation(board,1,0);sim.Begin(new[]{source,target});foreach(var unit in new[]{source,target})typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(unit,true);
        match=Make("match").AddComponent<MatchController>();match.enabled=false;
        foreach(var pair in new[]{("Board",(object)board),("Mapper",mapper),("Simulation",sim),("Phase",MatchPhase.Combat)})typeof(MatchController).GetProperty(pair.Item1).SetValue(match,pair.Item2);
        canvas=(RectTransform)Make("canvas",typeof(RectTransform)).transform;canvas.sizeDelta=new Vector2(540,960);
        var camera=Make("camera").AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.transform.position=new Vector3(0,0,-10);
        effects=Make("effects").AddComponent<DocumentedBattleEffects>();effects.Configure(match,canvas,camera,new ProjectileVisualRegistry(new[]{character}));
        sim.Attacked+=(a0,b0,p)=>View("Attacked",a0,b0,p);sim.AlvoraNoteLaunched+=f=>View("AlvoraNoteLaunched",f);
    }
    Image Flight(string name)=>canvas.GetComponentsInChildren<Image>().Single(x=>x.name==name);
    [TearDown] public void Cleanup(){sim?.Stop();sim=null;if(root!=null)Object.DestroyImmediate(root);root=null;}

    [UnityTest] public IEnumerator RealBasicsAdvanceWithinOneTickAndFreezeWithoutSimulationTime()
    {
        foreach(string id in new[]{"alboguera","jabalinero","canonero-del-orvek","zephalontropo"})
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            Setup(id,side);Core("QueueBasicAttack",Clock(source),target);
            // First preparation is authoritative; no flight is released before its tick.
            sim.Step(.1f);yield return null;yield return null;
            var images=canvas.GetComponentsInChildren<Image>().Where(x=>x.name=="flight"||x.name=="aquarion-flight"||x.name=="volkanar-slag-shot").ToArray();
            Assert.AreEqual(1,images.Length,id+"/"+side);var image=images[0];var first=image.rectTransform.anchoredPosition;float tick=sim.Elapsed;
            sim.Step(.02f);yield return null;var second=image.rectTransform.anchoredPosition;
            Assert.AreEqual(tick,sim.Elapsed);Assert.Greater(Vector2.Distance(first,second),.01f,id+" must move between ticks");
            sim.Step(.02f);yield return null;var third=image.rectTransform.anchoredPosition;Assert.Greater(Vector2.Distance(second,third),.01f);
            yield return null;yield return null;Assert.AreEqual(third,image.rectTransform.anchoredPosition,"Render frames cannot advance a frozen simulation");
            Assert.AreEqual(100000,target.CurrentHealth);
        }
    }

    [UnityTest] public IEnumerator ThirdAlvoraFanKeepsAuthoredAspectAndThreeCellPhysicalWidth()
    {
        Setup("alboguera",BoardSide.Blue,2,true);var widths=new List<float>();sim.AlvoraNoteLaunched+=f=>widths.Add(f.Width);
        Vector2 small=Vector2.zero;
        for(int attack=0;attack<3;attack++)
        {
            Core("QueueBasicAttack",Clock(source),target);sim.Step(.1f);yield return null;
            var notes=canvas.GetComponentsInChildren<Image>().Where(x=>x.name=="flight").ToArray();Assert.AreEqual(3,notes.Length,"Trick 1 also fans the passive basic");
            var size=notes[0].rectTransform.sizeDelta;if(attack==0)small=size;
            if(attack==2){Assert.That(size.x/small.x,Is.EqualTo(3).Within(.001));Assert.That(size.y/small.y,Is.EqualTo(3).Within(.001));}
            sim.Step(3);yield return null;yield return null;
        }
        CollectionAssert.AreEqual(new[]{1f,1f,1f,1f,1f,1f,3f,3f,3f},widths);
        Assert.AreEqual(Vector2.zero,AireolaFlightRendering.NoteSize(Vector2.zero,3),"An explicit editor size of zero remains hidden");
    }

    [TestCase("jabalinero",.75f,3f)] [TestCase("canonero-del-orvek",1.15f,4f)]
    public void RealArcPreviewAndRuntimeGeometryRiseReturnAndRetainEditedTiming(string id,float height,float speed)
    {
        var c=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(c);
        Object owner=id=="jabalinero"?(Object)c.Attack:c.Ability;
        var slot=(owner is CharacterAttack attack?attack.ProjectileVisuals:((CharacterAbility)owner).ProjectileVisuals).Single(s=>s.RendererId==(id=="jabalinero"?"aquarion-javelin":"volkanar-crater-bomb"));
        Assert.AreEqual(height,slot.ArcHeight);
        using(var playback=new ProjectileVisualPlayback(c,owner,slot))
        {
            Assert.AreEqual(CombatSimulation.GetProjectileTravelTime(3,speed),playback.Duration);
            playback.Sample(slot,playback.Duration*.5f,.5f,50);
            var image=playback.Layers[playback.Head];var corrected=playback.Offsets[playback.Head]-ProjectileVisualSizing.CenterOffset(image,slot);
            Assert.That(corrected.y,Is.EqualTo(height*50).Within(.001));
        }
        foreach(float distance in new[]{2f,4f,6f})foreach(int side in new[]{-1,1})
        {
            var from=new Vector2(20,10);var to=from+new Vector2(0,side*50*distance);
            float lift=ProjectileFlightRendering.LobHeight(from,to,height*50);
            Assert.Greater(ProjectileFlightRendering.Arc(.5f,from,to,lift).y,(from.y+to.y)*.5f);
            Assert.That(Vector2.Distance(ProjectileFlightRendering.Arc(1,from,to,lift),to),Is.LessThan(.001));
            Assert.Greater(Mathf.Sin(ProjectileFlightRendering.ArcAngle(0,from,to,lift)*Mathf.Deg2Rad),0);
            Assert.Less(Mathf.Sin(ProjectileFlightRendering.ArcAngle(1,from,to,lift)*Mathf.Deg2Rad),0);
            Assert.GreaterOrEqual(CombatSimulation.GetProjectileTravelTime(distance,speed),distance/speed-.001f);
        }
    }

    [UnityTest] public IEnumerator NativeArcsMatchArrivalAtDifferentDistancesAndBothSides()
    {
        foreach(string id in new[]{"jabalinero","canonero-del-orvek"})
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})foreach(int distance in new[]{2,4,6})
        {
            Setup(id,side,distance);CombatAttackPresentationSnapshot emission=null;
            sim.Attacked+=(a,b,p)=>emission=sim.CurrentAttackPresentation;
            bool bomb=id=="canonero-del-orvek";
            if(bomb)Core("BrankoLaunch",Clock(source));else Core("QueueBasicAttack",Clock(source),target);
            Assert.NotNull(emission);float travel=CombatSimulation.GetProjectileTravelTime(distance,bomb?4:3);
            Assert.AreEqual(travel,emission.TravelSeconds);
            if(!bomb){sim.Step(emission.PreparationSeconds);yield return null;}
            yield return null;
            var image=Flight(bomb?"volkanar-crater-bomb":"aquarion-flight");
            Vector2 Point(Vector3 p)=>(Vector2)typeof(DocumentedBattleEffects).GetMethod("Point",Hidden).Invoke(effects,new object[]{p});
            var from=Point(source.transform.position+Vector3.up*.5f);
            var to=Point(target.transform.position+Vector3.up*(bomb?.5f:.45f));
            var slot=(bomb?character.Ability.ProjectileVisuals:character.Attack.ProjectileVisuals).Single(s=>s.RendererId==(bomb?"volkanar-crater-bomb":"aquarion-javelin"));
            // Move to a sub-tick midpoint, using the same actual screen geometry as combat.
            sim.Step(travel*.5f);yield return null;
            var shown=image.rectTransform.anchoredPosition-ProjectileVisualSizing.CenterOffset(image,slot);
            Assert.Greater(shown.y,Vector2.Lerp(from,to,.5f).y+1);
            Assert.AreEqual(100000,target.CurrentHealth,"No hit before physical arrival");
            sim.Step(Mathf.Max(0,travel*.5f-.05f));yield return null;
            Assert.AreEqual(100000,target.CurrentHealth);
            sim.Step(.1f);yield return null;yield return null;
            Assert.Less(target.CurrentHealth,100000,"Arrival delivers the original combat impact");
            Assert.IsTrue(image==null||!image.gameObject.activeInHierarchy,"The flight ends with its impact");
        }
    }

    [UnityTest] public IEnumerator NativeCloneHologramAndOtherSummonsKeepIdentityAndBodyOpacityDuringPoses()
    {
        Setup("anuik",BoardSide.Blue);BattleUnit clone=null;sim.Summoned+=(u,d)=>clone=u;
        Assert.IsTrue((bool)Core("CreateAnikuClone",Clock(source)));Assert.NotNull(clone);Assert.IsTrue(sim.IsCloneOrHologram(clone));Assert.IsFalse(sim.IsCloneOrHologram(source));
        foreach(var kind in new[]{"clone","hologram","dummy","flower"})
        {
            BattleUnit actor=clone;
            if(kind!="clone"){Core("Spawn",Clock(source),board.GetAllCells().First(c=>c.OccupiedBy==null),kind);actor=clone;}
            bool translucent=kind=="clone"||kind=="hologram";Assert.AreEqual(translucent,sim.IsCloneOrHologram(actor));
            var badges=new List<ActorEffectBadge>();sim.CollectActorEffectBadges(actor,badges);
            Assert.AreEqual(translucent,badges.Any(b=>b.Effect==RuleEffectId.Clone),"The identity badge remains independent of body tint");
            var view=actor.gameObject.AddComponent<UnitPresentation>();view.Configure(actor,mapper,character.Visuals,character.Animations);view.BindCloneAppearance(()=>sim.IsCloneOrHologram(actor));
            foreach(int pose in new[]{0,1,2,3})
            {
                if(pose==1)view.Attack(target.transform.position,true);if(pose==2)view.Move(actor.transform.position,actor.transform.position+Vector3.right,.5f);if(pose==3)view.Hit();
                yield return null;
                foreach(var body in actor.GetComponentsInChildren<SpriteRenderer>().Where(r=>r.name!="ground-shadow"&&r.enabled))
                    Assert.That(body.color.a,Is.EqualTo(translucent?.68f:1f).Within(.001),kind+"/"+pose+"/"+body.name);
                var shadow=actor.GetComponentsInChildren<SpriteRenderer>().Single(r=>r.name=="ground-shadow");Assert.Less(shadow.color.a,.68f);
            }
            typeof(BattleUnit).GetProperty("IsInvisible").SetValue(actor,true);yield return null;
            foreach(var body in actor.GetComponentsInChildren<SpriteRenderer>().Where(r=>r.name!="ground-shadow"&&r.enabled))
                Assert.Less(body.color.a,.5f,"Existing invisibility remains more transparent");
            typeof(BattleUnit).GetProperty("IsInvisible").SetValue(actor,false);
            typeof(BattleUnit).GetProperty("IsUnderground").SetValue(actor,true);yield return null;
            Assert.IsTrue(actor.GetComponentsInChildren<SpriteRenderer>().All(r=>!r.enabled||r.forceRenderingOff));
            typeof(BattleUnit).GetProperty("IsUnderground").SetValue(actor,false);yield return null;
            view.SetFullyHidden(true);yield return null;Assert.IsTrue(actor.GetComponentsInChildren<SpriteRenderer>().All(r=>!r.enabled||r.forceRenderingOff));
        }
    }
}
