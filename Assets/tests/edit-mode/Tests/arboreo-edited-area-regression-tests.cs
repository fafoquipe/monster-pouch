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
    // Migrated from the retired self-shield/heal kit to the same area's real tree effects.
    public sealed class ArboreoEditedAreaRegressionTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation simulation;BattleUnit caster,enemy,tree;
        [SetUp] public void Setup(){root=new GameObject("brol-tree-edited-area-regression");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){simulation?.Stop();Object.DestroyImmediate(root);}
        object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(simulation)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        BattleUnit Unit(string id,int x,int y,BoardSide side,UnitStats stats)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        void Begin(AbilityAreaDefinition area,int trick,int x,int y)
        {
            var d=EronyaRoster.CreateAll().Single(u=>u.Id=="arboreo");d.Tricks[trick].Area=area;var own=new OwnedUnit(d);own.Tricks[trick]=true;
            caster=Unit("brol",2,6,BoardSide.Blue,UnitStats.FromDefinition(d,own));enemy=Unit("enemy",x,y,BoardSide.Red,new UnitStats(1000,0));
            simulation=new CombatSimulation(board,171);simulation.Begin(new[]{caster,enemy});
        }
        void Plant()
        {typeof(CombatSimulation).GetMethod("SpawnBrolTree",Hidden).Invoke(simulation,new object[]{Actor(caster),board.GetCell(2,4),40,false});tree=simulation.CombatOnlyUnits.Single();}
        static AbilityAreaDefinition Shape(bool diamond)=>diamond?new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=1}:new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3};
        [Test] public void GlobalTreePlanIsReadOnlyAndConsumesEnergyOnlyAtTheNormalCastRelease()
        {
            Begin(Shape(false),0,3,2);int events=0;simulation.AreaEffect+=(u,e,c)=>events++;var before=Actor(caster).GetType().GetField("LockedTarget").GetValue(Actor(caster));caster.AddEnergy(25);
            var args=new[]{Actor(caster),null};var plan=typeof(CombatSimulation).GetMethod("EronyaNaturalisTryPlanCast",Hidden);
            Assert.IsTrue((bool)plan.Invoke(simulation,args));Assert.IsTrue((bool)plan.Invoke(simulation,args));Assert.IsEmpty(simulation.CombatOnlyUnits);Assert.AreEqual(0,events);Assert.AreSame(before,Actor(caster).GetType().GetField("LockedTarget").GetValue(Actor(caster)));
            caster.IsPassiveTrainingTarget=false;for(int i=0;i<20&&simulation.CombatOnlyUnits.Count==0;i++)simulation.Step(.1f);Assert.AreEqual(1,simulation.CombatOnlyUnits.Count);Assert.AreEqual(0,caster.Energy,.001f);Assert.AreEqual(1000,enemy.CurrentHealth);Assert.AreEqual(0,caster.Shield);
        }
        [TestCase(false)] [TestCase(true)] public void TreeBurstUsesTheSharedEditedSquareOrDiamond(bool diamond)
        {
            var area=Shape(diamond);Begin(area,0,3,5);Plant();BoardCell[] footprint=null;simulation.AreaEffect+=(u,e,c)=>{if(e==BrolReworkDefinition.Burst)footprint=c;};tree.ApplyDamage(10000);simulation.Step(.1f);
            Assert.NotNull(footprint);CollectionAssert.AreEquivalent(AbilityAreaResolver.Resolve(area,2,4,6,10),footprint.Select(c=>new AbilityAreaCell(c.X,c.Y)));Assert.AreEqual(diamond?1000:990,enemy.CurrentHealth);Assert.AreEqual(0,caster.Shield);
        }
        [TestCase(false)] [TestCase(true)] public void EmptyEditedBurstHasNoRecipientsOrSelfShield(bool square)
        {
            Begin(square?new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=0}:new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,IncludeCenter=false},0,3,4);Plant();BoardCell[] footprint=null;simulation.AreaEffect+=(u,e,c)=>{if(e==BrolReworkDefinition.Burst)footprint=c;};tree.ApplyDamage(10000);simulation.Step(.1f);Assert.IsEmpty(footprint);Assert.AreEqual(1000,enemy.CurrentHealth);Assert.AreEqual(0,caster.Shield);
        }
        [TestCase(false)] [TestCase(true)] public void EditedPullUsesExactRecipientsAndDoesNotAlterItsInterval(bool include)
        {
            Begin(new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=include?2:1},1,2,2);Plant();var origin=enemy.CurrentCell;simulation.Step(4.9f);Assert.AreSame(origin,enemy.CurrentCell);simulation.Step(.1f);Assert.AreEqual(include,enemy.CurrentCell!=origin);Assert.AreEqual(1000,enemy.CurrentHealth);
        }
        [TestCase(false)] [TestCase(true)] public void MissingOrOriginalTreeAreaRetainsItsDocumentedSquare(bool absent)
        {Begin(absent?null:new AbilityAreaDefinition(),0,3,5);Plant();tree.ApplyDamage(10000);simulation.Step(.1f);Assert.AreEqual(990,enemy.CurrentHealth);}
    }
}
