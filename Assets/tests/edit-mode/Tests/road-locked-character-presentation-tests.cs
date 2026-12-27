using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using MonsterPouch.Local.Boards;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

public sealed class RoadLockedCharacterPresentationTests
{
    [TestCase(false)]
    [TestCase(true)]
    public void StarterRoadKeepsEveryCharacterAndUsesOwnershipOnlyForArtwork(bool owned)
    {
        // Keep startup disabled: no account, scene, network or persistent store is touched.
        var root=new GameObject("Road locked presentation fixture",typeof(RectTransform));
        float previousTimeScale=Time.timeScale;
        MatchConfig runtime=null;
        root.SetActive(false);
        try
        {
            var sourceConfig=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
            Assert.IsNotNull(sourceConfig);
            var config=runtime=sourceConfig.CreateRuntimeConfig();
            var match=root.AddComponent<MatchController>();
            typeof(MatchController).GetProperty("Config").SetValue(match,config);
            var ui=root.AddComponent<LocalGameUI>();
            typeof(LocalGameUI).GetProperty("Match").SetValue(ui,match);
            typeof(LocalGameUI).GetField("guestProfile",BindingFlags.Instance|BindingFlags.NonPublic)
                .SetValue(ui,new LocalGuestProfile{CollectionMode=GuestCollectionMode.StarterInventory});
            var source=new GuestProgressionSnapshot{
                Worlds=GuestProgressionCatalogue.RoadWorlds.Select(w=>new GuestProgressionWorldSnapshot{
                    Id=w.Id,BoardId=w.BoardId,StartTrophies=w.StartTrophies,
                    Characters=w.CharacterIds.Select(id=>new GuestProgressionCharacterSnapshot{Id=id,Owned=owned}).ToArray()
                }).ToArray(),
                Milestones=Array.Empty<GuestProgressionMilestoneSnapshot>()
            };
            var state=(ProgressionRoadState)typeof(LocalGameUI).GetMethod("RoadPresentation",BindingFlags.Instance|BindingFlags.NonPublic)
                .Invoke(ui,new object[]{source});
            Assert.AreEqual(44,state.Worlds.Sum(w=>w.Characters.Length));
            foreach(var world in state.Worlds)
            {
                var expected=source.Worlds.Single(w=>w.BoardId==world.BoardId);
                CollectionAssert.AreEquivalent(world.BoardId=="royal"?Array.Empty<string>():expected.Characters.Select(c=>c.Id).ToArray(),
                    world.Characters.Select(c=>c.Id),"Locked Monsters must remain visible on the road.");
                foreach(var character in world.Characters)
                {
                    Assert.AreEqual(owned,character.Owned);
                    Assert.AreEqual(config.Get(character.Id).DisplayName,character.Name);
                    var tile=RoadRosterCard.Draw(root.transform,character,new Rect(0,0,112,152));
                    var figure=tile.GetComponentsInChildren<Image>(true).Single(i=>i.name=="Illustrated roster figure");
                    Assert.IsNotNull(figure.sprite,character.Id);
                    Assert.AreSame(PlayableMenuIdle.FigureSprite(character.Id,CharacterUiArtwork.GetCharacter(character.Id)?.Visuals,UnitFacing.SouthEast)
                        ??CharacterUiArtwork.Icon(character.Id),figure.sprite,"Keep the road's old turned pose.");
                    var presentation=CollectionCharacterPresentation.Artwork(config.Get(character.Id),owned);
                    var gray=figure.GetComponent<AbilityAvailabilityVisual>();
                    if(presentation==CollectionCharacterArtwork.Grayscale)
                    {
                        Assert.IsNotNull(gray,character.Id);Assert.IsTrue(gray.IsGrayscale);
                        Assert.AreEqual(Color.white,figure.color,"Grayscale must retain visible tonal detail.");
                    }
                    else
                    {
                        Assert.IsNull(gray,character.Id);
                        Assert.AreEqual(presentation==CollectionCharacterArtwork.Silhouette?Color.black:Color.white,figure.color,character.Id);
                    }
                    Assert.AreEqual(presentation==CollectionCharacterArtwork.Silhouette?"???":character.Name,
                        tile.GetComponentsInChildren<Text>(true).Single(t=>t.name=="Roster character name").text);
                    Assert.IsEmpty(tile.GetComponentsInChildren<Button>(true),"Road characters stay read-only.");
                    Assert.IsTrue(tile.GetComponentsInChildren<Graphic>(true).All(g=>!g.raycastTarget));
                    Assert.AreEqual(!owned,tile.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="Road character lock"));
                    UnityEngine.Object.DestroyImmediate(tile.gameObject);
                }
            }
            Assert.IsTrue(state.Worlds.SelectMany(w=>w.Characters).Any(c=>config.Get(c.Id).IsMonster&&!EronyaRoster.IsId(c.Id)),
                "The fixture must cover a secret Monster, not just public leaders/Eronys.");
        }
        finally{UnityEngine.Object.DestroyImmediate(root);if(runtime!=null)UnityEngine.Object.DestroyImmediate(runtime);Time.timeScale=previousTimeScale;}
    }
}
