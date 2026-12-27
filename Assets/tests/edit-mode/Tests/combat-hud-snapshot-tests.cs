using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public class CombatHudSnapshotTests
    {
        readonly List<GameObject> objects = new List<GameObject>();
        readonly List<PassiveProgress> progress = new List<PassiveProgress>();
        readonly List<ActiveStatus> states = new List<ActiveStatus>();
        BoardManager board;
        CombatSimulation sim;
        [SetUp] public void Setup()
        { var go = new GameObject("hud board"); objects.Add(go); board = go.AddComponent<BoardManager>(); board.BuildBoard(); }
        [TearDown] public void Cleanup()
        { sim?.Stop(); foreach (var go in objects) if (go != null) Object.DestroyImmediate(go); objects.Clear(); }
        BattleUnit Unit(UnitDefinition definition, BoardSide side, params int[] upgrades)
        {
            definition.MaxHealth = 100000; definition.AttackInterval = .7f; definition.AttackRange = 9;
            definition.EnergyPerAttack = definition.EnergyPerSecond = definition.EnergyOnDamage = 0;
            var owned = new OwnedUnit(definition); foreach (var index in upgrades) owned.Tricks[index] = true;
            var go = new GameObject(side.ToString()); objects.Add(go); var unit = go.AddComponent<WhelpUnit>();
            unit.Initialize(go.name, side, UnitStats.FromDefinition(definition, owned));
            Assert.IsTrue(board.TryOccupyCell(unit, 2, side == BoardSide.Blue ? 5 : 4)); return unit;
        }
        BattleUnit Enemy() => Unit(new UnitDefinition { Id = "target", Damage = 0 }, BoardSide.Red);
        void Begin(BattleUnit unit, BattleUnit enemy) { sim = new CombatSimulation(board); sim.Begin(new[] { unit, enemy }); }
        object Clock(BattleUnit unit) => ((IEnumerable)typeof(CombatSimulation).GetField("actors", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(sim))
            .Cast<object>().Single(a => a.GetType().GetField("Unit").GetValue(a) == (object)unit);
        static void Set(object actor, string name, object value) => actor.GetType().GetField(name).SetValue(actor, value);

        [TestCase("trimol", 3)] [TestCase("tsu", 3)] [TestCase("atong", 2)] [TestCase("popow", 3)]
        public void RealAttacksAdvanceReadyAndWrapWithoutEnergyReplacingThePassive(string id, int every)
        {
            var definition = DocumentedRoster.CreateAll().Single(d => d.Id == id);
            var unit = Unit(definition, BoardSide.Blue, id == "popow" ? new[] { 1 } : new int[0]);
            var enemy = Enemy(); Begin(unit, enemy);
            var sequence = new List<int>(); bool sawReady = false, wrapped = false; int lastActivations = 0;
            for (int i = 0; i < 150 && !wrapped; i++)
            {
                sim.CollectPassiveProgress(unit, progress); Assert.AreEqual(1, progress.Count);
                var p = progress[0]; Assert.AreEqual(every, p.Every);
                Assert.GreaterOrEqual(p.ActivationCount,lastActivations); lastActivations=p.ActivationCount;
                Assert.AreEqual(every-p.Completed,p.AttacksUntilTrigger);
                if (sequence.Count == 0 || sequence.Last() != p.Completed) sequence.Add(p.Completed);
                if (p.Ready) { sawReady = true; Assert.AreEqual(every - 1, p.Completed); }
                wrapped = sawReady && p.Completed == 0;
                sim.Step(.1f);
            }
            CollectionAssert.AreEqual(Enumerable.Range(0, every).Concat(new[] { 0 }).ToArray(), sequence);
            Assert.IsTrue(wrapped); Assert.AreEqual(1,lastActivations);
            if (id == "popow") Assert.Greater(unit.BaseStats.EnergyMax, 0);
            sim.Begin(new[] { unit, enemy });
            sim.CollectPassiveProgress(unit, progress); Assert.AreEqual(0, progress[0].Completed); Assert.AreEqual(0,progress[0].ActivationCount);
        }

        [Test] public void EditedPeriodAndAlwaysCriticalAreReflectedAndRefreshNeverConsumesAttacks()
        {
            var definition = DocumentedRoster.CreateTrimol();
            definition.BaseAbility.Parameters = new[] { new AbilityParameter { Key = "every", Value = 5 } };
            var unit = Unit(definition, BoardSide.Blue); Begin(unit, Enemy());
            for (int i = 0; i < 10; i++) { sim.CollectPassiveProgress(unit, progress); Assert.AreEqual(5, progress[0].Every); Assert.AreEqual(0, progress[0].Completed); }
            sim.Stop(); sim.CollectPassiveProgress(unit, progress); Assert.IsEmpty(progress);
        }

        [Test] public void EnergyCastDoesNotIncrementPopowCounterAndUnpurchasedPassiveIsAbsent()
        {
            var unit = Unit(DocumentedRoster.CreatePopow(), BoardSide.Blue, 1); var enemy = Enemy(); Begin(unit, enemy);
            unit.AddEnergy(unit.BaseStats.EnergyMax); sim.Step(.1f);
            sim.CollectPassiveProgress(unit, progress); Assert.AreEqual(0, progress[0].Completed);
            unit.Initialize(unit.UnitId, unit.Side, UnitStats.FromDefinition(DocumentedRoster.CreatePopow()));
            sim.Begin(new[] { unit, enemy }); sim.CollectPassiveProgress(unit, progress); Assert.IsEmpty(progress);
        }

        [Test] public void AlwaysCriticalIsReadyFromTheFirstAttack()
        {
            var unit = Unit(DocumentedRoster.CreateAtong(), BoardSide.Blue, 1); Begin(unit, Enemy());
            sim.CollectPassiveProgress(unit, progress); Assert.IsTrue(progress[0].Ready); Assert.AreEqual(1, progress[0].Every);
        }

        [Test] public void AtongControlImmunityIsTimedAndIsNotDamageInvulnerability()
        {
            var definition = DocumentedRoster.CreateAtong();
            var unit = Unit(definition, BoardSide.Blue, 2); var enemy = Enemy();
            unit.IsPassiveTrainingTarget = enemy.IsPassiveTrainingTarget = true; Begin(unit, enemy);
            const string flash = "robtron-unshakable";
            Assert.AreEqual(flash, definition.Tricks[2].EffectId);
            float duration = AbilityBalance.Value(definition.Tricks[2], "duration");
            Assert.AreEqual(15, duration, "The current Robtron kit grants 15 seconds of Inamovible.");
            int preparation = OpeningFlashTiming.PreparationTicks(unit.BaseStats, flash);
            Assert.Greater(preparation, 0);
            sim.Step((preparation - 1) * CombatSimulation.TickDuration);
            sim.CollectStatuses(unit, states);
            Assert.IsFalse(states.Any(s => s.Id == "control-immunity"), "Flash grants nothing before its release.");
            sim.Step(CombatSimulation.TickDuration); sim.CollectStatuses(unit, states);
            Assert.AreEqual(duration, states.Single(s => s.Id == "control-immunity").Remaining, .001f);
            Assert.IsFalse(states.Any(s => s.Id == "invulnerable"));
            int before = unit.CurrentHealth;
            typeof(CombatSimulation).GetMethod("DirectDamage", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(sim, new object[] { Clock(enemy), Clock(unit), 7 });
            Assert.AreEqual(7, before - unit.CurrentHealth, "Inamovible does not prevent damage.");
            sim.Step(duration - CombatSimulation.TickDuration); sim.CollectStatuses(unit, states);
            Assert.AreEqual(CombatSimulation.TickDuration, states.Single(s => s.Id == "control-immunity").Remaining, .001f);
            sim.Step(CombatSimulation.TickDuration); sim.CollectStatuses(unit, states);
            Assert.IsFalse(states.Any(s => s.Id == "control-immunity"));
        }

        [Test] public void FloSummonsFlowerWithItsOwnDamageInvulnerabilityCountdown()
        {
            var unit = Unit(DocumentedRoster.CreateFlo(), BoardSide.Blue, 2); Begin(unit, Enemy());
            unit.AddEnergy(unit.BaseStats.EnergyMax);
            BattleUnit flower = null; sim.Summoned += (u, d) => { if (d.Id == "flower") flower = u; };
            for (int i = 0; i < 25 && flower == null; i++) sim.Step(.1f);
            Assert.IsNotNull(flower); sim.CollectStatuses(flower, states);
            Assert.AreEqual(2, states.Single(s => s.Id == "invulnerable").Remaining, .001f);
            Assert.IsFalse(states.Any(s => s.Id == "control-immunity"));
            sim.Step(.4f); sim.CollectStatuses(flower, states);
            Assert.AreEqual(1.6f, states.Single(s => s.Id == "invulnerable").Remaining, .001f);
            sim.Step(1.6f); sim.CollectStatuses(flower, states); Assert.IsFalse(states.Any(s => s.Id == "invulnerable"));
        }

        [Test] public void TemporaryAndPermanentSpeedBonusesCoexistAndExpireIndependently()
        {
            var definition = DocumentedRoster.CreateBugui();
            definition.AttackWindup = .1f; definition.AttackHold = definition.AttackRecovery = 0; definition.ProjectileSpeed = 100;
            var unit = Unit(definition, BoardSide.Blue); var enemy = Enemy(); enemy.IsPassiveTrainingTarget = true;
            sim = new CombatSimulation(board);
            var config = ScriptableObject.CreateInstance<MatchConfig>();
            try { config.Units = new[] { definition }; sim.ConfigureRuleEffects(config); }
            finally { Object.DestroyImmediate(config); }
            sim.Begin(new[] { unit, enemy });
            // Escalador belongs to landed basics, not to the number of attacks started.
            int landed = 0;
            sim.Impacted += (source, target, amount) => {
                if (source != unit || target != enemy || amount <= 0) return;
                if (++landed == 3) unit.IsPassiveTrainingTarget = true;
            };
            sim.CollectStatuses(unit, states); Assert.IsFalse(states.Any(s => s.Id == "rhythm"));
            for (int i = 0; i < 100 && landed < 3; i++) sim.Step(CombatSimulation.TickDuration);
            Assert.AreEqual(3, landed, "Three actual basic impacts must create the three Escalador stacks.");
            var clock = Clock(unit);
            int now = Mathf.RoundToInt(sim.Elapsed / CombatSimulation.TickDuration);
            Set(clock, "ExternalSpeedUntil", now + 5); Set(clock, "ExternalSpeedBonus", .3f); Set(clock, "ExternalSpeedId", "rose-haste"); Set(clock, "SpeedBonus", .2f);
            sim.CollectStatuses(unit, states);
            Assert.AreEqual(.5f, states.Single(s => s.Id == "rose-haste").Remaining, .001f);
            Assert.AreEqual(-1, states.Single(s => s.Id == "haste").Remaining);
            Assert.AreEqual(3, states.Single(s => s.Id == "rhythm").Intensity);
            sim.Step(.4f); sim.CollectStatuses(unit, states);
            Assert.AreEqual(.1f, states.Single(s => s.Id == "rose-haste").Remaining, .001f);
            sim.Step(.1f); sim.CollectStatuses(unit, states);
            Assert.IsFalse(states.Any(s => s.Id == "rose-haste")); Assert.IsTrue(states.Any(s => s.Id == "haste"));
            Assert.AreEqual(3, states.Single(s => s.Id == "rhythm").Intensity);
        }

        [Test] public void StealthSnapshotKeepsRemainingTimeAndClearsAtExpiryDeathAndStop()
        {
            var unit = Unit(DocumentedRoster.CreateBlotan(), BoardSide.Blue); Begin(unit, Enemy());
            Set(Clock(unit), "StealthUntil", 8); sim.Step(.1f); sim.CollectStatuses(unit, states);
            Assert.AreEqual(.7f, states.Single(s => s.Id == "stealth").Remaining, .001f);
            for (int i = 0; i < 5; i++) { sim.CollectStatuses(unit, states); Assert.AreEqual(.7f, states.Single(s => s.Id == "stealth").Remaining, .001f); }
            sim.Step(.7f); sim.CollectStatuses(unit, states); Assert.IsFalse(states.Any(s => s.Id == "stealth"));
            unit.ApplyDamage(unit.CurrentHealth); sim.CollectStatuses(unit, states); Assert.IsEmpty(states);
            sim.Stop(); sim.CollectStatuses(unit, states); Assert.IsEmpty(states);
        }
    }
}
