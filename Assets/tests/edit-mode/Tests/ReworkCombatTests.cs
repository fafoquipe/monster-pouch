using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class ReworkCombatTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;
        [SetUp] public void Setup(){root=new GameObject("rework-combat");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats,bool passive=false)
        {
            var go=new GameObject(id);go.transform.SetParent(root.transform);var unit=go.AddComponent<WhelpUnit>();
            unit.Initialize(id,side,stats);unit.IsPassiveTrainingTarget=passive;Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;
        }
        UnitStats PreciseDummy(int health=100)
        {
            var definition=EronyaRoster.CreateAll().Single(d=>d.Id=="jabalinero");
            definition.MaxHealth=health;definition.Damage=0;definition.AttackInterval=1000;definition.MoveInterval=1000;
            return UnitStats.FromDefinition(definition);
        }
        UnitDefinition Dagata()
        {
            var d=EronyaRoster.CreateAll().Single(x=>x.Id=="dagata");d.Damage=3;d.AttackWindup=.1f;d.AttackInterval=2;d.MoveInterval=100;
            d.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="castDuration",Value=0},new AbilityParameter{Key="travelDuration",Value=.1f},
                new AbilityParameter{Key="holdDuration",Value=0},new AbilityParameter{Key="recoveryDuration",Value=0},
                new AbilityParameter{Key="hitCount",Value=3},new AbilityParameter{Key="burstInterval",Value=.1f}};return d;
        }
        object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>()
            .Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
        object Kind(string name)=>Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),name);
        object Origin(string name)=>Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),name);
        object Call(string name,params object[] values)
        {
            var method=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);Assert.NotNull(method,name);
            var p=method.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;
            return method.Invoke(sim,args);
        }
        void CastMara(BattleUnit caster)
        {
            var type=typeof(CombatSimulation).GetNestedType("EronyaCastPlan",BindingFlags.NonPublic);var plan=Activator.CreateInstance(type);
            type.GetField("EffectId").SetValue(plan,"protectora-del-mausoleo-sello-ancestral");type.GetField("Target").SetValue(plan,caster);
            Call("EronyaGeotharResolveCast",Clock(caster),plan);
        }
        [Test] public void DagataNearbyEnemyPreventsJumpAndKeepsOneHit()
        {
            var d=Spawn("dagata",BoardSide.Blue,2,6,UnitStats.FromDefinition(Dagata()));var e=Spawn("target",BoardSide.Red,2,5,new UnitStats(100,0),true);
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{d,e});Assert.IsFalse(sim.CaptureDagataJump(d).Active);
            sim.Step(.5f);Assert.AreEqual(97,e.CurrentHealth);
        }
        [Test] public void DagataLandingArmsThreeIndependentImpactsAtOneTickIntervals()
        {
            var d=Spawn("dagata",BoardSide.Blue,2,6,UnitStats.FromDefinition(Dagata()));var e=Spawn("target",BoardSide.Red,2,2,new UnitStats(100,0),true);
            sim=new CombatSimulation(board,12,0);var hits=new List<float>();sim.Impacted+=(a,b,n)=>{if(a==d&&b==e)hits.Add(sim.Elapsed);};
            sim.Begin(new[]{d,e});Assert.IsTrue(sim.CaptureDagataJump(d).Active);
            sim.Step(.6f);Assert.AreEqual(91,e.CurrentHealth);Assert.AreEqual(3,hits.Count);
            Assert.AreEqual(.1f,hits[1]-hits[0],.0001f);Assert.AreEqual(.1f,hits[2]-hits[1],.0001f);
            sim.Step(2);Assert.AreEqual(88,e.CurrentHealth,"Burst is consumed by the first attack only.");
        }
        [Test] public void DagataRetiredDamageAndShieldFieldsCannotReturnToBalance()
        {
            var d=Dagata();Assert.IsFalse(AbilityBalance.Resolve(d.PassiveAbility).Any(p=>p.Key=="landingBonusDamage"));
            Assert.IsEmpty(AbilityBalance.Resolve(d.Tricks[1]));Assert.IsEmpty(AbilityBalance.Resolve(d.Tricks[2]));
            Assert.IsFalse(AbilityBalance.Resolve(d.Tricks[0]).Any(p=>p.Key=="bonusDamage"));
        }
        [Test] public void DagataOwnKillTrickKeepsJumpCommittedDespiteNearbyEnemy()
        {
            var def=Dagata();def.PassiveAbility.Parameters.First(p=>p.Key=="travelDuration").Value=1;
            var own=new OwnedUnit(def);own.Tricks[1]=true;
            var d=Spawn("dagata",BoardSide.Blue,2,6,UnitStats.FromDefinition(def,own));
            var victim=Spawn("victim",BoardSide.Red,2,5,new UnitStats(3,0),true);var nearby=Spawn("nearby",BoardSide.Red,3,5,new UnitStats(100,0),true);
            var far=Spawn("far",BoardSide.Red,5,2,new UnitStats(100,0),true);
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{d,victim,nearby,far});Assert.IsFalse(sim.CaptureDagataJump(d).Active);
            sim.Step(.3f);Assert.IsFalse(victim.IsAlive);Assert.IsTrue(sim.CaptureDagataJump(d).Active);
            sim.Step(.2f);Assert.IsTrue(sim.CaptureDagataJump(d).Active,"Dead target release must not cancel the kill-triggered jump.");Assert.AreSame(far,sim.CurrentTarget(d));
        }
        [Test] public void MinraBurrowBlocksAttacksKeepsExistingBurnAndObeysStun()
        {
            var def=EronyaRoster.CreateAll().Single(x=>x.Id=="la-minera");def.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="distance",Value=0}};
            def.Tricks[0].Parameters=new[]{new AbilityParameter{Key="entryDuration",Value=0},new AbilityParameter{Key="exitDuration",Value=0}};
            var own=new OwnedUnit(def);own.Tricks[0]=true;
            var m=Spawn("minra",BoardSide.Blue,2,6,UnitStats.FromDefinition(def,own),true);var e=Spawn("enemy",BoardSide.Red,2,2,new UnitStats(100,0),true);
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{m,e});Call("EronyaPeriodic",Clock(e),Clock(m),Kind("Burn"),"fixture-burn",2,30,1);
            Assert.IsTrue((bool)Call("BeginMineraTunnel",Clock(m)));Assert.IsTrue(m.IsUnderground);decimal hp=m.PreciseHealth;
            Call("EronyaDealDamage",Clock(e),Clock(m),20f,"fixture-attack",Origin("Basic"));Call("EronyaFlushPackets");Assert.AreEqual(hp,m.PreciseHealth);
            Assert.IsTrue((bool)Call("EronyaApplyStatus",Clock(e),Clock(m),Kind("Stun"),"fixture-stun",1f,5));
            sim.Step(.1f);Assert.IsTrue(m.IsUnderground);Assert.IsTrue(m.IsStunned);Assert.AreEqual(hp-2,m.PreciseHealth);Assert.AreEqual(6,m.CurrentCell.Y);
        }
        [Test] public void MinraMineWaitsForStepDelayThenDamagesItsCenterAndNeighbors()
        {
            var def=EronyaRoster.CreateAll().Single(x=>x.Id=="la-minera");def.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="distance",Value=0}};
            var m=Spawn("minra",BoardSide.Blue,2,6,UnitStats.FromDefinition(def),true);var e=Spawn("enemy",BoardSide.Red,2,4,new UnitStats(100,0),true);
            var neighbor=Spawn("neighbor",BoardSide.Red,3,4,new UnitStats(100,0),true);
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{m,e,neighbor});Call("PlantMineraMine",Clock(m),e.CurrentCell);
            sim.Step(.3f);Assert.AreEqual(100,e.CurrentHealth);sim.Step(.1f);Assert.AreEqual(95,e.CurrentHealth);Assert.AreEqual(95,neighbor.CurrentHealth);
            sim.Step(.5f);Assert.AreEqual(95,e.CurrentHealth,"A mine explodes only once.");
        }
        [Test] public void MaraProtectsEveryAllyAndReturnsDamageWithoutReflectionLoops()
        {
            var def=EronyaRoster.CreateAll().Single(x=>x.Id=="protectora-del-mausoleo");def.BaseAbility.Parameters=new[]{new AbilityParameter{Key="duration",Value=3},new AbilityParameter{Key="range",Value=3}};
            var m=Spawn("mara",BoardSide.Blue,2,6,UnitStats.FromDefinition(def),true);var ally=Spawn("ally",BoardSide.Blue,3,6,new UnitStats(100,0),true);
            var enemy=Spawn("enemy",BoardSide.Red,3,5,new UnitStats(100,0),true);sim=new CombatSimulation(board,12,0);sim.Begin(new[]{m,ally,enemy});CastMara(m);
            Assert.AreEqual(.1m,(decimal)Call("EronyaMagnitude",Clock(m),Kind("DamageReduction")));Assert.AreEqual(.1m,(decimal)Call("EronyaMagnitude",Clock(ally),Kind("DamageReduction")));
            Call("EronyaDealDamage",Clock(enemy),Clock(ally),20f,"fixture-projectile",Origin("Ability"));Call("EronyaFlushPackets");
            Assert.AreEqual(82m,ally.PreciseHealth);sim.Step(1);Assert.AreEqual(98.2m,enemy.PreciseHealth);
            sim.Step(1);Assert.AreEqual(98.2m,enemy.PreciseHealth);
        }
        [Test] public void MaraReturnsProjectileAreaAndBurnPayload()
        {
            var def=EronyaRoster.CreateAll().Single(x=>x.Id=="protectora-del-mausoleo");
            var m=Spawn("mara",BoardSide.Blue,2,6,UnitStats.FromDefinition(def),true);var ally=Spawn("ally",BoardSide.Blue,3,6,new UnitStats(100,0),true);
            var cannon=EronyaRoster.CreateAll().Single(x=>x.Id=="canonero-del-orvek");cannon.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3,IncludeCenter=true};
            var enemy=Spawn("cannon",BoardSide.Red,3,4,UnitStats.FromDefinition(cannon),true);var neighbor=Spawn("neighbor",BoardSide.Red,4,4,new UnitStats(100,0),true);
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{m,ally,enemy,neighbor});CastMara(m);
            const string effect="canonero-del-orvek-bomba-de-crater";
            Call("EronyaWithAttack",Clock(enemy),123L,(Action)(()=>{
                Call("EronyaDealDamage",Clock(enemy),Clock(ally),20f,effect,Origin("Ability"));
                Call("EronyaPeriodic",Clock(enemy),Clock(ally),Kind("Burn"),effect,2,20,10);
            }));Call("EronyaFlushPackets");sim.Step(.5f);
            Assert.AreEqual(cannon.MaxHealth-1.8m,enemy.PreciseHealth);Assert.AreEqual(98.2m,neighbor.PreciseHealth);
            sim.Step(1);Assert.AreEqual(cannon.MaxHealth-3.8m,enemy.PreciseHealth);Assert.AreEqual(96.2m,neighbor.PreciseHealth);
        }
        [Test] public void MaraReturnSurvivesTheProtectedAllysLethalHit()
        {
            var def=EronyaRoster.CreateAll().Single(x=>x.Id=="protectora-del-mausoleo");
            var m=Spawn("mara",BoardSide.Blue,2,6,UnitStats.FromDefinition(def),true);var ally=Spawn("ally",BoardSide.Blue,3,6,new UnitStats(5,0),true);
            var enemy=Spawn("enemy",BoardSide.Red,3,5,new UnitStats(100,0),true);sim=new CombatSimulation(board,12,0);sim.Begin(new[]{m,ally,enemy});CastMara(m);
            Call("EronyaDealDamage",Clock(enemy),Clock(ally),20f,"fixture-projectile",Origin("Ability"));Call("EronyaFlushPackets");sim.Step(1);
            Assert.IsFalse(ally.IsAlive);Assert.AreEqual(99.5m,enemy.PreciseHealth);
        }
        [TestCase(false,false)] [TestCase(true,false)] [TestCase(false,true)] [TestCase(true,true)]
        public void FractionalMirrorDamageAccumulatesForLegacyAndEronyaReceivers(bool eronya,bool shield)
        {
            var def=EronyaRoster.CreateAll().Single(x=>x.Id=="protectora-del-mausoleo");
            def.BaseAbility.Parameters=new[]{new AbilityParameter{Key="reduction",Value=0},new AbilityParameter{Key="mirrorPercent",Value=10}};
            var m=Spawn("mara",BoardSide.Blue,2,6,UnitStats.FromDefinition(def),true);var ally=Spawn("ally",BoardSide.Blue,3,6,new UnitStats(100,0),true);
            var enemy=Spawn("enemy",BoardSide.Red,3,5,eronya?PreciseDummy():new UnitStats(100,0),true);
            sim=new CombatSimulation(board,12,0);sim.Begin(new[]{m,ally,enemy});CastMara(m);
            if(shield)typeof(BattleUnit).GetMethod("AddShield",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(enemy,new object[]{1,int.MaxValue});
            int notifications=0;sim.Impacted+=(source,target,n)=>{if(source==ally&&target==enemy)notifications++;};
            for(int i=0;i<3;i++){Call("EronyaDealDamage",Clock(enemy),Clock(ally),4f,"fixture-fraction",Origin("Ability"));Call("EronyaFlushPackets");}
            sim.Step(.5f);Assert.AreEqual(shield?99.8m:98.8m,enemy.PreciseHealth);Assert.AreEqual(0,enemy.Shield);Assert.AreEqual(3,notifications);
        }
        [TestCase("kazuru")] [TestCase("anuik")]
        public void PreciseReflectionPreservesLastHaloAndRevival(string id)
        {
            var def=EronyaRoster.CreateAll().Single(x=>x.Id=="protectora-del-mausoleo");
            var m=Spawn("mara",BoardSide.Blue,2,6,UnitStats.FromDefinition(def),true);var ally=Spawn("ally",BoardSide.Blue,3,6,new UnitStats(100,0),true);
            var receiver=DocumentedRoster.CreateAll().Single(x=>x.Id==id);receiver.MaxHealth=4;receiver.ReviveDelay=2;
            var owned=new OwnedUnit(receiver);if(id=="kazuru")owned.Tricks[1]=true;
            var enemy=Spawn("receiver",BoardSide.Red,3,5,UnitStats.FromDefinition(receiver,owned),true);
            sim=new CombatSimulation(board,12,0);int halo=0,revives=0;
            sim.AbilityUsed+=(unit,effect)=>{if(unit==enemy&&effect=="kazuru-last-halo")halo++;};sim.Reviving+=(unit,time)=>{if(unit==enemy)revives++;};
            sim.Begin(new[]{m,ally,enemy});CastMara(m);Call("EronyaDealDamage",Clock(enemy),Clock(ally),50f,"fixture-lethal-reflection",Origin("Ability"));Call("EronyaFlushPackets");sim.Step(.5f);
            if(id=="kazuru"){Assert.AreEqual(1,halo);Assert.AreEqual(1m,enemy.PreciseHealth);Assert.IsTrue(enemy.IsAlive);}
            else {Assert.AreEqual(1,revives);Assert.IsTrue(enemy.IsReviving);}
        }
        [Test] public void IgnarHasVisiblePassiveAndItsTrickAddsStackCapacity()
        {
            var d=EronyaRoster.CreateAll().Single(x=>x.Id=="legionario");Assert.NotNull(d.PassiveAbility);Assert.AreEqual("legionario-paso-ardiente",d.PassiveAbility.EffectId);
            Assert.AreEqual(3,AbilityBalance.Value(d.Tricks[2],"burnDamage"));Assert.AreEqual(2,AbilityBalance.Value(d.Tricks[2],"heal"));Assert.AreEqual(2,AbilityBalance.Value(d.Tricks[2],"burnDuration"));
        }
        [Test] public void ExplicitPersistentProfileSurvivesRoundStatsAndFreshOwnerStartsEmpty()
        {
            var d=Dagata();var own=new OwnedUnit(d);own.Tricks[2]=true;
            d.Effects.Alarde=new[]{new CompositeEffectProfile{Enabled=true,RequiredTrick=2,Payloads=new[]{new EffectPayload{Effect=RuleEffectId.Enrage,Amount=5,DurationSeconds=40,Stacking=EffectStacking.Accumulate,MaxStacks=100,PersistBetweenRounds=true}}}};
            var a=Spawn("dagata",BoardSide.Blue,2,6,UnitStats.FromDefinition(d,own),true);var e=Spawn("enemy",BoardSide.Red,2,5,new UnitStats(100,0),true);
            var cfg=ScriptableObject.CreateInstance<MatchConfig>();cfg.Units=new[]{d};sim=new CombatSimulation(board,12,0);sim.ConfigureRuleEffects(cfg);sim.Begin(new[]{a,e});
            Call("RuleTrigger",Clock(a),EffectTrigger.Kills);Call("RuleTrigger",Clock(a),EffectTrigger.Kills);
            Assert.AreEqual(.1f,(float)Call("RuleAttackBonus",Clock(a)),.00001f);Assert.AreEqual(1,own.PersistentRuleEffects.Count);
            sim.Stop();a.Initialize("dagata-round2",BoardSide.Blue,UnitStats.FromDefinition(d,own));a.IsPassiveTrainingTarget=true;e.ResetForCombat();
            sim=new CombatSimulation(board,12,0);sim.ConfigureRuleEffects(cfg);sim.Begin(new[]{a,e});Assert.AreEqual(.1f,(float)Call("RuleAttackBonus",Clock(a)),.00001f);
            Call("RuleTrigger",Clock(a),EffectTrigger.Kills);Assert.AreEqual(.15f,(float)Call("RuleAttackBonus",Clock(a)),.00001f);
            Assert.AreEqual(1,own.PersistentRuleEffects.Count,"Stable payload key must survive a changed combat actor ID.");
            Assert.IsEmpty(new OwnedUnit(d).PersistentRuleEffects);Object.DestroyImmediate(cfg);
        }
    }
}
