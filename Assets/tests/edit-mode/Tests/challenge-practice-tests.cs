using MonsterPouch.Gameplay.Challenges;
using NUnit.Framework;

public sealed class ChallengePracticeTests
{
    [Test] public void RepeatedResultsAndReturnCannotCountTwice()
    {
        var run = new ChallengePracticeRun("a");
        Assert.IsTrue(run.Record("a", "duel", true));
        Assert.IsFalse(run.Record("a", "duel", true));
        Assert.IsFalse(run.Record("a", "duel", false));
        Assert.AreEqual(1, run.Wins); Assert.AreEqual(0, run.Losses);
    }
    [Test] public void ThirdDefeatClosesRunAndNewFreeRunStartsEmpty()
    {
        var run = new ChallengePracticeRun("a");
        for (int i=0;i<3;i++) Assert.IsTrue(run.Record("a", "loss"+i, false));
        Assert.IsTrue(run.Finished);
        Assert.IsFalse(run.Record("a", "extra", true));
        var next = new ChallengePracticeRun("a");
        Assert.AreEqual(0, next.Wins); Assert.AreEqual(0, next.Losses);
    }
    [Test] public void TwelfthVictoryClosesRunWithoutAnyRewardTransition()
    {
        var run = new ChallengePracticeRun("a");
        for (int i=0;i<12;i++) Assert.IsTrue(run.Record("a", "win"+i, true));
        Assert.IsTrue(run.Finished); Assert.AreEqual(12, run.Wins);
        Assert.IsFalse(run.Record("a", "extra", false));
    }
    [Test] public void ForeignProfileAndMissingSessionNeverAdvance()
    {
        var run = new ChallengePracticeRun("a");
        Assert.IsFalse(run.Record("b", "foreign", true));
        Assert.IsFalse(run.Record("a", null, true));
        Assert.AreEqual(0, run.Wins); Assert.AreEqual(0, run.Losses);
        var other = new ChallengePracticeRun("b");
        Assert.IsTrue(other.Record("b", "foreign", false));
        Assert.AreEqual(0, run.Losses);
    }
}
