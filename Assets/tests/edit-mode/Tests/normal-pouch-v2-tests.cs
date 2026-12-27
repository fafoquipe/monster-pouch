using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

public sealed class NormalPouchV2Tests
{
    string directory;LocalGuestProfileStore store;MatchConfig characters;int matchSequence;
    readonly DateTime now=new DateTime(2026,11,24,18,0,0,DateTimeKind.Utc);
    string Primary=>Path.Combine(directory,"guest-profile.json");
    GuestPouchRoomConfiguration Table(int version=2)=>new GuestPouchRoomConfiguration{Version=version,
        BasicCharacterChanceBasisPoints=version==2?200:0,ApprovalId="basic-v2-test",ResourceTableId="resources-no-saturn",
        Resources=new[]{new GuestPouchResourceReward{Currency=PermanentCurrency.Earthcoins,Amount=20,Chances=10000}}};
    [SetUp] public void Setup()
    {
        matchSequence=0;
        directory=Path.Combine(Path.GetTempPath(),"NormalPouchV2Tests",Guid.NewGuid().ToString("N"));
#if ERONYA_OFFLINE_HARNESS
        characters=new MatchConfig{Units=GuestProgressionCatalogue.Worlds.SelectMany(w=>w.CharacterIds).Select(id=>new UnitDefinition{
            Id=id,IsMonster=new[]{"anuik","bugaloo","cael","kazuru","tauris","drayven","korran","serya","alveyr","popow","sepora"}.Contains(id),
            Tricks=Enumerable.Range(1,3).Select(i=>new TrickDefinition{Id=id+"-"+i}).ToArray()}).ToArray()};
#else
        characters=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
#endif
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);store.ChooseStarter(characters,"cael");
    }
    [TearDown] public void Cleanup()
    {
#if !ERONYA_OFFLINE_HARNESS
        UnityEngine.Object.DestroyImmediate(characters);
#endif
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"NormalPouchV2Tests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    GuestPouchRoomResult Acquire(int characterRoll=0,bool faction=false,int version=2)
    {
        int bigCalls=0;
        return store.RecordPouchVictoryCore(characters,Table(version),new GuestPouchVictoryRequest{MatchId="match-"+(++matchSequence),
            SourceModeId="bot",Completed=true,Won=true,CompletedUtc=now},now,max=>{
                if(max!=10000)return 0;
                int call=bigCalls++;return call==0?(faction?9999:0):call==2?characterRoll:0;
            });
    }
    void Wins(int count)
    {
        for(int i=0;i<count;i++)Assert.AreEqual(GuestTrophyResultStatus.Applied,store.RecordTrophyResult(new GuestTrophyResultRequest{
            MatchId=Guid.NewGuid().ToString("N"),OpponentId="opponent",SourceModeId="online",VerifiedDigest=new string('A',64),PlayerWins=3,OpponentWins=0}).Status);
    }
    [Test] public void BasicV2PublishesTwoPercentAndNoSecretOrderOrRolls()
    {
        var acquired=Acquire();Assert.AreEqual(GuestPouchRoomStatus.Granted,acquired.Status);
        var pouch=acquired.Profile.Pouches.Single();Assert.AreEqual(GuestPouchKind.Blue,pouch.Kind);Assert.AreEqual(2,pouch.Configuration.Version);
        var odds=GuestCaseOdds.ForSelected(store.Reload(),characters,pouch.Id);Assert.AreEqual(100m,odds.Rows.Sum(r=>r.Percentage));
        Assert.That(odds.CharacterPercentage,Is.EqualTo(2m).Within(.00000000000001m));
        var ids=odds.Rows.Where(r=>r.CharacterId!=null).Select(r=>r.CharacterId).ToArray();
        CollectionAssert.AreEqual(ids.OrderBy(id=>id,StringComparer.Ordinal),ids);Assert.IsFalse(ids.Any(store.Reload().OwnsCharacter));
        Assert.IsTrue(ids.All(id=>GuestProgressionCatalogue.GetWorld("naturalis").CharacterIds.Contains(id)));
        Assert.IsTrue(odds.Rows.Where(r=>r.CharacterId!=null).All(r=>r.Numerator==200&&r.Denominator==10000L*ids.Length));
        Assert.IsFalse(typeof(GuestCaseOddsSnapshot).GetProperties().Any(p=>p.Name.Contains("Roll")||p.Name.Contains("Order")));
        Assert.AreEqual(200,acquired.Snapshot.Slots[0].CharacterChanceBasisPoints);
    }
    [Test] public void TwoPercentBoundaryUsesPersistedRollAndCommitsThreeTricksOnce()
    {
        var win=Acquire(199);string id=win.VictoryReceipt.PouchId;
        var opened=store.OpenPouch(characters,Table(),id,"win",now);Assert.AreEqual(GuestPouchRewardKind.Character,opened.OpenReceipt.RewardKind);
        Assert.AreEqual(3,opened.Profile.GetOwnedAbilityIds(opened.OpenReceipt.CharacterId).Count);Assert.AreEqual(3,opened.OpenReceipt.RewardRulesVersion);
        string before=File.ReadAllText(Primary);Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,store.OpenPouch(characters,Table(),id,"retry-new-id",now).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));
        var miss=Acquire(200);var resources=store.OpenPouch(characters,Table(),miss.VictoryReceipt.PouchId,"miss",now);
        Assert.AreEqual(GuestPouchRewardKind.Resources,resources.OpenReceipt.RewardKind);
    }
    [Test] public void HistoricalBasicV1KeepsZeroCharacterOddsAndOriginalResourceTable()
    {
        var old=Acquire(0,false,1);var pouch=old.Profile.Pouches.Single();Assert.AreEqual(-1,pouch.CharacterRoll);Assert.IsEmpty(pouch.CharacterOrder);
        Assert.AreEqual(0,GuestCaseOdds.ForSelected(old.Profile,characters,pouch.Id).CharacterPercentage);
        var current=Table();current.Resources[0].Amount=999;current.BasicCharacterChanceBasisPoints=10000;
        var opened=store.OpenPouch(characters,current,pouch.Id,"old",now);Assert.AreEqual(GuestPouchRewardKind.Resources,opened.OpenReceipt.RewardKind);
        Assert.AreEqual(20,opened.OpenReceipt.Amounts.Single().Amount);Assert.AreEqual(1,store.Reload().Pouches.Single().Configuration.Version);
    }
    [Test] public void FactionVersionTwoStillUsesTwentyPercentAndHistoricalRuleTwo()
    {
        var win=Acquire(1999,true);var pouch=win.Profile.Pouches.Single();Assert.AreEqual(GuestPouchKind.Faction,pouch.Kind);
        Assert.That(GuestCaseOdds.ForSelected(win.Profile,characters,pouch.Id).CharacterPercentage,Is.EqualTo(20m).Within(.00000001m));
        var opened=store.OpenPouch(characters,Table(),pouch.Id,"faction",now);Assert.AreEqual(GuestPouchRewardKind.Character,opened.OpenReceipt.RewardKind);
        Assert.AreEqual(2,opened.OpenReceipt.RewardRulesVersion);
        var miss=Acquire(2000,true);Assert.AreEqual(GuestPouchRewardKind.Resources,store.OpenPouch(characters,Table(),miss.VictoryReceipt.PouchId,"faction-miss",now).OpenReceipt.RewardKind);
    }
    [Test] public void NoEligibleCharactersGivesOnlyResourcesAndDoesNotDuplicateCollection()
    {
        foreach(var id in GuestProgressionCatalogue.GetWorld("naturalis").CharacterIds.Where(id=>!store.Reload().OwnsCharacter(id)).ToArray())
            store.UnlockCharacter(characters,"owned-"+id,id,GuestUnlockSource.Tutorial);
        var acquired=Acquire();int count=acquired.Profile.GetOwnedCharacterIds().Count;
        var odds=GuestCaseOdds.ForSelected(acquired.Profile,characters,acquired.VictoryReceipt.PouchId);
        Assert.AreEqual(0,odds.CharacterPercentage);Assert.AreEqual(100,odds.Rows.Sum(r=>r.Percentage));
        var opened=store.OpenPouch(characters,Table(),acquired.VictoryReceipt.PouchId,"empty",now);
        Assert.AreEqual(GuestPouchRewardKind.Resources,opened.OpenReceipt.RewardKind);Assert.AreEqual(count,opened.Profile.GetOwnedCharacterIds().Count);
    }
    [Test] public void OwnershipChangesFilterOldPoolAndFutureFactionUnlockDoesNotRewriteIt()
    {
        var acquired=Acquire();var pouch=acquired.Profile.Pouches.Single();string order=string.Join(",",pouch.CharacterOrder);
        string first=pouch.CharacterOrder.First(id=>!acquired.Profile.OwnsCharacter(id));store.UnlockCharacter(characters,"external",first,GuestUnlockSource.Tutorial);
        Wins(10);Assert.IsTrue(GuestProgressionCatalogue.ReachedWorldIds(store.Reload()).Contains("aquarion"));
        var odds=GuestCaseOdds.ForSelected(store.Reload(),characters,pouch.Id);Assert.IsFalse(odds.Rows.Any(r=>r.CharacterId==first));
        Assert.IsFalse(odds.Rows.Any(r=>GuestProgressionCatalogue.GetWorld("aquarion").CharacterIds.Contains(r.CharacterId)));
        var opened=store.OpenPouch(characters,Table(),pouch.Id,"filter",now);Assert.AreNotEqual(first,opened.OpenReceipt.CharacterId);
        Assert.AreEqual(order,string.Join(",",store.Reload().Pouches.Single().CharacterOrder));
    }
    [Test] public void OpeningSaveFailureDoesNotRerollOrPartiallyGrant()
    {
        var acquired=Acquire();string id=acquired.VictoryReceipt.PouchId;string before=File.ReadAllText(Primary);
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.Throws<IOException>(()=>store.OpenPouch(characters,Table(),id,"io",now));
        Assert.AreEqual(before,File.ReadAllText(Primary));var opened=store.OpenPouch(characters,Table(),id,"io",now);
        Assert.AreEqual(GuestPouchRewardKind.Character,opened.OpenReceipt.RewardKind);Assert.AreEqual(3,opened.Profile.GetOwnedAbilityIds(opened.OpenReceipt.CharacterId).Count);
    }
    [Test] public void RetriedAcquisitionKeepsExactlyTheCommittedPoolAndRollsWithoutCallingRandom()
    {
        var acquired=Acquire(199);string before=File.ReadAllText(Primary);
        var request=new GuestPouchVictoryRequest{MatchId=acquired.VictoryReceipt.MatchId,SourceModeId="bot",Completed=true,Won=true,CompletedUtc=now};
        var replay=store.RecordPouchVictoryCore(characters,Table(),request,now,_=>throw new InvalidOperationException("A retry cannot reroll."));
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied,replay.Status);Assert.AreEqual(before,File.ReadAllText(Primary));
        Assert.AreEqual(acquired.VictoryReceipt.PouchId,replay.VictoryReceipt.PouchId);
    }
    [Test] public void TrophyRoadBasicV2HasTwoPercentAndV1BasicRemainsResources()
    {
        Wins(2);var milestone=GuestProgressionCatalogue.Milestones.First(m=>m.RequiredTrophies==50);
        var claimed=store.ClaimProgressionMilestoneCore(characters,Table(),milestone.Id,now,_=>0);
        Assert.AreEqual(GuestProgressionStatus.Claimed,claimed.Status);var odds=GuestCaseOdds.ForSelected(claimed.Profile,characters,claimed.ClaimReceipt.PouchId);
        Assert.That(odds.CharacterPercentage,Is.EqualTo(2m).Within(.00000001m));Assert.AreEqual(100,odds.Rows.Sum(r=>r.Percentage));
        var opened=store.OpenProgressionPouch(characters,Table(),claimed.ClaimReceipt.PouchId,now);
        Assert.AreEqual(GuestPouchRewardKind.Character,opened.OpenReceipt.RewardKind);Assert.AreEqual(3,opened.Profile.GetOwnedAbilityIds(opened.OpenReceipt.CharacterId).Count);
        string before=File.ReadAllText(Primary);store.OpenProgressionPouch(characters,Table(),claimed.ClaimReceipt.PouchId,now);Assert.AreEqual(before,File.ReadAllText(Primary));
        Wins(5);var oldMilestone=GuestProgressionCatalogue.Milestones.First(m=>m.RequiredTrophies==200);
        var old=store.ClaimProgressionMilestoneCore(characters,Table(1),oldMilestone.Id,now,_=>0);
        Assert.AreEqual(0,GuestCaseOdds.ForSelected(old.Profile,characters,old.ClaimReceipt.PouchId).CharacterPercentage);
        Assert.AreEqual(GuestPouchRewardKind.Resources,store.OpenProgressionPouch(characters,Table(),old.ClaimReceipt.PouchId,now).OpenReceipt.RewardKind);
    }
    [Test] public void QuickTutorialOddsAreGuaranteedCharacterPlusIndependentResourceAndReceiptUsesCharacter()
    {
        store.CompleteTutorialModule(GuestTutorialModules.FirstContact);store.CompleteTutorialModule(GuestTutorialModules.SimpleCombat);
        var claimed=store.ClaimTutorialPouchCore(characters,Table(),_=>0);var pouch=claimed.TutorialPouches.Single();
        var odds=GuestCaseOdds.ForSelected(claimed,characters,pouch.Id);Assert.AreEqual(100,odds.CharacterPercentage);
        Assert.AreEqual(100,odds.Rows.Sum(r=>r.Percentage));Assert.AreEqual(100,odds.AdditionalResourceOdds.Sum(r=>r.Percentage));
        var opened=store.OpenTutorialPouch(characters);var receipt=GuestCaseOdds.ForSelected(opened,characters,pouch.Id);
        Assert.IsTrue(receipt.IsOpened);Assert.AreEqual(GuestPouchRewardKind.Character,receipt.ReceiptKind);
        Assert.AreEqual(opened.TutorialPouches.Single().CharacterId,receipt.CharacterId);Assert.AreEqual(3,opened.GetOwnedAbilityIds(receipt.CharacterId).Count);
        Assert.AreEqual(20,receipt.AdditionalResourceOdds.Single().Amount);
    }
    [Test] public void HistoricalTutorialOddsStayResourcesAndVersionTwoCannotMintFreeSaturn()
    {
        var profile=new LocalGuestProfile();
        profile.TutorialPouches.Add(new GuestTutorialPouch{Id="old-tutorial",Configuration=Table(1)});
        var odds=GuestCaseOdds.ForSelected(profile,characters,"old-tutorial");Assert.AreEqual(0,odds.CharacterPercentage);Assert.AreEqual(100,odds.Rows.Sum(r=>r.Percentage));
        Assert.IsEmpty(odds.AdditionalResourceOdds);var invalid=Table();invalid.Resources[0].Currency=PermanentCurrency.Saturncoins;
        Assert.Throws<ArgumentException>(()=>invalid.Validate());var old=Table(1);old.Resources[0].Currency=PermanentCurrency.Saturncoins;Assert.DoesNotThrow(()=>old.Validate());
    }
}
