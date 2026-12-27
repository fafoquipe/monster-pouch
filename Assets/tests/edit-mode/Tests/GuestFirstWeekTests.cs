using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;

public sealed class GuestFirstWeekTests
{
    string directory,id;
    LocalGuestProfileStore store;
    readonly DateTime start=new DateTime(2026,11,1,23,59,0,DateTimeKind.Utc);
    string Primary=>Path.Combine(directory,"guest-profile.json");
    [SetUp] public void Setup() {
        directory=Path.Combine(Path.GetTempPath(),"MPFirstWeekTests",Guid.NewGuid().ToString("N"));
        store=new LocalGuestProfileStore(directory);id=store.OpenOrCreate(true).ProfileId;
    }
    [TearDown] public void Cleanup() {
        string target=Path.GetFullPath(directory),root=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MPFirstWeekTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(target.StartsWith(root,StringComparison.OrdinalIgnoreCase));if(Directory.Exists(target))Directory.Delete(target,true);
    }
    GuestFirstWeekResult Claim(int day,DateTime utc)=>store.ClaimFirstWeek(id,day,utc);
    [Test] public void DoubleClickReopenAndMidnightRetryUseTheSameReceipt() {
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,Claim(1,start).Status);
        string bytes=File.ReadAllText(Primary);
        Assert.AreEqual(GuestFirstWeekStatus.AlreadyApplied,Claim(1,start).Status);
        store=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestFirstWeekStatus.AlreadyApplied,Claim(1,start.AddDays(8)).Status);
        Assert.AreEqual(bytes,File.ReadAllText(Primary));Assert.AreEqual(1,store.Reload().FirstWeekClaimedDays);
        Assert.AreEqual(500,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
    }
    [Test] public void CalendarMidnightAllowsExactlyTheNextOneAndRejectsClockRollback() {
        Claim(1,start);
        Assert.AreEqual(GuestFirstWeekStatus.WaitForNextDay,Claim(2,start.AddSeconds(30)).Status);
        Assert.AreEqual(GuestFirstWeekStatus.WaitForNextDay,Claim(2,start.AddDays(-1)).Status);
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,Claim(2,start.AddMinutes(1)).Status);
        Assert.AreEqual(GuestFirstWeekStatus.WaitForNextDay,Claim(3,start.AddMinutes(2)).Status);
    }
    [Test] public void OmittedDaysNeverSkipRewardsOrAccumulateMultipleClaims() {
        string bytes=File.ReadAllText(Primary);
        Assert.IsTrue(store.Reload().CanClaimFirstWeek(start.AddDays(20)));
        Assert.AreEqual(bytes,File.ReadAllText(Primary));
        Assert.AreEqual(GuestFirstWeekStatus.Conflict,Claim(7,start.AddDays(20)).Status);
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,Claim(1,start.AddDays(20)).Status);
        Assert.AreEqual(GuestFirstWeekStatus.WaitForNextDay,Claim(2,start.AddDays(20)).Status);
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,Claim(2,start.AddDays(99)).Status);
        Assert.AreEqual(2,store.Reload().FirstWeekClaimedDays);
    }
    [Test] public void SevenClaimsGiveExactBalancesMapAndLeaveFirstWeek() {
        Assert.IsFalse(store.Reload().OwnsFirstWeekPlayground);
        for(int day=1;day<=7;day++) {
            Assert.AreEqual(GuestFirstWeekStatus.Claimed,Claim(day,start.AddDays(day)).Status);
            Assert.AreEqual(day==7,store.Reload().OwnsFirstWeekPlayground);
        }
        var profile=store.Reload();Assert.AreEqual(3000,profile.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(3000,profile.FreeBalance(PermanentCurrency.Suncoins));Assert.AreEqual(5,profile.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsFalse(profile.CanClaimFirstWeek(start.AddDays(100)));
        Assert.AreEqual(GuestFirstWeekStatus.InvalidRequest,Claim(8,start.AddDays(100)).Status);
        Assert.AreEqual(GuestFirstWeekStatus.AlreadyApplied,Claim(7,start.AddDays(100)).Status);
        Assert.AreEqual(7,store.Reload().FirstWeekClaimedDays);
        Assert.AreEqual(0,profile.Pouches.Count); // D3 direct resources never use a room slot.
    }
    [Test] public void WrongProfileAndMissingIdentityNeverAward() {
        Assert.AreEqual(GuestFirstWeekStatus.Conflict,store.ClaimFirstWeek(Guid.NewGuid().ToString("N"),1,start).Status);
        var second=new LocalGuestProfileStore(Path.Combine(directory,"second"));var other=second.OpenOrCreate(true);
        Assert.AreEqual(0,other.FirstWeekClaimedDays);Claim(1,start);
        Assert.AreEqual(0,second.Reload().FirstWeekClaimedDays);
        Assert.AreEqual(GuestFirstWeekStatus.Conflict,second.ClaimFirstWeek(id,1,start).Status);
    }
    [Test] public void LegacyReceiptsAndBalancesRemainExactAndCannotImpersonateThePath() {
        Assert.AreEqual(GuestVendingStatus.Committed,store.CreditFreeCurrency("daily-gift:2026-10-01","daily-gift:legacy",PermanentCurrency.Earthcoins,27).Status);
        var old=store.Reload().WalletEvents.Single();string json=UnityEngine.JsonUtility.ToJson(old);
        Claim(1,start);Assert.AreEqual(527,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(json,UnityEngine.JsonUtility.ToJson(store.Reload().WalletEvents.First()));
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.CreditFreeCurrency(GuestFirstWeek.Id(2),"test",PermanentCurrency.Suncoins,100).Status);
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.CreditFreeCurrency("test",GuestFirstWeek.Approval,PermanentCurrency.Suncoins,100).Status);
    }
    [Test] public void CorruptionAndRecoveryNeverProduceNewRewards() {
        Claim(1,start);File.WriteAllText(Primary,"broken");
        Assert.AreEqual(GuestFirstWeekStatus.RecoveryRequired,Claim(2,start.AddDays(1)).Status);
        Assert.AreEqual("broken",File.ReadAllText(Primary));
        File.WriteAllText(Path.Combine(directory,"guest-profile.backup.json"),"also broken");
        Assert.That(()=>Claim(1,start),Throws.TypeOf<InvalidDataException>().Or.TypeOf<ArgumentException>());
        Assert.AreEqual("broken",File.ReadAllText(Primary));
        Assert.AreEqual("also broken",File.ReadAllText(Path.Combine(directory,"guest-profile.backup.json")));
        // A newly opened store must also refuse rather than minting a new profile or gift.
        store=new LocalGuestProfileStore(directory);
        Assert.That(()=>Claim(1,start),Throws.TypeOf<InvalidDataException>().Or.TypeOf<ArgumentException>());
        Assert.AreEqual("broken",File.ReadAllText(Primary));
    }
    [Test] public void LockedStorageFailsThenRetriesOnceWithoutChangingOtherData() {
        using(var held=new FileStream(Path.Combine(directory,"guest-profile.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            Assert.Throws<IOException>(()=>Claim(1,start));
        Assert.AreEqual(0,store.Reload().FirstWeekClaimedDays);
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,Claim(1,start).Status);
        Assert.AreEqual(GuestFirstWeekStatus.AlreadyApplied,Claim(1,start).Status);
    }
    [Test] public void ForgedAmountsSequenceMetadataAndDatesFailValidation() {
        Claim(1,start);var profile=store.Reload();profile.WalletEvents.Last().Amounts[0].Amount=101;
        Assert.Throws<InvalidDataException>(profile.Validate);
        profile=store.Reload();profile.WalletEvents.Last().Id=GuestFirstWeek.Id(2);Assert.Throws<InvalidDataException>(profile.Validate);
        profile=store.Reload();profile.WalletEvents.Last().MapId="classic";Assert.Throws<InvalidDataException>(profile.Validate);
        Claim(2,start.AddDays(1));profile=store.Reload();profile.WalletEvents.Last().TimestampUtc=profile.WalletEvents.First().TimestampUtc;
        Assert.Throws<InvalidDataException>(profile.Validate);
    }
    [Test] public void LegacyDailyGiftFileStaysUntouchedByNewPath() {
        var gifts=new LocalDailyGiftStore(Path.Combine(directory,"DailyGifts"));
        var table=new DailyGiftTable{Id="legacy",Rewards=new[]{new DailyGiftReward{Currency=DailyGiftCurrency.Earthkens,Amount=11,Chances=10000}}};
        Assert.AreEqual(LocalDailyGiftStore.ClaimResult.Claimed,gifts.Claim(id,start,table,out _));
        string file=Path.Combine(directory,"DailyGifts",id+".json"),bytes=File.ReadAllText(file);
        Claim(1,start.AddDays(1));Assert.AreEqual(bytes,File.ReadAllText(file));Assert.AreEqual(1,gifts.Read(id).Receipts.Count);
    }
    [Test] public void ResourceCaseClaimsAndRetriesWithAllFiveRoomSlotsOccupied() {
        var catalogue=UnityEngine.Resources.Load<MonsterPouch.Gameplay.Match.MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try {
            var full=new LocalGuestProfileStore(Path.Combine(directory,"full"));var profile=full.OpenOrCreate(false);
            string fullId=profile.ProfileId;
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,full.ChooseStarter(catalogue,StarterRoster.QuickMonsters[0]));
            // Exercise the same current economy configuration as the actual pouch room.
            // Historical pre-v4 faction membership is immutable and is not today's catalogue.
            var config=GuestEconomyConfig.LoadDefault().CreatePouchConfiguration("general");
            DateTime now=start.AddDays(2);
            for(int n=0;n<5;n++)Assert.AreEqual(GuestPouchRoomStatus.Granted,full.RecordPouchVictory(catalogue,config,new GuestPouchVictoryRequest{MatchId="full-slot-"+n,SourceModeId="bot",Completed=true,Won=true,CompletedUtc=now},now).Status);
            Assert.AreEqual(5,full.Reload().Pouches.Count);
            Assert.AreEqual(GuestFirstWeekStatus.Claimed,full.ClaimFirstWeek(fullId,1,start).Status);
            Assert.AreEqual(GuestFirstWeekStatus.Claimed,full.ClaimFirstWeek(fullId,2,start.AddDays(1)).Status);
            long earth=full.Reload().FreeBalance(PermanentCurrency.Earthcoins),sun=full.Reload().FreeBalance(PermanentCurrency.Suncoins);
            Assert.AreEqual(GuestFirstWeekStatus.Claimed,full.ClaimFirstWeek(fullId,3,now).Status);
            Assert.AreEqual(GuestFirstWeekStatus.AlreadyApplied,full.ClaimFirstWeek(fullId,3,now.AddDays(1)).Status);
            Assert.AreEqual(earth+1000,full.Reload().FreeBalance(PermanentCurrency.Earthcoins));
            Assert.AreEqual(sun+1000,full.Reload().FreeBalance(PermanentCurrency.Suncoins));Assert.AreEqual(5,full.Reload().Pouches.Count);
        } finally {UnityEngine.Object.DestroyImmediate(catalogue);}
    }
}
