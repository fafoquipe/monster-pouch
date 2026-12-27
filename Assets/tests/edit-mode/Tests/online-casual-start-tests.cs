using System;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class OnlineCasualStartTests
{
    const string Id="11111111111111111111111111111111";
    [TestCase(true)] [TestCase(false)]
    public void HostWaitsForBothPreparationsInEitherOrder(bool guestFirst)
    {
        var barrier=new OnlineCasualBarrier(true,Id,2);
        if(guestFirst)barrier.PeerPrepared();else barrier.Prepared();
        Assert.IsFalse(barrier.CanStart);
        if(guestFirst)barrier.Prepared();else barrier.PeerPrepared();
        Assert.IsTrue(barrier.CanStart);barrier.Start();Assert.IsFalse(barrier.Complete);
        barrier.Acknowledge();Assert.IsTrue(barrier.Complete);
        Assert.Throws<InvalidOperationException>(()=>barrier.Start());
    }
    [Test] public void GuestNeverCommitsAFailedOrUnpreparedLoad()
    {
        var barrier=new OnlineCasualBarrier(false,Id,2);
        Assert.Throws<InvalidOperationException>(()=>barrier.Start());
        Assert.Throws<InvalidOperationException>(()=>barrier.Acknowledge());
        barrier.Prepared();barrier.Start();barrier.Acknowledge();Assert.IsTrue(barrier.Complete);
    }
    [Test] public void CancelOrExpiredGenerationCannotStartAnotherActivation()
    {
        var barrier=new OnlineCasualBarrier(true,Id,2);
        Assert.IsFalse(barrier.Current(3,Id));Assert.IsFalse(barrier.Current(2,new string('2',32)));
        barrier.Prepared();barrier.PeerPrepared();barrier.Cancel();
        Assert.IsFalse(barrier.Current(2,Id));Assert.IsFalse(barrier.CanStart);
        Assert.Throws<InvalidOperationException>(()=>barrier.Start());
    }
    [TestCase(15,0,60000,true)] [TestCase(16,0,1,false)]
    [TestCase(1,131071,1,true)] [TestCase(1,131071,2,false)] [TestCase(0,0,0,false)]
    public void EarlyRoundQueueIsBounded(int count,int total,int bytes,bool expected)
    {Assert.AreEqual(expected,OnlineRoom.CanQueueCasualPacket(count,total,bytes));}
}
