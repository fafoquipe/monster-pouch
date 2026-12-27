using System;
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

// Real engine captures using a temporary profile; never alter a player's account.
public sealed class StoreListingCapturePlayTests
{
    const BindingFlags Hidden=BindingFlags.NonPublic|BindingFlags.Instance;
    static string Output => Path.GetFullPath("Logs/store-listing");
    ReleaseVisualAcceptancePlayTests fixture;
    LocalGameUI ui;
    [SetUp] public void Setup(){fixture=new ReleaseVisualAcceptancePlayTests();fixture.Setup();Directory.CreateDirectory(Output);}
    [UnityTearDown] public IEnumerator Cleanup(){if(fixture!=null)yield return fixture.Cleanup();}
    IEnumerator Capture(string name)
    {
        yield return new WaitForSecondsRealtime(.6f);
        yield return new WaitForEndOfFrame();
        string path=Path.Combine(Output,name+".png");
        if(File.Exists(path))File.Delete(path);
        ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<120;i++){yield return null;if(i>3&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path),path);
        var png=File.ReadAllBytes(path);
        int Size(int n)=>png[n]<<24|png[n+1]<<16|png[n+2]<<8|png[n+3];
        Assert.AreEqual(1080,Size(16));Assert.AreEqual(1920,Size(20));
        TestContext.WriteLine(path);
    }
    [UnityTest] public IEnumerator AuthenticScreenshotsWithPublicLeadersOnly()
    {
        yield return (IEnumerator)typeof(ReleaseVisualAcceptancePlayTests).GetMethod("Load",Hidden).Invoke(fixture,new object[]{1080,1920});
        ui=(LocalGameUI)typeof(ReleaseVisualAcceptancePlayTests).GetField("ui",Hidden).GetValue(fixture);
        var deck=(DeckLibrary)typeof(LocalGameUI).GetField("decks",Hidden).GetValue(ui);
        var pieces=new[]{"guarda-veterano","arboreo","antidota"};
        deck.Current.Monster="cael";deck.Current.Whelps=new string[MatchConfig.MaxWhelpTypes];
        Array.Copy(pieces,deck.Current.Whelps,pieces.Length);
        typeof(LocalGameUI).GetMethod("ApplyDeck",Hidden).Invoke(ui,null);
        typeof(LocalGameUI).GetMethod("PersistDeck",Hidden).Invoke(ui,null);
        ui.SelectTableSkin(CardTableTheme.FromMapId("naturalis"));
        float until=Time.realtimeSinceStartup+20;
        while((ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        foreach(bool spanish in new[]{true,false})
        {
            GameText.SetLanguage(spanish);string lang=spanish?"es":"en";
            ui.Match.Menu();ui.CloseModal();ui.OpenHome();ui.RenderPage();
            yield return Capture(lang+"-01-lobby");
            ui.OpenLobbyCharacterDetails("cael");yield return Capture(lang+"-02-cael");ui.CloseModal();
            ui.OpenLobbyCharacterDetails("drayven");yield return Capture(lang+"-03-drayven");ui.CloseModal();
            ui.Match.LocalBotSettings=new BotPreparationSettings{EronyaHeroPercent=100,EronyaPiecePercent=100};
            // Use the unlocked-arena roster in this disposable capture match, so the bot has
            // enough Eronys for a full deck instead of filling the first arena's three slots with Whelps.
            ui.Match.CurrentLocalTrophies=()=>2400;
            Assert.IsTrue(ui.Match.StartMatch("cael",pieces,271127,"naturalis","naturalis"),ui.Match.Notice);
            Assert.IsTrue(EronyaRoster.IsId(ui.Match.Bot.Monster.Definition.Id),"Do not reveal another Monster in promotional images.");
            ui.RenderPage();
            until=Time.realtimeSinceStartup+20;
            while((!ui.BriefReady||ui.MapTransitionActive||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<until)yield return null;
            Assert.IsTrue(ui.BriefReady);
            yield return Capture(lang+"-04-preparacion");
            int placed=0;
            for(int slot=0;slot<ui.Match.Player.Offers.Count&&placed<2;slot++)
            {
                var offer=ui.Match.Player.Offers[slot];if(offer==null)continue;
                if(ui.Match.BuyAndPlace(slot,offer.Token,ui.Match.Board.GetCell(placed+1,7),false))placed++;
            }
            typeof(MatchController).GetMethod("BeginCombat",Hidden).Invoke(ui.Match,null);
            ui.Match.enabled=true;yield return new WaitForSecondsRealtime(1.4f);ui.Match.enabled=false;
            Assert.IsTrue(ui.Match.Actors.Values.All(a=>a.IsCombatSummon||EronyaRoster.IsId(a.BaseStats.DefinitionId)),
                "Only public Eronya characters in the capture: "+string.Join(", ",ui.Match.Actors.Values.Select(a=>a.BaseStats.DefinitionId)));
            yield return Capture(lang+"-05-combate");
        }
    }
}
