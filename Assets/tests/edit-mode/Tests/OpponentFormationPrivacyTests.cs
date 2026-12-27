using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class OpponentFormationPrivacyTests
    {
        readonly List<GameObject> roots=new List<GameObject>();
        readonly List<MatchConfig> configs=new List<MatchConfig>();
        [TearDown] public void Cleanup()
        {
            foreach(var root in roots)if(root!=null)Object.DestroyImmediate(root);
            foreach(var config in configs)if(config!=null)Object.DestroyImmediate(config);
            roots.Clear();configs.Clear();Time.timeScale=1;
        }
        MatchController Create(bool online,BoardSide side=BoardSide.Blue)
        {
            var root=new GameObject("previous-deployment-privacy");roots.Add(root);
            var board=root.AddComponent<BoardManager>();var mapper=root.AddComponent<BoardWorldMapper>();
            mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
            var config=MatchConfig.CreateDocumented();configs.Add(config);
            var match=root.AddComponent<MatchController>();match.enabled=false;match.Configure(config,board,mapper);
            if(online)Assert.IsTrue(match.StartOnlineMatch(side,"bugaloo",new[]{"stein"},"anuik",new[]{"kayon"},1906));
            else Assert.IsTrue(match.StartMatch("bugaloo",new[]{"stein"},1906));
            return match;
        }
        static List<PreparationShadowPosition> Visible(MatchController match)
        {var result=new List<PreparationShadowPosition>();match.CollectPreparationShadows(match.RivalSide,result);return result;}
        static void Begin(MatchController match,PreparationCommand[] commands=null)
        {
            if(!match.IsOnline){match.Ready();return;}
            Assert.IsTrue(match.SetReady(true));match.SetOpponentReady();
            Assert.IsTrue(match.RevealOpponent(commands??Array.Empty<PreparationCommand>(),match.Round));
            Assert.IsTrue(match.StartOnlineCombat(match.Round));
        }
        static void Next(MatchController match)
        {
            // Deliberately choose an end-of-round barrier without depending on damage,
            // revives or balance. Actual combat actors and moves remain the production ones.
            match.Simulation.Stop();
            typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.RoundResult);
            if(match.IsOnline)Assert.IsTrue(match.NextOnlineRound(match.Round));else match.NextRound();
            Assert.AreEqual(MatchPhase.Preparation,match.Phase);
        }
        static Vector2Int FreeDeployment(MatchController match,PouchState pouch)=>match.Config.FormationCells(pouch.Monster.Definition,pouch.Side)
            .First(p=>p!=pouch.Monster.Deployment&&!pouch.Owned.Values.Any(u=>u.Location==UnitLocation.Field&&u.Deployment==p));

        static void AssertInitialHero(MatchController match)
        {
            string id=match.Bot.Monster.Definition.Id;
            var expected=match.Config.FormationCells(match.Bot.Monster.Definition,match.RivalSide).First();
            var visible=Visible(match);Assert.AreEqual(1,visible.Count);Assert.AreEqual(id,visible.Single().FigureId);
            Assert.AreEqual(expected,visible.Single().Cell);Assert.NotNull(match.InitialOpponent);
            Assert.AreEqual(0,match.InitialOpponent.Round);Assert.AreEqual(expected,match.InitialOpponent.Position);
            var inspection=match.InspectOpponent(id);Assert.NotNull(inspection);Assert.AreEqual(expected,inspection.Deployment);
            Assert.IsFalse(inspection.Tricks.Any(t=>t),"Initial hero is frozen before bot purchases.");
            foreach(string whelp in match.Bot.SelectedWhelpIds)Assert.IsNull(match.InspectOpponent(whelp));
        }

        [TestCase(false,BoardSide.Blue)]
        [TestCase(true,BoardSide.Blue)]
        [TestCase(true,BoardSide.Red)]
        public void FirstPreparationFreezesDefaultHeroBeforeMovesPurchasesAndCallerMutations(bool online,BoardSide side)
        {
            var match=Create(online,side);AssertInitialHero(match);var unit=match.Bot.Monster;
            var initial=match.InitialOpponent.Position;
            var changed=match.Config.FormationCells(unit.Definition,match.RivalSide)
                .First(p=>p!=initial&&p!=unit.Deployment&&!match.Bot.Owned.Values.Any(u=>u.Location==UnitLocation.Field&&u.Deployment==p));
            unit.UpgradePurchasedRound=match.Round;
            Assert.IsTrue(match.Bot.TrySetLocation(unit.Definition.Id,UnitLocation.Field,changed,out _));
            int index=Array.FindIndex(unit.Tricks,t=>t);
            if(online)
            {
                match.Bot.AddCombatCoins(1000);
                index=Enumerable.Range(0,unit.Tricks.Length).First(i=>match.Bot.CanUpgradeMonster(i));
                Assert.IsTrue(match.Bot.TryUpgradeMonster(index,out _));
                Assert.IsTrue(unit.Tricks[index]);AssertInitialHero(match);
                int slot=Enumerable.Range(0,match.Bot.Offers.Count).First(i=>match.Bot.Offers[i]!=null&&match.Bot.GetOfferCost(i)>=0);
                var offer=match.Bot.Offers[slot];Assert.IsTrue(match.Bot.TryBuy(slot,offer.Token,out _));
                var whelp=match.Bot.Owned[offer.UnitId];
                var whelpCell=match.Config.FormationCells(whelp.Definition,match.RivalSide)
                    .First(p=>!match.Bot.Owned.Values.Any(u=>u.Location==UnitLocation.Field&&u.Deployment==p));
                Assert.IsTrue(match.Bot.TrySetLocation(offer.UnitId,UnitLocation.Field,whelpCell,out _));
                AssertInitialHero(match);Assert.IsNull(match.InspectOpponent(offer.UnitId));
            }
            AssertInitialHero(match);
            var copy=match.InspectOpponent(unit.Definition.Id);copy.Deployment=changed;copy.Tricks[0]=true;copy.Definition.Damage=-1;
            var echo=match.InitialOpponent.Inspection;echo.Tricks[0]=true;echo.Deployment=changed;
            AssertInitialHero(match);Assert.AreNotEqual(-1,match.InspectOpponent(unit.Definition.Id).Definition.Damage);
            Begin(match);Assert.IsNull(match.InitialOpponent);Assert.IsEmpty(Visible(match));
            Assert.AreEqual(changed,match.Actors[unit].CurrentCell.Coordinates,"The first battle reveals the newly chosen deployment.");
            Next(match);Assert.AreEqual(changed,Visible(match).Single(p=>p.FigureId==unit.Definition.Id).Cell);
            if(index>=0)Assert.IsTrue(match.InspectOpponent(unit.Definition.Id).Tricks[index]);Assert.AreNotEqual(initial,changed);
        }

        [TestCase(false,BoardSide.Blue)]
        [TestCase(true,BoardSide.Blue)]
        [TestCase(true,BoardSide.Red)]
        public void PreviousDeploymentSurvivesFinalCombatPositionCurrentMovesAndSummons(bool online,BoardSide side)
        {
            var match=Create(online,side);string id=match.Bot.Monster.Definition.Id;
            AssertInitialHero(match);
            Begin(match);var deployment=match.Bot.Monster.Deployment;
            var captured=match.PreviousOpponent.Select(e=>(e.UnitId,e.Position,e.Round)).ToArray();
            var actor=match.Actors[match.Bot.Monster];
            var final=match.Config.BlueDeployment.Concat(match.Config.RedDeployment)
                .First(p=>p!=deployment&&match.Board.GetCell(p.x,p.y).OccupiedBy==null);
            Assert.IsTrue(match.Board.TryRepositionUnit(actor,match.Board.GetCell(final.x,final.y)));
            Assert.AreNotEqual(deployment,actor.CurrentCell.Coordinates);
            Next(match);Assert.AreEqual(2,match.Round);
            CollectionAssert.AreEqual(captured,match.PreviousOpponent.Select(e=>(e.UnitId,e.Position,e.Round)).ToArray());
            var history=Visible(match);Assert.AreEqual(deployment,history.Single(p=>p.FigureId==id).Cell);
            var changed=FreeDeployment(match,match.Bot);
            // Keep this test about private positioning, independent of the bot's
            // random first upgrade and its following-round movement restriction.
            match.Bot.Monster.UpgradePurchasedRound=match.Round;
            Assert.IsTrue(match.Bot.TrySetLocation(id,UnitLocation.Field,changed,out _));
            var summonRoot=new GameObject("private-current-summon");summonRoot.transform.SetParent(match.transform);
            var summon=summonRoot.AddComponent<WhelpUnit>();var definition=DocumentedRoster.CreateAnuik();
            summon.Initialize("private-instance",match.RivalSide,UnitStats.FromDefinition(definition),true);
            Assert.IsTrue(match.Board.TryOccupyCell(summon,final.x,final.y));
            var record=new OwnedUnit(definition){Location=UnitLocation.Field,Deployment=final};
            var actors=(Dictionary<OwnedUnit,BattleUnit>)typeof(MatchController).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(match);
            actors.Add(record,summon);
            var after=Visible(match);CollectionAssert.AreEqual(history.Select(p=>(p.Token,p.Cell,p.FigureId)),after.Select(p=>(p.Token,p.Cell,p.FigureId)));
            Assert.AreEqual(deployment,match.InspectOpponent(id).Deployment);
            actors.Remove(record);match.Board.ReleaseUnit(summon);Object.DestroyImmediate(summonRoot);
            Begin(match);Assert.IsEmpty(Visible(match));Assert.IsNull(match.InspectOpponent(id));
            Assert.AreEqual(changed,match.Actors[match.Bot.Monster].CurrentCell.Coordinates,"New deployment is revealed at combat start.");
            Next(match);Assert.AreEqual(changed,Visible(match).Single(p=>p.FigureId==id).Cell);
            match.Menu();Assert.IsEmpty(match.PreviousOpponent);Assert.IsNull(match.InitialOpponent);
            Assert.IsTrue(match.StartMatch("bugaloo",new[]{"stein"},2011));AssertInitialHero(match);
        }

        [TestCase(false)] [TestCase(true)]
        public void PreparationInspectionFreezesLoadoutNestedDefinitionsAndPersistentEffects(bool online)
        {
            var match=Create(online);var unit=match.Bot.Monster;
            unit.Tricks[0]=true;unit.RecordTrickPurchase(0,1);unit.PersistentDamageBonus=7;
            unit.PersistentRuleEffects.Add("history",new OwnedUnit.PersistentRuleModifier{Amount=3});
            Begin(match);Next(match);
            var prior=match.InspectOpponent(unit.Definition.Id);Assert.NotNull(prior);
            int damage=prior.Definition.Damage;string trickName=prior.Definition.Tricks[0].Name;
            unit.Tricks[1]=true;unit.RecordTrickPurchase(1,2);unit.PersistentDamageBonus=99;
            unit.PersistentRuleEffects["history"].Amount=77;
            unit.Definition.Damage+=100;unit.Definition.Tricks[0].Name="private next loadout";
            var current=match.InspectOpponent(unit.Definition.Id);
            Assert.AreEqual(prior.Tricks,current.Tricks);Assert.IsFalse(current.Tricks[1]);Assert.AreEqual(0,current.TrickPurchasedRound(1));
            Assert.AreEqual(7,current.PersistentDamageBonus);Assert.AreEqual(3,current.PersistentRuleEffects["history"].Amount);
            Assert.AreEqual(damage,current.Definition.Damage);Assert.AreEqual(trickName,current.Definition.Tricks[0].Name);
            current.Tricks[0]=false;current.PersistentDamageBonus=-1;current.Definition.Damage=-1;
            current.Definition.Tricks[0].Name="caller mutation";current.PersistentRuleEffects["history"].Amount=-1;
            var echo=match.PreviousOpponent.Single(e=>e.UnitId==unit.Definition.Id).Inspection;
            echo.Tricks[0]=false;echo.Definition.Damage=-2;echo.PersistentRuleEffects.Clear();
            var untouched=match.InspectOpponent(unit.Definition.Id);
            Assert.IsTrue(untouched.Tricks[0]);Assert.AreEqual(damage,untouched.Definition.Damage);
            Assert.AreEqual(trickName,untouched.Definition.Tricks[0].Name);Assert.AreEqual(3,untouched.PersistentRuleEffects["history"].Amount);
            Begin(match);Next(match);
            var revealed=match.InspectOpponent(unit.Definition.Id);Assert.IsTrue(revealed.Tricks[1]);Assert.AreEqual(2,revealed.TrickPurchasedRound(1));
            Assert.AreEqual(99,revealed.PersistentDamageBonus);Assert.AreEqual(damage+100,revealed.Definition.Damage);
        }

        [TestCase(BoardSide.Blue,true)] [TestCase(BoardSide.Red,true)]
        [TestCase(BoardSide.Blue,false)] [TestCase(BoardSide.Red,false)]
        public void ValidatedOnlineJournalKeepsNewPositionAndTrickPrivateUntilCombat(BoardSide side,bool firstRound)
        {
            var match=Create(true,side);if(!firstRound){Begin(match);Next(match);}else AssertInitialHero(match);
            string id=match.Bot.Monster.Definition.Id;var history=Visible(match).Single();
            var changed=FreeDeployment(match,match.Bot);match.Bot.AddCombatCoins(100);
            Assert.IsTrue(match.SetReady(true));match.SetOpponentReady();
            Assert.IsTrue(match.RevealOpponent(new[]{
                new PreparationCommand{kind="place",unit=id,x=changed.x,y=changed.y},
                new PreparationCommand{kind="upgrade",index=0}
            },match.Round));
            Assert.AreEqual(changed,match.Bot.Monster.Deployment);Assert.IsTrue(match.Bot.Monster.Tricks[0]);
            Assert.AreEqual(history.Cell,Visible(match).Single().Cell);Assert.IsFalse(match.InspectOpponent(id).Tricks[0]);
            Assert.IsFalse(match.Actors.Values.Any(a=>a.Side==match.RivalSide));
            Assert.IsTrue(match.StartOnlineCombat(match.Round));Assert.IsEmpty(Visible(match));
            Assert.AreEqual(changed,match.Actors[match.Bot.Monster].CurrentCell.Coordinates);
            Next(match);Assert.AreEqual(changed,Visible(match).Single().Cell);Assert.IsTrue(match.InspectOpponent(id).Tricks[0]);
        }
    }
}
