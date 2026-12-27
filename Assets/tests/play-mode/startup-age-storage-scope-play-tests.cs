#if UNITY_EDITOR
using System;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;

// No real PlayerPrefs reads/writes, UMP, provider component, identity or account is needed.
public sealed class StartupAgeStorageScopePlayTests
{
    const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
    static PropertyInfo Reader => typeof(AdMobRewardedProvider).GetProperty("AgeGroupReadOverride", Hidden);
    static PropertyInfo Writer => typeof(AdMobRewardedProvider).GetProperty("AgeGroupWriteOverride", Hidden);

    [TestCase(0)] [TestCase(3)]
    public void NestedUnknownOrBlockedScopeRestoresTheEligibleGlobalGroup(int group)
    {
        Assert.AreEqual(1, AdMobRewardedProvider.SavedAgeGroup, "Global PlayMode fixture must own the outer scope.");
        using (new StartupAgeTestScope(group))
        {
            Assert.AreEqual(group, AdMobRewardedProvider.SavedAgeGroup);
            Assert.IsFalse(AdMobRewardedProvider.HasEligibleAgeChoice);
            Assert.AreEqual(group == 0, AdMobRewardedProvider.NeedsAgeChoice);
            Assert.AreEqual(group == 3, AdMobRewardedProvider.AdsBlockedForAge);
        }
        Assert.AreEqual(1, AdMobRewardedProvider.SavedAgeGroup);
        Assert.IsTrue(AdMobRewardedProvider.HasEligibleAgeChoice);
    }

    [Test] public void GroupWritesStayInNestedMemoryAndPreserveRestrictions()
    {
        using (new StartupAgeTestScope(0))
        {
            AdMobRewardedProvider.SetAgeGroup(true);
            Assert.AreEqual(1, AdMobRewardedProvider.SavedAgeGroup);
            AdMobRewardedProvider.SetAgeGroup(false);
            Assert.AreEqual(1, AdMobRewardedProvider.SavedAgeGroup);
            AdMobRewardedProvider.SetUnder13();
            Assert.AreEqual(3, AdMobRewardedProvider.SavedAgeGroup);
            AdMobRewardedProvider.SetAgeGroup(false);
            Assert.AreEqual(3, AdMobRewardedProvider.SavedAgeGroup);
        }
        Assert.AreEqual(1, AdMobRewardedProvider.SavedAgeGroup);
    }

    [Test] public void IncompleteInjectedStorageFailsClosedWithoutCallingEitherDelegate()
    {
        var reader = Reader; var writer = Writer;
        Assert.IsNotNull(reader); Assert.IsNotNull(writer);
        object oldRead = reader.GetValue(null), oldWrite = writer.GetValue(null);
        Assert.IsNotNull(oldRead); Assert.IsNotNull(oldWrite);
        int reads = 0, writes = 0;
        try
        {
            reader.SetValue(null, new Func<int>(() => { reads++; return 2; }));
            writer.SetValue(null, null);
            Assert.AreEqual(0, AdMobRewardedProvider.SavedAgeGroup);
            Assert.Throws<InvalidOperationException>(() => AdMobRewardedProvider.SetUnder13());
            reader.SetValue(null, null);
            writer.SetValue(null, new Action<int>(_ => writes++));
            Assert.AreEqual(0, AdMobRewardedProvider.SavedAgeGroup);
            Assert.Throws<InvalidOperationException>(() => AdMobRewardedProvider.SetAgeGroup(false));
            Assert.AreEqual(0, reads); Assert.AreEqual(0, writes);
        }
        finally
        {
            try { reader.SetValue(null, oldRead); }
            finally { writer.SetValue(null, oldWrite); }
        }
        Assert.AreEqual(1, AdMobRewardedProvider.SavedAgeGroup);
    }

    [Test] public void RepeatedDisposeRestoresTheExactPreviousDelegatesOnce()
    {
        object oldRead = Reader.GetValue(null), oldWrite = Writer.GetValue(null);
        var scope = new StartupAgeTestScope(0);
        try { Assert.AreEqual(0, AdMobRewardedProvider.SavedAgeGroup); }
        finally { scope.Dispose(); scope.Dispose(); }
        Assert.AreSame(oldRead, Reader.GetValue(null));
        Assert.AreSame(oldWrite, Writer.GetValue(null));
        Assert.AreEqual(1, AdMobRewardedProvider.SavedAgeGroup);
    }
}
#endif
