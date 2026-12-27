using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;

public sealed class MissionTutorialListTests
{
    [Test] public void AllEightImplementedModulesRemainStableAndCompletedMinisMoveToTheEnd()
    {
        var profile=new LocalGuestProfile();
        profile.CompletedTutorialModules.Add(GuestTutorialModules.FirstContact);
        profile.CompletedMiniTutorialModules.Add(GuestTutorialModules.TacticalBank);
        var actual=LobbyTutorialMissions.Ordered(profile);
        Assert.AreEqual(8,actual.Length);Assert.AreEqual(8,actual.Distinct().Count());
        CollectionAssert.AreEqual(new[]{GuestTutorialModules.FirstContact,GuestTutorialModules.TacticalBank},actual.Skip(6));
        CollectionAssert.AreEqual(GuestTutorialModules.OrderedIds.Where(GuestTutorialModules.IsImplemented)
            .Where(id=>id!=GuestTutorialModules.FirstContact&&id!=GuestTutorialModules.TacticalBank),actual.Take(6));
        Assert.IsFalse(actual.Contains(GuestTutorialModules.FirstBo5));Assert.IsFalse(actual.Contains(GuestTutorialModules.Multiplayer));
    }
    [Test] public void LegacyAndMissingStarterProfilesStayVisibleWithoutBypassingTutorialGuards()
    {
        foreach(var profile in new[]{new LocalGuestProfile{HasLegacyAccess=true},new LocalGuestProfile(),null})
        {
            Assert.AreEqual(8,LobbyTutorialMissions.Ordered(profile).Length);
            Assert.IsTrue(LobbyTutorialMissions.Ordered(profile).All(id=>!LobbyTutorialMissions.CanStart(profile,id)));
            Assert.IsFalse(LobbyTutorialMissions.CharacterReward(profile,GuestTutorialModules.Positioning));
        }
    }
    [Test] public void CompletionOrderingSurvivesReloadAndReplayingDoesNotDuplicateCharacterOrCaseRewards()
    {
        string root=Path.Combine(Path.GetTempPath(),"MonsterPouchMissionListTests");
        string directory=Path.Combine(root,Guid.NewGuid().ToString("N"));
        MatchConfig catalogue=null;
        try
        {
            catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
            var store=new LocalGuestProfileStore(directory);store.OpenOrCreate(false);
            Assert.AreEqual(LocalGuestProfileStore.SelectionResult.Selected,store.ChooseStarter(catalogue,"cael"));
            foreach(string id in new[]{GuestTutorialModules.FirstContact,GuestTutorialModules.SimpleCombat})
                Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(id,catalogue));
            var table=new GuestPouchRoomConfiguration{ApprovalId="mission-list-fixture",ResourceTableId="mission-list-fixture-resources",
                Resources=new[]{new GuestPouchResourceReward{Currency=PermanentCurrency.Earthcoins,Amount=20,Chances=10000}}};
            store.ClaimTutorialPouch(catalogue,table);store.OpenTutorialPouch(catalogue);
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.ProgressionCollection,catalogue));
            Assert.IsTrue(LobbyTutorialMissions.CanStart(store.Reload(),GuestTutorialModules.Positioning));
            Assert.IsTrue(LobbyTutorialMissions.CharacterReward(store.Reload(),GuestTutorialModules.Positioning));
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.Completed,store.CompleteTutorialModule(GuestTutorialModules.Positioning,catalogue));
            var before=store.Reload();string committed=File.ReadAllText(Path.Combine(directory,"guest-profile.json"));
            var restarted=new LocalGuestProfileStore(directory);
            Assert.AreEqual(LocalGuestProfileStore.TutorialStepResult.AlreadyCompleted,restarted.CompleteTutorialModule(GuestTutorialModules.Positioning,catalogue));
            restarted.ClaimTutorialPouch(catalogue,table);restarted.OpenTutorialPouch(catalogue);
            Assert.AreEqual(committed,File.ReadAllText(Path.Combine(directory,"guest-profile.json")));
            Assert.AreEqual(before.CharacterUnlocks.Count,restarted.Reload().CharacterUnlocks.Count);
            Assert.AreEqual(1,restarted.Reload().CharacterUnlocks.Count(r=>r.ReceiptId==LocalGuestProfile.QuickTutorialReceipt(GuestTutorialModules.Positioning)));
            var ordered=LobbyTutorialMissions.Ordered(restarted.Reload());
            Assert.IsTrue(ordered.SkipWhile(id=>!LobbyTutorialMissions.Completed(before,id)).All(id=>LobbyTutorialMissions.Completed(before,id)));
        }
        finally
        {
            if(catalogue!=null)UnityEngine.Object.DestroyImmediate(catalogue);
            Assert.IsTrue(Path.GetFullPath(directory).StartsWith(Path.GetFullPath(root)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase));
            if(Directory.Exists(directory))Directory.Delete(directory,true);
        }
    }
}
