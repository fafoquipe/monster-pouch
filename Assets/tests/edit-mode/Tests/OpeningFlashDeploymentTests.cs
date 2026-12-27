using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class OpeningFlashDeploymentTests
    {
        const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject root;
        BoardManager board;
        CombatSimulation simulation;
        readonly List<string> releases = new List<string>();

        [SetUp] public void Setup()
        {
            releases.Clear();
            root = new GameObject("opening-flash-deployment");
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

        static void Set(TrickDefinition ability, string name, float value)
        {
            ability.Parameters = (ability.Parameters ?? Array.Empty<AbilityParameter>())
                .Where(p => p.Key != name).Concat(new[] { new AbilityParameter { Key = name, Value = value } }).ToArray();
        }

        (BattleUnit source, BattleUnit enemy) Begin(string id, string effect, int slot, float cast = .3f)
        {
            var character = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/" + id + "/Character");
            Assert.IsNotNull(character, "Missing authored character " + id);
            // CreateRuntimeDefinition deep-copies data; fixture edits must not mutate Resources.
            var definition = character.CreateRuntimeDefinition();
            var ability = new[] { definition.BaseAbility, definition.PassiveAbility }.Concat(definition.Tricks)
                .First(a => a != null && a.EffectId == effect);
            Set(ability, "castDuration", cast);
            Set(ability, "openingDelay", .2f);
            // openingDelay belongs only to effects already supporting that saved parameter.
            if (effect != "alvora-opening-confusion" && effect != "stenko-shared-recharge" &&
                effect != "suka-opening-shield")
                ability.Parameters = ability.Parameters.Where(p => p.Key != "openingDelay").ToArray();
            var owner = new OwnedUnit(definition);
            if (slot >= 0) owner.Tricks[slot] = true;
            var source = Spawn(id, BoardSide.Blue, 2, 7, UnitStats.FromDefinition(definition, owner));
            var enemy = Spawn("enemy", BoardSide.Red, 2, 3, new UnitStats(1000, 0));
            simulation = new CombatSimulation(board, 12, 1.5f);
            simulation.AbilityUsed += (unit, released) => { if (unit == source) releases.Add(released); };
            simulation.Begin(new[] { source, enemy });
            return (source, enemy);
        }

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
        public void ActualFlashPreparesThenReleasesExactlyOnce(string id, string effect, int slot)
        {
            var pair = Begin(id, effect, slot);
            Assert.IsFalse(releases.Contains(effect), "The deployed formation must be visible before release.");
            var pose = simulation.CaptureActionPreparation(pair.source);
            Assert.AreSame(pair.source, pose.Source);
            Assert.IsTrue(pose.IsOpeningFlash);
            simulation.Step(.2f);
            Assert.IsFalse(releases.Contains(effect));
            simulation.Step(.1f);
            Assert.AreEqual(1, releases.Count(e => e == effect), "cast .3 and openingDelay .2 overlap.");
            simulation.Step(.5f);
            Assert.AreEqual(1, releases.Count(e => e == effect));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void DeathOrStopCancelsTheUnreleasedFlash(bool stop)
        {
            var pair = Begin("stein", "stenko-shared-recharge", 2);
            if (stop) simulation.Stop();
            else pair.source.ApplyDamage(pair.source.CurrentHealth);
            simulation.Step(1);
            Assert.IsFalse(releases.Contains("stenko-shared-recharge"));
        }

        [Test] public void StunDuringWindupCancelsInsteadOfReapplyingOnEveryTick()
        {
            var pair = Begin("atong", "robtron-unshakable", 2, 3f);
            var actor = Actor(pair.source);
            actor.GetType().GetField("StunUntil").SetValue(actor, 5);
            typeof(BattleUnit).GetProperty("IsStunned").SetValue(pair.source, true);
            simulation.Step(.6f);
            Assert.IsFalse(releases.Contains("robtron-unshakable"));
            Assert.LessOrEqual((int)actor.GetType().GetField("AbilityMotionUntil").GetValue(actor),6);
        }

        [Test] public void ANewRoundClearsPendingWorkAndHasOneNewRelease()
        {
            var pair = Begin("stein", "stenko-shared-recharge", 2);
            simulation.Step(.1f);
            simulation.Stop();
            simulation.Begin(new[] { pair.source, pair.enemy });
            simulation.Step(.2f);
            Assert.IsFalse(releases.Contains("stenko-shared-recharge"));
            simulation.Step(.1f);
            Assert.AreEqual(1, releases.Count(e => e == "stenko-shared-recharge"));
        }

        [Test] public void RobtronHasNoOpeningImmunityBeforeItsRelease()
        {
            var pair = Begin("atong", "robtron-unshakable", 2);
            var method = typeof(CombatSimulation).GetMethod("ControlImmunityUntil", Hidden);
            Assert.AreEqual(0, method.Invoke(simulation, new[] { Actor(pair.source) }));
            simulation.Step(.3f);
            Assert.Greater((int)method.Invoke(simulation, new[] { Actor(pair.source) }), 3);
        }

        [Test] public void EditedZeroPreparationRemainsAnImmediateFlash()
        {
            var pair = Begin("atong", "robtron-unshakable", 2, 0);
            Assert.AreEqual(1, releases.Count(e => e == "robtron-unshakable"));
        }

        [TestCase(3.6f, 4f)]
        [TestCase(1e20f, 9f)]
        public void FlashTimingPreservesCoreNormalizationOfNonTimingParameters(float edited, float expected)
        {
            var ability = DocumentedRoster.CreateTauris().Tricks[0];
            Set(ability, "range", edited);
            Set(ability, "castDuration", .4f);
            var resolved = AbilityBalance.Resolve(ability);
            Assert.AreEqual(expected, resolved.Single(p => p.Key == "range").Value);
            Assert.AreEqual(.4f, resolved.Single(p => p.Key == "castDuration").Value);
        }

        [Test] public void FlashTimingDoesNotReinterpretAlreadyResolvedFields()
        {
            var ability = DocumentedRoster.CreateTauris().Tricks[0];
            Set(ability, "range", 3.6f);
            Set(ability, "castDuration", .9f);
            var core = new[] {
                new AbilityParameter { Key = "range", Value = 4 },
                new AbilityParameter { Key = "castDuration", Value = .3f },
                new AbilityParameter { Key = "damageOverride", Value = -1 }
            };
            var resolved = OpeningFlashTiming.Resolve(ability, core);
            Assert.AreEqual(4, resolved.Single(p => p.Key == "range").Value);
            Assert.AreEqual(.3f, resolved.Single(p => p.Key == "castDuration").Value);
            Assert.AreEqual(-1, resolved.Single(p => p.Key == "damageOverride").Value);
        }

        [Test] public void CanonicalSukaStartsWithPreparationAndAcceptsALaterExplicitZero()
        {
            var definition = DocumentedRoster.CreateSuki();
            var ability = definition.Tricks.Single(a => a.EffectId == "suka-opening-shield");
            Assert.AreEqual(.2f, AbilityBalance.Value(ability, "castDuration"));
            Set(ability, "castDuration", 0);
            Assert.AreEqual(0, AbilityBalance.Value(ability, "castDuration"));
        }

        [Test] public void ClassicFigureConsumesFlashPoseWithoutReclassifyingItsNormalActions()
        {
            var pair=Begin("atong","robtron-unshakable",2);
            Assert.IsFalse(pair.source.BaseStats.UsesEronyaRules);
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/atong/Character");
            var view=pair.source.gameObject.AddComponent<UnitPresentation>();
            view.Configure(pair.source,null,character.Visuals);
            view.BindActionPreparation(()=>simulation.CaptureActionPreparation(pair.source),character.CreateRuntimeDefinition().BaseAbility.EffectId);
            simulation.Step(.1f);view.AdvancePresentation(0);
            var pose=(CombatActionPreparation)typeof(UnitPresentation).GetField("actionPreparation",Hidden).GetValue(view);
            Assert.AreSame(pair.source,pose.Source);Assert.IsTrue(pose.IsOpeningFlash);
            Assert.That(pose.Progress,Is.GreaterThan(0).And.LessThan(1));
            Assert.IsFalse(releases.Contains("robtron-unshakable"));
            simulation.Step(.7f);view.AdvancePresentation(0);
            pose=(CombatActionPreparation)typeof(UnitPresentation).GetField("actionPreparation",Hidden).GetValue(view);
            Assert.IsNull(pose.Source);Assert.IsFalse(pair.source.BaseStats.UsesEronyaRules);
        }

        object Actor(BattleUnit unit) =>
            ((IEnumerable)typeof(CombatSimulation).GetField("actors", Hidden).GetValue(simulation))
                .Cast<object>().Single(a => (BattleUnit)a.GetType().GetField("Unit").GetValue(a) == unit);
    }
}
