using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class PulsosArtworkBindingTests
    {
        [TestCase("pokrak",0,"pokrak-expanded-bubbles")]
        [TestCase("pokrak",1,"pokrak-reinforced-bubbles")]
        [TestCase("pokrak",2,"pokrak-pulse-bubbles")]
        [TestCase("jabalinero",0,"zarek-twin-javelins")]
        [TestCase("jabalinero",1,"zarek-reactive-rage")]
        [TestCase("jabalinero",2,"zarek-growing-pride")]
        public void BothArtworkRoutesKeepTheExactAuthoredUpgradeSprite(string characterId,int slot,string effectId)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+characterId+"/Character");
            Assert.NotNull(character);var upgrade=character.Upgrades[slot];Assert.NotNull(upgrade);
            Assert.AreEqual(effectId,upgrade.Definition.EffectId);Assert.NotNull(upgrade.Icon);
            Assert.AreSame(upgrade.Icon,AbilityUiCatalog.Get(effectId),"Catalog binding must preserve the existing Sprite reference.");
            Assert.AreSame(upgrade.Icon,AbilityArtwork.Get(effectId),"Collection artwork must use that same authored Sprite.");
        }
    }
}
