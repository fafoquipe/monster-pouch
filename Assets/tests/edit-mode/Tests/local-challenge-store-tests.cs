using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class LocalChallengeStoreTests
{
    string directory, profileId;
    LocalGuestProfileStore store;
    DateTime now;
    int sequence;
    string Primary => Path.Combine(directory,"guest-profile.json");
    string Backup => Path.Combine(directory,"guest-profile.backup.json");
    string Cycle => ScheduledChallenge.At(now).Id;
    [Serializable] sealed class Envelope { public int Version=1; public string Payload,Sha256; }
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"MonsterPouchChallengeStoreQA",Guid.NewGuid().ToString("N"));
        now=BoliviaCalendar.MidnightUtc(ScheduledChallenge.FirstDay).AddHours(1);
        store=new LocalGuestProfileStore(directory);
        var profile=store.OpenOrCreate(true); profileId=profile.ProfileId;
        // Fixture-only earned credits. No production credit API is introduced.
        profile.WalletEvents.Add(new GuestWalletEvent { Id="challenge-test-funds",SourceId="fixture-only",TimestampUtc=now.ToString("O"),
            Kind=GuestWalletEventKind.FreeCredit,Amounts=new[] {
                new PlayerMachineAmount { Currency=PermanentCurrency.Earthcoins,Amount=1000 },
                new PlayerMachineAmount { Currency=PermanentCurrency.Suncoins,Amount=1000 },
                new PlayerMachineAmount { Currency=PermanentCurrency.Saturncoins,Amount=40 } } });
        WriteProfile(profile);
    }
    [TearDown] public void Cleanup()
    {
        string root=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchChallengeStoreQA"))+Path.DirectorySeparatorChar;
        string target=Path.GetFullPath(directory);
        Assert.IsTrue(target.StartsWith(root,StringComparison.OrdinalIgnoreCase));
        if (Directory.Exists(target)) Directory.Delete(target,true);
    }
    GuestChallengeResult Read() => store.ReadChallenge(profileId,now);
    GuestChallengeResult Initial(string request="first") => store.EnsureInitialChallengeEntry(profileId,Cycle,request,now);
    GuestChallengeResult Record(bool won)
    {
        string entry=Read().Progress.Current.EntryId;
        now=now.AddSeconds(3);
        return store.RecordLocalChallengeResult(profileId,Cycle,entry,"match-"+(++sequence),now.AddSeconds(-2),now.AddSeconds(-1),won,now);
    }
    string Lose()
    {
        for (int i=0;i<3;i++) Assert.AreEqual(GuestChallengeStatus.Applied,Record(false).Status);
        return Read().Progress.Current.EntryId;
    }
    GuestPouchResetAdResult Earned(string request,string receipt=null) => new GuestPouchResetAdResult {
        RequestId=request,Outcome=GuestPouchResetAdOutcome.RewardEarned,ProviderId="real-provider-fixture",RewardReceiptId=receipt??("earned-"+request) };
    GuestChallengeResult Ad(string failed,string request,string receipt=null)
    {
        Assert.AreEqual(GuestChallengeStatus.AdPrepared,store.PrepareChallengeRestartAd(profileId,Cycle,failed,request,now).Status);
        return store.CompleteChallengeRestartAd(profileId,Cycle,Earned(request,receipt),now);
    }
    void WriteProfile(LocalGuestProfile profile) => WritePayload(JsonUtility.ToJson(profile));
    void WritePayload(string payload)
    {
        using (var hash=SHA256.Create())
            File.WriteAllText(Primary,JsonUtility.ToJson(new Envelope { Payload=payload,Sha256=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","") }));
    }
    void AssertUntouched(string before) => Assert.AreEqual(before,File.ReadAllText(Primary));

    [Test] public void ReadIsPureAndInitialAdmissionIsFreeDurableAndExplicit()
    {
        string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.Ready,Read().Status); Assert.IsNull(Read().Progress); AssertUntouched(before);
        var first=Initial(); Assert.AreEqual(GuestChallengeStatus.Applied,first.Status);
        Assert.AreEqual(0,first.Progress.Current.Wins); Assert.AreEqual(0,first.Progress.Current.Losses);
        Assert.AreEqual(1000,first.Profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(1000,first.Profile.FreeBalance(PermanentCurrency.Suncoins)); Assert.AreEqual(40,first.Profile.FreeBalance(PermanentCurrency.Saturncoins));
        before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.AlreadyApplied,Initial().Status);
        Assert.AreEqual(GuestChallengeStatus.Ineligible,Initial("different").Status);
        store=new LocalGuestProfileStore(directory); Assert.AreEqual(1,Read().Progress.Attempts.Count); Read(); AssertUntouched(before);
    }
    [Test] public void ThirdLossRequiresExactlyTenSaturnAndResetIsIdempotent()
    {
        Initial(); Record(true);
        var claim=store.ClaimChallenge(profileId,Cycle,1,now); Assert.AreEqual(GuestChallengeStatus.Applied,claim.Status);
        string failed=Lose(); string before=File.ReadAllText(Primary);
        var result=store.RestartChallengeWithSaturn(profileId,Cycle,failed,"paid",now);
        Assert.AreEqual(GuestChallengeStatus.Applied,result.Status); Assert.AreEqual(30,result.Profile.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(1100,result.Profile.FreeBalance(PermanentCurrency.Earthcoins)); Assert.AreEqual(1000,result.Profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(0,result.Progress.Current.Wins); Assert.AreEqual(0,result.Progress.Current.Losses); CollectionAssert.AreEqual(new[]{1},result.Progress.ClaimedWins);
        before=File.ReadAllText(Primary); store=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestChallengeStatus.AlreadyApplied,store.RestartChallengeWithSaturn(profileId,Cycle,failed,"paid",now).Status);
        Assert.AreEqual(GuestChallengeStatus.AlreadyApplied,store.ClaimChallenge(profileId,Cycle,1,now).Status); AssertUntouched(before);
        Assert.AreEqual(1,store.Reload().WalletEvents.Count(e=>e.Kind==GuestWalletEventKind.ChallengeRestart));
    }
    [Test] public void InsufficientFundsAndPrematureResetDoNotMutateAnything()
    {
        Initial(); string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.Ineligible,store.RestartChallengeWithSaturn(profileId,Cycle,"first","early",now).Status); AssertUntouched(before);
        string failed=Lose(); var profile=store.Reload(); profile.WalletEvents[0].Amounts.Single(a=>a.Currency==PermanentCurrency.Saturncoins).Amount=9; WriteProfile(profile);
        before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.InsufficientFunds,store.RestartChallengeWithSaturn(profileId,Cycle,failed,"poor",now).Status); AssertUntouched(before);
        Assert.AreEqual(3,Read().Progress.Current.Losses);
    }
    [Test] public void ExactlyThreeEarnedAdsPerCycleThenOnlyPaidRestart()
    {
        Initial();
        for (int i=0;i<3;i++)
        {
            string failed=Lose(); var applied=Ad(failed,"ad-"+i);
            Assert.AreEqual(GuestChallengeStatus.Applied,applied.Status); Assert.AreEqual(i+1,applied.AdRestartsUsed);
            Assert.AreEqual(40,applied.Profile.FreeBalance(PermanentCurrency.Saturncoins));
            string saved=File.ReadAllText(Primary); store=new LocalGuestProfileStore(directory);
            Assert.AreEqual(GuestChallengeStatus.AlreadyApplied,store.CompleteChallengeRestartAd(profileId,Cycle,Earned("ad-"+i),now).Status); AssertUntouched(saved);
        }
        string last=Lose(),before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.AdLimitReached,store.PrepareChallengeRestartAd(profileId,Cycle,last,"ad-4",now).Status);
        Assert.AreEqual(GuestChallengeStatus.InvalidRequest,store.CompleteChallengeRestartAd(profileId,Cycle,Earned("ad-4"),now).Status); AssertUntouched(before);
        var paid=store.RestartChallengeWithSaturn(profileId,Cycle,last,"after-limit",now);
        Assert.AreEqual(GuestChallengeStatus.Applied,paid.Status); Assert.AreEqual(3,paid.AdRestartsUsed); Assert.AreEqual(30,paid.Profile.FreeBalance(PermanentCurrency.Saturncoins));
    }
    [Test] public void StalePreparedFourthAdCannotBypassTheCap()
    {
        Initial(); string failed=Lose();
        store.PrepareChallengeRestartAd(profileId,Cycle,failed,"old-fourth",now);
        Assert.AreEqual(GuestChallengeStatus.Applied,Ad(failed,"ad-1").Status);
        for (int i=2;i<=3;i++) Assert.AreEqual(GuestChallengeStatus.Applied,Ad(Lose(),"ad-"+i).Status);
        string latest=Lose(),before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.Conflict,store.CompleteChallengeRestartAd(profileId,Cycle,Earned("old-fourth"),now).Status);
        Assert.AreEqual(GuestChallengeStatus.AdLimitReached,store.PrepareChallengeRestartAd(profileId,Cycle,latest,"new-fourth",now).Status); AssertUntouched(before);
    }
    [TestCase(GuestPouchResetAdOutcome.Unavailable,GuestChallengeStatus.AdUnavailable)]
    [TestCase(GuestPouchResetAdOutcome.Dismissed,GuestChallengeStatus.AdNotRewarded)]
    [TestCase(GuestPouchResetAdOutcome.Cancelled,GuestChallengeStatus.AdNotRewarded)]
    [TestCase(GuestPouchResetAdOutcome.Failed,GuestChallengeStatus.AdNotRewarded)]
    public void FailedOrClosedAdNeverResetsOrConsumesQuota(GuestPouchResetAdOutcome outcome,GuestChallengeStatus expected)
    {
        Initial(); string failed=Lose(); store.PrepareChallengeRestartAd(profileId,Cycle,failed,"cancelled",now);
        string before=File.ReadAllText(Primary);
        var result=store.CompleteChallengeRestartAd(profileId,Cycle,new GuestPouchResetAdResult{RequestId="cancelled",Outcome=outcome},now);
        Assert.AreEqual(expected,result.Status); Assert.AreEqual(0,result.AdRestartsUsed); Assert.AreEqual(3,result.Progress.Current.Losses); AssertUntouched(before);
    }
    [Test] public void ReusedProviderReceiptAndProvisionalPouchProviderAreRejected()
    {
        Initial(); Assert.AreEqual(GuestChallengeStatus.Applied,Ad(Lose(),"one","same-earned").Status);
        string failed=Lose(); store.PrepareChallengeRestartAd(profileId,Cycle,failed,"two",now); string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.Conflict,store.CompleteChallengeRestartAd(profileId,Cycle,Earned("two","same-earned"),now).Status);
        var provisional=Earned("two"); provisional.ProviderId=GuestPouchRoomPolicy.ProvisionalResetReceiptSource;
        Assert.AreEqual(GuestChallengeStatus.InvalidRequest,store.CompleteChallengeRestartAd(profileId,Cycle,provisional,now).Status); AssertUntouched(before);
    }
    [TestCase(true)] [TestCase(false)] public void CompetingAdAndPaymentCanAdmitOnlyOnce(bool paymentFirst)
    {
        Initial(); string failed=Lose(); store.PrepareChallengeRestartAd(profileId,Cycle,failed,"pending-ad",now);
        var other=new LocalGuestProfileStore(directory);
        var first=paymentFirst ? store.RestartChallengeWithSaturn(profileId,Cycle,failed,"payment",now) :
            store.CompleteChallengeRestartAd(profileId,Cycle,Earned("pending-ad"),now);
        Assert.AreEqual(GuestChallengeStatus.Applied,first.Status); string before=File.ReadAllText(Primary);
        var second=paymentFirst ? other.CompleteChallengeRestartAd(profileId,Cycle,Earned("pending-ad"),now) :
            other.RestartChallengeWithSaturn(profileId,Cycle,failed,"payment",now);
        Assert.AreEqual(GuestChallengeStatus.Conflict,second.Status); AssertUntouched(before);
        Assert.AreEqual(2,Read().Progress.Attempts.Count); Assert.AreEqual(paymentFirst?30:40,Read().Profile.FreeBalance(PermanentCurrency.Saturncoins));
    }
    [Test] public void PreparedRequestCannotBeConvertedToPaymentAndUnpreparedAdCannotGrant()
    {
        Initial(); string failed=Lose(); store.PrepareChallengeRestartAd(profileId,Cycle,failed,"same-id",now); string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.Conflict,store.RestartChallengeWithSaturn(profileId,Cycle,failed,"same-id",now).Status);
        Assert.AreEqual(GuestChallengeStatus.InvalidRequest,store.CompleteChallengeRestartAd(profileId,Cycle,Earned("never-prepared"),now).Status); AssertUntouched(before);
    }
    [Test] public void AllTwelveRewardsIncludeExactResourceBundlesOnceAndBlockAnyFurtherEntry()
    {
        Initial(); for (int i=0;i<12;i++) Assert.AreEqual(GuestChallengeStatus.Applied,Record(true).Status);
        for (int wins=1;wins<=12;wins++)
        {
            var claim=store.ClaimChallenge(profileId,Cycle,wins,now);
            Assert.AreEqual(GuestChallengeStatus.Applied,claim.Status); Assert.IsNotNull(claim.Reward);
            Assert.AreEqual(wins==3||wins==6||wins==9,claim.Reward.ResourceCase);
        }
        var profile=store.Reload(); Assert.AreEqual(2200,profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(2200,profile.FreeBalance(PermanentCurrency.Suncoins)); Assert.AreEqual(45,profile.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(12,profile.WalletEvents.Count(e=>e.SourceId==GuestChallengePolicy.ApprovalId));
        string before=File.ReadAllText(Primary); store=new LocalGuestProfileStore(directory);
        for(int wins=1;wins<=12;wins++) { var retry=store.ClaimChallenge(profileId,Cycle,wins,now); Assert.AreEqual(GuestChallengeStatus.AlreadyApplied,retry.Status); Assert.NotNull(retry.Reward);
            Assert.AreEqual(wins==3||wins==6||wins==9,retry.Reward.ResourceCase);
            Assert.IsNull(retry.EconomyRewardId,"The legacy fixture has no modern reward receipt.");
            Assert.AreEqual(12,retry.Profile.WalletEvents.Count(e=>e.SourceId==GuestChallengePolicy.ApprovalId)); }
        Assert.AreEqual(GuestChallengeStatus.Ineligible,store.RestartChallengeWithSaturn(profileId,Cycle,"first","extra",now).Status); AssertUntouched(before);
        Assert.IsEmpty(profile.Pouches); Assert.IsEmpty(profile.ProgressionPouches,"A legacy profile has no collection from which to draw a case.");
    }
    [Test] public void MatchDuplicateAbandonmentAndForeignIdentityCannotChangeRecordedOutcomes()
    {
        Initial(); DateTime start=now.AddSeconds(1),end=now.AddSeconds(2); now=now.AddSeconds(3);
        var accepted=store.RecordLocalChallengeResult(profileId,Cycle,"first","abandoned",start,end,false,now);
        Assert.AreEqual(GuestChallengeStatus.Applied,accepted.Status); string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.AlreadyApplied,store.RecordLocalChallengeResult(profileId,Cycle,"first","abandoned",start,end,false,now).Status);
        Assert.AreEqual(GuestChallengeStatus.Conflict,store.RecordLocalChallengeResult(profileId,Cycle,"first","abandoned",start,end,true,now).Status);
        Assert.AreEqual(GuestChallengeStatus.Conflict,store.RecordLocalChallengeResult(Guid.NewGuid().ToString("N"),Cycle,"first","foreign",start,end,true,now).Status);
        Assert.AreEqual(1,new LocalGuestProfileStore(directory).ReadChallenge(profileId,now).Progress.Current.Losses); AssertUntouched(before);
    }
    [Test] public void ChangingProfileOrCycleRejectsCallbackAndNewCycleGetsOneNewFreeAdmission()
    {
        Initial(); string oldCycle=Cycle,failed=Lose(); store.PrepareChallengeRestartAd(profileId,Cycle,failed,"late",now); string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.Conflict,store.CompleteChallengeRestartAd(Guid.NewGuid().ToString("N"),Cycle,Earned("late"),now).Status); AssertUntouched(before);
        now=ScheduledChallenge.At(now).NextStartsUtc.AddMinutes(1);
        Assert.AreEqual(GuestChallengeStatus.Closed,store.CompleteChallengeRestartAd(profileId,oldCycle,Earned("late"),now).Status); AssertUntouched(before);
        Assert.IsNull(Read().Progress); var free=Initial("new-cycle"); Assert.AreEqual(GuestChallengeStatus.Applied,free.Status);
        Assert.AreEqual(0,free.AdRestartsUsed); Assert.AreEqual(2,free.Profile.Challenges.Count); Assert.AreEqual(40,free.Profile.FreeBalance(PermanentCurrency.Saturncoins));
    }
    [Test] public void RestAllowsEarnedClaimsButNoEntriesAndClockRollbackCannotMutate()
    {
        Initial(); Record(true); string failed=Lose(); DateTime latest=now;
        string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.ClockRollback,store.RestartChallengeWithSaturn(profileId,Cycle,failed,"backwards",now.AddSeconds(-1)).Status); AssertUntouched(before);
        now=ScheduledChallenge.At(now).EndsUtc;
        Assert.AreEqual(GuestChallengeStatus.Closed,store.RestartChallengeWithSaturn(profileId,Cycle,failed,"rest",now).Status);
        Assert.AreEqual(GuestChallengeStatus.Applied,store.ClaimChallenge(profileId,Cycle,1,now).Status);
        Assert.Greater(now,latest);
    }
    [Test] public void FailedAtomicSaveLeavesDebitAndAttemptUnchangedAndSameRequestCanRetry()
    {
        Initial(); string failed=Lose(),before=File.ReadAllText(Primary);
        using (var locked=new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            var result=store.RestartChallengeWithSaturn(profileId,Cycle,failed,"retry",now);
            Assert.AreEqual(GuestChallengeStatus.PersistenceFailed,result.Status); AssertUntouched(before);
            Assert.AreEqual(40,result.Profile.FreeBalance(PermanentCurrency.Saturncoins)); Assert.AreEqual(3,result.Progress.Current.Losses);
        }
        store=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestChallengeStatus.Applied,store.RestartChallengeWithSaturn(profileId,Cycle,failed,"retry",now).Status);
        Assert.AreEqual(GuestChallengeStatus.AlreadyApplied,store.RestartChallengeWithSaturn(profileId,Cycle,failed,"retry",now).Status);
        Assert.AreEqual(30,Read().Profile.FreeBalance(PermanentCurrency.Saturncoins));
    }
    [Test] public void VersionThirteenMigratesWithoutWritesOrInventedReceipts()
    {
        var root=JObject.Parse(JsonUtility.ToJson(store.Reload())); root["Version"]=13; root.Remove("Challenges"); WritePayload(root.ToString());
        string before=File.ReadAllText(Primary); var ready=Read();
        Assert.AreEqual(GuestChallengeStatus.Ready,ready.Status); Assert.IsNull(ready.Progress); Assert.AreEqual(LocalGuestProfile.CurrentVersion,ready.Profile.Version); AssertUntouched(before);
        Assert.AreEqual(GuestChallengeStatus.Applied,Initial().Status); Assert.AreEqual(profileId,store.Reload().ProfileId);
    }
    [Test] public void TamperedWalletOrClaimLinkCannotBeSavedOrLoadedAsValid()
    {
        Initial(); Record(true); store.ClaimChallenge(profileId,Cycle,1,now); string valid=File.ReadAllText(Primary);
        var profile=store.Reload(); profile.WalletEvents.Last().Amounts[0].Amount++; Assert.Throws<InvalidDataException>(()=>profile.Validate());
        profile=store.Reload(); profile.Challenges[0].Progress.ClaimedWins.Clear(); Assert.Throws<InvalidDataException>(()=>profile.Validate());
        profile=store.Reload(); profile.WalletEvents.Add(new GuestWalletEvent{Id="local-challenge:forged",SourceId=GuestChallengePolicy.ApprovalId,
            Kind=GuestWalletEventKind.FreeCredit,TimestampUtc=now.ToString("O"),Amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=10}}});
        Assert.Throws<InvalidDataException>(()=>profile.Validate()); AssertUntouched(valid);
    }
    [Test] public void MissingNestedCollectionsCorruptionAndFutureSchemaFailClosed()
    {
        Initial(); var root=JObject.Parse(JsonUtility.ToJson(store.Reload())); ((JObject)((JArray)root["Challenges"])[0]).Remove("Admissions");
        WritePayload(root.ToString()); if (File.Exists(Backup)) File.Delete(Backup);
        Assert.Throws<InvalidDataException>(()=>Read());
        root["Version"]=LocalGuestProfile.CurrentVersion+1; WritePayload(root.ToString());
        Assert.Throws<NotSupportedException>(()=>Read());
    }
    [Test] public void RecoveredBackupBlocksClaimsAndRestartWithoutOverwritingEvidence()
    {
        Initial(); Lose(); string backup=File.ReadAllText(Backup); File.WriteAllText(Primary,"broken");
        string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestChallengeStatus.RecoveryRequired,Read().Status);
        Assert.AreEqual(GuestChallengeStatus.RecoveryRequired,store.RestartChallengeWithSaturn(profileId,Cycle,"first","bad",now).Status);
        Assert.AreEqual(GuestChallengeStatus.RecoveryRequired,store.ClaimChallenge(profileId,Cycle,1,now).Status);
        AssertUntouched(before); Assert.AreEqual(backup,File.ReadAllText(Backup));
    }
    [Test] public void OrdinaryVictoryRewardStillCreditsTwentyTwentyOnceAlongsideChallengeProgress()
    {
        Initial(); var result=Record(true);
        var request=new GuestMatchVictoryRequest{ProfileId=profileId,MatchId=Guid.NewGuid().ToString("N"),SourceModeId="challenge-practice",PlayerWins=3,OpponentWins=1};
        Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
        Assert.AreEqual(GuestVendingStatus.Committed,store.RetryMatchVictoryRewards(profileId).Status);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.RetryMatchVictoryRewards(profileId).Status);
        var current=Read(); Assert.AreEqual(1,current.Progress.Current.Wins);
        Assert.AreEqual(1020,current.Profile.FreeBalance(PermanentCurrency.Earthcoins)); Assert.AreEqual(1020,current.Profile.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(result.Profile.FreeBalance(PermanentCurrency.Saturncoins),current.Profile.FreeBalance(PermanentCurrency.Saturncoins));
    }
}
