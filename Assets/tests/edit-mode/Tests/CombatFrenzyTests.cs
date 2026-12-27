using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class CombatFrenzyTests
    {
        GameObject root;
        BoardManager board;
        CombatSimulation simulation;

        [SetUp]
        public void SetUp()
        {
            root = new GameObject("frenzy-test");
            board = root.AddComponent<BoardManager>();
            board.BuildBoard();
        }

        [TearDown]
        public void TearDown()
        {
            simulation?.Stop();
            Object.DestroyImmediate(root);
        }

        static BasicEffectAssignment Effect(RuleEffectId id, float amount) => new BasicEffectAssignment
        {
            Destination = BasicEffectDestination.OneTarget,
            Payload = new EffectPayload { Effect = id, Amount = amount, DurationSeconds = 2f }
        };

        BattleUnit Place(CombatRuleset rules, BoardSide side, int y, bool passive,
            params BasicEffectAssignment[] effects)
        {
            var definition = new UnitDefinition
            {
                Id = rules == CombatRuleset.Eronya ? "drayven" : "stein",
                Ruleset = rules, MaxHealth = 100, Damage = 10, AttackRange = 1,
                AttackWindup = .1f, AttackInterval = 1.7f, MoveInterval = 1.7f,
                AttackHold = 0, AttackRecovery = 0, IQSpeed = 10, UsesDocumentedRules = true,
                EnergyMax = 100, EnergyPerSecond = 0, EnergyOnDamage = 0,
                BasicEffectsAuthored = true, BasicEffects = effects
            };
            return PlaceDefinition(definition, side, y, passive);
        }

        BattleUnit PlaceDefinition(UnitDefinition definition, BoardSide side, int y, bool passive)
        {
            var go = new GameObject(side.ToString());
            go.transform.SetParent(root.transform);
            var unit = go.AddComponent<WhelpUnit>();
            unit.Initialize(go.name, side, UnitStats.FromDefinition(definition));
            Assert.That(board.TryOccupyCell(unit, 2, y), Is.True);
            unit.IsPassiveTrainingTarget = passive;
            return unit;
        }

        void Begin(float duration, params BattleUnit[] units)
        {
            simulation = new CombatSimulation(board, frenzy: new FrenzySettings { DurationSeconds = duration });
            simulation.Begin(units);
        }

        void StepUntil(System.Func<bool> condition, int ticks = 40)
        {
            while (!condition() && ticks-- > 0 && !simulation.Finished) simulation.Step(.1f);
            Assert.That(condition(), Is.True, "Condition missed at simulation time " + simulation.Elapsed);
        }

        [TestCase(CombatRuleset.Legacy, BoardSide.Blue)]
        [TestCase(CombatRuleset.Legacy, BoardSide.Red)]
        [TestCase(CombatRuleset.Eronya, BoardSide.Blue)]
        [TestCase(CombatRuleset.Eronya, BoardSide.Red)]
        public void ScheduledMixedHitResolvesEachComponentOnce(CombatRuleset rules, BoardSide side)
        {
            var source = Place(rules, side, 5, false,
                Effect(RuleEffectId.Stun, 1), Effect(RuleEffectId.Slow, 50),
                Effect(RuleEffectId.Heal, 12), Effect(RuleEffectId.AbsorptionShield, 20),
                Effect(RuleEffectId.EnergyDrain, 4));
            var enemy = Place(rules, side == BoardSide.Blue ? BoardSide.Red : BoardSide.Blue, 4, true);
            Begin(60f, source, enemy);
            source.ApplyDamage(30);
            enemy.AddEnergy(30);
            float energyBeforeHit = enemy.Energy;
            Assert.That(energyBeforeHit, Is.GreaterThanOrEqualTo(30f));
            StepUntil(() => enemy.CurrentHealth < 100);
            Assert.That(enemy.PreciseHealth, Is.EqualTo(85m));
            Assert.That(source.PreciseHealth, Is.EqualTo(76m));
            Assert.That(source.Shield, Is.EqualTo(10));
            Assert.That(enemy.Energy, Is.EqualTo(energyBeforeHit - 6f).Within(.001f));
            Assert.That(enemy.IsStunned, Is.True);
            var slow = simulation.CaptureStatusFrame(enemy).Statuses.Single(status => status.Id == "slow");
            Assert.That(slow.Magnitude, Is.EqualTo(.5f));
            source.IsPassiveTrainingTarget = true;
            simulation.Step(.9f);
            Assert.That(source.Shield, Is.EqualTo(10));
            Assert.That(enemy.IsStunned, Is.True);
            Assert.That(simulation.CaptureStatusFrame(enemy).Statuses.Any(status => status.Id == "slow"), Is.True);
            simulation.Step(.1f);
            Assert.That(source.Shield, Is.Zero);
            Assert.That(enemy.IsStunned, Is.False);
            Assert.That(simulation.CaptureStatusFrame(enemy).Statuses.Any(status => status.Id == "slow"), Is.False);
        }

        [TestCase(CombatRuleset.Legacy)]
        [TestCase(CombatRuleset.Eronya)]
        public void ReductionShieldWeakensTheHitUntilItsShortenedExpiry(CombatRuleset rules)
        {
            var protectedUnit = Place(rules, BoardSide.Red, 4, false, Effect(RuleEffectId.ReductionShield, 40));
            var attacker = Place(rules, BoardSide.Blue, 5, true);
            Begin(60f, protectedUnit, attacker);
            StepUntil(() => attacker.PreciseHealth < 100m);
            protectedUnit.IsPassiveTrainingTarget = true;
            attacker.IsPassiveTrainingTarget = false;
            StepUntil(() => protectedUnit.PreciseHealth < 100m);
            Assert.That(protectedUnit.PreciseHealth, Is.EqualTo(88m), "15 damage with 20% protection");
            StepUntil(() => protectedUnit.PreciseHealth < 88m);
            Assert.That(protectedUnit.PreciseHealth, Is.EqualTo(73m), "The second hit arrives after expiry");
        }

        [TestCase(CombatRuleset.Legacy, 59f, BoardSide.Blue)]
        [TestCase(CombatRuleset.Legacy, 59f, BoardSide.Red)]
        [TestCase(CombatRuleset.Eronya, 59f, BoardSide.Blue)]
        [TestCase(CombatRuleset.Eronya, 59f, BoardSide.Red)]
        public void EntryHalvesOnlyTheTimeLeftOnExistingEffects(CombatRuleset rules, float duration, BoardSide side)
        {
            var source = Place(rules, side, 5, false, Effect(RuleEffectId.Stun, 1),
                Effect(RuleEffectId.Slow, 50), Effect(RuleEffectId.AbsorptionShield, 20),
                Effect(RuleEffectId.ReductionShield, 40));
            var enemy = Place(rules, side == BoardSide.Blue ? BoardSide.Red : BoardSide.Blue, 4, true);
            Begin(duration, source, enemy);
            StepUntil(() => enemy.IsStunned);
            source.IsPassiveTrainingTarget = true;
            Assert.That(enemy.PreciseHealth, Is.EqualTo(90m));
            Assert.That(source.Shield, Is.EqualTo(20));
            // The legacy layer can already be partially spent at entry.
            if (rules == CombatRuleset.Legacy) source.AbsorbShield(8);
            int shieldBefore = source.Shield;
            var before = simulation.CaptureStatusFrame(enemy).Statuses.Single(s => s.Id == "slow");
            StepUntil(() => simulation.Frenzy.IsActive);
            Assert.That(simulation.Elapsed, Is.EqualTo(1f).Within(.001f));
            var after = simulation.CaptureStatusFrame(enemy).Statuses.Single(s => s.Id == "slow");
            int remainingTicks = Mathf.CeilToInt((before.ExpiresTick - 10) * .5f);
            Assert.That(after.ExpiresTick, Is.EqualTo(10 + remainingTicks));
            Assert.That(after.AppliedTick, Is.EqualTo(before.AppliedTick));
            Assert.That(after.Magnitude, Is.EqualTo(before.Magnitude));
            Assert.That(source.Shield, Is.EqualTo(shieldBefore / 2));
            simulation.Step((remainingTicks - 1) * .1f);
            Assert.That(enemy.IsStunned, Is.True);
            Assert.That(source.Shield, Is.EqualTo(shieldBefore / 2));
            simulation.Step(.1f);
            Assert.That(enemy.IsStunned, Is.False);
            Assert.That(source.Shield, Is.Zero);
            Assert.That(simulation.CaptureStatusFrame(enemy).Statuses.Any(s => s.Id == "slow"), Is.False);
        }

        [TestCase(CombatRuleset.Legacy)]
        [TestCase(CombatRuleset.Eronya)]
        public void DefaultWindowUsesTheActualRoundClock(CombatRuleset rules)
        {
            var blue = Place(rules, BoardSide.Blue, 5, true);
            var red = Place(rules, BoardSide.Red, 4, true);
            simulation = new CombatSimulation(board, frenzy: new FrenzySettings());
            simulation.Begin(new[] { blue, red });
            Assert.That(simulation.TimeUntilTimeout, Is.EqualTo(60f).Within(.001f));
            Assert.That(simulation.Frenzy.DurationSeconds, Is.EqualTo(10f));
            simulation.Step(49.9f);
            Assert.That(simulation.Elapsed, Is.EqualTo(49.9f).Within(.001f));
            Assert.That(simulation.Finished, Is.False);
            Assert.That(simulation.Frenzy.IsActive, Is.False);
            simulation.Step(.1f);
            Assert.That(simulation.Elapsed, Is.EqualTo(50f).Within(.001f));
            Assert.That(simulation.Finished, Is.False);
            Assert.That(simulation.Frenzy.IsActive, Is.True);
            Assert.That(simulation.Frenzy.RemainingSeconds, Is.EqualTo(10f).Within(.001f));
            simulation.Step(9.9f);
            Assert.That(simulation.Elapsed, Is.EqualTo(59.9f).Within(.001f));
            Assert.That(simulation.Finished, Is.False);
            Assert.That(simulation.Frenzy.IsActive, Is.True);
            Assert.That(simulation.Frenzy.RemainingSeconds, Is.EqualTo(.1f).Within(.001f));
            simulation.Step(.1f);
            Assert.That(simulation.Elapsed, Is.EqualTo(60f).Within(.001f));
            Assert.That(simulation.TimeUntilTimeout, Is.Zero);
            Assert.That(simulation.Finished, Is.True);
            Assert.That(simulation.Frenzy.IsActive, Is.False);
            Assert.That(blue.IsRoundFrozen && red.IsRoundFrozen, Is.True);
            simulation.Step(5f);
            Assert.That(simulation.Elapsed, Is.EqualTo(60f).Within(.001f));
            simulation.Begin(new[] { blue, red });
            Assert.That(simulation.Elapsed, Is.Zero);
            Assert.That(simulation.TimeUntilTimeout, Is.EqualTo(60f).Within(.001f));
            Assert.That(simulation.Finished, Is.False);
            Assert.That(simulation.Frenzy.IsActive, Is.False);
            Assert.That(blue.IsRoundFrozen || red.IsRoundFrozen, Is.False);
            simulation.Step(49.9f);
            Assert.That(simulation.Frenzy.IsActive, Is.False);
            simulation.Step(.1f);
            Assert.That(simulation.Frenzy.IsActive, Is.True);
        }

        [TestCase(CombatRuleset.Legacy, BoardSide.Blue)]
        [TestCase(CombatRuleset.Legacy, BoardSide.Red)]
        [TestCase(CombatRuleset.Eronya, BoardSide.Blue)]
        [TestCase(CombatRuleset.Eronya, BoardSide.Red)]
        public void EliminationBeforeSixtySecondsKeepsItsWinnerAndSkipsTimeout(CombatRuleset rules, BoardSide winner)
        {
            var blue = Place(rules, BoardSide.Blue, 5, true);
            var red = Place(rules, BoardSide.Red, 4, true);
            simulation = new CombatSimulation(board, frenzy: new FrenzySettings());
            simulation.Begin(new[] { blue, red });
            simulation.Step(59.8f);
            Assert.That(simulation.Finished, Is.False);
            (winner == BoardSide.Blue ? red : blue).ApplyDamage(100);
            simulation.Step(.1f);
            Assert.That(simulation.Finished, Is.True);
            Assert.That(simulation.Elapsed, Is.EqualTo(59.9f).Within(.001f));
            Assert.That(simulation.Winner, Is.EqualTo(winner));
            Assert.That(simulation.TimeoutResult, Is.Null);
            Assert.That(simulation.EronyaRoundTimedOut, Is.False);
            Assert.That(simulation.Frenzy.IsActive, Is.False);
            simulation.Step(1f);
            Assert.That(simulation.Elapsed, Is.EqualTo(59.9f).Within(.001f));
            Assert.That(simulation.Winner, Is.EqualTo(winner));
        }

        [TestCase(CombatRuleset.Legacy, false)]
        [TestCase(CombatRuleset.Eronya, false)]
        [TestCase(CombatRuleset.Legacy, true)]
        [TestCase(CombatRuleset.Eronya, true)]
        public void CentisecondStepsReachFrenzyAndTimeoutWithoutAnExtraStep(CombatRuleset rules, bool withPinny)
        {
            var blue = withPinny ? PlaceDefinition(DocumentedRoster.CreateBugui(), BoardSide.Blue, 5, true)
                : Place(rules, BoardSide.Blue, 5, true);
            var red = Place(rules, BoardSide.Red, 4, true);
            simulation = new CombatSimulation(board, frenzy: new FrenzySettings());
            simulation.Begin(new[] { blue, red });
            Assert.That(simulation.UsesEronyaCombat, Is.EqualTo(rules == CombatRuleset.Eronya));
            Assert.That(blue.BaseStats.HasEffect("pinny-landed-escalation"), Is.EqualTo(withPinny));
            for (int step = 1; step <= 6000; step++)
            {
                simulation.Step(.01f);
                if (step == 4990 || step == 4999)
                {
                    Assert.That(simulation.Elapsed, Is.EqualTo(49.9f).Within(.001f), "Step " + step);
                    Assert.That(simulation.Frenzy.IsActive, Is.False, "Step " + step);
                }
                if (step == 5000)
                {
                    Assert.That(simulation.Elapsed, Is.EqualTo(50f).Within(.001f));
                    Assert.That(simulation.Frenzy.IsActive, Is.True);
                    Assert.That(simulation.Frenzy.RemainingSeconds, Is.EqualTo(10f).Within(.001f));
                }
                if (step == 5990 || step == 5999)
                {
                    Assert.That(simulation.Elapsed, Is.EqualTo(59.9f).Within(.001f), "Step " + step);
                    Assert.That(simulation.Frenzy.IsActive, Is.True, "Step " + step);
                }
                if (step < 6000) Assert.That(simulation.Finished, Is.False, "Premature timeout at step " + step);
            }
            Assert.That(simulation.Finished, Is.True, "The 6000th centisecond must finish the round.");
            Assert.That(simulation.Elapsed, Is.EqualTo(60f).Within(.001f));
            Assert.That(simulation.TimeUntilTimeout, Is.Zero);
            Assert.That(simulation.Frenzy.IsActive, Is.False);
        }

        [TestCase(CombatRuleset.Legacy, 0f, 1.7f)]
        [TestCase(CombatRuleset.Eronya, 0f, 1.7f)]
        [TestCase(CombatRuleset.Legacy, 60f, 1f)]
        [TestCase(CombatRuleset.Eronya, 60f, 1f)]
        public void MovementAndAttackUseRealDeadlines(CombatRuleset rules, float duration, float expected)
        {
            var mover = Place(rules, BoardSide.Blue, 6, false);
            var target = Place(rules, BoardSide.Red, 4, true);
            Begin(duration, mover, target);
            float travel = -1f;
            simulation.Moved += (unit, from, to) => travel = simulation.MovementSecondsRemaining(unit);
            var contacts = new List<float>();
            simulation.Impacted += (source, victim, amount) =>
            {
                if (source == mover && victim == target && amount > 0) contacts.Add(simulation.Elapsed);
            };
            StepUntil(() => travel >= 0f);
            Assert.That(travel, Is.EqualTo(expected).Within(.001f));
            StepUntil(() => contacts.Count >= 2, 60);
            Assert.That(contacts[1] - contacts[0], Is.EqualTo(expected).Within(.001f));
        }
    }
}
