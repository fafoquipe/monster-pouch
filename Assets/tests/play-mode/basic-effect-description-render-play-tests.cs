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
    [UnityTest]public IEnumerator AuthoredBasicListOrderDeletionAndDestinationsRenderOnBothSurfaces()
    {
        var show=typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic);
        var d=ui.Match.Config.Get("hymay");bool priorAuthored=d.BasicEffectsAuthored;var priorEffects=d.BasicEffects;
        float priorSlow=d.BasicSlowPercent,priorSlowTime=d.BasicSlowDuration;
        try
        {
            foreach(bool es in new[]{true,false})foreach(bool lobby in new[]{true,false})
            {
                GameText.SetLanguage(es);ui.Match.Menu();d.BasicEffectsAuthored=true;d.BasicSlowPercent=97;d.BasicSlowDuration=3;
                var slow=new BasicEffectAssignment{Payload=new EffectPayload{Effect=RuleEffectId.Slow,Amount=35,DurationSeconds=2}};
                var stun=new BasicEffectAssignment{Payload=new EffectPayload{Effect=RuleEffectId.Stun,DurationSeconds=1.5f}};
                d.BasicEffects=new[]{slow,stun};
                Text label=null;
                IEnumerator Render()
                {
                    if(lobby)ui.OpenLobbyCharacterDetails(d.Id,-2);else show.Invoke(ui,new object[]{new OwnedUnit(d),false,false,-2,null});
                    yield return new WaitForSecondsRealtime(.35f);Canvas.ForceUpdateCanvases();yield return null;
                    label=ui.CanvasRoot.GetComponentsInChildren<Text>().Single(t=>lobby?t.name=="Lobby skill description":t.transform.parent.name=="Description viewport");
                    Assert.AreEqual(lobby?LocalGameUI.BasicAttackDetailText(new OwnedUnit(d)):MatchAbilitySummaries.BasicContent(new OwnedUnit(d),es).Plain,PlayerDescriptionFormatter.WithoutMarkup(label.text));
                    if(!lobby)Assert.IsFalse(PlayerDescriptionFormatter.WithoutMarkup(label.text).Any(char.IsDigit),"Match descriptions have no visible values.");
                    Assert.IsTrue(label.supportRichText);Assert.That(label.text,Does.Not.Contain("97").And.Not.Contain("×").And.Not.Contain("{"));
                }
                yield return Render();string plain=PlayerDescriptionFormatter.WithoutMarkup(label.text);
                Assert.Less(plain.IndexOf(es?"RALENTIZACIÓN":"SLOW",StringComparison.Ordinal),plain.IndexOf(es?"ATURDIMIENTO":"STUN",StringComparison.Ordinal));
                d.BasicEffects=new[]{stun,slow};yield return Render();plain=PlayerDescriptionFormatter.WithoutMarkup(label.text);
                Assert.Less(plain.IndexOf(es?"ATURDIMIENTO":"STUN",StringComparison.Ordinal),plain.IndexOf(es?"RALENTIZACIÓN":"SLOW",StringComparison.Ordinal));
                slow.Destination=BasicEffectDestination.Ground;slow.GroundDuration=40;slow.GroundInterval=.5f;yield return Render();
                Assert.That(label.text,Does.Contain(es?"suelo":"ground").And.Not.Contain("40 s").And.Contain("<color=#"),"The brief copy must retain the authored ground destination.");
                if(lobby)Assert.That(label.text,Does.Contain("0.5 s"));
                else Assert.That(label.text,Does.Not.Contain("0.5 s"));
                string folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/player-description-effects");Directory.CreateDirectory(folder);
                string file=Path.Combine(folder,"basic-authored-"+(lobby?"lobby":"battle")+"-"+(es?"es":"en")+".png");
                yield return new WaitForEndOfFrame();ScreenCapture.CaptureScreenshot(file);
                float deadline=Time.realtimeSinceStartup+10;while((!File.Exists(file)||new FileInfo(file).Length<24)&&Time.realtimeSinceStartup<deadline)yield return null;
                Assert.IsTrue(File.Exists(file)&&new FileInfo(file).Length>=24);
                d.BasicEffects=new[]{stun};yield return Render();Assert.That(label.text,Does.Not.Contain(es?"RALENTIZACIÓN":"SLOW"));
                d.BasicEffects=Array.Empty<BasicEffectAssignment>();yield return Render();
                Assert.That(label.text,Does.Not.Contain(es?"ATURDIMIENTO":"STUN").And.Not.Contain("<color=#"));
                if(lobby)Assert.That(label.text,Does.Contain(es?"Daño:":"Damage:"));
                else Assert.That(PlayerDescriptionFormatter.WithoutMarkup(label.text),Does.Contain(es?"proyectil":"projectile"));
            }
        }
        finally{d.BasicEffectsAuthored=priorAuthored;d.BasicEffects=priorEffects;d.BasicSlowPercent=priorSlow;d.BasicSlowDuration=priorSlowTime;}
    }
}
