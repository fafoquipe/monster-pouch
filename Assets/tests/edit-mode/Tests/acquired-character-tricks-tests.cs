using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

public sealed class AcquiredCharacterTricksTests
{
    string directory; LocalGuestProfileStore store; MatchConfig catalogue;
    readonly DateTime now=new DateTime(2026,11,24,12,0,0,DateTimeKind.Utc);
    string Primary=>Path.Combine(directory,"guest-profile.json");
    [Serializable] sealed class Envelope {public int Version=1;public string Payload,Sha256;}
    GuestPouchRoomConfiguration Table=>new GuestPouchRoomConfiguration{ApprovalId="approved-character-tricks-test",ResourceTableId="character-tricks-test",
        Resources=new[]{new GuestPouchResourceReward{Currency=PermanentCurrency.Earthcoins,Amount=20,Chances=10000}}};
    [SetUp] public void Setup()
    {
        directory=Path.Combine(Path.GetTempPath(),"AcquiredCharacterTricksTests",Guid.NewGuid().ToString("N"));
#if ERONYA_OFFLINE_HARNESS
        catalogue=new MatchConfig{Units=GuestProgressionCatalogue.Worlds.SelectMany(w=>w.CharacterIds).Select(id=>new UnitDefinition{
            Id=id,IsMonster=new[]{"anuik","bugaloo","cael","kazuru","tauris","drayven","korran","serya","alveyr","popow","sepora"}.Contains(id),
            Tricks=Enumerable.Range(1,3).Select(i=>new TrickDefinition{Id=id+"-"+i}).ToArray()}).ToArray()};
#else
        catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
#endif
        store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
    }
    [TearDown] public void Cleanup()
    {
#if !ERONYA_OFFLINE_HARNESS
        UnityEngine.Object.DestroyImmediate(catalogue);
#endif
        string allowed=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"AcquiredCharacterTricksTests"))+Path.DirectorySeparatorChar;
        Assert.IsTrue(Path.GetFullPath(directory).StartsWith(allowed,StringComparison.OrdinalIgnoreCase));
        if(Directory.Exists(directory))Directory.Delete(directory,true);
    }
    void Start()=>Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(catalogue,"cael"));
    void AllTricks(LocalGuestProfile profile,string id)
    {CollectionAssert.AreEquivalent(catalogue.Get(id).Tricks.Select(t=>t.Id),profile.GetOwnedAbilityIds(id));}
    void Persist(LocalGuestProfile profile)
    {
        string payload=JsonUtility.ToJson(profile);
        using(var sha=SHA256.Create())File.WriteAllText(Primary,JsonUtility.ToJson(new Envelope{Payload=payload,
            Sha256=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-","")}));
        string backup=Path.Combine(directory,"guest-profile.backup.json");if(File.Exists(backup))File.Delete(backup);
    }
    [Test] public void NewAccountHasNoCharacterUntilSelectionThenInitialTrioHasAllTricksAndSurvivesRestart()
    {
        Assert.IsEmpty(store.Reload().GetOwnedCharacterIds());Assert.IsEmpty(store.Reload().AbilityUnlocks);Start();
        var profile=new LocalGuestProfileStore(directory).Reload();
        CollectionAssert.AreEquivalent(new[]{"cael","arboreo","guarda-veterano"},profile.GetOwnedCharacterIds());
        Assert.AreEqual(9,profile.AbilityUnlocks.Count);foreach(string id in profile.GetOwnedCharacterIds())AllTricks(profile,id);
        string before=File.ReadAllText(Primary);store.ChooseStarter(catalogue,"cael");store.EnsureOwnedCharacterTricks(catalogue);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void NaturalisReceiptAppliesPlayableStarterDeckAndReplaysWithoutRewriting()
    {
        Start();var profile=store.Reload();
        Assert.IsTrue(StarterRoster.TryBuildReceipt(profile.Starter,catalogue,out var selected));
        Assert.AreEqual("cael",selected.Monster);
        CollectionAssert.AreEqual(new[]{"arboreo","guarda-veterano"},selected.Whelps);
        var deckFolder=Path.Combine(directory,"Decks");var decks=new LocalDeckStore(deckFolder);
        decks.LoadOrImport(null,catalogue,"bugaloo",StarterRoster.Whelps);
        Assert.AreEqual(LocalDeckStore.StarterApplyResult.Applied,decks.ApplyStarterSelection(profile.ProfileId,profile.Starter,decks.Revision,catalogue));
        var playable=decks.LoadOrImport(null,catalogue,"bugaloo",StarterRoster.Whelps);
        Assert.AreEqual("cael",playable.Current.Monster);
        CollectionAssert.AreEqual(selected.Whelps,playable.Current.Whelps.Where(id=>!string.IsNullOrEmpty(id)).ToArray());
        string path=Path.Combine(deckFolder,"decks.json"),before=File.ReadAllText(path);
        Assert.AreEqual(LocalDeckStore.StarterApplyResult.AlreadyApplied,decks.ApplyStarterSelection(profile.ProfileId,profile.Starter,decks.Revision,catalogue));
        Assert.AreEqual(before,File.ReadAllText(path));
        profile.Starter.Deck.Whelps=new[]{"flo","guarda-veterano"};
        Assert.IsFalse(StarterRoster.TryBuildReceipt(profile.Starter,catalogue,out _),"A quick receipt must still validate the exact approved composition.");
    }
    [Test] public void ExplicitCharacterRewardCommitsThreeTricksOnce()
    {
        Start();Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,store.UnlockCharacter(catalogue,"test-character","antidota",GuestUnlockSource.Tutorial));
        AllTricks(store.Reload(),"antidota");string before=File.ReadAllText(Primary);
        Assert.AreEqual(LocalGuestProfileStore.UnlockResult.AlreadyApplied,store.UnlockCharacter(catalogue,"test-character","antidota",GuestUnlockSource.Tutorial));
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(12,store.Reload().AbilityUnlocks.Count);
    }
    [Test] public void DailyFactionPouchCommitsCharacterAndThreeTricksOnce()
    {
        Start();int calls=0;
        var claimed=store.RecordPouchVictoryCore(catalogue,Table,new GuestPouchVictoryRequest{MatchId="daily",SourceModeId="bot",Completed=true,Won=true,CompletedUtc=now},now,max=>calls++==0?9999:0);
        Assert.AreEqual(GuestPouchRoomStatus.Granted,claimed.Status);
        var opened=store.OpenPouch(catalogue,Table,claimed.VictoryReceipt.PouchId,"daily-open",now);
        Assert.AreEqual(GuestPouchRewardKind.Character,opened.OpenReceipt.RewardKind);AllTricks(opened.Profile,opened.OpenReceipt.CharacterId);
        string before=File.ReadAllText(Primary);store.OpenPouch(catalogue,Table,claimed.VictoryReceipt.PouchId,"daily-open",now);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void TrophyRoadCharacterCommitsThreeTricksOnce()
    {
        Start();for(int i=0;i<5;i++)Assert.AreEqual(GuestTrophyResultStatus.Applied,store.RecordTrophyResult(new GuestTrophyResultRequest{
            MatchId=Guid.NewGuid().ToString("N"),OpponentId="opponent",SourceModeId="online",VerifiedDigest=new string('A',64),PlayerWins=3,OpponentWins=0}).Status);
        var milestone=GuestProgressionCatalogue.Milestones.First(m=>m.RequiredTrophies==150);
        var claimed=store.ClaimProgressionMilestoneCore(catalogue,Table,milestone.Id,now,_=>0);
        Assert.AreEqual(GuestProgressionStatus.Claimed,claimed.Status);
        var opened=store.OpenProgressionPouch(catalogue,Table,claimed.ClaimReceipt.PouchId,now);
        Assert.AreEqual(GuestPouchRewardKind.Character,opened.OpenReceipt.RewardKind);AllTricks(opened.Profile,opened.OpenReceipt.CharacterId);
        string before=File.ReadAllText(Primary);store.OpenProgressionPouch(catalogue,Table,claimed.ClaimReceipt.PouchId,now);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void HistoricalStarterAndExistingPartialOwnershipArePreservedOnMigration()
    {
        var profile=store.Reload();profile.StarterSelections.Add(new StarterSelection{ReceiptId=StarterRoster.CurrentReceiptId,TimestampUtc=now.ToString("O"),
            Deck=new SavedDeck{Monster="bugaloo",Whelps=StarterRoster.Whelps.ToArray()}});profile.OnboardingStage=GuestOnboardingStage.Tutorial;
        profile.AbilityUnlocks.Add(new GuestAbilityUnlockReceipt{ReceiptId="old-earned-trick",CharacterId="bugaloo",AbilityId=catalogue.Get("bugaloo").Tricks[0].Id,Source=GuestUnlockSource.Tutorial,TimestampUtc=now.ToString("O")});
        Persist(profile);string starter=JsonUtility.ToJson(profile.Starter);string wallet=JsonUtility.ToJson(profile.WalletEvents);
        var migrated=store.EnsureOwnedCharacterTricks(catalogue);Assert.AreEqual(starter,JsonUtility.ToJson(migrated.Starter));Assert.AreEqual(wallet,JsonUtility.ToJson(migrated.WalletEvents));
        Assert.IsTrue(migrated.AbilityUnlocks.Any(r=>r.ReceiptId=="old-earned-trick"));Assert.AreEqual(12,migrated.AbilityUnlocks.Count);
        foreach(string id in migrated.GetOwnedCharacterIds())AllTricks(migrated,id);
        string before=File.ReadAllText(Primary);new LocalGuestProfileStore(directory).EnsureOwnedCharacterTricks(catalogue);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void LegacyCatalogueAccessNeverTurnsIntoAcquiredCharacters()
    {
        var profile=store.Reload();profile.CollectionMode=GuestCollectionMode.Legacy;profile.HasLegacyAccess=true;profile.OnboardingStage=GuestOnboardingStage.None;profile.WalletEvents.Clear();Persist(profile);
        string before=File.ReadAllText(Primary);var result=store.EnsureOwnedCharacterTricks(catalogue);Assert.IsEmpty(result.AbilityUnlocks);Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void InvalidCatalogueCannotCommitPartialMigration()
    {
        Start();var profile=store.Reload();profile.AbilityUnlocks.Clear();Persist(profile);string before=File.ReadAllText(Primary);
        var unit=catalogue.Get("arboreo");var old=unit.Tricks;unit.Tricks=old.Take(2).ToArray();
        try{Assert.Throws<InvalidDataException>(()=>store.EnsureOwnedCharacterTricks(catalogue));Assert.AreEqual(before,File.ReadAllText(Primary));}
        finally{unit.Tricks=old;}
    }
    [Test] public void FailedSaveCannotCommitOnlyTheCharacterOrOnlyItsTricks()
    {
        Start();string before=File.ReadAllText(Primary);
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.Throws<IOException>(()=>store.UnlockCharacter(catalogue,"locked-write","antidota",GuestUnlockSource.Tutorial));
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.IsFalse(store.Reload().OwnsCharacter("antidota"));Assert.IsEmpty(store.Reload().GetOwnedAbilityIds("antidota"));
        Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,store.UnlockCharacter(catalogue,"locked-write","antidota",GuestUnlockSource.Tutorial));AllTricks(store.Reload(),"antidota");
    }
    void FinishFastTutorial()
    {
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.FirstContact));
        Assert.AreEqual(GuestTutorialModules.SimpleCombat,store.Reload().NextTutorialModuleId);
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.SimpleCombat));
        store.ClaimTutorialPouchCore(catalogue,Table,_=>0);store.OpenTutorialPouch(catalogue);
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.ProgressionCollection));
        Assert.AreEqual(GuestOnboardingStage.Complete,store.Reload().OnboardingStage);
    }
    [Test] public void FastTutorialAndFourOptionalMinisProduceEightDistinctNaturalisCharactersWithAllTricks()
    {
        Start();string order=string.Join(",",store.Reload().QuickTutorialRewardOrder);
        Assert.AreEqual(order,string.Join(",",new LocalGuestProfileStore(directory).Reload().QuickTutorialRewardOrder));
        FinishFastTutorial();Assert.AreEqual(4,store.Reload().GetOwnedCharacterIds().Count);
        foreach(string module in GuestTutorialModules.CharacterMiniIds.Reverse())
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(module,catalogue));
        var profile=new LocalGuestProfileStore(directory).Reload();Assert.AreEqual(8,profile.GetOwnedCharacterIds().Count);
        Assert.AreEqual(6,profile.GetOwnedCharacterIds().Count(id=>!catalogue.Get(id).IsMonster));
        Assert.AreEqual(2,profile.GetOwnedCharacterIds().Count(id=>catalogue.Get(id).IsMonster));
        Assert.AreEqual(24,profile.AbilityUnlocks.Count);Assert.IsTrue(profile.QuickTutorialPoolComplete);
        foreach(string id in profile.GetOwnedCharacterIds())AllTricks(profile,id);
        string before=File.ReadAllText(Primary);
        foreach(string module in GuestTutorialModules.CharacterMiniIds)Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.AlreadyCompleted,store.CompleteTutorialModule(module,catalogue));
        store.ClaimTutorialPouchCore(catalogue,Table,_=>{Assert.Fail("Committed pouch cannot reroll.");return 0;});store.OpenTutorialPouch(catalogue);
        Assert.AreEqual(before,File.ReadAllText(Primary));
    }
    [Test] public void OutsideAcquisitionSkipsDuplicateWithoutRerollingTheTutorialPool()
    {
        Start();var initial=store.Reload();string external=initial.QuickTutorialRewardOrder[0];
        Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,store.UnlockCharacter(catalogue,"outside-award",external,GuestUnlockSource.NormalPouch));
        FinishFastTutorial();var profile=store.Reload();
        Assert.AreNotEqual(external,profile.TutorialPouches.Single().CharacterId);
        CollectionAssert.AreEqual(initial.QuickTutorialRewardOrder,profile.QuickTutorialRewardOrder);
        foreach(string module in GuestTutorialModules.CharacterMiniIds)store.CompleteTutorialModule(module,catalogue);
        profile=store.Reload();Assert.AreEqual(8,profile.GetOwnedCharacterIds().Count);Assert.IsTrue(profile.QuickTutorialPoolComplete);
        Assert.AreEqual(4,profile.CharacterUnlocks.Count(r=>r.ReceiptId.StartsWith("quick-tutorial:v1:",StringComparison.Ordinal)));
    }
    [Test] public void TutorialPouchCannotApplyCharacterWithoutItsCatalogueAndRetriesAtomically()
    {
        Start();store.CompleteTutorialModule(GuestTutorialModules.FirstContact);store.CompleteTutorialModule(GuestTutorialModules.SimpleCombat);
        store.ClaimTutorialPouchCore(catalogue,Table,_=>0);string before=File.ReadAllText(Primary);
        Assert.Throws<InvalidDataException>(()=>store.OpenTutorialPouch());Assert.AreEqual(before,File.ReadAllText(Primary));
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))Assert.Throws<IOException>(()=>store.OpenTutorialPouch(catalogue));
        Assert.AreEqual(before,File.ReadAllText(Primary));var opened=store.OpenTutorialPouch(catalogue);
        Assert.AreEqual(4,opened.GetOwnedCharacterIds().Count);AllTricks(opened,opened.TutorialPouches.Single().CharacterId);
    }
    [Test] public void PaidHistoricalTrickAndWalletHistorySurviveFullCharacterMigration()
    {
        var profile=store.Reload();profile.StarterSelections.Add(new StarterSelection{ReceiptId=StarterRoster.CurrentReceiptId,TimestampUtc=now.ToString("O"),
            Deck=new SavedDeck{Monster="bugaloo",Whelps=StarterRoster.Whelps.ToArray()}});profile.OnboardingStage=GuestOnboardingStage.Tutorial;Persist(profile);
        store.CreditFreeCurrency("earth-earned","test-earned",PermanentCurrency.Earthcoins,100);
        store.CreditFreeCurrency("sun-earned","test-earned",PermanentCurrency.Suncoins,100);
        var purchased=store.PurchaseAbility(catalogue,"paid-old", "bugaloo",catalogue.Get("bugaloo").Tricks[0].Id);
        Assert.AreEqual(GuestAbilityPurchaseStatus.Purchased,purchased.Status);
        string wallet=JsonUtility.ToJson(purchased.Profile.WalletEvents);string paid=JsonUtility.ToJson(purchased.Profile.AbilityUnlocks.Single());
        var migrated=store.EnsureOwnedCharacterTricks(catalogue);
        Assert.AreEqual(wallet,JsonUtility.ToJson(migrated.WalletEvents));
        Assert.AreEqual(paid,JsonUtility.ToJson(migrated.AbilityUnlocks.Single(r=>r.Source==GuestUnlockSource.Purchase)));
        Assert.AreEqual(12,migrated.AbilityUnlocks.Count);Assert.AreEqual(0,migrated.FreeBalance(PermanentCurrency.Earthcoins));
    }
    [Test] public void VersionElevenAccountKeepsHistoricalStarterAndTutorialSequenceOnUpgrade()
    {
        var profile=store.Reload();profile.Version=11;
        profile.StarterSelections.Add(new StarterSelection{ReceiptId=StarterRoster.CurrentReceiptId,TimestampUtc=now.ToString("O"),
            Deck=new SavedDeck{Monster="popow",Whelps=StarterRoster.Whelps.ToArray()}});
        profile.OnboardingStage=GuestOnboardingStage.Tutorial;profile.CompletedTutorialModules.Add(GuestTutorialModules.FirstContact);Persist(profile);
        string before=File.ReadAllText(Primary);var restored=new LocalGuestProfileStore(directory).OpenOrCreate(false);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.IsFalse(restored.QuickOnboarding);
        Assert.AreEqual(GuestTutorialModules.Positioning,restored.NextTutorialModuleId);Assert.AreEqual("popow",restored.Starter.Deck.Monster);
        var migrated=store.EnsureOwnedCharacterTricks(catalogue);Assert.AreEqual(LocalGuestProfile.CurrentVersion,migrated.Version);Assert.AreEqual(12,migrated.AbilityUnlocks.Count);
        Assert.AreEqual(GuestTutorialModules.Positioning,migrated.NextTutorialModuleId);Assert.IsEmpty(migrated.QuickTutorialRewardOrder);
    }
    [Test] public void MiniRewardAndCompletionRollbackTogetherWhenSaveFails()
    {
        Start();FinishFastTutorial();string before=File.ReadAllText(Primary);
        using(new FileStream(Primary,FileMode.Open,FileAccess.Read,FileShare.Read))
            Assert.Throws<IOException>(()=>store.CompleteTutorialModule(GuestTutorialModules.Positioning,catalogue));
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.IsEmpty(store.Reload().CompletedMiniTutorialModules);
        Assert.AreEqual(4,store.Reload().GetOwnedCharacterIds().Count);
        Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.Positioning,catalogue));
        Assert.AreEqual(5,store.Reload().GetOwnedCharacterIds().Count);Assert.AreEqual(15,store.Reload().AbilityUnlocks.Count);
    }
}
