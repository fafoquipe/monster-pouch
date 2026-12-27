using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class GuestDailyGiftTests
{
    string directory,id;LocalGuestProfileStore store;MatchConfig catalogue;
    readonly DateTime start=new DateTime(2026,11,1,23,59,0,DateTimeKind.Utc);
    DateTime Day7=>start.AddDays(6);
    string Primary=>Path.Combine(directory,"guest-profile.json");
    GuestPouchRoomConfiguration Table()=>new GuestPouchRoomConfiguration{Version=3,BasicCharacterChanceBasisPoints=200,
        ApprovalId="daily-approved-test",ResourceTableId="existing-resource-table",Resources=new[]{
            new GuestPouchResourceReward{Currency=PermanentCurrency.Earthcoins,Amount=20,Chances=6000},
            new GuestPouchResourceReward{Currency=PermanentCurrency.Suncoins,Amount=20,Chances=4000}}};
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"MPDailyGiftTests",Guid.NewGuid().ToString("N"));
#if ERONYA_OFFLINE_HARNESS
        catalogue=new MatchConfig{Units=GuestProgressionCatalogue.Worlds.SelectMany(w=>w.CharacterIds).Select(character=>new UnitDefinition{
            Id=character,IsMonster=new[]{"anuik","bugaloo","cael","kazuru","tauris","drayven","korran","serya","alveyr","popow","sepora"}.Contains(character),
            Tricks=Enumerable.Range(1,3).Select(i=>new TrickDefinition{Id=character+"-"+i}).ToArray()}).ToArray()};
#else
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
#endif
        store=new LocalGuestProfileStore(directory);id=store.OpenOrCreate(false).ProfileId;
        Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(catalogue,"cael"));
    }
    [TearDown] public void Cleanup()
    {
#if !ERONYA_OFFLINE_HARNESS
        UnityEngine.Object.DestroyImmediate(catalogue);
#endif
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MPDailyGiftTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    void Week(){for(int day=1;day<=7;day++)Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(id,day,start.AddDays(day-1)).Status);}
    GuestDailyGiftResult Claim(int ordinal,DateTime utc,int characterRoll=400,int worldIndex=0,int resourceRoll=0)
    {
        int bigCalls=0;
        return store.ClaimDailyGiftCore(catalogue,Table(),id,ordinal,utc,max=>max==10000?
            (bigCalls++==0?characterRoll:bigCalls==2?resourceRoll:0):max<=5?Math.Min(max-1,worldIndex):0);
    }
    static JObject Payload(LocalGuestProfile profile)
    {
        using(var reader=new JsonTextReader(new StringReader(JsonUtility.ToJson(profile))){DateParseHandling=DateParseHandling.None})return JObject.Load(reader);
    }
    static void WriteProfile(string path,LocalGuestProfile profile,bool version14=false)
    {
        var payload=Payload(profile);
        if(version14){payload["Version"]=14;payload.Remove("DailyGiftReceipts");}
        WritePayload(path,payload);
    }
    static void WritePayload(string path,JObject payload)
    {
        string text=payload.ToString(Formatting.None),hash;
        using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text))).Replace("-","");
        File.WriteAllText(path,new JObject{{"Version",1},{"Payload",text},{"Sha256",hash}}.ToString(Formatting.None));
    }
    void Wins(int count)
    {
        for(int i=0;i<count;i++)Assert.AreEqual(GuestTrophyResultStatus.Applied,store.RecordTrophyResult(new GuestTrophyResultRequest{
            MatchId=Guid.NewGuid().ToString("N"),OpponentId="opponent",SourceModeId="online",VerifiedDigest=new string('A',64),PlayerWins=3,OpponentWins=0}).Status);
    }
    [Test] public void OldPartialWeekKeepsExactReceiptsAndNextDayUsesNewTable()
    {
        var profile=store.Reload();
        for(int day=1;day<=3;day++)profile.WalletEvents.Add(new GuestWalletEvent{Id=GuestFirstWeek.Id(day),SourceId=GuestFirstWeek.LegacyApproval,
            Kind=GuestWalletEventKind.FirstWeek,TimestampUtc=start.AddDays(day-1).ToString("O"),Amounts=GuestFirstWeek.Amounts(day,GuestFirstWeek.LegacyApproval)});
        var exact=profile.WalletEvents.Select(e=>JsonUtility.ToJson(e)).ToArray();WriteProfile(Primary,profile,true);
        store=new LocalGuestProfileStore(directory);Assert.AreEqual(LocalGuestProfile.CurrentVersion,store.Reload().Version);
        Assert.AreEqual(GuestFirstWeekStatus.AlreadyApplied,store.ClaimFirstWeek(id,3,start.AddDays(20)).Status);
        Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(id,4,start.AddDays(20)).Status);
        CollectionAssert.AreEqual(exact,store.Reload().WalletEvents.Take(exact.Length).Select(e=>JsonUtility.ToJson(e)));
        Assert.AreEqual(GuestFirstWeek.Approval,store.Reload().WalletEvents.Last().SourceId);
        Assert.AreEqual(1700,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(200,store.Reload().FreeBalance(PermanentCurrency.Suncoins));
    }
    [Test] public void CompletedOldWeekMigratesWithoutRecreditAndWaitsAfterDaySeven()
    {
        Week();var profile=store.Reload();
        for(int n=0;n<7;n++){var receipt=profile.WalletEvents.Single(e=>e.Id==GuestFirstWeek.Id(n+1));receipt.SourceId=GuestFirstWeek.LegacyApproval;receipt.Amounts=GuestFirstWeek.Amounts(n+1,GuestFirstWeek.LegacyApproval);}
        string old=JsonUtility.ToJson(profile.WalletEvents.Last());WriteProfile(Primary,profile,true);
        Assert.IsFalse(store.Reload().CanClaimDailyGift(Day7));Assert.AreEqual(GuestDailyGiftStatus.WaitForNextDay,Claim(1,Day7).Status);
        Assert.AreEqual(350,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(GuestDailyGiftStatus.Claimed,Claim(1,Day7.AddMinutes(1)).Status);
        Assert.AreEqual(old,JsonUtility.ToJson(store.Reload().WalletEvents.Single(e=>e.Id==GuestFirstWeek.Id(7))));
        Assert.IsTrue(store.Reload().OwnsFirstWeekPlayground);
    }
    [Test] public void UnfinishedWeekCannotClaimAndDoesNotUseRandomness()
    {
        var result=store.ClaimDailyGiftCore(catalogue,Table(),id,1,start,_=>throw new Exception("No roll before eligibility."));
        Assert.AreEqual(GuestDailyGiftStatus.FirstWeekRequired,result.Status);Assert.IsFalse(store.Reload().CanClaimDailyGift(start));
    }
    [Test] public void UtcMidnightMissedDaysAndOldCallbacksCannotAccumulateOrSkip()
    {
        Week();Assert.AreEqual(GuestDailyGiftStatus.WaitForNextDay,Claim(1,Day7.AddSeconds(30)).Status);
        var first=Claim(1,Day7.AddMinutes(1));Assert.AreEqual(GuestDailyGiftStatus.Claimed,first.Status);
        Assert.AreEqual(GuestDailyGiftStatus.WaitForNextDay,Claim(2,Day7.AddMinutes(2)).Status);
        Assert.AreEqual(GuestDailyGiftStatus.ClockRollback,Claim(2,Day7.AddDays(-1)).Status);
        Assert.AreEqual(GuestDailyGiftStatus.Conflict,Claim(3,Day7.AddDays(20)).Status);
        Assert.AreEqual(GuestDailyGiftStatus.AlreadyApplied,Claim(1,Day7.AddDays(20)).Status);
        Assert.AreEqual(GuestDailyGiftStatus.Claimed,Claim(2,Day7.AddDays(99)).Status);
        Assert.AreEqual(GuestDailyGiftStatus.WaitForNextDay,Claim(3,Day7.AddDays(99)).Status);
        Assert.AreEqual(2,store.Reload().DailyGiftClaimedCount);
        Assert.AreEqual(GuestDailyGiftStatus.InvalidRequest,Claim(3,DateTime.SpecifyKind(Day7,DateTimeKind.Local)).Status);
    }
    [Test] public void ReachedFactionsAloneAreEligibleAndLaterUnlocksDoNotRewritePrize()
    {
        Week();var first=Claim(1,Day7.AddDays(1),400,4);Assert.AreEqual("naturalis",first.Pouch.WorldId);
        string snapshot=JsonUtility.ToJson(first.Pouch);Wins(10);
        CollectionAssert.Contains(GuestProgressionCatalogue.ReachedWorldIds(store.Reload()),"aquarion");
        var second=Claim(2,Day7.AddDays(2),400,1);Assert.AreEqual("aquarion",second.Pouch.WorldId);
        Assert.IsTrue(second.Pouch.CharacterOrder.All(GuestProgressionCatalogue.GetWorld("aquarion").CharacterIds.Contains));
        Assert.AreEqual(snapshot,JsonUtility.ToJson(store.OpenDailyGift(id,first.Pouch.Id).Pouch));
    }
    [Test] public void FourPercentBoundaryAndExistingResourceTableAreExact()
    {
        Week();var character=Claim(1,Day7.AddDays(1),399);
        Assert.AreEqual(GuestPouchRewardKind.Character,character.OpenReceipt.RewardKind);
        Assert.IsTrue(character.Profile.OwnsCharacter(character.OpenReceipt.CharacterId));
        Assert.AreEqual(3,character.Profile.GetOwnedAbilityIds(character.OpenReceipt.CharacterId).Count);
        var resource=Claim(2,Day7.AddDays(2),400,0,6000);
        Assert.AreEqual(GuestPouchRewardKind.Resources,resource.OpenReceipt.RewardKind);
        Assert.AreEqual(PermanentCurrency.Suncoins,resource.OpenReceipt.Amounts.Single().Currency);Assert.AreEqual(20,resource.OpenReceipt.Amounts.Single().Amount);
        Assert.AreEqual(400,GuestProgressionCatalogue.FactionCharacterChance(resource.Pouch.Configuration));
    }
    [Test] public void CompleteFactionUsesResourceFallbackWithoutDuplicateCharacter()
    {
        Week();foreach(var character in GuestProgressionCatalogue.GetWorld("naturalis").CharacterIds.Where(c=>!store.Reload().OwnsCharacter(c)).ToArray())
            Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,store.UnlockCharacter(catalogue,"owned-"+character,character,GuestUnlockSource.Tutorial));
        int count=store.Reload().GetOwnedCharacterIds().Count;var result=Claim(1,Day7.AddDays(1),0);
        Assert.AreEqual(GuestPouchRewardKind.Resources,result.OpenReceipt.RewardKind);Assert.AreEqual(count,result.Profile.GetOwnedCharacterIds().Count);
    }
    [Test] public void LegacyAccountsKeepAllCatalogueAccessAndReceiveResourcesAfterWeek()
    {
        store=new LocalGuestProfileStore(Path.Combine(directory,"legacy"));id=store.OpenOrCreate(true).ProfileId;Week();
        Assert.IsTrue(store.Reload().CanClaimDailyGift(Day7.AddDays(1)));var result=Claim(1,Day7.AddDays(1),0);
        Assert.AreEqual(GuestDailyGiftStatus.Claimed,result.Status);Assert.AreEqual(GuestPouchRewardKind.Resources,result.OpenReceipt.RewardKind);
        Assert.AreEqual(GuestCollectionMode.Legacy,result.Profile.CollectionMode);Assert.IsEmpty(result.Profile.CharacterUnlocks);
        Assert.IsTrue(result.Profile.HasLegacyAccess);Assert.IsNull(result.Profile.Starter);
    }
    [Test] public void IdentitySwitchAndFutureOrdinalNeverMutateAnotherProfile()
    {
        Week();string bytes=File.ReadAllText(Primary);
        Assert.AreEqual(GuestDailyGiftStatus.Conflict,store.ClaimDailyGift(catalogue,Table(),Guid.NewGuid().ToString("N"),1,Day7.AddDays(1)).Status);
        Assert.AreEqual(GuestDailyGiftStatus.Conflict,Claim(2,Day7.AddDays(1)).Status);Assert.AreEqual(bytes,File.ReadAllText(Primary));
        var first=Claim(1,Day7.AddDays(1));Assert.AreEqual(GuestDailyGiftStatus.Conflict,store.OpenDailyGift(Guid.NewGuid().ToString("N"),first.Pouch.Id).Status);
    }
    [Test] public void ReloadReplayAndOpeningReadTheSamePrizeWithoutTablesClockOrRandomness()
    {
        Week();var first=Claim(1,Day7.AddDays(1),0);string bytes=File.ReadAllText(Primary),receipt=JsonUtility.ToJson(first.OpenReceipt);
        store=new LocalGuestProfileStore(directory);
        var replay=store.ClaimDailyGiftCore(null,null,id,1,Day7.AddDays(100),_=>throw new Exception("Replay rerolled."));
        Assert.AreEqual(GuestDailyGiftStatus.AlreadyApplied,replay.Status);Assert.AreEqual(receipt,JsonUtility.ToJson(replay.OpenReceipt));
        Assert.AreEqual(receipt,JsonUtility.ToJson(store.Reload().LastDailyGift.OpenReceipt));
        Assert.AreEqual(receipt,JsonUtility.ToJson(store.OpenDailyGift(id,first.Pouch.Id).OpenReceipt));Assert.AreEqual(bytes,File.ReadAllText(Primary));
    }
    [Test] public void IoFailurePublishesNoPrizeAndRetryThenReplayGrantExactlyOnce()
    {
        Week();string before=File.ReadAllText(Primary);long earth=store.Reload().FreeBalance(PermanentCurrency.Earthcoins);
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))Assert.Throws<IOException>(()=>Claim(1,Day7.AddDays(1)));
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(0,store.Reload().DailyGiftClaimedCount);
        var saved=Claim(1,Day7.AddDays(1));Assert.AreEqual(GuestDailyGiftStatus.Claimed,saved.Status);
        using(new FileStream(Path.Combine(directory,"guest-profile.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
            Assert.Throws<IOException>(()=>store.OpenDailyGift(id,saved.Pouch.Id));
        Assert.AreEqual(GuestDailyGiftStatus.AlreadyApplied,store.OpenDailyGift(id,saved.Pouch.Id).Status);
        Assert.AreEqual(GuestDailyGiftStatus.AlreadyApplied,Claim(1,Day7.AddDays(1)).Status);
        Assert.AreEqual(earth+20,store.Reload().FreeBalance(PermanentCurrency.Earthcoins));Assert.AreEqual(1,store.Reload().DailyGiftClaimedCount);
    }
    [Test] public void CorruptionFallsBackReadOnlyAndCannotLoseThenRegrantLastPrize()
    {
        Week();var saved=Claim(1,Day7.AddDays(1));File.WriteAllText(Primary,"broken");
        Assert.AreEqual(GuestDailyGiftStatus.RecoveryRequired,Claim(1,Day7.AddDays(2)).Status);
        Assert.AreEqual(GuestDailyGiftStatus.RecoveryRequired,store.OpenDailyGift(id,saved.Pouch.Id).Status);
        Assert.AreEqual("broken",File.ReadAllText(Primary));File.WriteAllText(Path.Combine(directory,"guest-profile.backup.json"),"broken too");
        Assert.That(()=>Claim(1,Day7.AddDays(2)),Throws.TypeOf<InvalidDataException>().Or.TypeOf<ArgumentException>());
        Assert.AreEqual("broken",File.ReadAllText(Primary));
    }
    [Test] public void CorruptOrMissingDailyCollectionsAndForgedEconomicReceiptsAreRejected()
    {
        Week();Claim(1,Day7.AddDays(1));var profile=store.Reload();profile.LastDailyGift.Pouch.WorldId="volkanar";Assert.Throws<InvalidDataException>(profile.Validate);
        profile=store.Reload();profile.LastDailyGift.OpenReceipt.Amounts[0].Amount++;Assert.Throws<InvalidDataException>(profile.Validate);
        profile=store.Reload();profile.LastDailyGift.Ordinal=2;Assert.Throws<InvalidDataException>(profile.Validate);
        profile=store.Reload();profile.LastDailyGift.Pouch.CharacterRoll=-1;Assert.Throws<InvalidDataException>(profile.Validate);
        var payload=Payload(store.Reload());payload.Remove("DailyGiftReceipts");WritePayload(Primary,payload);
        File.Delete(Path.Combine(directory,"guest-profile.backup.json"));Assert.Throws<InvalidDataException>(()=>store.Reload());
    }
    [Test] public void DailyNamespaceCannotBeMintedByFreeCreditApi()
    {
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.CreditFreeCurrency(GuestDailyGifts.Id(1),"other",PermanentCurrency.Earthcoins,1).Status);
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.CreditFreeCurrency("other",GuestDailyGifts.Approval,PermanentCurrency.Earthcoins,1).Status);
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.CreditFreeCurrency("other",GuestFirstWeek.LegacyApproval,PermanentCurrency.Earthcoins,1).Status);
    }
    [Test] public void AllFiveMatchSlotsStayIntactAndCannotBlockDailyGift()
    {
        Week();var utc=Day7.AddDays(1);
        for(int n=0;n<5;n++)Assert.AreEqual(GuestPouchRoomStatus.Granted,store.RecordPouchVictory(catalogue,Table(),new GuestPouchVictoryRequest{
            MatchId="match-"+n,SourceModeId="bot",Completed=true,Won=true,CompletedUtc=utc},utc).Status);
        var slots=store.Reload().PouchRoomActiveIds.ToArray();var result=Claim(1,utc);
        Assert.AreEqual(GuestDailyGiftStatus.Claimed,result.Status);CollectionAssert.AreEqual(slots,result.Profile.PouchRoomActiveIds);
        Assert.AreEqual(5,result.Profile.Pouches.Count);Assert.AreEqual(1,result.Profile.DailyGiftReceipts.Count);
    }
}
