using System;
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
    public sealed class PreparationShadowTests
    {
        readonly List<GameObject> roots=new List<GameObject>();readonly List<MatchConfig> configs=new List<MatchConfig>();readonly List<PreparationShadowPosition> output=new List<PreparationShadowPosition>();
        [TearDown] public void Cleanup(){foreach(var root in roots)if(root!=null)Object.DestroyImmediate(root);roots.Clear();foreach(var config in configs)if(config!=null)Object.DestroyImmediate(config);configs.Clear();}
        MatchController Create(bool online=false,BoardSide side=BoardSide.Blue,bool reverseRoster=false)
        {
            var root=new GameObject("private-preparation-fixture");roots.Add(root);var board=root.AddComponent<BoardManager>();var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,new Vector2(.6f,.4f),Vector2.zero);
            var match=root.AddComponent<MatchController>();match.enabled=false;var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();configs.Add(config);match.Configure(config,board,mapper);
            void Present(BattleUnit actor,OwnedUnit owned)
            {var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+owned.Definition.Id+"/Character");var figure=actor.gameObject.AddComponent<UnitPresentation>();figure.Configure(actor,mapper,asset?.Visuals);figure.SnapToCell();}
            match.ActorCreated+=Present;
            if(online)Assert.IsTrue(match.StartOnlineMatch(side,reverseRoster?"anuik":"bugaloo",reverseRoster?new[]{"kayon"}:new[]{"stein"},reverseRoster?"bugaloo":"anuik",reverseRoster?new[]{"stein"}:new[]{"kayon"},1906));else Assert.IsTrue(match.StartMatch("bugaloo",new[]{"stein"},1906));return match;
        }
        [Test]
        public void RepeatedRefreshKeepsContactsAndBoundsManagedAllocations()
        {
            var match = Create(true);
            var peer = Create(true, BoardSide.Red, true);
            var owner = match.gameObject.AddComponent<OpponentEchoOwner>();
            owner.Configure(match, Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt"));
            long preparation = BytesPerRefresh(owner);
            BeginPeers(match, peer);
            long combat = BytesPerRefresh(owner);
            Assert.AreEqual(MatchPhase.Combat, match.Phase);
            // Some Unity Mono runtimes return zero even for a known allocation.
            long probe = GC.GetAllocatedBytesForCurrentThread();
            var sample = new byte[4096];
            bool supported = GC.GetAllocatedBytesForCurrentThread() - probe >= sample.Length;
            GC.KeepAlive(sample);
            if (!supported)
            {
                TestContext.WriteLine("Contacts verified. Thread allocation counter unavailable.");
                return;
            }
            TestContext.WriteLine($"Managed bytes per refresh: preparation={preparation}, combat={combat}");
            Assert.Less(preparation, 512L);
            Assert.Less(combat, 256L);
        }

        static long BytesPerRefresh(OpponentEchoOwner owner)
        {
            const int count = 100;
            for (int i = 0; i < 8; i++) owner.Refresh();
            var contact = owner.GetComponentsInChildren<OpponentEchoView>().Single();
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < count; i++) owner.Refresh();
            long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.AreSame(contact, owner.GetComponentsInChildren<OpponentEchoView>().Single());
            return bytes / count;
        }

        [Test]
        public void ReusableVisibilityBufferDoesNotShareWireSnapshotsOrKeepOldPositions()
        {
            var match = Create(true);
            var buffer = new List<PreparationShadowPosition>();
            match.RefreshRivalShadowBuffer(buffer);
            var slot = buffer.Single();
            match.CollectPreparationShadows(match.RivalSide, output);
            var snapshot = output.Single();
            Assert.AreNotSame(snapshot, slot);
            slot.X = -1;
            buffer.Add(new PreparationShadowPosition());
            match.RefreshRivalShadowBuffer(buffer);
            Assert.AreSame(slot, buffer.Single());
            Assert.AreEqual(snapshot.Cell, slot.Cell);
            Assert.AreEqual(match.InitialOpponent.Position, snapshot.Cell);
            BeginPeers(match, Create(true, BoardSide.Red, true));
            match.RefreshRivalShadowBuffer(buffer);
            Assert.IsEmpty(buffer);
            Assert.AreNotEqual(-1, snapshot.X);
        }

        static void BeginPeers(MatchController a,MatchController b)
        {
            Assert.IsTrue(a.SetReady(true));Assert.IsTrue(b.SetReady(true));a.SetOpponentReady();b.SetOpponentReady();
            Assert.IsTrue(a.RevealOpponent(b.PreparationCommands,a.Round));Assert.IsTrue(b.RevealOpponent(a.PreparationCommands,b.Round));
            Assert.IsTrue(a.StartOnlineCombat(a.Round));Assert.IsTrue(b.StartOnlineCombat(b.Round));
        }
        static void FinishOnlineRound(MatchController a,MatchController b)
        {
            BeginPeers(a,b);
            foreach(var match in new[]{a,b})foreach(var actor in match.Actors.Values)actor.IsPassiveTrainingTarget=true;
            for(int tick=0;tick<1000&&(a.Phase==MatchPhase.Combat||b.Phase==MatchPhase.Combat);tick++){a.Advance(.1f);b.Advance(.1f);}
            Assert.AreEqual(MatchPhase.RoundResult,a.Phase);Assert.AreEqual(MatchPhase.RoundResult,b.Phase);
            Assert.AreEqual(a.OnlineDigest(),b.OnlineDigest());
            Assert.IsTrue(a.NextOnlineRound(a.Round));Assert.IsTrue(b.NextOnlineRound(b.Round));
        }
        [Test] public void FirstLocalPreparationKeepsDefaultHeroAndCombatRevealsItsNewSingleContact()
        {
            var match=Create();var holder=new GameObject("marker owner");holder.transform.SetParent(match.transform);var owner=holder.AddComponent<OpponentEchoOwner>();owner.Configure(match);
            match.CollectPreparationShadows(match.RivalSide,output);Assert.AreEqual(1,output.Count);
            Assert.AreEqual(match.InitialOpponent.Position,output.Single().Cell);Assert.AreEqual(match.Bot.Monster.Definition.Id,output.Single().FigureId);
            Assert.AreEqual(match.InitialOpponent.Position,owner.GetComponentsInChildren<OpponentEchoView>().Single().SnapshotPosition);
            var destination=match.Config.RedDeployment.First(p=>!match.Bot.Owned.Values.Any(u=>u.Location==UnitLocation.Field&&u.Deployment==p));
            Assert.IsTrue(match.Bot.TrySetLocation(match.Bot.Monster.Definition.Id,UnitLocation.Field,destination,out _));owner.Refresh();
            Assert.AreEqual(match.InitialOpponent.Position,owner.GetComponentsInChildren<OpponentEchoView>().Single().SnapshotPosition);
            Assert.AreEqual(match.InitialOpponent.Position,match.InspectOpponent(match.Bot.Monster.Definition.Id).Deployment);
            match.Ready();owner.Refresh();Assert.AreEqual(MatchPhase.Combat,match.Phase);
            var figure=match.Actors[match.Bot.Monster].GetComponent<UnitPresentation>();var view=owner.GetComponentsInChildren<OpponentEchoView>().Single(v=>v.Figure==figure);
            Assert.AreEqual(destination,view.SnapshotPosition);Assert.AreSame(figure.ContactShadowRenderer,view.Renderer);
            Assert.IsFalse(figure.Renderer.forceRenderingOff);Assert.AreEqual("731248",ColorUtility.ToHtmlStringRGB(view.Renderer.color));
            var ally=match.Actors[match.Player.Monster].GetComponent<UnitPresentation>();Assert.AreEqual("123978",ColorUtility.ToHtmlStringRGB(ally.ContactShadowRenderer.color));
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)] public void OnlineLegacyPositionsAndRemovalCannotReplacePreviousInitialFormationOrCombatState(BoardSide side)
        {
            var sender=Create(true,side);var receiver=Create(true,side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,true);var wire=new List<PreparationShadowPosition>();sender.CollectPreparationShadows(sender.LocalSide,wire);
            string before=receiver.OnlineDigest();Assert.IsFalse(receiver.ApplyOpponentPreparationShadows(receiver.Round,1,wire.ToArray()));receiver.CollectPreparationShadows(receiver.RivalSide,output);
            Assert.AreEqual(1,output.Count);Assert.AreEqual(receiver.InitialOpponent.Position,output.Single().Cell);
            Assert.AreEqual(receiver.Bot.Monster.Definition.Id,output.Single().FigureId);Assert.AreEqual(before,receiver.OnlineDigest());
            CollectionAssert.AreEquivalent(new[]{"Token","X","Y","FigureId"},typeof(PreparationShadowPosition).GetFields(BindingFlags.Public|BindingFlags.Instance).Select(f=>f.Name));
            Assert.AreEqual(sender.Player.Monster.Definition.Id,wire.Single(p=>p.Cell==sender.Player.Monster.Deployment).FigureId);
            string json=string.Concat(wire.Select(p=>JsonUtility.ToJson(p)));
            Assert.That(json,Does.Not.Contain("Tricks").And.Not.Contain("CurrentHealth"));
            var actor=sender.Actors[sender.Player.Monster];int heroToken=wire.Single(p=>p.Cell==actor.CurrentCell.Coordinates).Token;
            var free=sender.Config.FormationCells(sender.Player.Monster.Definition,side).First(p=>sender.Board.GetCell(p.x,p.y).OccupiedBy==null);
            Assert.IsTrue(sender.Place(sender.Player.Monster.Definition.Id,sender.Board.GetCell(free.x,free.y)));sender.CollectPreparationShadows(sender.LocalSide,wire);
            Assert.AreEqual(free,wire.Single(p=>p.Token==heroToken).Cell,"Local collection still tracks its own current figure.");
            Assert.IsFalse(receiver.ApplyOpponentPreparationShadows(receiver.Round,2,wire.ToArray()));receiver.CollectPreparationShadows(receiver.RivalSide,output);Assert.AreEqual(1,output.Count);
            Assert.AreEqual(receiver.InitialOpponent.Position,output.Single().Cell);
            FinishOnlineRound(sender,receiver);receiver.CollectPreparationShadows(receiver.RivalSide,output);
            var history=output.Single();Assert.AreEqual(free,history.Cell);Assert.AreEqual(sender.Player.Monster.Definition.Id,history.FigureId);
            var changed=sender.Config.FormationCells(sender.Player.Monster.Definition,side).First(p=>p!=free&&sender.Board.GetCell(p.x,p.y).OccupiedBy==null);
            Assert.IsTrue(sender.Place(sender.Player.Monster.Definition.Id,sender.Board.GetCell(changed.x,changed.y)));sender.CollectPreparationShadows(sender.LocalSide,wire);
            before=receiver.OnlineDigest();
            foreach(int round in new[]{receiver.Round-1,receiver.Round,receiver.Round+1})
                foreach(var packet in new[]{wire.ToArray(),Array.Empty<PreparationShadowPosition>()})
                    Assert.IsFalse(receiver.ApplyOpponentPreparationShadows(round,int.MaxValue,packet));
            receiver.CollectPreparationShadows(receiver.RivalSide,output);Assert.AreEqual(1,output.Count);Assert.AreEqual(history.Token,output.Single().Token);
            Assert.AreEqual(free,output.Single().Cell);Assert.AreEqual(history.FigureId,output.Single().FigureId);Assert.AreEqual(before,receiver.OnlineDigest());
        }
        [Test] public void ACurrentRivalSummonCannotAddAContactToPrivatePreparation()
        {
            var match=Create();var cell=match.Config.RedDeployment.First(p=>!match.Bot.Owned.Values.Any(u=>u.Location==UnitLocation.Field&&u.Deployment==p));
            var go=new GameObject("real-summon");go.transform.SetParent(match.transform);var actor=go.AddComponent<WhelpUnit>();var d=DocumentedRoster.CreateAnuik();actor.Initialize("opaque-runtime-summon",match.RivalSide,UnitStats.FromDefinition(d),true);Assert.IsTrue(match.Board.TryOccupyCell(actor,cell.x,cell.y));
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/anuik/Character");var figure=go.AddComponent<UnitPresentation>();figure.Configure(actor,match.Mapper,character.Visuals);
            var record=new OwnedUnit(d){Location=UnitLocation.Field,Deployment=cell};var actors=(Dictionary<OwnedUnit,BattleUnit>)typeof(MatchController).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(match);actors.Add(record,actor);
            var holder=new GameObject("marker-owner");holder.transform.SetParent(match.transform);var owner=holder.AddComponent<OpponentEchoOwner>();owner.Configure(match);
            match.CollectPreparationShadows(match.RivalSide,output);Assert.AreEqual(1,output.Count);
            Assert.AreEqual(match.InitialOpponent.Position,output.Single().Cell);Assert.AreEqual(match.Bot.Monster.Definition.Id,output.Single().FigureId);
            Assert.AreEqual(match.InitialOpponent.Position,owner.GetComponentsInChildren<OpponentEchoView>().Single().SnapshotPosition);
            Assert.IsTrue(figure.Renderer.forceRenderingOff);Assert.IsTrue(figure.ContactShadowRenderer.forceRenderingOff);
            actors.Remove(record);match.Board.ReleaseUnit(actor);Object.DestroyImmediate(go);
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void OnlineHistoryKeepsCanonicalScaleAndSingleContactUntilCombatDespiteMatchingLiveClone(BoardSide side)
        {
            var match=Create(true,side);match.Mapper.Flipped=side==BoardSide.Red;
            var peer=Create(true,side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,true);FinishOnlineRound(match,peer);
            var holder=new GameObject("scaled-marker-owner");holder.transform.SetParent(match.transform);holder.transform.localScale=Vector3.one*3;
            var owner=holder.AddComponent<OpponentEchoOwner>();owner.Configure(match);
            match.CollectPreparationShadows(match.RivalSide,output);var historical=output.Single();var cell=match.Board.GetCell(historical.X,historical.Y);
            var snapshot=new[]{new PreparationShadowPosition{Token=900,X=cell.X,Y=cell.Y,FigureId="anuik"}};
            Assert.IsFalse(match.ApplyOpponentPreparationShadows(match.Round,1,snapshot));owner.Refresh();
            var marker=owner.GetComponentsInChildren<OpponentEchoView>().Single();var temporary=marker.Figure;
            Assert.AreEqual("anuik",marker.UnitId);Assert.NotNull(temporary.Renderer.sprite);Assert.IsFalse(temporary.Renderer.forceRenderingOff);
            Assert.That(Vector3.Distance(Vector3.one,temporary.transform.lossyScale),Is.LessThan(1e-4f));Assert.That(Vector3.Distance(match.Mapper.GetWorldPosition(cell),marker.FootPosition),Is.LessThan(1e-4f));
            for(int i=0;i<5;i++)owner.Refresh();Assert.AreEqual(1,owner.GetComponentsInChildren<UnitPresentation>().Length);
            var go=new GameObject("late-clone");go.transform.SetParent(match.transform);var actor=go.AddComponent<WhelpUnit>();
            var definition=DocumentedRoster.CreateAnuik();actor.Initialize("runtime/clone-17",match.RivalSide,UnitStats.FromDefinition(definition),true);
            Assert.IsTrue(match.Board.TryOccupyCell(actor,cell.X,cell.Y));
            var figure=go.AddComponent<UnitPresentation>();figure.Configure(actor,match.Mapper,Resources.Load<CharacterDefinition>("MonsterPouch/Characters/anuik/Character").Visuals);figure.SnapToCell();
            var record=new OwnedUnit(definition);var actors=(Dictionary<OwnedUnit,BattleUnit>)typeof(MatchController).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(match);actors.Add(record,actor);
            owner.Refresh();Assert.AreSame(temporary,marker.Figure);Assert.AreNotSame(figure,marker.Figure);
            Assert.AreEqual(1,owner.GetComponentsInChildren<UnitPresentation>().Length);Assert.IsTrue(figure.Renderer.forceRenderingOff);Assert.IsTrue(figure.ContactShadowRenderer.forceRenderingOff);
            Assert.AreSame(temporary.ContactShadowRenderer,marker.Renderer);Assert.IsNull(temporary.GetComponent<BattleUnit>());
            Assert.IsFalse(match.ApplyOpponentPreparationShadows(match.Round,2,Array.Empty<PreparationShadowPosition>()));owner.Refresh();
            Assert.AreSame(marker,owner.GetComponentsInChildren<OpponentEchoView>().Single());Assert.AreSame(temporary,marker.Figure);
            owner.Clear();Assert.IsFalse(figure.Renderer.forceRenderingOff);Assert.IsFalse(figure.ContactShadowRenderer.forceRenderingOff);
            actors.Remove(record);match.Board.ReleaseUnit(actor);Object.DestroyImmediate(go);owner.Refresh();
            var historicalBody=owner.GetComponentsInChildren<OpponentEchoView>().Single().Figure;
            BeginPeers(match,peer);owner.Refresh();var live=match.Actors[match.Bot.Monster].GetComponent<UnitPresentation>();
            Assert.IsTrue(historicalBody==null||!historicalBody.gameObject.activeSelf);Assert.IsEmpty(owner.GetComponentsInChildren<UnitPresentation>());
            var combatMarker=owner.GetComponentsInChildren<OpponentEchoView>().Single();Assert.AreSame(live,combatMarker.Figure);Assert.AreSame(live.ContactShadowRenderer,combatMarker.Renderer);
            Assert.IsFalse(live.Renderer.forceRenderingOff);Assert.IsFalse(live.ContactShadowRenderer.forceRenderingOff);
        }
        [Test] public void CombatContactFollowsIntermediateGroundAndPreservesVisibilityAndLifeCycle()
        {
            var match=Create();var holder=new GameObject("combat-marker-owner");holder.transform.SetParent(match.transform);var owner=holder.AddComponent<OpponentEchoOwner>();owner.Configure(match);
            match.Ready();owner.Refresh();var actor=match.Actors[match.Bot.Monster];var figure=actor.GetComponent<UnitPresentation>();
            var marker=owner.GetComponentsInChildren<OpponentEchoView>().Single(v=>v.Figure==figure);
            var advance=typeof(UnitPresentation).GetMethod("AdvancePresentation",BindingFlags.Instance|BindingFlags.NonPublic);
            var from=actor.transform.position;var to=from+Vector3.right*match.Mapper.CellSize.x;
            var hop=TileHopProfile.For(figure.FigureId);
            // Keep the intentional preparation; sample halfway through this character's flight.
            figure.Move(from,to,1);advance.Invoke(figure,new object[]{hop.Prepare+hop.Air*.5f});owner.Refresh();
            Assert.Greater(marker.FootPosition.x,from.x);Assert.Less(marker.FootPosition.x,to.x);
            Assert.That(marker.Renderer.transform.position.x,Is.EqualTo(marker.FootPosition.x).Within(.0001f));
            Assert.That(marker.Renderer.transform.position.y,Is.EqualTo(marker.FootPosition.y-.035f).Within(.0001f));
            Assert.AreEqual(19,marker.Renderer.sortingOrder);Assert.Greater(figure.Renderer.sortingOrder,marker.Renderer.sortingOrder);
            typeof(BattleUnit).GetProperty("IsInvisible").SetValue(actor,true);advance.Invoke(figure,new object[]{0f});owner.Refresh();
            Assert.Less(marker.Renderer.color.r,.2f,"Keep the existing stealth contact instead of revealing it with red.");
            typeof(BattleUnit).GetProperty("IsInvisible").SetValue(actor,false);advance.Invoke(figure,new object[]{0f});
            Assert.That(marker.Renderer.color.a,Is.InRange(.76f,.95f));
            figure.Die();owner.Refresh();Assert.IsFalse(marker.Renderer.enabled);
            figure.BeginRevive(.2f);advance.Invoke(figure,new object[]{.1f});owner.Refresh();Assert.IsTrue(marker.Renderer.enabled);
            figure.Revive();advance.Invoke(figure,new object[]{0f});Assert.That(marker.Renderer.color.a,Is.InRange(.76f,.95f));
            match.Board.ReleaseUnit(actor);actor.gameObject.SetActive(false);owner.Refresh();Assert.IsTrue(marker==null||!marker.gameObject.activeSelf);
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void RealCombatRivalStepKeepsItsOnlyContactThroughPreparationFlightAndArrival(BoardSide local)
        {
            var match=Create(true,local);match.Mapper.Flipped=local==BoardSide.Red;match.Config.OpeningAbilityWindowSeconds=0;
            Assert.IsTrue(match.SetReady(true));match.SetOpponentReady();
            Assert.IsTrue(match.RevealOpponent(Array.Empty<PreparationCommand>(),match.Round));Assert.IsTrue(match.StartOnlineCombat(match.Round));
            var rival=match.Actors[match.Bot.Monster];var target=match.Actors[match.Player.Monster];
            // Quiet per-instance stats retain the roster's canonical rules, movement solver and match events.
            match.Simulation.Stop();
            foreach(var actor in match.Actors.Values)
            {
                var definition=JsonUtility.FromJson<UnitDefinition>(JsonUtility.ToJson(match.Config.Get(actor.BaseStats.DefinitionId)));
                definition.MaxHealth=1000;definition.Damage=0;definition.AttackRange=1;definition.IQSpeed=8;
                definition.MoveInterval=1;definition.AttackInterval=1000;
                definition.EnergyMax=definition.EnergyPerAttack=definition.EnergyOnDamage=definition.EnergyPerSecond=0;
                definition.BaseAbility=definition.PassiveAbility=null;definition.Tricks=new TrickDefinition[3];definition.Effects=new CharacterEffectProfiles();
                match.Board.ReleaseUnit(actor);actor.Initialize(actor.UnitId,actor.Side,UnitStats.FromDefinition(definition));
                if(actor!=rival&&actor!=target)actor.gameObject.SetActive(false);
            }
            Assert.IsTrue(match.Board.TryOccupyCell(rival,2,rival.Side==BoardSide.Red?2:7));
            Assert.IsTrue(match.Board.TryOccupyCell(target,2,target.Side==BoardSide.Red?2:7));
            var figure=rival.GetComponent<UnitPresentation>();figure.SnapToCell();target.GetComponent<UnitPresentation>().SnapToCell();
            match.Simulation.Begin(new[]{rival,target});
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(target,true);
            var holder=new GameObject("real-combat-contact-owner");holder.transform.SetParent(match.transform);var owner=holder.AddComponent<OpponentEchoOwner>();owner.Configure(match);
            BoardCell departure=null,destination=null;int departures=0;
            match.Moved+=(unit,from,to)=>
            {
                if(unit!=rival)return;departure=from;destination=to;departures++;
                // Identical event path and duration to LocalGameUI's combat presentation.
                figure.Move(match.Mapper.GetWorldPosition(from),match.Mapper.GetWorldPosition(to),unit.BaseStats.MoveInterval);
            };
            for(int i=0;i<40&&departure==null;i++)match.Advance(CombatSimulation.TickDuration);
            Assert.NotNull(departure,"The real simulation must emit a rival departure.");Assert.NotNull(destination);
            Assert.AreSame(departure,rival.CurrentCell);Assert.AreSame(destination,rival.ReservedCell);Assert.AreSame(rival,destination.ReservedBy);
            Assert.IsTrue(figure.IsMoving);owner.Refresh();
            var marker=owner.GetComponentsInChildren<OpponentEchoView>().Single(v=>v.Figure==figure);
            Assert.AreSame(figure.ContactShadowRenderer,marker.Renderer);Assert.IsEmpty(marker.GetComponentsInChildren<SpriteRenderer>());
            var fromWorld=match.Mapper.GetWorldPosition(departure);var toWorld=match.Mapper.GetWorldPosition(destination);
            var hop=TileHopProfile.For(figure.FigureId);float duration=rival.BaseStats.MoveInterval;
            var advance=typeof(UnitPresentation).GetMethod("AdvancePresentation",BindingFlags.Instance|BindingFlags.NonPublic);
            float preparation=hop.Prepare*.5f*duration;
            advance.Invoke(figure,new object[]{preparation});owner.Refresh();
            Assert.That(Vector3.Distance(marker.FootPosition,fromWorld),Is.LessThan(1e-4f),"The contact stays under the departure feet while preparing the hop.");
            Assert.That(Vector3.Distance(marker.Renderer.transform.position,fromWorld+new Vector3(0,-.035f,.02f)),Is.LessThan(1e-4f));
            float airborne=(hop.Prepare+hop.Air*.5f)*duration;
            advance.Invoke(figure,new object[]{airborne-preparation});owner.Refresh();
            Assert.IsTrue(figure.IsMoving);Assert.AreSame(departure,rival.CurrentCell);
            Assert.Greater(Vector3.Distance(marker.FootPosition,fromWorld),.01f);Assert.Greater(Vector3.Distance(marker.FootPosition,toWorld),.01f);
            Assert.That(Vector3.Distance(marker.Renderer.transform.position,marker.FootPosition+new Vector3(0,-.035f,.02f)),Is.LessThan(1e-4f),"The only red contact follows intermediate ground, not either logical cell.");
            Assert.AreEqual("731248", ColorUtility.ToHtmlStringRGB(marker.Renderer.color));Assert.That(marker.Renderer.color.a,Is.InRange(.76f,.95f));
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(rival,true);
            match.Advance(duration+CombatSimulation.TickDuration);
            advance.Invoke(figure,new object[]{duration-airborne+CombatSimulation.TickDuration});owner.Refresh();
            Assert.AreEqual(MatchPhase.Combat,match.Phase);Assert.AreEqual(1,departures);Assert.AreSame(destination,rival.CurrentCell);Assert.IsNull(rival.ReservedCell);
            Assert.IsFalse(figure.IsMoving);Assert.That(Vector3.Distance(marker.FootPosition,toWorld),Is.LessThan(1e-4f));
            Assert.That(Vector3.Distance(marker.Renderer.transform.position,toWorld+new Vector3(0,-.035f,.02f)),Is.LessThan(1e-4f));
            Assert.AreEqual(1,owner.GetComponentsInChildren<OpponentEchoView>().Count(v=>v.Figure==figure));
        }
        [Test] public void RestoringPreparationSuppressionPreservesMinraUndergroundVisibility()
        {
            var root=new GameObject("underground-minra");roots.Add(root);var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");var actor=root.AddComponent<WhelpUnit>();actor.Initialize("minra",BoardSide.Red,UnitStats.FromDefinition(character.CreateRuntimeDefinition()));
            var view=root.AddComponent<UnitPresentation>();view.Configure(actor,null,character.Visuals);typeof(BattleUnit).GetProperty("IsUnderground").SetValue(actor,true);
            view.SetRivalContact(true);view.SetFullyHidden(true);view.SetFullyHidden(false);Assert.IsTrue(view.Renderer.forceRenderingOff,"Restoring a rival figure must not expose the underground body.");Assert.IsTrue(view.ContactShadowRenderer.forceRenderingOff,"Minra only exposes the independent dirt trail underground.");
            typeof(BattleUnit).GetProperty("IsUnderground").SetValue(actor,false);view.SetFullyHidden(false);Assert.IsFalse(view.Renderer.forceRenderingOff);
        }
    }
}
