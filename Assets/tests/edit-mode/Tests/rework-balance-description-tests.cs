using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class ReworkBalanceDescriptionTests
    {
        [TestCase("la-minera",2,"damage",11)]
        [TestCase("legionario",1,"attackSpeed",23)]
        [TestCase("legionario",2,"heal",5)]
        [TestCase("protectora-del-mausoleo",0,"reduction",31)]
        [TestCase("protectora-del-mausoleo",2,"extraDuration",1.3f)]
        public void EditedUpgradeValuesSurviveAssetSerializationAndDriveDescription(string id,int slot,string key,float value)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(character);
            var source=character.Upgrades[slot];Assert.NotNull(source);
            var asset=ScriptableObject.Instantiate(source);string path=AssetDatabase.GenerateUniqueAssetPath("Assets/__rework-balance-test.asset");
            try
            {
                var values=AbilityBalance.Resolve(asset.Definition);
                asset.Definition.Parameters=values.Select(p=>new AbilityParameter{Key=p.Key,Value=p.Key==key?value:p.Value}).ToArray();
                AssetDatabase.CreateAsset(asset,path);AssetDatabase.SaveAssets();AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate);
                var loaded=AssetDatabase.LoadAssetAtPath<CharacterAbility>(path);Assert.NotNull(loaded);
                Assert.AreEqual(value,AbilityBalance.Value(loaded.Definition,key,-1));
                StringAssert.Contains(value.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture),
                    GameText.AbilityDescription(loaded.Definition,character.CreateRuntimeDefinition(),true));
            }
            finally{AssetDatabase.DeleteAsset(path);}
        }
        [Test] public void PerSecondAndTriumphDescriptionsUseReadableWords()
        {
            var effect=new TrickDefinition{EffectId="fixture-plain-copy",Description="Alarde: cura 10/S durante 3 segundos."};
            string text=GameText.AbilityDescription(effect,null,true);
            StringAssert.Contains("ALARDE",text);StringAssert.Contains("10 por segundo",text);StringAssert.DoesNotContain("/S",text);
        }
        [TestCase("sepora-kill-power")] [TestCase("baltrik-hunters-fury")]
        [TestCase("tauris-hunger")]
        public void DefeatTriggeredEffectsDisplayTheTriumphCategory(string id)
        {
            var owner=DocumentedRoster.CreateAll().Single(u=>u.Tricks.Any(t=>t?.EffectId==id));
            var ability=owner.Tricks.Single(t=>t?.EffectId==id);
            StringAssert.StartsWith("ALARDE:",GameText.AbilityDescription(ability,owner,true));
            StringAssert.StartsWith("TRIUMPH:",GameText.AbilityDescription(ability,owner,false));
        }
        [Test] public void EditedAreaDescriptionsFollowActualShapeAndDimensions()
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/protectora-del-mausoleo/Character");
            var unit=character.CreateRuntimeDefinition();unit.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=2};
            string before=GameText.AbilityDescription(unit.BaseAbility,unit,true);StringAssert.DoesNotContain("rombo",before);
            unit.BaseAbility.Area.DiamondRadius=4;
            Assert.AreEqual(before,GameText.AbilityDescription(unit.BaseAbility,unit,true));Assert.AreEqual(4,unit.BaseAbility.Area.DiamondRadius);
        }
        [Test] public void MineraMinesAdvertiseTheirCurrentEditedArea()
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");
            var unit=character.CreateRuntimeDefinition();
            unit.Tricks[2].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3,IncludeCenter=true};
            StringAssert.DoesNotContain("3×3",GameText.AbilityDescription(unit.Tricks[2],unit,true));Assert.AreEqual(3,unit.Tricks[2].Area.SquareSize);
        }
        [Test] public void MineraVisualSettingsFlowIntoTheOwnedCombatSnapshot()
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");
            var unit=character.CreateRuntimeDefinition();
            unit.Tricks[0].Parameters=new[]{new AbilityParameter{Key="dustSize",Value=1.5f},
                new AbilityParameter{Key="dustCount",Value=4},new AbilityParameter{Key="burrowDepth",Value=.25f}};
            var owned=new OwnedUnit(unit);owned.Tricks[0]=true;
            var stats=MonsterPouch.Gameplay.Units.UnitStats.FromDefinition(unit,owned);
            Assert.AreEqual(1.5f,stats.AbilityValue("la-minera-veta-expuesta","dustSize",0));
            Assert.AreEqual(4,stats.AbilityValue("la-minera-veta-expuesta","dustCount",0));
            Assert.AreEqual(.25f,stats.AbilityValue("la-minera-veta-expuesta","burrowDepth",0));
        }
        [Test] public void ProtectoraAreaSurvivesInspectorSerializationAndReachesCombat()
        {
            Assert.IsTrue(AbilityAreaCatalog.IsOriginalGeometryParameter("protectora-del-mausoleo-sello-ancestral","range"));
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/protectora-del-mausoleo/Character");
            var copy=ScriptableObject.Instantiate(character.Ability);
            string path=AssetDatabase.GenerateUniqueAssetPath("Assets/__rework-area-test.asset");
            try
            {
                AssetDatabase.CreateAsset(copy,path);
                var serialized=new SerializedObject(copy);var area=serialized.FindProperty("Definition").FindPropertyRelative("Area");
                Assert.NotNull(area);area.FindPropertyRelative("Shape").enumValueIndex=(int)AbilityAreaShape.Diamond;
                area.FindPropertyRelative("DiamondRadius").intValue=2;serialized.ApplyModifiedProperties();
                AssetDatabase.SaveAssets();AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate);
                var definition=character.CreateRuntimeDefinition();definition.BaseAbility=AssetDatabase.LoadAssetAtPath<CharacterAbility>(path).Copy();
                var stats=MonsterPouch.Gameplay.Units.UnitStats.FromDefinition(definition);
                Assert.AreEqual(AbilityAreaShape.Diamond,stats.AreaFor("protectora-del-mausoleo-sello-ancestral").Shape);
                Assert.AreEqual(2,stats.AreaFor("protectora-del-mausoleo-sello-ancestral").DiamondRadius);
            }
            finally{AssetDatabase.DeleteAsset(path);}
        }
    }
}
