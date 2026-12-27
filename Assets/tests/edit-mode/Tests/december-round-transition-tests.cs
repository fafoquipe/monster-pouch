using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class DecemberRoundTransitionTests
    {
        GameObject root;MatchController match;MatchConfig config;BoardManager board;
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        [SetUp]public void Setup()
        {
            root=new GameObject("actual-begin-round");board=root.AddComponent<BoardManager>();board.BuildBoard();
            var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,new Vector2(1,-1),Vector2.zero);
            config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=DocumentedRoster.CreateAll();match=root.AddComponent<MatchController>();match.Configure(config,board,mapper);
            Assert.IsTrue(match.StartMatch("bugaloo",new[]{"arboreo"},713));
            typeof(MatchController).GetField("<Phase>k__BackingField",Hidden).SetValue(match,MatchPhase.RoundResult);
        }
        [TearDown]public void Cleanup(){match.Menu();Object.DestroyImmediate(root);Object.DestroyImmediate(config);}
        [Test]public void ActualBeginRoundWaitsBeforeDestroyingBoardActorsOrIncrementingRound()
        {
            Action complete=null;int requests=0;match.RoundTransitionRequested+=done=>{requests++;complete=done;};
            var cell=board.GetCell(0,0);var actors=match.Actors.Values.ToArray();int changed=0;match.Changed+=()=>changed++;
            match.NextRound();match.NextRound();match.Advance(100);
            Assert.AreEqual(1,requests);Assert.AreEqual(1,match.Round);Assert.AreSame(cell,board.GetCell(0,0));CollectionAssert.AreEquivalent(actors,match.Actors.Values);Assert.AreEqual(0,changed);
            complete();Assert.AreEqual(2,match.Round);Assert.AreEqual(MatchPhase.Preparation,match.Phase);Assert.AreNotSame(cell,board.GetCell(0,0));Assert.AreEqual(1,changed);
            complete();Assert.AreEqual(2,match.Round);Assert.AreEqual(1,changed);
        }
        [Test]public void MenuAndNewSessionInvalidateAnOldCoveredCallback()
        {
            Action complete=null;match.RoundTransitionRequested+=done=>complete=done;match.NextRound();Assert.NotNull(complete);
            match.Menu();complete();Assert.AreEqual(MatchPhase.Menu,match.Phase);Assert.AreEqual(0,match.Round);
            Assert.IsTrue(match.StartMatch("bugaloo",new[]{"arboreo"},714));complete();Assert.AreEqual(1,match.Round);Assert.AreEqual(MatchPhase.Preparation,match.Phase);
        }
        [Test]public void NoPresentationListenerKeepsSynchronousHeadlessBehavior(){match.NextRound();Assert.AreEqual(2,match.Round);Assert.AreEqual(MatchPhase.Preparation,match.Phase);}
        [TestCase(BoardSide.Blue)][TestCase(BoardSide.Red)]public void OnlineAlsoRetainsActorsUntilItsCoveredCallback(BoardSide side)
        {
            match.Menu();Assert.IsTrue(match.StartOnlineMatch(side,"bugaloo",new[]{"arboreo"},"bugaloo",new[]{"arboreo"},715));
            typeof(MatchController).GetField("<Phase>k__BackingField",Hidden).SetValue(match,MatchPhase.RoundResult);
            int requests=0;Action complete=null;match.RoundTransitionRequested+=done=>{requests++;complete=done;};
            var cell=board.GetCell(0,0);var actors=match.Actors.Values.ToArray();
            Assert.IsTrue(match.NextOnlineRound(1));Assert.AreEqual(1,match.Round);Assert.AreEqual(1,requests);
            Assert.IsTrue(match.RoundTransitionPending);Assert.AreSame(cell,board.GetCell(0,0));
            CollectionAssert.AreEquivalent(actors,match.Actors.Values);
            Assert.IsFalse(match.NextOnlineRound(1));
            complete();Assert.AreEqual(2,match.Round);Assert.IsFalse(match.RoundTransitionPending);
            complete();Assert.AreEqual(2,match.Round);
        }
    }
}
