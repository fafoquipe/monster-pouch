using System;
using System.Linq;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class ScheduledChallengeTests
{
    readonly DateTime start = BoliviaCalendar.MidnightUtc(ScheduledChallenge.FirstDay);
    ChallengeWindow Window => ScheduledChallenge.At(start);
    ChallengeProgress Entry(string id = "entry", ChallengeCurrency currency = ChallengeCurrency.Earthkens) =>
        ChallengeEngine.Enter(null, "profile", Window, start, id, currency, 1000).Progress;
    ChallengeProgress Match(ChallengeProgress state, int number, bool won)
    {
        var time = start.AddMinutes(number * 2);
        var result = ChallengeEngine.RecordVerifiedResult(state, "profile", Window, time.AddMinutes(1),
            state.Current.EntryId, "match-" + number, time, time.AddMinutes(1), won);
        Assert.AreEqual(ChallengeActionStatus.Applied, result.Status);
        return result.Progress;
    }
    [Test] public void BoliviaBoundaryIgnoresDeviceZoneAndIncludesEntireSecondDay()
    {
        Assert.AreEqual("2026-11-25", BoliviaCalendar.Day(start.AddTicks(-1)));
        Assert.AreEqual("2026-11-26", BoliviaCalendar.Day(start));
        Assert.AreEqual(4, start.Hour);
        Assert.AreEqual(ChallengePhase.Upcoming, ScheduledChallenge.At(start.AddTicks(-1)).Phase);
        Assert.AreEqual(ChallengePhase.Active, ScheduledChallenge.At(start.AddDays(2).AddTicks(-1)).Phase);
        Assert.AreEqual(ChallengePhase.Rest, ScheduledChallenge.At(start.AddDays(2)).Phase);
        Assert.AreEqual(ChallengePhase.Rest, ScheduledChallenge.At(start.AddDays(3).AddTicks(-1)).Phase);
        Assert.AreEqual(ChallengePhase.Active, ScheduledChallenge.At(start.AddDays(3)).Phase);
        Assert.AreNotEqual(Window.Id, ScheduledChallenge.At(start.AddDays(3)).Id);
        Assert.AreEqual(start.AddDays(1), BoliviaCalendar.NextMidnightUtc(start));
        Assert.Throws<ArgumentException>(() => BoliviaCalendar.Day(DateTime.SpecifyKind(start, DateTimeKind.Unspecified)));
    }
    [Test] public void CalendarContinuesAcrossYearAndLeapDayWithoutLocalTime()
    {
        Assert.AreEqual("2027-01-01", BoliviaCalendar.Day(BoliviaCalendar.MidnightUtc("2027-01-01")));
        var leap = BoliviaCalendar.MidnightUtc("2028-02-28");
        Assert.AreEqual(ChallengePhase.Rest, ScheduledChallenge.At(leap.AddDays(2), "2028-02-28").Phase);
        Assert.AreEqual("2028-03-02", BoliviaCalendar.Day(ScheduledChallenge.At(leap.AddDays(3), "2028-02-28").StartsUtc));
    }
    [Test] public void AlternativePaymentsHaveEqualCatalogueValueAndNeverChargeTwice()
    {
        foreach (ChallengeCurrency payment in Enum.GetValues(typeof(ChallengeCurrency)))
        {
            int cost = ScheduledChallenge.EntryCost(payment);
            Assert.AreEqual(ChallengeActionStatus.InsufficientFunds,
                ChallengeEngine.Enter(null, "profile", Window, start, "entry", payment, cost - 1).Status);
            var result = ChallengeEngine.Enter(null, "profile", Window, start, "entry", payment, cost);
            Assert.AreEqual(ChallengeActionStatus.Applied, result.Status);
            Assert.AreEqual(-cost, result.EarthDelta + result.SunDelta + result.SaturnDelta);
            var retry = ChallengeEngine.Enter(result.Progress, "profile", Window, start.AddSeconds(1), "entry", payment, 0);
            Assert.AreEqual(ChallengeActionStatus.AlreadyApplied, retry.Status);
            Assert.AreEqual(0, retry.EarthDelta + retry.SunDelta + retry.SaturnDelta);
            Assert.AreEqual(1, retry.Progress.Attempts.Count);
        }
    }
    [Test] public void ThirdLossClosesAttemptAndPaidReentryPreservesClaimedMilestones()
    {
        var state = Match(Entry(), 1, true);
        var claim = ChallengeEngine.Claim(state, "profile", Window, start.AddMinutes(4), 1);
        Assert.AreEqual(100, claim.EarthDelta);
        state = claim.Progress;
        for (int i = 2; i <= 4; i++) state = Match(state, i, false);
        Assert.IsTrue(state.Current.Finished);
        var replay = ChallengeEngine.RecordVerifiedResult(state, "profile", Window, start.AddMinutes(11),
            "entry", "blocked", start.AddMinutes(10), start.AddMinutes(11), true);
        Assert.AreEqual(ChallengeActionStatus.Ineligible, replay.Status);
        var reentry = ChallengeEngine.Enter(state, "profile", Window, start.AddMinutes(12), "entry-2", ChallengeCurrency.Saturnkens, 6);
        Assert.AreEqual(-6, reentry.SaturnDelta);
        Assert.AreEqual(0, reentry.Progress.Current.Wins);
        Assert.AreEqual(0, reentry.Progress.Current.Losses);
        Assert.AreEqual(1, reentry.Progress.BestWins);
        var duplicate = ChallengeEngine.Claim(reentry.Progress, "profile", Window, start.AddMinutes(13), 1);
        Assert.AreEqual(ChallengeActionStatus.AlreadyApplied, duplicate.Status);
        Assert.AreEqual(0, duplicate.EarthDelta);
        Assert.AreEqual(1, state.Attempts.Count, "The supplied snapshot must not mutate before persistence succeeds.");
    }
    [Test] public void TwelveWinsHaveExactlyOneFinalGrantAndNoMorePaidEntries()
    {
        var state = Entry();
        for (int i = 1; i <= 12; i++) state = Match(state, i, true);
        int earth = 0, sun = 0, saturn = 0;
        for (int wins = 1; wins <= 12; wins++)
        {
            var claim = ChallengeEngine.Claim(state, "profile", Window, start.AddHours(2), wins);
            Assert.AreEqual(ChallengeActionStatus.Applied, claim.Status);
            state = claim.Progress; earth += claim.EarthDelta; sun += claim.SunDelta; saturn += claim.SaturnDelta;
        }
        Assert.AreEqual(1200, earth); Assert.AreEqual(1200, sun); Assert.AreEqual(5, saturn);
        Assert.AreEqual(3, Enumerable.Range(1, 12).Count(i => ScheduledChallenge.Reward(i).ResourceCase));
        Assert.AreEqual(ChallengeActionStatus.AlreadyApplied, ChallengeEngine.Claim(state, "profile", Window, start.AddHours(3), 12).Status);
        Assert.AreEqual(ChallengeActionStatus.Ineligible, ChallengeEngine.Enter(state, "profile", Window, start.AddHours(3), "second", ChallengeCurrency.Earthkens, 5000).Status);
    }
    [Test] public void RestDayAllowsClaimsButRejectsEntryAndNewResults()
    {
        var state = Match(Entry(), 1, true); var rest = start.AddDays(2);
        Assert.AreEqual(ChallengeActionStatus.Closed, ChallengeEngine.Enter(null, "other", Window, rest, "entry", ChallengeCurrency.Earthkens, 1000).Status);
        Assert.AreEqual(ChallengeActionStatus.Closed, ChallengeEngine.RecordVerifiedResult(state, "profile", Window, rest,
            "entry", "late", rest.AddMinutes(-1), rest, true).Status);
        Assert.AreEqual(ChallengeActionStatus.Applied, ChallengeEngine.Claim(state, "profile", Window, rest, 1).Status);
        Assert.AreEqual(ChallengeActionStatus.Closed, ChallengeEngine.Claim(state, "profile", Window, start.AddDays(3), 1).Status);
    }
    [Test] public void DuplicateOrForeignResultsCannotAdvanceProgress()
    {
        var state = Match(Entry(), 1, true);
        var accepted = ChallengeEngine.RecordVerifiedResult(state, "profile", Window, start.AddMinutes(4), "entry", "match-1", start.AddMinutes(2), start.AddMinutes(3), true);
        Assert.AreEqual(ChallengeActionStatus.AlreadyApplied, accepted.Status);
        Assert.AreEqual(ChallengeActionStatus.Conflict, ChallengeEngine.RecordVerifiedResult(state, "profile", Window,
            start.AddMinutes(4), "entry", "match-1", start.AddMinutes(2), start.AddMinutes(3), false).Status);
        Assert.AreEqual(ChallengeActionStatus.Conflict, ChallengeEngine.Claim(state, "other", Window, start.AddMinutes(4), 1).Status);
        Assert.AreEqual(ChallengeActionStatus.Conflict, ChallengeEngine.Claim(state, "profile", Window, start, 1).Status);
        Assert.AreEqual(ChallengeActionStatus.Ineligible, ChallengeEngine.Claim(state, "profile", Window, start.AddMinutes(4), 2).Status);
        Assert.AreEqual(1, state.Current.Wins);
    }
    [Test] public void ClientCannotChooseAnEarlierOrShiftedGlobalCycle()
    {
        var shifted = ScheduledChallenge.At(start.AddDays(1), "2026-11-27");
        Assert.AreEqual(ChallengeActionStatus.Conflict, ChallengeEngine.Enter(null, "profile", shifted,
            start.AddDays(1), "entry", ChallengeCurrency.Earthkens, 1000).Status);
        Assert.Throws<ArgumentException>(() => ChallengeEngine.Validate(Entry(), null));
    }
    [Test] public void PresentationRejectsForeignAndMalformedSnapshots()
    {
        var snapshot = new ChallengeLobbySnapshot { ProfileId = "profile", ServerUtc = start,
            Window = Window, Progress = Entry(), Earthkens = 1000 };
        snapshot.Progress.ProfileId = "other";
        Assert.Throws<ArgumentException>(() => snapshot.CopyFor("profile"));
        snapshot.Progress.ProfileId = "profile"; snapshot.Progress.ChallengeId = "other-cycle";
        Assert.Throws<ArgumentException>(() => snapshot.CopyFor("profile"));
        snapshot.Progress.ChallengeId = Window.Id; snapshot.Progress.Attempts = null;
        Assert.Throws<ArgumentException>(() => snapshot.CopyFor("profile"));
        snapshot.Progress = null; snapshot.Earthkens = -1;
        Assert.Throws<ArgumentException>(() => snapshot.CopyFor("profile"));
    }
    [Test] public void PresentationOwnsADeepCopyAndCanLoadTheNextCycle()
    {
        var snapshot = new ChallengeLobbySnapshot { ProfileId = "profile", ServerUtc = start.AddMinutes(4),
            Window = Window, Progress = Match(Entry(), 1, true), Earthkens = 1000 };
        var copy = snapshot.CopyFor("profile");
        snapshot.Window.Id = "mutated"; snapshot.Progress.Current.Matches.Clear(); snapshot.Earthkens = 0;
        Assert.AreEqual(Window.Id, copy.Window.Id); Assert.AreEqual(1, copy.Progress.Current.Wins); Assert.AreEqual(1000, copy.Earthkens);
        var next = new ChallengeLobbySnapshot { ProfileId = "profile", ServerUtc = start.AddDays(3),
            Window = ScheduledChallenge.At(start.AddDays(3)), Progress = null };
        Assert.AreNotEqual(copy.Window.Id, next.CopyFor("profile").Window.Id);
    }
}
