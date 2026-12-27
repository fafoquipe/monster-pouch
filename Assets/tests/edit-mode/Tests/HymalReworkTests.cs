using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class HymalReworkTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit source,target;UnitDefinition definition;
        [SetUp] public void Setup(){root=new GameObject("hymal-pull-rework");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values)
        {var m=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);Assert.NotNull(m,name);var p=m.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return m.Invoke(sim,args);}
        void Begin(int trick=-1,bool eronya=false,int sourceY=3,BoardSide side=BoardSide.Blue)
        {
            definition=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/hymay/Character").CreateRuntimeDefinition();var own=new OwnedUnit(definition);if(trick>=0)own.Tricks[trick]=true;
            source=Spawn("hymal",side,2,sourceY,UnitStats.FromDefinition(definition,own));target=Spawn("target",side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,2,side==BoardSide.Blue?0:9,new UnitStats(200,10));
            if(eronya){var observer=EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero");observer.Damage=0;observer.MaxHealth=1000;Spawn("eronya-observer",target.Side,5,0,UnitStats.FromDefinition(observer));}
        }
        void Start(){sim=new CombatSimulation(board,12,0);sim.Begin(root.GetComponentsInChildren<BattleUnit>());}
        void Hit()
        {
            Call("QueueImpact",Clock(source),target,8,"hymay-super",true,0);
            var impacts=(IList)typeof(CombatSimulation).GetField("pending",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);var p=impacts[impacts.Count-1];var type=p.GetType();
            int tick=(int)typeof(CombatSimulation).GetField("tick",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);type.GetField("DueTick").SetValue(p,tick);type.GetField("RangeValidated").SetValue(p,true);Call("ResolveDocumentedImpacts");
        }
        List<ActorEffectBadge> Badges(BattleUnit u){var r=new List<ActorEffectBadge>();sim.CollectActorEffectBadges(u,r);return r;}
        [Test] public void RuntimeKeepsAllProgressIdsAndExposesEditableDamageRechargeAndCrossFocus()
        {
            Begin();Assert.AreEqual("hymay-pull",definition.BaseAbility.Id);Assert.AreEqual(HymalReworkDefinition.Main,definition.BaseAbility.EffectId);CollectionAssert.AreEqual(new[]{"hymay-focus","hymay-weakness","hymay-backstep"},definition.Tricks.Select(t=>t.Id));
            Assert.AreEqual(8,AbilityBalance.Value(definition.BaseAbility,"damage",0));Assert.AreEqual(2,AbilityBalance.Value(definition.BaseAbility,"recharge",0));Assert.AreEqual(10,AbilityBalance.Value(definition.BaseAbility,"range",0));Assert.AreEqual(AbilityAreaShape.Cross,definition.Tricks[0].Area.Shape);
            foreach(var a in new[]{definition.BaseAbility}.Concat(definition.Tricks))foreach(bool es in new[]{true,false}){string text=AbilitySummaryDescriptions.Describe(a,definition,es);Assert.IsNotEmpty(text);Assert.IsFalse(text.Contains("{"),text);Assert.IsFalse(text.Split(new[]{"\nÁrea:","\nArea:"},StringSplitOptions.None)[0].Contains("("),text);}
        }
        [TestCase(false)] [TestCase(true)] public void ActualSuperReachesBeyondBasicRangeDealsEightPullsAndRefundsTwo(bool eronya)
        {
            Begin(-1,eronya,8);Start();Assert.Greater(8,source.BaseStats.AttackRange);source.AddEnergy(10);Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(source),target));sim.Step(1.8f);
            Assert.AreEqual(192,target.CurrentHealth);Assert.AreEqual(board.GetCell(2,7),target.CurrentCell);Assert.IsTrue(target.IsBeingPulled);Assert.IsTrue(target.IsStunned);Assert.AreEqual(2,source.Energy);
            sim.Step(.4f);Assert.IsFalse(target.IsBeingPulled);Assert.IsTrue(target.IsStunned);sim.Step(1.1f);Assert.IsFalse(target.IsStunned);
        }
        [TestCase(false)] [TestCase(true)] public void SecondTrickReducesOutgoingDamageForThreeSecondsWithoutIncreasingIncomingDamage(bool eronya)
        {
            Begin(1,eronya);Start();Hit();Assert.AreEqual(5m,(decimal)Call("RuleWeakenedDamage",Clock(target),10m));Assert.AreEqual(10,(int)Call("Incoming",Clock(target),10));
            Assert.IsTrue(Badges(target).Any(s=>s.Effect==RuleEffectId.WeaknessPercent));Assert.IsFalse(Badges(target).Any(s=>s.Effect==RuleEffectId.VulnerabilityPercent));sim.Step(3.1f);Assert.AreEqual(10m,(decimal)Call("RuleWeakenedDamage",Clock(target),10m));Assert.IsFalse(Badges(target).Any(s=>s.Effect==RuleEffectId.WeaknessPercent));
        }
        [Test] public void FirstTrickFocusesOnlyAlliesInItsCrossForThreeSecondsAndAntidoteCanRemoveIt()
        {
            Begin(0);var arm=Spawn("arm",source.Side,3,3,new UnitStats(100,0));var diagonal=Spawn("diagonal",source.Side,3,4,new UnitStats(100,0));Start();Hit();Assert.IsTrue(Badges(arm).Any(s=>s.Effect==RuleEffectId.Focus));Assert.IsFalse(Badges(diagonal).Any(s=>s.Effect==RuleEffectId.Focus));Assert.IsFalse(Badges(target).Any(s=>s.Effect==RuleEffectId.Focus));
            Assert.AreEqual(3,Badges(arm).Single(s=>s.Effect==RuleEffectId.Focus).RemainingSeconds,.01f);Call("ApplyRuleAntidote",Clock(source),(Func<RuleEffectId,bool>)(e=>e==RuleEffectId.Focus));Assert.IsFalse(Badges(source).Any(s=>s.Effect==RuleEffectId.Focus));sim.Step(3.1f);Assert.IsFalse(Badges(arm).Any(s=>s.Effect==RuleEffectId.Focus));
        }
        [TestCase(BoardSide.Blue,3,8)] [TestCase(BoardSide.Red,6,1)] public void ThirdTrickRetreatsFiveTilesOnTheHitAndStunsForThreeSecondsAfterArrival(BoardSide side,int startY,int endY)
        {
            Begin(2,false,startY,side);Start();Hit();Assert.AreEqual(board.GetCell(2,endY),source.CurrentCell);Assert.IsTrue(source.IsFlying);Assert.AreEqual(2,source.Energy);Assert.IsTrue(target.IsBeingPulled);
            sim.Step(.8f);Assert.IsFalse(source.IsFlying);Assert.IsFalse(target.IsBeingPulled);Assert.IsTrue(target.IsStunned);sim.Step(2.7f);Assert.IsTrue(target.IsStunned);sim.Step(.2f);Assert.IsFalse(target.IsStunned);
        }
        [Test] public void OccupiedLandingChoosesLastFreeTileAndStillPullsRefundsAndWeakens()
        {
            Begin(1);Spawn("blocked-front",source.Side,2,2,new UnitStats(100,0));Start();Hit();Assert.AreEqual(192,target.CurrentHealth);Assert.AreEqual(board.GetCell(2,1),target.CurrentCell);Assert.IsTrue(target.IsBeingPulled);Assert.AreEqual(2,source.Energy);sim.Step(.6f);Assert.IsFalse(target.IsBeingPulled);Assert.IsTrue(target.IsStunned);Assert.AreEqual(5m,(decimal)Call("RuleWeakenedDamage",Clock(target),10m));
        }
        [Test] public void ResetOfThePulledEnemyEndsFocusWithoutPointingAlliesAtItsNewCombatInstance()
        {
            Begin(0);var ally=Spawn("ally",source.Side,3,3,new UnitStats(100,0));Start();Hit();Assert.IsTrue(Badges(ally).Any(s=>s.Effect==RuleEffectId.Focus));target.ResetForCombat();sim.Step(.1f);Assert.IsFalse(Badges(ally).Any(s=>s.Effect==RuleEffectId.Focus));
        }
    }
}
