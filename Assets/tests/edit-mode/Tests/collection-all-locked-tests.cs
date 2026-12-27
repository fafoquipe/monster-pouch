using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class CollectionAllLockedTests
{
    [TestCase(CollectionOrder.Faction)][TestCase(CollectionOrder.Type)][TestCase(CollectionOrder.Cost)]
    public void CompletelyLockedRosterKeepsMonstersAndWhelpsAndTypeFilters(CollectionOrder order)
    {
        var source=new[]{new UnitDefinition{Id="cael",DisplayName="Cael",IsMonster=true},
            new UnitDefinition{Id="anuik",DisplayName="Anuik",IsMonster=true},
            new UnitDefinition{Id="stein",DisplayName="Stein",BaseCost=4}};
        var all=FactionCollectionLayout.Build(source,null,"all",order,u=>false);
        CollectionAssert.AreEquivalent(source,all.Units);
        Assert.AreEqual(3,all.Groups.Single(g=>g.LockedSection).Count);
        CollectionAssert.AreEquivalent(source.Where(u=>u.IsMonster),FactionCollectionLayout.Build(source,true,"all",order,u=>false).Units);
        CollectionAssert.AreEquivalent(source.Where(u=>!u.IsMonster),FactionCollectionLayout.Build(source,false,"all",order,u=>false).Units);
        CollectionAssert.AreEquivalent(new[]{"cael","anuik"},FactionCollectionLayout.Build(source,null,"naturalis",order,u=>false).Units.Select(u=>u.Id));
    }
}
