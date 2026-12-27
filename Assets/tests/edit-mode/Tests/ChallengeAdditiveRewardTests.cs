using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

public sealed class ChallengeAdditiveRewardTests
{
    string directory;
    MatchConfig catalogue;
    LocalGuestProfileStore store;
    DateTime now;
    string profileId, cycle;
    [SetUp] public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "QA10ChallengeAdditive", Guid.NewGuid().ToString("N"));
        catalogue = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        store = new LocalGuestProfileStore(directory);
        now = BoliviaCalendar.MidnightUtc(ScheduledChallenge.FirstDay).AddHours(1);
        cycle = ScheduledChallenge.At(now).Id;
    }
    [TearDown] public void Cleanup()
    {
        UnityEngine.Object.DestroyImmediate(catalogue);
        string allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "QA10ChallengeAdditive")) + Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed, StringComparison.OrdinalIgnoreCase));
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }
    void Win(int count, bool legacy = false)
    {
        profileId = store.OpenOrCreate(legacy).ProfileId;
        if (!legacy) Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected, store.ChooseStarter(catalogue, "cael"));
        Assert.AreEqual(GuestChallengeStatus.Applied, store.EnsureInitialChallengeEntry(profileId, cycle, "qa10-entry", now).Status);
        for (int n = 0; n < count; n++)
        {
            now = now.AddSeconds(4);
            Assert.AreEqual(GuestChallengeStatus.Applied, store.RecordLocalChallengeResult(profileId, cycle, "qa10-entry",
                "qa10-match-" + n, now.AddSeconds(-2), now.AddSeconds(-1), true, now).Status);
        }
    }
    [TestCase(3, 100)][TestCase(6, 150)][TestCase(9, 200)]
    public void ClaimCommitsBothGuaranteedCurrenciesAndSeparateUnopenedCaseWithOriginalOdds(int wins, int amount)
    {
        Win(wins); var before = store.Reload();
        var result = store.ClaimChallenge(catalogue, profileId, cycle, wins, now);
        Assert.AreEqual(GuestChallengeStatus.Applied, result.Status);
        var profile = result.Profile;
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins) + amount, profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins) + amount, profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Saturncoins), profile.FreeBalance(PermanentCurrency.Saturncoins));
        var receipt = profile.EconomyRewardReceipts.Single(r => r.SourceId == result.EconomyRewardId);
        Assert.AreEqual(2, receipt.Amounts.Length);
        Assert.AreEqual(amount, receipt.Amounts.Single(a => a.Currency == PermanentCurrency.Earthcoins).Amount);
        Assert.AreEqual(amount, receipt.Amounts.Single(a => a.Currency == PermanentCurrency.Suncoins).Amount);
        Assert.AreEqual(1, receipt.PouchIds.Length);
        var pouch = profile.EconomyPouches.Single(p => p.Instance.Id == receipt.PouchIds[0]);
        Assert.IsFalse(profile.EconomyOpenings.Any(o => o.PouchId == pouch.Instance.Id));
        Assert.AreEqual(JsonUtility.ToJson(GuestEconomyConfig.LoadDefault().Table("general")), JsonUtility.ToJson(pouch.Table));
        string exact = File.ReadAllText(Path.Combine(directory, "guest-profile.json"));
        for (int retry = 0; retry < 3; retry++)
        {
            store = new LocalGuestProfileStore(directory);
            Assert.AreEqual(GuestChallengeStatus.AlreadyApplied, store.ClaimChallenge(null, profileId, cycle, wins, now).Status);
            Assert.AreEqual(exact, File.ReadAllText(Path.Combine(directory, "guest-profile.json")));
        }
        // Opening yields ONE normal random prize, additional to BOTH guaranteed amounts.
        profile = store.Reload();
        var eligible = pouch.Instance.CharacterOrder.Where(id => !profile.OwnsCharacter(id)).ToArray();
        var expected = GuestEconomyRewards.Resolve(pouch, eligible);
        var opening = store.OpenEconomyPouch(catalogue, pouch.Instance.Id, "qa10-opening", now.AddSeconds(1));
        Assert.AreEqual(GuestPouchRoomStatus.Opened, opening.Status);
        Assert.AreEqual(expected.CharacterId, opening.OpenReceipt.CharacterId);
        CollectionAssert.AreEqual(expected.Amounts.Select(a => a.Currency + ":" + a.Amount),
            opening.OpenReceipt.Amounts.Select(a => a.Currency + ":" + a.Amount));
        foreach (var currency in new[] { PermanentCurrency.Earthcoins, PermanentCurrency.Suncoins })
            Assert.AreEqual(before.FreeBalance(currency) + amount + expected.Amounts.Where(a => a.Currency == currency).Sum(a => a.Amount),
                opening.Profile.FreeBalance(currency));
        exact = File.ReadAllText(Path.Combine(directory, "guest-profile.json"));
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied, new LocalGuestProfileStore(directory)
            .OpenEconomyPouch(null, pouch.Instance.Id, "qa10-other-opening", now.AddSeconds(2)).Status);
        Assert.AreEqual(exact, File.ReadAllText(Path.Combine(directory, "guest-profile.json")));
    }
    [Test] public void FailedClaimSavesNeitherCoinNorCaseAndSameRequestCanRetry()
    {
        Win(3); var before = store.Reload();
        string path = Path.Combine(directory, "guest-profile.json"), exact = File.ReadAllText(path);
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.AreEqual(GuestChallengeStatus.PersistenceFailed, store.ClaimChallenge(catalogue, profileId, cycle, 3, now).Status);
            Assert.AreEqual(exact, File.ReadAllText(path));
        }
        var result = new LocalGuestProfileStore(directory).ClaimChallenge(catalogue, profileId, cycle, 3, now);
        Assert.AreEqual(GuestChallengeStatus.Applied, result.Status);
        Assert.AreEqual(1, result.Profile.EconomyPouches.Count);
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins) + 100, result.Profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins) + 100, result.Profile.FreeBalance(PermanentCurrency.Suncoins));
    }
    [TestCase(3, 100)][TestCase(6, 150)][TestCase(9, 200)]
    public void LegacyReceiptKeepsBothAmountsAndIsNotConvertedIntoAnotherReward(int wins, int amount)
    {
        Win(wins, true); var before = store.Reload();
        var result = store.ClaimChallenge(null, profileId, cycle, wins, now);
        Assert.AreEqual(GuestChallengeStatus.Applied, result.Status);
        Assert.IsNull(result.EconomyRewardId); Assert.IsTrue(result.Reward.ResourceCase);
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins) + amount, result.Profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins) + amount, result.Profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.IsEmpty(result.Profile.EconomyPouches);
        string exact = File.ReadAllText(Path.Combine(directory, "guest-profile.json"));
        Assert.AreEqual(GuestChallengeStatus.AlreadyApplied, new LocalGuestProfileStore(directory).ClaimChallenge(null, profileId, cycle, wins, now).Status);
        Assert.AreEqual(exact, File.ReadAllText(Path.Combine(directory, "guest-profile.json")));
    }
}
