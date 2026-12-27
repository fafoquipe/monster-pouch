using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest]public IEnumerator CustomAbilityNamesContainingEffectsStayUnchangedInBothLanguagesAndSurfaces()
    {
        var show=typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic);
        var d=ui.Match.Config.Get("hymay");string priorEs=d.BaseAbility.NameEs,priorEn=d.BaseAbility.NameEn;
        try
        {
            foreach(var pair in new[]{new[]{"Tirón aturdidor","Stunning Pull"},new[]{"ATURDIMIENTO CURA","STUN HEAL"}})
            foreach(bool es in new[]{true,false})foreach(bool lobby in new[]{true,false})
            {
                GameText.SetLanguage(es);ui.Match.Menu();d.BaseAbility.NameEs=pair[0];d.BaseAbility.NameEn=pair[1];
                if(lobby)ui.OpenLobbyCharacterDetails(d.Id,0);else show.Invoke(ui,new object[]{new OwnedUnit(d),false,false,0,null});
                yield return new WaitForSecondsRealtime(.35f);Canvas.ForceUpdateCanvases();yield return null;
                var label=ui.CanvasRoot.GetComponentsInChildren<Text>().Single(t=>lobby?t.name=="Lobby skill description":t.transform.parent.name=="Description viewport");
                string expected=lobby?GameText.AbilityDescription(d.Tricks[0],d,es):MatchAbilitySummaries.Content(d.Tricks[0],d,es).Plain;
                if(!lobby)Assert.IsFalse(PlayerDescriptionFormatter.WithoutMarkup(label.text).Any(char.IsDigit));
                Assert.AreEqual(expected,PlayerDescriptionFormatter.WithoutMarkup(label.text));
                StringAssert.StartsWith(pair[es?0:1]+(es?" gana ":" gains ")+"<color=#",label.text);
                Assert.AreEqual(1,Regex.Matches(label.text,"<color=").Count,"Names must never acquire effect color spans.");
                Assert.IsTrue(label.supportRichText);Assert.Greater(label.cachedTextGenerator.vertexCount,4);
            }
        }
        finally{d.BaseAbility.NameEs=priorEs;d.BaseAbility.NameEn=priorEn;}
    }
}
