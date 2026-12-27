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
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class MinraTinaDeploymentTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        CombatSimulation simulation;

        [SetUp] public void Setup()
        {
            root = new GameObject("minra-tina-deployment");
            board = root.AddComponent<BoardManager>();
            board.BuildBoard();
        }

        [TearDown] public void Cleanup()
        {
            simulation?.Stop();
            Object.DestroyImmediate(root);
        }

        BattleUnit Spawn(string id, BoardSide side, int x, int y, UnitStats stats)
        {
            var go = new GameObject(id);
            go.transform.SetParent(root.transform);
            var unit = go.AddComponent<WhelpUnit>();
            unit.Initialize(id, side, stats);
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(unit, true);
            Assert.IsTrue(board.TryOccupyCell(unit, x, y));
            return unit;
        }

        object Actor(BattleUnit unit) =>
            ((IEnumerable)typeof(CombatSimulation).GetField("actors", Hidden).GetValue(simulation))
                .Cast<object>().Single(a => (BattleUnit)a.GetType().GetField("Unit").GetValue(a) == unit);

        void Begin(params BattleUnit[] units)
        {
            simulation = new CombatSimulation(board, 12, 1.5f);
            simulation.Begin(units);
        }

        [Test] public void MinraEntersBeforeTravellingFiveCellsAndEmergesBeforeActing()
        {
            var definition = EronyaRoster.CreateAll().Single(d => d.Id == "la-minera");
            var minra = Spawn("minra", BoardSide.Blue, 2, 8, UnitStats.FromDefinition(definition));
            var enemy = Spawn("enemy", BoardSide.Red, 5, 0, new UnitStats(1000, 0));
            Begin(minra, enemy);
            Assert.IsFalse(minra.IsUnderground);
            Assert.Greater(minra.BurrowEntryRemaining, 0);
            simulation.Step(.1f);
            Assert.IsFalse(minra.IsUnderground);
            Assert.AreEqual(8, minra.CurrentCell.Y);
            simulation.Step(.1f);
            Assert.IsTrue(minra.IsUnderground);
            simulation.Step(3.6f);
            Assert.AreEqual(2, minra.CurrentCell.X);
            Assert.AreEqual(3, minra.CurrentCell.Y);
            Assert.IsFalse(minra.IsUnderground);
            Assert.AreEqual(0, minra.BurrowEntryRemaining);
            Assert.AreEqual(0, minra.BurrowExitRemaining);
            Assert.AreEqual(1000, enemy.CurrentHealth);
        }

        [Test] public void StoppingMinrasTunnelClearsAllTransitionClocks()
        {
            var definition = EronyaRoster.CreateAll().Single(d => d.Id == "la-minera");
            var minra = Spawn("minra", BoardSide.Blue, 2, 8, UnitStats.FromDefinition(definition));
            var enemy = Spawn("enemy", BoardSide.Red, 5, 0, new UnitStats(1000, 0));
            Begin(minra, enemy);
            simulation.Step(.5f);
            Assert.IsTrue(minra.IsUnderground);
            simulation.Stop();
            Assert.IsFalse(minra.IsUnderground);
            Assert.AreEqual(0, minra.BurrowEntryRemaining);
            Assert.AreEqual(0, minra.BurrowExitRemaining);
            Assert.AreEqual(0, minra.UndergroundRemaining);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void AdjacentTinaHopsBeforeApplyingOneImpactOrCancelsOnStun(bool stun)
        {
            var definition = EronyaRoster.CreateAll().Single(d => d.Id == "titanica");
            var tina = Spawn("tina", BoardSide.Blue, 2, 7, UnitStats.FromDefinition(definition));
            var enemy = Spawn("enemy", BoardSide.Red, 2, 6, new UnitStats(1000, 0));
            Begin(tina, enemy);
            var movements = new List<CombatDisplacementSnapshot>();
            simulation.Displaced += movements.Add;
            typeof(CombatSimulation).GetMethod("ReleaseTinaCharge", Hidden)
                .Invoke(simulation, new[] { Actor(tina), Actor(enemy) });
            Assert.AreEqual(1, movements.Count);
            Assert.AreEqual(CombatDisplacementKind.Charge, movements[0].Kind);
            Assert.AreEqual(movements[0].From, movements[0].To);
            Assert.Greater(movements[0].EndTick, movements[0].StartTick);
            Assert.AreEqual(1000, enemy.CurrentHealth);
            Assert.IsFalse(tina.IsFlying);
            Assert.IsFalse(tina.IsProtectedDuringJump);
            if (stun)
            {
                Actor(tina).GetType().GetField("StunUntil").SetValue(Actor(tina), 5);
                typeof(BattleUnit).GetProperty("IsStunned").SetValue(tina, true);
            }
            simulation.Step(.5f);
            Assert.AreEqual(1000,enemy.CurrentHealth,"The impact waits for the high jump to land.");
            simulation.Step(.1f);
            Assert.AreEqual(stun ? 1000 : 800, enemy.CurrentHealth);
            simulation.Step(.5f);
            Assert.AreEqual(stun ? 1000 : 800, enemy.CurrentHealth);
        }
    }
}
