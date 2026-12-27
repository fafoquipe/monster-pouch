using System;
using System.Collections.Generic;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    // Uses Wudo's actual runtime doll definition, with passive opponents so only
    // target death / retarget / movement timing can change the observed route.
    public sealed class WudoOrthogonalRetargetTests
    {
        GameObject root;
        BoardManager board;
        CombatSimulation sim;
        BattleUnit doll;
        readonly List<BoardCell> departures = new List<BoardCell>();
        readonly List<BoardCell> destinations = new List<BoardCell>();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [SetUp] public void Setup()
        {
            root = new GameObject("wudo-orthogonal-retarget");
            board = root.AddComponent<BoardManager>(); board.BuildBoard();
            departures.Clear(); destinations.Clear();
        }
        [TearDown] public void Cleanup() { sim?.Stop(); Object.DestroyImmediate(root); }
        static int Y(BoardSide side, int y) => side == BoardSide.Blue ? y : 9-y;
        static BoardSide Other(BoardSide side) => side == BoardSide.Blue ? BoardSide.Red : BoardSide.Blue;
        BattleUnit Put(string id, UnitDefinition definition, BoardSide side, int x, int y, bool passive = false)
        {
            var go = new GameObject(id); go.transform.SetParent(root.transform);
            var unit = go.AddComponent<WhelpUnit>();
            unit.Initialize(id, side, UnitStats.FromDefinition(definition), definition.Id == "dummy");
            unit.IsPassiveTrainingTarget = passive;
            Assert.IsTrue(board.TryOccupyCell(unit, x, y)); return unit;
        }
        BattleUnit Doll(BoardSide side, int x, int y)
        {
            var owner = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/kayon/Character");
            Assert.NotNull(owner);
            var definition = WudoReworkDefinition.CreateDoll(UnitStats.FromDefinition(owner.CreateRuntimeDefinition()));
            Assert.AreEqual(.8f, definition.MoveInterval, .001f);
            Assert.AreEqual(5, definition.IQSpeed);
            return Put("wudo-doll", definition, side, x, y);
        }
        BattleUnit Enemy(string id, BoardSide side, int x, int y) => Put(id, new UnitDefinition
        {
            Id = id, UsesDocumentedRules = true, MaxHealth = 1000, Damage = 0,
            AttackRange = 1, AttackInterval = 100, MoveInterval = .8f, IQSpeed = 5
        }, Other(side), x, y, true);
        void Begin(params BattleUnit[] units)
        {
            sim = new CombatSimulation(board); sim.Begin(units);
            sim.Moved += (unit, from, to) =>
            {
                if (unit != doll) return;
                Assert.AreSame(from, unit.CurrentCell, "Departure must not occupy its destination early.");
                Assert.AreSame(unit, from.OccupiedBy);
                Assert.AreSame(to, unit.ReservedCell); Assert.AreSame(unit, to.ReservedBy);
                Assert.IsNull(to.OccupiedBy);
                Assert.AreEqual(1, CombatTargetSelector.ManhattanDistance(from, to), "Every ordinary step is orthogonal.");
                if (destinations.Count > 0) Assert.AreSame(destinations[destinations.Count-1], from, "Successive steps must meet at their reached cell.");
                departures.Add(from); destinations.Add(to);
            };
        }
        object Clock() => typeof(CombatSimulation).GetMethod("Clock", Private).Invoke(sim, new object[] { doll });
        object Call(string name, params object[] values)
        {
            var method = typeof(CombatSimulation).GetMethod(name, Private);
            Assert.NotNull(method, name);
            var parameters = method.GetParameters(); var args = new object[parameters.Length];
            for (int i=0; i<args.Length; i++) args[i] = i<values.Length ? values[i] : parameters[i].DefaultValue;
            return method.Invoke(sim, args);
        }
        void CheckReservations()
        {
            int count=0;
            foreach (var cell in board.GetAllCells())
                if (ReferenceEquals(cell.ReservedBy, doll)) { count++; Assert.AreSame(cell, doll.ReservedCell); }
            Assert.AreEqual(doll.ReservedCell == null ? 0 : 1, count);
            Assert.AreSame(doll, doll.CurrentCell.OccupiedBy);
        }

        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void DeathDuringBackwardStepKeepsItsReservedArrivalThenReplansToNearest(BoardSide side)
        {
            doll = Doll(side, 2, Y(side,6));
            var original = Enemy("original", side, 2, Y(side,9));
            var nearest = Enemy("nearest", side, 0, Y(side,0));
            var far = Enemy("far", side, 5, Y(side,0));
            Begin(doll, original, nearest, far); sim.Step(.1f);
            var origin=doll.CurrentCell; var destination=doll.ReservedCell;
            Assert.AreSame(board.GetCell(2,Y(side,7)), destination, "Start with a backward step.");
            Assert.IsTrue(board.TryRepositionUnit(nearest, board.GetCell(0,Y(side,5))));
            original.ApplyDamage(original.CurrentHealth); sim.Step(.1f);
            Assert.AreSame(origin,doll.CurrentCell); Assert.AreSame(destination,doll.ReservedCell);
            Assert.AreSame(nearest,sim.CurrentTarget(doll)); CheckReservations();
            sim.Step(.6f); Assert.AreSame(origin,doll.CurrentCell); Assert.AreSame(destination,doll.ReservedCell);
            sim.Step(.1f); Assert.AreSame(destination,doll.CurrentCell);
            for(int i=0;i<24;i++) { sim.Step(.1f); CheckReservations(); }
            Assert.Greater(destinations.Count,1);
            Assert.AreSame(nearest,sim.CurrentTarget(doll));
        }

        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void OneCoarseUpdateEmitsAContinuousSequenceOfIndividualOrthogonalSteps(BoardSide side)
        {
            doll=Doll(side,2,Y(side,8)); var target=Enemy("target",side,0,Y(side,0));
            Begin(doll,target); sim.Step(2f);
            Assert.GreaterOrEqual(destinations.Count,3,"A single simulation update can emit several Moved events before rendering.");
            Assert.AreSame(destinations[destinations.Count-2],doll.CurrentCell);
            Assert.AreSame(destinations[destinations.Count-1],doll.ReservedCell); CheckReservations();
        }

        [TestCase(BoardSide.Blue, false)] [TestCase(BoardSide.Red, false)]
        [TestCase(BoardSide.Blue, true)] [TestCase(BoardSide.Red, true)]
        public void LegacyControlCancelsArrivalAndReplansFromTheOccupiedOrigin(BoardSide side, bool rootControl)
        {
            doll=Doll(side,2,Y(side,8)); var target=Enemy("target",side,0,Y(side,0));
            Begin(doll,target); sim.Step(.3f);
            var origin=doll.CurrentCell;
            Assert.NotNull(doll.ReservedCell);
            var abandoned=doll.ReservedCell;
            if(rootControl)
            {
                Clock().GetType().GetField("RootUntil").SetValue(Clock(),13);
                doll.IsRooted=true;
            }
            else Call("Stun",Clock(),10);
            sim.Step(.6f); Assert.IsTrue(rootControl ? doll.IsRooted : doll.IsStunned);
            Assert.AreSame(origin,doll.CurrentCell,"Control must cancel the active step instead of committing occupancy while presentation is frozen.");
            Assert.IsNull(doll.ReservedCell); Assert.IsNull(abandoned.ReservedBy); CheckReservations();
            // The cancelled segment never reached its destination. Start a fresh
            // continuity chain at the occupied origin when control expires.
            departures.Clear(); destinations.Clear(); sim.Step(.5f);
            Assert.IsFalse(rootControl ? doll.IsRooted : doll.IsStunned);
            Assert.Greater(destinations.Count,0); Assert.AreSame(origin,departures[0]);
            Assert.AreSame(origin,doll.CurrentCell); CheckReservations();
        }
    }
}
