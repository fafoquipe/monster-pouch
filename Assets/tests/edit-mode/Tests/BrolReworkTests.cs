using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class BrolReworkTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;BattleUnit brol,enemy;MatchConfig config;readonly List<MatchController> matches=new List<MatchController>();
        [SetUp] public void Setup(){root=new GameObject("brol-real-trees");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown] public void Cleanup(){sim?.Stop();foreach(var m in matches){m.Menu();Object.DestroyImmediate(m.gameObject);}matches.Clear();if(config!=null)Object.DestroyImmediate(config);Object.DestroyImmediate(root);Time.timeScale=1;}
        UnitDefinition Definition()=>EronyaRoster.CreateAll().Single(d=>d.Id=="arboreo");
        BattleUnit Unit(string id,BoardSide side,int x,int y,UnitStats stats)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
        object Call(string name,params object[] supplied)
        {var method=typeof(CombatSimulation).GetMethod(name,Hidden);Assert.NotNull(method,name);var parameters=method.GetParameters();var args=new object[parameters.Length];for(int i=0;i<args.Length;i++)args[i]=i<supplied.Length?supplied[i]:parameters[i].DefaultValue;return method.Invoke(sim,args);}
        void Begin(UnitDefinition d,BoardSide side,params int[] tricks)
        {var own=new OwnedUnit(d);foreach(int trick in tricks)own.Tricks[trick]=true;brol=Unit(side+"-arboreo",side,2,6,UnitStats.FromDefinition(d,own));enemy=Unit("enemy",side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,2,2,new UnitStats(1000,0));sim=new CombatSimulation(board,713);sim.Begin(root.GetComponentsInChildren<BattleUnit>());}
        BattleUnit Tree(int x=2,int y=4,int health=40)
        {Call("SpawnBrolTree",Clock(brol),board.GetCell(x,y),health,false);return sim.CombatOnlyUnits.Last();}
        static void Value(TrickDefinition a,string key,float value){a.Parameters.Single(p=>p.Key==key).Value=value;}
        [Test] public void NativeAssetAndCanonicalOwnershipPreserveProgressionIdsAndEditablePayloads()
        {
            var d=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/arboreo/Character").CreateRuntimeDefinition();
            Assert.AreEqual("arboreo",d.Id);Assert.AreEqual("arboreo-abrazo-del-bosque",d.BaseAbility.Id);Assert.AreEqual(BrolReworkDefinition.Main,d.BaseAbility.EffectId);
            CollectionAssert.AreEqual(new[]{"arboreo-corteza-renovada","arboreo-bosque-cerrado","arboreo-corazon-ancestral"},d.Tricks.Select(t=>t.Id));
            Value(d.BaseAbility,"health",73);Value(d.PassiveAbility,"health",21);Value(d.Tricks[0],"damage",17);Value(d.Tricks[1],"interval",.7f);Value(d.Tricks[2],"maxTrees",3);d.Tricks[1].Area.DiamondRadius=4; // Test the editable area, not a frozen default from an older balance.
            var own=new OwnedUnit(d);for(int i=0;i<3;i++)own.Tricks[i]=true;var stats=UnitStats.FromDefinition(d,own);
            Assert.AreEqual(73,stats.AbilityValue(BrolReworkDefinition.Main,"health",0));Assert.AreEqual(21,stats.AbilityValue(BrolReworkDefinition.Passive,"health",0));Assert.AreEqual(17,stats.AbilityValue(BrolReworkDefinition.Burst,"damage",0));
            Assert.AreEqual(3,stats.AreaFor(BrolReworkDefinition.Burst).SquareSize);Assert.AreEqual(4,stats.AreaFor(BrolReworkDefinition.Pull).DiamondRadius);
            Assert.IsFalse(stats.HasEffect("arboreo-corteza-renovada"));Assert.IsFalse(stats.HasEffect("arboreo-corazon-ancestral"));
            foreach(bool spanish in new[]{true,false})foreach(var ability in new[]{d.PassiveAbility,d.BaseAbility}.Concat(d.Tricks))
            {var text=AbilitySummaryDescriptions.Describe(ability,d,spanish);Assert.IsNotEmpty(text);Assert.IsFalse(text.Contains("{"),text);Assert.IsFalse(text.Contains("("),text);}
            StringAssert.Contains("73",AbilitySummaryDescriptions.Describe(d.BaseAbility,d,false));StringAssert.Contains("17",AbilitySummaryDescriptions.Describe(d.Tricks[0],d,true));
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void FullEnergyUsesNormalSchedulerToPlantAnActualEditableHealthTreeAmongEnemies(BoardSide side)
        {
            var d=Definition();Value(d.BaseAbility,"health",67);Begin(d,side);var other=Unit("second-enemy",enemy.Side,4,2,new UnitStats(1000,0));
            // Include the added actor through a new authoritative Begin.
            sim.Begin(root.GetComponentsInChildren<BattleUnit>());brol.IsPassiveTrainingTarget=false;brol.AddEnergy(25);
            for(int i=0;i<30&&sim.CombatOnlyUnits.Count==0;i++)sim.Step(.1f);
            var tree=sim.CombatOnlyUnits.Single();Assert.AreEqual(BrolReworkDefinition.Tree,tree.BaseStats.DefinitionId);Assert.AreEqual(67,tree.CurrentHealth);Assert.IsTrue(tree.IsCombatSummon);Assert.AreEqual(side,tree.Side);
            Assert.AreEqual(new Vector2Int(3,2),tree.CurrentCell.Coordinates);Assert.AreEqual(0,brol.Energy,.001f);Assert.AreEqual(1000,enemy.CurrentHealth);Assert.AreEqual(1000,other.CurrentHealth);Assert.AreEqual(0,brol.Shield);
            brol.IsPassiveTrainingTarget=true;var planted=tree.CurrentCell;sim.Step(1);Assert.AreSame(planted,tree.CurrentCell);Assert.AreEqual(0,tree.BaseStats.Attack);
            var catalog=ScriptableObject.CreateInstance<UnitArtCatalog>();Assert.NotNull(catalog.Get(BrolReworkDefinition.Tree)?.Portrait);Object.DestroyImmediate(catalog);
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void TreeDefeatExplodesExactlyOnceInTheEditedAreaEvenAfterBrolDies(BoardSide side)
        {
            var d=Definition();Value(d.Tricks[0],"damage",17);d.Tricks[0].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=1};Begin(d,side,0);
            var inside=Unit("inside",enemy.Side,3,4,new UnitStats(100,0));var diagonal=Unit("outside",enemy.Side,3,3,new UnitStats(100,0));var friend=Unit("friend",side,1,4,new UnitStats(100,0));sim.Begin(root.GetComponentsInChildren<BattleUnit>());
            var tree=Tree();brol.ApplyDamage(10000);sim.Step(.1f);Assert.IsFalse(brol.IsAlive);int bursts=0;sim.AreaEffect+=(u,e,c)=>{if(e==BrolReworkDefinition.Burst){bursts++;Assert.AreEqual(5,c.Length);}};
            tree.ApplyDamage(10000);sim.Step(.1f);Assert.AreEqual(83,inside.CurrentHealth);Assert.AreEqual(100,diagonal.CurrentHealth);Assert.AreEqual(100,friend.CurrentHealth);Assert.AreEqual(1,bursts);sim.Step(.5f);Assert.AreEqual(1,bursts);
        }
        [Test] public void RootPulseWaitsFiveSecondsPullsNearestTargetsAndSharesItsEditedGeometry()
        {
            var d=Definition();d.Tricks[1].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=2};Value(d.Tricks[1],"targets",1);Begin(d,BoardSide.Blue,1);
            Assert.IsTrue(board.TryRepositionUnit(enemy,board.GetCell(2,2)));var distant=Unit("distant",BoardSide.Red,4,2,new UnitStats(100,0));sim.Begin(root.GetComponentsInChildren<BattleUnit>());var tree=Tree();
            sim.Step(4.9f);Assert.AreEqual(new Vector2Int(2,2),enemy.CurrentCell.Coordinates);sim.Step(.1f);Assert.AreEqual(1,Math.Abs(enemy.CurrentCell.X-2)+Math.Abs(enemy.CurrentCell.Y-4));Assert.IsTrue(enemy.IsBeingPulled);Assert.AreEqual(new Vector2Int(4,2),distant.CurrentCell.Coordinates);
            sim.Step(.5f);Assert.IsFalse(enemy.IsBeingPulled);Assert.IsFalse(enemy.IsStunned,"Pull adds no extra post-arrival stun");Assert.AreEqual(1000,enemy.CurrentHealth);Assert.AreEqual(40,tree.CurrentHealth);
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void DefeatTrickIsIndependentOfMovementAndGrowsAfterFiveSecondsWithNoThresholdHeal(BoardSide side)
        {
            Begin(Definition(),side,2);brol.ApplyDamage(90);sim.Step(.1f);Assert.AreEqual(20,brol.CurrentHealth);Assert.IsEmpty(sim.CombatOnlyUnits);
            var origin=brol.CurrentCell;brol.ApplyDamage(10000);sim.Step(.1f);var first=sim.CombatOnlyUnits.Single();Assert.AreSame(origin,first.CurrentCell);Assert.AreEqual(40,first.CurrentHealth);Assert.IsFalse(sim.Finished);
            sim.Step(4.9f);Assert.AreEqual(1,sim.CombatOnlyUnits.Count);sim.Step(.1f);Assert.AreEqual(2,sim.CombatOnlyUnits.Count);Assert.AreEqual(1,sim.CombatOnlyUnits.Count(t=>t.CurrentCell==origin));
        }
        [Test] public void GrowthHonorsEditedLimitAndEachDeathIsHandledOnce()
        {
            var d=Definition();Value(d.Tricks[2],"interval",.1f);Value(d.Tricks[2],"maxTrees",3);Value(d.Tricks[2],"health",51);Begin(d,BoardSide.Blue,2);brol.ApplyDamage(10000);sim.Step(1);
            Assert.AreEqual(3,sim.CombatOnlyUnits.Count);Assert.IsTrue(sim.CombatOnlyUnits.All(t=>t.CurrentHealth==51));Assert.AreEqual(3,sim.CombatOnlyUnits.Select(t=>t.UnitId).Distinct().Count());
            sim.Step(1);Assert.AreEqual(3,sim.CombatOnlyUnits.Count);Assert.IsNull(brol.CurrentCell);
        }
        [Test] public void OpposingTreeExplosionChainSettlesBeforeTheSameTickEnds()
        {
            var d=Definition();Value(d.Tricks[0],"damage",50);Begin(d,BoardSide.Blue,0);
            var redOwn=new OwnedUnit(d);redOwn.Tricks[0]=true;var redBrol=Unit("Red-arboreo",BoardSide.Red,5,7,UnitStats.FromDefinition(d,redOwn));var last=Unit("last-chain-target",BoardSide.Red,5,4,new UnitStats(10,0));sim.Begin(root.GetComponentsInChildren<BattleUnit>());
            var first=Tree(2,4);Call("SpawnBrolTree",Clock(redBrol),board.GetCell(3,4),40,false);Tree(4,4);int bursts=0;sim.AreaEffect+=(u,e,c)=>{if(e==BrolReworkDefinition.Burst)bursts++;};
            first.ApplyDamage(10000);sim.Step(.1f);Assert.IsFalse(last.IsAlive);Assert.AreEqual(3,bursts);Assert.IsTrue(sim.CombatOnlyUnits.All(t=>!t.IsAlive));
        }
        MatchController Match(string name)
        {var go=new GameObject(name);var b=go.AddComponent<BoardManager>();b.BuildBoard();var mapper=go.AddComponent<BoardWorldMapper>();mapper.Configure(b,go.transform,new Vector2(1,-1),Vector2.zero);var m=go.AddComponent<MatchController>();m.Configure(config,b,mapper);matches.Add(m);return m;}
        void BuyBrol(MatchController m,int x,int y)
        {int slot=Enumerable.Range(0,m.Player.Offers.Count).First(i=>m.Player.Offers[i]?.UnitId=="arboreo");Assert.IsTrue(m.BuyAndPlace(slot,m.Player.Offers[slot].Token,m.Board.GetCell(x,y)),m.Notice);}
        static BattleUnit Decoy(MatchController m)=>m.Actors.Values.SingleOrDefault(a=>a.UnitId==m.LocalSide+"-arboreo/brol-tree-decoy");
        void ReadyPeers(MatchController host,MatchController guest)
        {host.Ready();guest.Ready();host.SetOpponentReady();guest.SetOpponentReady();Assert.IsTrue(host.RevealOpponent(guest.PreparationCommands,host.Round));Assert.IsTrue(guest.RevealOpponent(host.PreparationCommands,guest.Round));}
        [Test] public void RealOnlinePreparationKeepsDecoyPrivateAndPreviousInitialFormationWithoutChangingPeerIdentity()
        {
            config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=DocumentedRoster.CreateAll();config.RoundIncome=new[]{100};var host=Match("brol-host");var guest=Match("brol-guest");
            Assert.IsTrue(host.StartOnlineMatch(BoardSide.Blue,"bugaloo",new[]{"arboreo"},"popow",new[]{"arboreo"},711));Assert.IsTrue(guest.StartOnlineMatch(BoardSide.Red,"popow",new[]{"arboreo"},"bugaloo",new[]{"arboreo"},711));
            BuyBrol(host,1,6);BuyBrol(guest,4,3);Assert.IsTrue(host.Place("arboreo",host.Board.GetCell(2,6)));Assert.IsTrue(host.Place("arboreo",host.Board.GetCell(1,6)));Assert.IsNull(Decoy(host),"No decoy in the first round, including intermediate drags");
            var firstRound=new List<PreparationShadowPosition>();host.CollectPreparationShadows(host.RivalSide,firstRound);Assert.AreEqual(1,firstRound.Count);Assert.AreEqual("popow",firstRound[0].FigureId);Assert.AreEqual(host.Bot.Monster.Deployment,firstRound[0].Cell);
            guest.CollectPreparationShadows(guest.RivalSide,firstRound);Assert.AreEqual(1,firstRound.Count);Assert.AreEqual("bugaloo",firstRound[0].FigureId);Assert.AreEqual(guest.Bot.Monster.Deployment,firstRound[0].Cell);
            ReadyPeers(host,guest);Assert.AreEqual(host.OnlineDigest(),guest.OnlineDigest());Assert.IsTrue(host.StartOnlineCombat(1));Assert.IsTrue(guest.StartOnlineCombat(1));
            foreach(var m in new[]{host,guest})
            {
                foreach(var unit in m.Actors.Values)unit.IsPassiveTrainingTarget=true;
                foreach(var unit in m.Actors.Values.Where(a=>a.BaseStats.DefinitionId=="arboreo"))Assert.IsTrue(m.Board.TryRepositionUnit(unit,m.Board.GetCell(unit.Side==BoardSide.Blue?5:0,unit.Side==BoardSide.Blue?8:1)));
            }
            // Allow one controller step for the fractional online clock remainder.
            for (int tick = 0; tick <= CombatSimulation.TimeoutTicks && host.Phase == MatchPhase.Combat; tick++)
            {
                host.Advance(CombatSimulation.TickDuration);
                guest.Advance(CombatSimulation.TickDuration);
            }
            Assert.AreEqual(MatchPhase.RoundResult, host.Phase);
            Assert.AreEqual(MatchPhase.RoundResult, guest.Phase);
            Assert.AreEqual(host.OnlineDigest(), guest.OnlineDigest());
            Assert.IsTrue(host.NextOnlineRound(1));Assert.IsTrue(guest.NextOnlineRound(1));Assert.AreEqual(new Vector2Int(1,6),host.Player.Owned["arboreo"].PreviousDeployment);Assert.AreEqual(1,host.Player.Owned["arboreo"].PreviousDeploymentRound);
            Assert.IsTrue(host.Place("arboreo",host.Board.GetCell(2,6)));Assert.NotNull(Decoy(host));Assert.AreEqual(new Vector2Int(1,6),Decoy(host).CurrentCell.Coordinates);
            Assert.IsTrue(host.Place("arboreo",host.Board.GetCell(1,6)),"Returning to origin must release the own decoy first");Assert.IsNull(Decoy(host));Assert.IsTrue(host.Place("arboreo",host.Board.GetCell(3,6)));Assert.IsTrue(host.Place("arboreo",host.Board.GetCell(2,6)));Assert.AreEqual(1,host.Actors.Values.Count(a=>a.IsCombatSummon));
            Assert.IsTrue(guest.Place("arboreo",guest.Board.GetCell(3,3)));var visibleBlue=Decoy(host);var visibleRed=Decoy(guest);Assert.NotNull(visibleRed);
            var shadows=new List<PreparationShadowPosition>();guest.CollectPreparationShadows(BoardSide.Red,shadows);Assert.IsTrue(shadows.Any(s=>s.Cell==new Vector2Int(4,3)));Assert.AreEqual(3,shadows.Count);
            string preparationDigest=host.OnlineDigest();Assert.IsFalse(host.ApplyOpponentPreparationShadows(2,1,shadows.ToArray()));var received=new List<PreparationShadowPosition>();host.CollectPreparationShadows(BoardSide.Red,received);
            Assert.AreEqual(preparationDigest,host.OnlineDigest());Assert.AreEqual(2,received.Count,"Only the previous initial hero and Brol are public; the current decoy is private.");
            CollectionAssert.AreEquivalent(new[]{guest.Player.Monster.Deployment,new Vector2Int(4,3)},received.Select(s=>s.Cell));
            Assert.IsFalse(received.Any(s=>s.Cell==new Vector2Int(3,3)),"Brol's new preparation cell must stay private.");
            CollectionAssert.AreEquivalent(new[]{"Token","X","Y","FigureId"},typeof(PreparationShadowPosition).GetFields().Select(f=>f.Name),"Only the visual template accompanies the token and board cell");
            Assert.AreEqual(BrolReworkDefinition.Tree,shadows.Single(s=>s.Cell==new Vector2Int(4,3)).FigureId,"The owner's own current view still includes its decoy.");
            Assert.AreEqual("arboreo",received.Single(s=>s.Cell==new Vector2Int(4,3)).FigureId,"That historical cell held Brol, not the newly created decoy.");
            var previousCells=received.Select(s=>s.Cell).ToArray();var previousFigures=received.Select(s=>s.FigureId).ToArray();
            host.Ready();guest.Ready();host.SetOpponentReady();guest.SetOpponentReady();string before=host.OnlineDigest();var invalid=guest.PreparationCommands.Concat(new[]{new PreparationCommand{kind="invalid-tail"}}).ToArray();Assert.IsFalse(host.RevealOpponent(invalid,2));Assert.AreEqual(before,host.OnlineDigest(),"Rejected remote journals must preserve deployment history too");
            Assert.IsTrue(host.RevealOpponent(guest.PreparationCommands,2));Assert.IsTrue(guest.RevealOpponent(host.PreparationCommands,2));Assert.AreEqual(host.OnlineDigest(),guest.OnlineDigest());
            host.CollectPreparationShadows(BoardSide.Red,received);CollectionAssert.AreEqual(previousCells,received.Select(s=>s.Cell));CollectionAssert.AreEqual(previousFigures,received.Select(s=>s.FigureId),"An early reveal must not replace historical figures with current decoys.");
            Assert.IsTrue(host.StartOnlineCombat(2));Assert.IsTrue(guest.StartOnlineCombat(2));Assert.AreSame(visibleBlue,Decoy(host));Assert.AreSame(visibleRed,Decoy(guest));
            host.CollectPreparationShadows(BoardSide.Red,received);Assert.IsEmpty(received,"Preparation snapshots must yield to the real combat actors.");
            foreach(var m in new[]{host,guest}){Assert.AreEqual(2,m.Actors.Values.Count(a=>a.IsCombatSummon));Assert.AreEqual(2,m.Simulation.CombatOnlyUnits.Count);Assert.AreEqual(6,m.Actors.Values.Select(a=>a.UnitId).Distinct().Count());Assert.IsTrue(m.Actors.Values.Where(a=>a.IsCombatSummon).All(a=>a.CurrentHealth==40));}
            Assert.AreEqual(host.OnlineDigest(),guest.OnlineDigest());host.Advance(.1f);guest.Advance(.1f);Assert.AreEqual(host.OnlineDigest(),guest.OnlineDigest());
        }
        [Test] public void LocalPreparationUsesSameDecoyFlowAndDoesNotLeaveItAfterBankingBrol()
        {
            config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=DocumentedRoster.CreateAll();config.RoundIncome=new[]{100};var m=Match("brol-local");Assert.IsTrue(m.StartMatch("bugaloo",new[]{"arboreo"},112));BuyBrol(m,1,6);m.Ready();
            // A real finished combat advances through the normal controller, not a fabricated Round property.
            foreach (var unit in m.Actors.Values) unit.IsPassiveTrainingTarget = true;
            for (int tick = 0; tick < CombatSimulation.TimeoutTicks && m.Phase == MatchPhase.Combat; tick++)
                m.Advance(CombatSimulation.TickDuration);
            Assert.AreEqual(MatchPhase.RoundResult, m.Phase);
            m.NextRound();
            Assert.IsTrue(m.Place("arboreo",m.Board.GetCell(2,6)),m.Notice);Assert.NotNull(Decoy(m));Assert.IsTrue(m.Store("arboreo",true),m.Notice);Assert.IsNull(Decoy(m));Assert.IsFalse(m.Actors.Values.Any(a=>a.UnitId.EndsWith("/brol-tree-decoy")));
        }
    }
}
