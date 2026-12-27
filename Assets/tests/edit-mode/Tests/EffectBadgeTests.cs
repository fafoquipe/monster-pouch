using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class EffectBadgeTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit source,target,other;
        readonly List<ActorEffectBadge> states=new List<ActorEffectBadge>();
        UnitStatusBadges hud;
        [SetUp] public void Setup()
        {
            root=new GameObject("effect-badges");board=root.AddComponent<BoardManager>();board.BuildBoard();
            var go=new GameObject("badge-hud",typeof(RectTransform));go.transform.SetParent(root.transform);hud=go.AddComponent<UnitStatusBadges>();
        }
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        UnitDefinition Definition(string id)=>Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character").CreateRuntimeDefinition();
        BattleUnit Spawn(string name,string id,BoardSide side,int x,int y,bool piercing=false,bool clone=false)
        {
            var d=Definition(id);d.MaxHealth=1000;d.Damage=1;d.AttackInterval=1000;d.MoveInterval=1000;
            var owned=new OwnedUnit(d);if(piercing)owned.Tricks[0]=true;
            var go=new GameObject(name);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();
            u.Initialize(name,side,UnitStats.FromDefinition(d,owned),clone);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;
        }
        void Begin()
        {
            source=Spawn("source","jazar",BoardSide.Blue,2,6);target=Spawn("target","jabalinero",BoardSide.Red,3,4);
            other=Spawn("other","jabalinero",BoardSide.Blue,0,8);sim=new CombatSimulation(board,12,0);sim.Begin(new[]{source,target,other});
        }
        object Clock(BattleUnit unit)=>typeof(CombatSimulation).GetMethod("Clock",Hidden).Invoke(sim,new object[]{unit});
        object Kind(string name)=>Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),name);
        object Call(string name,params object[] supplied)
        {
            var method=typeof(CombatSimulation).GetMethod(name,Hidden);Assert.NotNull(method,name);var p=method.GetParameters();var args=p.Select(a=>a.DefaultValue).ToArray();
            Array.Copy(supplied,args,supplied.Length);return method.Invoke(sim,args);
        }
        void Payload(RuleEffectId effect,string key,float seconds=.3f,int stacks=1)
            =>Call("ApplyRulePayload",Clock(source),Clock(target),new EffectPayload{Effect=effect,Amount=2,DurationSeconds=seconds,Stacking=EffectStacking.Accumulate,MaxStacks=stacks},key);
        ActorEffectBadge[] Capture(BattleUnit unit){sim.CollectActorEffectBadges(unit,states);return states.ToArray();}
        void AddRadiationTile(int duration=2)
        {
            var type=typeof(CombatSimulation).GetNestedType("TileEffect",BindingFlags.NonPublic);var tile=Activator.CreateInstance(type);
            type.GetField("Source").SetValue(tile,Clock(source));type.GetField("Cell").SetValue(tile,target.CurrentCell);
            type.GetField("Kind").SetValue(tile,"radiation");type.GetField("Until").SetValue(tile,duration);
            ((IList)typeof(CombatSimulation).GetField("tiles",Hidden).GetValue(sim)).Add(tile);Call("ResolveTileEffects");
        }
        [Test] public void EveryCatalogEffectHasAStableReferenceAndNonemptyIcon()
        {
            var ids=new HashSet<string>();foreach(RuleEffectId effect in Enum.GetValues(typeof(RuleEffectId)))
            {
                Assert.IsTrue(ids.Add(RuleEffectSymbolCatalog.StatusId(effect)),effect.ToString());
                Assert.IsNotEmpty(RuleEffectHudIcons.Reference(effect));var sprite=CombatHudSymbols.Get(effect);Assert.NotNull(sprite,effect.ToString());
                Assert.Greater(sprite.rect.width,0);Assert.Greater(sprite.rect.height,0);
            }
        }
        [Test] public void InstantTransactionsCreateNoBadgeOrTemporaryBadgeNode()
        {
            Begin();foreach(var effect in new[]{RuleEffectId.Heal,RuleEffectId.DirectDamage,RuleEffectId.Recharge})
                Call("ApplyRulePayload",Clock(source),Clock(target),new EffectPayload{Effect=effect,Amount=1},"instant-"+effect);
            Call("EronyaFlushPackets");hud.Refresh(sim,target);Assert.IsEmpty(Capture(target));Assert.AreEqual(0,hud.VisibleCount);Assert.AreEqual(0,hud.transform.childCount);
        }
        [Test] public void ActiveStacksMergeWithFactionStatusAndExpireWithoutDuplicates()
        {
            Begin();Payload(RuleEffectId.Enrage,"stacked",.3f,3);Payload(RuleEffectId.Enrage,"stacked",.3f,3);
            Call("EronyaApplyStatus",Clock(other),Clock(target),Kind("AttackSpeed"),"attack-buff",.15f,3);
            hud.Refresh(sim,target);var values=Capture(target).Where(s=>s.Effect==RuleEffectId.Enrage).ToArray();
            Assert.AreEqual(1,values.Length);Assert.AreEqual(2,values[0].Stacks);Assert.AreEqual(1,hud.VisibleCount);
            sim.Step(.4f);hud.Refresh(sim,target);Assert.IsEmpty(Capture(target));Assert.AreEqual(0,hud.VisibleCount);
        }
        [Test] public void GroundContactAndItsLingeringConsequenceNeverCreateAnActorBadge()
        {
            Begin();AddRadiationTile();Assert.IsTrue(target.IsSlowed);hud.Refresh(sim,target);Assert.AreEqual(0,hud.VisibleCount);
            Assert.IsTrue(board.TryRepositionUnit(target,board.GetCell(4,4)));sim.Step(.3f);
            Assert.IsTrue(target.IsSlowed,"This legacy radiation consequence survives the tile, but remains ground-owned.");
            Assert.IsEmpty(sim.GroundEffects);hud.Refresh(sim,target);Assert.AreEqual(0,hud.VisibleCount);
        }
        [Test] public void PersonalSlowFromAnotherSourceRemainsVisibleAlongsideGroundOfTheSameType()
        {
            Begin();AddRadiationTile(20);Call("EronyaApplyStatus",Clock(other),Clock(target),Kind("Slow"),"personal-attack-slow",.5f,2);
            Assert.AreEqual(1,Capture(target).Count(s=>s.Effect==RuleEffectId.Slow));hud.Refresh(sim,target);Assert.AreEqual(1,hud.VisibleCount);
            sim.Step(.3f);Assert.IsTrue(target.IsSlowed);Assert.IsFalse(Capture(target).Any(s=>s.Effect==RuleEffectId.Slow));
        }
        [TestCase(false,false)][TestCase(false,true)][TestCase(true,false)][TestCase(true,true)]
        public void PersonalSlowBadgeKeepsItsOwnLifetimeAcrossBothRoutesAndContactOrders(bool payloadRoute,bool groundFirst)
        {
            Begin();
            Action personal=()=> {
                if(payloadRoute)Call("ApplyRulePayload",Clock(other),Clock(target),new EffectPayload{Effect=RuleEffectId.Slow,Amount=50,DurationSeconds=.2f},"personal-route-slow");
                else Call("EronyaApplyStatus",Clock(other),Clock(target),Kind("Slow"),"personal-route-slow",.5f,2);
            };
            if(groundFirst){AddRadiationTile(20);Assert.IsEmpty(Capture(target));personal();}
            else{personal();Assert.AreEqual(1,Capture(target).Count(s=>s.Effect==RuleEffectId.Slow));AddRadiationTile(20);}
            var badges=Capture(target).Where(s=>s.Effect==RuleEffectId.Slow).ToArray();Assert.AreEqual(1,badges.Length);Assert.That(badges[0].RemainingSeconds,Is.EqualTo(.2f).Within(.001f));
            hud.Refresh(sim,target);Assert.AreEqual(1,hud.VisibleCount);sim.Step(.3f);Assert.IsTrue(target.IsSlowed);
            Assert.IsEmpty(Capture(target));hud.Refresh(sim,target);Assert.AreEqual(0,hud.VisibleCount);
        }
        [Test] public void GroundBurnIsExcludedWhileAnIndependentAttackBurnIsVisible()
        {
            Begin();Call("WithGroundEffect",(Action)(()=>Call("EronyaPeriodic",Clock(source),Clock(target),Kind("Burn"),"ground-burn",1,10,10)));
            Assert.IsFalse(Capture(target).Any(s=>s.Effect==RuleEffectId.Burn));
            Call("ApplyRulePayload",Clock(other),Clock(target),new EffectPayload{Effect=RuleEffectId.Burn,Amount=2,DurationSeconds=.2f},"personal-burn");
            Assert.AreEqual(1,Capture(target).Count(s=>s.Effect==RuleEffectId.Burn));sim.Step(.3f);
            Assert.IsFalse(Capture(target).Any(s=>s.Effect==RuleEffectId.Burn),"The remaining burn instance belongs only to ground.");
        }
        [Test] public void PiercingHasNoBadgeOnCasterVictimOrCloneAndCloneIdentityStaysOnClone()
        {
            source=Spawn("caster","martio",BoardSide.Blue,2,6,piercing:true);target=Spawn("victim","jabalinero",BoardSide.Red,2,4);
            var clone=Spawn("clone","martio",BoardSide.Blue,4,6,piercing:true,clone:true);
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{source,target,clone});var clock=Clock(clone);
            clock.GetType().GetField("SummonKind").SetValue(clock,"clone");clock.GetType().GetField("Summoner").SetValue(clock,source);
            Assert.IsTrue(source.BaseStats.HasEffect("martio-piercing"));Assert.IsTrue(clone.BaseStats.HasEffect("martio-piercing"));
            int impacts=0;sim.Impacted+=(a,b,n)=>{if(a==source&&b==target)impacts++;};Call("QueueMartioAttack",Clock(source),target,1);sim.Step(2);
            Assert.Greater(impacts,0);Assert.IsEmpty(Capture(source));Assert.IsEmpty(Capture(target));
            CollectionAssert.AreEqual(new[]{RuleEffectId.Clone},Capture(clone).Select(s=>s.Effect));hud.Refresh(sim,clone);Assert.AreEqual(1,hud.VisibleCount);
            clone.ApplyDamage(int.MaxValue);sim.Step(.1f);hud.Refresh(sim,clone);Assert.AreEqual(0,hud.VisibleCount);Assert.IsEmpty(Capture(source));
        }
        [Test] public void PauseReadsArePureAndResetRemovesPreviousOwnershipAndIcons()
        {
            Begin();Payload(RuleEffectId.Enrage,"timed",1);float elapsed=sim.Elapsed;
            for(int i=0;i<20;i++){hud.Refresh(sim,target);Assert.AreEqual(1,Capture(target).Length);}
            Assert.AreEqual(elapsed,sim.Elapsed);target.ResetForCombat();Assert.IsEmpty(Capture(target));hud.Refresh(sim,target);Assert.AreEqual(0,hud.VisibleCount);
        }
    }
}
