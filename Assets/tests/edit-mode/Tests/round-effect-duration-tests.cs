using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class RoundEffectDurationTests
    {
        [TestCase(0f, 0)]
        [TestCase(39.9f, 399)]
        [TestCase(40f, 693)]
        [TestCase(65f, 693)]
        public void UsesAuthoredSecondsOrTheRemainingRound(float value, int expectedTicks)
        {
            // An extended training round ends at tick 752. The effect starts at 60.
            Assert.AreEqual(expectedTicks, RoundEffectDuration.DurationTicks(value, 60, 752));
        }

        [TestCase("duration", true)]
        [TestCase("burnDuration", true)]
        [TestCase("tickInterval", false)]
        [TestCase("castDuration", false)]
        [TestCase("stationarySeconds", false)]
        [TestCase("cooldown", false)]
        [TestCase("damage", false)]
        public void OnlyEffectLifetimesUseTheRoundThreshold(string key, bool isDuration)
        {
            Assert.AreEqual(isDuration, RoundEffectDuration.IsDurationParameter(key));
        }

        [Test] public void LastTickOfRoundIsInclusive()
        {
            Assert.AreEqual(1, RoundEffectDuration.DurationTicks(40, 400, 400));
            Assert.AreEqual(0, RoundEffectDuration.DurationTicks(40, 401, 400));
        }

        [TestCase(39.9f, false)]
        [TestCase(40f, true)]
        [TestCase(52f, true)]
        public void CastShieldRespectsTheThresholdInAnExtendedRound(float duration, bool staysActive)
        {
            var scene = new GameObject("Extended shield round");
            CombatSimulation combat = null;
            try
            {
                var board = scene.AddComponent<BoardManager>();
                board.BuildBoard();
                BattleUnit Place(UnitDefinition definition, BoardSide side, int x, int y)
                {
                    var go = new GameObject(definition.Id);
                    go.transform.SetParent(scene.transform);
                    definition.MaxHealth = 50000;
                    definition.AttackInterval = definition.MoveInterval = 100;
                    definition.EnergyOnDamage = definition.EnergyPerAttack = definition.EnergyPerSecond = 0;
                    var unit = go.AddComponent<WhelpUnit>();
                    unit.Initialize(go.name, side, UnitStats.FromDefinition(definition, new OwnedUnit(definition)));
                    Assert.IsTrue(board.TryOccupyCell(unit, x, y));
                    return unit;
                }
                var source = DocumentedRoster.CreatePokrak();
                source.BaseAbility.Parameters = new[] { new AbilityParameter { Key = "duration", Value = duration } };
                var caster = Place(source, BoardSide.Blue, 1, 7);
                var enemy = Place(new UnitDefinition { Id = "duration-target" }, BoardSide.Red, 4, 1);
                combat = new CombatSimulation(board);
                typeof(CombatSimulation).GetProperty("TimeoutTickLimit", BindingFlags.NonPublic | BindingFlags.Instance)
                    .SetValue(combat, 800);
                combat.Begin(new[] { caster, enemy });
                caster.AddEnergy(caster.BaseStats.EnergyMax);
                combat.Step(1);
                Assert.Greater(combat.PokrakBubbleReduction(caster), 0, "The actual cast must apply its shield.");
                combat.Step(55);
                Assert.IsFalse(combat.Finished, "The training round must still be running.");
                Assert.AreEqual(staysActive, combat.PokrakBubbleReduction(caster) > 0);
                combat.Stop();
                Assert.AreEqual(0, combat.PokrakBubbleReduction(caster));
            }
            finally
            {
                combat?.Stop();
                Object.DestroyImmediate(scene);
            }
        }
    }
}
