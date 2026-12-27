using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class AbilitySummaryCardsPlayTests
{
    RectTransform CollectionPart(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name==name);
    Button CollectionButton(string name)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name==name);
    CollectionGridWindow CurrentCollectionWindow=>CollectionPart("Collection viewport").GetComponent<CollectionGridWindow>();
    DeckLibrary CollectionDecks=>(DeckLibrary)typeof(LocalGameUI).GetField("decks",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
    [UnityTest]public IEnumerator LobbyStartsWithAll45GroupedByRealFactionAndRecyclesFourColumnCards()
    {
        ui.OpenCollection();yield return null;yield return null;
        Assert.IsTrue(ui.CollectionShowsAll);var window=CurrentCollectionWindow;Assert.IsTrue(window.HasCustomLayout);Assert.AreEqual(45,window.ItemCount);
        var expected=FactionCollectionLayout.Build(ui.Match.Config.Units,null,BriefCollectionFilter.All);
        CollectionAssert.AreEqual(expected.Units.Select(u=>u.Id),window.ItemIds);
        CollectionAssert.AreEqual(BriefCollectionFilter.FactionIds,expected.Groups.Select(g=>g.Id));
        var scroll=CollectionPart("Collection viewport").GetComponent<ScrollRect>();
        foreach(var group in expected.Groups)
        {
            var header=CollectionPart("Faction heading "+group.Id);var emblem=header.GetComponentsInChildren<Image>().Single(i=>i.name=="Faction emblem "+group.Id).sprite;Assert.IsNotNull(emblem);
            Assert.AreEqual(group.Id,LeaderBadgeArtwork.FactionFor(FactionCollectionLayout.Leader(group.Id)));
            Assert.AreNotSame(LeaderBadgeArtwork.Get("anuik",false),emblem,"A faction must show its real emblem, not the generic Monster fallback");
            Assert.AreEqual(BriefCollectionFilter.Label(group.Id,GameText.Spanish).ToUpperInvariant(),header.GetComponentsInChildren<Text>().Single(t=>t.name=="Faction name "+group.Id).text);
            Assert.AreEqual(group.Count,expected.Units.Count(u=>BriefCollectionFilter.FactionOf(u.Id)==group.Id));
            scroll.verticalNormalizedPosition=1-Mathf.Clamp01(group.Header.y/Mathf.Max(1,scroll.content.rect.height-scroll.viewport.rect.height));yield return null;yield return null;
            Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();SaveFactionCollection("all-"+group.Id);
        }
        var namePalettes = new System.Collections.Generic.Dictionary<string,(Color32 Band, Color32 Text)>();
        foreach(var unit in expected.Units)
        {
            Assert.IsTrue(window.EnsureVisible(unit.Id));yield return null;
            var card=CollectionPart("loadout-"+unit.Id);Assert.AreEqual(112,card.rect.width);Assert.AreEqual(152,card.rect.height);
            Assert.AreEqual(unit.DisplayName,card.GetComponentsInChildren<Text>().Single(t=>t.name=="Roster character name").text);
            var band = card.Find("Character name band").GetComponent<Image>();
            var label = band.GetComponentInChildren<Text>();
            string faction = BriefCollectionFilter.FactionOf(unit.Id);
            var palette = ((Color32)band.color,(Color32)label.color);
            if (namePalettes.TryGetValue(faction, out var expectedPalette)) Assert.AreEqual(expectedPalette,palette);
            else namePalettes.Add(faction,palette);
            Color.RGBToHSV(band.color,out _,out var saturation,out var value);
            Assert.That(saturation,Is.InRange(.15f,.35f),faction);
            Assert.That(value,Is.InRange(.8f,1f),faction);
            var watermark=card.Find("Faction watermark").GetComponent<Image>();
            var emblem=card.Find(unit.IsMonster?"Hero roster emblem":"Faction roster emblem").GetComponent<Image>();
#if ERONYA_BOT_BETA
            var expectedMark=unit.IsMonster?LeaderBadgeArtwork.Get(unit.Id,false):LeaderBadgeArtwork.Get("anuik",false);
#else
            var expectedMark=LeaderBadgeArtwork.Get(unit.Id,unit.IsMonster);
#endif
            Assert.IsNotNull(expectedMark,unit.Id);
            Assert.AreSame(expectedMark,emblem.sprite,unit.Id);
#if ERONYA_BOT_BETA
            if(!unit.IsMonster)
                Assert.AreNotSame(LeaderBadgeArtwork.Get(FactionCollectionLayout.Leader(faction),false),emblem.sprite,unit.Id);
#else
            if(EronyaRoster.IsId(unit.Id))
                Assert.AreSame(LeaderBadgeArtwork.Get(FactionCollectionLayout.Leader(faction),unit.IsMonster),emblem.sprite,unit.Id);
            else
                Assert.AreSame(LeaderBadgeArtwork.Get("anuik",unit.IsMonster),emblem.sprite,unit.Id);
#endif
            Assert.AreSame(emblem.sprite,watermark.sprite);
            Assert.That(watermark.color.a,Is.InRange(.10f,.22f));
            Assert.Less(watermark.transform.GetSiblingIndex(),card.Find("Illustrated roster figure").GetSiblingIndex());
            Assert.Greater(emblem.transform.GetSiblingIndex(),card.Find("Illustrated roster figure").GetSiblingIndex());
            Assert.AreEqual(1f,emblem.color.a);
            Assert.AreEqual(FontStyle.Bold,label.fontStyle);
            Assert.Less(label.color.grayscale, .4f);
            Assert.That(band.rectTransform.rect.width, Is.EqualTo(card.rect.width).Within(.01f));
            Assert.That(band.rectTransform.rect.height, Is.LessThan(card.rect.height / 3f));
            Assert.AreNotEqual((Color32)card.GetComponent<Image>().color, (Color32)band.color);
            Assert.AreEqual(Image.Type.Sliced,card.GetComponent<Image>().type);Assert.Greater(card.GetComponent<Image>().sprite.border.x,0);
            Assert.IsNotNull(card.GetComponent<Mask>());Assert.IsNotNull(card.GetComponentInChildren<FactionCardContour>());
            Assert.IsNull(card.Find("Pixel edge"),"The card must use one smooth contour rather than square edge objects");
            if(unit.IsMonster)Assert.IsTrue(card.GetComponentsInChildren<Image>().Any(i=>i.name=="Hero roster emblem"));
            Assert.LessOrEqual(window.PooledCellCount,4*(Mathf.CeilToInt(scroll.viewport.rect.height/164)+2));
        }
        Assert.AreEqual(5,namePalettes.Values.Select(pair=>pair.Band).Distinct().Count());
        Assert.AreEqual(5,namePalettes.Values.Select(pair=>pair.Text).Distinct().Count());
        CollectionButton("MONSTERS").onClick.Invoke();yield return null;Assert.IsFalse(ui.CollectionShowsAll);
        Assert.IsTrue(CurrentCollectionWindow.ItemIds.All(id=>ui.Match.Config.Get(id).IsMonster));
        CollectionButton("WHELPS").onClick.Invoke();yield return null;Assert.IsTrue(CurrentCollectionWindow.ItemIds.All(id=>!ui.Match.Config.Get(id).IsMonster));
        CollectionButton("ALL").onClick.Invoke();yield return null;Assert.AreEqual(45,CurrentCollectionWindow.ItemCount);
        CollectionButton("Collection faction filter").onClick.Invoke();yield return null;CollectionButton("Collection faction aquarion").onClick.Invoke();yield return null;
        Assert.IsTrue(ui.CollectionShowsAll);Assert.IsTrue(CurrentCollectionWindow.ItemIds.All(id=>BriefCollectionFilter.FactionOf(id)=="aquarion"));
    }
    [UnityTest]public IEnumerator AllViewReturnsFromDetailsAtSameScrollAndUsesTheRealCardType()
    {
        ui.OpenCollection();yield return null;yield return null;string before=CollectionDecks.Serialize();
        Assert.IsTrue(CurrentCollectionWindow.EnsureVisible("martio"));yield return null;
        CollectionButton("loadout-martio").onClick.Invoke();yield return null;yield return null;
        float offset=CollectionPart("Collection grid").anchoredPosition.y;
        CollectionButton("character-preview-details").onClick.Invoke();yield return null;
        Assert.IsNotNull(CollectionPart("Lobby character sheet"));Assert.AreEqual(before,CollectionDecks.Serialize());
        CollectionButton("character-details-back").onClick.Invoke();yield return null;yield return null;
        Assert.IsTrue(ui.CollectionShowsAll);Assert.AreEqual(45,CurrentCollectionWindow.ItemCount);
        Assert.AreEqual(offset,CollectionPart("Collection grid").anchoredPosition.y,2f);Assert.AreEqual(before,CollectionDecks.Serialize());
        Assert.IsNotNull(CollectionPart("loadout-martio"));
        yield return new WaitForEndOfFrame();SaveFactionCollection("all-restored-after-details");
        CollectionButton("character-preview-use").onClick.Invoke();yield return null;
        Assert.IsNotNull(CollectionPart("Character destination"));Assert.AreEqual(before,CollectionDecks.Serialize());
        CollectionButton("character-slot-2").onClick.Invoke();yield return null;yield return null;
        var original=(string[])CollectionDecks.Current.Whelps.Clone();CollectionButton("character-preview-use").onClick.Invoke();yield return null;yield return null;
        Assert.AreEqual("martio",CollectionDecks.Current.Whelps[2]);for(int i=0;i<original.Length;i++)if(i!=2)Assert.AreEqual(original[i],CollectionDecks.Current.Whelps[i]);
        Assert.IsTrue(ui.CollectionShowsAll);
        var source=(System.Collections.Generic.IEnumerable<string>)typeof(LocalGameUI).GetProperty("AvailableMonsterIdsForDeck",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
        var hero=ui.Match.Config.Units.First(u=>u.IsMonster&&(source==null||source.Contains(u.Id))&&u.Id!=CollectionDecks.Current.Monster);
        Assert.IsTrue(CurrentCollectionWindow.EnsureVisible(hero.Id));yield return null;CollectionButton("loadout-"+hero.Id).onClick.Invoke();yield return null;
        CollectionButton("character-preview-use").onClick.Invoke();yield return null;yield return null;
        Assert.AreEqual(hero.Id,CollectionDecks.Current.Monster);Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Character destination"));
        ui.OpenCharacterPicker(1);yield return null;Assert.IsTrue(CurrentCollectionWindow.HasCustomLayout);
        Assert.IsTrue(CurrentCollectionWindow.ItemIds.All(id=>!ui.Match.Config.Get(id).IsMonster));
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Faction heading naturalis"));
        Assert.IsFalse(ui.CollectionShowsAll);
        Assert.IsTrue(CurrentCollectionWindow.EnsureVisible("martio"));
        yield return null;
        CollectionButton("loadout-martio").onClick.Invoke();
        yield return null;
        CollectionButton("character-preview-use").onClick.Invoke();
        yield return null;
        Assert.AreEqual("martio",CollectionDecks.Current.Whelps[1]);
    }
    static void SaveFactionCollection(string name)
    {
        string output=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","faction-collection");Directory.CreateDirectory(output);
        var image=ScreenCapture.CaptureScreenshotAsTexture();try{File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());}finally{UnityEngine.Object.DestroyImmediate(image);}
    }
}
