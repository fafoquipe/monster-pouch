using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest]public IEnumerator CollectionOrderCyclesInOneTapWithoutChangingDeckOrFaction()
    {
        ui.OpenCollection();yield return null;yield return null;
        string deck=CollectionDecks.Serialize();var initial=CurrentCollectionWindow.ItemIds.ToArray();
        Assert.That(CollectionButton("Collection order cycle").GetComponentInChildren<Text>().text,Does.Contain("FACCIÓN"));
        CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
        Assert.That(CollectionButton("Collection order cycle").GetComponentInChildren<Text>().text,Does.Contain("TIPO"));
        var ranks=CurrentCollectionWindow.ItemIds.Select(id=>FactionCollectionLayout.TypeRank(ui.Match.Config.Get(id))).ToArray();
        CollectionAssert.AreEqual(ranks.OrderBy(x=>x),ranks);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Collection faction popup"));
        yield return new WaitForEndOfFrame();SaveFactionCollection("organizacion-tipo");
        CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
        Assert.That(CollectionButton("Collection order cycle").GetComponentInChildren<Text>().text,Does.Contain("COSTO"));
        var costs=CurrentCollectionWindow.ItemIds.Select(id=>FactionCollectionLayout.DeploymentCost(ui.Match.Config.Get(id))).ToArray();
        CollectionAssert.AreEqual(costs.OrderBy(x=>x),costs);
        yield return new WaitForEndOfFrame();SaveFactionCollection("organizacion-costo");
        CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
        CollectionAssert.AreEqual(initial,CurrentCollectionWindow.ItemIds);
        CollectionButton("Collection faction filter").onClick.Invoke();yield return null;
        CollectionButton("Collection faction aquarion").onClick.Invoke();yield return null;
        var filtered=CurrentCollectionWindow.ItemIds.ToArray();
        for(int i=0;i<3;i++)
        {
            CollectionButton("Collection order cycle").onClick.Invoke();yield return null;
            CollectionAssert.AreEquivalent(filtered,CurrentCollectionWindow.ItemIds);
            Assert.IsTrue(CurrentCollectionWindow.ItemIds.All(id=>BriefCollectionFilter.FactionOf(id)=="aquarion"));
        }
        Assert.AreEqual(deck,CollectionDecks.Serialize());
    }

    [UnityTest]public IEnumerator CollectionLockedSectionStaysAtBottomInEveryOrder()
    {
        ui.OpenCollection();yield return null;yield return null;
        var field=typeof(LocalGameUI).GetField("guestProfile",BindingFlags.Instance|BindingFlags.NonPublic);
        var original=field.GetValue(ui);string deck=CollectionDecks.Serialize();
        var owned=new[]{"bugaloo","rosie","la-minera"};
        var fixture=new LocalGuestProfile{CollectionMode=GuestCollectionMode.StarterInventory,
            CharacterUnlocks=owned.Select(id=>new GuestCharacterUnlockReceipt{CharacterId=id}).ToList()};
        field.SetValue(ui,fixture);
        try
        {
            for(int i=0;i<3;i++)
            {
                CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
                var ids=CurrentCollectionWindow.ItemIds.ToArray();
                CollectionAssert.AreEquivalent(owned,ids.Take(owned.Length));
                Assert.IsTrue(ids.Skip(owned.Length).All(id=>!owned.Contains(id)));
                Assert.IsNotNull(CollectionPart("Faction heading locked"));
                Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(ids[owned.Length]));yield return null;
                var card=CollectionPart("loadout-"+ids[owned.Length]);
                Assert.IsTrue(card.GetComponentsInChildren<Text>().Any(t=>t.text=="NO DESBLOQUEADO"));
                Assert.AreEqual(deck,CollectionDecks.Serialize());
                yield return new WaitForEndOfFrame();SaveFactionCollection("organizacion-bloqueados-"+i);
            }
        }
        finally{field.SetValue(ui,original);}
    }
}
