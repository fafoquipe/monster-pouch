using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

public sealed class GuestMatchVictoryRewardTests
{
#if !ERONYA_BOT_BETA
    [Test] public void LegacyMikoWaitsForABotVictoryAndKeepsTheOldInventoryUnchanged()
    {
        var before=store.OpenOrCreate(true);
        Assert.False(before.CanPlayMiko());
        var practice=Request(before,"challenge-practice");
        practice.TrophyPolicyId=GuestTrophyLadder.BotPolicyId;
        store.QueueMatchVictory(practice);
        store.RetryMatchVictoryRewards(before.ProfileId);
        Assert.False(store.Reload().CanPlayMiko(),"A challenge also pays a wallet reward but is not a bot win");
        var win=Request(before,"bot");
        win.TrophyPolicyId=GuestTrophyLadder.BotPolicyId;
        store.QueueMatchVictory(win);
        Assert.False(store.Reload().CanPlayMiko());
        store.RetryMatchVictoryRewards(before.ProfileId);
        var saved=new LocalGuestProfileStore(directory).Reload();
        Assert.True(saved.CanPlayMiko());
        Assert.AreEqual(GuestCollectionMode.Legacy,saved.CollectionMode);
        Assert.AreEqual(0,saved.CharacterUnlocks.Count);
        Assert.AreEqual(0,saved.AbilityUnlocks.Count);
        AssertBalances(before,saved,40);
    }
    [TestCase("bot",true)] [TestCase("challenge-practice",false)]
    public void MikoOnlyFromCompleteBotVictoryAndOnlyOnceAcrossReloads(string mode, bool earn)
    {
        var config=Resources.Load<MonsterPouch.Gameplay.Match.MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        try
        {
            var initial=store.OpenOrCreate(false);
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(config,"cael"));
            var before=store.EnsureOwnedCharacterTricks(config);
            Assert.False(before.OwnsCharacter("miko"));
            var win=Request(before,mode);win.TrophyPolicyId=GuestTrophyLadder.BotPolicyId;
            var loss=Request(before,mode);loss.PlayerWins=1;loss.OpponentWins=3;loss.TrophyPolicyId=win.TrophyPolicyId;
            var partial=Request(before,mode);partial.PlayerWins=2;partial.TrophyPolicyId=win.TrophyPolicyId;
            store.QueueMatchVictory(loss);store.QueueMatchVictory(partial);
            store.RetryMatchVictoryRewards(initial.ProfileId,config);
            Assert.False(store.Reload().OwnsCharacter("miko"));
            Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(win).Status);
            Assert.False(store.Reload().OwnsCharacter("miko"));
            var fresh=new LocalGuestProfileStore(directory);
            Assert.AreEqual(GuestVendingStatus.Committed,fresh.RetryMatchVictoryRewards(initial.ProfileId,config).Status);
            var saved=fresh.Reload();
            Assert.AreEqual(earn,saved.OwnsCharacter("miko"));AssertBalances(before,saved,20);
            foreach(var trick in config.Get("miko").Tricks)Assert.AreEqual(earn,saved.OwnsAbility("miko",trick.Id));
            fresh.QueueMatchVictory(win);fresh.RetryMatchVictoryRewards(initial.ProfileId,config);
            var next=Request(saved,mode);next.TrophyPolicyId=win.TrophyPolicyId;
            fresh.QueueMatchVictory(next);fresh.RetryMatchVictoryRewards(initial.ProfileId,config);
            var reloaded=new LocalGuestProfileStore(directory).EnsureOwnedCharacterTricks(config);
            Assert.AreEqual(earn?1:0,reloaded.CharacterUnlocks.Count(x=>x.CharacterId=="miko"));
            Assert.AreEqual(earn?3:0,reloaded.AbilityUnlocks.Count(x=>x.CharacterId=="miko"));
            AssertBalances(before,reloaded,40);
        }
        finally {UnityEngine.Object.DestroyImmediate(config);}
    }
#endif
    string directory;
    LocalGuestProfileStore store;
    string Primary=>Path.Combine(directory,"guest-profile.json");
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"MonsterPouchMatchVictoryQA",Guid.NewGuid().ToString("N"));
        store=new LocalGuestProfileStore(directory);
    }
    [TearDown] public void Cleanup()
    {
        string prefix=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"MonsterPouchMatchVictoryQA"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(prefix,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    GuestMatchVictoryRequest Request(LocalGuestProfile p,string mode="bot")=>new GuestMatchVictoryRequest{
        ProfileId=p.ProfileId,MatchId=Guid.NewGuid().ToString("N"),SourceModeId=mode,PlayerWins=3,OpponentWins=1};
    [TestCase(false,"bot")] [TestCase(true,"bot")] [TestCase(false,"challenge-practice")]
    public void FullVictoryCreditsBothCurrenciesInOneReceiptAndPersistsOnlyOnce(bool legacy,string mode)
    {
        var before=store.OpenOrCreate(legacy);var request=Request(before,mode);
        Assert.AreEqual(GuestVendingStatus.Ready,store.QueueMatchVictory(request).Status);
        Assert.AreEqual(JsonUtility.ToJson(before),JsonUtility.ToJson(store.Reload()),"Journaling cannot partially credit a currency.");
        var applied=store.RetryMatchVictoryRewards(before.ProfileId);
        Assert.AreEqual(GuestVendingStatus.Committed,applied.Status);
        var current=new LocalGuestProfileStore(directory).Reload();AssertBalances(before,current,20);
        Assert.AreEqual(before.Revision+1,current.Revision);Assert.AreEqual(before.WalletEvents.Count+1,current.WalletEvents.Count);
        Assert.AreEqual(2,current.WalletEvents.Last().Amounts.Length);
        var unchanged=JsonUtility.FromJson<LocalGuestProfile>(JsonUtility.ToJson(current));
        unchanged.WalletEvents.RemoveAt(unchanged.WalletEvents.Count-1);unchanged.Revision--;
        Assert.AreEqual(JsonUtility.ToJson(before),JsonUtility.ToJson(unchanged),"No trophies, cases or other profile policies change.");
        string saved=File.ReadAllText(Primary),backup=File.ReadAllText(Path.Combine(directory,"guest-profile.backup.json"));
        for(int i=0;i<3;i++)
        {
            var reopened=new LocalGuestProfileStore(directory);
            Assert.AreEqual(GuestVendingStatus.AlreadyApplied,reopened.QueueMatchVictory(request).Status);
            Assert.AreEqual(GuestVendingStatus.AlreadyApplied,reopened.RetryMatchVictoryRewards(before.ProfileId).Status);
        }
        request.SourceModeId=mode=="bot"?"challenge-practice":"bot";
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.QueueMatchVictory(request).Status,"Mode cannot duplicate a session.");
        request.MatchId=request.MatchId.ToUpperInvariant();
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.QueueMatchVictory(request).Status,"GUID casing cannot duplicate a session.");
        Assert.AreEqual(saved,File.ReadAllText(Primary));Assert.AreEqual(backup,File.ReadAllText(Path.Combine(directory,"guest-profile.backup.json")));
    }
    [TestCase("online",3,0)] [TestCase("peer",3,0)] [TestCase("tutorial",3,0)]
    [TestCase("bot",1,0)] [TestCase("bot",2,0)] [TestCase("bot",0,3)] [TestCase("bot",3,3)]
    [TestCase("bot",4,0)] [TestCase("bot",3,-1)]
    public void PeerClaimsIncompleteRoundsDefeatsAndImpossibleScoresCannotEnterJournal(string mode,int wins,int losses)
    {
        var profile=store.OpenOrCreate(false);string before=File.ReadAllText(Primary);var request=Request(profile,mode);
        request.PlayerWins=wins;request.OpponentWins=losses;
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.QueueMatchVictory(request).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.IsFalse(File.Exists(Path.Combine(directory,"match-victory-pending.json")));
    }
    [Test] public void DurableCompletionSurvivesSceneExitWithoutAnyMatchHistoryOrLiveController()
    {
        var before=store.OpenOrCreate(true);store.QueueMatchVictory(Request(before));
        var reopened=new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestVendingStatus.Committed,reopened.RetryMatchVictoryRewards(before.ProfileId).Status);
        AssertBalances(before,reopened.Reload(),20);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,new LocalGuestProfileStore(directory).RetryMatchVictoryRewards(before.ProfileId).Status);
    }
    [Test] public void FailedAtomicWalletReplacementPreservesBothBalancesAndJournalCanRetryAfterReload()
    {
        var before=store.OpenOrCreate(false);var request=Request(before);store.QueueMatchVictory(request);
        string exact=File.ReadAllText(Primary);
        using(var locked=new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            Assert.Catch<IOException>(()=>store.RetryMatchVictoryRewards(before.ProfileId));
            Assert.AreEqual(exact,File.ReadAllText(Primary));AssertBalances(before,store.Reload(),0);
        }
        var fresh=new LocalGuestProfileStore(directory);fresh.RetryMatchVictoryRewards(before.ProfileId);
        AssertBalances(before,fresh.Reload(),20);fresh.RetryMatchVictoryRewards(before.ProfileId);AssertBalances(before,fresh.Reload(),20);
    }
    [Test] public void DifferentIdentityCannotQueueOrConsumeAnotherAccountsVictory()
    {
        var profile=store.OpenOrCreate(false);string before=File.ReadAllText(Primary);
        var request=Request(profile);string other=Guid.NewGuid().ToString("N");request.ProfileId=other;
        Assert.AreEqual(GuestVendingStatus.Conflict,store.QueueMatchVictory(request).Status);
        request.ProfileId=profile.ProfileId;store.QueueMatchVictory(request);
        Assert.AreEqual(GuestVendingStatus.Conflict,store.RetryMatchVictoryRewards(other).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));store.RetryMatchVictoryRewards(profile.ProfileId);AssertBalances(profile,store.Reload(),20);
    }
    [Test] public void FreshOrHistoricalProfileOpenNeverInfersRetroactiveVictories()
    {
        var before=store.OpenOrCreate(true);string exact=File.ReadAllText(Primary);
        Assert.AreEqual(GuestVendingStatus.AlreadyApplied,store.RetryMatchVictoryRewards(before.ProfileId).Status);
        Assert.AreEqual(exact,File.ReadAllText(Primary));AssertBalances(before,store.Reload(),0);
    }
    [Test] public void GenericCreditCannotForgeTheReservedTwoCurrencyReward()
    {
        var profile=store.OpenOrCreate(false);string exact=File.ReadAllText(Primary);
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.CreditFreeCurrency(GuestMatchVictoryReward.ReceiptId(Guid.NewGuid().ToString("N")),"other",PermanentCurrency.Earthcoins,20).Status);
        Assert.AreEqual(GuestVendingStatus.InvalidRequest,store.CreditFreeCurrency("unreserved",GuestMatchVictoryReward.ApprovalId,PermanentCurrency.Suncoins,20).Status);
        store.QueueMatchVictory(Request(profile));store.RetryMatchVictoryRewards(profile.ProfileId);var changed=store.Reload();
        changed.WalletEvents.Last().Amounts[0].Amount=19;
        Assert.Throws<InvalidDataException>(()=>changed.Validate());
        Assert.AreNotEqual(exact,File.ReadAllText(Primary));AssertBalances(profile,store.Reload(),20);
    }
    [Test] public void SeparateDeveloperAndPlayerDirectoriesDoNotCrossCredit()
    {
        var player=store.OpenOrCreate(false);string exact=File.ReadAllText(Primary);
        var devStore=new LocalGuestProfileStore(Path.Combine(directory,"DevelopmentAccounts-v1","QA"));var dev=devStore.OpenOrCreate(true);
        devStore.QueueMatchVictory(Request(dev));devStore.RetryMatchVictoryRewards(dev.ProfileId);
        AssertBalances(dev,devStore.Reload(),20);Assert.AreEqual(exact,File.ReadAllText(Primary));AssertBalances(player,store.Reload(),0);
    }
    static void AssertBalances(LocalGuestProfile before,LocalGuestProfile after,long delta)
    {
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Earthcoins)+delta,after.FreeBalance(PermanentCurrency.Earthcoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Suncoins)+delta,after.FreeBalance(PermanentCurrency.Suncoins));
        Assert.AreEqual(before.FreeBalance(PermanentCurrency.Saturncoins),after.FreeBalance(PermanentCurrency.Saturncoins));
    }
}
