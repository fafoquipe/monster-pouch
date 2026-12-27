using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class OpeningFlashEditorWindupTests
    {
        readonly List<Object> objects = new List<Object>();
        int undoGroup;
        string folder;

        static object EditorCall(string type, string method, params object[] arguments)
        {
            var editorType = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType(type)).FirstOrDefault(t => t != null);
            Assert.NotNull(editorType, type);
            var function = editorType.GetMethod(method, BindingFlags.Public | BindingFlags.Static);
            Assert.NotNull(function, method);
            return function.Invoke(null, arguments);
        }
        T New<T>() where T : ScriptableObject
        { var value = ScriptableObject.CreateInstance<T>(); objects.Add(value); return value; }
        static TrickDefinition Flash(string effect = "stenko-shared-recharge", float cast = -1, float opening = 0, float? activation = null)
        {
            var parameters = new List<AbilityParameter> {
                new AbilityParameter { Key = "castDuration", Value = cast },
                new AbilityParameter { Key = "openingDelay", Value = opening },
                new AbilityParameter { Key = "energy", Value = 37 }
            };
            if (activation.HasValue) parameters.Add(new AbilityParameter { Key = OpeningFlashTiming.ActivationKey, Value = activation.Value });
            return new TrickDefinition { Id = "stable-fixture-id", EffectId = effect, Parameters = parameters.ToArray() };
        }
        static AbilityParameter Explicit(TrickDefinition ability) => ability.Parameters.FirstOrDefault(p => p.Key == OpeningFlashTiming.ActivationKey);
        static float Deadline(TrickDefinition ability, float windup) =>
            OpeningFlashTiming.ActivationSeconds(ability, new UnitStats(10, 1, attackWindup: windup).AttackWindup);
        CharacterDefinition Character(float windup)
        {
            var character = New<CharacterDefinition>(); character.InitializeIdentity("flash-editor-fixture");
            character.General = new UnitDefinition { Id = character.Id, AttackWindup = windup, PassiveAbility = Flash("baltrik-opening-rage") };
            character.Attack = New<CharacterAttack>(); character.Attack.Windup = windup;
            character.Ability = New<CharacterAbility>(); character.Ability.Definition = Flash();
            character.Upgrades = Enumerable.Range(0, 3).Select(i => New<CharacterAbility>()).ToArray();
            character.Upgrades[0].Definition = Flash("suka-opening-shield");
            character.Upgrades[1].Definition = Flash("trimol-opening-boulder", activation: 0);
            character.Upgrades[2].Definition = Flash("aky-opening-flight", cast: .2f);
            character.Animations.Basic.PreparationSpeed = 2.3f;
            character.Animations.Main.VisualDuration = 1.7f;
            character.Animations.Tricks[0].RecoverySpeed = 1.4f;
            return character;
        }
        static void ChangeAttack(CharacterDefinition character, float next)
        {
            // Same serialized route used by the nested/standalone attack inspector.
            using (var outer = new SerializedObject(character))
            using (var source = new SerializedObject(character.Attack))
            {
                outer.Update(); source.Update();
                var windup = source.FindProperty("Windup"); float previous = windup.floatValue;
                windup.floatValue = next;
                EditorCall("MonsterPouchAttackEditor", "ApplyAttackWindup", source, character, previous);
                // A parent inspector must not overwrite the separately serialized passive edit.
                outer.ApplyModifiedProperties();
            }
            Undo.FlushUndoRecordObjects();
        }
        [SetUp] public void Setup() { Undo.IncrementCurrentGroup(); undoGroup = Undo.GetCurrentGroup(); }
        [TearDown] public void Cleanup()
        {
            Undo.RevertAllDownToGroup(undoGroup);
            if (!string.IsNullOrEmpty(folder)) AssetDatabase.DeleteAsset(folder);
            foreach (var value in objects) if (value != null) Object.DestroyImmediate(value);
            objects.Clear(); folder = null;
        }

        [TestCase(.7f, .7f)] [TestCase(.01f, .1f)]
        public void AttackEditCapturesAllAuthoredOwnersAndUndoRedoTogether(float previous, float expected)
        {
            var character = Character(previous);
            string animation = JsonUtility.ToJson(character.Animations);
            string unchangedTricks = JsonUtility.ToJson(character.Upgrades[1]) + JsonUtility.ToJson(character.Upgrades[2]);
            Assert.IsNull(Explicit(character.Ability.Definition));
            ChangeAttack(character, 1.2f);
            foreach (var effect in new[] { character.General.PassiveAbility, character.Ability.Definition, character.Upgrades[0].Definition })
            {
                Assert.AreEqual(expected, Explicit(effect).Value, .00001f);
                Assert.AreEqual(expected, Deadline(effect, 1.2f), .00001f);
                Assert.AreEqual("stable-fixture-id", effect.Id);
                Assert.AreEqual(-1, effect.Parameters.First(p => p.Key == "castDuration").Value);
                Assert.AreEqual(37, effect.Parameters.First(p => p.Key == "energy").Value);
            }
            Assert.AreEqual(unchangedTricks, JsonUtility.ToJson(character.Upgrades[1]) + JsonUtility.ToJson(character.Upgrades[2]));
            Assert.AreEqual(animation, JsonUtility.ToJson(character.Animations));
            Undo.IncrementCurrentGroup(); Undo.PerformUndo();
            Assert.AreEqual(previous, character.Attack.Windup);
            Assert.IsNull(Explicit(character.General.PassiveAbility));
            Assert.IsNull(Explicit(character.Ability.Definition));
            Assert.IsNull(Explicit(character.Upgrades[0].Definition));
            Undo.PerformRedo();
            Assert.AreEqual(1.2f, character.Attack.Windup);
            Assert.AreEqual(expected, Explicit(character.General.PassiveAbility).Value, .00001f);
            Assert.AreEqual(expected, Explicit(character.Ability.Definition).Value, .00001f);
            Assert.AreEqual(expected, Explicit(character.Upgrades[0].Definition).Value, .00001f);
        }

        [Test]
        public void NoWindupChangeDoesNotMigrateAndSavedOwnersKeepTheirGuids()
        {
            var character = Character(.7f);
            folder = "Assets/__FlashEditorWindup_" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder("Assets", folder.Substring("Assets/".Length));
            var assets = new Object[] { character, character.Attack, character.Ability }.Concat(character.Upgrades).ToArray();
            for (int i = 0; i < assets.Length; i++) AssetDatabase.CreateAsset(assets[i], folder + "/" + i + ".asset");
            AssetDatabase.SaveAssets();
            var paths = assets.Select(AssetDatabase.GetAssetPath).ToArray();
            var guids = paths.Select(AssetDatabase.AssetPathToGUID).ToArray();
            ChangeAttack(character, .7f);
            Assert.IsNull(Explicit(character.General.PassiveAbility)); Assert.IsNull(Explicit(character.Ability.Definition));
            ChangeAttack(character, 1.2f); AssetDatabase.SaveAssets();
            foreach (string path in paths) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var reloaded = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(paths[0]);
            Assert.AreEqual(.7f, Explicit(reloaded.General.PassiveAbility).Value, .00001f);
            Assert.AreEqual(.7f, Explicit(reloaded.Ability.Definition).Value, .00001f);
            Assert.AreEqual(.7f, Explicit(reloaded.Upgrades[0].Definition).Value, .00001f);
            Assert.AreEqual(1.2f, reloaded.Attack.Windup);
            Assert.AreEqual(2.3f, reloaded.Animations.Basic.PreparationSpeed);
            CollectionAssert.AreEqual(guids, paths.Select(AssetDatabase.AssetPathToGUID).ToArray());
        }

        [TestCase(.7f)] [TestCase(.01f)]
        public void LegacyUnitEditPreservesBasePassiveTricksAndUndo(float previous)
        {
            var config = New<MatchConfig>();
            config.Units = new[] { new UnitDefinition { AttackWindup = previous, BaseAbility = Flash(),
                PassiveAbility = Flash("baltrik-opening-rage"), MonsterUpgrade = Flash("baltrik-opening-shield"), Tricks = new[] { Flash("suka-opening-shield"),
                    Flash("trimol-opening-boulder", activation: 0), Flash("aky-opening-flight", cast: .2f) } } };
            using (var source = new SerializedObject(config))
            {
                var unit = source.FindProperty("Units").GetArrayElementAtIndex(0);
                unit.FindPropertyRelative("AttackWindup").floatValue = 1.2f;
                EditorCall("MonsterPouchBalanceInspector", "PreserveUnitOpeningBeforeAttackWindup", unit, previous);
                source.ApplyModifiedProperties();
            }
            Undo.FlushUndoRecordObjects();
            float expected = Mathf.Max(.1f, previous);
            foreach (var effect in new[] { config.Units[0].BaseAbility, config.Units[0].PassiveAbility, config.Units[0].MonsterUpgrade, config.Units[0].Tricks[0] })
                Assert.AreEqual(expected, Explicit(effect).Value, .00001f);
            Assert.Zero(Explicit(config.Units[0].Tricks[1]).Value); Assert.IsNull(Explicit(config.Units[0].Tricks[2]));
            Undo.IncrementCurrentGroup(); Undo.PerformUndo();
            Assert.AreEqual(previous, config.Units[0].AttackWindup);
            Assert.IsNull(Explicit(config.Units[0].BaseAbility)); Assert.IsNull(Explicit(config.Units[0].PassiveAbility));
            Assert.IsNull(Explicit(config.Units[0].MonsterUpgrade));
            Undo.PerformRedo(); Assert.AreEqual(expected, Explicit(config.Units[0].Tricks[0]).Value, .00001f);
        }

        [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(float.NegativeInfinity)]
        public void InvalidExplicitDeadlineKeepsItsEffectiveFallback(float invalid)
        {
            var character = Character(.7f); character.Ability.Definition = Flash(opening: 1.1f, activation: invalid);
            ChangeAttack(character, 1.8f);
            Assert.AreEqual(1.1f, Explicit(character.Ability.Definition).Value, .00001f);
        }
        [TestCase(0f)] [TestCase(-1f)] [TestCase(.9f)]
        public void FiniteExplicitDeadlineIsNeverOverwritten(float activation)
        {
            var character = Character(.7f); character.Ability.Definition = Flash(activation: activation);
            ChangeAttack(character, 1.8f);
            Assert.AreEqual(activation, Explicit(character.Ability.Definition).Value);
        }
        [Test]
        public void MinraAndNonFlashAreNotMigrated()
        {
            var character = Character(.7f); character.Ability.Definition = Flash(OpeningFlashTiming.MinraEffect);
            character.Upgrades[0].Definition = Flash("flo-flower");
            ChangeAttack(character, 1.8f);
            Assert.IsNull(Explicit(character.Ability.Definition)); Assert.IsNull(Explicit(character.Upgrades[0].Definition));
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
        [TestCase("la-minera", OpeningFlashTiming.MinraEffect, -1)]
        public void SharedActivationControlRoundtripsZeroOnTheElevenActualFlashOwners(string id, string effectId, int slot)
        {
            var actual = Resources.Load<CharacterDefinition>("MonsterPouch/Characters/" + id + "/Character");
            Assert.NotNull(actual);
            // Clone the actual serialized owners, never mutate catalogue assets.
            ScriptableObject copy; string path;
            if (slot >= 0) { copy = Object.Instantiate(actual.Upgrades[slot]); path = "Definition"; }
            else if (actual.Ability != null && actual.Ability.Definition.EffectId == effectId)
            { copy = Object.Instantiate(actual.Ability); path = "Definition"; }
            else { copy = Object.Instantiate(actual); path = "General.PassiveAbility"; }
            objects.Add(copy);
            var before = copy is CharacterAbility skill ? skill.Definition : ((CharacterDefinition)copy).General.PassiveAbility;
            Assert.AreEqual(effectId, before.EffectId);
            string stableId = before.Id; var oldParameters = before.Parameters.Where(p => p.Key != OpeningFlashTiming.ActivationKey)
                .Select(p => p.Key + "=" + p.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            using (var source = new SerializedObject(copy))
            {
                EditorCall("MonsterPouchBalanceInspector", "StoreOpeningActivation", source.FindProperty(path), 0f);
                source.ApplyModifiedProperties();
            }
            var roundtrip = copy is CharacterAbility ? (ScriptableObject)New<CharacterAbility>() : New<CharacterDefinition>();
            EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(copy), roundtrip);
            var restored = roundtrip is CharacterAbility result ? result.Definition : ((CharacterDefinition)roundtrip).General.PassiveAbility;
            Assert.AreEqual(stableId, restored.Id); Assert.Zero(Explicit(restored).Value);
            Assert.Zero(Deadline(restored, actual.Attack.Windup));
            CollectionAssert.AreEqual(oldParameters, restored.Parameters.Where(p => p.Key != OpeningFlashTiming.ActivationKey)
                .Select(p => p.Key + "=" + p.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)).ToArray());
        }

        [Test]
        public void VisualCaptureUsesEffectiveWindupWithoutChangingTheAnimationProfile()
        {
            var character = Character(.01f); string profile = JsonUtility.ToJson(character.Animations);
            using (var source = new SerializedObject(character.Ability))
            {
                float prior = (float)EditorCall("MonsterPouchBalanceInspector", "OpeningActivationSeconds", character.Ability.Definition, .01f);
                var parameters = source.FindProperty("Definition.Parameters");
                parameters.GetArrayElementAtIndex(0).FindPropertyRelative("Value").floatValue = 2;
                EditorCall("MonsterPouchBalanceInspector", "StoreOpeningActivation", source.FindProperty("Definition"), prior);
                source.ApplyModifiedProperties();
            }
            Assert.AreEqual(.1f, Explicit(character.Ability.Definition).Value, .00001f);
            Assert.AreEqual(profile, JsonUtility.ToJson(character.Animations));
        }
    }
}
