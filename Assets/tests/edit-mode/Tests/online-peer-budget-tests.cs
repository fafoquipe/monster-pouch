using System;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class OnlinePeerBudgetTests
{
    [Test] public void PacketBurstAndRefillAreBoundedIncludingTinyPings()
    {
        var budget=new OnlinePeerBudget();
        for(int i=0;i<OnlinePeerBudget.BurstPackets;i++)Assert.IsTrue(budget.TryConsume(4,0));
        Assert.IsFalse(budget.TryConsume(4,0));
        for(int i=0;i<8;i++)Assert.IsTrue(budget.TryConsume(4,1));
        Assert.IsFalse(budget.TryConsume(4,1));
    }
    [Test] public void LargeMessagesExhaustBytesBeforePacketBudgetAndRefillHasACap()
    {
        var budget=new OnlinePeerBudget();
        Assert.IsTrue(budget.TryConsume(60004,0));Assert.IsTrue(budget.TryConsume(60004,0));
        Assert.IsFalse(budget.TryConsume(60004,0));Assert.IsTrue(budget.TryConsume(60004,2));
        Assert.IsTrue(budget.TryConsume(60004,100));Assert.IsTrue(budget.TryConsume(60004,100));
        Assert.IsFalse(budget.TryConsume(60004,100));
    }
    [Test] public void InvalidFrameAndClockDoNotConsumeValidPeerAllowance()
    {
        var budget=new OnlinePeerBudget();
        foreach(int size in new[]{-1,0,3,60005,int.MaxValue})Assert.IsFalse(budget.TryConsume(size,0));
        Assert.IsFalse(budget.TryConsume(4,double.NaN));Assert.IsFalse(budget.TryConsume(4,double.PositiveInfinity));
        Assert.IsTrue(budget.TryConsume(60004,10));Assert.IsFalse(budget.TryConsume(4,9));
        Assert.IsTrue(budget.TryConsume(60004,10));
    }
    [Test] public void BudgetsAreIndependentAndNormalHandshakeAndRevealFit()
    {
        var first=new OnlinePeerBudget();var second=new OnlinePeerBudget();
        for(int i=0;i<20;i++)Assert.IsTrue(first.TryConsume(512,0));
        Assert.IsTrue(first.TryConsume(60004,0));
        for(int i=0;i<8;i++)Assert.IsTrue(first.TryConsume(1024,1));
        Assert.IsTrue(first.TryConsume(60004,4));Assert.IsTrue(second.TryConsume(60004,0));
    }
}
