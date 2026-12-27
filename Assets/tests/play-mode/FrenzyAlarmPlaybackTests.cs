using System.Collections;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class FrenzyAlarmPlaybackTests
{
    GameObject root;
    MatchController match;
    BoardManager board;
    FrenzyAlarmPlayer player;
    BattleUnit blue, red;
    float volume;
    AudioSource Voice => root.GetComponentInChildren<AudioSource>();

    [SetUp] public void SetUp()
    {
        root = new GameObject("Frenzy alarm fixture");
        match = root.AddComponent<MatchController>();
        match.enabled = false;
        board = root.AddComponent<BoardManager>();
        board.BuildBoard();
        blue = Place(BoardSide.Blue, 6);
        red = Place(BoardSide.Red, 2);
        volume = .8f;
        player = root.AddComponent<FrenzyAlarmPlayer>();
        player.Configure(match, () => volume);
        Begin();
    }

    [TearDown] public void TearDown()
    {
        match.Simulation?.Stop();
        Object.DestroyImmediate(root);
        Time.timeScale = 1f;
    }

    BattleUnit Place(BoardSide side, int y)
    {
        var go = new GameObject(side.ToString());
        go.transform.SetParent(root.transform);
        var actor = go.AddComponent<WhelpUnit>();
        actor.Initialize(side.ToString(), side, new UnitStats(10000, 0));
        typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor, true);
        Assert.IsTrue(board.TryOccupyCell(actor, 2, y));
        return actor;
    }

    void Phase(MatchPhase phase) => typeof(MatchController).GetProperty("Phase").SetValue(match, phase);
    void Begin()
    {
        match.Simulation?.Stop();
        var simulation = new CombatSimulation(board, frenzy: new FrenzySettings { DurationSeconds = 5 });
        simulation.Begin(new[] { blue, red });
        typeof(CombatSimulation).GetProperty("TimeoutTickLimit", BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(simulation, 80);
        typeof(MatchController).GetProperty("Simulation").SetValue(match, simulation);
        Phase(MatchPhase.Combat);
    }
    void Enter() { match.Simulation.Step(3.1f); Assert.IsTrue(match.Simulation.Frenzy.IsActive); }

    [Test] public void OriginalAlarmLoadsAsOneSecondWithoutLooping()
    {
        var clip = Resources.Load<AudioClip>(FrenzyAlarmPlayer.ResourcePath);
        Assert.IsNotNull(clip);
        Assert.AreEqual(1f, clip.length, .05f);
        Assert.AreEqual(48000, clip.frequency);
        Assert.AreEqual(AudioClipLoadType.DecompressOnLoad, clip.loadType);
        Assert.IsFalse(Voice.loop);
        Assert.AreEqual(0f, Voice.spatialBlend);
    }

    [UnityTest] public IEnumerator OnlyRealSimulationEntryPlaysOnceEvenOnADecisiveRound()
    {
        typeof(MatchController).GetProperty("PlayerWins").SetValue(match, 2);
        typeof(MatchController).GetProperty("BotWins").SetValue(match, 2);
        Phase(MatchPhase.Preparation);
        yield return null;
        Assert.AreEqual(0, player.PlayedCount);
        Phase(MatchPhase.Combat);
        match.Simulation.Step(2.9f);
        yield return null;
        Assert.IsFalse(match.Simulation.Frenzy.IsActive);
        Assert.AreEqual(0, player.PlayedCount);
        match.Simulation.Step(.2f);
        yield return null;
        Assert.AreEqual(1, player.PlayedCount);
        Assert.IsTrue(player.IsPlaying);
        Assert.AreEqual(volume * FrenzyAlarmPlayer.Gain, Voice.volume, .001f);
        yield return null; yield return null;
        Assert.AreEqual(1, player.PlayedCount);
        yield return new WaitForSecondsRealtime(1.1f);
        Assert.IsFalse(player.IsPlaying);
        Assert.AreEqual(1, player.PlayedCount);
    }

    [UnityTest] public IEnumerator PauseResumesTheSameSampleAndRoundExitStopsIt()
    {
        Enter(); yield return null;
        yield return new WaitForSecondsRealtime(.08f);
        match.Pause(true); yield return null;
        int sample = Voice.timeSamples;
        Assert.IsFalse(player.IsPlaying);
        yield return new WaitForSecondsRealtime(.08f);
        Assert.AreEqual(sample, Voice.timeSamples);
        match.Pause(false); yield return null;
        Assert.IsTrue(player.IsPlaying);
        Assert.GreaterOrEqual(Voice.timeSamples, sample);
        Assert.AreEqual(1, player.PlayedCount);
        Phase(MatchPhase.RoundResult); yield return null;
        Assert.IsFalse(player.IsPlaying);
        Phase(MatchPhase.Combat); yield return null;
        Assert.AreEqual(1, player.PlayedCount);
        Assert.IsFalse(player.IsPlaying);
    }

    [UnityTest] public IEnumerator MutedEntryIsConsumedAndNewSimulationCanWarnAgain()
    {
        volume = 0f; Enter(); yield return null;
        Assert.AreEqual(0, player.PlayedCount);
        volume = .8f; yield return null;
        Assert.AreEqual(0, player.PlayedCount);
        Assert.IsFalse(player.IsPlaying);
        Begin(); yield return null;
        Enter(); yield return null;
        Assert.AreEqual(1, player.PlayedCount);
        Assert.IsTrue(player.IsPlaying);
        volume = .4f; yield return null;
        Assert.AreEqual(.4f * FrenzyAlarmPlayer.Gain, Voice.volume, .001f);
        volume = 0f; yield return null;
        Assert.IsFalse(player.IsPlaying);
        volume = .8f; yield return null;
        Assert.IsFalse(player.IsPlaying);
        Assert.AreEqual(1, player.PlayedCount);
        Begin(); yield return null;
        Assert.IsFalse(player.IsPlaying);
        Enter(); yield return null;
        Assert.AreEqual(2, player.PlayedCount);
    }

    [UnityTest] public IEnumerator PausedEntryWaitsAndAppSuspensionResumesWithoutReplay()
    {
        match.Pause(true); Enter(); yield return null;
        Assert.AreEqual(0, player.PlayedCount);
        match.Pause(false); yield return null;
        Assert.AreEqual(1, player.PlayedCount);
        yield return new WaitForSecondsRealtime(.08f);
        player.SendMessage("OnApplicationPause", true); yield return null;
        int sample = Voice.timeSamples;
        Assert.IsFalse(player.IsPlaying);
        yield return new WaitForSecondsRealtime(.08f);
        Assert.AreEqual(sample, Voice.timeSamples);
        player.SendMessage("OnApplicationPause", false); yield return null;
        Assert.IsTrue(player.IsPlaying);
        Assert.GreaterOrEqual(Voice.timeSamples, sample);
        Assert.AreEqual(1, player.PlayedCount);
    }
}
