using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class PulsosReworkTests
    {
        GameObject root; BoardManager board; CombatSimulation sim;
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        [SetUp] public void Setup(){root=new GameObject("Pulsos rework");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        object Actor(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Private).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
        object Call(string name,params object[] args)=>typeof(CombatSimulation).GetMethod(name,Private).Invoke(sim,args);
        BattleUnit Unit(UnitDefinition d,int x,int y,BoardSide side=BoardSide.Blue,params int[] tricks)
        {
            var go=new GameObject(d.Id+x+y);go.transform.SetParent(root.transform);var owned=new OwnedUnit(d);foreach(var t in tricks)owned.Tricks[t]=true;
            var u=go.AddComponent<WhelpUnit>();u.Initialize(go.name,side,UnitStats.FromDefinition(d,owned));Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;
        }
        BattleUnit Target(int x,int y)=>Unit(new UnitDefinition{Id="target",MaxHealth=1000,Damage=0,AttackInterval=100,MoveInterval=100},x,y,BoardSide.Red);
        void Begin(params BattleUnit[] units){sim=new CombatSimulation(board);sim.Begin(units);foreach(var u in units){var a=Actor(u);a.GetType().GetField("NextMove").SetValue(a,99999);a.GetType().GetField("NextAttack").SetValue(a,99999);}}
        static void Set(TrickDefinition d,string key,float value)=>d.Parameters=AbilityBalance.Resolve(d).Where(p=>p.Key!=key).Concat(new[]{new AbilityParameter{Key=key,Value=value}}).ToArray();
        [Test] public void PokrakSlotsMigrateWithoutChangingProgressionIdsAndRemainEditable()
        {
            var d=DocumentedRoster.CreatePokrak();Assert.AreEqual(75,d.MaxHealth);Assert.AreEqual(2,d.Damage);Assert.AreEqual(.7f,d.AttackInterval);Assert.AreEqual(1,d.AttackWindup);Assert.AreEqual(.9f,d.MoveInterval);Assert.AreEqual(4,d.IQSpeed);Assert.AreEqual(2,d.BaseCost);Assert.AreEqual(FormationPreference.FrontMiddle,d.Formation);Assert.AreEqual(30,d.EnergyMax);Assert.AreEqual(25,AbilityBalance.Value(d.BaseAbility,"reduction",-1));Assert.AreEqual(3,AbilityBalance.Value(d.BaseAbility,"duration",-1));
            Assert.AreEqual("pokrak-long-bubbles",d.Tricks[0].Id);Assert.AreEqual("pokrak-expanded-bubbles",d.Tricks[0].EffectId);
            Assert.AreEqual("pokrak-reinforced-bubbles",d.Tricks[1].EffectId);Assert.AreEqual("pokrak-pulse-bubbles",d.Tricks[2].EffectId);
            Set(d.BaseAbility,"duration",7);PulsosCharacterRework.Apply(d);Assert.AreEqual(7,AbilityBalance.Value(d.BaseAbility,"duration",0));
        }
        [Test] public void ZarekHasNoAbilityEnergyOrPassiveAndNewTricksKeepTheirIds()
        {
            var d=EronyaAquarionDefinitions.CreateAll().Single(x=>x.Id=="jabalinero");Assert.AreEqual(30,d.MaxHealth);Assert.AreEqual(2,d.Damage);Assert.AreEqual(10,d.AttackRange);Assert.AreEqual(.9f,d.AttackInterval);Assert.AreEqual(.95f,d.AttackWindup);Assert.AreEqual(.8f,d.MoveInterval);Assert.AreEqual(4,d.IQSpeed);Assert.AreEqual(TargetPolicy.FarthestReachable,d.TargetPolicy);Assert.IsNull(d.BaseAbility);Assert.IsNull(d.PassiveAbility);Assert.AreEqual(0,d.EnergyMax+d.EnergyPerAttack+d.EnergyOnDamage+d.EnergyPerSecond);
            Assert.AreEqual("jabalinero-veneno-maduro",d.Tricks[0].Id);Assert.AreEqual("zarek-twin-javelins",d.Tricks[0].EffectId);Assert.AreEqual(2,d.Effects.Alarde.Single().RequiredTrick);
            Assert.AreEqual(RuleEffectId.DamageAdd,d.Effects.Alarde.Single().Payloads.Single().Effect);
        }
        [TestCase(false,.25f)][TestCase(true,.30f)] public void PokrakShieldAndDiamondTrickAreIndependentOfPulse(bool reinforced,float expected)
        {
            var d=DocumentedRoster.CreatePokrak();var p=Unit(d,2,5,BoardSide.Blue,reinforced?new[]{0,1}:new[]{0});var ally=Unit(new UnitDefinition{Id="ally",MaxHealth=100},2,3);var enemy=Target(0,3);Begin(p,ally,enemy);
            Call("CastPokrakBubbles",Actor(p));Assert.AreEqual(expected,sim.PokrakBubbleReduction(ally),.0001);Assert.AreEqual(0,sim.PokrakBubbleReduction(enemy));
        }
        [Test] public void PulsesRemainAtLaunchCellFollowEntrantsAndEachCastHasOwnSchedule()
        {
            var p=Unit(DocumentedRoster.CreatePokrak(),2,5,BoardSide.Blue,2);var enemy=Target(3,5);var outsider=Target(5,5);Begin(p,enemy,outsider);Call("CastPokrakBubbles",Actor(p));
            sim.Step(.4f);Assert.AreEqual(1000,enemy.CurrentHealth);sim.Step(.1f);Assert.AreEqual(999,enemy.CurrentHealth);
            Assert.IsTrue(board.TryRepositionUnit(p,board.GetCell(1,7)));Assert.IsTrue(board.TryRepositionUnit(outsider,board.GetCell(2,5)));
            Call("CastPokrakBubbles",Actor(p));sim.Step(.5f);Assert.AreEqual(998,enemy.CurrentHealth);Assert.AreEqual(999,outsider.CurrentHealth);
            sim.Step(2.1f);Assert.AreEqual(994,enemy.CurrentHealth);Assert.AreEqual(995,outsider.CurrentHealth);
        }
        [Test] public void ZarekDamageGainsStackSpeedAndNeverPoison()
        {
            var d=EronyaAquarionDefinitions.CreateAll().Single(x=>x.Id=="jabalinero");var z=Unit(d,2,5,BoardSide.Blue,1,2);var enemy=Target(2,4);Begin(z,enemy);
            float Speed()=>(float)typeof(CombatSimulation).GetMethod("AttackSpeed",Private).Invoke(sim,new[]{Actor(z),(object)true});
            Call("NotifyZarekDamageGain",Actor(z));Call("NotifyZarekDamageGain",Actor(z));Assert.AreEqual(1.3f,Speed(),.0001);
            Assert.AreEqual(0,z.Energy);Assert.IsFalse(AbilitySummaryDescriptions.Describe(d.Tricks[0],d,true).Contains("veneno"));
        }
        [TestCase(40f)][TestCase(90f)] public void RoundLongPulsesUseTheRoundDeadlineEvenWhenCastLate(float seconds)
        {
            var d=DocumentedRoster.CreatePokrak();Set(d.BaseAbility,"duration",seconds);var p=Unit(d,2,5,BoardSide.Blue,2);var enemy=Target(3,5);Begin(p,enemy);
            typeof(CombatSimulation).GetField("tick",Private).SetValue(sim,350);
            typeof(CombatSimulation).GetProperty("TimeoutTickLimit",Private).SetValue(sim,600);
            Assert.AreEqual(251,Call("EffectDurationTicks",seconds));Call("CastPokrakBubbles",Actor(p));
            var pulses=((IEnumerable)typeof(CombatSimulation).GetField("pokrakPulses",Private).GetValue(sim)).Cast<object>().ToArray();
            Assert.AreEqual(601,pulses.Single().GetType().GetField("Until").GetValue(pulses.Single()));
            sim.Step(.5f);Assert.AreEqual(999,enemy.CurrentHealth);Assert.That(AbilitySummaryDescriptions.Describe(d.BaseAbility,d,true),Does.Not.Contain("Duración"));
        }
        [Test] public void RepeatedCastsDoNotRefreshOrReplaceEachOthersPulseClock()
        {
            var p=Unit(DocumentedRoster.CreatePokrak(),2,5,BoardSide.Blue,2);var enemy=Target(3,5);Begin(p,enemy);
            Call("CastPokrakBubbles",Actor(p));sim.Step(.2f);Call("CastPokrakBubbles",Actor(p));sim.Step(.3f);Assert.AreEqual(999,enemy.CurrentHealth);
            sim.Step(.2f);Assert.AreEqual(998,enemy.CurrentHealth);sim.Step(.3f);Assert.AreEqual(997,enemy.CurrentHealth);
        }
        [Test] public void TwinJavelinsHitTwoDistinctFarthestTargetsAndEachSlowsWithoutPoison()
        {
            var d=EronyaAquarionDefinitions.CreateAll().Single(x=>x.Id=="jabalinero");d.AttackRange=10;d.AttackWindup=.1f;d.ProjectileSpeed=100;
            var z=Unit(d,2,5,BoardSide.Blue,0);var far=Target(5,0);var second=Target(3,3);var close=Target(2,4);Begin(z,far,second,close);
            Assert.AreEqual(2,d.Damage,"The canonical fallback must use the current ficha, independently of queued integer damage.");
            var emissions=new List<BattleUnit>();sim.Attacked+=(source,target,projectile)=>{if(source==z)emissions.Add(target);};
            Call("QueueZarekAttack",Actor(z),far,d.Damage);sim.Step(.5f);
            Assert.AreEqual(2,emissions.Count,"Exactly one emitted projectile for each selected target.");
            Assert.AreEqual(2,emissions.Distinct().Count());CollectionAssert.AreEquivalent(new[]{far,second},emissions);
            Assert.AreEqual(998,far.CurrentHealth);Assert.AreEqual(998,second.CurrentHealth);Assert.AreEqual(1000,close.CurrentHealth);
            Assert.IsTrue(far.IsSlowed);Assert.IsTrue(second.IsSlowed);Assert.IsFalse(close.IsSlowed);
            var statuses=new List<ActiveStatus>();sim.CollectStatuses(far,statuses);Assert.IsFalse(statuses.Any(s=>s.Id.Contains("poison")));sim.CollectStatuses(second,statuses);Assert.IsFalse(statuses.Any(s=>s.Id.Contains("poison")));Assert.AreEqual(0,z.Energy);
        }
    }
}
