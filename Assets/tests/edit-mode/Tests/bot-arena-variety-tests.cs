using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class BotArenaVarietyTests
    {
        readonly List<MatchConfig> configs=new List<MatchConfig>();
        BotPreparationSettings settings;
        [TearDown] public void Cleanup(){foreach(var config in configs)UnityEngine.Object.DestroyImmediate(config);configs.Clear();}
        MatchConfig Config()
        {
            var config=MatchConfig.CreateDefault();configs.Add(config);settings=new BotPreparationSettings();
            var heroes=new HashSet<string>(new[]{"cael","drayven","korran","serya","alveyr","anuik","bugaloo","kazuru","tauris","popow","sepora"});
            // Stable IDs from the live progression catalogue; controlled prices isolate bot decisions from combat balance.
            var ids=GuestProgressionCatalogue.Worlds.SelectMany(w=>w.CharacterIds);
#if !ERONYA_BOT_BETA
            ids=ids.Concat(new[]{"miko"});
#endif
            config.Units=ids.Select(id=>new UnitDefinition {
                Id=id,IsMonster=heroes.Contains(id),UsesDocumentedRules=true,
                Ruleset=EronyaRoster.IsId(id)?CombatRuleset.Eronya:default(CombatRuleset),
                BaseCost=2,MaxHealth=60,Formation=FormationPreference.Middle,
                Tricks=Enumerable.Range(0,3).Select(i=>new TrickDefinition{Id=id+"-test-"+i,Cost=2}).ToArray()
            }).ToArray();
            return config;
        }
        static string State(PouchState pouch)=>pouch.Coins+"/"+pouch.Rerolls+"/"+
            string.Join(";",pouch.AllOwned.OrderBy(u=>u.Definition.Id,StringComparer.Ordinal).ThenBy(u=>u.Location).Select(u=>
                u.Definition.Id+":"+u.Location+":"+u.Deployment+":"+u.Copies+":"+u.Paid+":"+u.BankRefunded+":"+u.BankReservedCost+":"+string.Join(",",u.Tricks)))+
            "/"+string.Join(",",pouch.Offers.Select(o=>o?.UnitId??"-"));
        static void CheckEconomy(PouchState pouch,int totalIncome)
        {
            Assert.GreaterOrEqual(pouch.Coins,0);
            Assert.AreEqual(totalIncome,pouch.Coins+pouch.AllOwned.Sum(u=>u.Paid-u.BankRefunded),"Only configured income and actual refundable investment exist.");
            Assert.LessOrEqual(pouch.Owned.Values.Count(u=>!u.Definition.IsMonster&&u.Location==UnitLocation.Field),MatchConfig.MaxFieldWhelps);
            Assert.LessOrEqual(pouch.BankedUnits.Count(),MatchConfig.MaxBenchUnits);
            var field=pouch.Owned.Values.Where(u=>u.Location==UnitLocation.Field).ToArray();
            Assert.AreEqual(field.Length,field.Select(u=>u.Deployment).Distinct().Count());
            Assert.IsTrue(field.All(u=>pouch.Config.IsDeploymentLegal(pouch.Side,u.Deployment)));
            foreach(var id in pouch.SelectedWhelpIds)
                Assert.AreEqual(pouch.CopyLimit(id),pouch.CountOwnedCopies(id)+pouch.RemainingCopies(id),"Finite copy pool: "+id);
            foreach(var unit in pouch.AllOwned)
            {
                Assert.LessOrEqual(unit.TrickCount,unit.Definition.IsMonster?1:unit.Copies-1);
                for(int trick=0;trick<3;trick++)if(unit.Tricks[trick])Assert.IsTrue(pouch.AbilityAccess.Allows(unit.Definition,trick));
            }
        }

        [Test] public void CurrentArenaBoundariesIncludeEarlierWorldsButNeverFutureWorlds()
        {
            var config=Config();var stages=new[]{-1L,0,299,300,599,600,899,900,1199,1200,1499,1500,long.MaxValue};
            // Current faction sizes are 9, 10, 8, 8 and 9. The old 11/9/7/7/10 split only validates historical receipts.
            var expected=new[]{9,9,9,19,19,27,27,35,35,44,44,44,44};
            for(int index=0;index<stages.Length;index++)
            {
                var allowed=BotPouchGenerator.EligibleIds(stages[index]);
#if !ERONYA_BOT_BETA
                Assert.IsTrue(allowed.Contains("miko"));
                Assert.AreEqual(expected[index]+1,allowed.Count);
#else
                Assert.IsFalse(allowed.Contains("miko"));
                Assert.AreEqual(expected[index],allowed.Count);
#endif
                for(int seed=0;seed<64;seed++)
                {
                    var choice=BotPouchGenerator.CreateForTrophies(config,seed,stages[index]);
                    Assert.IsTrue(allowed.Contains(choice.MonsterId));Assert.IsTrue(choice.WhelpIds.All(allowed.Contains));
                    Assert.AreEqual(choice.WhelpIds.Count,choice.WhelpIds.Distinct().Count());
                    Assert.IsTrue(config.Get(choice.MonsterId).IsMonster);Assert.IsTrue(choice.WhelpIds.All(id=>!config.Get(id).IsMonster));
                }
            }
            Assert.IsFalse(BotPouchGenerator.EligibleIds(0).Contains("popow"),"Historical starter ownership must not bypass its current arena.");
        }

        [Test] public void NinetyPercentUsesNarrativeCategoryAndDoesNotExcludeTheOnlyInitialLeader()
        {
            var config=Config();config.TeamWhelpLimit=1;int leaders=0,eronys=0;
            for(int seed=1;seed<=2000;seed++)
            {
                var choice=BotPouchGenerator.CreateForTrophies(config,seed,0,"cael");
                if(EronyaRoster.IsId(choice.MonsterId))leaders++;
                if(EronyaRoster.IsId(choice.WhelpIds[0]))eronys++;
            }
            Assert.That(leaders,Is.InRange(1720,1880));Assert.That(eronys,Is.InRange(1720,1880));
            settings.EronyaHeroPercent=0;settings.EronyaPiecePercent=0;
            var legacy=BotPouchGenerator.CreateForTrophies(config,19,0,settings:settings);
            Assert.IsFalse(EronyaRoster.IsId(legacy.MonsterId));Assert.IsFalse(EronyaRoster.IsId(legacy.WhelpIds[0]));
            settings.EronyaHeroPercent=100;settings.EronyaPiecePercent=100;
            var modern=BotPouchGenerator.CreateForTrophies(config,19,0,"cael",settings);
            Assert.AreEqual("cael",modern.MonsterId);Assert.IsTrue(EronyaRoster.IsId(modern.WhelpIds[0]));
        }

        [Test] public void MissingGroupsFallBackInsideArenaAndAnEmptyEligibleCatalogFailsClearly()
        {
            foreach(bool eronya in new[]{false,true})
            {
                var config=Config();config.Units=config.Units.Where(u=>EronyaRoster.IsId(u.Id)==eronya).ToArray();
                var choice=BotPouchGenerator.CreateForTrophies(config,41,0);
                Assert.AreEqual(eronya,EronyaRoster.IsId(choice.MonsterId));
                Assert.IsTrue(choice.WhelpIds.All(BotPouchGenerator.EligibleIds(0).Contains));
            }
            var empty=Config();empty.Units=empty.Units.Where(u=>u.Id=="popow"||u.Id=="martio").ToArray();
            var error=Assert.Throws<ArgumentException>(()=>BotPouchGenerator.CreateForTrophies(empty,1,0));
            StringAssert.Contains("arena",error.Message);
        }

        [Test] public void SameSeedReplaysRosterEconomyAndDeploymentAcrossRounds()
        {
            var config=Config();var selection=BotPouchGenerator.CreateForTrophies(config,921,900);
            var replay=BotPouchGenerator.CreateForTrophies(config,921,900);
            Assert.AreEqual(selection.MonsterId,replay.MonsterId);CollectionAssert.AreEqual(selection.WhelpIds,replay.WhelpIds);
            var a=new PouchState(config,53,selection.MonsterId,BoardSide.Red,selection.WhelpIds);
            var b=new PouchState(config,53,replay.MonsterId,BoardSide.Red,replay.WhelpIds);
            int income=0;
            for(int round=1;round<=8;round++)
            {
                income+=config.IncomeForRound(round);Assert.IsTrue(a.BeginPreparation(round));Assert.IsTrue(b.BeginPreparation(round));
                BotPreparationPolicy.Prepare(a,921,settings);BotPreparationPolicy.Prepare(b,921,settings);
                Assert.AreEqual(State(a),State(b));CheckEconomy(a,income);CheckEconomy(b,income);
                a.EndPreparation();b.EndPreparation();
            }
        }

        [Test] public void DifferentSeedsVaryPurchasedTeamTricksAndPlacement()
        {
            var config=Config();var formations=new HashSet<string>();var teams=new HashSet<string>();var heroTricks=new HashSet<int>();
            config.RoundIncome=new[]{30};
            for(int seed=0;seed<64;seed++)
            {
                var selection=BotPouchGenerator.CreateForTrophies(config,seed,1200);
                teams.Add(selection.MonsterId+"/"+string.Join(",",selection.WhelpIds));
                var pouch=new PouchState(config,seed,selection.MonsterId,BoardSide.Red,selection.WhelpIds);pouch.BeginPreparation(1);
                var initial=pouch.Monster.Deployment;BotPreparationPolicy.Prepare(pouch,seed,settings);
                Assert.AreEqual(initial,pouch.Monster.Deployment,"First-round hero retains its public initial cell.");
                formations.Add(State(pouch));heroTricks.Add(pouch.Monster.ActiveHeroTrick);CheckEconomy(pouch,30);
            }
            Assert.Greater(teams.Count,40);Assert.Greater(formations.Count,40);Assert.IsTrue(new[]{0,1,2}.All(heroTricks.Contains));
        }

        [Test] public void RoleBandsAreSoftRandomAndSymmetricForBothSides()
        {
            var config=Config();var tank=config.Get("arboreo");tank.Formation=FormationPreference.Front;tank.MaxHealth=100;
            var melee=config.Get("guarda-veterano");melee.Formation=FormationPreference.Middle;melee.MaxHealth=60;
            var ranged=config.Get("antidota");ranged.AttackKind=AttackKind.Ranged;ranged.AttackRange=5;
            foreach(var side in new[]{BoardSide.Red,BoardSide.Blue})
            {
                var pouch=new PouchState(config,1,"cael",side,new[]{tank.Id,melee.Id,ranged.Id});
                var means=new List<double>();
                foreach(var definition in new[]{tank,melee,ranged})
                {
                    double total=0;var columns=new HashSet<int>();var rows=new HashSet<int>();
                    for(int seed=0;seed<1200;seed++)
                    {
                        Assert.IsTrue(BotPreparationPolicy.TryChooseCell(pouch,new OwnedUnit(definition),new System.Random(seed),null,out var cell));
                        total+=side==BoardSide.Red?4-cell.y:cell.y-5;columns.Add(cell.x);rows.Add(cell.y);
                    }
                    means.Add(total/1200);Assert.AreEqual(6,columns.Count);Assert.AreEqual(5,rows.Count,"Soft bands never prohibit another legal row.");
                }
                Assert.Less(means[0],means[1]-.5);Assert.Less(means[1],means[2]-.5);
            }
        }

        [Test] public void EveryUnavailableOrOccupiedCellIsExcludedAndSingleFreeCellIsUsed()
        {
            var config=Config();var pouch=new PouchState(config,1,"cael",BoardSide.Red,new[]{"arboreo"});
            var candidate=new OwnedUnit(config.Get("arboreo"));var free=new Vector2Int(5,0);
            Assert.IsTrue(BotPreparationPolicy.TryChooseCell(pouch,candidate,new System.Random(3),(u,c)=>c==free,out var cell));
            Assert.AreEqual(free,cell);
            Assert.IsFalse(BotPreparationPolicy.TryChooseCell(pouch,candidate,new System.Random(3),(u,c)=>c==pouch.Monster.Deployment,out _));
            Assert.IsFalse(BotPreparationPolicy.TryChooseCell(pouch,candidate,new System.Random(3),(u,c)=>false,out _));
        }

        [Test] public void RestrictedTricksZeroBudgetAndLockedPositionsRemainLegal()
        {
            var config=Config();config.RoundIncome=new[]{4,0};
            var access=AbilityAccessSnapshot.Create(config,Array.Empty<AbilityAccessEntry>());
            var pouch=new PouchState(config,1,"cael",BoardSide.Red,new[]{"arboreo","guarda-veterano"},access);
            pouch.BeginPreparation(1);BotPreparationPolicy.Prepare(pouch,1,settings);CheckEconomy(pouch,4);
            Assert.IsTrue(pouch.AllOwned.All(u=>u.TrickCount==0));
            var positions=pouch.Owned.Values.ToDictionary(u=>u.Definition.Id,u=>u.Deployment);
            foreach(var unit in pouch.Owned.Values)unit.MarkedPositionRound=1;
            pouch.EndPreparation();pouch.BeginPreparation(2);BotPreparationPolicy.Prepare(pouch,1,settings);
            CheckEconomy(pouch,4);foreach(var unit in pouch.Owned.Values)Assert.AreEqual(positions[unit.Definition.Id],unit.Deployment);
            Assert.IsTrue(pouch.AllOwned.All(u=>u.TrickCount==0));
        }

        [Test] public void DeploysBankReservationByPayingItsRealCost()
        {
            var config=Config();config.RoundIncome=new[]{2};
            var access=AbilityAccessSnapshot.Create(config,Array.Empty<AbilityAccessEntry>());
            var pouch=new PouchState(config,1,"cael",BoardSide.Red,new[]{"arboreo"},access);pouch.BeginPreparation(1);
            int slot=Enumerable.Range(0,pouch.Offers.Count).First(i=>pouch.Offers[i]!=null);
            var offer=pouch.Offers[slot];Assert.IsTrue(pouch.TryBuyAndPlace(slot,offer.Token,UnitLocation.Bench,Vector2Int.zero,out _));
            Assert.AreEqual(2,pouch.Coins);Assert.AreEqual(0,pouch.Owned[offer.UnitId].Paid);
            BotPreparationPolicy.Prepare(pouch,4,settings);
            Assert.AreEqual(UnitLocation.Field,pouch.Owned[offer.UnitId].Location);Assert.AreEqual(0,pouch.Coins);
            Assert.AreEqual(2,pouch.Owned[offer.UnitId].Paid);CheckEconomy(pouch,2);
        }

        [Test] public void SalesAndReplacementUseRefundsWithoutCreatingCurrencyOrCopies()
        {
            var config=Config();config.RoundIncome=new[]{60};settings.ReplacementPercent=100;
            settings.MaximumRerolls=4;int replacements=0;
            for(int seed=0;seed<24;seed++)
            {
                var team=BotPouchGenerator.CreateForTrophies(config,seed,1200);
                var pouch=new PouchState(config,seed,team.MonsterId,BoardSide.Red,team.WhelpIds);
                var previous=new HashSet<string>();
                for(int round=1;round<=4;round++)
                {
                    pouch.BeginPreparation(round);BotPreparationPolicy.Prepare(pouch,seed,settings);
                    if(round>1&&previous.Except(pouch.Owned.Keys).Any())replacements++;
                    previous=new HashSet<string>(pouch.Owned.Keys);CheckEconomy(pouch,60*round);pouch.EndPreparation();
                }
            }
            Assert.Greater(replacements,0,"The policy must actually exercise a legal replacement, not merely expose unused APIs.");
        }

        [Test] public void EndedPreparationCannotSpendMoveOrReroll()
        {
            var config=Config();var pouch=new PouchState(config,4,"cael",BoardSide.Red,new[]{"arboreo"});
            pouch.BeginPreparation(1);pouch.EndPreparation();var before=State(pouch);
            BotPreparationPolicy.Prepare(pouch,42);Assert.AreEqual(before,State(pouch));
        }

        [Test] public void FullTerritoryExchangesTwoSimilarRolesWithoutMovingLockedHeroOrSpending()
        {
            var config=Config();config.RoundIncome=new[]{4,0};config.RedDeployment=new[]{new Vector2Int(1,4),new Vector2Int(2,4),new Vector2Int(3,4)};
            settings.MaximumRerolls=0;settings.ExchangePercent=100;
            var access=AbilityAccessSnapshot.Create(config,Array.Empty<AbilityAccessEntry>());
            var pouch=new PouchState(config,1,"cael",BoardSide.Red,new[]{"arboreo","guarda-veterano"},access);
            pouch.BeginPreparation(1);BotPreparationPolicy.Prepare(pouch,1,settings);
            Assert.AreEqual(3,pouch.Owned.Count);var first=pouch.Owned["arboreo"];var second=pouch.Owned["guarda-veterano"];
            var a=first.Deployment;var b=second.Deployment;var hero=pouch.Monster.Deployment;pouch.Monster.MarkedPositionRound=1;
            pouch.EndPreparation();pouch.BeginPreparation(2);BotPreparationPolicy.Prepare(pouch,1,settings);
            Assert.AreEqual(b,first.Deployment);Assert.AreEqual(a,second.Deployment);Assert.AreEqual(hero,pouch.Monster.Deployment);
            CheckEconomy(pouch,4);
        }

        [Test] public void ZeroCostCatalogueStillStopsWithFiniteCopiesAndSlots()
        {
            var config=Config();config.RoundIncome=new[]{0};
            foreach(var unit in config.Units){unit.BaseCost=0;foreach(var trick in unit.Tricks)trick.Cost=0;}
            var team=BotPouchGenerator.CreateForTrophies(config,19,1200);
            var pouch=new PouchState(config,19,team.MonsterId,BoardSide.Red,team.WhelpIds);pouch.BeginPreparation(1);
            BotPreparationPolicy.Prepare(pouch,19,settings);CheckEconomy(pouch,0);
            Assert.LessOrEqual(4-pouch.Rerolls,settings.MaximumRerolls);
        }
    }
}
