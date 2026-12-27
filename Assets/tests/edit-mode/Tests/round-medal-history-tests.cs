using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class RoundMedalHistoryTests
    {
        GameObject root;
        MatchConfig config;
        MatchController match;

        [SetUp] public void Setup()
        {
            root = new GameObject("round-medal-history");
            config = MatchConfig.CreateDefault(); config.RoundIncome = new[] { 0 };
            var board = root.AddComponent<BoardManager>(); board.BuildBoard();
            var mapper = root.AddComponent<BoardWorldMapper>();
            mapper.Configure(board, root.transform, Vector2.one, Vector2.zero);
            match = root.AddComponent<MatchController>(); match.Configure(config, board, mapper);
            match.CurrentLocalTrophies = () => 1500; // Unlock the synthetic historical catalogue for bot selection.
        }

        [TearDown] public void Cleanup()
        {
            Object.DestroyImmediate(root); Object.DestroyImmediate(config); Time.timeScale = 1;
        }

        void AssertStarted(bool started, string operation)
        {
            Assert.IsTrue(started, operation + " with CreateDefault and its default Whelps failed. Phase: " +
                match.Phase + "; Notice: " + match.Notice);
        }

        void Start()
        {
            // Null selects this synthetic catalogue's own Whelps (dummy and bugui).
            AssertStarted(match.StartMatch("bugaloo", null, 261126), "StartMatch(bugaloo)");
            Assert.AreEqual(3, match.WinsToWin);
        }

        void BeginCombat()
        {
            match.Ready();
            if (match.IsOnline)
            {
                match.SetOpponentReady(true);
                Assert.IsTrue(match.RevealOpponent(Array.Empty<PreparationCommand>(), match.Round));
                Assert.IsTrue(match.StartOnlineCombat(match.Round));
            }
            Assert.AreEqual(MatchPhase.Combat, match.Phase);
        }

        void Finish(BoardSide winner)
        {
            BeginCombat();
            foreach (var actor in match.Actors.Values.Where(a => a.RoundSide != winner).ToArray())
                actor.ApplyDamage(actor.CurrentHealth + 999);
            match.Advance(.1f);
            Assert.AreEqual(winner, match.LastRoundWinner);
            Assert.IsTrue(match.Phase == MatchPhase.RoundResult || match.Phase == MatchPhase.MatchResult);
        }

        void Draw()
        {
            BeginCombat();
            // The existing simulation resolves an empty combat as a draw. This
            // exercises a real null winner without fabricating a score/history.
            match.Simulation.Begin(Array.Empty<BattleUnit>());
            Assert.IsTrue(match.Simulation.Finished); Assert.IsNull(match.Simulation.Winner);
            match.Advance(.1f);
            Assert.AreEqual(MatchPhase.RoundResult, match.Phase);
        }

        void Next()
        {
            int before = match.Round;
            if (match.IsOnline) Assert.IsTrue(match.NextOnlineRound(before));
            else match.NextRound();
            Assert.AreEqual(before + 1, match.Round);
            Assert.AreEqual(MatchPhase.Preparation, match.Phase);
        }

        void Empty()
        {
            Assert.IsNull(match.WonRoundAt(BoardSide.Blue, 0));
            Assert.IsNull(match.WonRoundAt(BoardSide.Red, 0));
        }

        [Test] public void WinsInRoundsOneAndThreeKeepThoseNumbersAcrossNextRound()
        {
            Start(); Finish(BoardSide.Blue); Next(); Finish(BoardSide.Red); Next(); Finish(BoardSide.Blue); Next();
            Assert.AreEqual(4, match.Round); Assert.IsNull(match.LastRoundWinner);
            Assert.AreEqual(2, match.PlayerWins); Assert.AreEqual(1, match.BotWins);
            Assert.AreEqual(1, match.WonRoundAt(match.LocalSide, 0).RoundNumber);
            Assert.AreEqual(3, match.WonRoundAt(match.LocalSide, 1).RoundNumber);
            Assert.AreEqual(2, match.WonRoundAt(match.RivalSide, 0).RoundNumber);
            Assert.IsNull(match.WonRoundAt(match.LocalSide, 2));
            Assert.IsNull(match.WonRoundAt(match.LocalSide, -1));
        }

        [Test] public void DrawAddsNoMedalAndDoesNotConsumeTheNextWinIndex()
        {
            Start(); Draw(); Empty(); Assert.AreEqual(0, match.PlayerWins); Assert.AreEqual(0, match.BotWins);
            Next(); Finish(BoardSide.Blue);
            Assert.AreEqual(2, match.WonRoundAt(match.LocalSide, 0).RoundNumber);
            Assert.AreEqual(1, match.PlayerWins); Assert.IsNull(match.WonRoundAt(match.LocalSide, 1));
        }

        [Test] public void RepeatedResultCommitCannotDuplicateScoreMedalOrNotification()
        {
            Start(); int notifications = 0;
            match.Changed += () => { if (match.Phase == MatchPhase.RoundResult) notifications++; };
            Finish(BoardSide.Blue);
            var medal = match.WonRoundAt(match.LocalSide, 0);
            var end = typeof(MatchController).GetMethod("EndRound", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(end); end.Invoke(match, null); end.Invoke(match, null);
            Assert.AreEqual(1, match.PlayerWins); Assert.AreEqual(0, match.BotWins);
            Assert.AreEqual(1, notifications); Assert.AreSame(medal, match.WonRoundAt(match.LocalSide, 0));
            Assert.IsNull(match.WonRoundAt(match.LocalSide, 1));
        }

        [Test] public void RedOnlineLocalSideGetsItsOwnActualRoundNumbers()
        {
            AssertStarted(match.StartOnlineMatch(BoardSide.Red, "bugaloo", null, "popow", null, 261127),
                "StartOnlineMatch(local Red bugaloo, rival Blue popow)");
            Finish(BoardSide.Red); Next(); Finish(BoardSide.Blue); Next(); Finish(BoardSide.Red);
            Assert.AreEqual(BoardSide.Red, match.LocalSide);
            Assert.AreEqual(2, match.PlayerWins); Assert.AreEqual(1, match.BotWins);
            Assert.AreEqual(1, match.WonRoundAt(match.LocalSide, 0).RoundNumber);
            Assert.AreEqual(3, match.WonRoundAt(match.LocalSide, 1).RoundNumber);
            Assert.AreEqual(2, match.WonRoundAt(match.RivalSide, 0).RoundNumber);
        }

        [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
        public void DecisiveThirdConsecutiveWinIsTheTrophyEvenInRoundThree(BoardSide side)
        {
            Start(); Finish(side); Next(); Finish(side); Next(); Finish(side);
            Assert.AreEqual(MatchPhase.MatchResult, match.Phase); Assert.AreEqual(3, match.Round);
            Assert.IsFalse(match.WonRoundAt(side, 0).WonMatch); Assert.IsFalse(match.WonRoundAt(side, 1).WonMatch);
            Assert.IsTrue(match.WonRoundAt(side, 2).WonMatch); Assert.AreEqual(3, match.WonRoundAt(side, 2).RoundNumber);
        }

        [Test] public void ActualRoundBeyondFiveIsNotClampedOrReplacedWithTheWinCount()
        {
            Start(); for (int i = 0; i < 3; i++) { Draw(); Next(); }
            Finish(BoardSide.Blue); Next(); Finish(BoardSide.Red); Next(); Finish(BoardSide.Blue);
            Assert.AreEqual(6, match.Round); Assert.AreEqual(2, match.PlayerWins);
            Assert.AreEqual(4, match.WonRoundAt(match.LocalSide, 0).RoundNumber);
            Assert.AreEqual(6, match.WonRoundAt(match.LocalSide, 1).RoundNumber);
            Assert.IsFalse(match.WonRoundAt(match.LocalSide, 1).WonMatch);
        }

        [TestCase("start")] [TestCase("rematch")] [TestCase("menu")]
        [TestCase("configure")] [TestCase("online")]
        public void StartingANewContextClearsAllOldMedals(string action)
        {
            Start(); Finish(BoardSide.Blue); Assert.IsNotNull(match.WonRoundAt(BoardSide.Blue, 0));
            switch (action)
            {
                case "start": AssertStarted(match.StartMatch("popow", null, 73), "StartMatch(popow) after a win"); break;
                case "rematch": match.Rematch(); break;
                case "menu": match.Menu(); break;
                case "configure": match.Configure(config, match.Board, match.Mapper); break;
                case "online": AssertStarted(match.StartOnlineMatch(BoardSide.Red, "bugaloo", null, "popow", null, 73),
                    "StartOnlineMatch(local Red bugaloo, rival Blue popow) after a win"); break;
            }
            Empty();
        }

        [Test] public void TrainingAndTrainingRestartNeverInheritMedalsFromThePreviousMatch()
        {
            Start(); Finish(BoardSide.Blue); match.Menu();
            AssertStarted(match.StartTraining("bugaloo", null), "StartTraining(bugaloo) after a win"); Empty();
            AssertStarted(match.RestartTraining(), "RestartTraining(bugaloo)"); Empty();
            match.Menu(); Start(); Empty();
        }
    }
}
