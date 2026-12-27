using System;
using System.Collections.Generic;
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
    // Full native simulation fixtures for root. The staging harness is separate;
    // these tests have NOT been run in Unity during the import of lote3.
    public sealed class BrolGroveGrowthTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        CombatSimulation sim;
        BattleUnit brol,enemy;
        [SetUp] public void SetUp(){root=new GameObject("brol-grove-growth");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void TearDown(){sim?.Stop();Object.DestroyImmediate(root);}
        static void Value(TrickDefinition a,string key,float value)=>a.Parameters.Single(p=>p.Key==key).Value=value;
        BattleUnit Add(string id,BoardSide side,int x,int y,UnitStats stats)
        {
            var go=new GameObject(id);go.transform.SetParent(root.transform);
            var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;
            Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;
        }
        void Begin(BoardSide side=BoardSide.Blue,int limit=8,float interval=5,bool native=false)
        {
            var d=native?Resources.Load<CharacterDefinition>("MonsterPouch/Characters/arboreo/Character").CreateRuntimeDefinition():EronyaRoster.CreateAll().Single(u=>u.Id=="arboreo");
            Value(d.Tricks[2],"maxTrees",limit);Value(d.Tricks[2],"interval",interval);
            var own=new OwnedUnit(d);for(int i=0;i<3;i++)own.Tricks[i]=true;
            brol=Add(side+"-arboreo",side,2,6,UnitStats.FromDefinition(d,own));
            enemy=Add("passive-enemy",side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,5,0,new UnitStats(1000,0));
            sim=new CombatSimulation(board,713);sim.Begin(root.GetComponentsInChildren<BattleUnit>());
        }
        object Clock(BattleUnit u)=>typeof(CombatSimulation).GetMethod("Clock",Hidden).Invoke(sim,new object[]{u});
        object Call(string name,params object[] args)=>typeof(CombatSimulation).GetMethod(name,Hidden).Invoke(sim,args);
        BattleUnit[] LivingTrees()=>sim.CombatOnlyUnits.Where(t=>t!=null&&t.IsAlive&&t.BaseStats.DefinitionId==BrolReworkDefinition.Tree).ToArray();
        void Defeat(){brol.ApplyDamage(10000);sim.Step(.1f);Assert.AreEqual(1,LivingTrees().Length);Assert.IsFalse(sim.Finished);}
        void BlockCardinal(){foreach(var p in new[]{new Vector2Int(1,6),new Vector2Int(3,6),new Vector2Int(2,5),new Vector2Int(2,7)})Assert.IsTrue(board.TrySetCellBlocked(p.x,p.y,true));}

        [TestCase(BoardSide.Blue,false)] [TestCase(BoardSide.Red,true)]
        public void LastStarContinuesGrowingBeyondBlockedCardinalRing(BoardSide side,bool native)
        {
            Begin(side,native:native);BlockCardinal();Defeat();
            sim.Step(4.9f);Assert.AreEqual(1,LivingTrees().Length);
            sim.Step(.1f);Assert.AreEqual(2,LivingTrees().Length,"Baseline fails: the cardinal-only search silently drops this pulse.");
            Assert.AreEqual(new Vector2Int(2,4),LivingTrees()[1].CurrentCell.Coordinates);
            Assert.IsTrue(LivingTrees().All(t=>t.CurrentHealth==40));
        }
        [Test] public void OccupantsAndReservationsRemainIntactWhenGrowthUsesNextRing()
        {
            Begin();var occupant=Add("neighbor",BoardSide.Red,2,5,new UnitStats(1000,0));
            var traveler=Add("traveler",BoardSide.Red,5,8,new UnitStats(1000,0));
            sim.Begin(root.GetComponentsInChildren<BattleUnit>());
            Assert.IsTrue(board.TryReserveCell(traveler,2,7));
            Assert.IsTrue(board.TrySetCellBlocked(1,6,true));Assert.IsTrue(board.TrySetCellBlocked(3,6,true));
            Defeat();sim.Step(5);
            Assert.AreEqual(2,LivingTrees().Length);Assert.AreSame(occupant,board.GetCell(2,5).OccupiedBy);
            Assert.AreSame(traveler,board.GetCell(2,7).ReservedBy);
            Assert.IsFalse(LivingTrees().Any(t=>t.CurrentCell==board.GetCell(2,5)||t.CurrentCell==board.GetCell(2,7)));
        }
        [Test] public void FullBoardSkipsPulseWithoutDebtAndRetriesAtTheNextRealDeadline()
        {
            Begin();Defeat();foreach(var c in board.GetAllCells().Where(c=>c.OccupiedBy==null))Assert.IsTrue(board.TrySetCellBlocked(c.X,c.Y,true));
            Assert.IsFalse(sim.TryGetBrolGrowthCountdown(brol,out _,out _));sim.Step(5);
            Assert.AreEqual(1,LivingTrees().Length);Assert.IsFalse(sim.DidBrolGroveGrowThisTick(brol));
            Assert.IsTrue(board.TrySetCellBlocked(0,0,false));sim.Step(4.9f);Assert.AreEqual(1,LivingTrees().Length);
            sim.Step(.1f);Assert.AreEqual(2,LivingTrees().Length);Assert.AreEqual(new Vector2Int(0,0),LivingTrees()[1].CurrentCell.Coordinates);
        }
        [Test] public void LimitIncludesExistingDecoyAndSuperAndAllowsOnlyOneReplacementPerPulse()
        {
            Begin(limit:3,interval:.5f);
            Call("SpawnBrolTree",Clock(brol),board.GetCell(0,6),40,true,false);
            Call("SpawnBrolTree",Clock(brol),board.GetCell(0,7),40,false,false);
            brol.ApplyDamage(10000);sim.Step(.1f);Assert.AreEqual(3,LivingTrees().Length);
            sim.Step(1);Assert.AreEqual(3,sim.CombatOnlyUnits.Count);
            LivingTrees()[0].ApplyDamage(10000);sim.Step(.1f);Assert.AreEqual(2,LivingTrees().Length);
            sim.Step(.4f);Assert.AreEqual(3,LivingTrees().Length);Assert.AreEqual(4,sim.CombatOnlyUnits.Count);
            Assert.AreEqual(4,sim.CombatOnlyUnits.Select(t=>t.UnitId).Distinct().Count());
        }
        [Test] public void DuplicateDeathNotificationDoesNotStartParallelGrowthChains()
        {
            Begin();Defeat();Call("BrolAfterDeath",Clock(brol));sim.Step(5);
            Assert.AreEqual(2,LivingTrees().Length);Assert.AreEqual(2,sim.CombatOnlyUnits.Count);
        }
        [Test] public void CountdownTracksSimulationTimeAndSuccessfulZeroThenHidesAtLimitAndFinish()
        {
            Begin(limit:2);Assert.IsFalse(sim.TryGetBrolGrowthCountdown(brol,out _,out _));Defeat();
            Assert.IsTrue(sim.TryGetBrolGrowthCountdown(brol,out float left,out float interval));Assert.AreEqual(5,left,.001f);Assert.AreEqual(5,interval,.001f);
            sim.Step(4.9f);Assert.IsTrue(sim.TryGetBrolGrowthCountdown(brol,out left,out _));Assert.AreEqual(.1f,left,.001f);
            sim.Step(.1f);Assert.IsTrue(sim.DidBrolGroveGrowThisTick(brol));Assert.IsFalse(sim.TryGetBrolGrowthCountdown(brol,out _,out _));
            sim.Step(.1f);Assert.IsFalse(sim.DidBrolGroveGrowThisTick(brol));
            LivingTrees().Last().ApplyDamage(10000);sim.Step(.1f);
            Assert.IsTrue(sim.TryGetBrolGrowthCountdown(brol,out left,out _));Assert.AreEqual(4.8f,left,.001f);
            enemy.ApplyDamage(10000);sim.Step(.1f);Assert.IsTrue(sim.Finished);
            Assert.IsFalse(sim.TryGetBrolGrowthCountdown(brol,out _,out _));Assert.IsFalse(sim.DidBrolGroveGrowThisTick(brol));
        }
        [Test] public void ResetVersionAndNewRoundCancelOldGrowthWithoutMakingPreparationTrees()
        {
            Begin();Defeat();brol.ResetForCombat();sim.Step(5);Assert.AreEqual(1,sim.CombatOnlyUnits.Count);
            Assert.IsFalse(sim.TryGetBrolGrowthCountdown(brol,out _,out _));
            Assert.IsTrue(board.TryOccupyCell(brol,5,8));sim.Begin(new[]{brol,enemy});sim.Step(5);
            Assert.IsEmpty(sim.CombatOnlyUnits);Assert.IsFalse(sim.TryGetBrolGrowthCountdown(brol,out _,out _));
        }
        [Test] public void MovingInCombatNeverCreatesADecoyOrArmsTheDefeatClock()
        {
            Begin();Assert.IsTrue(board.TryRepositionUnit(brol,board.GetCell(4,6)));sim.Step(5);
            Assert.IsEmpty(sim.CombatOnlyUnits);Assert.IsFalse(sim.TryGetBrolGrowthCountdown(brol,out _,out _));
        }
    }
}
