using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEngine;

public sealed class GuestPouchRoomTests
{
    string directory;
    LocalGuestProfileStore store;
    MatchConfig characters;
    GuestPouchRoomConfiguration configuration;
    DateTime now;
    string Primary => Path.Combine(directory, "guest-profile.json");
    string Backup => Path.Combine(directory, "guest-profile.backup.json");
    long InitialSaturnkens;
    GuestWalletEvent[] PouchWalletEvents => store.Reload().WalletEvents.Where(e => e.Id.StartsWith("pouch-open:", StringComparison.Ordinal)).ToArray();
    [Serializable] sealed class DailyTable { public string Id; public GuestPouchResourceReward[] Rewards; }
    [Serializable] sealed class Envelope { public int Version = 1; public string Payload, Sha256; }

    [SetUp] public void Setup()
    {
        directory = Path.Combine(Path.GetTempPath(), "MonsterPouchPouchRoomTests", Guid.NewGuid().ToString("N"));
        now = new DateTime(2026, 10, 24, 12, 0, 0, DateTimeKind.Utc);
        characters = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
        // Historical prizes retain their original resource snapshot, independently
        // of today's purchased-Saturn-only reward table and new Naturalis tutorial.
        configuration = new GuestPouchRoomConfiguration {
            ApprovalId = "historical-pouch-test-only", ResourceTableId = "historical-nine-rewards-test-only",
            Resources = new[] {
                new GuestPouchResourceReward { Currency=PermanentCurrency.Earthcoins,Amount=10,Chances=2000 },
                new GuestPouchResourceReward { Currency=PermanentCurrency.Earthcoins,Amount=20,Chances=1000 },
                new GuestPouchResourceReward { Currency=PermanentCurrency.Earthcoins,Amount=30,Chances=1000 },
                new GuestPouchResourceReward { Currency=PermanentCurrency.Earthcoins,Amount=50,Chances=1000 },
                new GuestPouchResourceReward { Currency=PermanentCurrency.Suncoins,Amount=10,Chances=1000 },
                new GuestPouchResourceReward { Currency=PermanentCurrency.Suncoins,Amount=20,Chances=1000 },
                new GuestPouchResourceReward { Currency=PermanentCurrency.Suncoins,Amount=30,Chances=1000 },
                new GuestPouchResourceReward { Currency=PermanentCurrency.Suncoins,Amount=50,Chances=1000 },
                new GuestPouchResourceReward { Currency=PermanentCurrency.Saturncoins,Amount=5,Chances=1000 }
            }
        };
        store = new LocalGuestProfileStore(directory);
        var historical=store.OpenOrCreate(false);
        historical.StarterSelections.Add(new StarterSelection { ReceiptId=StarterRoster.CurrentReceiptId,TimestampUtc=now.ToString("O"),
            Deck=new SavedDeck { Monster="bugaloo",Whelps=StarterRoster.Whelps.ToArray() } });
        historical.OnboardingStage=GuestOnboardingStage.Tutorial;
        historical.WalletEvents.Add(new GuestWalletEvent{Id="historical-starting-wallet",SourceId="fixture-only",TimestampUtc=now.ToString("O"),
            Kind=GuestWalletEventKind.FreeCredit,Amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=20}}});
        File.WriteAllText(Primary,Encode(JsonUtility.ToJson(historical)));
        InitialSaturnkens = store.Reload().FreeBalance(PermanentCurrency.Saturncoins); Assert.AreEqual(20, InitialSaturnkens);
    }
    [TearDown] public void Cleanup()
    {
        UnityEngine.Object.DestroyImmediate(characters);
        string root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "MonsterPouchPouchRoomTests")) + Path.DirectorySeparatorChar;
        string target = Path.GetFullPath(directory); Assert.IsTrue(target.StartsWith(root, StringComparison.OrdinalIgnoreCase));
        if (Directory.Exists(target)) Directory.Delete(target, true);
    }

    [Test] public void ReadingInitializesOnlyTodaysCycleAndRepeatedReadsDoNotGrantOrWrite()
    {
        var ready = Read();
        Assert.AreEqual(GuestPouchRoomStatus.Ready, ready.Status);
        Assert.AreEqual("2026-10-24", ready.Snapshot.Day);
        Assert.AreEqual(5, ready.Snapshot.Slots.Length);
        Assert.AreEqual(0, ready.Snapshot.EarnedCount);
        Assert.IsTrue(ready.Snapshot.Slots.All(s => s.Kind == GuestPouchKind.Empty && !s.CanOpen));
        string before = File.ReadAllText(Primary);
        Read(); Read();
        Assert.AreEqual(before, File.ReadAllText(Primary));
        Assert.IsEmpty(PouchWalletEvents); Assert.IsEmpty(store.Reload().PouchVictories);
        Assert.AreEqual(9, configuration.Resources.Length);
        Assert.AreEqual(10000, configuration.Resources.Sum(r => r.Chances));
    }

    [TestCase(6999, GuestPouchKind.Blue)] [TestCase(7000, GuestPouchKind.Faction)] public void AllFivePositionsUseCurrentSeventyThirtyBoundary(int kindRoll, GuestPouchKind expected)
    {
        for (int i=0;i<5;i++)
        {
            var win=Win("position-"+i,kindRoll,0);
            Assert.AreEqual(expected,win.Snapshot.Slots[i].Kind);
            Assert.AreEqual(i+1,win.Snapshot.EarnedCount);
        }
    }

    [Test] public void FivePositionsStayOccupiedAfterOpeningAndResumeAfterRewardedReset()
    {
        for(int i=0;i<5;i++)Win("win-"+i,9500);
        var snapshot=Read().Snapshot;
        Assert.AreEqual(5,snapshot.Slots.Length);Assert.AreEqual(5,snapshot.Slots.Count(slot=>slot.CanOpen));
        Assert.AreEqual(GuestPouchRoomStatus.CapacityReached,store.RecordPouchVictory(characters,configuration,Request("full"),now).Status);
        foreach(var slot in snapshot.Slots.Reverse())Assert.AreEqual(GuestPouchRoomStatus.Opened,Open(slot.PouchId,"open-"+slot.Index).Status);
        Assert.AreEqual(5,store.Reload().PouchOpenings.Count);
        Assert.AreEqual(InitialSaturnkens+25,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsTrue(Read().Snapshot.Slots.All(slot=>slot.Opened&&!slot.CanOpen));
        now=now.AddDays(1);Assert.AreEqual(5,Read().Snapshot.EarnedCount);
        Assert.AreEqual(GuestPouchRoomStatus.ResetPrepared,store.PreparePouchRoomReset(characters,configuration,"reset",now).Status);
        Assert.AreEqual(GuestPouchRoomStatus.ResetCompleted,store.CompletePouchRoomReset(characters,configuration,new GuestPouchResetAdResult{
            RequestId="reset",ProviderId="test-local-contract",RewardReceiptId="earned",Outcome=GuestPouchResetAdOutcome.RewardEarned},now).Status);
        store=new LocalGuestProfileStore(directory);Assert.AreEqual(0,Read().Snapshot.EarnedCount);
        Assert.AreEqual(1,Win("new-day-win",0).Snapshot.EarnedCount);
        Assert.AreEqual(6,store.Reload().Pouches.Count);
    }

    [Test] public void HistoricalOpeningsAndCappedVictoriesArePreservedButUnopenedPouchesUseTheNewRule()
    {
        // Recreate the old persisted contract: a roll of 100 lost at the old 50/10000 threshold.
        string openedId = CharacterPouch(3000, 9500);
        Assert.AreEqual(GuestPouchRewardKind.Resources, Open(openedId, "historical-open").OpenReceipt.RewardKind);
        int flo = Array.IndexOf(Eligible(), "flo"); Assert.GreaterOrEqual(flo, 0);
        string unopenedId = AddHistoricalSpecificPouch("historical-unopened",2999,0);
        var payload = JObject.Parse(JsonUtility.ToJson(store.Reload()));
        ((JArray)payload["Pouches"]).OfType<JObject>().Single(p => (string)p["Id"] == openedId)["CharacterRoll"] = 100;
        foreach (JObject receipt in (JArray)payload["PouchOpenings"]) receipt.Remove("RewardRulesVersion");
        ((JArray)payload["PouchVictories"]).Add(JObject.FromObject(new GuestPouchVictoryReceipt {
            MatchId = "historical-cap", SourceModeId = "bot", CompletedUtc = now.ToString("O"), RecordedUtc = now.ToString("O"),
            Day = "2026-10-24", Status = GuestPouchRoomStatus.DailyLimitReached
        }));
        string historical = Encode(payload.ToString()); File.WriteAllText(Primary, historical);
        store = new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestPouchRoomStatus.Ready, Read().Status);
        Assert.AreEqual(historical, File.ReadAllText(Primary), "Reading must not reroll, grant, or rewrite old receipts.");
        Assert.AreEqual(0, store.Reload().PouchOpenings.Single().RewardRulesVersion);
        var replay = Open(openedId, "retry-historical");
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied, replay.Status);
        Assert.AreEqual(GuestPouchRewardKind.Resources, replay.OpenReceipt.RewardKind);
        Assert.AreEqual(InitialSaturnkens + 5, store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied, store.RecordPouchVictory(characters, configuration, Request("historical-cap"), now).Status);
        Assert.AreEqual(5, store.Reload().Pouches.Count, "Old capped wins do not receive retroactive pouches.");
        Assert.AreEqual(GuestPouchRoomStatus.CapacityReached,store.RecordPouchVictory(characters,configuration,Request("new-sixth"),now).Status);
        var prize = Open(unopenedId, "new-rule-open");
        Assert.AreEqual(GuestPouchRewardKind.Character, prize.OpenReceipt.RewardKind);
        Assert.AreEqual(2, prize.OpenReceipt.RewardRulesVersion);
        Assert.AreEqual(2999, store.Reload().Pouches.Single(p => p.Id == unopenedId).CharacterRoll);
        Assert.AreEqual(100, store.Reload().Pouches.Single(p => p.Id == openedId).CharacterRoll);
        Assert.IsTrue(store.Reload().OwnsCharacter("flo"));
        Assert.AreEqual(1, PouchWalletEvents.Length); Assert.AreEqual(2, store.Reload().PouchOpenings.Count);
    }

    [TestCase(6999, GuestPouchKind.Blue)] [TestCase(7000, GuestPouchKind.Faction)] public void EveryPositionUsesTheSameKindBoundary(int roll, GuestPouchKind expected)
    {
        for(int i=0;i<5;i++)Assert.AreEqual(expected,Win("kind-"+i,roll,0).Snapshot.Slots[i].Kind);
    }

    [Test] public void UnknownOpeningRulesRequireRecoveryInsteadOfReinterpretingACommittedReward()
    {
        string id = Win("invalid-rule", 0).VictoryReceipt.PouchId; Open(id, "invalid-rule-open");
        var payload = JObject.Parse(JsonUtility.ToJson(store.Reload()));
        payload["PouchOpenings"][0]["RewardRulesVersion"] = 99;
        string damaged = Encode(payload.ToString()); File.WriteAllText(Primary, damaged);
        Assert.AreEqual(GuestPouchRoomStatus.RecoveryRequired, Read().Status);
        Assert.AreEqual(damaged, File.ReadAllText(Primary));
    }

    [Test] public void FactionPoolIsCommittedAtAcquisitionAndKeepsItsIdAcrossReload()
    {
        var result=Win("faction",7000,0);
        var pouch=result.Profile.Pouches.Single();var expected=GuestProgressionCatalogue.GetWorld("naturalis").CharacterIds;
        Assert.AreEqual(GuestPouchKind.Faction,pouch.Kind);CollectionAssert.AreEquivalent(expected,pouch.CharacterOrder);
        Assert.AreEqual("naturalis",pouch.WorldId);Assert.AreEqual(2000,result.Snapshot.Slots[0].CharacterChanceBasisPoints);
        var reloaded=new LocalGuestProfileStore(directory).ReadPouchRoom(characters,configuration,now);
        Assert.AreEqual(pouch.Id,reloaded.Snapshot.Slots[0].PouchId);
        CollectionAssert.AreEqual(pouch.CharacterOrder,reloaded.Profile.Pouches.Single().CharacterOrder);
    }

    [TestCase(2999, GuestPouchRewardKind.Character)]
    [TestCase(3000, GuestPouchRewardKind.Resources)]
    public void CharacterOpeningHasExactThirtyPercentBoundaryAndUsesSameDailyResourceTable(int characterRoll, GuestPouchRewardKind expected)
    {
        string id = CharacterPouch(characterRoll, 9500);
        var opened = Open(id, "open-target");
        Assert.AreEqual(GuestPouchRoomStatus.Opened, opened.Status);
        Assert.AreEqual(expected, opened.OpenReceipt.RewardKind);
        Assert.AreEqual(expected == GuestPouchRewardKind.Character, store.Reload().OwnsCharacter("flo"));
        Assert.AreEqual(InitialSaturnkens + (expected == GuestPouchRewardKind.Resources ? 5 : 0), store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(expected==GuestPouchRewardKind.Character?3:0, store.Reload().GetOwnedAbilityIds("flo").Count);
        if (expected == GuestPouchRewardKind.Character)
        {
            Assert.AreEqual(3,store.Reload().GetOwnedAbilityIds("flo").Count);
            Assert.AreEqual("flo", opened.OpenReceipt.CharacterId);
        }
    }

    [Test] public void CharacterObtainedBeforeOpeningFallsBackToResourcesWithoutAnotherUnlock()
    {
        string id = CharacterPouch(0, 9500);
        Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,
            store.UnlockCharacter(characters, "other-channel", "flo", GuestUnlockSource.NormalPouch));
        var opened = Open(id, "after-external");
        Assert.AreEqual(GuestPouchRewardKind.Resources, opened.OpenReceipt.RewardKind);
        Assert.IsTrue(opened.OpenReceipt.CharacterOwnedBefore);
        Assert.AreEqual(1, store.Reload().CharacterUnlocks.Count(r => r.CharacterId == "flo"));
        Assert.AreEqual(InitialSaturnkens + 5, store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }

    [Test] public void CompleteCollectionKeepsFactionKindAndFallsBackToResourcesWithoutChoosingInvalidTarget()
    {
        foreach (string id in Eligible())
            Assert.AreEqual(LocalGuestProfileStore.UnlockResult.Unlocked,
                store.UnlockCharacter(characters, "complete-" + id, id, GuestUnlockSource.NormalPouch));
        for (int i = 0; i < 3; i++) Win("blue-" + i, 0);
        var fourth = Win("complete-collection", 7500, 9500);
        Assert.AreEqual(GuestPouchKind.Faction, fourth.Snapshot.Slots[3].Kind);
        Assert.IsTrue(string.IsNullOrEmpty(fourth.Snapshot.Slots[3].CharacterId));
        Assert.AreEqual(GuestPouchRewardKind.Resources, Open(fourth.VictoryReceipt.PouchId, "complete-open").OpenReceipt.RewardKind);
        Assert.AreEqual(InitialSaturnkens + 5, store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }

    [Test] public void VictoryIsIdempotentAndRequiresACompleteWinningMatchWithConsistentIdentity()
    {
        Win("same-match", 0);
        string before = File.ReadAllText(Primary);
        var repeated = store.RecordPouchVictoryCore(characters, configuration, Request("same-match"), now, _ => throw new Exception("No retry roll."));
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied, repeated.Status);
        var changed = Request("same-match"); changed.SourceModeId = "online";
        Assert.AreEqual(GuestPouchRoomStatus.Conflict, store.RecordPouchVictory(characters, configuration, changed, now).Status);
        changed = Request("round-only"); changed.Completed = false;
        Assert.AreEqual(GuestPouchRoomStatus.Ineligible, store.RecordPouchVictory(characters, configuration, changed, now).Status);
        changed = Request("defeat"); changed.Won = false;
        Assert.AreEqual(GuestPouchRoomStatus.Ineligible, store.RecordPouchVictory(characters, configuration, changed, now).Status);
        Assert.AreEqual(before, File.ReadAllText(Primary));
    }

    [Test] public void TomorrowPreservesUnopenedPouchesAndClockRollbackCannotMutateThem()
    {
        string old=Win("yesterday",0).VictoryReceipt.PouchId;
        now=now.AddDays(1);var today=Read();Assert.AreEqual(1,today.Snapshot.EarnedCount);
        Assert.AreEqual(GuestPouchRoomStatus.Opened,Open(old,"next-day-open").Status);
        string before=File.ReadAllText(Primary);
        Assert.AreEqual(GuestPouchRoomStatus.ClockRollback,store.ReadPouchRoom(characters,configuration,now.AddDays(-1)).Status);
        Assert.AreEqual(GuestPouchRoomStatus.ClockRollback,store.OpenPouch(characters,configuration,old,"clock-open",now.AddDays(-1)).Status);
        Assert.AreEqual(before,File.ReadAllText(Primary));Assert.AreEqual(1,store.Reload().PouchOpenings.Count);
        Assert.AreEqual(2,Win("today",0).Snapshot.EarnedCount);
    }

    [Test] public void DelayedVictoryNeverTransfersAnOpportunityIntoANewDay()
    {
        var yesterday = Request("delayed"); now = now.AddDays(1);
        var late = store.RecordPouchVictoryCore(characters, configuration, yesterday, now, _ => throw new Exception("No expired victory roll."));
        Assert.AreEqual(GuestPouchRoomStatus.Expired, late.Status);
        Assert.AreEqual(0, late.Snapshot.EarnedCount);
        Assert.IsEmpty(store.Reload().Pouches);
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied, store.RecordPouchVictory(characters, configuration, yesterday, now).Status);
    }

    [Test] public void OpeningReplayReturnsOriginalPrizeAndRequestCannotTargetAnotherPouch()
    {
        string first = Win("first", 9500).VictoryReceipt.PouchId;
        string second = Win("second", 0).VictoryReceipt.PouchId;
        var reward = Open(first, "request"); string before = File.ReadAllText(Primary);
        store = new LocalGuestProfileStore(directory);
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied, Open(first, "request").Status);
        var newRequest = Open(first, "another-request");
        Assert.AreEqual(GuestPouchRoomStatus.AlreadyApplied, newRequest.Status);
        Assert.AreEqual(JsonUtility.ToJson(reward.OpenReceipt), JsonUtility.ToJson(newRequest.OpenReceipt));
        Assert.AreEqual(GuestPouchRoomStatus.Conflict, Open(second, "request").Status);
        Assert.AreEqual(before, File.ReadAllText(Primary));
        Assert.AreEqual(InitialSaturnkens + 5, store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(1, store.Reload().PouchOpenings.Count);
    }

    [TestCase(false)] [TestCase(true)] [Platform("Win")]
    public void FailedOpeningReplaceRollsBackConsumptionAndPrizeAndReloadCannotReroll(bool character)
    {
        string id = CharacterPouch(character ? 0 : 3000, 9500);
        string before = File.ReadAllText(Primary), backup = File.ReadAllText(Backup);
        using (new FileStream(Primary, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<IOException>(() => Open(id, "failed-request"));
        Assert.AreEqual(before, File.ReadAllText(Primary)); Assert.AreEqual(backup, File.ReadAllText(Backup));
        store = new LocalGuestProfileStore(directory);
        Assert.IsEmpty(store.Reload().PouchOpenings); Assert.IsEmpty(PouchWalletEvents);
        Assert.IsFalse(store.Reload().OwnsCharacter("flo"));
        var retry = Open(id, "new-request-after-reload");
        Assert.AreEqual(GuestPouchRoomStatus.Opened, retry.Status);
        Assert.AreEqual(character ? GuestPouchRewardKind.Character : GuestPouchRewardKind.Resources, retry.OpenReceipt.RewardKind);
        Assert.AreEqual(character, store.Reload().OwnsCharacter("flo"));
        Assert.AreEqual(InitialSaturnkens + (character ? 0 : 5), store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsEmpty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Test, Platform("Win")] public void FailedAcquisitionOrDayResetDoesNotPublishInventoryOrDiscardBeforeCommit()
    {
        string before = File.ReadAllText(Primary);
        using (new FileStream(Primary, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<IOException>(() => Win("retry-win", 0));
        Assert.AreEqual(before, File.ReadAllText(Primary)); Assert.IsEmpty(store.Reload().Pouches);
        string id = Win("retry-win", 0).VictoryReceipt.PouchId;
        before = File.ReadAllText(Primary); now = now.AddDays(1);
        using (new FileStream(Primary, FileMode.Open, FileAccess.Read, FileShare.Read))
            Assert.Throws<IOException>(() => Read());
        Assert.AreEqual(before, File.ReadAllText(Primary));
        Assert.AreEqual("2026-10-24", store.Reload().PouchRoomDay);
        Read(); Assert.AreEqual(GuestPouchRoomStatus.Opened, Open(id, "next-day").Status);
    }

    [Test] public void AcquiredPouchRetainsItsResourceSnapshotAfterConfigurationChanges()
    {
        string id = Win("snapshot", 0).VictoryReceipt.PouchId;
        configuration.Resources[0].Amount = 999;
        var result = Open(id, "snapshot-open");
        Assert.AreEqual(GuestPouchRoomStatus.Opened, result.Status);
        Assert.AreEqual(10, result.OpenReceipt.Amounts.Single().Amount);
        Assert.AreEqual(10, store.Reload().FreeBalance(PermanentCurrency.Earthcoins));
    }

    [Test] public void OpeningRequestLengthReservesRoomForItsWalletPrefix()
    {
        string id = Win("length", 0).VictoryReceipt.PouchId;
        string before = File.ReadAllText(Primary);
        Assert.AreEqual(GuestPouchRoomStatus.InvalidRequest, Open(id, new string('x', 110)).Status);
        Assert.AreEqual(before, File.ReadAllText(Primary));
        Assert.AreEqual(GuestPouchRoomStatus.Opened, Open(id, new string('x', 109)).Status);
        Assert.AreEqual(120, PouchWalletEvents.Single().Id.Length);
    }

    [Test] public void InvalidConfigurationAndRandomSampleCannotConsumeAnOpportunity()
    {
        string before = File.ReadAllText(Primary);
        Assert.AreEqual(GuestPouchRoomStatus.NeedsConfiguration, store.ReadPouchRoom(characters, null, now).Status);
        Assert.AreEqual(GuestPouchRoomStatus.InvalidRequest,
            store.RecordPouchVictoryCore(characters, configuration, Request("invalid-roll"), now, _ => 10000).Status);
        var future = Request("future"); future.CompletedUtc = now.AddDays(1);
        Assert.AreEqual(GuestPouchRoomStatus.InvalidRequest, store.RecordPouchVictory(characters, configuration, future, now).Status);
        Assert.AreEqual(before, File.ReadAllText(Primary));
    }

    [Test] public void VersionSixMigratesWithoutGiftsAndPreservesWalletCharacterAndMachineReceipts()
    {
        // Construct an actual saved machine receipt: retired machines cannot
        // perform new draws, and current APIs cannot issue free Saturnkens.
        var machine = Resources.Load<PlayerMachineCatalogue>("MonsterPouch/VendingCatalogue").Machines.Single(m => m.Configuration.Definition.CharacterId == "flo").Configuration;
        var profile=store.Reload();profile.WalletEvents.Clear();
        profile.WalletEvents.Add(new GuestWalletEvent{Id="old-earned",SourceId="historical-test-only",TimestampUtc=now.ToString("O"),
            Kind=GuestWalletEventKind.FreeCredit,Amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=10}}});
        var context=MachineDrawEngine.Prepare(machine.Definition,machine.Policy);
        var request=new MachineDrawRequest{RequestId="old-machine",MachineId=machine.Definition.MachineId,CatalogVersion=machine.Definition.CatalogVersion,ExpectedRevision=0};
        var ownership=new MachineOwnership{CharacterOwned=false};var draw=context.TryDraw(context.CreateState(),ownership,request,0);
        Assert.AreEqual(MachineStatus.Drawn,draw.Status);
        var reward=machine.Definition.Rewards.Single(r=>r.RewardId==draw.Receipt.RewardId);Assert.AreEqual(MachineRewardKind.Character,reward.Kind);
        profile.VendingMachines.Add(new GuestVendingMachine{Configuration=machine,State=draw.State});
        profile.WalletEvents.Add(new GuestWalletEvent{Id=request.RequestId,SourceId=machine.ApprovalId,TimestampUtc=now.ToString("O"),
            Kind=GuestWalletEventKind.MachineDraw,MachineId=request.MachineId,Draw=draw.Receipt,OwnershipBefore=ownership,
            Amounts=LocalGuestProfile.VendingAmounts(machine,reward)});
        profile.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{ReceiptId=LocalGuestProfile.VendingUnlockId(request.RequestId),
            CharacterId="flo",TimestampUtc=now.ToString("O"),Source=GuestUnlockSource.Machine});
        var payload = JObject.Parse(JsonUtility.ToJson(profile)); payload["Version"] = 6; payload.Remove("TrophyLadder");
        foreach (string field in new[] { "PouchRoomDay", "PouchVictories", "Pouches", "PouchOpenings" }) payload.Remove(field);
        string old = Encode(payload.ToString()); File.WriteAllText(Primary, old);
        var migrated = store.Reload();
        Assert.AreEqual(LocalGuestProfile.CurrentVersion, migrated.Version); Assert.AreEqual(profile.ProfileId, migrated.ProfileId);
        Assert.AreEqual(profile.Revision, migrated.Revision); Assert.AreEqual(5, migrated.FreeBalance(PermanentCurrency.Saturncoins));
        Assert.IsTrue(migrated.OwnsCharacter("flo")); Assert.AreEqual(1, migrated.VendingMachines.Single().State.DrawCount);
        Assert.IsEmpty(migrated.Pouches); Assert.IsEmpty(migrated.PouchVictories); Assert.IsEmpty(migrated.PouchOpenings);
        Assert.AreEqual(old, File.ReadAllText(Primary));
        Read(); Assert.AreEqual(old, File.ReadAllText(Backup)); Assert.IsEmpty(store.Reload().Pouches);
    }

    [TestCase("PouchVictories")] [TestCase("Pouches")] [TestCase("PouchOpenings")] [TestCase("PouchRoomDay")]
    public void MissingCurrentSchemaRecordsRequireRecoveryRatherThanSilentlyLosingInventory(string field)
    {
        Win("persisted", 0);
        var payload = JObject.Parse(JsonUtility.ToJson(store.Reload())); payload.Remove(field);
        string damaged = Encode(payload.ToString()); File.WriteAllText(Primary, damaged);
        Assert.AreEqual(GuestPouchRoomStatus.RecoveryRequired, Read().Status);
        Assert.AreEqual(damaged, File.ReadAllText(Primary));
    }

    [Test] public void LegacyProfileCannotGainPouchesAndCorruptPrimaryCannotReplayAnOlderGeneration()
    {
        Win("primary", 0); File.WriteAllText(Primary, "corrupt");
        Assert.AreEqual(GuestPouchRoomStatus.RecoveryRequired, Read().Status);
        Assert.AreEqual(GuestPouchRoomStatus.RecoveryRequired, store.RecordPouchVictory(characters, configuration, Request("recover"), now).Status);
        Assert.AreEqual("corrupt", File.ReadAllText(Primary));
        string legacyDirectory = Path.Combine(directory, "legacy"); var legacy = new LocalGuestProfileStore(legacyDirectory);
        legacy.OpenOrCreate(true); string legacyPath = Path.Combine(legacyDirectory, "guest-profile.json"), before = File.ReadAllText(legacyPath);
        Assert.AreEqual(GuestPouchRoomStatus.LegacyUnavailable, legacy.ReadPouchRoom(characters, configuration, now).Status);
        Assert.AreEqual(GuestPouchRoomStatus.LegacyUnavailable, legacy.RecordPouchVictory(characters, configuration, Request("legacy"), now).Status);
        Assert.AreEqual(before, File.ReadAllText(legacyPath));
    }

    GuestPouchRoomResult Read() => store.ReadPouchRoom(characters, configuration, now);
    GuestPouchRoomResult Open(string pouch, string request) => store.OpenPouch(characters, configuration, pouch, request, now);
    GuestPouchVictoryRequest Request(string id) => new GuestPouchVictoryRequest {
        MatchId = id, SourceModeId = "bot", Completed = true, Won = true, CompletedUtc = now
    };
    GuestPouchRoomResult Win(string id, params int[] rolls)
    {
        int call=0;
        int kind=rolls.Length==1?0:rolls[0];
        int resource=rolls.Length==1?rolls[0]:rolls[rolls.Length-1];
        var result=store.RecordPouchVictoryCore(characters,configuration,Request(id),now,max=>{
            if(call++==0)return kind;
            if(max==10000)return call>2?resource:9999;
            return 0;
        });
        Assert.AreEqual(GuestPouchRoomStatus.Granted, result.Status, result.Reason);
        return result;
    }
    string[] Eligible()
    {
        var profile = store.Reload();
        return characters.Units.Where(u => !profile.OwnsCharacter(u.Id)).Select(u => u.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }
    string CharacterPouch(int characterRoll, int resourceRoll)
    {
        for (int i = 0; i < 3; i++) Win("prefix-" + i, 0);
        return AddHistoricalSpecificPouch("target-pouch",characterRoll,resourceRoll);
    }
    string AddHistoricalSpecificPouch(string match,int characterRoll,int resourceRoll)
    {
        // Specific-character cases stopped being generated before the five-position
        // change. Keep explicit saved fixtures to verify their existing receipts.
        var profile=store.Reload();string id=Guid.NewGuid().ToString("N");
        profile.PouchVictories.Add(new GuestPouchVictoryReceipt{MatchId=match,SourceModeId="bot",CompletedUtc=now.ToString("O"),RecordedUtc=now.ToString("O"),
            Day=profile.PouchRoomDay,PouchId=id,Status=GuestPouchRoomStatus.Granted});
        profile.Pouches.Add(new GuestPouchInstance{Id=id,MatchId=match,Day=profile.PouchRoomDay,SlotIndex=profile.Pouches.Count(p=>p.Day==profile.PouchRoomDay),
            Kind=GuestPouchKind.Character,CharacterId="flo",CharacterRoll=characterRoll,ResourceRoll=resourceRoll,Configuration=configuration.Snapshot()});
        profile.PouchRoomActiveIds.Add(id);profile.PouchRoomLastMutationUtc=now.ToString("O");profile.Validate();
        File.WriteAllText(Primary,Encode(JsonUtility.ToJson(profile)));return id;
    }
    static string Encode(string payload)
    {
        using (var hash = SHA256.Create()) return JsonUtility.ToJson(new Envelope {
            Payload = payload, Sha256 = BitConverter.ToString(hash.ComputeHash(Encoding.UTF8.GetBytes(payload))).Replace("-", "")
        });
    }
}
