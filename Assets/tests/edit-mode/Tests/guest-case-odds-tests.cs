using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Machines;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

public sealed class GuestCaseOddsTests
{
    MatchConfig catalogue;LocalGuestProfile profile;
    [SetUp]public void Setup(){catalogue=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();profile=new LocalGuestProfile();}
    [TearDown]public void Cleanup(){UnityEngine.Object.DestroyImmediate(catalogue);}
    static GuestPouchRoomConfiguration Table(long amount=10)=>new GuestPouchRoomConfiguration{ApprovalId="case-odds-fixture",ResourceTableId="frozen-"+amount,
        Resources=new[]{new GuestPouchResourceReward{Currency=PermanentCurrency.Earthcoins,Amount=amount,Chances=2500},
            new GuestPouchResourceReward{Currency=PermanentCurrency.Earthcoins,Amount=amount,Chances=2500},
            new GuestPouchResourceReward{Currency=PermanentCurrency.Suncoins,Amount=amount*2,Chances=5000}}};
    void Own(string id)=>profile.CharacterUnlocks.Add(new GuestCharacterUnlockReceipt{CharacterId=id});
    static string PublicRows(GuestCaseOddsSnapshot view)=>string.Join("|",view.Rows.Select(r=>r.Group+":"+r.CharacterId+":"+r.Currency+":"+r.Amount+":"+r.Percentage));
    [Test]public void SelectedBasicCaseUsesOnlyItsOwnFrozenAmountsAndAggregatesIdenticalOutcomes()
    {
        var input=Table();profile.Pouches.Add(new GuestPouchInstance{Id="first",Kind=GuestPouchKind.Blue,Configuration=input.Snapshot(),ResourceRoll=9999});
        profile.Pouches.Add(new GuestPouchInstance{Id="other",Kind=GuestPouchKind.Blue,Configuration=Table(77),ResourceRoll=0});
        input.Resources[0].Amount=9999;
        string before=JsonUtility.ToJson(profile);var odds=GuestCaseOdds.ForSelected(profile,catalogue,"first");
        Assert.AreEqual(2,odds.Rows.Count);Assert.AreEqual(50m,odds.Rows.Single(r=>r.Currency==PermanentCurrency.Earthcoins).Percentage);
        Assert.AreEqual(10,odds.Rows.Single(r=>r.Currency==PermanentCurrency.Earthcoins).Amount);
        Assert.AreEqual(20,odds.Rows.Single(r=>r.Currency==PermanentCurrency.Suncoins).Amount);
        Assert.IsFalse(odds.Rows.Any(r=>r.Amount==77||r.Amount==9999));Assert.AreEqual(100m,odds.Rows.Sum(r=>r.Percentage));
        Assert.AreEqual(before,JsonUtility.ToJson(profile));Assert.IsNull(GuestCaseOdds.ForSelected(profile,catalogue,"absent"));
    }
    [Test]public void SavedFactionWeightsAndActualUnownedPoolDefineAbsoluteProbabilitiesWithoutLeakingPermutationOrRolls()
    {
        var pool=GuestProgressionCatalogue.GetWorld("naturalis").CharacterIds;
        var pouch=new GuestPouchInstance{Id="faction",Kind=GuestPouchKind.Faction,WorldId="naturalis",CharacterOrder=pool.Reverse().ToArray(),
            EronyaWeight=2,LegacyWeight=1,Configuration=Table(),CharacterRoll=0,GroupRoll=0,ResourceRoll=0};profile.Pouches.Add(pouch);
        Own("cael");Own("anuik");var odds=GuestCaseOdds.ForSelected(profile,catalogue,pouch.Id);
        Assert.That(odds.CharacterPercentage,Is.EqualTo(20m).Within(.00000001m));
        Assert.That(odds.Rows.Where(r=>r.Group==GuestCaseOddsGroup.Eronya).Sum(r=>r.Percentage),Is.EqualTo(13.334m).Within(.00000001m));
        Assert.That(odds.Rows.Where(r=>r.Group==GuestCaseOddsGroup.Classic).Sum(r=>r.Percentage),Is.EqualTo(6.666m).Within(.00000001m));
        Assert.IsFalse(odds.Rows.Any(r=>r.CharacterId=="cael"||r.CharacterId=="anuik"));
        Assert.AreEqual(40m,odds.Rows.Single(r=>r.Currency==PermanentCurrency.Earthcoins&&r.Group==GuestCaseOddsGroup.Resources).Percentage);
        string publicBefore=PublicRows(odds);
        pouch.CharacterOrder=pool.ToArray();pouch.CharacterRoll=9999;pouch.GroupRoll=9999;pouch.ResourceRoll=9999;
        Assert.AreEqual(publicBefore,PublicRows(GuestCaseOdds.ForSelected(profile,catalogue,pouch.Id)),"A probability view cannot disclose the recorded result or permutation.");
        Assert.IsFalse(typeof(GuestCaseOddsSnapshot).GetProperties().Any(p=>p.Name.Contains("Roll")||p.Name.Contains("Order")));
        foreach(var id in pool)Own(id);
        odds=GuestCaseOdds.ForSelected(profile,catalogue,pouch.Id);Assert.AreEqual(0,odds.CharacterPercentage);Assert.AreEqual(100m,odds.Rows.Sum(r=>r.Percentage));
    }
    [Test]public void HistoricalCharacterCasesRespectOwnershipAndOpenedReceiptsNeverInventCurrentOdds()
    {
        profile.Pouches.Add(new GuestPouchInstance{Id="character",Kind=GuestPouchKind.Character,CharacterId="cael",Configuration=Table(),CharacterRoll=8000});
        Assert.AreEqual(30m,GuestCaseOdds.ForSelected(profile,catalogue,"character").CharacterPercentage);
        Own("cael");Assert.AreEqual(0,GuestCaseOdds.ForSelected(profile,catalogue,"character").CharacterPercentage);
        profile.PouchOpenings.Add(new GuestPouchOpenReceipt{PouchId="character",RewardRulesVersion=0,RewardKind=GuestPouchRewardKind.Resources,
            Amounts=new[]{new PlayerMachineAmount{Currency=PermanentCurrency.Saturncoins,Amount=17}}});
        profile.Pouches[0].Configuration=null;
        var opened=GuestCaseOdds.ForSelected(profile,catalogue,"character");Assert.IsTrue(opened.IsOpened);
        Assert.AreEqual(17,opened.Rows.Single().Amount);Assert.AreEqual(PermanentCurrency.Saturncoins,opened.Rows.Single().Currency);
        Assert.AreEqual(0,opened.Rows.Single().Percentage,"A receipt reports the committed prize, not today's probabilities.");
    }
    [Test]public void RoadAndTutorialUseSeparateAcquisitionTablesAndSingleRemainingGroupReceivesTheWholeCharacterBranch()
    {
        profile.ProgressionPouches.Add(new GuestProgressionPouch{Id="road",Kind=GuestRoadRewardKind.FactionPouch,WorldId="naturalis",
            CharacterOrder=new[]{"cael","guarda-veterano"},EronyaWeight=1,LegacyWeight=99,Configuration=Table(35)});
        profile.TutorialPouches.Add(new GuestTutorialPouch{Id="tutorial",Configuration=Table(8)});
        var road=GuestCaseOdds.ForSelected(profile,catalogue,"road");Assert.AreEqual(20m,road.CharacterPercentage);
        Assert.IsTrue(road.Rows.Where(r=>r.CharacterId!=null).All(r=>r.Percentage==10m));
        Assert.AreEqual(35,road.Rows.Single(r=>r.Group==GuestCaseOddsGroup.Resources&&r.Currency==PermanentCurrency.Earthcoins).Amount);
        var tutorial=GuestCaseOdds.ForSelected(profile,catalogue,"tutorial");Assert.IsTrue(tutorial.IsTutorial);Assert.AreEqual(0,tutorial.CharacterPercentage);
        Assert.AreEqual(8,tutorial.Rows.Single(r=>r.Currency==PermanentCurrency.Earthcoins).Amount);Assert.AreEqual(100m,tutorial.Rows.Sum(r=>r.Percentage));
    }
}
