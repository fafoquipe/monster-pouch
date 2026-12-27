using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class AttackSlowIntervalTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        CombatSimulation sim;
        BattleUnit attacker, target;
        readonly List<float> attacks = new List<float>();
        readonly List<float> hits = new List<float>();

        [SetUp] public void Setup()
        {
            root = new GameObject("attack-slow-interval");
            board = root.AddComponent<BoardManager>(); board.BuildBoard();
            attacks.Clear(); hits.Clear();
        }
        [TearDown] public void Cleanup() { sim?.Stop(); Object.DestroyImmediate(root); }
        object Call(string name, params object[] supplied)
        {
            var method = typeof(CombatSimulation).GetMethod(name, Hidden);
            Assert.NotNull(method, name);
            var args = method.GetParameters().Select(p => p.DefaultValue).ToArray();
            Array.Copy(supplied, args, supplied.Length);
            return method.Invoke(sim, args);
        }
        object Clock(BattleUnit unit) => Call("Clock", unit);
        static void Set(object clock, string field, object value) => clock.GetType().GetField(field).SetValue(clock, value);
        BattleUnit Place(UnitDefinition definition, BoardSide side, int y, bool passive)
        {
            var go = new GameObject(definition.Id); go.transform.SetParent(root.transform);
            var unit = go.AddComponent<WhelpUnit>();
            unit.Initialize(go.name, side, UnitStats.FromDefinition(definition));
            unit.IsPassiveTrainingTarget = passive;
            Assert.IsTrue(board.TryOccupyCell(unit, 2, y)); return unit;
        }
        void Begin(CombatRuleset rules, float windup = .1f, bool frenzy = false, UnitDefinition definition = null)
        {
            attacker = Place(definition ?? new UnitDefinition
            {
                // Cael has no passive basic damage; Drayven adds +3 every third contact.
                // Keep a registered module while isolating the shared cadence.
                Id = rules == CombatRuleset.Eronya ? "cael" : "slow-attacker",
                Ruleset = rules, UsesDocumentedRules = true, MaxHealth = 10000,
                Damage = 3, AttackRange = 1, AttackInterval = 1, AttackWindup = windup,
                AttackHold = 0, AttackRecovery = 0, MoveInterval = 1, IQSpeed = 10,
                BasicEffectsAuthored = true, BasicEffects = Array.Empty<BasicEffectAssignment>()
            }, BoardSide.Blue, 5, false);
            target = Place(new UnitDefinition
            {
                Id = "slow-target", UsesDocumentedRules = true, MaxHealth = 10000,
                Damage = 0, AttackInterval = 1000, MoveInterval = 1000
            }, BoardSide.Red, 4, true);
            sim = new CombatSimulation(board, 29, 0, frenzy: new FrenzySettings
            {
                Enabled = frenzy, DurationSeconds = 60, AttackSpeedMultiplier = 1,
                MoveSpeedMultiplier = 1, OffensiveMultiplier = 1, DefensiveMultiplier = .5f
            });
            sim.Attacked += (unit, victim, projectile) => { if (unit == attacker) attacks.Add(sim.Elapsed); };
            target.PreciseHealthLost += (unit, amount) => { if (amount > 0) hits.Add(sim.Elapsed); };
            sim.Begin(new[] { attacker, target });
        }
        void Slow(float percent, float seconds, string key = "fixture-slow") =>
            Call("ApplyRulePayload", Clock(target), Clock(attacker),
                new EffectPayload { Effect = RuleEffectId.Slow, Amount = percent, DurationSeconds = seconds }, key);
        void Advance(float seconds)
        {
            int count = Mathf.RoundToInt(seconds / CombatSimulation.TickDuration);
            for (int i = 0; i < count; i++) sim.Step(CombatSimulation.TickDuration);
        }
        static void AssertGaps(IReadOnlyList<float> times, float expected)
        {
            Assert.GreaterOrEqual(times.Count, 3, "Repeated attacks and impacts must occur during slow.");
            for (int i = 1; i < times.Count; i++) Assert.That(times[i] - times[i - 1], Is.EqualTo(expected).Within(.011f));
        }

        [TestCase(CombatRuleset.Legacy, 50f, 1.5f)]
        [TestCase(CombatRuleset.Legacy, 100f, 2f)]
        [TestCase(CombatRuleset.Eronya, 50f, 1.5f)]
        [TestCase(CombatRuleset.Eronya, 100f, 2f)]
        public void ScheduledBasicsAndDamageContinueAtTheRequestedInterval(CombatRuleset rules, float percent, float interval)
        {
            Begin(rules); Slow(percent, 9); Advance(6.5f);
            Assert.IsTrue(sim.CaptureStatusFrame(attacker).Statuses.Any(s => s.Id == "slow"));
            Assert.IsFalse(attacker.IsStunned);
            Assert.IsFalse(sim.CaptureStatusFrame(attacker).Statuses.Any(s => s.Id == "disarm"));
            AssertGaps(attacks, interval); AssertGaps(hits, interval);
            Assert.AreEqual(attacks.Count, hits.Count, "Every prepared attack lands once.");
            Assert.AreEqual(10000m - hits.Count * 3m, target.PreciseHealth);
        }

        [TestCase(CombatRuleset.Legacy)] [TestCase(CombatRuleset.Eronya)]
        public void ExpiryRestoresTheScheduledCadenceWithoutRepeatingDamage(CombatRuleset rules)
        {
            Begin(rules); Slow(100, 2.4f); Advance(2.3f);
            Assert.That(attacks.Count, Is.EqualTo(2)); Assert.That(hits.Count, Is.EqualTo(2));
            Assert.That(attacks[1] - attacks[0], Is.EqualTo(2f).Within(.011f));
            Advance(3.2f);
            Assert.IsFalse(sim.CaptureStatusFrame(attacker).Statuses.Any(s => s.Id == "slow"));
            Assert.GreaterOrEqual(attacks.Count, 5);
            for (int i = 2; i < attacks.Count; i++) Assert.That(attacks[i] - attacks[i - 1], Is.EqualTo(1f).Within(.011f));
            Assert.AreEqual(attacks.Count, hits.Count);
            Assert.AreEqual(10000m - hits.Count * 3m, target.PreciseHealth);
        }

        [TestCase(CombatRuleset.Legacy)] [TestCase(CombatRuleset.Eronya)]
        public void FullSlowDuringPreparationKeepsThePendingAttackAndItsSingleImpact(CombatRuleset rules)
        {
            Begin(rules, .6f); Advance(.1f);
            Assert.AreEqual(1, attacks.Count); Assert.AreEqual(1, sim.PendingImpactCount);
            Slow(100, .3f); // Expires while this basic is still preparing.
            Assert.AreEqual(1, sim.PendingImpactCount, "Applying slow must not cancel an unreleased basic.");
            Advance(.5f); Assert.AreEqual(0, hits.Count);
            Advance(.1f); Assert.AreEqual(1, hits.Count); Assert.AreEqual(9997m, target.PreciseHealth);
            Advance(.3f); Assert.AreEqual(1, attacks.Count); Assert.AreEqual(1, hits.Count);
            Advance(.8f); Assert.AreEqual(2, attacks.Count); Assert.AreEqual(2, hits.Count);
            Assert.That(attacks[1] - attacks[0], Is.EqualTo(1f).Within(.011f));
        }

        [TestCase(CombatRuleset.Legacy)] [TestCase(CombatRuleset.Eronya)]
        public void ApplyingFullSlowDuringWindupKeepsOneReleaseAndDelaysTheFollowingBasic(CombatRuleset rules)
        {
            Begin(rules, .6f); Advance(.1f); Slow(100, 9);
            Assert.AreEqual(1, attacks.Count); Assert.AreEqual(1, sim.PendingImpactCount);
            Advance(.6f); Assert.AreEqual(1, hits.Count); Assert.AreEqual(9997m, target.PreciseHealth);
            Advance(1.3f); Assert.AreEqual(1, attacks.Count); Assert.AreEqual(1, hits.Count);
            Advance(.1f); Assert.AreEqual(2, attacks.Count); Assert.AreEqual(1, hits.Count);
            Advance(.6f); Assert.AreEqual(2, hits.Count); Assert.AreEqual(9994m, target.PreciseHealth);
            Assert.That(attacks[1] - attacks[0], Is.EqualTo(2f).Within(.011f));
        }

        [TestCase(CombatRuleset.Legacy)] [TestCase(CombatRuleset.Eronya)]
        public void OwnAndWinningExternalHasteRemainEffectiveUnderFullSlow(CombatRuleset rules)
        {
            Begin(rules);
            Set(Clock(attacker), "SpeedBonus", .5f);
            Call("ApplyAttackSpeed", Clock(attacker), .5f, 90, "fixture-haste");
            Call("ApplyAttackSpeed", Clock(attacker), .25f, 100, "fixture-weaker-haste");
            Slow(100, 9); Advance(3.5f);
            AssertGaps(attacks, 1f); AssertGaps(hits, 1f);
            Assert.AreEqual(10000m - hits.Count * 3m, target.PreciseHealth);
        }

        [TestCase(CombatRuleset.Legacy)] [TestCase(CombatRuleset.Eronya)]
        public void WeakerLongerSlowCannotStackOrReturnAfterTheWinnerExpires(CombatRuleset rules)
        {
            Begin(rules); Slow(100, 2.4f, "strong"); Slow(50, 8, "weak");
            var slow = sim.CaptureStatusFrame(attacker).Statuses.Single(s => s.Id == "slow");
            Assert.AreEqual(1f, slow.Magnitude); Advance(5.5f);
            Assert.IsFalse(sim.CaptureStatusFrame(attacker).Statuses.Any(s => s.Id == "slow"));
            Assert.GreaterOrEqual(attacks.Count, 5);
            Assert.That(attacks[1] - attacks[0], Is.EqualTo(2f).Within(.011f));
            Assert.That(attacks[attacks.Count - 1] - attacks[attacks.Count - 2], Is.EqualTo(1f).Within(.011f));
        }

        [TestCase(CombatRuleset.Legacy)] [TestCase(CombatRuleset.Eronya)]
        public void FrenzyHalvesTheSlowDurationWithoutChangingItsMagnitude(CombatRuleset rules)
        {
            Begin(rules, frenzy: true); Slow(100, 4);
            var slow = sim.CaptureStatusFrame(attacker).Statuses.Single(s => s.Id == "slow");
            Assert.AreEqual(1f, slow.Magnitude); Assert.AreEqual(20, slow.ExpiresTick - slow.AppliedTick);
            Advance(1.9f); Assert.IsTrue(sim.CaptureStatusFrame(attacker).Statuses.Any(s => s.Id == "slow"));
            Advance(.1f); Assert.IsFalse(sim.CaptureStatusFrame(attacker).Statuses.Any(s => s.Id == "slow"));
        }

        [Test]
        public void FullSlowAllowsTheChargedSuperAndItsRepeatedSingleImpacts()
        {
            var definition = DocumentedRoster.CreateSepora();
            definition.AttackInterval = 1.5f; definition.MaxHealth = 10000;
            definition.BaseAbility.Parameters.Single(p => p.Key == "speedPercent").Value = 50;
            definition.EnergyPerSecond = definition.EnergyOnDamage = 0;
            Begin(CombatRuleset.Legacy, definition: definition);
            Slow(100, 9); attacker.AddEnergy(attacker.BaseStats.EnergyMax);
            Advance(4.8f);
            Assert.IsTrue(attacker.IsEnergyLocked, "The charged super must start while full slow is active.");
            AssertGaps(attacks, 2f); AssertGaps(hits, 2f);
            Assert.AreEqual(attacks.Count, hits.Count);
            Assert.AreEqual(10000m - hits.Count * 5m, target.PreciseHealth);
        }

        [Test]
        public void SlowRetimesAnExistingStormPulseAndExpiryRestoresItWithoutRepeatingImpacts()
        {
            var definition = DocumentedRoster.CreateSepora();
            definition.AttackInterval = 1.5f; definition.MaxHealth = 10000;
            definition.BaseAbility.Parameters.Single(p => p.Key == "speedPercent").Value = 50;
            definition.EnergyPerSecond = definition.EnergyOnDamage = 0;
            Begin(CombatRuleset.Legacy, definition: definition);
            attacker.AddEnergy(attacker.BaseStats.EnergyMax); Advance(.7f);
            Assert.AreEqual(1, attacks.Count); Assert.AreEqual(1, hits.Count);
            Slow(100, 1.3f); Advance(1.2f);
            Assert.AreEqual(1, attacks.Count, "The already scheduled pulse must move later after applying slow.");
            Advance(.1f); Assert.AreEqual(2, attacks.Count); Assert.AreEqual(2, hits.Count);
            Advance(2f); Assert.AreEqual(4, attacks.Count); Assert.AreEqual(4, hits.Count);
            Assert.That(attacks[2] - attacks[1], Is.EqualTo(1f).Within(.011f));
            Assert.That(attacks[3] - attacks[2], Is.EqualTo(1f).Within(.011f));
            Assert.AreEqual(9980m, target.PreciseHealth);
        }

        [TestCase(0d, 3d)] [TestCase(.5d, 2d)] [TestCase(1d, 1.5d)] [TestCase(2d, 1d)]
        [TestCase(-1d, 3d)]
        public void CompatibilityAttackSpeedUsesTheSameIntervalMeaning(double slow, double expectedRate)
        {
            Assert.AreEqual((decimal)expectedRate, EronyaMechanics.AttackSpeed(2m, .5m, (decimal)slow));
            Assert.AreEqual(3.2m / (1m + Math.Max(0m, (decimal)slow)), EronyaMechanics.AttackSpeed(2m, 10m, (decimal)slow), "The compatibility helper retains its own bonus cap.");
        }

        [TestCase(true)] [TestCase(false)]
        public void SharedGlossaryExplainsThatFullSlowDoublesTimeAndKeepsAttacks(bool spanish)
        {
            var text = EffectGlossary.Meaning(RuleEffectId.Slow, spanish);
            Assert.That(text, Does.Contain(spanish ? "el doble" : "doubles"));
            Assert.That(text, Does.Contain(spanish ? "sigue atacando" : "keeps attacking"));
        }
    }
}
