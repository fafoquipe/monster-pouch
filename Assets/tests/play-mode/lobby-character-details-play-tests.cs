using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class AbilitySummaryCardsPlayTests
{
    [Test]public void LobbySheetRoutingKeepsPreparationAndCombatOnTheirExistingSheet()
    {
        foreach(int picker in new[]{-2,-1,0,2,6})
        {
            Assert.IsTrue(LobbyCharacterSheet.Applies(picker,MatchPhase.Menu));
            foreach(var phase in new[]{MatchPhase.Preparation,MatchPhase.Combat})
                Assert.IsFalse(LobbyCharacterSheet.Applies(picker,phase));
        }
        Assert.IsFalse(LobbyCharacterSheet.Applies(-3,MatchPhase.Menu));
    }
    [UnityTest]public IEnumerator LobbyCharacterDetailsCaptureBasicMainAndTrickWithoutChangingSharedInspection()
    {
        var definition=ui.Match.Config.Get("flo");Assert.IsNotNull(definition);
        var show=typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic);
        show.Invoke(ui,new object[]{new OwnedUnit(definition),false,true,-2,null});yield return null;
        Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Unit sheet"));
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Lobby character sheet"));
        foreach(bool es in new[]{true,false})
        {
            GameText.SetLanguage(es);ui.OpenLobbyCharacterDetails(definition.Id);yield return new WaitForSecondsRealtime(.2f);Canvas.ForceUpdateCanvases();yield return null;
            var sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Lobby character sheet");
            Text Named(string name)=>sheet.GetComponentsInChildren<Text>().Single(t=>t.name==name);
            Button Skill(int index)=>sheet.GetComponentsInChildren<Button>().Single(t=>t.name=="lobby-skill-"+index);
            Assert.AreEqual(GameText.BasicAttackName(definition),Named("Lobby selected skill name").text);
            Assert.AreEqual(LocalGameUI.BasicAttackDetailText(new OwnedUnit(definition)),PlayerDescriptionFormatter.WithoutMarkup(Named("Lobby skill description").text));
            Assert.IsNotNull(sheet.GetComponentInChildren<LobbyCharacterFigurePlayback>());
            var selector=sheet.GetComponentsInChildren<Button>().Where(b=>b.name.StartsWith("lobby-skill-")).Select(b=>(RectTransform)b.transform).OrderBy(r=>r.anchoredPosition.x).ToArray();
            for(int i=0;i<selector.Length;i++)
            {
                Assert.GreaterOrEqual(selector[i].rect.width,64);Assert.GreaterOrEqual(selector[i].rect.height,64);
                if(i>0)Assert.Greater(selector[i].anchoredPosition.x,selector[i-1].anchoredPosition.x+selector[i-1].rect.width);
            }
            yield return new WaitForEndOfFrame();SaveLobbyDetails("flo-basic-"+(es?"es":"en"));
            var figure=sheet.GetComponentInChildren<LobbyFrameGraphic>();
            void CheckIllustration()
            {
                Assert.IsTrue(figure.isActiveAndEnabled);
                Assert.AreSame(PlayableMenuIdle.Illustration(definition.Id),figure.CurrentSprite);
            }
            CheckIllustration();
            Skill(-2).onClick.Invoke();CheckIllustration();
            var main=LobbyCharacterSheet.Skills(definition).FirstOrDefault(s=>s.Index<0&&s.Index!=-2);
            if(main!=null)
            {
                Skill(main.Index).onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();CheckIllustration();
                Assert.AreEqual(GameText.AbilityName(main.Ability),Named("Lobby selected skill name").text);
                Assert.IsTrue(Skill(main.Index).GetComponent<LobbyCharacterSkillGraphic>().Round);
                yield return new WaitForEndOfFrame();SaveLobbyDetails("flo-main-"+(es?"es":"en"));
            }
            Skill(0).onClick.Invoke();yield return null;Canvas.ForceUpdateCanvases();CheckIllustration();
            Assert.AreEqual(GameText.AbilityName(definition.Tricks[0]),Named("Lobby selected skill name").text);
            Assert.AreEqual(GameText.AbilityDescription(definition.Tricks[0],definition),PlayerDescriptionFormatter.WithoutMarkup(Named("Lobby skill description").text));
            Assert.IsFalse(Skill(0).GetComponent<LobbyCharacterSkillGraphic>().Round);
            yield return new WaitForEndOfFrame();SaveLobbyDetails("flo-trick-1-"+(es?"es":"en"));
            var corners=new Vector3[4];sheet.GetWorldCorners(corners);
            Assert.GreaterOrEqual(corners[0].x,-1);Assert.LessOrEqual(corners[2].x,Screen.width+1);
        }
        foreach(string id in new[]{"martio","jabalinero"})
        {
            var value=ui.Match.Config.Get(id);Assert.IsNotNull(value);
            Assert.IsFalse(LobbyCharacterSheet.Skills(value).Any(s=>s.Index==-1),id+" must not show a nonexistent main skill");
        }
        var mara=ui.Match.Config.Get("protectora-del-mausoleo");
        var mirrorWard=LobbyCharacterSheet.Skills(mara).Single(skill=>skill.Index==-1);
        Assert.AreSame(mara.BaseAbility,mirrorWard.Ability);
        ui.OpenLobbyCharacterDetails("martio");yield return null;
        var resting=ui.CanvasRoot.GetComponentInChildren<LobbyCharacterFigurePlayback>();Assert.IsNotNull(resting);Assert.IsFalse(resting.UsesCombatIdleFallback);
        var drawing=resting.GetComponent<LobbyFrameGraphic>();Assert.AreSame(PlayableMenuIdle.Illustration("martio"),drawing.CurrentSprite);
        var position=drawing.rectTransform.anchoredPosition;yield return new WaitForSecondsRealtime(.25f);
        Assert.AreEqual(position,drawing.rectTransform.anchoredPosition,"The illustrated rest must stay on its anchor");
        yield return new WaitForEndOfFrame();SaveLobbyDetails("martio-illustrated-rest");
    }
    [UnityTest] public IEnumerator OrderedTricksRemainSelectableInLobbyAndCombat()
    {
        var ids=new[]{"anuik","gochan","jazar","kayon"};
        foreach(string id in ids)
        {
            var unit=ui.Match.Config.Get(id);
            ui.OpenLobbyCharacterDetails(id);yield return null;
            var sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Lobby character sheet");
            var expected=unit.TrickDisplayOrder();
            var buttons=sheet.GetComponentsInChildren<Button>().Where(b=>expected.Any(i=>b.name=="lobby-skill-"+i))
                .OrderBy(b=>((RectTransform)b.transform).anchoredPosition.x).ToArray();
            CollectionAssert.AreEqual(expected.Select(i=>"lobby-skill-"+i),buttons.Select(b=>b.name),id);
            foreach(int index in expected)
            {
                buttons.Single(b=>b.name=="lobby-skill-"+index).onClick.Invoke();
                var title=sheet.GetComponentsInChildren<Text>().Single(label=>label.name=="Lobby selected skill name");
                Assert.AreEqual(GameText.AbilityName(unit.Tricks[index]),title.text);
            }
        }
        var match=ui.Match;
        Assert.IsTrue(match.StartOnlineMatch(MonsterPouch.Gameplay.Board.BoardSide.Blue,"alveyr",new[]{"golem-tectonico"},"cael",new[]{"golem-tectonico"},891123,"naturalis","aquarion"));
        match.SetReady(true);match.SetOpponentReady(true);
        Assert.IsTrue(match.RevealOpponent(System.Array.Empty<PreparationCommand>(),match.Round));
        Assert.IsTrue(match.StartOnlineCombat(match.Round));yield return null;
        var show=typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic);
        foreach(string id in ids)
        {
            var unit=match.Config.Get(id);var owned=new OwnedUnit(unit);owned.Tricks[1]=true;
            show.Invoke(ui,new object[]{owned,true,false,1,null});yield return null;
            var sheet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Unit sheet");
            var indices=unit.TrickDisplayOrder();
            var buttons=sheet.GetComponentsInChildren<Button>().Where(b=>indices.Any(i=>b.name=="ability-"+i))
                .OrderByDescending(b=>((RectTransform)b.transform).anchoredPosition.y).ToArray();
            CollectionAssert.AreEqual(indices.Select(i=>"ability-"+i),buttons.Select(b=>b.name),id);
            var viewport=sheet.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Description viewport");
            foreach(int index in indices)
            {
                buttons.Single(b=>b.name=="ability-"+index).onClick.Invoke();
                Assert.AreEqual(MatchAbilitySummaries.Content(unit.Tricks[index],unit,GameText.Spanish).Plain,
                    PlayerDescriptionFormatter.WithoutMarkup(viewport.GetComponentInChildren<Text>().text));
                Assert.IsFalse(PlayerDescriptionFormatter.WithoutMarkup(viewport.GetComponentInChildren<Text>().text).Any(char.IsDigit));
            }
        }
    }
    static void SaveLobbyDetails(string name)
    {
        string output=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","lobby-character-details");Directory.CreateDirectory(output);
        var image=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(output,name+".png"),image.EncodeToPNG());}
        finally{UnityEngine.Object.DestroyImmediate(image);}
    }
}
