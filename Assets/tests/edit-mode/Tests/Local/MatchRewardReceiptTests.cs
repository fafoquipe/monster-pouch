using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class MatchRewardReceiptTests
{
    string directory;
    LocalGuestProfileStore store;
    [SetUp] public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "QA10MatchRewardReceipts", Guid.NewGuid().ToString("N"));
        store = new LocalGuestProfileStore(directory);
    }
    [TearDown] public void Cleanup()
    {
        string allowed = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "QA10MatchRewardReceipts")) + Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed, StringComparison.OrdinalIgnoreCase));
        if (Directory.Exists(directory)) Directory.Delete(directory, true);
    }
    [TestCase(false, "bot")][TestCase(true, "bot")][TestCase(false, "challenge-practice")]
    public void OnlyCommittedReceiptShowsBothCoinsOnceAndOldCoinOnlyPolicyKeepsZeroCups(bool legacy, string mode)
    {
        var before = store.OpenOrCreate(legacy);
        var request = new GuestMatchVictoryRequest { ProfileId = before.ProfileId, MatchId = Guid.NewGuid().ToString("N"),
            SourceModeId = mode, PlayerWins = 3, OpponentWins = 1 }; // Historical policy intentionally absent.
        Assert.AreEqual(GuestVendingStatus.Ready, store.QueueMatchVictory(request).Status);
        var pending = MatchRewardSummary.FromGuest(store.Reload(), before.ProfileId, request.MatchId, true);
        Assert.AreEqual(0, pending.Earthkens); Assert.AreEqual(0, pending.Sunkens);
        Assert.That(pending.Describe(true), Does.Contain("Guardando premios").And.Not.Contain("+20"));
        Assert.AreEqual(GuestVendingStatus.Committed, store.RetryMatchVictoryRewards(before.ProfileId).Status);
        string exact = File.ReadAllText(Path.Combine(directory, "guest-profile.json"));
        for (int retry = 0; retry < 3; retry++)
        {
            store = new LocalGuestProfileStore(directory);
            var current = store.Reload();
            foreach (bool spanish in new[] { false, true })
            {
                var summary = MatchRewardSummary.FromGuest(current, before.ProfileId, request.MatchId);
                Assert.AreEqual(0, summary.TrophyDelta); Assert.AreEqual(0, summary.Cases);
                Assert.AreEqual(20, summary.Earthkens); Assert.AreEqual(20, summary.Sunkens);
                Assert.AreEqual(3, summary.Describe(spanish).Split('\n').Length);
                Assert.That(summary.Describe(spanish), Does.Contain(spanish ? "Copas: 0" : "Trophies: 0"));
            }
            Assert.AreEqual(GuestVendingStatus.AlreadyApplied, store.QueueMatchVictory(request).Status);
            Assert.AreEqual(GuestVendingStatus.AlreadyApplied, store.RetryMatchVictoryRewards(before.ProfileId).Status);
        }
        Assert.AreEqual(exact, File.ReadAllText(Path.Combine(directory, "guest-profile.json")), "Rendering/reopening/retry cannot award again.");
    }
    [Test] public void NewBotPolicyShowsItsRecordedDeltaAndDoesNotLeakIntoLossOrOtherAccount()
    {
        var before = store.OpenOrCreate(false);
        var request = new GuestMatchVictoryRequest { ProfileId = before.ProfileId, MatchId = Guid.NewGuid().ToString("N"),
            SourceModeId = "bot", TrophyPolicyId = GuestTrophyLadder.BotPolicyId, PlayerWins = 3, OpponentWins = 0 };
        store.QueueMatchVictory(request); store.RetryMatchVictoryRewards(before.ProfileId);
        var current = store.Reload();
        var summary = MatchRewardSummary.FromGuest(current, current.ProfileId, request.MatchId);
        Assert.Greater(summary.TrophyDelta, 0);
        Assert.AreEqual(current.TrophyLadder.Matches.Single(m => m.Receipt.MatchId == request.MatchId).AppliedDelta, summary.TrophyDelta);
        var loss = MatchRewardSummary.FromGuest(current, current.ProfileId, Guid.NewGuid().ToString("N"));
        Assert.AreEqual(0, loss.TrophyDelta); Assert.AreEqual(0, loss.Earthkens); Assert.AreEqual(0, loss.Sunkens);
        Assert.AreEqual(1, loss.Describe(false).Split('\n').Length);
        var foreign = MatchRewardSummary.FromGuest(current, Guid.NewGuid().ToString("N"), request.MatchId);
        Assert.AreEqual(0, foreign.TrophyDelta); Assert.AreEqual(0, foreign.Earthkens);
    }
    [Test] public void NoCoinsAreInferredFromVictoryHistoryOrAnUnrelatedCredit()
    {
        var profile = store.OpenOrCreate(true); string match = Guid.NewGuid().ToString("N");
        store.CreditFreeCurrency("qa10-unrelated", "qa10", PermanentCurrency.Earthcoins, 200);
        var summary = MatchRewardSummary.FromGuest(store.Reload(), profile.ProfileId, match);
        Assert.AreEqual(0, summary.Earthkens); Assert.AreEqual(0, summary.Sunkens);
        Assert.AreEqual(0, summary.Cases); Assert.AreEqual(0, summary.TrophyDelta);
        Assert.AreEqual("Trophies: 0", summary.Describe(false)); Assert.AreEqual("Copas: 0", summary.Describe(true));
    }
    [Test] public void OnlyAGrantedCaseIsShownOnceWithoutInventingItsUnopenedContents()
    {
        var catalogue = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try
        {
            var profile = store.OpenOrCreate(false);
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected, store.ChooseStarter(catalogue, "cael"));
            var utc = new DateTime(2030, 1, 1, 12, 0, 0, DateTimeKind.Utc);
            var request = new GuestPouchVictoryRequest { MatchId = Guid.NewGuid().ToString("N"), SourceModeId = "bot",
                Completed = true, Won = true, CompletedUtc = utc };
            var config = GuestEconomyConfig.LoadDefault().CreatePouchConfiguration("general");
            var granted = store.RecordPouchVictory(catalogue, config, request, utc);
            Assert.AreEqual(GuestPouchRoomStatus.Granted, granted.Status);
            var summary = MatchRewardSummary.FromGuest(granted.Profile, profile.ProfileId, request.MatchId);
            Assert.AreEqual(1, summary.Cases); Assert.AreEqual(0, summary.Earthkens); Assert.AreEqual(0, summary.Sunkens);
            Assert.That(summary.Describe(true), Does.Contain("Estuches: +1"));
            Assert.That(summary.Describe(false), Does.Contain("Cases: +1"));
            string exact = File.ReadAllText(Path.Combine(directory, "guest-profile.json"));
            var reopened = new LocalGuestProfileStore(directory);
            Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied, reopened.RecordPouchVictory(catalogue, config, request, utc).Status);
            Assert.AreEqual(1, MatchRewardSummary.FromGuest(reopened.Reload(), profile.ProfileId, request.MatchId).Cases);
            Assert.AreEqual(exact, File.ReadAllText(Path.Combine(directory, "guest-profile.json")));
            Assert.AreEqual(0, MatchRewardSummary.FromGuest(reopened.Reload(), profile.ProfileId, Guid.NewGuid().ToString("N")).Cases);
        }
        finally { UnityEngine.Object.DestroyImmediate(catalogue); }
    }
    [TestCase(0, "victory", 17, 0, 0)][TestCase(1, "defeat", -5, 0, 0)]
    [TestCase(0, "victory", 0, 20, 20)][TestCase(1, "no_contest", 0, 0, 0)]
    public void ServerDisplayUsesExactPrivateAmountsForEitherSeat(int seat, string outcome, long cups, long earth, long sun)
    {
        var result = new OnlineServerResult { users = new[] { "ugs:Blue", "ugs:Red" }, awards = new[] {
            new OnlineServerAward { userId = seat == 0 ? "ugs:Blue" : "ugs:Red", outcome = outcome,
                delta = cups, earthkensDelta = earth, sunkensDelta = sun } } };
        Assert.IsTrue(LocalGameUI.TryDescribeAuthoritativeResult(result, seat, out _, out var detail));
        Assert.That(detail, Does.Contain(MatchRewardSummary.Signed(cups)));
        Assert.AreEqual(1 + (earth > 0 ? 1 : 0) + (sun > 0 ? 1 : 0), detail.Split('\n').Length);
        Assert.IsFalse(LocalGameUI.TryDescribeAuthoritativeResult(result, 1 - seat, out _, out _));
        Assert.AreEqual(earth, result.awards[0].earthkensDelta, "Presentation cannot mutate the receipt.");
    }
}
