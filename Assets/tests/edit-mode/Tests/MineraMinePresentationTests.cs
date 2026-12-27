using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class MineraMinePresentationTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit source,enemy;
        [SetUp] public void Setup()
        {
            root=new GameObject("mine-playback");board=root.AddComponent<BoardManager>();board.BuildBoard();
            var d=EronyaRoster.CreateAll().Single(x=>x.Id=="la-minera");d.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="distance",Value=0}};
            source=Spawn("minra",BoardSide.Blue,2,6,UnitStats.FromDefinition(d));
            Spawn("ally",BoardSide.Blue,4,6,new UnitStats(100,0));enemy=Spawn("enemy",BoardSide.Red,2,4,new UnitStats(100,0));
            sim=new CombatSimulation(board,12,0);sim.Begin(root.GetComponentsInChildren<BattleUnit>());
        }
        BattleUnit Spawn(string id,BoardSide side,int x,int y,UnitStats stats)
        {
            var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);
            u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;
        }
        void Plant(BoardCell cell)
        {
            var actor=((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(x=>(BattleUnit)x.GetType().GetField("Unit").GetValue(x)==source);
            typeof(CombatSimulation).GetMethod("PlantMineraMine",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(sim,new[]{actor,cell});
        }
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        [Test] public void MineLedgerDrivesPlantAndExplosionVisualLifetimes()
        {
            int planted=0,exploded=0;var cell=enemy.CurrentCell;
            sim.AreaEffect+=(u,id,cells)=>{if(id=="la-minera-mine-planted"){planted++;Assert.IsTrue(sim.HasActiveMineraMine(source,cell));}if(id=="la-minera-derrumbe"){exploded++;Assert.IsFalse(sim.HasActiveMineraMine(source,cell));}};
            Plant(cell);Plant(cell);Assert.AreEqual(1,planted);sim.Step(.3f);Assert.IsTrue(sim.HasActiveMineraMine(source,cell));
            sim.Step(.1f);Assert.IsFalse(sim.HasActiveMineraMine(source,cell));Assert.AreEqual(1,exploded);
            var view=root.AddComponent<DocumentedBattleEffects>();var handles=typeof(DocumentedBattleEffects).GetMethod("GeotharHasArea",BindingFlags.Instance|BindingFlags.NonPublic);
            Assert.IsTrue((bool)handles.Invoke(view,new object[]{"la-minera-mine-planted"}));Assert.IsTrue((bool)handles.Invoke(view,new object[]{"la-minera-derrumbe"}));
        }
        [Test] public void MineRemainsAfterCasterDeathAndExpiresAtActualFuse()
        {
            var cell=board.GetCell(0,5);Plant(cell);source.ApplyDamage(10000);Assert.IsTrue(sim.HasActiveMineraMine(source,cell));
            sim.Step(4.9f);Assert.IsTrue(sim.HasActiveMineraMine(source,cell));sim.Step(.1f);Assert.IsFalse(sim.HasActiveMineraMine(source,cell));
        }
        [Test] public void MineMarkerCannotSurviveCombatResetOrStop()
        {
            var cell=board.GetCell(0,5);Plant(cell);Assert.IsTrue(sim.HasActiveMineraMine(source,cell));source.ResetForCombat();Assert.IsFalse(sim.HasActiveMineraMine(source,cell));
            // Reset invalidates the old ActorClock. Plant again only after a real new-round Begin.
            sim.Begin(root.GetComponentsInChildren<BattleUnit>());
            Plant(cell);Assert.IsTrue(sim.HasActiveMineraMine(source,cell));sim.Stop();Assert.IsFalse(sim.HasActiveMineraMine(source,cell));
        }
    }
}
