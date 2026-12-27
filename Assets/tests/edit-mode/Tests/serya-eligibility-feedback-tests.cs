using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

public sealed class SeryaEligibilityFeedbackTests
{
    GameObject root;
    MatchConfig config;
    MatchController match;
    PouchState pouch;
    [SetUp]public void Setup()
    {
        config=MatchConfig.CreateDocumented();config.RoundIncome=new[]{100};
        config.Get("serya").Tricks[0].Cost=2;config.Get("serya").Tricks[1].Cost=3;config.Get("serya").Tricks[2].Cost=4;
        pouch=new PouchState(config,27,"serya",BoardSide.Blue,new[]{"atori"});Assert.IsTrue(pouch.BeginPreparation(1));
        root=new GameObject("eligibility-feedback");match=root.AddComponent<MatchController>();
        typeof(MatchController).GetProperty("Config").SetValue(match,config);
        typeof(MatchController).GetProperty("Player").SetValue(match,pouch);
        typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.Preparation);
    }
    [TearDown]public void Cleanup(){Object.DestroyImmediate(root);Object.DestroyImmediate(config);}
    [Test]public void EligibleFirstTrickHasNoBlockingReasonAndQueryDoesNotSpend()
    {
        int coins=pouch.Coins;Assert.IsTrue(match.CanPurchaseAbility(pouch.Monster,0,out _));
        Assert.AreEqual("",match.PurchaseAbilityUnavailableReason(pouch.Monster,0));
        Assert.AreEqual(coins,pouch.Coins);Assert.AreEqual(0,pouch.Monster.TrickCount);
    }
    [TestCase(0,2)][TestCase(0,1)][TestCase(1,0)][TestCase(1,2)][TestCase(2,0)][TestCase(2,1)]
    public void FirstSwitchSetsTheCycleAndEveryRetirementRaisesOnlyItsOwnPrice(int first,int second)
    {
        var hero=pouch.Monster;
        int third=3-first-second, last=-1;
        var expectedPrices=new[]{2,3,4};
        foreach(int next in new[]{first,second,third,first,second,third,first})
        {
            int before=pouch.Coins;
            Assert.IsTrue(match.CanPurchaseAbility(hero,next,out _));
            Assert.AreEqual(expectedPrices[next],hero.TrickPrice(next));
            Assert.IsTrue(match.UpgradeMonster(next));
            Assert.AreEqual(before-expectedPrices[next],pouch.Coins);
            if(last>=0)expectedPrices[last]++;
            var stats=UnitStats.FromDefinition(hero,pouch.Round);
            for(int i=0;i<3;i++)
            {
                Assert.AreEqual(next==i,stats.HasTrick(i));
                Assert.AreEqual(expectedPrices[i],hero.TrickPrice(i));
                Assert.AreEqual(i!=next && i!=last,match.CanPurchaseAbility(hero,i,out _));
            }
            last=next;
        }
    }

    [Test]public void RejectedChoicesPreserveMoneyMovementAndTheCurrentEffect()
    {
        var hero=pouch.Monster;
        Assert.IsTrue(match.UpgradeMonster(0)); Assert.IsTrue(match.UpgradeMonster(2));
        pouch.AddCombatCoins(2-pouch.Coins);
        foreach(int index in new[]{-1,3,0,2,1})
        {
            Assert.IsFalse(match.CanPurchaseAbility(hero,index,out _));
            Assert.IsFalse(match.UpgradeMonster(index));
            Assert.AreEqual(2,pouch.Coins); Assert.AreEqual(6,hero.Paid);
            Assert.AreEqual(1,hero.ReplacementMoves); Assert.AreEqual(1,hero.RequiredHeroTrick);
            Assert.AreEqual(2,hero.ActiveHeroTrick);Assert.AreEqual(3,hero.TrickPrice(0));
        }
        Assert.AreEqual("Ese Trick no es el siguiente del ciclo.",match.PurchaseAbilityUnavailableReason(hero,0));
        Assert.AreEqual("No tienes suficientes Moonkens.",match.PurchaseAbilityUnavailableReason(hero,1));
        pouch.AddCombatCoins(1); Assert.IsTrue(match.UpgradeMonster(1)); Assert.AreEqual(0,pouch.Coins);
        Assert.IsFalse(pouch.TrySell(hero,out _));
    }

    [Test]public void CreditsPayForDistinctPlacementsAndSwapsAndExpireAtReady()
    {
        var hero=pouch.Monster;
        var cells=config.FormationCells(hero.Definition,pouch.Side).Where(c=>c!=hero.Deployment).Take(2).ToArray();
        Assert.IsTrue(pouch.TryBuyAndPlace(0,pouch.Offers[0].Token,UnitLocation.Field,cells[0],out _));
        Assert.IsTrue(match.UpgradeMonster(0));
        pouch.EndPreparation();Assert.IsTrue(pouch.BeginPreparation(2));
        Assert.IsTrue(hero.IsPositionLocked(2));
        Assert.IsTrue(match.UpgradeMonster(2));Assert.IsTrue(match.UpgradeMonster(1));
        Assert.IsFalse(pouch.TrySetLocation(hero,UnitLocation.Field,new Vector2Int(-1,-1),out _));
        Assert.IsTrue(pouch.TrySetLocation(hero,UnitLocation.Field,hero.Deployment,out _));
        Assert.AreEqual(2,hero.ReplacementMoves);
        Assert.IsTrue(pouch.TrySetLocation(hero,UnitLocation.Field,cells[1],out _));
        Assert.IsTrue(pouch.TryExchange("atori",hero.Definition.Id,out _,out _));
        Assert.AreEqual(0,hero.ReplacementMoves);Assert.AreEqual(cells[0],hero.Deployment);
        Assert.IsFalse(pouch.TryExchange(hero.Definition.Id,"atori",out _,out _));
        Assert.IsTrue(match.UpgradeMonster(0));Assert.AreEqual(1,hero.ReplacementMoves);
        hero.MarkedPositionRound=1;
        Assert.IsFalse(pouch.TryExchange("atori",hero.Definition.Id,out _,out _));
        Assert.AreEqual(1,hero.ReplacementMoves);
        pouch.EndPreparation();Assert.IsTrue(pouch.BeginPreparation(3));
        Assert.AreEqual(0,hero.ReplacementMoves);Assert.IsTrue(hero.IsPositionLocked(3));
    }

    [Test]public void RejectedOnlineJournalDoesNotConsumeTheNextReplacementOrMove()
    {
        Assert.IsTrue(match.UpgradeMonster(0)); Assert.IsTrue(match.UpgradeMonster(2));
        int coins=pouch.Coins;
        Assert.IsFalse(pouch.TryApplyPreparationJournal(candidate=>
            candidate.TryUpgradeMonster(1,out _) && candidate.TryUpgradeMonster(2,out _)));
        Assert.AreEqual(coins,pouch.Coins);Assert.AreEqual(1,pouch.Monster.ReplacementMoves);
        Assert.AreEqual(2,pouch.Monster.ActiveHeroTrick);Assert.AreEqual(1,pouch.Monster.RequiredHeroTrick);
        Assert.IsTrue(pouch.TryApplyPreparationJournal(candidate=>candidate.TryUpgradeMonster(1,out _)));
        Assert.AreEqual(coins-3,pouch.Coins);Assert.AreEqual(2,pouch.Monster.ReplacementMoves);
        Assert.AreEqual(0,pouch.Monster.RequiredHeroTrick);Assert.AreEqual(5,pouch.Monster.TrickPrice(2));
    }
    [Test]public void UnaffordableFirstTrickReportsMoonkensAndUpdatesWithoutMutation()
    {
        pouch.AddCombatCoins(-pouch.Coins);
        Assert.AreEqual("No tienes suficientes Moonkens.",match.PurchaseAbilityUnavailableReason(pouch.Monster,2));
        Assert.AreEqual(0,pouch.Coins);pouch.AddCombatCoins(4);
        Assert.AreEqual("",match.PurchaseAbilityUnavailableReason(pouch.Monster,2));Assert.AreEqual(4,pouch.Coins);
    }
    [Test]public void PausedPurchaseReportsPauseInsteadOfAnInvitationToBuy()
    {
        typeof(MatchController).GetProperty("Paused").SetValue(match,true);int coins=pouch.Coins;
        Assert.IsFalse(match.CanPurchaseAbility(pouch.Monster,0,out _));
        Assert.AreEqual("Reanuda la partida para comprar Tricks.",match.PurchaseAbilityUnavailableReason(pouch.Monster,0));
        Assert.AreEqual(coins,pouch.Coins);
    }
}
