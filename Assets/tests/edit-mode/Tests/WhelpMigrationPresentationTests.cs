using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using NUnit.Framework;
using UnityEngine;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class WhelpMigrationPresentationTests
    {
        [Test] public void RelativeEditorUsesTheEditedFloruBaseThroughItsStableProgressId()
        {
            var owner=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/flo/Character").CreateRuntimeDefinition();Assert.AreEqual("flo-flower",owner.BaseAbility.Id);Assert.AreEqual(FloruReworkDefinition.Main,owner.BaseAbility.EffectId);owner.BaseAbility.Parameters=new[]{new AbilityParameter{Key="heal",Value=25}};
            Assert.AreEqual(15,AbilityBalance.ParameterEditorValue("flo-flower-heal","heal",40,owner));Assert.AreEqual(32,AbilityBalance.ParameterStoredValue("flo-flower-heal","heal",7,owner));
        }
        [Test] public void AuthoredDescriptionReferencesResolveStableIdsAfterEffectMigration()
        {
            var owner=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/flo/Character").CreateRuntimeDefinition();owner.BaseAbility.Parameters=new[]{new AbilityParameter{Key="heal",Value=25}};var upgrade=owner.Tricks[0];upgrade.Parameters=new[]{new AbilityParameter{Key="heal",Value=40}};
            string text=AbilityBalance.FormatDescription(upgrade,owner,"{heal:delta:flo-flower:heal}");Assert.AreEqual("+15",text);
            string byEffect=AbilityBalance.FormatDescription(upgrade,owner,"{heal:delta:floru-daisy:heal}");Assert.AreEqual(text,byEffect);
        }
    }
}
