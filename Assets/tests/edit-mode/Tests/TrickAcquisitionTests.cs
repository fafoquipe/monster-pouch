using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class TrickAcquisitionTests
    {
        MatchConfig config;PouchState pouch;
        [SetUp] public void Setup(){config=MatchConfig.CreateDocumented();config.RoundIncome=new[]{1000};pouch=new PouchState(config,741,"bugaloo",BoardSide.Blue,new[]{"atori"});pouch.BeginPreparation(1);}
        [TearDown] public void Cleanup()=>UnityEngine.Object.DestroyImmediate(config);
        int Offer()=>Enumerable.Range(0,pouch.Offers.Count).First(i=>pouch.Offers[i]?.UnitId=="atori");
        OwnedUnit BuyBase(){int slot=Offer();Assert.IsTrue(pouch.TryBuyAndPlace(slot,pouch.Offers[slot].Token,UnitLocation.Field,new Vector2Int(0,9),out var reason),reason);return pouch.Owned["atori"];}
        void BuyTrick(int index){int slot=Offer();Assert.IsTrue(pouch.TryBuyTrick("atori",index,slot,pouch.Offers[slot].Token,out var reason),reason);}

        [Test] public void RealCopyPurchasesRecordEveryTrickAndKeepItsOriginalRoundWhenNothingWasBought()
        {
            var own=BuyBase();for(int i=0;i<3;i++)Assert.AreEqual(0,own.TrickPurchasedRound(i));
            BuyTrick(2);Assert.AreEqual(1,own.TrickPurchasedRound(2));
            pouch.BeginPreparation(2);BuyTrick(0);BuyTrick(1);
            CollectionAssert.AreEqual(new[]{2,2,1},Enumerable.Range(0,3).Select(own.TrickPurchasedRound));
            pouch.BeginPreparation(3);
            CollectionAssert.AreEqual(new[]{2,2,1},Enumerable.Range(0,3).Select(own.TrickPurchasedRound));
            Assert.IsFalse(pouch.TryBuyTrick("atori",2,0,0,out _));Assert.AreEqual(1,own.TrickPurchasedRound(2));
        }
        [Test] public void HeroReplacementAndInspectionSnapshotRetainOnlyThePurchaseThatIsStillEquipped()
        {
            Assert.IsTrue(pouch.TryUpgradeMonster(0,out var reason),reason);Assert.AreEqual(1,pouch.Monster.TrickPurchasedRound(0));
            pouch.BeginPreparation(2);Assert.IsTrue(pouch.TryUpgradeMonster(1,out reason),reason);
            Assert.IsFalse(pouch.Monster.Tricks[0]);Assert.AreEqual(0,pouch.Monster.TrickPurchasedRound(0));Assert.AreEqual(2,pouch.Monster.TrickPurchasedRound(1));
            var copy=new MatchController.OpponentEcho(pouch.Monster,2).Inspection;
            Assert.AreEqual(2,copy.TrickPurchasedRound(1));
            Assert.IsTrue(pouch.TryUpgradeMonster(2,out reason),reason);
            Assert.IsTrue(copy.Tricks[1]);Assert.AreEqual(2,copy.TrickPurchasedRound(1));Assert.AreEqual(0,copy.TrickPurchasedRound(2));
        }
        [Test] public void JournalRollbackDoesNotLeakPurchasesAndLegacyBitsHaveNoInventedRound()
        {
            var legacy=new OwnedUnit(config.Get("atori"));legacy.Tricks[0]=true;Assert.AreEqual(0,legacy.TrickPurchasedRound(0));
            var method=typeof(PouchState).GetMethod("TryApplyPreparationJournal",BindingFlags.Instance|BindingFlags.NonPublic);
            Func<PouchState,bool> rejected=candidate=>{Assert.IsTrue(candidate.TryUpgradeMonster(2,out _));return false;};
            Assert.IsFalse((bool)method.Invoke(pouch,new object[]{rejected}));Assert.AreEqual(0,pouch.Monster.TrickPurchasedRound(2));Assert.IsFalse(pouch.Monster.Tricks[2]);
            Func<PouchState,bool> accepted=candidate=>candidate.TryUpgradeMonster(2,out _);
            Assert.IsTrue((bool)method.Invoke(pouch,new object[]{accepted}));Assert.AreEqual(1,pouch.Monster.TrickPurchasedRound(2));
        }
        [Test] public void SellingAndRebuyingNeverInheritsTheSoldUnitsReceipt()
        {
            var old=BuyBase();BuyTrick(2);Assert.IsTrue(pouch.TrySell(old,out var reason),reason);
            Assert.IsTrue(pouch.TryReroll(pouch.OfferVersion,out reason),reason);var fresh=BuyBase();Assert.AreNotSame(old,fresh);
            for(int i=0;i<3;i++)Assert.AreEqual(0,fresh.TrickPurchasedRound(i));
        }
        [Test] public void BankFusionDatesOnlyItsNewTrickWhenItIsActuallyPaidAndKeepsInheritedPurchaseDates()
        {
            var field=BuyBase();BuyTrick(2);int slot=Offer();
            Assert.IsTrue(pouch.TryBuyAndPlace(slot,pouch.Offers[slot].Token,UnitLocation.Bench,Vector2Int.zero,out var reason),reason);
            Assert.IsTrue(pouch.TrySetLocation(field,UnitLocation.Bench,Vector2Int.zero,out reason),reason);
            var bank=pouch.FindOwned("atori",true);Assert.NotNull(bank);Assert.IsTrue(bank.Tricks[0]);
            Assert.AreEqual(0,bank.TrickPurchasedRound(0));Assert.AreEqual(1,bank.TrickPurchasedRound(2));
            pouch.BeginPreparation(2);
            Assert.IsTrue(pouch.TrySetLocation(bank,UnitLocation.Field,new Vector2Int(0,9),out reason),reason);
            Assert.AreEqual(2,bank.TrickPurchasedRound(0));Assert.AreEqual(1,bank.TrickPurchasedRound(2));
        }
    }
}
