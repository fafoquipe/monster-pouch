using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    // Native Unity integration suite. The portable policy runner deliberately does not execute these cases.
    public sealed class BotArenaMatchPrivacyTests
    {
        GameObject root;MatchConfig config;
        MatchController Create(long trophies=0,bool online=false)
        {
            root=new GameObject("bot-arena-privacy");var board=root.AddComponent<BoardManager>();
            var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
            config=MatchConfig.CreateDocumented();var match=root.AddComponent<MatchController>();match.enabled=false;
            match.Configure(config,board,mapper);match.CurrentLocalTrophies=()=>trophies;
            Assert.IsTrue(online?match.StartOnlineMatch(BoardSide.Blue,"cael",new[]{"arboreo"},"drayven",new[]{"titanica"},701):
                match.StartMatch("cael",new[]{"arboreo","guarda-veterano"},701),match.Notice);
            return match;
        }
        [TearDown] public void Cleanup()
        {if(root!=null)UnityEngine.Object.DestroyImmediate(root);if(config!=null)UnityEngine.Object.DestroyImmediate(config);Time.timeScale=1;}
        static List<PreparationShadowPosition> Shadows(MatchController match)
        {var result=new List<PreparationShadowPosition>();match.CollectPreparationShadows(match.RivalSide,result);return result;}
        static string History(MatchController match)=>string.Join(";",Shadows(match).Select(x=>x.FigureId+":"+x.Cell));
        static string PrivateState(PouchState owner)=>owner.Coins+"/"+owner.Rerolls+"/"+string.Join(";",owner.AllOwned.Select(u=>
            u.Definition.Id+":"+u.Location+":"+u.Deployment+":"+u.Paid+":"+string.Join(",",u.Tricks)));

        [Test] public void LiveCatalogueAndCurrentTrophyProviderConstrainEveryBotChoice()
        {
            var match=Create();Assert.AreEqual(45,match.Config.Units.Length);
            foreach(long trophies in new[]{0L,299,300,600,900,1200,1500})
            {
                match.Menu();match.CurrentLocalTrophies=()=>trophies;
                Assert.IsTrue(match.StartMatch("cael",new[]{"arboreo"},113),match.Notice);
                Assert.AreEqual(trophies,match.BotArenaTrophies);
                var allowed=BotPouchGenerator.EligibleIds(trophies);
                Assert.IsTrue(allowed.Contains(match.Bot.Monster.Definition.Id));Assert.IsTrue(match.Bot.SelectedWhelpIds.All(allowed.Contains));
                Assert.IsTrue(match.Bot.AllOwned.All(u=>allowed.Contains(u.Definition.Id)));
            }
            match.Menu();match.CurrentLocalTrophies=()=>0;Assert.IsTrue(match.StartMatch("cael",new[]{"arboreo"},113));
            Assert.AreEqual(0,match.BotArenaTrophies,"Dropping back to Naturalis cannot retain a high-arena bot pool.");
        }

#if !ERONYA_BOT_BETA
        [Test] public void MikoCanBeBoughtAndFightForTheBotBeforePlayerUnlock()
        {
            var match=Create();
            const string id="miko";
            var config=match.Config;
            Assert.IsFalse(config.Get(id).IsMonster);
            Assert.IsFalse(EronyaRoster.IsId(id));
            Assert.IsFalse(MonsterPouch.Gameplay.Profiles.GuestProgressionCatalogue.RoadWorlds.Any(w=>w.CharacterIds.Contains(id)));
            for(int seed=1;seed<=128;seed++)
            {
                match.Menu();
                Assert.IsTrue(match.StartMatch("cael",new[]{"arboreo"},seed),match.Notice);
                var bot=match.Bot;
                Assert.IsFalse(match.Player.SelectedWhelpIds.Contains(id));
                Assert.IsFalse(match.Player.Owned.ContainsKey(id));
                if(!bot.Owned.TryGetValue(id,out var miko)||miko.Location!=UnitLocation.Field)continue;
                Assert.AreEqual(1,bot.SelectedWhelpIds.Count(piece=>piece==id));
                Assert.AreEqual(0,match.BotArenaTrophies);
                Assert.IsTrue(config.IsDeploymentLegal(BoardSide.Red,miko.Deployment));
                Assert.GreaterOrEqual(miko.Paid,config.Get(id).BaseCost);
                Assert.AreEqual(bot.CopyLimit(id),bot.CountOwnedCopies(id)+bot.RemainingCopies(id));
                Assert.AreEqual(config.IncomeForRound(1),bot.Coins+bot.AllOwned.Sum(u=>u.Paid-u.BankRefunded));
                Assert.IsFalse(match.Actors.ContainsKey(miko));
                Assert.IsNull(match.InspectOpponent(id));
                TestContext.WriteLine("Bot deployed Miko in round 1 with match seed "+seed+" at "+miko.Deployment);
                match.Ready();
                Assert.AreEqual(MatchPhase.Combat,match.Phase);
                Assert.AreEqual(BoardSide.Red,match.Actors[miko].Side);
                Assert.IsTrue(match.PreviousOpponent.Any(unit=>unit.UnitId==id));
                return;
            }
            Assert.Fail("The normal bot never deployed Miko from the Naturalis roster.");
        }
#endif

        [Test] public void InitialHeroRemainsAtDefaultAndNewBotPurchasesHaveNoPreparationActorsOrInspection()
        {
            var match=Create();var hero=match.Bot.Monster;
            Assert.AreEqual(match.Config.FormationCells(hero.Definition,match.RivalSide)[0],hero.Deployment);
            Assert.AreEqual(hero.Deployment,match.InitialOpponent.Position);Assert.AreEqual(1,Shadows(match).Count);
            Assert.IsTrue(match.Actors.Values.All(a=>a.Side==match.LocalSide));
            Assert.IsFalse(match.InspectOpponent(hero.Definition.Id).Tricks.Any(t=>t));
            foreach(var id in match.Bot.SelectedWhelpIds)Assert.IsNull(match.InspectOpponent(id));
            string before=PrivateState(match.Bot);match.RunBot(match.Bot);Assert.AreEqual(before,PrivateState(match.Bot),"One decision turn per pouch and round.");
        }

        [Test] public void RoundTwoShowsOnlyRevealedPreviousDeploymentAndTricks()
        {
            var match=Create(600);match.Ready();
            string revealed=string.Join(";",match.PreviousOpponent.Select(x=>x.UnitId+":"+x.Position));
            var previous=match.PreviousOpponent.Select(x=>new{ x.UnitId,Tricks=(bool[])x.Inspection.Tricks.Clone() }).ToArray();
            match.Simulation.Stop();typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.RoundResult);match.NextRound();
            Assert.AreEqual(2,match.Round);Assert.AreEqual(revealed,History(match));
            foreach(var unit in previous)CollectionAssert.AreEqual(unit.Tricks,match.InspectOpponent(unit.UnitId).Tricks);
            Assert.IsTrue(match.Actors.Values.All(a=>a.Side==match.LocalSide));
            Assert.IsTrue(match.Bot.Owned.Values.All(u=>u.Location!=UnitLocation.Field || match.Config.IsDeploymentLegal(match.RivalSide,u.Deployment)));
        }

        [Test] public void OnlineOpponentCannotBeDrivenByLocalBotPolicy()
        {
            var match=Create(0,true);var rival=match.Bot;string before=PrivateState(rival);
            string onlineBalance=JsonUtility.ToJson(match.Config);
            match.LocalBotSettings=new BotPreparationSettings{EronyaHeroPercent=0,EronyaPiecePercent=0};
            var offers=rival.Offers.Select(o=>o?.Token).ToArray();match.RunBot(rival);match.RunBot(match.Player);
            Assert.AreEqual(before,PrivateState(rival));CollectionAssert.AreEqual(offers,rival.Offers.Select(o=>o?.Token));
            Assert.AreEqual("drayven",rival.Monster.Definition.Id);CollectionAssert.AreEqual(new[]{"titanica"},rival.SelectedWhelpIds);
            Assert.AreEqual(onlineBalance,JsonUtility.ToJson(match.Config),"Local preferences cannot change the online balance fingerprint.");
        }

        [Test] public void BoardAdapterExcludesBlockedReservedAndOccupiedCells()
        {
            var match=Create();var board=match.Board;match.Config.RoundIncome=new[]{100};
            var pouch=new PouchState(match.Config,50,"cael",BoardSide.Red,new[]{"arboreo"});pouch.BeginPreparation(1);
            var occupied=new Vector2Int(0,0);var reserved=new Vector2Int(1,0);var blocked=new Vector2Int(2,0);var onlyFree=new Vector2Int(5,0);
            var intruderRoot=new GameObject("bot-cell-occupant");intruderRoot.transform.SetParent(root.transform);
            var actor=intruderRoot.AddComponent<WhelpUnit>();actor.Initialize("cell-test",BoardSide.Red,UnitStats.FromDefinition(match.Config.Get("arboreo")));
            Assert.IsTrue(board.TryOccupyCell(actor,occupied.x,occupied.y));Assert.IsTrue(board.TryReserveCell(actor,board.GetCell(reserved.x,reserved.y)));
            foreach(var cell in match.Config.RedDeployment.Where(c=>c!=occupied&&c!=reserved&&c!=onlyFree&&c!=pouch.Monster.Deployment))
                Assert.IsTrue(board.TrySetCellBlocked(cell.x,cell.y,true));
            typeof(MatchController).GetProperty("Bot").SetValue(match,pouch);
            match.RunBot(pouch);
            Assert.IsTrue(pouch.Owned.Values.Where(u=>!u.Definition.IsMonster&&u.Location==UnitLocation.Field).All(u=>u.Deployment==onlyFree));
            Assert.AreEqual(2,pouch.Owned.Count);Assert.IsTrue(board.GetCell(blocked.x,blocked.y).IsBlocked);
            Assert.AreSame(actor,board.GetCell(occupied.x,occupied.y).OccupiedBy);Assert.AreSame(actor,board.GetCell(reserved.x,reserved.y).ReservedBy);
        }

        [Test] public void InvalidArenaCatalogueRejectsStartWithoutSilentlyStartingUnrestrictedBot()
        {
            var match=Create();match.Menu();match.Config.Units=match.Config.Units.Where(u=>u.Id=="popow"||u.Id=="bugui").ToArray();
            match.CurrentLocalTrophies=()=>0;
            Assert.IsFalse(match.StartMatch("popow",new[]{"bugui"},12));StringAssert.Contains("arena",match.Notice);
            Assert.AreEqual(MatchPhase.Menu,match.Phase);Assert.IsNull(match.Bot);
        }
    }
}
