using System;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

// Exercise the same online catalogue throughout the starter tutorial.

public sealed partial class GuidedTutorialPlayTests
{
    sealed class Qa47CatalogueSnapshot
    {
#if !ERONYA_BOT_BETA
        readonly MatchConfig original;
        readonly string values;
        readonly string configHash, statusHash;
        readonly int statusCount;
#endif
        internal Qa47CatalogueSnapshot(MatchConfig config)
        {
#if !ERONYA_BOT_BETA
            original = config;
            Assert.IsTrue(config != null);
            values = JsonUtility.ToJson(config);
            configHash = EronyaCatalogueFingerprint.Config(config);
            var statuses = Resources.LoadAll<StatusEffectDefinition>("MonsterPouch/StatusEffects");
            statusCount = statuses.Length;
            statusHash = EronyaCatalogueFingerprint.Statuses(statuses);
            Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256, configHash, "Baseline configuration");
            Assert.AreEqual(OnlineAuthorityRelease.StatusesSha256, statusHash, "Baseline statuses");
            Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256, OnlineAuthorityRelease.VerifyCatalogue(config));
#endif
        }
        internal void Check(MatchConfig current, string stage)
        {
#if !ERONYA_BOT_BETA
            Assert.IsTrue(current != null, stage + ": live runtime config is missing/destroyed");
            Assert.AreSame(original, current, stage + ": runtime config was replaced");
            var statuses = Resources.LoadAll<StatusEffectDefinition>("MonsterPouch/StatusEffects");
            string actualConfig = EronyaCatalogueFingerprint.Config(current);
            string actualStatus = EronyaCatalogueFingerprint.Statuses(statuses);
            string difference = FirstDifference(values, JsonUtility.ToJson(current), "config");
            TestContext.WriteLine("QA47 catalogue " + stage + " config=" + actualConfig +
                " statuses=" + actualStatus + " count=" + statuses.Length +
                " firstValueDifference=" + (difference ?? "none"));
            Assert.AreEqual(configHash, actualConfig, stage + ": config fingerprint; first JSON difference=" +
                (difference ?? "none: investigate reference graph/native object lifecycle"));
            Assert.AreEqual(statusCount, statuses.Length, stage + ": status resource count");
            Assert.AreEqual(statusHash, actualStatus, stage + ": status fingerprint");
            Assert.AreEqual(OnlineAuthorityRelease.CatalogueSha256, OnlineAuthorityRelease.VerifyCatalogue(current), stage);
#endif
        }
#if !ERONYA_BOT_BETA
        static string FirstDifference(string before, string after, string path)
        {
            if (before == after) return null;
            int at = 0, length = Math.Min(before.Length,after.Length);
            while (at < length && before[at] == after[at]) at++;
            int start = Math.Max(0, at - 70);
            return path + " @" + at + " between " +
                before.Substring(start, Math.Min(120,before.Length - start)) + " and " +
                after.Substring(start, Math.Min(120,after.Length - start));
        }
#endif
    }
}
