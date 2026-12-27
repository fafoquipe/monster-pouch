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
    public sealed class PombuSheetDiscrepancyTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit source,target;UnitDefinition definition;OwnedUnit owned;
        [SetUp] public void Setup(){root=new GameObject("pombu-sheet-contract");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values)
        {var m=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);Assert.NotNull(m,name);var p=m.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return m.Invoke(sim,args);}
        int Tick=>(int)typeof(CombatSimulation).GetField("tick",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim);
        int Field(BattleUnit u,string name)=>(int)Clock(u).GetType().GetField(name).GetValue(Clock(u));
        void Begin(bool sweep=false,bool charge=false,bool extraStun=false,bool mixed=false,bool near=false)
        {
            definition=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/popow/Character").CreateRuntimeDefinition();
            definition.AttackWindup=.1f;definition.AttackHold=definition.AttackRecovery=0;owned=new OwnedUnit(definition);owned.Tricks[0]=extraStun;owned.Tricks[1]=sweep;owned.Tricks[2]=charge;
            source=Spawn("pombu",BoardSide.Blue,2,7,UnitStats.FromDefinition(definition,owned));target=Spawn("target",BoardSide.Red,2,near?6:1,new UnitStats(100,0));
            if(mixed){var d=EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero");Spawn("registered-eronya",BoardSide.Blue,5,8,UnitStats.FromDefinition(d));}
        }
        void Start(){sim=new CombatSimulation(board,20,0);sim.Begin(root.GetComponentsInChildren<BattleUnit>());}
        void Basic(){Call("QueueBasicAttack",Clock(source),target);sim.Step(.1f);}
        void Cast(){source.AddEnergy(30);Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(source),target));}
        void Flush()=>Call("EronyaFlushPackets");
        [Test] public void CanonicalAndSavedResourceMountTheSameEditableMechanicsAndStableProgressIds()
        {
            Begin();var canonical=DocumentedRoster.CreatePopow();Assert.AreEqual("Pombú",canonical.DisplayName);Assert.AreEqual(135,canonical.MaxHealth);Assert.AreEqual(4,canonical.Damage);Assert.AreEqual(30,canonical.EnergyMax);
            CollectionAssert.AreEqual(new[]{"popow-dash-stun","popow-sweep","popow-dash-charge"},definition.Tricks.Select(x=>x.Id));
            foreach(var d in new[]{canonical,definition}){Assert.AreEqual(3,AbilityBalance.Value(d.BaseAbility,"damage",0));Assert.AreEqual(2.5f,AbilityBalance.Value(d.BaseAbility,"duration",0));Assert.AreEqual(5.5f,AbilityBalance.Value(d.Tricks[0],"duration",0));Assert.AreEqual(5,AbilityBalance.Value(d.Tricks[1],"damage",0));Assert.AreEqual(1,AbilityBalance.Value(d.Tricks[1],"duration",0));Assert.AreEqual(4,AbilityBalance.Value(d.Tricks[2],"healPerEnemy",0));}
            foreach(bool es in new[]{true,false}){string sweep=AbilitySummaryDescriptions.Describe(definition.Tricks[1],definition,es),charge=AbilitySummaryDescriptions.Describe(definition.Tricks[2],definition,es);Assert.IsTrue(sweep.Contains("5"),sweep);Assert.IsTrue(charge.Contains("4"),charge);Assert.IsTrue(charge.IndexOf(es?"deja de aturdir":"no longer stuns",StringComparison.OrdinalIgnoreCase)>=0,charge);Assert.IsFalse((sweep+charge).Contains("{"));}
            Assert.IsTrue(AbilityAreaCatalog.Supports("popow-sweep"));Assert.AreEqual(3,CombatSimulation.SweepCellsForSides(new Vector2Int(2,7),new Vector2Int(2,6),2).Count);Assert.AreEqual(5,CombatSimulation.SweepCellsForSides(new Vector2Int(2,7),new Vector2Int(2,6),4).Count);
        }
        [TestCase(false)] [TestCase(true)] public void ThirdActualBasicHitsThePrimaryAndTwoLateralTilesForFiveAndStunsOneSecond(bool mixed)
        {
            Begin(sweep:true,mixed:mixed,near:true);var left=Spawn("left",BoardSide.Red,1,6,new UnitStats(100,0));var right=Spawn("right",BoardSide.Red,3,6,new UnitStats(100,0));var behind=Spawn("behind",BoardSide.Red,2,8,new UnitStats(100,0));Start();Basic();Basic();Assert.AreEqual(92,target.CurrentHealth);Assert.AreEqual(100,left.CurrentHealth);Basic();Assert.AreEqual(87,target.CurrentHealth);Assert.AreEqual(95,left.CurrentHealth);Assert.AreEqual(95,right.CurrentHealth);Assert.AreEqual(100,behind.CurrentHealth);Assert.AreEqual(10,Field(left,"StunUntil")-Tick);sim.Step(1.1f);Assert.IsFalse(left.IsStunned);
        }
        [TestCase(false,2.5f)] [TestCase(true,5.5f)] public void RealDashDamagesEachContactOnceAndUsesTheConfiguredAbsoluteStun(bool extraStun,float seconds)
        {
            Begin(extraStun:extraStun);var middle=Spawn("middle",BoardSide.Red,2,5,new UnitStats(100,0));Start();Cast();for(int i=0;i<20&&Field(target,"StunUntil")<=Tick;i++)sim.Step(.1f);Assert.AreEqual((int)Math.Round(seconds/.1f),Field(target,"StunUntil")-Tick);sim.Step(.5f);Assert.AreEqual(97,target.CurrentHealth);Assert.AreEqual(97,middle.CurrentHealth);Assert.AreEqual(2,source.Energy);Assert.IsTrue(target.IsStunned);sim.Step(.4f);Assert.AreEqual(97,target.CurrentHealth);Assert.AreEqual(97,middle.CurrentHealth);
        }
        [TestCase(false)] [TestCase(true)] public void RestorativeDashReplacesAllDashStunHealsPerUniqueVictimAndBuffsOnlyTheNextBasic(bool mixed)
        {
            Begin(charge:true,mixed:mixed);var middle=Spawn("middle",BoardSide.Red,2,5,new UnitStats(100,0));Start();Call("DirectDamage",Clock(target),Clock(source),20);Flush();Assert.AreEqual(115,source.CurrentHealth);Cast();sim.Step(1.3f);Assert.AreEqual(97,target.CurrentHealth);Assert.AreEqual(97,middle.CurrentHealth);Assert.AreEqual(123,source.CurrentHealth);Assert.AreEqual(6,Field(source,"NextBasicBonus"));Assert.IsFalse(target.IsStunned);Assert.IsFalse(middle.IsStunned);Assert.AreEqual(2,source.Energy);Basic();Assert.AreEqual(87,target.CurrentHealth);Assert.AreEqual(0,Field(source,"NextBasicBonus"));Basic();Assert.AreEqual(83,target.CurrentHealth);
        }
        [Test] public void DesignerValuesForSweepDamageAndDashHealingSurviveRuntimeConstruction()
        {
            var d=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/popow/Character").CreateRuntimeDefinition();d.Tricks[1].Parameters.Single(p=>p.Key=="damage").Value=9;d.Tricks[2].Parameters.Single(p=>p.Key=="healPerEnemy").Value=7;PombuSheetDefinition.Apply(d);Assert.AreEqual(9,AbilityBalance.Value(d.Tricks[1],"damage",0));Assert.AreEqual(7,AbilityBalance.Value(d.Tricks[2],"healPerEnemy",0));
        }
    }
}
