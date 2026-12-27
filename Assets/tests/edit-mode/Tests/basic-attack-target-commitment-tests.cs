using System;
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
    public sealed class BasicAttackTargetCommitmentTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        CombatSimulation sim;
        readonly List<BattleUnit> launches = new List<BattleUnit>();
        static int Y(BoardSide side, int y) => side == BoardSide.Blue ? y : 9-y;
        static BoardSide Other(BoardSide side) => side == BoardSide.Blue ? BoardSide.Red : BoardSide.Blue;
        [SetUp] public void Setup()
        { root = new GameObject("basic-attack-commitment"); board = root.AddComponent<BoardManager>(); board.BuildBoard(); launches.Clear(); }
        [TearDown] public void Cleanup() { sim?.Stop(); Object.DestroyImmediate(root); }
        // Exercise original, documented legacy and Eronya action schedulers.
        static UnitDefinition Definition(int engine, int range = 3) => new UnitDefinition
        {
            Id = engine == 2 ? "cael" : "commitment-fixture", UsesDocumentedRules = engine != 0,
            Ruleset = engine == 2 ? CombatRuleset.Eronya : CombatRuleset.Legacy,
            MaxHealth = 1000, Damage = 10, EnergyMax = 1000, AttackRange = range,
            AttackWindup = .3f, AttackInterval = .8f, AttackHold = 0, AttackRecovery = 0,
            MoveInterval = .5f, IQSpeed = 10, ProjectileSpeed = 100
        };
        BattleUnit Put(string id, BoardSide side, int x, int y, UnitDefinition definition)
        {
            var go = new GameObject(id); go.transform.SetParent(root.transform);
            var unit = go.AddComponent<MonsterUnit>(); unit.Initialize(id, side, UnitStats.FromDefinition(definition));
            Assert.IsTrue(board.TryOccupyCell(unit, x, y)); return unit;
        }
        void Begin(BattleUnit actor, params BattleUnit[] others)
        {
            sim = new CombatSimulation(board); sim.Begin(new[] { actor }.Concat(others).ToArray());
            foreach (var enemy in others) enemy.IsPassiveTrainingTarget = true;
            sim.Attacked += (source, target, _) => { if (source == actor) launches.Add(target); };
        }
        object Clock(BattleUnit unit) => Call("Clock", unit);
        object Call(string name, params object[] supplied)
        {
            var method = typeof(CombatSimulation).GetMethods(Private).Single(m => m.Name == name &&
                m.GetParameters().Length >= supplied.Length && m.GetParameters().Skip(supplied.Length).All(p => p.IsOptional));
            var args = method.GetParameters().Select(p => p.DefaultValue).ToArray(); Array.Copy(supplied, args, supplied.Length);
            return method.Invoke(sim, args);
        }
        void Set(BattleUnit unit, string key, object value) => Clock(unit).GetType().GetField(key).SetValue(Clock(unit), value);
        void Advance(int count) { for (int i=0; i<count; i++) sim.Step(.1f); }
        void Until(Func<bool> condition, int max = 25)
        { for (int i=0; i<max && !condition(); i++) sim.Step(.1f); Assert.IsTrue(condition()); }

        [Test]
        public void NearerEnemyCannotStealAStartedBasicOrItsFollowingHits(
            [Values(0,1,2)] int engine, [Values(BoardSide.Blue,BoardSide.Red)] BoardSide side)
        {
            var actor = Put("actor", side, 2, Y(side,8), Definition(engine));
            var original = Put("original", Other(side), 2, Y(side,6), Definition(0));
            var newcomer = Put("newcomer", Other(side), 5, Y(side,0), Definition(0));
            Begin(actor, original, newcomer); sim.Step(.1f);
            Assert.AreEqual(1, launches.Count); Assert.AreSame(original, launches[0]);
            Assert.IsTrue(board.TryRepositionUnit(newcomer, board.GetCell(2,Y(side,7))));
            Advance(18);
            Assert.GreaterOrEqual(launches.Count,3); Assert.IsTrue(launches.All(t => t == original));
            Assert.AreSame(original,sim.CurrentTarget(actor)); Assert.AreEqual(1000,newcomer.CurrentHealth);
            Assert.Less(original.CurrentHealth,1000);
        }

        [Test]
        public void InvalidatedAttackCommitmentReacquiresTheNearest(
            [Values(0,1,2)] int engine,
            [Values("stun","push","instant-push","reset","target-reset","death","inactive","range")] string reason)
        {
            var actor = Put("actor",BoardSide.Blue,2,8,Definition(engine));
            var original = Put("original",BoardSide.Red,2,6,Definition(0));
            var nearest = Put("nearest",BoardSide.Red,5,0,Definition(0));
            Begin(actor,original,nearest); sim.Step(.1f); Assert.AreSame(original,launches.Single());
            Assert.IsTrue(board.TryRepositionUnit(nearest,board.GetCell(2,7))); launches.Clear();
            switch(reason)
            {
                case "stun": Call("Stun",Clock(actor),3); break;
                case "push": case "instant-push":
                    Assert.IsTrue((bool)Call("EronyaPush",Clock(nearest),Clock(actor),1,reason == "push" ? .3f : 0f));
                    Assert.IsTrue(CombatTargetSelector.IsInAttackRange(actor.BaseStats,actor.CurrentCell,original.CurrentCell),"Push alone invalidates while the old enemy stays in range.");
                    break;
                case "reset": actor.ResetForCombat(); break;
                case "target-reset": original.ResetForCombat(); break;
                case "death": original.ApplyDamage(10000); break;
                case "inactive": original.gameObject.SetActive(false); break;
                case "range": Assert.IsTrue(board.TryRepositionUnit(original,board.GetCell(5,0))); break;
            }
            Until(() => launches.Count > 0);
            Assert.AreSame(nearest,launches[0]); Assert.AreSame(nearest,sim.CurrentTarget(actor));
        }

        [Test]
        public void SelectingAnInRangeTargetBeforeTheFirstAttackDoesNotCommit([Values(0,1,2)] int engine)
        {
            var actor=Put("actor",BoardSide.Blue,2,8,Definition(engine));
            var original=Put("original",BoardSide.Red,2,6,Definition(0));
            var nearest=Put("nearest",BoardSide.Red,5,0,Definition(0));
            Begin(actor,original,nearest); Set(actor,"NextAttack",10); sim.Step(.1f);
            Assert.AreEqual(0,launches.Count); Assert.AreSame(original,sim.CurrentTarget(actor));
            Assert.IsTrue(board.TryRepositionUnit(nearest,board.GetCell(2,7)));
            Until(() => launches.Count > 0); Assert.AreSame(nearest,launches[0]);
        }

        [Test]
        public void InvisibilityReleasesCommitmentEvenIfTheTargetReappearsBeforeTheNextAttack([Values(1,2)] int engine)
        {
            var actor = Put("actor",BoardSide.Blue,2,8,Definition(engine));
            var original = Put("original",BoardSide.Red,2,6,Definition(0));
            var nearest = Put("nearest",BoardSide.Red,5,0,Definition(0));
            Begin(actor,original,nearest); sim.Step(.1f); Assert.AreSame(original,launches.Single());
            Assert.IsTrue(board.TryRepositionUnit(nearest,board.GetCell(2,7))); launches.Clear();
            Set(original,"StealthUntil",100); original.IsInvisible = true; sim.Step(.1f);
            Set(original,"StealthUntil",0); original.IsInvisible = false;
            Until(() => launches.Count > 0); Assert.AreSame(nearest,launches[0]);
        }

        [Test]
        public void EmergingNearerEnemyRedirectsPursuitOnlyAfterItsCardinalStepArrives(
            [Values(0,1,2)] int engine, [Values(BoardSide.Blue,BoardSide.Red)] BoardSide side)
        {
            var actor = Put("actor",side,2,Y(side,8),Definition(engine,1));
            var original = Put("original",Other(side),2,Y(side,3),Definition(0));
            var emerging = Put("emerging-minra",Other(side),3,Y(side,7),Definition(0));
            Begin(actor,original,emerging); emerging.IsUnderground = true;
            sim.Moved += (source,from,to) =>
            {
                if(source!=actor)return;
                Assert.AreEqual(1,CombatTargetSelector.ManhattanDistance(from,to));
                Assert.AreSame(from,actor.CurrentCell); Assert.AreSame(actor,from.OccupiedBy);
                Assert.AreSame(to,actor.ReservedCell); Assert.AreSame(actor,to.ReservedBy); Assert.IsNull(to.OccupiedBy);
            };
            sim.Step(.1f); var origin=actor.CurrentCell; var destination=actor.ReservedCell;
            Assert.NotNull(destination); Assert.AreSame(original,sim.CurrentTarget(actor));
            emerging.IsUnderground = false; Advance(4);
            Assert.AreSame(origin,actor.CurrentCell); Assert.AreSame(destination,actor.ReservedCell); Assert.AreEqual(0,launches.Count);
            sim.Step(.1f); Assert.AreSame(destination,actor.CurrentCell);
            Until(() => launches.Count > 0); Assert.AreSame(emerging,launches[0]);
            Assert.AreSame(emerging,sim.CurrentTarget(actor)); Assert.IsNull(actor.ReservedCell);
        }

        [Test]
        public void AnIncomingReservationIsNotAnAttackCommitmentOrAnEarlyHit([Values(0,1,2)] int engine)
        {
            var actor=Put("actor",BoardSide.Blue,2,8,Definition(engine,1));
            var incoming=Put("incoming",BoardSide.Red,2,6,Definition(0));
            var other=Put("other",BoardSide.Red,3,7,Definition(0));
            Begin(actor,incoming,other); var origin=incoming.CurrentCell; var arrival=board.GetCell(2,7);
            Assert.IsTrue(board.TryReserveCell(incoming,arrival));
            Set(incoming,"MovementStep",new CombatMovementStep(incoming,5)); Set(incoming,"NextMove",5);
            Advance(4); Assert.AreEqual(0,launches.Count); Assert.AreSame(origin,incoming.CurrentCell);
            Assert.AreSame(incoming,sim.CurrentTarget(actor)); Assert.IsNull(actor.ReservedCell); Assert.AreEqual(1000,incoming.CurrentHealth);
            sim.Step(.1f); Assert.AreSame(arrival,incoming.CurrentCell);
            Until(() => launches.Count > 0); Assert.AreSame(incoming,launches[0]);
        }

        [Test]
        public void ExplicitTauntStillOverridesAnOngoingBasicCommitment([Values(1,2)] int engine)
        {
            var actor=Put("actor",BoardSide.Blue,2,8,Definition(engine));
            var original=Put("original",BoardSide.Red,2,7,Definition(0));
            var taunter=Put("taunter",BoardSide.Red,2,5,Definition(0));
            Begin(actor,original,taunter); sim.Step(.1f); Assert.AreSame(original,launches.Single()); launches.Clear();
            Set(actor,"TauntTarget",taunter); Set(actor,"TaunterResetVersion",taunter.CombatResetVersion); Set(actor,"TauntUntil",100);
            Until(() => launches.Count > 0); Assert.AreSame(taunter,launches[0]);
        }
    }
}
