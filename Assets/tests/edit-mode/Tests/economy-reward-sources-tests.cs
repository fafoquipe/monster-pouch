using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

public sealed class EconomyRewardSourcesTests
{
    string directory;LocalGuestProfileStore store;MatchConfig catalogue;
    readonly DateTime first=new DateTime(2030,1,1,12,0,0,DateTimeKind.Utc);
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"EconomyRewardSourcesTests",Guid.NewGuid().ToString("N"));
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(catalogue,"cael"));
    }
    [TearDown] public void Cleanup()
    {
        UnityEngine.Object.DestroyImmediate(catalogue);
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EconomyRewardSourcesTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    void Welcome()
    {
        string id=store.Reload().ProfileId;
        for(int day=1;day<=7;day++)Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(catalogue,id,day,first.AddDays(day-1)).Status);
    }
    [Test] public void CalendarHasThreeActiveDaysAndOneRestAndPreservesLegacyIds()
    {
        var start=BoliviaCalendar.MidnightUtc(ScheduledChallenge.FirstDay);
        var window=ScheduledChallenge.At(start);
        Assert.AreEqual(start.AddDays(3),window.EndsUtc);Assert.AreEqual(start.AddDays(4),window.NextStartsUtc);
        Assert.AreEqual(ChallengePhase.Active,ScheduledChallenge.At(start.AddDays(3).AddTicks(-1)).Phase);
        Assert.AreEqual(ChallengePhase.Rest,ScheduledChallenge.At(start.AddDays(3)).Phase);
        Assert.AreNotEqual(window.Id,ScheduledChallenge.At(start.AddDays(4)).Id);
        var old=ScheduledChallenge.LegacyAt(start);Assert.AreEqual(old.EndsUtc,ScheduledChallenge.ForCycle(old.Id).EndsUtc);
    }
    [Test] public void WelcomeDayThreeCreditsCoinsAndClosedPouchOnceEvenAfterAbsence()
    {
        string id=store.Reload().ProfileId;
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(catalogue,id,1,first).Status);
        Assert.AreEqual(GuestFirstWeekStatus.WaitForNextDay,store.ClaimFirstWeek(catalogue,id,2,first).Status);
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(catalogue,id,2,first.AddDays(30)).Status);
        var result=store.ClaimFirstWeek(catalogue,id,3,first.AddDays(31));
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,result.Status);
        var reward=result.Profile.EconomyRewardReceipts.Single(r=>r.SourceId==result.EconomyRewardId);
        Assert.AreEqual(2,reward.Amounts.Length);Assert.AreEqual(2000,reward.Amounts.Sum(a=>a.Amount));
        Assert.AreEqual(1,reward.PouchIds.Length);
        string before=File.ReadAllText(Path.Combine(directory,"guest-profile.json"));
        Assert.AreEqual(GuestFirstWeekStatus.AlreadyApplied,store.ClaimFirstWeek(null,id,3,first.AddDays(60)).Status);
        Assert.AreEqual(before,File.ReadAllText(Path.Combine(directory,"guest-profile.json")));
    }
    [Test] public void RecurringTwentyEightClaimsAddTwoSaturnAndEightIndependentPouches()
    {
        Welcome();var profile=store.Reload();string id=profile.ProfileId;long baseline=profile.FreeBalance(PermanentCurrency.Saturncoins);
        for(int i=1;i<=28;i++) {
            var utc=first.AddDays(30+i*2);
            if(i%7==0) {
                store.PrepareDailyGift(catalogue,id,i,utc);
                string fixedPlan=JsonUtility.ToJson(store.Reload().DailyGiftPlan);
                store.PrepareDailyGift(catalogue,id,i,utc);
                Assert.AreEqual(fixedPlan,JsonUtility.ToJson(store.Reload().DailyGiftPlan));
            }
            Assert.AreEqual(GuestDailyGiftStatus.Claimed,store.ClaimDailyGift(catalogue,null,id,i,utc).Status);
            Assert.AreEqual(GuestDailyGiftStatus.AlreadyApplied,store.ClaimDailyGift(null,null,id,i,utc).Status);
            Assert.AreEqual(GuestDailyGiftStatus.WaitForNextDay,store.ClaimDailyGift(catalogue,null,id,i+1,utc).Status);
        }
        profile=store.Reload();Assert.AreEqual(2,profile.FreeBalance(PermanentCurrency.Saturncoins)-baseline);
        Assert.AreEqual(9,profile.EconomyPouches.Count);Assert.AreEqual(4,profile.EconomyPouches.Count(p=>p.Table.Id=="faction"));
    }
    [Test] public void RoadHasStableThirtySixStepsExactBudgetAndAireolaAt1500()
    {
        var route=GuestProgressionCatalogue.Milestones;
        Assert.AreEqual(36,route.Length);Assert.AreEqual(36,route.Select(m=>m.Id).Distinct().Count());
        CollectionAssert.AreEqual(Enumerable.Range(1,36).Select(n=>n*50),route.Select(m=>m.RequiredTrophies));
        Assert.AreEqual(4500,route.Where(m=>m.Reward.Kind==GuestRoadRewardKind.Currency&&m.Reward.Currency==PermanentCurrency.Earthcoins).Sum(m=>m.Reward.Amount));
        Assert.AreEqual(12,route.Count(m=>m.Reward.Kind==GuestRoadRewardKind.BasicPouch));
        Assert.AreEqual(10,route.Count(m=>m.Reward.Kind==GuestRoadRewardKind.FactionPouch));
        Assert.AreEqual(2,route.Count(m=>m.Reward.Kind==GuestRoadRewardKind.RoyalPouch));
        Assert.AreEqual("aireola",route.Single(m=>m.RequiredTrophies==1500).WorldId);
    }
    [Test] public void ChallengeMilestonesHaveSeparatePouchesAndExactBudget()
    {
        var rewards=Enumerable.Range(1,12).Select(ScheduledChallenge.Reward).ToArray();
        Assert.AreEqual(1200,rewards.Sum(r=>r.Earthkens));Assert.AreEqual(1200,rewards.Sum(r=>r.Sunkens));
        Assert.AreEqual(5,rewards.Sum(r=>r.Saturnkens));Assert.AreEqual(3,rewards.Sum(r=>r.GeneralPouches));
        Assert.IsTrue(rewards.All(r=>!r.ResourceCase));
        CollectionAssert.AreEqual(new[]{3,6,9},rewards.Where(r=>r.GeneralPouches==1).Select(r=>r.Wins));
        CollectionAssert.AreEqual(new long?[]{0,5,10,15,20,30},GuestTrophyLadder.CreatePolicy().Stages.Select(s=>s.DefeatLossOverride));
    }
    [Serializable] sealed class Envelope { public int Version=1;public string Payload,Sha256; }
    [Test] public void MigratingV2ClaimedDayThreeNeverReissuesPouchAndIsIdempotent()
    {
        var profile=store.Reload();string id=profile.ProfileId;
        for(int day=1;day<=7;day++)profile.WalletEvents.Add(new GuestWalletEvent{Id=GuestFirstWeek.Id(day),Kind=GuestWalletEventKind.FirstWeek,
            SourceId=GuestFirstWeek.PreviousApproval,TimestampUtc=first.AddDays(day-1).ToString("O"),MapId=day==7?"classic":null,
            Amounts=GuestFirstWeek.Amounts(day,GuestFirstWeek.PreviousApproval)});
        profile.Version=15;string payload=JsonUtility.ToJson(profile),digest;
        using(var sha=SHA256.Create())digest=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","");
        File.WriteAllText(Path.Combine(directory,"guest-profile.json"),JsonUtility.ToJson(new Envelope{Payload=payload,Sha256=digest}));
        profile=store.Reload();string migrated=JsonUtility.ToJson(profile);
        Assert.AreEqual(7,profile.FirstWeekClaimedDays);Assert.IsTrue(profile.OwnsFirstWeekPlayground);Assert.IsEmpty(profile.EconomyPouches);
        Assert.AreEqual(GuestFirstWeekStatus.AlreadyApplied,store.ClaimFirstWeek(null,id,3,first.AddDays(50)).Status);
        Assert.AreEqual(migrated,JsonUtility.ToJson(store.Reload()));
    }
}
