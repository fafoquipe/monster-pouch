using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class LegionarioReworkTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit legion,enemy;
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        [SetUp] public void Setup(){root=new GameObject("legionario-rework");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,UnitStats stats,int x,int y)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var unit=go.AddComponent<WhelpUnit>();unit.Initialize(id,side,stats);Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;}
        void Begin(bool stacks,bool boost,bool burn)
        {
            var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/legionario/Character");Assert.NotNull(asset);
            var def=asset.CreateRuntimeDefinition();Assert.IsNull(def.BaseAbility);Assert.NotNull(def.PassiveAbility);
            def.AttackInterval=.4f;def.AttackWindup=.1f;def.AttackHold=def.AttackRecovery=0;
            def.Tricks[0].Parameters=Array.Empty<AbilityParameter>();
            // The base passive is always active; slot 0 extends its stack cap.
            // Small editable caps keep this timing fixture deterministic.
            def.Effects.Escalator=new[]{new CompositeEffectProfile{Enabled=true,RequiredTrick=-1,Trigger=EffectTrigger.BasicHits,Every=1,
                Payloads=new[]{new EffectPayload{Effect=RuleEffectId.Enrage,Amount=15,DurationSeconds=40,Target=EffectTarget.Self,
                    Stacking=EffectStacking.Accumulate,MaxStacks=1,StackLimitTrick=0,AdditionalStacks=1}}}};
            def.Tricks[1].Parameters=new[]{new AbilityParameter{Key="attackSpeed",Value=30},new AbilityParameter{Key="boostDuration",Value=1}};
            def.Tricks[2].Parameters=new[]{new AbilityParameter{Key="heal",Value=2},new AbilityParameter{Key="burnDamage",Value=2},
                new AbilityParameter{Key="burnDuration",Value=3},new AbilityParameter{Key="tickInterval",Value=1},
                new AbilityParameter{Key="maxStacks",Value=1},new AbilityParameter{Key="refreshOnHit",Value=1}};
            var owned=new OwnedUnit(def);owned.Tricks[0]=stacks;owned.Tricks[1]=boost;owned.Tricks[2]=burn;
            legion=Spawn("legion",BoardSide.Blue,UnitStats.FromDefinition(def,owned),2,6);
            enemy=Spawn("enemy",BoardSide.Red,new UnitStats(1000,0,attackInterval:1000,moveInterval:1000),2,5);enemy.IsPassiveTrainingTarget=true;
            var config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=new[]{def};
            sim=new CombatSimulation(board,1,0);sim.ConfigureRuleEffects(config);Object.DestroyImmediate(config);sim.Begin(new[]{legion,enemy});
        }
        float Speed()
        {
            var clock=((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>()
                .Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==legion);
            return (float)typeof(CombatSimulation).GetMethod("AttackSpeed",Hidden).Invoke(sim,new[]{clock,(object)true});
        }
        [Test] public void IndependentBoostExpiresWhileAttackStacksRemainCapped()
        {
            Begin(true,true,false);Assert.AreEqual(0,legion.BaseStats.EnergyMax);
            Assert.That(Speed(),Is.EqualTo(1f).Within(.001f),"FLASH has not finished preparing at Begin.");
            sim.Step(.2f);Assert.That(Speed(),Is.EqualTo(1.3f).Within(.001f));
            for(int i=0;i<100&&enemy.CurrentHealth>985;i++)sim.Step(.1f);
            Assert.LessOrEqual(enemy.CurrentHealth,985);Assert.That(Speed(),Is.EqualTo(1.6f).Within(.001f));
            sim.Step(1f);Assert.That(Speed(),Is.EqualTo(1.3f).Within(.001f));
            sim.Stop();Assert.AreEqual(0,legion.Energy);
        }
        [Test] public void NoTricksMeansNoOpeningAttackSpeedBonus()
        {Begin(false,false,false);Assert.That(Speed(),Is.EqualTo(1f).Within(.001f));}
        [Test] public void SpeedBonusesShortenTheRealAttackCycleWithoutOverlappingPhases()
        {
            Begin(true,true,false);var starts=new System.Collections.Generic.List<float>();
            sim.Attacked+=(actor,target,projectile)=>{if(actor==legion)starts.Add(sim.Elapsed);};
            for(int i=0;i<30&&starts.Count<3;i++)sim.Step(.1f);
            Assert.GreaterOrEqual(starts.Count,3);
            Assert.That(starts[2]-starts[1],Is.EqualTo(.3f).Within(.001f));
            Assert.Greater(legion.AttackPhaseSpeed,1f);
        }
        [Test] public void BurnTicksDealDamageAndHealTheirOwnSourceOnce()
        {
            Begin(false,false,true);legion.ApplyDamage(20);
            for(int i=0;i<20&&enemy.CurrentHealth==1000;i++)sim.Step(.1f);
            int afterBasic=enemy.CurrentHealth;legion.IsPassiveTrainingTarget=true;int health=legion.CurrentHealth;
            sim.Step(1f);Assert.AreEqual(afterBasic-2,enemy.CurrentHealth);Assert.AreEqual(health+2,legion.CurrentHealth);
            sim.Stop();int before=legion.CurrentHealth;sim.Step(3);Assert.AreEqual(before,legion.CurrentHealth);
        }
        [Test] public void BurnStacksAndRefreshUseTheExistingPeriodicLedger()
        {
            var ledger=new EronyaPeriodicLedger();
            ledger.ApplyLegionarioBurn("a",1,"target",1,"legionario-fuego-interior",2,0,30,10,2,true);
            ledger.ApplyLegionarioBurn("a",1,"target",1,"legionario-fuego-interior",2,5,30,10,2,true);
            ledger.ApplyLegionarioBurn("a",1,"target",1,"legionario-fuego-interior",2,6,30,10,2,true);
            Assert.AreEqual(2,ledger.Effects.Single().Stacks);Assert.AreEqual(4,ledger.PulsesAt(10).Single().Effect.Amount);
            Assert.AreEqual(36,ledger.Effects.Single().Until);
            ledger.ApplyLegionarioBurn("b",1,"target",1,"legionario-fuego-interior",3,6,30,10,2,true);
            var other=ledger.PulsesAt(16).Single();Assert.AreEqual("b",other.Effect.SourceId);Assert.AreEqual(3,other.Effect.Amount);
            ledger.Cleanse("target",1);Assert.IsEmpty(ledger.Effects);
        }
    }
}
