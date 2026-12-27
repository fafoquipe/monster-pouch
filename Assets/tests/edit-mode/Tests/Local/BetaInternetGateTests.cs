#if ERONYA_BOT_BETA
using System;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class BetaInternetGateTests
{
    [TestCase(false, false, false)]
    [TestCase(false, true, false)]
    [TestCase(true, false, false)]
    [TestCase(true, true, true)]
    public void RequiresInternetAndValidationOnTheSameNetwork(bool internet, bool validated, bool allowed)
    {
        Assert.AreEqual(allowed, BetaInternetPolicy.HasInternet(id => id == 12 ? internet : id == 16 && validated));
    }

    [Test]
    public void AbsentCapabilitiesAndMissingProbeFailClosed()
    {
        Assert.IsFalse(BetaInternetPolicy.HasInternet(null));
        var policy = new BetaInternetPolicy(null);
        Assert.IsFalse(policy.Refresh(0, true, true));
        Assert.IsTrue(policy.Blocking);
    }

    [Test]
    public void NativeFailureInvalidatesSuccessfulResultAndAllowsRecovery()
    {
        bool failed = false;
        var policy = new BetaInternetPolicy(() => failed ? throw new InvalidOperationException() : true);
        Assert.IsTrue(policy.Refresh(0, true, true));
        failed = true;
        Assert.IsFalse(policy.Refresh(.1, true, true));
        Assert.IsTrue(policy.Blocking);
        failed = false;
        Assert.IsTrue(policy.Refresh(.2, true, true));
        Assert.IsFalse(policy.Blocking);
    }

    [Test]
    public void IdleFramesDoNotCallAndroidAndRetryUsesAShorterInterval()
    {
        int checks = 0;
        bool connected = true;
        var policy = new BetaInternetPolicy(() => { checks++; return connected; });
        Assert.IsTrue(policy.Refresh(0, true, true));
        connected = false;
        for (int i = 1; i < 300; ++i) policy.Refresh(i * .01, true, false);
        Assert.AreEqual(1, checks);
        Assert.IsFalse(policy.Refresh(3, true, false));
        connected = true;
        Assert.IsFalse(policy.Refresh(4.49, true, false));
        Assert.IsTrue(policy.Refresh(4.5, true, false));
        Assert.AreEqual(3, checks);
    }

    [Test]
    public void MatchDefersEvenAForcedCheckAndReturnToLobbyRefreshesImmediately()
    {
        int checks = 0;
        var policy = new BetaInternetPolicy(() => ++checks == 1);
        Assert.IsTrue(policy.Refresh(0, true, true));
        Assert.IsFalse(policy.Refresh(.1, false, false));
        Assert.IsFalse(policy.Refresh(.2, false, true));
        Assert.IsFalse(policy.Blocking);
        Assert.AreEqual(1, checks);
        Assert.IsFalse(policy.Refresh(.3, true, false));
        Assert.IsTrue(policy.Blocking);
        Assert.AreEqual(2, checks);
    }
}
#endif
