using MonsterPouch.Gameplay.Match;
using NUnit.Framework;

public sealed class TiebreakRollGainTests
{
    [Test] public void DefaultRollIsThreeAndAHalfDecibelsLowerAndRemainsEditable()
    {
        var settings = new RoundPresentationSettings();
        Assert.AreEqual(.6683439f, settings.TiebreakRollGain, .000001f);
        settings.tiebreakRollGainDb = 0; Assert.AreEqual(1, settings.TiebreakRollGain);
        settings.tiebreakRollGainDb = -6; Assert.AreEqual(.5011872f, settings.TiebreakRollGain, .000001f);
    }

    [TestCase(float.NaN)] [TestCase(float.PositiveInfinity)] [TestCase(float.NegativeInfinity)]
    public void InvalidSerializedValuesUseTheAudibleDefault(float value)
    {
        var settings = new RoundPresentationSettings { tiebreakRollGainDb = value };
        Assert.AreEqual(.6683439f, settings.TiebreakRollGain, .000001f);
    }
}
