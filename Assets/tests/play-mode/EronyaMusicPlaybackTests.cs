using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class EronyaMusicPlaybackTests
{
    GameObject root;
    MatchConfig config;
    MatchController match;
    EronyaMusicPlayer music;
    AudioSource voice;

    [SetUp] public void CreatePlayer()
    {
        root = new GameObject("Music playback fixture");
        var board = root.AddComponent<BoardManager>();
        board.BuildBoard();
        var mapper = root.AddComponent<BoardWorldMapper>();
        mapper.Configure(board,root.transform,new Vector2(1,-1),Vector2.zero);
        config = ScriptableObject.CreateInstance<MatchConfig>();
        config.Units = DocumentedRoster.CreateAll();
        config.RoundIncome = new[]{50};
        match = root.AddComponent<MatchController>();
        match.Configure(config,board,mapper);
        match.enabled = false;
        music = root.AddComponent<EronyaMusicPlayer>();
        music.Configure(match,()=>true);
        voice = root.transform.Find("Music").GetComponent<AudioSource>();
    }

    [TearDown] public void RemovePlayer()
    {
        Object.DestroyImmediate(root);
        Object.DestroyImmediate(config);
    }

    IEnumerator WaitFor(string file, bool loop)
    {
        float deadline=Time.realtimeSinceStartup+8;
        while(music.CurrentFile!=file && Time.realtimeSinceStartup<deadline) yield return null;
        Assert.AreEqual(file,music.CurrentFile);
        Assert.IsNotNull(voice.clip);
        Assert.Greater(voice.clip.length,loop?80f:1f);
        Assert.AreEqual(loop,voice.loop);
    }

    void EndCombat(BoardSide losingSide)
    {
        foreach(var actor in match.Actors.Values.Where(a=>a.Side==losingSide))
            actor.ApplyDamage(actor.CurrentHealth);
        match.Advance(.1f);
    }

    [Test] public void SummonDeathsAdvanceTheRoundSequenceForTheirSide()
    {
        Assert.IsTrue(match.StartMatch("bugaloo",new[]{"tsu"},417));
        match.Ready();
        var calls = new List<string>();
        match.Sound += id => { if (id.StartsWith("KO_")) calls.Add(id); };
        var simulation = match.Simulation;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var clock = typeof(CombatSimulation).GetMethod("Clock", flags);
        var spawn = typeof(CombatSimulation).GetMethod("Spawn", flags);
        var red = match.Actors.Values.First(a => a.Side == BoardSide.Red);
        var blue = match.Actors.Values.First(a => a.Side == BoardSide.Blue);
        var cells = (from x in Enumerable.Range(0, BoardManager.Width)
                     from y in Enumerable.Range(0, BoardManager.Height)
                     let cell = match.Board.GetCell(x,y)
                     where !cell.IsOccupied && !cell.IsReserved && !cell.IsBlocked
                     select cell).Take(19).ToArray();
        for (int i = 0; i < cells.Length; i++)
        {
            var owner = clock.Invoke(simulation, new object[]{i == 18 ? blue : red});
            spawn.Invoke(simulation, new object[]{owner, cells[i], "dummy"});
        }
        var summons = match.Actors.Values.Where(a => a.IsCombatSummon).ToArray();
        Assert.AreEqual(19, summons.Length);
        foreach (var summon in summons) summon.ApplyDamage(summon.CurrentHealth);
        match.Advance(.1f);
        Assert.AreEqual(19, calls.Count);
        CollectionAssert.AreEqual(new[]{"KO_01","KO_02","KO_03","KO_04","KO_05"}, calls.Take(5));
        CollectionAssert.AreEquivalent(new[]{"KO_03","KO_04","KO_05"}, calls.Skip(5).Take(13).Distinct());
        Assert.AreEqual("KO_ally", calls.Last());
        calls.Clear();
        EndCombat(BoardSide.Red);
        Assert.IsTrue(calls.Any() && calls.All(id => id == "KO_03" || id == "KO_04" || id == "KO_05"));
        match.NextRound();
        match.Ready();
        calls.Clear();
        EndCombat(BoardSide.Red);
        Assert.AreEqual("KO_01", calls.First());
    }

    [UnityTest] public IEnumerator LobbyOrdinaryRoundsDecisiveAndBothFinalsUseOriginalOggs()
    {
        yield return WaitFor("Eronya_Lobby_Rumbo_a_Eronya_LOOP_V1",true);
        foreach(var losingSide in new[]{BoardSide.Red,BoardSide.Blue})
        {
            Assert.IsTrue(match.StartMatch("bugaloo",new[]{"tsu"},417,"royal","naturalis"));
            yield return WaitFor("Royal_Court_01_Preparacion_LOOP_V2",true);
            var original=voice.clip;
            match.Ready();
            yield return null;
            Assert.AreSame(original,voice.clip);
            EndCombat(losingSide);
            yield return null;
            Assert.AreEqual(MatchPhase.RoundResult,match.Phase);
            Assert.AreSame(original,voice.clip);
            match.NextRound();
            yield return WaitFor("Naturalis_01_Preparacion_LOOP_V2",true);
            match.Ready();
            EndCombat(losingSide);
            yield return null;
            Assert.AreEqual("Naturalis_01_Preparacion_LOOP_V2",music.CurrentFile);
            match.NextRound();
            string personal=losingSide==BoardSide.Red?"Royal_Court":"Naturalis";
            yield return WaitFor(personal+"_02_Combate_V4",true);
            match.Ready();
            EndCombat(losingSide);
            Assert.AreEqual(MatchPhase.MatchResult,match.Phase);
            yield return WaitFor(losingSide==BoardSide.Red?"Royal_Court_Victoria_Corta_V1":"Royal_Court_Derrota_Corta_V2",false);
            var ending=voice.clip;
            yield return new WaitForSecondsRealtime(ending.length+.15f);
            Assert.AreSame(ending,voice.clip);
            Assert.IsFalse(voice.isPlaying);
            match.Menu();
            yield return WaitFor("Eronya_Lobby_Rumbo_a_Eronya_LOOP_V1",true);
        }
    }
}
