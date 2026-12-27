using System;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Progression;
using NUnit.Framework;
using UnityEngine;

#if ERONYA_BOT_BETA
using MonsterPouch.Gameplay.Match;

public sealed class GuestBotBetaEconomyTests
{
    string directory,profileId;
    LocalGuestProfileStore store;
    MatchConfig catalogue;
    string Primary=>Path.Combine(directory,"guest-profile.json");
    string Journal=>Path.Combine(directory,"match-victory-pending.json");
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"GuestBotBetaEconomyTests",Guid.NewGuid().ToString("N"));
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        store=new LocalGuestProfileStore(directory);
        profileId=store.OpenOrCreate(false).ProfileId;
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(catalogue,"cael"));
    }
    [TearDown] public void Cleanup()
    {
        if(catalogue!=null)UnityEngine.Object.DestroyImmediate(catalogue);
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"GuestBotBetaEconomyTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    GuestMatchVictoryRequest Result(int player=3,int rival=2)=>new GuestMatchVictoryRequest {
        ProfileId=profileId,MatchId=Guid.NewGuid().ToString("N"),SourceModeId="bot",
        TrophyPolicyId=GuestTrophyLadder.BotPolicyId,PlayerWins=player,OpponentWins=rival};
    LocalGuestProfile Apply(GuestMatchVictoryRequest request)
    {
        Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
        var result=store.RetryMatchVictoryRewards(profileId,catalogue);
        Assert.AreEqual(GuestVendingStatus.Committed,result.Status,result.Reason);
        return result.Profile;
    }
    static void AssertBalance(LocalGuestProfile before,LocalGuestProfile after,int wins)
    {
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins)+20*wins,after.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins)+20*wins,after.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Saturncoins),after.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(before.WalletEvents.Count+wins,after.WalletEvents.Count);
    }
    [Test] public void VictorySharesOneRevisionWithCurrenciesAndCaseAcrossAStaleJournalReplay()
    {
        var before=store.Reload();var request=Result();
        Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
        string pending=File.ReadAllText(Journal);
        var reopened=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestVendingStatus.Committed,reopened.RetryMatchVictoryRewards(profileId,catalogue).Status);
        var after=reopened.Reload();Assert.IsFalse(reopened.NeedsRecovery);
        Assert.AreEqual(before.Revision+1,after.Revision);Assert.AreEqual(30,after.Trophies);AssertBalance(before,after,1);
        Assert.AreEqual(GuestPouchRoomStatus.Granted,after.PouchVictories.Single().Status);
        Assert.AreEqual(request.MatchId,after.Pouches.Single().MatchId);
        var record=after.TrophyLadder.Matches.Single();
        Assert.AreEqual(TrophyMatchEligibility.ApprovedLocalBot,record.Receipt.Eligibility);
        Assert.AreEqual("bot",record.Receipt.SourceModeId);Assert.AreEqual(30,record.AppliedDelta);
        string original=File.ReadAllText(Primary);
        File.WriteAllText(Journal,pending);reopened=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,reopened.RetryMatchVictoryRewards(profileId,catalogue).Status);
        request.MatchId=request.MatchId.ToUpperInvariant();
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,reopened.QueueMatchVictory(request).Status);
        request.SourceModeId="challenge-practice";
        Assert.AreEqual(GuestVendingStatus.Conflict,reopened.QueueMatchVictory(request).Status);
        Assert.AreEqual(original,File.ReadAllText(Primary));
    }
    [Test] public void DefeatAtThreeHundredPreservesHighestUnlocksAndOnlyChargesOnce()
    {
        var before=store.Reload();
        for(int i=0;i<10;i++)Apply(Result());
        var atGate=store.Reload();
        Assert.AreEqual(300,atGate.Trophies);AssertBalance(before,atGate,10);
        Assert.AreEqual(GuestPouchRoomPolicy.FreePouchesPerUtcDay,atGate.Pouches.Count);
        Assert.AreEqual(GuestPouchRoomStatus.DailyLimitReached,atGate.PouchVictories.Last().Status);
        var request=Result(2,3);
        Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
        string pending=File.ReadAllText(Journal);
        Assert.AreEqual(GuestVendingStatus.Committed,store.RetryMatchVictoryRewards(profileId,catalogue).Status);
        File.WriteAllText(Journal,pending);
        var reopened=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,reopened.RetryMatchVictoryRewards(profileId,catalogue).Status);
        var after=reopened.Reload();AssertBalance(atGate,after,0);
        Assert.AreEqual(295,after.Trophies);Assert.AreEqual(300,after.HighestTrophies);
        Assert.Contains("aquarion",GuestTrophyLadder.ReachedBoardIds(after.TrophyLadder));
        Assert.AreEqual(11,after.TrophyLadder.Matches.Length);Assert.AreEqual(-5,after.TrophyLadder.Matches.Last().AppliedDelta);
        Assert.AreEqual(atGate.PouchVictories.Count,after.PouchVictories.Count);
        Assert.AreEqual(atGate.Revision+1,after.Revision);
        request.PlayerWins=3;request.OpponentWins=2;
        Assert.AreEqual(GuestVendingStatus.Conflict,reopened.QueueMatchVictory(request).Status);
        Assert.AreEqual(295,reopened.Reload().Trophies);
    }
    [Test] public void ZeroLossIsAReceiptAndCannotBecomeAVictory()
    {
        var before=store.Reload();var request=Result(0,3);
        var after=Apply(request);Assert.AreEqual(0,after.Trophies);
        Assert.AreEqual(TrophyMatchOutcome.Defeat,after.TrophyLadder.Matches.Single().Receipt.Outcome);
        AssertBalance(before,after,0);Assert.IsEmpty(after.PouchVictories);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.QueueMatchVictory(request).Status);
        request.PlayerWins=3;request.OpponentWins=0;
        Assert.AreEqual(GuestVendingStatus.Conflict,store.QueueMatchVictory(request).Status);
        Assert.AreEqual(after.Revision,new LocalGuestProfileStore(directory).Reload().Revision);
    }
    [Test] public void AllDueloLossBandsAndVictoriesAboveAireolaAndTheFinalStepUseLocalReceipts()
    {
        var engine=GuestTrophyLadder.CreateEngine();var state=engine.CreateState(profileId);
        var losses=new[]{0,5,10,15,20,30};
        for(int n=0;n<=60;n++)
        {
            foreach(bool win in new[]{false,true})
            {
                var receipt=new TrophyMatchReceipt {PlayerId=profileId,OpponentPlayerId="local-bot",MatchId=Guid.NewGuid().ToString("N"),
                    SourceModeId="bot",PlayerTrophiesBefore=state.CurrentTrophies,OpponentTrophiesBefore=0,
                    Eligibility=TrophyMatchEligibility.ApprovedLocalBot,Outcome=win?TrophyMatchOutcome.Victory:TrophyMatchOutcome.Defeat};
                receipt.EligibilityEvidenceId=GuestTrophyLadder.BotPolicyId+":"+receipt.MatchId+(win?":3:1":":1:3");
                var result=engine.Record(state,receipt,state.Revision);
                Assert.AreEqual(TrophyLadderStatus.Applied,result.Status,result.Reason);
                Assert.AreEqual(win?30:-losses[Math.Min(5,n/10)],result.RecordedMatch.AppliedDelta,"At "+state.CurrentTrophies);
                if(win)state=result.State;
            }
        }
        Assert.AreEqual(1830,state.CurrentTrophies);
        Assert.AreEqual(36,GuestProgressionCatalogue.CurrentStep(state.CurrentTrophies));
    }
    [Test] public void TwoWinsReachTheFiftyCupRoadRewardAndOneClaimSurvivesReload()
    {
        var resources=GuestEconomyConfig.LoadDefault().CreatePouchConfiguration();
        var id=GuestProgressionCatalogue.Milestones.Single(m=>m.RequiredTrophies==50).Id;
        Apply(Result());
        Assert.AreEqual(GuestProgressionStatus.Locked,store.ClaimProgressionMilestone(catalogue,resources,id,DateTime.UtcNow).Status);
        Apply(Result());
        Assert.AreEqual(GuestProgressionStatus.Claimed,store.ClaimProgressionMilestone(catalogue,resources,id,DateTime.UtcNow).Status);
        var reopened=new LocalGuestProfileStore(directory);string exact=File.ReadAllText(Primary);
        Assert.AreEqual(GuestProgressionStatus.AlreadyApplied,reopened.ClaimProgressionMilestone(catalogue,resources,id,DateTime.UtcNow).Status);
        Assert.AreEqual(60,reopened.Reload().Trophies);Assert.AreEqual(1,reopened.Reload().ProgressionClaims.Count);
        Assert.AreEqual(exact,File.ReadAllText(Primary));
    }
    [Test] public void MissingCaseCatalogueDoesNotPartiallyCommitAndFreshStoreRetriesOnce()
    {
        var request=Result();string exact=File.ReadAllText(Primary);
        Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
        Assert.AreEqual(GuestVendingStatus.NeedsConfiguration,store.RetryMatchVictoryRewards(profileId,null).Status);
        Assert.AreEqual(exact,File.ReadAllText(Primary));
        var reopened=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestVendingStatus.Committed,reopened.RetryMatchVictoryRewards(profileId,catalogue).Status);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,reopened.RetryMatchVictoryRewards(profileId,catalogue).Status);
        var after=reopened.Reload();
        Assert.AreEqual(30,after.Trophies);Assert.AreEqual(1,after.Pouches.Count);
        Assert.AreEqual(1,after.WalletEvents.Count(e=>e.SourceId==GuestMatchVictoryReward.ApprovalId));
    }
    [Test] public void LateRetryRetainsOriginalCaseDayAndDoesNotSpendTodaysSlot()
    {
        var request=Result();request.CompletedUtcTicks=DateTime.UtcNow.AddDays(-1).Ticks;
        var after=Apply(request);Assert.AreEqual(30,after.Trophies);
        Assert.AreEqual(GuestPouchRoomStatus.Expired,after.PouchVictories.Single().Status);
        Assert.IsEmpty(after.Pouches);Assert.AreEqual(1,Apply(Result()).Pouches.Count);
    }
    [Test] public void ForeignHistoryPeerTrainingPartialTiesAndChangedScoreAreRejected()
    {
        string exact=File.ReadAllText(Primary);
        var foreign=Result();foreign.ProfileId=Guid.NewGuid().ToString("N");
        Assert.AreEqual(GuestVendingStatus.Conflict,store.QueueMatchVictory(foreign).Status);
        var normal=Result();normal.TrophyPolicyId="local-bot.5-until-aireola.v1";
        foreach(var r in new[]{normal,Result(3,3),Result(2,2),Result(0,0),Result(3,-1),Result(4,1),Result(-1,3)})
            Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.QueueMatchVictory(r).Status);
        foreach(var mode in new[]{"peer","online","tutorial","training"})
        {
            var r=Result();r.SourceModeId=mode;
            Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.QueueMatchVictory(r).Status);
        }
        var peer=new GuestTrophyResultRequest {MatchId=Guid.NewGuid().ToString("N"),OpponentId="other",SourceModeId="online",
            VerifiedDigest=new string('A',64),PlayerWins=3,OpponentWins=1};
        Assert.AreEqual(GuestTrophyResultStatus.Ineligible,store.RecordTrophyResult(peer).Status);
        var queued=Result();Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(queued).Status);
        queued.OpponentWins=1;Assert.AreEqual(GuestVendingStatus.Conflict,store.QueueMatchVictory(queued).Status);
        Assert.AreEqual(exact,File.ReadAllText(Primary));
    }
    [Test] public void PracticeRemainsOutsideTheLadderAndCannotBeRelabelled()
    {
        var before=store.Reload();var practice=Result();practice.SourceModeId="challenge-practice";
        var after=Apply(practice);AssertBalance(before,after,1);Assert.AreEqual(0,after.Trophies);
        Assert.IsEmpty(after.PouchVictories);Assert.IsEmpty(after.TrophyLadder.Matches);
        practice.SourceModeId="bot";
        Assert.AreEqual(GuestVendingStatus.Conflict,store.QueueMatchVictory(practice).Status);
    }
    [Test] public void AnotherPolicyCannotBeMigratedAndFalsifiedOutcomeCannotValidate()
    {
        var policy=GuestTrophyLadder.CreatePolicy();policy.PolicyId="foreign";
        Assert.IsTrue(TrophyLadderEngine.TryCreate(policy,GuestTrophyLadder.CreateCatalogue(),out var other,out var error),error);
        Assert.AreEqual(TrophyLadderStatus.Conflict,GuestTrophyLadder.CreateEngine().UpgradeState(other.CreateState(profileId)).Status);
        var profile=Apply(Result(1,3));profile.TrophyLadder.Matches.Single().Receipt.EligibilityEvidenceId="local-online:fake";
        Assert.Throws<InvalidDataException>(()=>profile.Validate());
        profile=store.Reload();profile.TrophyLadder.Matches.Single().AppliedDelta=30;
        Assert.Throws<InvalidDataException>(()=>profile.Validate());
    }
}
#endif
public sealed class GuestBotTrophyProgressTests
{
    string directory;
    LocalGuestProfileStore store;
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"MonsterPouchBotProgressQA",Guid.NewGuid().ToString("N"));
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
    }
    [TearDown] public void Cleanup()
    {
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchBotProgressQA"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    GuestMatchVictoryRequest Request(string mode="bot",bool current=true)=>new GuestMatchVictoryRequest {
        ProfileId=store.Reload().ProfileId,MatchId=Guid.NewGuid().ToString("N"),SourceModeId=mode,
        TrophyPolicyId=current?GuestTrophyLadder.BotPolicyId:null,PlayerWins=3,OpponentWins=1};
    LocalGuestProfile Award(GuestMatchVictoryRequest request)
    {
        Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
        Assert.AreEqual(GuestVendingStatus.Committed,store.RetryMatchVictoryRewards(request.ProfileId).Status);
        return store.Reload();
    }
    static TrophyMatchReceipt Receipt(TrophyLadderState state,bool win,string mode="online")=>new TrophyMatchReceipt {
        PlayerId=state.PlayerId,OpponentPlayerId=mode=="bot"?"local-bot":"other",MatchId=Guid.NewGuid().ToString("N"),
        SourceModeId=mode,PlayerTrophiesBefore=state.CurrentTrophies,OpponentTrophiesBefore=0,
        Outcome=win?TrophyMatchOutcome.Victory:TrophyMatchOutcome.Defeat,
        Eligibility=mode=="bot"?TrophyMatchEligibility.ApprovedLocalBot:TrophyMatchEligibility.ApprovedCompetitive};
    static TrophyLadderState Online(TrophyLadderEngine engine,TrophyLadderState state,bool win)
    {
        var receipt=Receipt(state,win);receipt.EligibilityEvidenceId="local-online:"+receipt.MatchId+":"+(win?"3:0":"0:3")+":"+new string('A',64);
        var applied=engine.Record(state,receipt,state.Revision);Assert.AreEqual(TrophyLadderStatus.Applied,applied.Status,applied.Reason);return applied.State;
    }
    static TrophyLadderEngine HistoricalEngine(int version)
    {
        string method=version==2?"CreatePreviousEngine":"CreateRoadV4Engine";
        return (TrophyLadderEngine)typeof(GuestTrophyLadder).GetMethod(method,BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
    }
    void SeedHistory(int wins,bool defeat=false,int version=4)
    {
        var profile=store.Reload();var engine=HistoricalEngine(version);var state=engine.CreateState(profile.ProfileId);
        for(int i=0;i<wins;i++)state=Online(engine,state,true);
        if(defeat)state=Online(engine,state,false);
        profile.TrophyLadder=state;profile.UpgradeSchema();
        typeof(LocalGuestProfileStore).GetMethod("Save",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(store,new object[]{profile});
    }
    [Test] public void NewBotVictoryPersistsFiveCupsAndBothCurrenciesInOneRevision()
    {
        var before=store.Reload();var request=Request();
        Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
        Assert.AreEqual(JsonUtility.ToJson(before),JsonUtility.ToJson(store.Reload()));
        var fresh=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestVendingStatus.Committed,fresh.RetryMatchVictoryRewards(before.ProfileId).Status);
        var after=fresh.Reload();Assert.AreEqual(5,after.Trophies);Assert.AreEqual(before.Revision+1,after.Revision);
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins)+20,after.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins)+20,after.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(1,after.TrophyLadder.Matches.Length);Assert.AreEqual("bot",after.TrophyLadder.Matches[0].Receipt.SourceModeId);
        Assert.AreEqual(TrophyMatchEligibility.ApprovedLocalBot,after.TrophyLadder.Matches[0].Receipt.Eligibility);
        after.Validate();
    }
    [Test] public void DuplicateRestartChangedModeAndGuidCaseCannotAwardAgain()
    {
        var request=Request();Award(request);string exact=File.ReadAllText(Path.Combine(directory,"guest-profile.json"));
        request.MatchId=request.MatchId.ToUpperInvariant();request.SourceModeId="challenge-practice";
        var fresh=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,fresh.QueueMatchVictory(request).Status);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,fresh.RetryMatchVictoryRewards(request.ProfileId).Status);
        Assert.AreEqual(exact,File.ReadAllText(Path.Combine(directory,"guest-profile.json")));Assert.AreEqual(5,fresh.Reload().Trophies);
    }
    [Test] public void EngineClamps1198To1200AndBotDefeatDoesNotDeduct()
    {
        // Existing flat histories are multiples of five; construct a valid pure-engine
        // policy reaching exactly 1198 to exercise the requested non-multiple clamp.
        var policy=GuestTrophyLadder.CreatePolicy();policy.DifferenceBands[0].WinGain=1198;
        Assert.IsTrue(TrophyLadderEngine.TryCreate(policy,GuestTrophyLadder.CreateCatalogue(),out var engine,out var error),error);
        var state=Online(engine,engine.CreateState("fixture"),true);Assert.AreEqual(1198,state.CurrentTrophies);
        var request=Receipt(state,true,"bot");request.EligibilityEvidenceId="clamp";
        var result=engine.Record(state,request,state.Revision);Assert.AreEqual(TrophyLadderStatus.Applied,result.Status);
        Assert.AreEqual(2,result.RecordedMatch.AppliedDelta);Assert.AreEqual(1200,result.State.CurrentTrophies);
        var defeat=Receipt(result.State,false,"bot");defeat.EligibilityEvidenceId="defeat";
        var unchanged=engine.Record(result.State,defeat,result.State.Revision);
        Assert.AreEqual(TrophyLadderStatus.Applied,unchanged.Status);Assert.AreEqual(0,unchanged.RecordedMatch.AppliedDelta);
        Assert.AreEqual(TrophyLadderStatus.Ready,engine.PreviewStage(unchanged.State).Status);
    }
    [Test] public void StopsAt1200AndAfterFallingFromAireolaButKeepsCoins()
    {
        SeedHistory(40,true);var before=store.Reload();Assert.AreEqual(1180,before.Trophies);Assert.AreEqual(1200,before.HighestTrophies);
        var after=Award(Request());Assert.AreEqual(1180,after.Trophies);
        Assert.AreEqual(before.TrophyLadder.Matches.Length,after.TrophyLadder.Matches.Length);
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins)+20,after.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.IsTrue(GuestTrophyLadder.ReachedBoardIds(after.TrophyLadder).Contains("aireola"));
    }
    [Test] public void VictoryAt1200StillPaysCoinsWithoutBotCups()
    {
        SeedHistory(40);var before=store.Reload();var after=Award(Request());Assert.AreEqual(1200,after.Trophies);
        Assert.AreEqual(before.TrophyLadder.Matches.Length,after.TrophyLadder.Matches.Length);
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins)+20,after.FreeBalance(PermanentCurrency.Suncoins));
    }
    [Test] public void MigrationPreservesHistoricalReceiptsAndAppendsNewBotRule()
    {
        SeedHistory(39);var before=store.Reload();string history=JsonUtility.ToJson(before.TrophyLadder.Matches);
        var after=Award(Request());Assert.AreEqual(1175,after.Trophies);
        Assert.AreEqual(history,JsonUtility.ToJson(after.TrophyLadder.Matches.Take(before.TrophyLadder.Matches.Length).ToArray()));
        Assert.AreEqual(1,after.TrophyLadder.HistoricalSegments.Length);Assert.AreEqual(39,after.TrophyLadder.HistoricalSegments[0].EndMatchIndex);
        Assert.AreEqual(TrophyLadderStatus.Ready,GuestTrophyLadder.CreateEngine().PreviewStage(after.TrophyLadder).Status);
    }
    [Test] public void StoreReaches1200ThenStopsAndReplaysItsMixedHistory()
    {
        SeedHistory(39);for(int i=0;i<6;i++)Assert.AreEqual(1175+5*i,Award(Request()).Trophies);
        var before=store.Reload();Assert.AreEqual(1200,before.Trophies);var after=Award(Request());Assert.AreEqual(1200,after.Trophies);
        Assert.AreEqual(before.TrophyLadder.Matches.Length,after.TrophyLadder.Matches.Length);after.Validate();
    }
    [Test] public void CrashAfterProfileCommitBeforeJournalRemovalCannotReplayCoinsOrCups()
    {
        var request=Request();store.QueueMatchVictory(request);string journal=Path.Combine(directory,"match-victory-pending.json");
        string pending=File.ReadAllText(journal);store.RetryMatchVictoryRewards(request.ProfileId);
        string primary=Path.Combine(directory,"guest-profile.json"),exact=File.ReadAllText(primary);
        File.WriteAllText(journal,pending);var fresh=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,fresh.RetryMatchVictoryRewards(request.ProfileId).Status);
        Assert.AreEqual(exact,File.ReadAllText(primary));Assert.AreEqual(5,fresh.Reload().Trophies);
    }
    [Test] public void BotReceiptCannotBeRelabelledOnlineOrHaveItsDeltaTampered()
    {
        var after=Award(Request());after.TrophyLadder.Matches[0].AppliedDelta=30;
        Assert.Throws<InvalidDataException>(()=>after.Validate());
        after=store.Reload();after.TrophyLadder.Matches[0].Receipt.SourceModeId="online";
        Assert.Throws<InvalidDataException>(()=>after.Validate());
        Assert.AreEqual(5,store.Reload().Trophies);
    }
    [Test] public void LegacySignaturesRemainExactAndTamperedMigrationIsRejected()
    {
        var engine=HistoricalEngine(4);var state=Online(engine,engine.CreateState("fixture"),true);
        string expected=state.PolicySignature;
        Assert.AreEqual(expected,HistoricalEngine(4).CreateState("fixture").PolicySignature);
        state.Matches[0].AppliedDelta=31;
        Assert.AreEqual(TrophyLadderStatus.InvalidState,GuestTrophyLadder.CreateEngine().UpgradeState(state).Status);
    }
    [Test] public void HistoricalAireolaAccessAt600CannotReopenBotFarming()
    {
        SeedHistory(20,true,2);var before=store.Reload();Assert.AreEqual(570,before.Trophies);
        Assert.IsTrue(GuestTrophyLadder.ReachedBoardIds(before.TrophyLadder).Contains("aireola"));
        Assert.AreEqual(570,Award(Request()).Trophies);
    }
    [Test] public void OldJournalAndAlreadyPaidVictoryCannotGainRetroactiveCups()
    {
        var request=Request(current:false);Award(request);Assert.AreEqual(0,store.Reload().Trophies);
        request.TrophyPolicyId=GuestTrophyLadder.BotPolicyId;
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.QueueMatchVictory(request).Status);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.RetryMatchVictoryRewards(request.ProfileId).Status);
        Assert.AreEqual(0,store.Reload().Trophies);
    }
    [Test] public void ChallengesKeepExistingCoinsWithoutNewCupsAndTrainingAndDefeatsAreRejected()
    {
        Assert.AreEqual(0,Award(Request("challenge-practice")).Trophies);
        foreach(string mode in new[]{"tutorial","online","peer"})
            Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.QueueMatchVictory(Request(mode)).Status);
        var defeat=Request();defeat.PlayerWins=0;defeat.OpponentWins=3;
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.QueueMatchVictory(defeat).Status);
        Assert.AreEqual(0,store.Reload().Trophies);
    }
    [Test] public void FailedAtomicWriteKeepsCoinsAndCupsTogetherAndRetriesOnce()
    {
        var request=Request();store.QueueMatchVictory(request);string primary=Path.Combine(directory,"guest-profile.json");
        string exact=File.ReadAllText(primary);
        using(var locked=new FileStream(primary,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            Assert.Catch<IOException>(()=>store.RetryMatchVictoryRewards(request.ProfileId));Assert.AreEqual(exact,File.ReadAllText(primary));
        }
        var fresh=new LocalGuestProfileStore(directory);Assert.AreEqual(GuestVendingStatus.Committed,fresh.RetryMatchVictoryRewards(request.ProfileId).Status);
        Assert.AreEqual(5,fresh.Reload().Trophies);Assert.AreEqual(GuestVendingStatus.AlreadyApplied,fresh.RetryMatchVictoryRewards(request.ProfileId).Status);
    }
    [Test] public void PeerDigestStillCannotAwardOnlineTrophies()
    {
        var request=new GuestTrophyResultRequest {MatchId=Guid.NewGuid().ToString("N"),OpponentId="other",SourceModeId="online",
            VerifiedDigest=new string('A',64),PlayerWins=3,OpponentWins=1};
        Assert.AreEqual(GuestTrophyResultStatus.Ineligible,store.RecordTrophyResult(request).Status);Assert.AreEqual(0,store.Reload().Trophies);
    }
}
