using System;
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
    [UnityTest] public IEnumerator SourceEffectsKeepTheirOrderAndColorsInLobbyAndBattleCards()
    {
        var show=typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic);
        var selections=new[]{new{Id="hymay",Slot=-1},new{Id="hymay",Slot=0},new{Id="trimol",Slot=1},new{Id="suki",Slot=-1},new{Id="antidota",Slot=1}};
        string directory=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/player-description-effects");Directory.CreateDirectory(directory);
        foreach(bool es in new[]{true,false})
        foreach(bool lobby in new[]{true,false})
        foreach(var selection in selections)
        {
            GameText.SetLanguage(es);ui.Match.Menu();var d=ui.Match.Config.Get(selection.Id);Assert.NotNull(d);
            if(lobby)ui.OpenLobbyCharacterDetails(selection.Id,selection.Slot);
            else show.Invoke(ui,new object[]{new OwnedUnit(d),false,false,selection.Slot,null});
            yield return new WaitForSecondsRealtime(.35f);Canvas.ForceUpdateCanvases();yield return null;
            var description=ui.CanvasRoot.GetComponentsInChildren<Text>().Single(t=>lobby?t.name=="Lobby skill description":t.transform.parent.name=="Description viewport");
            var a=selection.Slot<0?d.BaseAbility:d.Tricks[selection.Slot];
            string plain=lobby?GameText.AbilityDescription(a,d,es):MatchAbilitySummaries.Content(a,d,es).Plain;
            if(!lobby)Assert.IsFalse(plain.Any(char.IsDigit));
            Assert.IsTrue(description.supportRichText);Assert.AreEqual(plain,PlayerDescriptionFormatter.WithoutMarkup(description.text));
            Assert.That(description.text,Does.Contain("<color=#").And.Not.Contain("{").And.Not.Contain("×"));
            Assert.Greater(description.cachedTextGenerator.vertexCount,4);Assert.GreaterOrEqual(description.rectTransform.rect.height,description.transform.parent.GetComponent<RectTransform>().rect.height);
            if(selection.Id=="trimol")
            {
                if(lobby)StringAssert.StartsWith(GameText.AbilityName(d.BaseAbility,es)+(es?" gana ATURDIMIENTO.":" gains STUN."),plain);
                else
                {
                    StringAssert.Contains(GameText.AbilityName(d.BaseAbility,es),plain);
                    Assert.That(plain,Does.Contain(es?"ATURDIMIENTO":"STUN").IgnoreCase);
                }
            }
            string file=Path.Combine(directory,selection.Id+"-"+selection.Slot+"-"+(lobby?"lobby":"battle")+"-"+(es?"es":"en")+".png");
            yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(file);
            float deadline=Time.realtimeSinceStartup+10;while((!File.Exists(file)||new FileInfo(file).Length<24)&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.IsTrue(File.Exists(file)&&new FileInfo(file).Length>=24,file);
        }
    }
}
