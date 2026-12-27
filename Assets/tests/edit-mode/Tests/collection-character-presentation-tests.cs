using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class CollectionCharacterPresentationTests
{
    [TestCase("cael",true,false,CollectionCharacterArtwork.Grayscale,true)]
    [TestCase("guarda-veterano",false,false,CollectionCharacterArtwork.Grayscale,true)]
    [TestCase("kazuru",true,false,CollectionCharacterArtwork.Silhouette,false)]
    [TestCase("stein",false,false,CollectionCharacterArtwork.Silhouette,false)]
    [TestCase("cael",true,true,CollectionCharacterArtwork.Color,true)]
    [TestCase("guarda-veterano",false,true,CollectionCharacterArtwork.Color,true)]
    [TestCase("kazuru",true,true,CollectionCharacterArtwork.Color,true)]
    [TestCase("stein",false,true,CollectionCharacterArtwork.Color,true)]
    public void LockedAndOwnedPresentationUsesNarrativeCategory(string id,bool hero,bool owned,
        CollectionCharacterArtwork artwork,bool inspect)
    {
        var unit=new UnitDefinition{Id=id,IsMonster=hero,DisplayName="Editable name"};
        Assert.AreEqual(artwork,CollectionCharacterPresentation.Artwork(unit,owned));
        Assert.AreEqual(inspect,CollectionCharacterPresentation.CanInspect(unit,owned));
    }

    [Test] public void CanonicalRosterKeepsFiveLeadersFifteenEronysSixMonstersAndNineteenWhelps()
    {
        var units=DocumentedRoster.CreateAll();
        Assert.AreEqual(45,units.Length);
        Assert.AreEqual(5,units.Count(u=>u.IsMonster&&CollectionCharacterPresentation.IsEronyOrLeader(u)));
        Assert.AreEqual(15,units.Count(u=>!u.IsMonster&&CollectionCharacterPresentation.IsEronyOrLeader(u)));
        Assert.AreEqual(6,units.Count(u=>u.IsMonster&&!CollectionCharacterPresentation.IsEronyOrLeader(u)));
        Assert.AreEqual(19,units.Count(u=>!u.IsMonster&&!CollectionCharacterPresentation.IsEronyOrLeader(u)));
        foreach(var unit in units)
        {
            Assert.AreEqual(CollectionCharacterArtwork.Color,CollectionCharacterPresentation.Artwork(unit,true),unit.Id);
            Assert.IsTrue(CollectionCharacterPresentation.CanInspect(unit,true),unit.Id);
        }
    }

    [Test] public void EditableNamesCannotGrantAccessOrHideALeader()
    {
        Assert.IsFalse(CollectionCharacterPresentation.CanInspect(new UnitDefinition{Id="kazuru",DisplayName="Cael",IsMonster=true},false));
        Assert.IsTrue(CollectionCharacterPresentation.CanInspect(new UnitDefinition{Id="cael",DisplayName="Kazuru",IsMonster=true},false));
        Assert.IsFalse(CollectionCharacterPresentation.CanInspect(null,true));
        Assert.IsFalse(CollectionCharacterPresentation.CanInspect(new UnitDefinition{Id="future-unknown",IsMonster=true},false));
    }

    // Native EditMode case: uses isolated real stores and the real deck/purchase
    // validators. Browsing public sheets must never become ownership or a purchase.
    [Test] public void PublicSheetEligibilityCannotEquipOrPurchaseALockedCharacter()
    {
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        string parent=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchPublicCollectionTests"))+Path.DirectorySeparatorChar;
        string directory=Path.Combine(parent,Guid.NewGuid().ToString("N"));
        try
        {
            var store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
            string starter=StarterRoster.QuickMonsters[0];
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(config,starter));
            var profile=store.Reload();
            var available=profile.GetOwnedCharacterIds().ToArray();
            var pieces=profile.GetAvailableWhelpIds(config).ToArray();
            var heroes=available.Where(id=>config.Get(id)?.IsMonster==true).ToArray();
            var decks=DeckLibrary.Restore(null,config,starter,pieces);
            string before=decks.Serialize(),profileBefore=File.ReadAllText(Path.Combine(directory,"guest-profile.json"));
            var lockedPublic=config.Units.Where(u=>CollectionCharacterPresentation.IsEronyOrLeader(u)&&!profile.OwnsCharacter(u.Id)).ToArray();
            Assert.IsTrue(lockedPublic.Any(u=>u.IsMonster));Assert.IsTrue(lockedPublic.Any(u=>!u.IsMonster));
            foreach(var unit in lockedPublic)
            {
                Assert.IsFalse(profile.OwnsCharacter(unit.Id),unit.Id);
                Assert.IsTrue(CollectionCharacterPresentation.CanInspect(unit,false),unit.Id);
                Assert.IsFalse(decks.Assign(unit.IsMonster?-1:0,unit.Id,config,pieces,heroes),unit.Id);
                Assert.AreEqual(GuestAbilityPurchaseStatus.CharacterLocked,
                    store.PreviewAbilityPurchase(config,unit.Id,unit.Tricks[0].Id).Status,unit.Id);
                Assert.AreEqual(GuestAbilityPurchaseStatus.CharacterLocked,
                    store.PurchaseAbility(config,"locked-public-"+unit.Id,unit.Id,unit.Tricks[0].Id).Status,unit.Id);
            }
            Assert.AreEqual(before,decks.Serialize());
            Assert.AreEqual(profileBefore,File.ReadAllText(Path.Combine(directory,"guest-profile.json")));
            CollectionAssert.AreEquivalent(available,store.Reload().GetOwnedCharacterIds());
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(config);
            string actual=Path.GetFullPath(directory);Assert.IsTrue(actual.StartsWith(parent,StringComparison.OrdinalIgnoreCase));
            if(Directory.Exists(actual))Directory.Delete(actual,true);
        }
    }
}
