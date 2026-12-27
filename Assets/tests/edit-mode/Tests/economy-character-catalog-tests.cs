using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

public sealed class EconomyCharacterCatalogTests
{
    [Test] public void ProductionRuntimeRosterKeepsFortyFourRandomDropsAndSeparateVictoryUnlock()
    {
        var asset=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
        Assert.That(asset,Is.Not.Null);
        var config=asset.CreateRuntimeConfig();
        try {
            Assert.DoesNotThrow(()=>EconomyCharacterCatalog.Validate(config));
            var drops=EconomyCharacterCatalog.Worlds.SelectMany(w=>w.CharacterIds).ToArray();
            Assert.That(drops.Length,Is.EqualTo(44));
            Assert.That(drops,Does.Not.Contain("miko"));
#if ERONYA_BOT_BETA
            CollectionAssert.AreEquivalent(config.Units.Select(u=>u.Id),drops);
#else
            CollectionAssert.AreEquivalent(config.Units.Select(u=>u.Id),drops.Concat(new[]{"miko"}));
            Assert.AreEqual("naturalis",EconomyCharacterCatalog.FactionOf("miko"));
            Assert.AreEqual(EconomyCharacterCategory.Whelp,EconomyCharacterCatalog.CategoryOf(config.Get("miko")));
#endif
            CollectionAssert.AreEqual(new[]{9,10,8,8,9},EconomyCharacterCatalog.Worlds.Select(w=>w.CharacterIds.Length));
        } finally { Object.DestroyImmediate(config); }
    }
    [TestCase("bugaloo","aquarion")]
    [TestCase("tauris","geothar")]
    [TestCase("popow","volkanar")]
    [TestCase("anuik","naturalis")]
    [TestCase("kazuru","naturalis")]
    [TestCase("sepora","aireola")]
    public void ReassignmentKeepsTheExistingStableId(string id,string faction)
        =>Assert.That(EconomyCharacterCatalog.FactionOf(id),Is.EqualTo(faction));
    [Test] public void PresentationCannotMutateTheSharedEconomyRoster()
    {
        var first=EconomyCharacterCatalog.Worlds;
        first[0].CharacterIds[0]="tampered";first[0].Id="tampered";
        Assert.That(EconomyCharacterCatalog.Worlds[0].Id,Is.EqualTo("naturalis"));
        Assert.That(EconomyCharacterCatalog.Worlds.SelectMany(w=>w.CharacterIds),Does.Not.Contain("tampered"));
    }
    [Test] public void RoyalIsARewardTierAndNotACharacterFaction()
        =>Assert.That(EconomyCharacterCatalog.Worlds.Select(w=>w.Id),Does.Not.Contain("royal"));
}
