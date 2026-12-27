using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class PreparationFigureTransportTests
    {
        const BindingFlags Private=BindingFlags.Instance|BindingFlags.NonPublic;
        readonly List<GameObject> roots=new List<GameObject>();
        readonly List<MatchConfig> configs=new List<MatchConfig>();
        [TearDown] public void Cleanup()
        {
            foreach(var root in roots)if(root!=null)Object.DestroyImmediate(root);
            foreach(var config in configs)if(config!=null)Object.DestroyImmediate(config);
            roots.Clear();configs.Clear();
        }
        MatchController Create(BoardSide side)
        {
            var root=new GameObject("preparation-privacy");roots.Add(root);
            var board=root.AddComponent<BoardManager>();var mapper=root.AddComponent<BoardWorldMapper>();
            mapper.Configure(board,root.transform,new Vector2(.6f,.4f),Vector2.zero);
            var config=MatchConfig.CreateDocumented();configs.Add(config);
            var match=root.AddComponent<MatchController>();match.enabled=false;match.Configure(config,board,mapper);
            bool blue=side==BoardSide.Blue;
            Assert.IsTrue(match.StartOnlineMatch(side,blue?"bugaloo":"anuik",new[]{"stein"},blue?"anuik":"bugaloo",new[]{"stein"},1906));
            return match;
        }
        static List<PreparationShadowPosition> Positions(MatchController match,BoardSide side)
        {var result=new List<PreparationShadowPosition>();match.CollectPreparationShadows(side,result);return result;}
        OnlineRoom Room(MatchController match)
        {
            var room=match.gameObject.AddComponent<OnlineRoom>();room.enabled=false;
            typeof(OnlineRoom).GetField("match",Private).SetValue(room,match);return room;
        }
        static object Packet(OnlineRoom room)=>typeof(OnlineRoom).GetMethod("BuildPreparationShadowPacket",Private).Invoke(room,null);
        static Vector2Int OtherCell(MatchController match, PouchState pouch)=>match.Config.FormationCells(pouch.Monster.Definition,pouch.Side)
            .First(p=>p!=pouch.Monster.Deployment&&!pouch.Owned.Values.Any(o=>o.Location==UnitLocation.Field&&o.Deployment==p));
        static void Reveal(MatchController a,MatchController b)
        {
            Assert.IsTrue(a.SetReady(true));Assert.IsTrue(b.SetReady(true));a.SetOpponentReady();b.SetOpponentReady();
            Assert.IsTrue(a.RevealOpponent(b.PreparationCommands,a.Round));Assert.IsTrue(b.RevealOpponent(a.PreparationCommands,b.Round));
        }
        static void Begin(MatchController a,MatchController b)
        {
            Reveal(a,b);Assert.IsTrue(a.StartOnlineCombat(a.Round));Assert.IsTrue(b.StartOnlineCombat(b.Round));
        }
        static void Next(MatchController match)
        {
            typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.RoundResult);
            Assert.IsTrue(match.NextOnlineRound(match.Round));
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void FirstRoundAndLegacyPacketsCannotExposeCurrentPlacement(BoardSide side)
        {
            var match=Create(side);var room=Room(match);
            var initial = match.Bot.Monster.Deployment;
            string hero = match.Bot.Monster.Definition.Id;
            var visible = Positions(match, match.RivalSide).Single();
            Assert.AreEqual(initial, visible.Cell);
            Assert.AreEqual(hero, visible.FigureId);
            Assert.AreEqual(initial, match.InspectOpponent(hero).Deployment);
            Assert.IsNull(Packet(room));
            Assert.IsTrue(match.Place(match.Player.Monster.Definition.Id,match.Board.GetCell(OtherCell(match,match.Player).x,OtherCell(match,match.Player).y)));
            Assert.IsNull(Packet(room),"Moving a unit must produce no placement packet.");
            var packet=new[]{new PreparationShadowPosition{Token=1,X=5,Y=5,FigureId="anuik"}};
            Assert.IsFalse(match.ApplyOpponentPreparationShadows(match.Round,int.MaxValue,packet));
            packet[0].X = 0;
            Assert.AreEqual(initial, Positions(match, match.RivalSide).Single().Cell);
            Assert.IsTrue(match.Bot.TrySetLocation(match.Bot.Monster.Definition.Id,UnitLocation.Field,OtherCell(match,match.Bot),out _));
            Assert.AreNotEqual(initial, match.Bot.Monster.Deployment);
            var after = Positions(match, match.RivalSide).Single();
            Assert.AreEqual(initial, after.Cell);
            Assert.AreEqual(hero, after.FigureId);
            Assert.AreEqual(visible.Token, after.Token);
            Assert.AreEqual(initial, match.InspectOpponent(hero).Deployment);
            Assert.IsNull(Packet(room));
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void TwoPeersKeepPreviousInitialFormationThroughPrivateMoveRevealAndCombat(BoardSide side)
        {
            var subject=Create(side);var peer=Create(side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue);
            var first=peer.Player.Monster.Deployment;
            Begin(subject,peer);Next(subject);Next(peer);
            var previous=Positions(subject,subject.RivalSide).Single();Assert.AreEqual(first,previous.Cell);
            var inspection=subject.InspectOpponent(peer.Player.Monster.Definition.Id);Assert.NotNull(inspection);
            var changed=OtherCell(peer,peer.Player);Assert.IsTrue(peer.Place(peer.Player.Monster.Definition.Id,peer.Board.GetCell(changed.x,changed.y)));
            Assert.IsNull(Packet(Room(peer)));Assert.AreEqual(first,Positions(subject,subject.RivalSide).Single().Cell);
            Reveal(subject,peer);
            Assert.AreEqual(changed,subject.Bot.Monster.Deployment,"Reveal is validated privately before the start barrier.");
            Assert.IsFalse(subject.Actors.Values.Any(a=>a.Side==subject.RivalSide),"Reveal must not create live rival actors.");
            Assert.AreEqual(first,Positions(subject,subject.RivalSide).Single().Cell);
            subject.Bot.Monster.PersistentDamageBonus+=123;
            var snapshot=subject.InspectOpponent(peer.Player.Monster.Definition.Id);
            Assert.AreEqual(inspection.PersistentDamageBonus,snapshot.PersistentDamageBonus);Assert.AreEqual(first,snapshot.Deployment);
            snapshot.PersistentDamageBonus+=999;snapshot.Deployment=changed;previous.X=changed.x;
            Assert.AreEqual(inspection.PersistentDamageBonus,subject.InspectOpponent(peer.Player.Monster.Definition.Id).PersistentDamageBonus);
            Assert.AreEqual(first,Positions(subject,subject.RivalSide).Single().Cell);
            subject.Bot.Monster.PersistentDamageBonus-=123;
            Assert.IsTrue(subject.StartOnlineCombat(subject.Round));Assert.IsTrue(peer.StartOnlineCombat(peer.Round));
            Assert.AreEqual(changed,subject.Actors[subject.Bot.Monster].CurrentCell.Coordinates);
            Assert.IsEmpty(Positions(subject,subject.RivalSide));
            for(int tick=0;tick<30;tick++){subject.Advance(.1f);peer.Advance(.1f);}
            Assert.AreEqual(subject.OnlineDigest(),peer.OnlineDigest());
            Next(subject);Next(peer);Assert.AreEqual(changed,Positions(subject,subject.RivalSide).Single().Cell,
                "History keeps deployment at combat start, not the final simulation cell.");
        }
        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void StaleOrForgedPlacementPacketsCannotReplaceRevealedHistory(BoardSide side)
        {
            var subject=Create(side);var peer=Create(side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue);Begin(subject,peer);Next(subject);Next(peer);
            string digest=subject.OnlineDigest();var snapshot=Positions(subject,subject.RivalSide).Single();
            foreach(int round in new[]{subject.Round-1,subject.Round,subject.Round+1})
                foreach(var incoming in new[]{Array.Empty<PreparationShadowPosition>(),new[]{new PreparationShadowPosition{Token=91,X=0,Y=0,FigureId="stein"}}})
                    Assert.IsFalse(subject.ApplyOpponentPreparationShadows(round,int.MaxValue,incoming));
            Assert.AreEqual(snapshot.Cell,Positions(subject,subject.RivalSide).Single().Cell);Assert.AreEqual(digest,subject.OnlineDigest());
            var room=Room(subject);typeof(OnlineRoom).GetMethod("ResetShadowTransport",Private).Invoke(room,null);Assert.IsNull(Packet(room),"Reconnect must not resend private placement.");
        }
    }
}
