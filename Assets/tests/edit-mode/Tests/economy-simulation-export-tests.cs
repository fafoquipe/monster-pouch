using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Machines;
using NUnit.Framework;
using UnityEngine;

public sealed class EconomySimulationExportTests
{
    [Serializable] public sealed class Character { public string Id,Faction;public int Category; }
    [Serializable] public sealed class Reward {
        public long Earth,Sun,Saturn;public string ProductId,WorldId;public int RequiredTrophies;
    }
    [Serializable] public sealed class Export {
        public Character[] Characters;public string[] InitialCharacters,TutorialMonsterChoices;
        public Reward[] Welcome,Recurring,Road,Challenge;
        public int[] TrophyLosses;public int WinTrophies,BattleFreePouches,BattleResets,BattleSlotsPerReset;
        public long WinEarth,WinSun,WelcomeSaturn;
    }
    static Reward Coins(PlayerMachineAmount[] amounts) => new Reward {
        Earth=amounts.Where(a=>a.Currency==PermanentCurrency.Earthcoins).Sum(a=>a.Amount),
        Sun=amounts.Where(a=>a.Currency==PermanentCurrency.Suncoins).Sum(a=>a.Amount),
        Saturn=amounts.Where(a=>a.Currency==PermanentCurrency.Saturncoins).Sum(a=>a.Amount)
    };
    [Test] public void ExportTheProductionCatalogueAndRewardPoliciesForSimulation()
    {
        var source=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
        Assert.That(source,Is.Not.Null);var config=source.CreateRuntimeConfig();
        try {
            EconomyCharacterCatalog.Validate(config);
            var sources=GuestRewardSourceConfig.LoadDefault();
            var tutorial=typeof(LocalGuestProfileStore).GetMethod("CreateQuickTutorialRewardOrder",BindingFlags.Static|BindingFlags.NonPublic);
            Assert.That(tutorial,Is.Not.Null);
            var samples=new List<string[]>();
            for(int seed=0;seed<100;seed++) {
                var rng=new System.Random(seed);Func<int,int> roll=rng.Next;
                samples.Add(((IEnumerable<string>)tutorial.Invoke(null,new object[]{roll})).ToArray());
            }
            var common=samples.Aggregate((left,right)=>left.Intersect(right).ToArray());
            var varying=samples.SelectMany(a=>a).Except(common).Distinct().OrderBy(a=>a).ToArray();
            var initial=StarterRoster.QuickMonsters.Concat(StarterRoster.QuickWhelps).Concat(common).Distinct().OrderBy(a=>a).ToArray();
            Assert.That(initial.Length,Is.EqualTo(7));Assert.That(varying.Length,Is.EqualTo(4));
            var policy=GuestTrophyLadder.CreatePolicy();
            var victoryMethod=typeof(GuestMatchVictoryReward).GetMethod("Amounts",BindingFlags.NonPublic|BindingFlags.Static);
            var victory=Coins((PlayerMachineAmount[])victoryMethod.Invoke(null,null));
            var export=new Export {
                Characters=config.Units.Select(u=>new Character {Id=u.Id,Faction=EconomyCharacterCatalog.FactionOf(u.Id),Category=(int)EconomyCharacterCatalog.CategoryOf(u)}).ToArray(),
                InitialCharacters=initial,TutorialMonsterChoices=varying,
                Welcome=Enumerable.Range(1,7).Select(day=>{var r=Coins(GuestFirstWeek.Amounts(day));r.ProductId=sources.Welcome[day-1].ProductId;return r;}).ToArray(),
                Recurring=Enumerable.Range(1,7).Select(day=>{var sourceReward=GuestDailyGifts.Reward(day);var r=Coins(sourceReward.Amounts);r.ProductId=sourceReward.ProductId;return r;}).ToArray(),
                Road=GuestProgressionCatalogue.Milestones.Select(m=>new Reward {
                    RequiredTrophies=m.RequiredTrophies,WorldId=m.Reward.Kind==GuestRoadRewardKind.FactionPouch?m.WorldId:null,
                    ProductId=m.Reward.Kind==GuestRoadRewardKind.BasicPouch?"general":m.Reward.Kind==GuestRoadRewardKind.FactionPouch?"faction":m.Reward.Kind==GuestRoadRewardKind.RoyalPouch?"royal":null,
                    Earth=m.Reward.Kind==GuestRoadRewardKind.Currency&&m.Reward.Currency==PermanentCurrency.Earthcoins?m.Reward.Amount:0,
                    Sun=m.Reward.Kind==GuestRoadRewardKind.Currency&&m.Reward.Currency==PermanentCurrency.Suncoins?m.Reward.Amount:0
                }).ToArray(),
                Challenge=Enumerable.Range(1,12).Select(w=>{var r=ScheduledChallenge.Reward(w);return new Reward {Earth=r.Earthkens,Sun=r.Sunkens,Saturn=r.Saturnkens,ProductId=r.GeneralPouches==1?"general":null};}).ToArray(),
                TrophyLosses=policy.Stages.Select(s=>checked((int)s.DefeatLossOverride.Value)).ToArray(),WinTrophies=checked((int)policy.DifferenceBands[0].WinGain),
                BattleFreePouches=GuestPouchRoomPolicy.FreePouchesPerUtcDay,BattleResets=GuestPouchRoomPolicy.ResetsPerUtcDay,BattleSlotsPerReset=GuestPouchRoomPolicy.Capacity,
                WinEarth=victory.Earth,WinSun=victory.Sun,WelcomeSaturn=GuestPermanentEconomy.WelcomeSaturnkens
            };
            Assert.That(export.Road.Sum(r=>r.Earth),Is.EqualTo(4500));Assert.That(export.Road.Sum(r=>r.Sun),Is.EqualTo(4500));
            Assert.That(export.Challenge.Sum(r=>r.Earth),Is.EqualTo(1200));Assert.That(export.Challenge.Sum(r=>r.Sun),Is.EqualTo(1200));
            var path=Environment.GetEnvironmentVariable("MOE_ECONOMY_EXPORT");
            if(string.IsNullOrEmpty(path))path=Path.Combine(Application.temporaryCachePath,"economy-production-export.json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,JsonUtility.ToJson(export,true));
            TestContext.WriteLine("Economy production export: "+path);
        } finally {UnityEngine.Object.DestroyImmediate(config);}
    }
}
