using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class CaelAreaContractTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit caster;
        readonly List<BattleUnit> units=new List<BattleUnit>();
        [SetUp] public void Setup(){root=new GameObject("cael-domain-contract");board=root.AddComponent<BoardManager>();board.BuildBoard();units.Clear();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Unit(string id,int x,int y,BoardSide side,UnitStats stats)
        {
            var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();
            u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));units.Add(u);return u;
        }
        UnitDefinition Definition(AbilityAreaDefinition range=null,AbilityAreaDefinition propagation=null)
        {
            var d=EronyaRoster.CreateAll().Single(u=>u.Id=="cael");d.BaseAbility.RangeArea=range;d.BaseAbility.Area=propagation;
            foreach(var p in d.BaseAbility.Parameters)if(p.Key=="pushCells")p.Value=0;
            return d;
        }
        void Begin(UnitDefinition d,BoardSide side,int x=2,int y=4,bool upgrade=false)
        {
            var owner=new OwnedUnit(d);owner.Tricks[1]=upgrade;
            caster=Unit("cael",x,y,side,UnitStats.FromDefinition(d,owner));
        }
        void Start(){sim=new CombatSimulation(board,261126);sim.Begin(units);}
        object Actor(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>()
            .Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
        object Call(string name,params object[] args)=>typeof(CombatSimulation).GetMethod(name,Hidden).Invoke(sim,args);
        void Cast(){var args=new[]{Actor(caster),null};Assert.IsTrue((bool)typeof(CombatSimulation).GetMethod("EronyaNaturalisTryPlanCast",Hidden).Invoke(sim,args));Call("EronyaNaturalisCaelCast",Actor(caster),args[1]);}
        BoardSide Enemy(BoardSide side)=>side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue;
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void SuperCanHitDiagonalBoundaryWithoutDamagingItsWholeRange(BoardSide side)
        {
            Begin(Definition(),side,0,0);
            var diagonal=Unit("diagonal",3,3,Enemy(side),new UnitStats(1000,0));
            var outside=Unit("outside",4,3,Enemy(side),new UnitStats(1000,0));
            var ally=Unit("ally",1,1,side,new UnitStats(1000,0));Start();
            var locked=Actor(caster).GetType().GetField("LockedTarget").GetValue(Actor(caster));int events=0;sim.AreaEffect+=(u,k,c)=>events++;
            var args=new[]{Actor(caster),null};Assert.IsTrue((bool)typeof(CombatSimulation).GetMethod("EronyaNaturalisTryPlanCast",Hidden).Invoke(sim,args));
            Assert.AreEqual(0,events);Assert.AreSame(locked,Actor(caster).GetType().GetField("LockedTarget").GetValue(Actor(caster)));
            Cast();sim.Step(.1f);Assert.AreEqual(988,diagonal.CurrentHealth);Assert.AreEqual(1000,outside.CurrentHealth);Assert.AreEqual(1000,ally.CurrentHealth);
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void EditedCastRangeControlsPlanningAndRevalidationIndependentlyOfPropagation(BoardSide side)
        {
            var area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=5};
            Begin(Definition(area,new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=0}),side);
            var enemy=Unit("edited-boundary",4,6,Enemy(side),new UnitStats(1000,0));Start();Cast();sim.Step(.1f);Assert.AreEqual(988,enemy.CurrentHealth);
            Assert.IsTrue(enemy.IsRooted); // Single direct hit survives an empty propagation domain.
        }
        [Test] public void EnemyOutsideEditedRangeDoesNotProduceAnEmptyCast()
        {
            Begin(Definition(new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3}),BoardSide.Blue);
            Unit("outside",4,6,BoardSide.Red,new UnitStats(1000,0));Start();var args=new[]{Actor(caster),null};
            Assert.IsFalse((bool)typeof(CombatSimulation).GetMethod("EronyaNaturalisTryPlanCast",Hidden).Invoke(sim,args));
        }
        [Test] public void CasterAndAlliedCellsAreNeverOffensiveTargets()
        {
            Begin(Definition(),BoardSide.Blue);Unit("ally",3,5,BoardSide.Blue,new UnitStats(1000,0));Start();
            var args=new[]{Actor(caster),null};Assert.IsFalse((bool)typeof(CombatSimulation).GetMethod("EronyaNaturalisTryPlanCast",Hidden).Invoke(sim,args));
        }
        [TestCase(false,false,false)] [TestCase(true,false,true)] [TestCase(true,true,false)]
        public void PropagationUsesTheAuthoredBaseAndPurchasedUpgradeMasks(bool upgrade,bool explicitDiamond,bool expected)
        {
            var d=Definition(null,new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3});
            if(explicitDiamond)d.Tricks[1].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=1};
            Begin(d,BoardSide.Blue,0,0,upgrade);Unit("first",1,1,BoardSide.Red,new UnitStats(1000,0));
            var diagonal=Unit("diagonal",3,3,BoardSide.Red,new UnitStats(1000,0));Start();Cast();sim.Step(.6f);
            Assert.AreEqual(expected,diagonal.IsRooted);Assert.AreEqual(1000,diagonal.CurrentHealth);
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void RootPropagationVisitsDiagonalAndCardinalRecipientsOnlyOncePerChain(BoardSide side)
        {
            var d=Definition();foreach(var p in d.BaseAbility.Parameters){if(p.Key=="propagationTargets")p.Value=10;if(p.Key=="rootDuration")p.Value=0.2f;}
            Begin(d,side,0,0);
            var first=Unit("first",1,1,Enemy(side),new UnitStats(1000,0));
            var diagonal=Unit("diagonal",2,2,Enemy(side),new UnitStats(1000,0));
            var cardinal=Unit("cardinal",3,2,Enemy(side),new UnitStats(1000,0));
            var ally=Unit("ally",2,1,side,new UnitStats(1000,0));
            var outside=Unit("outside",5,5,Enemy(side),new UnitStats(1000,0));Start();
            var hits=new Dictionary<BattleUnit,int>();sim.AreaEffect+=(u,k,c)=>{if(u!=caster||k!=CaelAreaGeometry.Main)return;foreach(var target in units.Where(t=>t.Side!=side&&c.Contains(t.CurrentCell))){hits.TryGetValue(target,out int n);hits[target]=n+1;}};
            Cast();for(int i=0;i<30;i++)sim.Step(.1f);
            Assert.AreEqual(1,hits[first]);Assert.AreEqual(1,hits[diagonal]);Assert.AreEqual(1,hits[cardinal]);
            Assert.IsFalse(hits.ContainsKey(outside));Assert.IsFalse(ally.IsRooted);Assert.AreEqual(1000,diagonal.CurrentHealth);Assert.AreEqual(1000,cardinal.CurrentHealth);
        }
        [Test] public void RangeSnapshotIsCopiedAndNeverAliasesPropagation()
        {
            var d=Definition(new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=7},new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3});
            var saved=UnitAbilityOwnership.ForCombat(d);var stats=UnitStats.FromDefinition(d);
            d.BaseAbility.RangeArea.SquareSize=1;Assert.AreEqual(7,saved.BaseAbility.RangeArea.SquareSize);Assert.AreEqual(7,stats.RangeAreaFor(CaelAreaGeometry.Main).SquareSize);
            var returned=stats.RangeAreaFor(CaelAreaGeometry.Main);returned.SquareSize=9;Assert.AreEqual(7,stats.RangeAreaFor(CaelAreaGeometry.Main).SquareSize);Assert.AreEqual(3,stats.AreaFor(CaelAreaGeometry.Main).SquareSize);
        }
    }
}
