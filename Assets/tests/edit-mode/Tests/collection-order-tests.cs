using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class CollectionOrderTests
{
    static UnitDefinition Unit(string id,bool hero,int cost)=>new UnitDefinition{Id=id,DisplayName=id,IsMonster=hero,BaseCost=cost};
    static UnitDefinition[] Roster()=>new[]{Unit("rosie",false,4),Unit("bugaloo",true,8),Unit("cael",true,9),Unit("la-minera",false,3),Unit("stein",false,2),Unit("drayven",true,7)};
    [TestCase(CollectionOrder.Faction)][TestCase(CollectionOrder.Type)][TestCase(CollectionOrder.Cost)]
    public void LockedCardsFollowEveryUnlockedCardWithoutLossOrMutation(CollectionOrder order)
    {
        var source=Roster();var before=source.Select(u=>u.Id+"|"+u.BaseCost).ToArray();
        Func<UnitDefinition,bool> owned=u=>u.Id=="rosie"||u.Id=="bugaloo"||u.Id=="la-minera";
        var model=FactionCollectionLayout.Build(source,null,"",order,owned);
        CollectionAssert.AreEquivalent(source,model.Units);
        Assert.IsTrue(model.Units.Take(3).All(owned));Assert.IsTrue(model.Units.Skip(3).All(u=>!owned(u)));
        var locked=model.Groups.Single(g=>g.LockedSection);Assert.AreEqual(3,locked.FirstIndex);Assert.AreEqual(3,locked.Count);
        Assert.Greater(model.Cells[3].y,model.Cells[2].yMax);
        CollectionAssert.AreEqual(before,source.Select(u=>u.Id+"|"+u.BaseCost));
        for(int i=0;i<model.Cells.Length;i++)foreach(var group in model.Groups)Assert.IsFalse(model.Cells[i].Overlaps(group.Header));
    }
    [Test]public void TypesAreLeadersMonstersEronysAndWhelpsWithOnlyOneCopyOfEach()
    {
        var model=FactionCollectionLayout.Build(Roster(),null,"",CollectionOrder.Type);
        CollectionAssert.AreEqual(new[]{"type-0","type-1","type-2","type-3"},model.Groups.Select(g=>g.Id));
        CollectionAssert.AreEqual(new[]{0,0,1,2,3,3},model.Units.Select(FactionCollectionLayout.TypeRank));
    }
    [Test]public void CostUsesDeploymentPriceAndKeepsFreeHeroesFirst()
    {
        var source=Roster();var model=FactionCollectionLayout.Build(source,null,"",CollectionOrder.Cost);
        CollectionAssert.AreEqual(new[]{"heroes","cost-2","cost-3","cost-4"},model.Groups.Select(g=>g.Id));
        CollectionAssert.AreEqual(new[]{0,0,0,2,3,4},model.Units.Select(FactionCollectionLayout.DeploymentCost));
        source.Single(u=>u.Id=="rosie").BaseCost=1;
        Assert.AreEqual("rosie",FactionCollectionLayout.Build(source,false,"",CollectionOrder.Cost).Units[0].Id);
    }
    [Test]public void CyclePreservesFactionAndFixedSlotEligibilityIncludingEmptySections()
    {
        var mode=CollectionOrder.Faction;
        for(int i=0;i<3;i++)
        {
            var model=FactionCollectionLayout.Build(Roster(),true,"naturalis",mode,u=>false);
            CollectionAssert.AreEquivalent(new[]{"cael","bugaloo"},model.Units.Select(u=>u.Id));
            Assert.AreEqual("locked",model.Groups[0].Id);
            Assert.IsEmpty(FactionCollectionLayout.Build(Array.Empty<UnitDefinition>(),null,"",mode).Groups);
            mode=FactionCollectionLayout.Next(mode);
        }
        Assert.AreEqual(CollectionOrder.Faction,mode);
    }
}
