using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class AbilitySummaryCardsPlayTests
{
    static readonly FieldInfo SilhouetteProfile=typeof(LocalGameUI).GetField("guestProfile",BindingFlags.Instance|BindingFlags.NonPublic);
    IEnumerator CollectionSilhouetteViewport()
    {
        var preview=System.AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        preview.GetMethod("Resize").Invoke(null,new object[]{"540x960"});
        for(int i=0;i<120&&(Screen.width!=540||Screen.height!=960);i++)yield return null;
        Assert.AreEqual(new Vector2Int(540,960),new Vector2Int(Screen.width,Screen.height));
        Canvas.ForceUpdateCanvases();yield return null;
    }
    LocalGuestProfile SilhouetteInventory()
    {
        var owned=CollectionDecks.Decks.SelectMany(d=>d.Whelps.Concat(new[]{d.Monster}))
            .Where(id=>!string.IsNullOrEmpty(id)).Distinct().ToArray();
        return new LocalGuestProfile{CollectionMode=GuestCollectionMode.StarterInventory,
            CharacterUnlocks=owned.Select(id=>new GuestCharacterUnlockReceipt{CharacterId=id}).ToList()};
    }
    void AssertCollectionSilhouette(string id,bool locked)
    {
        var card=CollectionPart("loadout-"+id);
        var artwork=card.Find("Illustrated roster figure");
        var drawings=artwork.GetComponentsInChildren<Graphic>().Where(g=>g.enabled).ToArray();
        Assert.IsNotEmpty(drawings,id+" requires real artwork");
        foreach(var drawing in drawings)
        {
            bool secret=locked&&!EronyaRoster.IsId(id);
            Assert.AreEqual(secret?Color.black:Color.white,drawing.color,id);
            if(secret)
            {
                Assert.IsNull(drawing.material==drawing.defaultMaterial?null:drawing.material,id+" must use normal alpha multiplication");
                Assert.IsNull(drawing.GetComponent<AbilityAvailabilityVisual>(),id+" must not apply grey availability styling");
            }
            else if(locked)
            {
                var availability=drawing.GetComponent<AbilityAvailabilityVisual>();
                Assert.IsNotNull(availability,id+" is a recognizable locked leader/Erony");
                Assert.IsTrue(availability.IsGrayscale,id);
                Assert.AreEqual("MonsterPouch/UI/Ability Grayscale",drawing.material.shader.name);
            }
        }
        Assert.AreEqual(locked,card.GetComponentsInChildren<Text>().Any(t=>t.text=="NO DESBLOQUEADO"),id);
    }

    [UnityTest]public IEnumerator CollectionKeepsAll44WithPublicGrayAndSecretBlackInEveryOrder()
    {
        yield return CollectionSilhouetteViewport();
        ui.OpenCollection();yield return null;yield return null;
        var original=SilhouetteProfile.GetValue(ui);var fixture=SilhouetteInventory();
        string deck=CollectionDecks.Serialize();SilhouetteProfile.SetValue(ui,fixture);
        try
        {
            var expected=ui.Match.Config.Units.Select(u=>u.Id).ToArray();
            Assert.IsTrue(ui.Match.Config.Units.Any(u=>u.IsMonster&&!fixture.OwnsCharacter(u.Id)));
            Assert.IsTrue(ui.Match.Config.Units.Any(u=>!u.IsMonster&&!fixture.OwnsCharacter(u.Id)));
            for(int order=0;order<3;order++)
            {
                CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
                CollectionAssert.AreEquivalent(expected,CurrentCollectionWindow.ItemIds);
                Assert.AreEqual(expected.Length,CurrentCollectionWindow.ItemCount);
                foreach(string id in expected)
                {
                    Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(id));yield return null;
                    AssertCollectionSilhouette(id,!fixture.OwnsCharacter(id));
                }
                Assert.AreEqual(deck,CollectionDecks.Serialize());
            }
            foreach(bool heroes in new[]{true,false})
            {
                CollectionButton(heroes?"MONSTERS":"WHELPS").onClick.Invoke();yield return null;
                CollectionAssert.AreEquivalent(ui.Match.Config.Units.Where(u=>u.IsMonster==heroes).Select(u=>u.Id),CurrentCollectionWindow.ItemIds);
            }
            CollectionButton("ALL").onClick.Invoke();yield return null;
            CollectionButton("Collection faction filter").onClick.Invoke();yield return null;
            CollectionButton("Collection faction naturalis").onClick.Invoke();yield return null;
            CollectionAssert.AreEquivalent(ui.Match.Config.Units.Where(u=>BriefCollectionFilter.FactionOf(u.Id)=="naturalis").Select(u=>u.Id),CurrentCollectionWindow.ItemIds);
            var locked=CurrentCollectionWindow.ItemIds.First(id=>!fixture.OwnsCharacter(id));
            Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(locked));yield return null;
            yield return new WaitForEndOfFrame();SaveFactionCollection("locked-categories-all-naturalis");
            string lockedPiece=CurrentCollectionWindow.ItemIds.First(id=>!ui.Match.Config.Get(id).IsMonster&&!fixture.OwnsCharacter(id));
            Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(lockedPiece));yield return null;
            yield return new WaitForEndOfFrame();SaveFactionCollection("locked-categories-naturalis-pieces");
        }
        finally{SilhouetteProfile.SetValue(ui,original);}
    }

    [UnityTest]public IEnumerator LockedSecretCollectionActionsBlockEveryDetailEntryAndUseWithoutGrantingOwnership()
    {
        yield return CollectionSilhouetteViewport();
        ui.OpenCollection();yield return null;yield return null;
        var original=SilhouetteProfile.GetValue(ui);var fixture=SilhouetteInventory();
        SilhouetteProfile.SetValue(ui,fixture);string before=CollectionDecks.Serialize();
        var receipts=fixture.CharacterUnlocks.Select(r=>r.CharacterId).ToArray();
        try
        {
            CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
            foreach(bool heroes in new[]{true,false})
            {
                string id=ui.Match.Config.Units.First(u=>u.IsMonster==heroes&&!EronyaRoster.IsId(u.Id)&&!fixture.OwnsCharacter(u.Id)).Id;
                Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(id));yield return null;
                CollectionButton("loadout-"+id).onClick.Invoke();yield return null;
                var use=CollectionButton("character-preview-use");Assert.IsFalse(use.interactable);
                // Invoke the event directly too: a stale/programmatic callback must not bypass ownership.
                use.onClick.Invoke();yield return null;
                Assert.AreEqual(before,CollectionDecks.Serialize());
                Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Character destination"));
                var details=CollectionButton("character-preview-details");Assert.IsFalse(details.interactable);
                Assert.IsNotNull(details.transform.Find("Collection detail locked"));
                var grey=details.GetComponentInChildren<Text>().color;
                Assert.AreEqual(grey.r,grey.g,.03f);Assert.AreEqual(grey.g,grey.b,.03f);Assert.Less(grey.r,.9f);
                details.onClick.Invoke();yield return null;
                ui.OpenLobbyCharacterDetails(id);yield return null;
                var definition=ui.Match.Config.Get(id);var owned=new OwnedUnit(definition);
                typeof(LocalGameUI).GetMethod("ShowLobbyCharacterDetails",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(ui,new object[]{owned,-2,(System.Action)(()=>{})});
                typeof(LocalGameUI).GetMethod("ShowCollectionInfo",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(ui,new object[]{definition});
                typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(ui,new object[]{owned,false,true,-1,null});
                typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(ui,new object[]{owned,false,false,-1,null});
                ui.ShowInspection(owned,false);
                yield return null;
                Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Lobby character sheet"||r.name=="Unit sheet"));
                Assert.AreEqual(before,CollectionDecks.Serialize());
                yield return new WaitForEndOfFrame();SaveFactionCollection(heroes?"locked-monster-detail-disabled":"locked-whelp-detail-disabled");
            }
            // Owned characters still open both supported sheets. A callback captured
            // while owned must recheck access if the profile changes before pressing.
            foreach(bool heroes in new[]{true,false})
            {
                string id=ui.Match.Config.Units.First(u=>u.IsMonster==heroes&&!EronyaRoster.IsId(u.Id)&&fixture.OwnsCharacter(u.Id)).Id;
                Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(id));yield return null;
                CollectionButton("loadout-"+id).onClick.Invoke();yield return null;
                var details=CollectionButton("character-preview-details");Assert.IsTrue(details.interactable);
                Assert.IsNull(details.transform.Find("Collection detail locked"));
                SilhouetteProfile.SetValue(ui,new LocalGuestProfile{CollectionMode=GuestCollectionMode.StarterInventory});
                details.onClick.Invoke();yield return null;
                Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Lobby character sheet"||r.name=="Unit sheet"));
                SilhouetteProfile.SetValue(ui,fixture);
                details.onClick.Invoke();yield return null;
                Assert.IsNotNull(CollectionPart("Lobby character sheet"));
                CollectionButton("character-details-back").onClick.Invoke();yield return null;yield return null;
                Assert.AreEqual(before,CollectionDecks.Serialize());
                // Reopening reloads the real temporary store; restore this in-memory locked fixture.
                SilhouetteProfile.SetValue(ui,fixture);
                CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
                ui.OpenLobbyCharacterDetails(id);yield return null;
                Assert.IsNotNull(CollectionPart("Lobby character sheet"));
                CollectionButton("character-details-back").onClick.Invoke();yield return null;yield return null;
                SilhouetteProfile.SetValue(ui,fixture);
                typeof(LocalGameUI).GetMethod("ShowCollectionInfo",BindingFlags.Instance|BindingFlags.NonPublic)
                    .Invoke(ui,new object[]{ui.Match.Config.Get(id)});yield return null;
                Assert.IsNotNull(CollectionPart("Unit sheet"));
                ui.OpenCollection();yield return null;yield return null;
                SilhouetteProfile.SetValue(ui,fixture);
                CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
            }
            CollectionAssert.AreEqual(receipts,fixture.CharacterUnlocks.Select(r=>r.CharacterId));
        }
        finally{SilhouetteProfile.SetValue(ui,original);}
    }

    [UnityTest]public IEnumerator BriefShelfBrowseIncludesBothLockedTypesWhileFixedSlotsKeepTypeEligibility()
    {
        yield return CollectionSilhouetteViewport();
        ui.OpenDecks();yield return null;yield return null;
        var original=SilhouetteProfile.GetValue(ui);var fixture=SilhouetteInventory();
        try
        {
            typeof(LocalGameUI).GetMethod("OpenShelfSlot",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,new object[]{0});
            yield return new WaitForSecondsRealtime(.5f);
            SilhouetteProfile.SetValue(ui,fixture);
            CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
            CollectionAssert.AreEquivalent(ui.Match.Config.Units.Select(u=>u.Id),CurrentCollectionWindow.ItemIds);
            foreach(bool heroes in new[]{true,false})
            {
                string id=ui.Match.Config.Units.First(u=>u.IsMonster==heroes&&!EronyaRoster.IsId(u.Id)&&!fixture.OwnsCharacter(u.Id)).Id;
                Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(id));yield return null;AssertCollectionSilhouette(id,true);
                yield return new WaitForEndOfFrame();SaveFactionCollection(heroes?"brief-locked-monster-black":"brief-locked-whelp-black");
            }
            ui.OpenCharacterPicker(0);yield return null;
            CollectionAssert.AreEquivalent(ui.Match.Config.Units.Where(u=>!u.IsMonster).Select(u=>u.Id),CurrentCollectionWindow.ItemIds);
            ui.OpenCharacterPicker(-1);yield return null;
            CollectionAssert.AreEquivalent(ui.Match.Config.Units.Where(u=>u.IsMonster).Select(u=>u.Id),CurrentCollectionWindow.ItemIds);
        }
        finally{SilhouetteProfile.SetValue(ui,original);}
    }

    [UnityTest] public IEnumerator LockedPublicBriefDetailsReturnWithUseStillBlocked()
    {
        yield return CollectionSilhouetteViewport();
        ui.OpenDecks();yield return null;yield return null;
        var original=SilhouetteProfile.GetValue(ui);var fixture=SilhouetteInventory();
        string before=CollectionDecks.Serialize();
        try
        {
            typeof(LocalGameUI).GetMethod("OpenShelfSlot",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(ui,new object[]{0});
            yield return new WaitForSecondsRealtime(.5f);
            foreach(bool hero in new[]{true,false})
            {
                SilhouetteProfile.SetValue(ui,fixture);
                CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
                CollectionAssert.AreEquivalent(ui.Match.Config.Units.Select(u=>u.Id),CurrentCollectionWindow.ItemIds);
                var unit=ui.Match.Config.Units.First(u=>u.IsMonster==hero&&EronyaRoster.IsId(u.Id)&&!fixture.OwnsCharacter(u.Id));
                Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(unit.Id));yield return null;
                AssertCollectionSilhouette(unit.Id,true);
                CollectionButton("loadout-"+unit.Id).onClick.Invoke();yield return null;
                Assert.IsFalse(CollectionButton("character-preview-use").interactable);
                var details=CollectionButton("character-preview-details");Assert.IsTrue(details.interactable);
                Assert.IsNull(details.transform.Find("Collection detail locked"));
                details.onClick.Invoke();yield return null;
                Assert.IsNotNull(CollectionPart("Lobby character sheet"));
                CollectionButton("character-details-back").onClick.Invoke();yield return new WaitForSecondsRealtime(.5f);
                Assert.IsNotNull(CollectionPart("Character selection"));
                SilhouetteProfile.SetValue(ui,fixture);
                CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
                CollectionAssert.AreEquivalent(ui.Match.Config.Units.Select(u=>u.Id),CurrentCollectionWindow.ItemIds);
                Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(unit.Id));yield return null;
                CollectionButton("loadout-"+unit.Id).onClick.Invoke();yield return null;
                Assert.IsFalse(CollectionButton("character-preview-use").interactable);
                CollectionButton("character-preview-use").onClick.Invoke();
                Assert.AreEqual(before,CollectionDecks.Serialize());
                yield return new WaitForEndOfFrame();SaveFactionCollection(hero?"brief-locked-leader-return":"brief-locked-erony-return");
            }
        }
        finally{SilhouetteProfile.SetValue(ui,original);}
    }

    [UnityTest] public IEnumerator LockedEronysAndLeadersOpenDetailAndReturnWithoutEquipping()
    {
        yield return CollectionSilhouetteViewport();
        ui.OpenCollection();yield return null;yield return null;
        var original=SilhouetteProfile.GetValue(ui);var fixture=SilhouetteInventory();
        string before=CollectionDecks.Serialize();
        var receipts=fixture.CharacterUnlocks.Select(r=>r.CharacterId).ToArray();
        var abilityReceipts=fixture.AbilityUnlocks.Select(r=>r.ReceiptId).ToArray();
        var visits=fixture.TutorialMenuVisits.ToArray();
        var tutorialField=typeof(LocalGameUI).GetField("economyTutorialModule",BindingFlags.Instance|BindingFlags.NonPublic);
        var previousTutorial=tutorialField.GetValue(ui);
        string profileFile=System.IO.Path.Combine(root,"store-0","guest-profile.json");
        string persistedBefore=System.IO.File.ReadAllText(profileFile);
        tutorialField.SetValue(ui,GuestTutorialModules.ProgressionCollection);
        try
        {
            foreach(bool hero in new[]{true,false})
            {
                SilhouetteProfile.SetValue(ui,fixture);
                CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
                var unit=ui.Match.Config.Units.First(u=>u.IsMonster==hero&&EronyaRoster.IsId(u.Id)&&!fixture.OwnsCharacter(u.Id));
                Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(unit.Id));yield return null;
                AssertCollectionSilhouette(unit.Id,true);
                CollectionButton("loadout-"+unit.Id).onClick.Invoke();yield return null;
                var use=CollectionButton("character-preview-use");Assert.IsFalse(use.interactable);
                use.onClick.Invoke();yield return null;Assert.AreEqual(before,CollectionDecks.Serialize());
                var details=CollectionButton("character-preview-details");Assert.IsTrue(details.interactable);
                Assert.IsNull(details.transform.Find("Collection detail locked"));
                details.onClick.Invoke();yield return null;
                Assert.IsNotNull(CollectionPart("Lobby character sheet"));
                CollectionButton("lobby-skill-0").onClick.Invoke();yield return null;
                Assert.IsNotNull(CollectionPart("Lobby character sheet"),"A locked public Trick is read-only even during the collection tutorial");
                Assert.AreEqual(persistedBefore,System.IO.File.ReadAllText(profileFile));
                yield return new WaitForEndOfFrame();SaveFactionCollection(hero?"locked-leader-detail-readable":"locked-erony-detail-readable");
                CollectionButton("character-details-back").onClick.Invoke();yield return null;yield return null;
                // Reopening reads the fixture's original legacy store; put the
                // locked in-memory view back before checking the fresh buttons.
                SilhouetteProfile.SetValue(ui,fixture);
                CollectionButton("Collection order cycle").onClick.Invoke();yield return null;yield return null;
                Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(unit.Id));yield return null;
                CollectionButton("loadout-"+unit.Id).onClick.Invoke();yield return null;
                Assert.IsFalse(CollectionButton("character-preview-use").interactable);
                CollectionButton("character-preview-use").onClick.Invoke();
                Assert.AreEqual(before,CollectionDecks.Serialize());
                ui.OpenLobbyCharacterDetails(unit.Id);yield return null;
                Assert.IsNotNull(CollectionPart("Lobby character sheet"));
                CollectionButton("character-details-back").onClick.Invoke();yield return null;yield return null;
            }
            CollectionAssert.AreEqual(receipts,fixture.CharacterUnlocks.Select(r=>r.CharacterId));
            CollectionAssert.AreEqual(abilityReceipts,fixture.AbilityUnlocks.Select(r=>r.ReceiptId));
            CollectionAssert.AreEqual(visits,fixture.TutorialMenuVisits);
            Assert.AreEqual(persistedBefore,System.IO.File.ReadAllText(profileFile));
            Assert.AreEqual(before,CollectionDecks.Serialize());
        }
        finally{SilhouetteProfile.SetValue(ui,original);tutorialField.SetValue(ui,previousTutorial);}
    }
}
