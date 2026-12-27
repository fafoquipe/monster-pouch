using System;
using System.Collections;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

// Uses the existing real-scene, portrait Game View and isolated persistence fixture.
public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest] public IEnumerator NativeRoundPurchaseNoticeCaptureAndThirdRoundInspectionKeepTheSecondTrick()
    {
        var match=ui.Match;match.Menu();
        Assert.IsTrue(match.StartOnlineMatch(BoardSide.Blue,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},741));
        match.Player.AddCombatCoins(1000);match.Bot.AddCombatCoins(1000);
        int Offer()=>Enumerable.Range(0,match.Player.Offers.Count).First(i=>match.Player.Offers[i]?.UnitId=="atori");
        void Begin()
        {
            match.SetReady(true);match.SetOpponentReady(true);
            Assert.IsTrue(match.RevealOpponent(Array.Empty<PreparationCommand>(),match.Round));
            Assert.IsTrue(match.StartOnlineCombat(match.Round));
        }
        void Next()
        {
            foreach(var actor in match.Actors.Values.Where(a=>a.RoundSide==BoardSide.Red).ToArray())actor.ApplyDamage(actor.CurrentHealth+999);
            match.Advance(.1f);Assert.AreEqual(MatchPhase.RoundResult,match.Phase);Assert.IsTrue(match.NextOnlineRound(match.Round));
        }
        int first=Offer();Assert.IsTrue(match.BuyAndPlace(first,match.Player.Offers[first].Token,match.Board.GetCell(0,9)));
        var own=match.Player.Owned["atori"];int slot=Offer();Assert.IsTrue(match.BuyTrick("atori",0,slot,match.Player.Offers[slot].Token));
        Assert.IsTrue(match.UpgradeMonster(0));Begin();
        var reveal=ui.GetComponent<RoundUpgradeReveal>();Assert.NotNull(reveal);
        float deadline=Time.realtimeSinceStartup+4;
        while(reveal.PresentationAge<.70f&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.That(reveal.PresentationAge,Is.InRange(.7f,1.05f));
        Canvas.ForceUpdateCanvases();
        foreach(var owned in new[]{own,match.Player.Monster})
        {
            var actor=match.Actors[owned];var row=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Round upgrades "+actor.GetInstanceID());
            var bar=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="health-"+actor.UnitId);
            var rowCorners=new Vector3[4];var barCorners=new Vector3[4];row.GetWorldCorners(rowCorners);bar.GetWorldCorners(barCorners);
            Assert.Greater(rowCorners[0].y,barCorners[2].y,"Purchase icons must sit above the real life gauge.");
            var image=row.GetComponentInChildren<Image>();Assert.IsTrue(image.preserveAspect);Assert.AreEqual(Color.white,image.color);
        }
        yield return new WaitForEndOfFrame();SaveRoundUpgradeCapture("round-1-hero-and-piece-mid-notice");
        Next();match.Player.AddCombatCoins(1000);slot=Offer();Assert.IsTrue(match.BuyTrick("atori",1,slot,match.Player.Offers[slot].Token));Begin();
        yield return null;Next();Begin();yield return null;yield return null;
        Assert.AreEqual(0,reveal.VisibleUnitCount,"Round 3 has no purchase, so it must not replay the second Trick's notice.");
        Assert.IsTrue(own.Tricks[1]);Assert.AreEqual(2,own.TrickPurchasedRound(1));
        ui.ShowInspection(own,false);yield return null;
        var tile=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="ability-1");tile.onClick.Invoke();yield return null;
        var expected=AbilityArtwork.Get(own.Definition.Tricks[1].EffectId);
        Assert.IsTrue(tile.GetComponentsInChildren<Image>().Any(i=>i.sprite==expected),"Normal inspection retains the equipped second Trick's real art.");
        var detail=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Selected ability");
        Assert.IsTrue(detail.GetComponentsInChildren<Text>().Any(t=>t.text==GameText.AbilityName(own.Definition.Tricks[1])));
        yield return new WaitForEndOfFrame();SaveRoundUpgradeCapture("round-3-no-purchase-second-trick-normal-inspection");
    }
    static void SaveRoundUpgradeCapture(string name)
    {
        string directory=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","round-upgrade-reveal");Directory.CreateDirectory(directory);
        var image=ScreenCapture.CaptureScreenshotAsTexture();
        try{File.WriteAllBytes(Path.Combine(directory,name+".png"),image.EncodeToPNG());}
        finally{UnityEngine.Object.DestroyImmediate(image);}
    }
}
