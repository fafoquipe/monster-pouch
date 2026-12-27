using System;
using System.Collections;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class RoundUpgradeRevealPlayTests
{
    GameObject root;RectTransform canvas;MatchController match;MatchConfig config;RoundUpgradeReveal reveal;
    [SetUp] public void Setup()
    {
        root=new GameObject("Round upgrade native fixture");config=MatchConfig.CreateDocumented();config.RoundIncome=new[]{1000};
        var board=root.AddComponent<BoardManager>();board.BuildBoard();var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,new Vector2(1,-1),Vector2.zero);
        match=root.AddComponent<MatchController>();match.Configure(config,board,mapper);match.enabled=false;
        canvas=new GameObject("Upgrade canvas",typeof(RectTransform),typeof(Canvas)).GetComponent<RectTransform>();canvas.SetParent(root.transform,false);LocalGameUI.SetRect(canvas,new Rect(0,0,540,960));
        reveal=root.AddComponent<RoundUpgradeReveal>();reveal.Configure(match,canvas,a=>new Vector2(100+a.CurrentCell.X*50,200+a.CurrentCell.Y*46));
        Assert.IsTrue(match.StartOnlineMatch(BoardSide.Blue,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},741));
    }
    [TearDown] public void Cleanup(){match.Menu();Object.DestroyImmediate(root);Object.DestroyImmediate(config);Time.timeScale=1;}
    void Begin(params PreparationCommand[] remote){match.SetReady(true);match.SetOpponentReady(true);Assert.IsTrue(match.RevealOpponent(remote,match.Round));Assert.IsTrue(match.StartOnlineCombat(match.Round));}
    int Offer()=>Enumerable.Range(0,match.Player.Offers.Count).First(i=>match.Player.Offers[i]?.UnitId=="atori");
    OwnedUnit BuyBase(){int i=Offer();Assert.IsTrue(match.BuyAndPlace(i,match.Player.Offers[i].Token,match.Board.GetCell(0,match.LocalSide==BoardSide.Blue?9:0)));return match.Player.Owned["atori"];}
    void Buy(int trick){int slot=Offer();Assert.IsTrue(match.BuyTrick("atori",trick,slot,match.Player.Offers[slot].Token));}
    void NextRound(){foreach(var a in match.Actors.Values.Where(a=>a.RoundSide==match.RivalSide).ToArray())a.ApplyDamage(a.CurrentHealth+999);match.Advance(.1f);Assert.AreEqual(MatchPhase.RoundResult,match.Phase);Assert.IsTrue(match.NextOnlineRound(match.Round));}
    Image[] Icons()=>canvas.GetComponentsInChildren<Image>().Where(i=>i.name.StartsWith("Obtained trick ")).ToArray();

    [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
    public void GenuineLocalAndRemotePurchasesResolveFullCurrentIconsAndNeverChangeTheCombatClock(BoardSide localSide)
    {
        match.Menu();Assert.IsTrue(match.StartOnlineMatch(localSide,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},741));
        var peerObject=new GameObject("Actual red journal peer");peerObject.transform.SetParent(root.transform,false);
        var peerBoard=peerObject.AddComponent<BoardManager>();peerBoard.BuildBoard();var peerMapper=peerObject.AddComponent<BoardWorldMapper>();peerMapper.Configure(peerBoard,peerObject.transform,new Vector2(1,-1),Vector2.zero);
        var peer=peerObject.AddComponent<MatchController>();peer.Configure(config,peerBoard,peerMapper);peer.enabled=false;
        Assert.IsTrue(peer.StartOnlineMatch(match.RivalSide,"popow",new[]{"atori"},"bugaloo",new[]{"atori"},741));
        var sold=BuyBase();Buy(1);Assert.IsTrue(match.Sell(sold));Assert.IsTrue(match.Reroll(match.Player.OfferVersion));
        var own=BuyBase();Buy(2);Buy(0);Assert.IsTrue(match.UpgradeMonster(1));
        Assert.IsTrue(peer.UpgradeMonster(2));peer.SetReady(true);peer.SetOpponentReady(true);
        Assert.IsTrue(peer.RevealOpponent(match.PreparationCommands.ToArray(),peer.Round));
        Begin(peer.PreparationCommands.ToArray());Assert.IsTrue(peer.StartOnlineCombat(peer.Round));
        Assert.AreEqual(match.OnlineDigest(),peer.OnlineDigest());
        foreach(var pair in match.Player.Owned)
            CollectionAssert.AreEqual(Enumerable.Range(0,3).Select(pair.Value.TrickPurchasedRound),Enumerable.Range(0,3).Select(peer.Bot.Owned[pair.Key].TrickPurchasedRound));
        CollectionAssert.AreEqual(Enumerable.Range(0,3).Select(match.Bot.Monster.TrickPurchasedRound),Enumerable.Range(0,3).Select(peer.Player.Monster.TrickPurchasedRound));
        float combatRemaining=match.Remaining;reveal.Refresh(.4f);
        Assert.AreEqual(1,reveal.VisibleUnitCount);Assert.AreEqual(1,Icons().Length);
        foreach(var image in Icons())
        {
            Assert.NotNull(image.sprite);Assert.AreEqual(Color.white,image.color);Assert.IsTrue(image.preserveAspect);Assert.IsFalse(image.raycastTarget);
            Assert.IsNull(image.GetComponent<Mask>());Assert.IsNull(image.GetComponent<RectMask2D>());Assert.NotNull(image.GetComponent<Outline>());Assert.GreaterOrEqual(image.GetComponents<Shadow>().Length,2);
        }
        Assert.IsFalse(canvas.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Round upgrades "+match.Actors[own].GetInstanceID()),"Own purchases already appeared during preparation.");
        var shown=match.Bot.Monster;var actor=match.Actors[shown];var row=canvas.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Round upgrades "+actor.GetInstanceID());
        var expected=shown.Definition.TrickDisplayOrder().Where(i=>shown.Tricks[i]&&shown.TrickPurchasedRound(i)==match.Round).ToArray();
        CollectionAssert.AreEqual(expected.Select(i=>"Obtained trick "+i),row.GetComponentsInChildren<Image>().Select(i=>i.name));
        foreach(var image in row.GetComponentsInChildren<Image>())
        {int index=int.Parse(image.name.Substring("Obtained trick ".Length));Assert.AreSame(AbilityArtwork.Get(shown.Definition.Tricks[index].EffectId),image.sprite);}
        Assert.AreEqual(combatRemaining,match.Remaining);Assert.AreEqual(0,match.Simulation.Elapsed);
        var original=row;match.Reject("QA refresh");reveal.Refresh(.1f);Assert.AreSame(original,canvas.GetComponentsInChildren<RectTransform>().Single(r=>r.name==row.name));
        reveal.Refresh(3);Assert.AreEqual(0,reveal.VisibleUnitCount);match.Reject("QA repeat");reveal.Refresh(0);Assert.AreEqual(0,reveal.VisibleUnitCount);
    }
    [Test] public void SecondRoundShowsOnlyItsNewTrickAndAThirdRoundWithoutPurchasesShowsNothing()
    {
        var own=BuyBase();Buy(2);Begin(new PreparationCommand{kind="upgrade",index=2});reveal.Refresh(.5f);Assert.AreEqual(1,Icons().Length);
        NextRound();Buy(0);Begin(new PreparationCommand{kind="upgrade",index=0});reveal.Refresh(.5f);
        CollectionAssert.AreEqual(new[]{"Obtained trick 0"},Icons().Select(i=>i.name));Assert.AreEqual(1,own.TrickPurchasedRound(2));Assert.AreEqual(2,own.TrickPurchasedRound(0));
        NextRound();Begin();reveal.Refresh(.5f);Assert.AreEqual(0,reveal.VisibleUnitCount);Assert.IsEmpty(Icons());
    }
    [UnityTest] public IEnumerator NativeLateUpdatesFinishOnceAndComponentReenableDoesNotReplayTheRound()
    {
        match.Menu();Assert.IsTrue(match.StartMatch("bugaloo",new[]{"atori"},741));
        Assert.IsTrue(match.UpgradeMonster(0));match.Ready();float combatRemaining=match.Remaining;yield return null;yield return null;
        Assert.GreaterOrEqual(reveal.VisibleUnitCount,1);float age=reveal.PresentationAge;
        yield return new WaitForSeconds(.2f);Assert.Greater(reveal.PresentationAge,age);
        age=reveal.PresentationAge;match.Pause(true);reveal.Refresh(.5f);Assert.AreEqual(age,reveal.PresentationAge);
        foreach(var image in Icons())Assert.AreEqual(0,image.transform.parent.GetComponent<CanvasGroup>().alpha);
        match.Pause(false);reveal.Refresh(0);Assert.AreEqual(age,reveal.PresentationAge);
        reveal.enabled=false;reveal.enabled=true;yield return null;Assert.AreEqual(0,reveal.VisibleUnitCount);
        Assert.AreEqual(combatRemaining,match.Remaining);Assert.AreEqual(0,match.Simulation.Elapsed);
    }
    [Test] public void LegacyBitsAndCopiedSummonReceiptsDoNotInventAcquisitionsAndExitIsGradual()
    {
        match.Player.Monster.Tricks[0]=true; // Existing session without new provenance.
        reveal.enabled=false;Begin(new PreparationCommand{kind="upgrade",index=2});
        var own=new MatchController.OpponentEcho(match.Bot.Monster,match.Round).Inspection;
        var cloneObject=new GameObject("Copied summon receipt");cloneObject.transform.SetParent(root.transform,false);
        var clone=cloneObject.AddComponent<SummonUnit>();clone.Initialize("copied-summon",BoardSide.Red,UnitStats.FromDefinition(own.Definition,own,false),true);
        var free=match.Board.GetAllCells().First(c=>!c.IsOccupied&&!c.IsReserved&&!c.IsBlocked);
        Assert.IsTrue(match.Board.TryOccupyCell(clone,free.X,free.Y));
        ((System.Collections.Generic.IDictionary<OwnedUnit,BattleUnit>)match.Actors).Add(own,clone);
        reveal.enabled=true;reveal.Refresh(.3f);
        Assert.AreEqual(1,reveal.VisibleUnitCount);Assert.AreEqual("Obtained trick 2",Icons().Single().name);
        reveal.Refresh(RoundUpgradeReveal.HoldSeconds+.175f-.3f);Assert.AreEqual(1,reveal.VisibleUnitCount);
        var group=Icons().Single().transform.parent.GetComponent<CanvasGroup>();Assert.That(group.alpha,Is.InRange(.15f,.85f));
        Assert.IsFalse(group.blocksRaycasts);reveal.Refresh(1);Assert.AreEqual(0,reveal.VisibleUnitCount);
    }

    [TestCase(true)] [TestCase(false)]
    public void RealBotOnlyShowsItsGenuineCurrentPurchasesAtCombat(bool hasBudget)
    {
        match.Menu();config.RoundIncome=new[]{hasBudget?1000:0};
        Assert.IsTrue(match.StartMatch("bugaloo",new[]{"atori"},741));
        var purchases=match.Bot.Owned.Values.Where(o=>o.Location==UnitLocation.Field)
            .Sum(o=>o.Definition.TrickDisplayOrder().Count(i=>o.Tricks[i]&&o.TrickPurchasedRound(i)==match.Round));
        if(hasBudget)Assert.Greater(purchases,0,"This fixture must exercise actual RunBot purchases.");
        else Assert.AreEqual(0,purchases);
        reveal.Refresh(.5f);Assert.AreEqual(0,reveal.VisibleUnitCount);Assert.IsEmpty(Icons());
        match.Ready();float remaining=match.Remaining;reveal.Refresh(.5f);
        Assert.AreEqual(purchases,Icons().Length);
        foreach(var own in match.Bot.Owned.Values.Where(o=>o.Location==UnitLocation.Field))
        {
            var expected=own.Definition.TrickDisplayOrder().Where(i=>own.Tricks[i]&&own.TrickPurchasedRound(i)==match.Round).ToArray();
            var actor=match.Actors[own];
            var row=canvas.GetComponentsInChildren<RectTransform>().SingleOrDefault(r=>r.name=="Round upgrades "+actor.GetInstanceID());
            if(expected.Length==0){Assert.IsNull(row);continue;}
            Assert.NotNull(row);CollectionAssert.AreEqual(expected.Select(i=>"Obtained trick "+i),row.GetComponentsInChildren<Image>().Select(i=>i.name));
        }
        Assert.AreEqual(remaining,match.Remaining);Assert.AreEqual(0,match.Simulation.Elapsed);
    }

    [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
    public void RivalJournalNeverPresentsDuringPreparationAndOldPurchasesDoNotRepeat(BoardSide localSide)
    {
        match.Menu();Assert.IsTrue(match.StartOnlineMatch(localSide,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},741));
        match.SetReady(true);match.SetOpponentReady(true);
        Assert.IsTrue(match.RevealOpponent(new[]{new PreparationCommand{kind="upgrade",index=1}},match.Round));
        Assert.IsTrue(match.Bot.Monster.Tricks[1]); // Journal is validated, still private to presentation.
        match.Reject("QA repaint after remote journal");reveal.Refresh(.5f);
        Assert.AreEqual(MatchPhase.Preparation,match.Phase);Assert.AreEqual(0,reveal.VisibleUnitCount);Assert.IsEmpty(Icons());
        Assert.IsTrue(match.StartOnlineCombat(match.Round));reveal.Refresh(.5f);
        CollectionAssert.AreEqual(new[]{"Obtained trick 1"},Icons().Select(i=>i.name));
        NextRound();Begin();reveal.Refresh(.5f);Assert.AreEqual(0,reveal.VisibleUnitCount);Assert.IsEmpty(Icons());
        NextRound();Begin(new PreparationCommand{kind="upgrade",index=2});reveal.Refresh(.5f);
        CollectionAssert.AreEqual(new[]{"Obtained trick 2"},Icons().Select(i=>i.name));
    }

    [TestCase(0f)] [TestCase(.45f)] [TestCase(3f)]
    public void ReplacementPresenterResumesUnfinishedReceiptAndNeverReplaysFinishedRound(float elapsed)
    {
        Assert.IsTrue(match.UpgradeMonster(0));Begin(new PreparationCommand{kind="upgrade",index=2});
        reveal.Refresh(elapsed);float capturedAge=reveal.PresentationAge;
        if(elapsed<3)
        {
            var groups=Icons().Select(i=>i.transform.parent.GetComponent<CanvasGroup>()).ToArray();
            Assert.AreEqual(1,groups.Length,"Only the rival repeats its purchase at reveal.");
        }
        Object.DestroyImmediate(reveal);reveal=root.AddComponent<RoundUpgradeReveal>();
        reveal.Configure(match,canvas,a=>new Vector2(200,300));reveal.Refresh(0);
        if(elapsed>=3){Assert.AreEqual(0,reveal.VisibleUnitCount);Assert.IsEmpty(Icons());return;}
        Assert.AreEqual(capturedAge,reveal.PresentationAge);Assert.AreEqual(1,reveal.VisibleUnitCount);Assert.AreEqual(1,Icons().Length);
        reveal.Refresh(.05f);
        Assert.IsTrue(Icons().All(i=>i.transform.parent.GetComponent<CanvasGroup>().alpha>0),"A replacement before the first visible frame must still show the receipt.");
        reveal.Refresh(3);Assert.AreEqual(0,reveal.VisibleUnitCount);
    }

    [Test] public void ReconfigureAndPouchReplacementPreserveActiveRowsAndTheirAge()
    {
        Assert.IsTrue(match.UpgradeMonster(0));Begin(new PreparationCommand{kind="upgrade",index=2});reveal.Refresh(.45f);
        var row=Icons().First().transform.parent;float capturedAge=reveal.PresentationAge;
        // Reconnection may restore a new pouch object in the same live match.
        typeof(MatchController).GetProperty("Player").SetValue(match,new PouchState(config,741,"bugaloo",BoardSide.Blue,new[]{"atori"}));
        match.Reject("QA restored pouch");reveal.Refresh(0);Assert.AreEqual(1,reveal.VisibleUnitCount);Assert.AreSame(row,Icons().First().transform.parent);
        var replacement=new GameObject("Replacement canvas",typeof(RectTransform)).GetComponent<RectTransform>();replacement.SetParent(root.transform,false);
        reveal.Configure(match,replacement,a=>new Vector2(320,410));canvas=replacement;reveal.Refresh(0);
        Assert.AreEqual(capturedAge,reveal.PresentationAge);Assert.AreSame(row,Icons().First().transform.parent);Assert.AreEqual(1,Icons().Length);
        Assert.AreEqual(320,row.GetComponent<RectTransform>().anchoredPosition.x,.01f);
    }

    [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
    public void SameHeroOnBothTeamsKeepsEachUpgradeAboveItsOwnActor(BoardSide side)
    {
        match.Menu();Assert.IsTrue(match.StartOnlineMatch(side,"bugaloo",new[]{"atori"},"bugaloo",new[]{"atori"},745));
        Assert.IsTrue(match.UpgradeMonster(0));Begin(new PreparationCommand{kind="upgrade",index=2});reveal.Refresh(.4f);
        Assert.AreEqual(1,reveal.VisibleUnitCount);
        foreach(var owned in new[]{match.Player.Monster,match.Bot.Monster})
        {
            var actor=match.Actors[owned];
            var row=canvas.GetComponentsInChildren<RectTransform>().SingleOrDefault(r=>r.name=="Round upgrades "+actor.GetInstanceID());
            if(owned==match.Player.Monster){Assert.IsNull(row);continue;}
            Assert.NotNull(row);Assert.AreEqual("Obtained trick 2",row.GetComponentsInChildren<Image>().Single().name);
            Assert.AreEqual(100+actor.CurrentCell.X*50,row.anchoredPosition.x,.01f);
        }
        Object.DestroyImmediate(reveal);reveal=root.AddComponent<RoundUpgradeReveal>();
        reveal.Configure(match,canvas,a=>new Vector2(100+a.CurrentCell.X*50,200+a.CurrentCell.Y*46));reveal.Refresh(0);
        Assert.AreEqual(1,canvas.GetComponentsInChildren<RectTransform>().Where(r=>r.name.StartsWith("Round upgrades ")).Select(r=>r.name).Distinct().Count());
    }

    [Test] public void RivalWaitsForLandingThenUsesLargerIconsWithoutRepeatingOwnPurchases()
    {
        bool landing=true;
        reveal.Configure(match,canvas,a=>new Vector2(100+a.CurrentCell.X*50,200+a.CurrentCell.Y*46),()=>landing);
        Assert.IsTrue(match.UpgradeMonster(0));Begin(new PreparationCommand{kind="upgrade",index=2});
        float combatRemaining=match.Remaining;reveal.Refresh(2);
        Assert.AreEqual(0,reveal.PresentationAge);
        Assert.AreEqual(1,Icons().Length);
        foreach(var icon in Icons())
        {
            Assert.AreEqual(0,icon.transform.parent.GetComponent<CanvasGroup>().alpha);
            Assert.AreEqual(36,icon.rectTransform.rect.width);Assert.AreEqual(36,icon.rectTransform.rect.height);
        }
        landing=false;reveal.Refresh(.15f);
        Assert.AreEqual(.15f,reveal.PresentationAge,.001f);
        Assert.IsTrue(Icons().All(i=>i.transform.parent.GetComponent<CanvasGroup>().alpha>0));
        landing=true;reveal.Refresh(.1f);Assert.AreEqual(.25f,reveal.PresentationAge,.001f,"A later summon cannot restart the round wait.");
        Assert.AreEqual(combatRemaining,match.Remaining);Assert.AreEqual(0,match.Simulation.Elapsed);
    }

    [Test] public void ANewMatchWithTheSameRoundNumberHasItsOwnPurchaseReceipt()
    {
        Assert.IsTrue(match.UpgradeMonster(0));Begin(new PreparationCommand{kind="upgrade",index=0});reveal.Refresh(3);string firstSession=match.SessionId;
        match.Menu();Assert.IsTrue(match.StartOnlineMatch(BoardSide.Blue,"bugaloo",new[]{"atori"},"popow",new[]{"atori"},742));
        Assert.AreNotEqual(firstSession,match.SessionId);Assert.IsTrue(match.UpgradeMonster(0));Begin(new PreparationCommand{kind="upgrade",index=0});reveal.Refresh(.5f);
        Assert.AreEqual(1,reveal.VisibleUnitCount);CollectionAssert.AreEqual(new[]{"Obtained trick 0"},Icons().Select(i=>i.name));
    }
}
