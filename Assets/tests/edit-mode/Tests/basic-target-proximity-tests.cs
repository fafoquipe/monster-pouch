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
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class BasicTargetProximityTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        CombatSimulation sim;
        static int Y(BoardSide side, int y) => side == BoardSide.Blue ? y : 9 - y;
        static BoardSide Other(BoardSide side) => side == BoardSide.Blue ? BoardSide.Red : BoardSide.Blue;

        [SetUp] public void Setup()
        {
            root = new GameObject("basic-target-proximity");
            board = root.AddComponent<BoardManager>(); board.BuildBoard();
        }
        [TearDown] public void Cleanup() { sim?.Stop(); Object.DestroyImmediate(root); }

        // 0 = original scheduler; 1 = documented legacy; 2 = Eronya scheduler.
        static UnitDefinition Basic(int engine, int range = 1) => new UnitDefinition
        {
            Id = engine == 2 ? "cael" : "basic-proximity-fixture", UsesDocumentedRules = engine != 0,
            Ruleset = engine == 2 ? CombatRuleset.Eronya : CombatRuleset.Legacy, EnergyMax = 25,
            MaxHealth = 1000, Damage = 10, AttackRange = range, AttackInterval = .8f,
            AttackWindup = .1f, AttackHold = 0, AttackRecovery = 0, MoveInterval = .2f,
            IQSpeed = 10, ProjectileSpeed = 100
        };
        BattleUnit Unit(string name, BoardSide side, int x, int y, UnitDefinition definition = null, bool summon = false)
        {
            var go = new GameObject(name); go.transform.SetParent(root.transform);
            var unit = go.AddComponent<MonsterUnit>();
            unit.Initialize(name, side, UnitStats.FromDefinition(definition ?? Basic(0)), summon);
            Assert.IsTrue(board.TryOccupyCell(unit, x, y)); return unit;
        }
        void Begin(BattleUnit actor, params BattleUnit[] others)
        {
            sim = new CombatSimulation(board); sim.Begin(new[] { actor }.Concat(others).ToArray());
            foreach (var unit in others) unit.IsPassiveTrainingTarget = true;
        }
        object Clock(BattleUnit unit) => typeof(CombatSimulation).GetMethod("Clock", Private).Invoke(sim, new object[] { unit });
        void Field(BattleUnit unit, string key, object value)
        { var actor = Clock(unit); actor.GetType().GetField(key).SetValue(actor, value); }
        CombatTargetSelection Select(BattleUnit unit, params BattleUnit[] enemies) =>
            (CombatTargetSelection)typeof(CombatSimulation).GetMethod("SelectBasicAction", Private)
                .Invoke(sim, new object[] { Clock(unit), enemies });
        CombatMovementStep Incoming(BattleUnit unit, BoardCell destination, int arrivalTick)
        {
            Assert.IsTrue(board.TryReserveCell(unit, destination));
            var step = new CombatMovementStep(unit, arrivalTick);
            Field(unit, "MovementStep", step); Field(unit, "NextMove", arrivalTick); return step;
        }
        void TickUntil(Func<bool> condition, int max = 20)
        { for (int i = 0; i < max && !condition(); i++) sim.Step(.1f); Assert.IsTrue(condition()); }

        [Test]
        public void BothSchedulersReplaceFarInRangeLockBeforeTheNextBasic(
            [Values(0, 1, 2)] int engine, [Values(BoardSide.Blue, BoardSide.Red)] BoardSide side,
            [Values(false, true)] bool summonedNearEnemy)
        {
            var actor = Unit("attacker", side, 2, Y(side, 8), Basic(engine, 6));
            var far = Unit("cael-far", Other(side), 2, Y(side, 4));
            var near = Unit("brol-near", Other(side), 2, Y(side, 7), summon: summonedNearEnemy);
            Begin(actor, far, near);
            Field(actor, "LockedTarget", far); Field(actor, "TargetResetVersion", far.CombatResetVersion);
            Field(actor, "TargetWasInRange", true);
            BattleUnit attacked = null;
            sim.Attacked += (source, target, _) => { if (source == actor) attacked = target; };
            sim.Step(.1f);
            Assert.AreSame(near, sim.CurrentTarget(actor)); Assert.AreSame(near, attacked);
            TickUntil(() => near.CurrentHealth < 1000);
            Assert.AreEqual(1000, far.CurrentHealth);
        }

        [TestCase("cael", BoardSide.Blue)] [TestCase("cael", BoardSide.Red)]
        [TestCase("veldor", BoardSide.Blue)] [TestCase("veldor", BoardSide.Red)]
        public void RealCaelAndVeldorBasicsHitBrolInFrontInsteadOfDistantCael(string id, BoardSide side)
        {
            UnitDefinition Definition(string key)
            {
                key = key == "veldor" ? "guarda-veterano" : key == "brol" ? "arboreo" : key;
                var asset = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/" + key + "/Character");
                Assert.IsNotNull(asset, key); return asset.CreateRuntimeDefinition();
            }
            var actor = Unit("attacker-" + id, side, 2, Y(side, 8), Definition(id));
            var near = Unit("brol-front", Other(side), 2, Y(side, 7), Definition("brol"));
            var far = Unit("cael-far", Other(side), 2, Y(side, 4), Definition("cael"));
            Begin(actor, far, near);
            Field(actor, "LockedTarget", far); Field(actor, "TargetResetVersion", far.CombatResetVersion);
            BattleUnit attacked = null;
            sim.Attacked += (source, target, _) => { if (source == actor && attacked == null) attacked = target; };
            TickUntil(() => attacked != null);
            Assert.AreSame(near, attacked); Assert.AreSame(near, sim.CurrentTarget(actor));
        }

        [Test]
        public void EnteringReservationWinsSelectionButWaitsForActualArrival(
            [Values(0, 1, 2)] int engine, [Values(BoardSide.Blue, BoardSide.Red)] BoardSide side,
            [Values(1, 3)] int range)
        {
            var actor = Unit("actor", side, 2, Y(side, 8), Basic(engine, range));
            var incoming = Unit("incoming", Other(side), 2, Y(side, 7 - range));
            // Other enemy is farther from the projected destination but closer than the origin.
            var other = Unit("other", Other(side), 3, Y(side, 8 - range));
            Begin(actor, other, incoming);
            var origin = incoming.CurrentCell; var destination = board.GetCell(2, Y(side, 8 - range));
            Incoming(incoming, destination, 5);
            var selected = Select(actor, other, incoming);
            Assert.AreSame(incoming, selected.Target);
            Assert.AreEqual(CombatTargetSelectionStatus.WaitingForArrival, selected.Status);
            Assert.IsNull(selected.NextCell);
            int launches = 0, moves = 0;
            sim.Attacked += (source, target, _) => { if (source == actor) { launches++; Assert.AreSame(incoming, target); } };
            sim.Moved += (source, _, __) => { if (source == actor) moves++; };
            sim.Step(.4f);
            Assert.AreEqual(0, launches); Assert.AreEqual(0, moves); Assert.IsNull(actor.ReservedCell);
            Assert.AreSame(incoming, sim.CurrentTarget(actor)); Assert.AreSame(origin, incoming.CurrentCell);
            Assert.IsNull(destination.OccupiedBy); Assert.AreEqual(1000, incoming.CurrentHealth);
            sim.Step(.1f);
            Assert.AreSame(destination, incoming.CurrentCell); Assert.AreSame(incoming, destination.OccupiedBy);
            TickUntil(() => launches > 0);
            TickUntil(() => incoming.CurrentHealth < 1000);
            Assert.AreEqual(0, moves); Assert.AreEqual(1000, other.CurrentHealth);
        }

        [Test]
        public void CancelledDeadOrDivertedIncomingTargetReleasesTheWait(
            [Values(0, 1, 2)] int engine, [Values(BoardSide.Blue, BoardSide.Red)] BoardSide side,
            [Values("cancel", "death", "divert")] string invalidation)
        {
            var actor = Unit("actor", side, 2, Y(side, 8), Basic(engine));
            var incoming = Unit("incoming", Other(side), 2, Y(side, 6));
            var other = Unit("other", Other(side), 3, Y(side, 7));
            Begin(actor, incoming, other);
            Incoming(incoming, board.GetCell(2, Y(side, 7)), 8);
            sim.Step(.1f); Assert.AreSame(incoming, sim.CurrentTarget(actor)); Assert.IsNull(actor.ReservedCell);
            if (invalidation == "death") incoming.ApplyDamage(10000);
            else
            {
                Assert.IsTrue(board.CancelReservation(incoming));
                if (invalidation == "divert") Incoming(incoming, board.GetCell(2, Y(side, 5)), 8);
            }
            int hits = 0; sim.Attacked += (source, target, _) => { if (source == actor && target == other) hits++; };
            TickUntil(() => hits > 0);
            Assert.AreSame(other, sim.CurrentTarget(actor));
            Assert.IsNull(actor.ReservedCell, "No stale wait or unnecessary departure.");
        }

        [Test]
        public void AReservationWithoutALiveStepCannotAttractOrFreezeBasics(
            [Values(0, 1, 2)] int engine, [Values(BoardSide.Blue, BoardSide.Red)] BoardSide side)
        {
            var actor = Unit("actor", side, 2, Y(side, 8), Basic(engine));
            var stale = Unit("stale", Other(side), 2, Y(side, 6));
            var valid = Unit("valid", Other(side), 3, Y(side, 7));
            Begin(actor, stale, valid); Assert.IsTrue(board.TryReserveCell(stale, board.GetCell(2, Y(side, 7))));
            Assert.AreSame(valid, Select(actor, stale, valid).Target);
            BattleUnit attacked = null; sim.Attacked += (s, t, _) => { if (s == actor) attacked = t; };
            sim.Step(.1f); Assert.AreSame(valid, attacked);
        }

        [Test]
        public void ExplicitTauntAndFocusKeepTheirFartherTarget(
            [Values(1, 2)] int engine, [Values("taunt", "focus")] string forced)
        {
            var actor = Unit("actor", BoardSide.Blue, 2, 8, Basic(engine, 6));
            var far = Unit("far", BoardSide.Red, 2, 4);
            var near = Unit("near", BoardSide.Red, 2, 7);
            Begin(actor, far, near);
            Field(actor, "LockedTarget", far); Field(actor, "TargetResetVersion", far.CombatResetVersion);
            if (forced == "taunt")
            { Field(actor, "TauntTarget", far); Field(actor, "TaunterResetVersion", far.CombatResetVersion); Field(actor, "TauntUntil", 30); }
            else
            { Field(actor, "FocusTarget", far); Field(actor, "FocusTargetVersion", far.CombatResetVersion); Field(actor, "FocusUntil", 30); }
            Assert.AreSame(far, Select(actor, near, far).Target);
            sim.Step(.1f); Assert.AreSame(far, sim.CurrentTarget(actor));
        }

        [Test]
        public void AlreadyReleasedProjectileKeepsItsOriginalTarget(
            [Values(0, 1, 2)] int engine)
        {
            var definition = Basic(engine, 6); definition.ProjectileSpeed = 2;
            var actor = Unit("actor", BoardSide.Blue, 2, 8, definition);
            var original = Unit("original", BoardSide.Red, 2, 5);
            var nearerLater = Unit("later", BoardSide.Red, 5, 2);
            Begin(actor, original, nearerLater);
            sim.Step(.2f); // Windup .1 releases at tick 2; flight remains in progress.
            Assert.AreEqual(1000, original.CurrentHealth);
            Assert.IsTrue(board.TryRepositionUnit(nearerLater, board.GetCell(2, 7)));
            var hits = new List<BattleUnit>(); sim.Impacted += (source, target, _) => { if (source == actor) hits.Add(target); };
            TickUntil(() => hits.Contains(original), 25);
            Assert.AreEqual(990, original.CurrentHealth, "The original flight lands once despite a nearer basic target.");
        }

        [Test]
        public void NearerEnemyWinsInEveryQuadrantDespiteBoardValueIqAndHealth(
            [Values(0, 1, 2, 3)] int quadrant, [Values(TargetPolicy.NearestReachable, TargetPolicy.LowestHealth,
                TargetPolicy.FarthestReachable, TargetPolicy.MostMissingHealth)] TargetPolicy policy)
        {
            int x = quadrant % 2 == 0 ? 0 : 5, y = quadrant < 2 ? 0 : 9;
            int dx = x == 0 ? 1 : -1, dy = y == 0 ? 1 : -1;
            var definition = Basic(0, 6); definition.TargetPolicy = policy;
            var actor = Unit("actor", BoardSide.Blue, x, y, definition);
            var nearDefinition = Basic(0); nearDefinition.IQSpeed = 1;
            var farDefinition = Basic(0); farDefinition.IQSpeed = 10;
            var near = Unit("near", BoardSide.Red, x + dx, y + dy, nearDefinition);
            var far = Unit("far", BoardSide.Red, x + dx * 2, y + dy * 2, farDefinition); far.ApplyDamage(500);
            foreach (var order in new[] { new[] { far, near }, new[] { near, far } })
                Assert.AreSame(near, CombatTargetSelector.SelectTarget(board, actor, order).Target);
        }

        [Test]
        public void EqualDistanceTargetsRemainDeterministicAcrossEnumerationOrders()
        {
            var actor = Unit("actor", BoardSide.Blue, 2, 5, Basic(0, 6));
            var enemies = new[] { Unit("left", BoardSide.Red, 0, 3), Unit("right", BoardSide.Red, 4, 3),
                Unit("below", BoardSide.Red, 0, 7) };
            BattleUnit expected = null;
            foreach (var order in new[] { enemies, enemies.Reverse().ToArray(), new[] { enemies[1], enemies[0], enemies[2] },
                new[] { enemies[2], enemies[0], enemies[1] } })
            {
                var result = CombatTargetSelector.SelectTarget(board, actor, order);
                if (expected == null) expected = result.Target;
                Assert.AreSame(expected, result.Target);
            }
        }
    }
}
