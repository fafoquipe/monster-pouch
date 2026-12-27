using System;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class RuleEffectArtworkTests
    {
        [Test] public void EveryCatalogEffectResolvesItsAuthoredMedallionAndSeparateCroppedHudSymbol()
        {
            Assert.AreEqual(56,EffectCatalog.All.Length);
            foreach(RuleEffectId id in Enum.GetValues(typeof(RuleEffectId)))
            {
                string full="MonsterPouch/UI/EffectMedallions/"+id,small="MonsterPouch/UI/EffectHud/"+id;
                Assert.AreEqual(full,RuleEffectHudIcons.Reference(id));Assert.AreEqual(small,RuleEffectHudIcons.SmallReference(id));
                var medallion=Resources.Load<Sprite>(full);var symbol=Resources.Load<Sprite>(small);Assert.NotNull(medallion,full);Assert.NotNull(symbol,small);
                Assert.AreSame(medallion,RuleEffectHudIcons.Get(id));Assert.AreSame(symbol,RuleEffectHudIcons.Small(id));Assert.AreNotSame(medallion,symbol);
                Assert.AreSame(medallion,CombatHudSymbols.Get(id));
                Assert.AreNotEqual(HideFlags.HideAndDontSave,medallion.hideFlags);Assert.AreNotEqual(HideFlags.HideAndDontSave,symbol.hideFlags);
            }
        }
    }
}
