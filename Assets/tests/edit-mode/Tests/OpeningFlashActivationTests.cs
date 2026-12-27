using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class OpeningFlashActivationTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        CombatSimulation sim;
        BattleUnit source, enemy;
        int releases;

        [SetUp] public void Setup()
        { releases = 0; root = new GameObject("flash-activation"); board = root.AddComponent<BoardManager>(); board.BuildBoard(); }
        [TearDown] public void Cleanup() { sim?.Stop(); Object.DestroyImmediate(root); }

        static void Set(TrickDefinition ability, string key, float value) => ability.Parameters =
            (ability.Parameters ?? Array.Empty<AbilityParameter>()).Where(p => p.Key != key)
                .Concat(new[] { new AbilityParameter { Key = key, Value = value } }).ToArray();
        static TrickDefinition Effect(UnitDefinition def, string id) =>
            new[] { def.BaseAbility, def.PassiveAbility }.Concat(def.Tricks).First(a => a != null && a.EffectId == id);
        static UnitDefinition Definition(string id)
        {
            var asset = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/" + id + "/Character");
            Assert.NotNull(asset); return asset.CreateRuntimeDefinition();
        }
        BattleUnit Spawn(string id, BoardSide side, UnitStats stats, int x, int y)
        {
            var go = new GameObject(id); go.transform.SetParent(root.transform);
            var unit = go.AddComponent<WhelpUnit>(); unit.Initialize(id, side, stats);
            unit.IsPassiveTrainingTarget = true;
            Assert.IsTrue(board.TryOccupyCell(unit, x, y)); return unit;
        }
        void Begin(string id, string effect, int slot, float activation, bool minraMovement = false)
        {
            var def = Definition(id);
            var ability = Effect(def, effect);
            Set(ability, OpeningFlashTiming.ActivationKey, activation);
            if (effect != OpeningFlashTiming.MinraEffect) Set(ability, "castDuration", 3);
            else { Set(ability, "distance", 5); Set(def.Tricks[0], "entryDuration", .2f); }
            def.EnergyPerAttack = def.EnergyPerSecond = def.EnergyOnDamage = 0;
            var owner = new OwnedUnit(def);
            if (slot >= 0) owner.Tricks[slot] = true;
            if (minraMovement) owner.Tricks[0] = true;
            source = Spawn("source", BoardSide.Blue, UnitStats.FromDefinition(def, owner), 2, 7);
            enemy = Spawn("enemy", BoardSide.Red, new UnitStats(10000, 0), 2, 3);
            sim = new CombatSimulation(board, 27, 1.5f);
            sim.AbilityUsed += (unit, used) => { if (unit == source && used == effect) releases++; };
            // No effect may start during deployment/preparation.
            sim.Step(10);
            Assert.Zero(releases); Assert.IsFalse(source.IsUnderground); Assert.Zero(source.BurrowEntryRemaining);
            sim.Begin(new[] { source, enemy });
        }
        object Actor() => ((IEnumerable)typeof(CombatSimulation).GetField("actors", Hidden).GetValue(sim))
            .Cast<object>().Single(a => ReferenceEquals(a.GetType().GetField("Unit").GetValue(a), source));

        [TestCase("alboguera", "alvora-opening-confusion", 2)]
        [TestCase("atong", "robtron-unshakable", 2)]
        [TestCase("atori", "baltrik-opening-rage", -1)]
        [TestCase("atori", "baltrik-opening-shield", 0)]
        [TestCase("legionario", "legionario-segunda-marcha", 1)]
        [TestCase("stein", "stenko-shared-recharge", 2)]
        [TestCase("suki", "suka-opening-shield", 2)]
        [TestCase("trimol", "trimol-opening-boulder", 2)]
        [TestCase("aky", "aky-opening-flight", 0)]
        [TestCase("tauris", "tauris-mark", 0)]
        public void ExplicitTimeOverridesAnimationAndFiresOnce(string id, string effect, int slot)
        {
            Begin(id, effect, slot, .5f);
            Assert.Zero(releases);
            sim.Step(.4f); Assert.Zero(releases);
            float elapsed = sim.Elapsed;
            for (int i = 0; i < 20; i++) sim.Step(0); // Paused combat supplies no delta.
            Assert.AreEqual(elapsed, sim.Elapsed); Assert.Zero(releases);
            sim.Step(.1f); Assert.AreEqual(1, releases);
            sim.Step(.5f); Assert.AreEqual(1, releases);
        }

        [Test] public void ZeroReleasesAtBeginDespiteLongAnimation()
        { Begin("stein", "stenko-shared-recharge", 2, 0); Assert.AreEqual(1, releases); Assert.Greater(source.Energy, 0); }

        [TestCase(32.4f, 324)] [TestCase(32.9f, 329)] [TestCase(33.4f, 334)]
        [TestCase(33.9f, 339)] [TestCase(34.4f, 344)] [TestCase(34.9f, 349)]
        public void AuthoredTickBoundariesPreserveLegacyTiming(float seconds, int expected)
        {
            const string effect = "stenko-shared-recharge";
            Assert.AreEqual(expected, OpeningFlashTiming.DelayTicks(seconds));
            var def = Definition("stein"); var ability = Effect(def, effect);
            ability.Parameters = ability.Parameters.Where(p => p.Key != OpeningFlashTiming.ActivationKey).ToArray();
            var owner = new OwnedUnit(def); owner.Tricks[2] = true;
            foreach (string key in new[] { "castDuration", "openingDelay" })
            {
                Set(ability, "castDuration", 0); Set(ability, "openingDelay", 0);
                Set(ability, key, seconds);
                var stats = UnitStats.FromDefinition(def, owner);
                int previous = Mathf.Max(AbilityTiming.Ticks(AbilityTiming.Cast(stats, effect)),
                    AbilityTiming.Ticks(stats.AbilityValue(effect, "openingDelay", 0)));
                Assert.AreEqual(expected, previous);
                Assert.AreEqual(previous, OpeningFlashTiming.PreparationTicks(stats, effect));
            }
        }

        [TestCase(0f, 0)] [TestCase(-1f, 0)] [TestCase(.0001f, 1)]
        [TestCase(.35f, 4)] [TestCase(32.4001f, 325)] [TestCase(float.MaxValue, int.MaxValue)]
        public void FractionalActivationRoundsUpAndHugeFiniteValuesSaturate(float seconds, int expected)
        { Assert.AreEqual(expected, OpeningFlashTiming.DelayTicks(seconds)); }

        [Test] public void HighAuthoredActivationDoesNotReleaseBeforeItsTick()
        {
            Begin("stein", "stenko-shared-recharge", 2, 32.4f);
            sim.Step(32.3f); Assert.Zero(releases); Assert.Zero(source.Energy);
            sim.Step(.1f); Assert.AreEqual(1, releases); Assert.Greater(source.Energy, 0);
            sim.Step(.1f); Assert.AreEqual(1, releases);
        }

        [Test] public void RealEnergyIsNotGrantedEarlyAndRoundTwoGetsOneGrant()
        {
            Begin("stein", "stenko-shared-recharge", 2, .5f);
            Assert.Zero(source.Energy); sim.Step(.4f); Assert.Zero(source.Energy);
            sim.Step(.1f); Assert.Greater(source.Energy, 0); Assert.AreEqual(1, releases);
            sim.Stop(); sim.Begin(new[] { source, enemy });
            Assert.Zero(source.Energy); sim.Step(.4f); Assert.AreEqual(1, releases);
            sim.Step(.1f); Assert.AreEqual(2, releases); Assert.Greater(source.Energy, 0);
        }

        [Test] public void TrimarReadiesCounterWithoutLaunchingOrDealingDamage()
        {
            Begin("trimol", "trimol-opening-boulder", 2, .5f);
            int health = enemy.CurrentHealth;
            var actor = Actor(); var attacks = actor.GetType().GetField("Attacks");
            sim.Step(.4f); Assert.AreEqual(0, attacks.GetValue(actor));
            sim.Step(.1f);
            int every = Mathf.RoundToInt(source.BaseStats.AbilityValue("trimol-boulder", "every", 3));
            Assert.AreEqual(every - 1, attacks.GetValue(actor)); Assert.AreEqual(health, enemy.CurrentHealth);
            sim.Step(.5f); Assert.AreEqual(1, releases); Assert.AreEqual(every - 1, attacks.GetValue(actor));
        }

        [Test] public void TwoBaltrikFlashesUseIndependentDeadlines()
        {
            var def = Definition("atori");
            Set(Effect(def, "baltrik-opening-rage"), OpeningFlashTiming.ActivationKey, .2f);
            Set(Effect(def, "baltrik-opening-shield"), OpeningFlashTiming.ActivationKey, .6f);
            var owner = new OwnedUnit(def); owner.Tricks[0] = true;
            source = Spawn("source", BoardSide.Blue, UnitStats.FromDefinition(def, owner), 2, 7);
            enemy = Spawn("enemy", BoardSide.Red, new UnitStats(10000, 0), 2, 3);
            var used = new System.Collections.Generic.List<string>();
            sim = new CombatSimulation(board, 27, 1.5f);
            sim.AbilityUsed += (unit, effect) => { if (unit == source) used.Add(effect); };
            sim.Begin(new[] { source, enemy });
            sim.Step(.2f); CollectionAssert.AreEqual(new[] { "baltrik-opening-rage" }, used);
            sim.Step(.3f); Assert.AreEqual(1, used.Count);
            sim.Step(.1f); CollectionAssert.AreEqual(new[] { "baltrik-opening-rage", "baltrik-opening-shield" }, used);
            sim.Step(.5f); Assert.AreEqual(2, used.Count);
        }

        [Test] public void EronyaActorResetInSameRoundDoesNotRearmIgnarFlash()
        {
            Begin("legionario", "legionario-segunda-marcha", 1, .5f);
            sim.Step(.5f); Assert.AreEqual(1, releases);
            source.ResetForCombat(); sim.Step(1);
            Assert.AreEqual(1, releases, "Module.Begin on reset cannot replay the round's Flash.");
        }

        [TestCase(false)] [TestCase(true)]
        public void MinraEntryWaitsForLogicalTimeIncludingMovementTrick(bool movement)
        {
            Begin("la-minera", OpeningFlashTiming.MinraEffect, -1, .5f, movement);
            // Enable ordinary T1 tick path: it must not bypass the pending Flash.
            source.IsPassiveTrainingTarget = false;
            Assert.Zero(source.BurrowEntryRemaining); Assert.IsFalse(source.IsUnderground);
            sim.Step(.4f); Assert.Zero(source.BurrowEntryRemaining); Assert.IsFalse(source.IsUnderground);
            Assert.AreEqual(7, source.CurrentCell.Y);
            sim.Step(.1f); Assert.Greater(source.BurrowEntryRemaining, 0); Assert.IsFalse(source.IsUnderground);
            sim.Step(.1f); Assert.IsFalse(source.IsUnderground);
            sim.Step(.1f); Assert.IsTrue(source.IsUnderground);
            Assert.Zero(source.BurrowEntryRemaining);
        }

        [Test] public void MinraZeroBeginsEntryAtBeginAndKeepsFiveCellRoute()
        {
            Begin("la-minera", OpeningFlashTiming.MinraEffect, -1, 0);
            Assert.Greater(source.BurrowEntryRemaining, 0);
            int steps = 0;
            sim.Moved += (unit, from, to) => { if (unit == source) { Assert.AreEqual(from.X, to.X); Assert.AreEqual(from.Y - 1, to.Y); steps++; } };
            for (int i = 0; i < 90 && source.CurrentCell.Y > 2; i++) sim.Step(.1f);
            Assert.AreEqual(2, source.CurrentCell.Y); Assert.AreEqual(5, steps);
        }

        [TestCase("death")] [TestCase("stop")] [TestCase("stun")] [TestCase("reset")]
        public void CancellationNeverProducesLateRelease(string reason)
        {
            Begin("stein", "stenko-shared-recharge", 2, .5f);
            sim.Step(.2f);
            if (reason == "death") source.ApplyDamage(source.CurrentHealth);
            if (reason == "stop") sim.Stop();
            if (reason == "stun") { source.IsStunned = true; Actor().GetType().GetField("StunUntil").SetValue(Actor(), 4); }
            if (reason == "reset") source.ResetForCombat();
            sim.Step(.1f); source.IsStunned = false;
            sim.Step(1); Assert.Zero(releases);
        }

        [TestCase(0f)] [TestCase(.75f)] [TestCase(-1f)]
        public void EditorAndJsonRoundtripKeepLogicalTimeAndOtherCustomValues(float value)
        {
            var config = ScriptableObject.CreateInstance<MatchConfig>();
            var restored = ScriptableObject.CreateInstance<MatchConfig>();
            try
            {
                var def = Definition("stein"); var ability = Effect(def, "stenko-shared-recharge");
                Set(ability, "energy", 37); Set(ability, "castDuration", 2.7f);
                config.Units = new[] { def };
                string stableId = ability.Id;
                var inspector = Type.GetType("MonsterPouchBalanceInspector, Assembly-CSharp-Editor");
                Assert.NotNull(inspector);
                using (var serialized = new SerializedObject(config))
                {
                    var prop = serialized.FindProperty("Units").GetArrayElementAtIndex(0)
                        .FindPropertyRelative("Tricks").GetArrayElementAtIndex(2);
                    inspector.GetMethod("StoreOpeningActivation", BindingFlags.Public | BindingFlags.Static)
                        .Invoke(null, new object[] { prop, value });
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                }
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(config), restored);
                var copy = restored.Units[0]; var edited = Effect(copy, "stenko-shared-recharge");
                Assert.AreEqual(stableId, edited.Id);
                Assert.AreEqual(37, AbilityBalance.Value(edited, "energy"));
                Assert.AreEqual(2.7f, AbilityBalance.Value(edited, "castDuration"), .001f);
                var owner = new OwnedUnit(copy); owner.Tricks[2] = true;
                var stats = UnitStats.FromDefinition(copy, owner);
                Assert.AreEqual(Mathf.Max(0, value), stats.AbilityValue(edited.EffectId, OpeningFlashTiming.ActivationKey, -1));
                Assert.AreEqual(value <= 0 ? 0 : 8, OpeningFlashTiming.PreparationTicks(stats, edited.EffectId));
            }
            finally { Object.DestroyImmediate(config); Object.DestroyImmediate(restored); }
        }
    }
}
