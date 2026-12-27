using MonsterPouch.Local;
using NUnit.Framework;

// Pure policy: no PlayerPrefs, account, network, date of birth or exact-age persistence.
public sealed class StartupAgePolicyTests
{
    [TestCase(-100, 0)] [TestCase(-1, 0)] [TestCase(0, 0)]
    [TestCase(1, 1)] [TestCase(2, 2)] [TestCase(3, 3)] [TestCase(4, 0)] [TestCase(int.MaxValue, 0)]
    public void UnknownOrCorruptGroupsNeverBecomeAdult(int saved, int expected)
    {
        Assert.AreEqual(expected, StartupAgePolicy.NormalizeGroup(saved));
        Assert.AreEqual(expected == 1 || expected == 2, StartupAgePolicy.IsEligibleGroup(saved));
    }

    [TestCase(-1, 0)] [TestCase(0, 3)] [TestCase(12, 3)] [TestCase(13, 1)]
    [TestCase(15, 1)] [TestCase(16, 2)] [TestCase(99, 2)] [TestCase(100, 0)]
    public void EligibilityAndAdvertisingGroupsHaveSeparateBoundaries(int selected, int expected)
    {
        Assert.AreEqual(expected, StartupAgePolicy.GroupForSelectedAge(selected));
    }

    [TestCase(3, 2, 3)] [TestCase(3, 1, 3)] [TestCase(3, 0, 3)]
    [TestCase(1, 2, 1)] [TestCase(1, 0, 1)] [TestCase(2, 1, 1)]
    [TestCase(2, 3, 3)] [TestCase(0, 1, 1)] [TestCase(0, 2, 2)] [TestCase(42, 0, 0)]
    public void ExistingRestrictionsCannotBeRelaxedByASelection(int saved, int selected, int expected)
    {
        Assert.AreEqual(expected, StartupAgePolicy.PreserveRestrictions(saved, selected));
    }
}
