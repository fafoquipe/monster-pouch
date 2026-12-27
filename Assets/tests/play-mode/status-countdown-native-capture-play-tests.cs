using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Native capture fixture with controlled read-model counters. Combat mechanics are
// covered separately by CombatHudSnapshotTests. Uses the existing isolated account/view scope.
public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest]public IEnumerator StatusCountdownAndLargerEmblemsAt540x960()=>CaptureStatusCountdown(540,960);
    [UnityTest]public IEnumerator StatusCountdownAndLargerEmblemsAt1080x2400()=>CaptureStatusCountdown(1080,2400);

    IEnumerator CaptureStatusCountdown(int width,int height)
    {
        var preview=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("MonsterPouchLayoutPreview")).First(t=>t!=null);
        preview.GetMethod("Resize").Invoke(null,new object[]{width+"x"+height});
        for(int i=0;i<120&&(Screen.width!=width||Screen.height!=height);i++)yield return null;
        Assert.AreEqual(new Vector2Int(width,height),new Vector2Int(Screen.width,Screen.height));
        var match=ui.Match;match.Menu();
        Assert.IsTrue(match.StartOnlineMatch(BoardSide.Blue,"popow",new[]{"trimol","tsu","atong"},"drayven",new[]{"alboguera"},2061126,
            localAccess:AbilityAccessSnapshot.Unrestricted,rivalAccess:AbilityAccessSnapshot.Unrestricted));
        match.Player.AddCombatCoins(1000);
        int x=1;
        foreach(string id in new[]{"trimol","tsu","atong"})
        {
            int slot=PresentationOffer(match,id);
            Assert.IsTrue(match.BuyAndPlace(slot,match.Player.Offers[slot].Token,match.Board.GetCell(x++,8)),id);
            var owned=match.Player.Owned[id];for(int i=0;i<3;i++)owned.Tricks[i]=true;
        }
        // Robtron's always-critical Trick is intentionally absent in this countdown example.
        match.Player.Owned["atong"].Tricks[1]=false;
        match.Player.Monster.Tricks[1]=true;
        typeof(OwnedUnit).GetProperty("UpgradePurchasedRound").SetValue(match.Player.Monster,1);
        match.SetReady(true);match.SetOpponentReady(true);
        Assert.IsTrue(match.RevealOpponent(Array.Empty<PreparationCommand>(),match.Round));Assert.IsTrue(match.StartOnlineCombat(match.Round));
        yield return null;yield return null;
        float arrivalsDeadline=Time.realtimeSinceStartup+8;
        while((ui.AreRoundArrivalsInProgress||ui.MapTransitionActive)&&Time.realtimeSinceStartup<arrivalsDeadline)yield return null;
        Assert.IsFalse(ui.AreRoundArrivalsInProgress);Assert.IsFalse(ui.MapTransitionActive);
        var sim=match.Simulation;
        var clocks=((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().ToArray();
        object Clock(BattleUnit unit)=>clocks.Single(c=>(BattleUnit)c.GetType().GetField("Unit").GetValue(c)==unit);
        void Set(object actor,string name,object value)=>actor.GetType().GetField(name).SetValue(actor,value);
        foreach(var clock in clocks){Set(clock,"NextAttack",int.MaxValue);Set(clock,"NextMove",int.MaxValue);}
        var actors=new[]{match.Actors[match.Player.Monster],match.Actors[match.Player.Owned["trimol"]],match.Actors[match.Player.Owned["tsu"]],match.Actors[match.Player.Owned["atong"]]};
        // A real existing personal modifier remains visible beyond the .45 s proc notice.
        Set(Clock(actors[1]),"ExternalDamageUntil",30);Set(Clock(actors[1]),"ExternalDamageBonus",3);
        foreach(var actor in actors)Set(Clock(actor),"Attacks",0);
        yield return null;yield return null;
        string directory=Path.GetFullPath(Path.Combine("Logs","local-validation","status-countdown-hud",System.DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ"),width+"x"+height));Directory.CreateDirectory(directory);
        yield return SaveStatusCountdownCapture(directory,"01-initial");
        for(int attacks=1;attacks<=3;attacks++)
        {
            sim.Step(.1f);foreach(var actor in actors)Set(Clock(actor),"Attacks",attacks);
            yield return null;yield return null;
            yield return SaveStatusCountdownCapture(directory,attacks==1?"02-two":attacks==2?"03-one":"04-activated");
        }
        var popow=ui.CanvasRoot.GetComponentsInChildren<UnitVitalsUI>().Single(v=>v.name=="health-"+actors[0].UnitId);
        var emblem=popow.transform.Find("Faction leader emblem").GetComponent<Image>();
        Assert.AreSame(LeaderBadgeArtwork.Get("popow",true),emblem.sprite);Assert.IsTrue(emblem.GetComponent<Outline>().enabled);
        var passive=popow.transform.Find("passive-popow-sweep");Assert.NotNull(passive);
        Assert.AreEqual("",passive.GetComponentInChildren<Text>().text);
        Assert.AreSame(RuleEffectHudIcons.Small(RuleEffectId.Stun),passive.GetComponentInChildren<Image>().sprite);
        yield return new WaitForSecondsRealtime(.15f); // Controller is disabled; hold the authoritative clock.
        Assert.AreEqual("",passive.GetComponentInChildren<Text>().text,"An unchanged combat clock freezes the activation acknowledgment.");
        yield return SaveStatusCountdownCapture(directory,"05-frozen-combat-clock");
        sim.Step(.5f);yield return null;yield return null;
        Assert.AreEqual("3",passive.GetComponentInChildren<Text>().text);
        var trimol=ui.CanvasRoot.GetComponentsInChildren<UnitVitalsUI>().Single(v=>v.name=="health-"+actors[1].UnitId);
        Assert.NotNull(trimol.transform.Find("status-attack-up"),"The real personal buff outlives the proc acknowledgment.");
        yield return SaveStatusCountdownCapture(directory,"06-notice-expired-real-buff-active");
        sim.Step(2.3f);yield return null;yield return null;
        Assert.IsFalse(trimol.GetComponentsInChildren<CombatBadgeRing>().Any(r=>r.name=="status-attack-up"));
        yield return SaveStatusCountdownCapture(directory,"07-real-buff-expired");
        match.Menu();ui.OpenCollection();yield return null;yield return null;
        var grid=ui.CanvasRoot.GetComponentsInChildren<CollectionGridWindow>().Single();Assert.IsTrue(grid.EnsureVisible("cael"));yield return null;
        var collection=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="loadout-cael");
        var normal=collection.Find("Hero roster emblem").GetComponent<Image>();
#if ERONYA_BOT_BETA
        Assert.AreSame(LeaderBadgeArtwork.Get("cael",false),normal.sprite);Assert.IsNull(normal.GetComponent<Outline>());
#else
        Assert.AreSame(LeaderBadgeArtwork.Get("cael",true),normal.sprite);Assert.IsNull(normal.GetComponent<Outline>());
#endif
        yield return SaveStatusCountdownCapture(directory,"08-collection-normal-emblems");
    }
    static IEnumerator SaveStatusCountdownCapture(string directory,string name)
    {
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();
        var shot=ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            Assert.AreEqual(Screen.width,shot.width);Assert.AreEqual(Screen.height,shot.height);
            File.WriteAllBytes(Path.Combine(directory,name+".png"),shot.EncodeToPNG());
        }
        finally{UnityEngine.Object.DestroyImmediate(shot);}
    }
}
