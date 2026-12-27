using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class WhelpSupportArtworkTests
    {
        [TestCase("rosie",-1,"rosie-healing-rose")][TestCase("rosie",0,"rosie-haste")][TestCase("rosie",1,"rosie-shield")][TestCase("rosie",2,"rosie-control-immunity")]
        [TestCase("stein",-1,"stein-stun")][TestCase("stein",0,"stein-long-stun")][TestCase("stein",1,"stein-triple")][TestCase("stein",2,"stein-energy-gift")]
        [TestCase("suki",-1,"suki-fish-shield")][TestCase("suki",0,"suki-shield-energy")][TestCase("suki",1,"suki-opening-shield")][TestCase("suki",2,"suki-extra-shield")]
        public void NewKitKeepsTheOriginalArtworkAndHasBothLocalizedSummaries(string characterId,int slot,string savedId)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+characterId+"/Character");Assert.NotNull(character);
            var d=character.CreateRuntimeDefinition();var ability=slot<0?d.BaseAbility:d.Tricks[slot];Assert.AreEqual(savedId,ability.Id);
            var original=AbilityArtwork.Get(savedId);Assert.NotNull(original,"The existing atlas or original Sprite must still be present.");
            Assert.AreSame(original,AbilityArtwork.Get(ability.EffectId));Assert.AreSame(original,AbilityUiCatalog.Get(ability.EffectId));
            Assert.IsTrue(AbilitySummaryDescriptions.HasSummary(ability.EffectId));Assert.IsNotEmpty(ability.NameEs);Assert.IsNotEmpty(ability.NameEn);
            foreach(var spanish in new[]{false,true}){var text=GameText.AbilityDescription(ability,d,spanish);Assert.IsNotEmpty(text);Assert.LessOrEqual(text.Length,260);Assert.That(text,Does.Not.Contain("{").And.Not.Contain("}"));}
        }
    }
}
