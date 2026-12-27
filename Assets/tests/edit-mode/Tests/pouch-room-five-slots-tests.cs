using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class PouchRoomFiveSlotsTests
{
    string directory;LocalGuestProfileStore store;MatchConfig catalogue;DateTime now;int sequence;
    string Primary=>Path.Combine(directory,"guest-profile.json");
    int previousLimit,previousFree;bool previousProvisional;
    GuestPouchRoomConfiguration Table=>new GuestPouchRoomConfiguration{Version=2,BasicCharacterChanceBasisPoints=200,
        ApprovalId="five-slots-tests",ResourceTableId="unchanged-resource-table",
        Resources=new[]{new GuestPouchResourceReward{Currency=PermanentCurrency.Earthcoins,Amount=20,Chances=10000}}};
    [Serializable] sealed class Envelope{public int Version=1;public string Payload,Sha256;}
    [SetUp] public void Setup()
    {
        previousProvisional=GuestPouchRoomPolicy.ProvisionalResetWithoutAd;GuestPouchRoomPolicy.ProvisionalResetWithoutAd=true;
        previousFree=GuestPouchRoomPolicy.FreePouchesPerUtcDay;GuestPouchRoomPolicy.FreePouchesPerUtcDay=5;
        previousLimit=GuestPouchRoomPolicy.ResetsPerUtcDay;GuestPouchRoomPolicy.ResetsPerUtcDay=10;sequence=0;
        now=new DateTime(2026,11,24,12,0,0,DateTimeKind.Utc);
        directory=Path.Combine(Path.GetTempPath(),"PouchRoomFiveSlotsTests",Guid.NewGuid().ToString("N"));
#if ERONYA_OFFLINE_HARNESS
        catalogue=new MatchConfig{Units=GuestProgressionCatalogue.Worlds.SelectMany(w=>w.CharacterIds).Select(id=>new UnitDefinition{
            Id=id,IsMonster=new[]{"anuik","bugaloo","cael","kazuru","tauris","drayven","korran","serya","alveyr","popow","sepora"}.Contains(id),
            Tricks=Enumerable.Range(1,3).Select(i=>new TrickDefinition{Id=id+"-"+i}).ToArray()}).ToArray()};
#else
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
#endif
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(catalogue,"cael"));
    }
    [TearDown] public void Cleanup()
    {
        GuestPouchRoomPolicy.ResetsPerUtcDay=previousLimit;
        GuestPouchRoomPolicy.FreePouchesPerUtcDay=previousFree;
        GuestPouchRoomPolicy.ProvisionalResetWithoutAd=previousProvisional;
#if !ERONYA_OFFLINE_HARNESS
        UnityEngine.Object.DestroyImmediate(catalogue);
#endif
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"PouchRoomFiveSlotsTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    GuestPouchVictoryRequest Request(string id)=>new GuestPouchVictoryRequest{MatchId=id,SourceModeId="bot",Completed=true,Won=true,CompletedUtc=now};
    GuestPouchRoomResult Win(int firstRoll=0)
    {
        int call=0;
        return store.RecordPouchVictoryCore(catalogue,Table,Request("match-"+(++sequence)),now,max=>
            call++==0?firstRoll:max==10000?9999:0);
    }
    string Earn()=>Win().VictoryReceipt.PouchId;
    GuestPouchRoomResult Open(string id)=>store.OpenPouch(catalogue,Table,id,"open-"+id,now);
    GuestPouchRoomResult Read()=>store.ReadPouchRoom(catalogue,Table,now);
    GuestPouchRoomResult Prepare(string id)=>store.PreparePouchRoomReset(catalogue,Table,id,now);
    GuestPouchRoomResult Complete(string id,string reward=null,GuestPouchResetAdOutcome outcome=GuestPouchResetAdOutcome.RewardEarned)=>
        store.CompletePouchRoomReset(catalogue,Table,new GuestPouchResetAdResult{
            RequestId=id,ProviderId="test-local-contract",RewardReceiptId=reward??"reward-"+id,Outcome=outcome},now);
    void Reset(string id){Assert.AreEqual(GuestPouchRoomStatus.ResetPrepared,Prepare(id).Status);Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,Complete(id).Status);}

    [Test] public void CapacityRemainsFiveAfterOpeningAndFullVictoryIsNeverRetriedIntoReward()
    {
        for(int i=0;i<5;i++)Assert.AreEqual(GuestPouchRoomStatus.Granted,Win().Status);
        var denied=Win();Assert.AreEqual(GuestPouchRoomStatus.DailyLimitReached,denied.Status);
        Assert.AreEqual(5,denied.Profile.Pouches.Count);Assert.AreEqual(5,denied.Snapshot.Slots.Length);
        Assert.AreEqual(5,denied.Snapshot.FreePouchesClaimed);Assert.AreEqual(55,denied.Snapshot.DailyTheoreticalMaximum);
        string first=denied.Snapshot.Slots[0].PouchId;Open(first);
        Assert.AreEqual(GuestPouchRoomStatus.DailyLimitReached,Win().Status);Reset("free-one");
        var blockedRequest=Request(denied.VictoryReceipt.MatchId);
        var retry=store.RecordPouchVictoryCore(catalogue,Table,blockedRequest,now,_=>throw new Exception("Full retry cannot draw."));
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,retry.Status);Assert.IsTrue(string.IsNullOrEmpty(retry.VictoryReceipt.PouchId));
        var earned=Win();Assert.AreEqual(GuestPouchRoomStatus.Granted,earned.Status);
        Assert.AreEqual(6,earned.Profile.Pouches.Count);Assert.AreEqual(5,earned.Profile.Pouches.Last().SlotIndex);
        Assert.AreEqual(5,earned.Snapshot.EarnedCount);
    }
    [Test] public void FiveClosedPrizesBlockCapacityEvenWithFreshQuotaAndDeniedVictoryCannotBeReplayed()
    {
        for(int i=0;i<5;i++)Assert.AreEqual(GuestPouchRoomStatus.Granted,Win().Status);
        now=now.Date.AddDays(1);
        var denied=Win();Assert.AreEqual(GuestPouchRoomStatus.CapacityReached,denied.Status);
        Assert.AreEqual(0,denied.Snapshot.FreePouchesClaimed);
        Assert.AreEqual(GuestPouchRoomStatus.Opened,Open(denied.Snapshot.Slots[0].PouchId).Status);
        Assert.AreEqual(GuestPouchRoomStatus.CapacityReached,Win().Status);
        Reset("one-today");
        var retry=store.RecordPouchVictoryCore(catalogue,Table,Request(denied.VictoryReceipt.MatchId),now,
            _=>throw new Exception("Capacity retry cannot draw."));
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,retry.Status);
        Assert.AreEqual(GuestPouchRoomStatus.CapacityReached,retry.VictoryReceipt.Status);
        Assert.IsTrue(string.IsNullOrEmpty(retry.VictoryReceipt.PouchId));
        Assert.AreEqual(0,retry.Snapshot.FreePouchesClaimed);
        var earned=Win();Assert.AreEqual(GuestPouchRoomStatus.Granted,earned.Status);
        Assert.AreEqual(0,earned.Profile.Pouches.Last().SlotIndex);Assert.AreEqual(5,earned.Snapshot.EarnedCount);
    }
    [Test] public void NewUtcDayClearsOnlyOpenedSlotsAndOldClosedPrizeCanStillOpen()
    {
        string closed=Earn(),opened=Earn();Open(opened);now=now.Date.AddDays(1);
        var next=Read();Assert.AreEqual(1,next.Snapshot.EarnedCount);
        Assert.AreEqual(0,next.Snapshot.FreePouchesClaimed);Assert.AreEqual(0,next.Snapshot.ResetsUsed);
        Assert.AreEqual(closed,next.Snapshot.Slots.Single(s=>s.CanOpen).PouchId);
        Assert.AreEqual(opened,next.Profile.PouchOpenings.Single().PouchId);
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,Open(opened).Status);
        Assert.AreEqual(GuestPouchRoomStatus.Opened,Open(closed).Status);
        Assert.AreEqual(1,Read().Snapshot.Slots.Count(s=>s.Opened));
        Assert.AreEqual(2,store.Reload().PouchOpenings.Count);
        Assert.AreEqual(40,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
    }
    [Test] public void ResetKeepsClosedPrizesDoesNotGrantPrizesOrCurrencyAndSurvivesReload()
    {
        string closed=Earn(),opened=Earn();Open(opened);var before=store.Reload();
        long balance=before.FreeBalance(PermanentCurrency.Earthcoins);Reset("reset");
        store=new LocalGuestProfileStore(directory);var after=Read();
        CollectionAssert.AreEqual(new[]{closed},after.Snapshot.Slots.Where(s=>s.PouchId!=null).Select(s=>s.PouchId));
        Assert.AreEqual(2,after.Profile.Pouches.Count);Assert.AreEqual(1,after.Profile.PouchOpenings.Count);
        Assert.AreEqual(balance,after.Profile.FreeBalance(PermanentCurrency.Earthcoins));Assert.AreEqual(1,after.Snapshot.ResetsUsed);
    }
    [Test] public void ExactlyTenAdResetsPerUtcDayAndNextDayRestoresQuotaWithoutChargingForOldOpenings()
    {
        GuestPouchRoomPolicy.ProvisionalResetWithoutAd=false;
        for(int i=0;i<10;i++){Open(Earn());Reset("reset-"+i);}
        string occupied=Earn();Open(occupied);Assert.AreEqual(GuestPouchRoomStatus.DailyLimitReached,Prepare("eleven").Status);
        Assert.AreEqual(0,Read().Snapshot.ResetsRemaining);Assert.IsFalse(Read().Snapshot.CanReset);
        now=now.Date.AddDays(1);var next=Read();Assert.AreEqual(10,next.Snapshot.ResetsRemaining);
        Assert.AreEqual(0,next.Snapshot.EarnedCount);Assert.AreEqual(10,next.Profile.PouchRoomResets.Count);
        Assert.AreEqual(GuestPouchRoomStatus.NothingToReset,Prepare("no-opening").Status);
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,Open(occupied).Status);
        Assert.AreEqual(GuestPouchRoomStatus.Opened,Open(Earn()).Status);
        Reset("next-day");Assert.AreEqual(1,Read().Snapshot.ResetsUsed);
    }
    [Test] public void AdCallbackAcrossMidnightCannotSpendNewQuotaOrClearALaterOpening()
    {
        GuestPouchRoomPolicy.ProvisionalResetWithoutAd=false;
        string closed=Earn();Open(Earn());
        Assert.AreEqual(GuestPouchRoomStatus.ResetPrepared,Prepare("yesterday").Status);
        now=now.Date.AddDays(1);
        var expired=Complete("yesterday");
        Assert.AreEqual(GuestPouchRoomStatus.NothingToReset,expired.Status);
        Assert.AreEqual(0,expired.Snapshot.ResetsUsed);Assert.AreEqual(closed,expired.Snapshot.Slots.Single(s=>s.CanOpen).PouchId);
        store=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestPouchRoomStatus.Conflict,Prepare("yesterday").Status);
        now=now.AddTicks(-1);Assert.AreEqual(GuestPouchRoomStatus.ClockRollback,Read().Status);
        now=now.AddTicks(1);Assert.AreEqual(GuestPouchRoomStatus.Opened,Open(closed).Status);
        Assert.AreEqual(GuestPouchRoomStatus.Conflict,Complete("yesterday").Status);
        Assert.AreEqual(0,Read().Snapshot.ResetsUsed);Assert.IsTrue(Read().Snapshot.Slots[0].Opened);
        Reset("today");Assert.AreEqual(1,Read().Snapshot.ResetsUsed);
    }
#if ERONYA_BOT_BETA
    [TestCase(1)][TestCase(2)][TestCase(3)][TestCase(4)]
    public void ReducedFreeQuotaPersistsAcrossPolicyChangeAndCannotReissueDeniedMatch(int limit)
    {
        GuestPouchRoomPolicy.FreePouchesPerUtcDay=limit;
        for(int i=0;i<limit;i++)Assert.AreEqual(GuestPouchRoomStatus.Granted,Win().Status);
        var denied=Win();Assert.AreEqual(GuestPouchRoomStatus.DailyLimitReached,denied.Status);
        Assert.AreEqual(limit,denied.VictoryReceipt.ReducedFreeDailyLimit);
        GuestPouchRoomPolicy.FreePouchesPerUtcDay=5;store=new LocalGuestProfileStore(directory);
        var retry=store.RecordPouchVictoryCore(catalogue,Table,Request(denied.VictoryReceipt.MatchId),now,
            _=>throw new Exception("Quota retry cannot draw."));
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,retry.Status);Assert.IsFalse(store.NeedsRecovery);
        Assert.AreEqual(limit,retry.Profile.Pouches.Count);
        var invalid=store.Reload();invalid.PouchVictories.Last().ReducedFreeDailyLimit=0;
        Assert.Throws<InvalidDataException>(()=>invalid.Validate());
        invalid.PouchVictories.Last().ReducedFreeDailyLimit=-1;
        Assert.Throws<InvalidDataException>(()=>invalid.Validate());
        Assert.AreEqual(GuestPouchRoomStatus.Granted,Win().Status);
    }
#endif
    [Test] public void EditableQuotaCanDisableOrReduceResetsWithoutChangingCommittedReceipts()
    {
        Open(Earn());GuestPouchRoomPolicy.ResetsPerUtcDay=0;Assert.AreEqual(GuestPouchRoomStatus.DailyLimitReached,Prepare("disabled").Status);
        GuestPouchRoomPolicy.ResetsPerUtcDay=1;Reset("one");Open(Earn());
        Assert.AreEqual(GuestPouchRoomStatus.DailyLimitReached,Prepare("two").Status);
        Assert.AreEqual(1,store.Reload().PouchRoomResets.Count);
    }
    [Test] public void NothingOpenedDoesNotPrepareOrConsumeQuota()
    {
        Earn();string before=File.ReadAllText(Primary);Assert.AreEqual(GuestPouchRoomStatus.NothingToReset,Prepare("empty").Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.IsEmpty(store.Reload().PouchRoomResetPreparations);
    }
    [TestCase(GuestPouchResetAdOutcome.Unavailable,GuestPouchRoomStatus.AdUnavailable)]
    [TestCase(GuestPouchResetAdOutcome.Dismissed,GuestPouchRoomStatus.AdNotRewarded)]
    [TestCase(GuestPouchResetAdOutcome.Cancelled,GuestPouchRoomStatus.AdNotRewarded)]
    [TestCase(GuestPouchResetAdOutcome.Failed,GuestPouchRoomStatus.AdNotRewarded)]
    public void NonRewardedVideoOutcomeCannotClearOrConsume(GuestPouchResetAdOutcome outcome,GuestPouchRoomStatus expected)
    {
        Open(Earn());Prepare("no-reward");string before=File.ReadAllText(Primary);
        Assert.AreEqual(expected,Complete("no-reward",outcome:outcome).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(0,Read().Snapshot.ResetsUsed);Assert.IsTrue(Read().Snapshot.Slots[0].Opened);
    }
    [Test] public void ClickWithoutPreparationOrEarnedReceiptIsRejected()
    {
        Open(Earn());Assert.AreEqual(GuestPouchRoomStatus.InvalidRequest,Complete("mere-click").Status);
        Prepare("prepared");Assert.AreEqual(GuestPouchRoomStatus.InvalidRequest,Complete("prepared",reward:"").Status);
        Assert.AreEqual(0,Read().Snapshot.ResetsUsed);Assert.IsTrue(Read().Snapshot.Slots[0].Opened);
    }
    [Test] public void DuplicateCallbackAndDuplicateProviderReceiptNeverConsumeTwice()
    {
        Open(Earn());Prepare("first");Prepare("first");Assert.AreEqual(1,store.Reload().PouchRoomResetPreparations.Count);
        Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,Complete("first","same-reward").Status);
        string before=File.ReadAllText(Primary);store=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,Complete("first","same-reward").Status);Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(GuestPouchRoomStatus.Conflict,Complete("first","different-reward").Status);
        Open(Earn());Prepare("second");Assert.AreEqual(GuestPouchRoomStatus.Conflict,Complete("second","same-reward").Status);
        Assert.AreEqual(1,Read().Snapshot.ResetsUsed);
    }
    [Test] public void ConcurrentPreparationsCannotRemovePositionsTwiceOrRemoveLaterOpenings()
    {
        string first=Earn(),later=Earn();Open(first);Prepare("a");Prepare("b");Open(later);
        Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,Complete("a").Status);
        Assert.AreEqual(later,Read().Snapshot.Slots[0].PouchId);Assert.IsTrue(Read().Snapshot.Slots[0].Opened);
        Assert.AreEqual(GuestPouchRoomStatus.Conflict,Complete("b").Status);Assert.AreEqual(1,Read().Snapshot.ResetsUsed);
    }
    [Test] public void SameDayClockRollbackRejectsMutationAndReadWhileRepeatedReadsDoNotWrite()
    {
        Open(Earn());Prepare("prepared");string before=File.ReadAllText(Primary);
        now=now.AddSeconds(-1);Assert.AreEqual(GuestPouchRoomStatus.ClockRollback,Read().Status);
        Assert.AreEqual(GuestPouchRoomStatus.ClockRollback,Prepare("rollback").Status);
        Assert.AreEqual(GuestPouchRoomStatus.ClockRollback,Complete("prepared").Status);
        Assert.AreEqual(GuestPouchRoomStatus.ClockRollback,Win().Status);
        now=now.AddSeconds(2);Read();Read();Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void ResetSaveFailureLeavesEveryPositionAndQuotaUntouchedAndSameReceiptCanRetry()
    {
        string id=Earn();Open(id);Prepare("save-failure");string before=File.ReadAllText(Primary);
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.AreEqual(GuestPouchRoomStatus.PersistenceFailed,Complete("save-failure").Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(id,Read().Snapshot.Slots[0].PouchId);
        Assert.AreEqual(0,Read().Snapshot.ResetsUsed);Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,Complete("save-failure").Status);
        Assert.AreEqual(1,Read().Snapshot.ResetsUsed);Assert.AreEqual(1,store.Reload().PouchOpenings.Count);
    }
    [Test] public void HistoricalTwelvePendingPrizesMigrateWithoutLossAndDrainBeforeNewVictory()
    {
        string original=Earn();var profile=store.Reload();var template=profile.Pouches.Single();
        for(int i=1;i<12;i++)
        {
            var pouch=JsonUtility.FromJson<GuestPouchInstance>(JsonUtility.ToJson(template));pouch.Id="historical-"+i;pouch.MatchId="old-match-"+i;pouch.SlotIndex=i;
            profile.Pouches.Add(pouch);profile.PouchVictories.Add(new GuestPouchVictoryReceipt{MatchId=pouch.MatchId,SourceModeId="bot",CompletedUtc=now.ToString("O"),
                RecordedUtc=now.ToString("O"),Day=pouch.Day,PouchId=pouch.Id,Status=GuestPouchRoomStatus.Granted});
        }
        var payload=JObject.Parse(JsonUtility.ToJson(profile));payload["Version"]=12;
        foreach(string field in new[]{"PouchRoomActiveIds","PouchRoomLegacyPendingIds","PouchRoomResetPreparations","PouchRoomResets","PouchRoomLastMutationUtc"})payload.Remove(field);
        string identity=profile.ProfileId;File.WriteAllText(Primary,Encode(payload.ToString()));
        store=new LocalGuestProfileStore(directory);var migrated=Read();Assert.AreEqual(identity,migrated.Profile.ProfileId);
        Assert.AreEqual(5,migrated.Snapshot.Slots.Length);Assert.AreEqual(7,migrated.Snapshot.LegacyPendingCount);Assert.AreEqual(12,migrated.Profile.Pouches.Count);
        Assert.AreEqual(GuestPouchRoomStatus.Ineligible,Open("historical-11").Status);
        now=now.Date.AddDays(1); // Fresh quota isolates capacity while all twelve historical prizes remain closed.
        for(int pass=0;pass<3;pass++)
        {
            foreach(var slot in Read().Snapshot.Slots.Where(s=>s.CanOpen))Assert.AreEqual(GuestPouchRoomStatus.Opened,Open(slot.PouchId).Status);
            if(pass<2)Assert.AreEqual(GuestPouchRoomStatus.CapacityReached,Win().Status);
            Reset("drain-"+pass);
        }
        Assert.AreEqual(12,store.Reload().Pouches.Count);Assert.AreEqual(12,store.Reload().PouchOpenings.Count);
        Assert.AreEqual(240,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));Assert.AreEqual(0,Read().Snapshot.LegacyPendingCount);
        Assert.AreEqual(GuestPouchRoomStatus.Granted,Win().Status);
        Assert.IsTrue(store.Reload().Pouches.Any(p=>p.Id==original));
    }
    [TestCase("PouchRoomActiveIds")][TestCase("PouchRoomLegacyPendingIds")]
    [TestCase("PouchRoomResetPreparations")][TestCase("PouchRoomResets")][TestCase("PouchRoomLastMutationUtc")]
    public void MissingNewSchemaFieldRequestsRecoveryInsteadOfLosingOccupancy(string field)
    {
        Earn();Read();var payload=JObject.Parse(JsonUtility.ToJson(store.Reload()));payload.Remove(field);
        File.WriteAllText(Primary,Encode(payload.ToString()));Assert.AreEqual(GuestPouchRoomStatus.RecoveryRequired,Read().Status);
    }
    [Test] public void RecycledPositionStillUsesCurrentSeventyThirtyBoundaryAndUnchangedPrizeTable()
    {
        string first=Earn();Open(first);Reset("recycle");
        var blue=Win(6999);Assert.AreEqual(GuestPouchKind.Blue,blue.Profile.Pouches.Last().Kind);
        var faction=Win(7000);Assert.AreEqual(GuestPouchKind.Faction,faction.Profile.Pouches.Last().Kind);
        var saved=store.Reload().Pouches.Last();
        CollectionAssert.AreEquivalent(GuestProgressionCatalogue.LegacyWorld(saved.WorldId).CharacterIds,saved.CharacterOrder);
        Assert.AreEqual(GuestPouchRoomStatus.Opened,Open(saved.Id).Status);
        foreach(var pouch in faction.Profile.Pouches)
        {
            Assert.AreEqual(200,pouch.Configuration.BasicCharacterChanceBasisPoints);
            Assert.AreEqual(20,pouch.Configuration.Resources.Single().Amount);Assert.AreEqual(10000,pouch.Configuration.Resources.Single().Chances);
            Assert.AreEqual(3,pouch.EronyaWeight);Assert.AreEqual(1,pouch.LegacyWeight);
        }
    }
    [Test] public void FullVictoryRoomDoesNotBlockTrophyRoadOrTutorialPrizes()
    {
        now=DateTime.UtcNow.AddDays(-1);
        for(int i=0;i<5;i++)Assert.AreEqual(GuestPouchRoomStatus.Granted,Win().Status);
        var before=store.Reload();
        Assert.AreEqual(GuestTrophyResultStatus.Ineligible,store.RecordTrophyResult(new GuestTrophyResultRequest{
            MatchId=Guid.NewGuid().ToString("N"),OpponentId="opponent",SourceModeId="online",VerifiedDigest=new string('A',64),PlayerWins=3,OpponentWins=0}).Status);
        Assert.AreEqual(before.Revision,store.Reload().Revision);
#if ERONYA_BOT_BETA
        const int wins=2,points=30;
#else
        const int wins=10,points=5;
#endif
        for(int i=0;i<wins;i++)
        {
            var request=new GuestMatchVictoryRequest{ProfileId=before.ProfileId,MatchId=Guid.NewGuid().ToString("N"),
                SourceModeId="bot",TrophyPolicyId=GuestTrophyLadder.BotPolicyId,PlayerWins=3,OpponentWins=0};
            Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
#if ERONYA_BOT_BETA
            var result=store.RetryMatchVictoryRewards(before.ProfileId,catalogue);
            Assert.AreEqual(GuestVendingStatus.Committed,result.Status,result.Reason);
            Assert.AreEqual(GuestPouchRoomStatus.CapacityReached,result.Profile.PouchVictories.Last().Status);
#else
            Assert.AreEqual(GuestVendingStatus.Committed,store.RetryMatchVictoryRewards(before.ProfileId).Status);
#endif
        }
        now=DateTime.UtcNow;
        var full=store.Reload();
        Assert.AreEqual(points*wins,full.Trophies);
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins)+20*wins,full.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins)+20*wins,full.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Saturncoins),full.FreeBalance(PermanentCurrency.Saturncoins));
        CollectionAssert.AreEqual(before.PouchRoomActiveIds,full.PouchRoomActiveIds);
        var claim=store.ClaimProgressionMilestoneCore(catalogue,Table,"road-v1-0050",now,_=>0);
        Assert.AreEqual(GuestProgressionStatus.Claimed,claim.Status,claim.Reason);
        Assert.AreEqual(claim.ClaimReceipt.PouchId,claim.Profile.EconomyPouches.Single().Instance.Id);
        Assert.AreEqual(GuestPouchRoomStatus.Opened,store.OpenEconomyPouch(catalogue,claim.ClaimReceipt.PouchId,"road-open",now).Status);
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,store.OpenEconomyPouch(catalogue,claim.ClaimReceipt.PouchId,"road-open",now).Status);
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.FirstContact));
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.SimpleCombat));
        var tutorial=store.ClaimTutorialPouchCore(catalogue,Table,_=>0);
        Assert.AreEqual(1,tutorial.TutorialPouches.Count);var opened=store.OpenTutorialPouch(catalogue);
        Assert.IsNotEmpty(opened.TutorialPouches.Single().OpenedUtc);
        Assert.AreEqual(5,Read().Snapshot.EarnedCount);Assert.AreEqual(0,Read().Snapshot.ResetsUsed);
        CollectionAssert.AreEqual(before.PouchRoomActiveIds,store.Reload().PouchRoomActiveIds);
    }
    GuestPouchRoomResult Direct(string id)=>store.ResetPouchRoomWithoutAd(catalogue,Table,id,now);
    [Test] public void ProvisionalResetKeepsClosedPrizesAndCurrencyAndIsIdempotentAcrossStores()
    {
        string closed=Earn(),opened=Earn();Open(opened);var before=store.Reload();
        var result=Direct("direct");Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,result.Status);
        Assert.AreEqual(GuestPouchRoomPolicy.ProvisionalResetReceiptSource,result.ResetReceipt.ProviderId);
        Assert.AreEqual(1,result.Profile.PouchRoomResetPreparations.Count,"Local authorization and receipt are committed together.");
        Assert.AreEqual(before.Pouches.Count,result.Profile.Pouches.Count);
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins),result.Profile.FreeBalance(PermanentCurrency.Earthcoins));
        store=new LocalGuestProfileStore(directory);string bytes=File.ReadAllText(Primary);
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,Direct("direct").Status);Assert.AreEqual(bytes,File.ReadAllText(Primary));
        CollectionAssert.AreEqual(new[]{closed},Read().Snapshot.Slots.Where(x=>x.PouchId!=null).Select(x=>x.PouchId));
        Assert.AreEqual(5,Read().Snapshot.Slots.Length);Assert.AreEqual(1,Read().Snapshot.ResetsUsed);
    }
    [Test] public void ProvisionalAndAdResetsShareTenPerDayWithoutGrantingCases()
    {
        for(int i=0;i<10;i++){Open(Earn());if(i%2==0)Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,Direct("direct-"+i).Status);else Reset("ad-"+i);}
        Open(Earn());Assert.AreEqual(GuestPouchRoomStatus.DailyLimitReached,Direct("eleven").Status);
        Assert.AreEqual(GuestPouchRoomStatus.DailyLimitReached,Prepare("eleven-ad").Status);
        now=now.Date.AddDays(1);Assert.AreEqual(GuestPouchRoomStatus.NothingToReset,Direct("new-day").Status);
        Assert.AreEqual(11,store.Reload().Pouches.Count);Assert.AreEqual(0,Read().Snapshot.ResetsUsed);
        Open(Earn());Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,Direct("new-day").Status);
        Assert.AreEqual(12,store.Reload().Pouches.Count);Assert.AreEqual(1,Read().Snapshot.ResetsUsed);
    }
    [Test] public void DisabledProvisionalModeDoesNotFallBackToDirectOrConsumeAnything()
    {
        Open(Earn());GuestPouchRoomPolicy.ProvisionalResetWithoutAd=false;string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestPouchRoomStatus.AdUnavailable,Direct("disabled").Status);Assert.AreEqual(before,File.ReadAllText(Primary));
        Prepare("real-ad");Assert.AreEqual(GuestPouchRoomStatus.AdUnavailable,Complete("real-ad",outcome:GuestPouchResetAdOutcome.Unavailable).Status);
        Assert.AreEqual(0,Read().Snapshot.ResetsUsed);Assert.IsTrue(Read().Snapshot.Slots[0].Opened);
    }
    [Test] public void ProvisionalResetCannotConvertAdPreparationOrMasqueradeAsEarnedCallback()
    {
        Open(Earn());Prepare("ad");Assert.AreEqual(GuestPouchRoomStatus.Conflict,Direct("ad").Status);
        var forged=new GuestPouchResetAdResult{RequestId="ad",ProviderId=GuestPouchRoomPolicy.ProvisionalResetReceiptSource,
            RewardReceiptId="ad",Outcome=GuestPouchResetAdOutcome.RewardEarned};
        Assert.AreEqual(GuestPouchRoomStatus.InvalidRequest,store.CompletePouchRoomReset(catalogue,Table,forged,now).Status);
        Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,Complete("ad").Status);
        Assert.AreEqual(GuestPouchRoomStatus.Conflict,Direct("ad").Status);
    }
    [Test] public void DirectSaveFailureAndNothingOpenedNeverConsumeAndRollbackIsRejected()
    {
        Earn();Assert.AreEqual(GuestPouchRoomStatus.NothingToReset,Direct("empty").Status);
        Open(Read().Snapshot.Slots[0].PouchId);string before=File.ReadAllText(Primary);
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.AreEqual(GuestPouchRoomStatus.PersistenceFailed,Direct("retry").Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(0,Read().Snapshot.ResetsUsed);
        Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,Direct("retry").Status);
        Open(Earn());now=now.AddSeconds(-1);Assert.AreEqual(GuestPouchRoomStatus.ClockRollback,Direct("rollback").Status);
    }
    static string Encode(string payload)
    {
        using(var hash=SHA256.Create())return JsonUtility.ToJson(new Envelope{Payload=payload,
            Sha256=BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","")});
    }
}
