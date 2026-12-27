using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class RoundResultAudioPlaybackTests
{
    GameObject root;
    MatchConfig config;
    MatchController match;
    RoundResultAudioPlayer player;
    float volume;
    static void Set(object target, string property, object value) => target.GetType().GetProperty(property).SetValue(target,value);
    AudioSource Roll => root.transform.Find("Tiebreak roll").GetComponent<AudioSource>();
    AudioSource Result => root.transform.Find("Tiebreak local result").GetComponent<AudioSource>();

    void Create(BoardSide local = BoardSide.Blue, bool win = true, float bars = 3.2f)
    {
        root = new GameObject("Round audio fixture");
        var board = root.AddComponent<BoardManager>(); board.BuildBoard();
        var mapper = root.AddComponent<BoardWorldMapper>(); mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
        config = ScriptableObject.CreateInstance<MatchConfig>(); config.Units = DocumentedRoster.CreateAll();
        config.RoundIncome = new[]{50};
        match = root.AddComponent<MatchController>(); match.Configure(config,board,mapper); match.enabled = false;
        Assert.IsTrue(match.StartOnlineMatch(local,"bugaloo",new[]{"tsu"},"popow",new[]{"tsu"},7117,"royal","royal"));
        match.Config.RoundUI.healthComparisonDuration = bars;
        var sim = new CombatSimulation(board,40,0);
        Set(sim,"EronyaRoundCompared",true);
        Set(match,"Simulation",sim); Set(match,"Phase",MatchPhase.MatchResult);
        Set(match,"LastRoundWinner",win ? match.LocalSide : match.RivalSide);
        Set(match,"PlayerWins",win ? match.WinsToWin : 0); Set(match,"BotWins",win ? 0 : match.WinsToWin);
        volume = .65f;
        player = root.AddComponent<RoundResultAudioPlayer>(); player.Configure(match,()=>volume);
    }

    [TearDown] public void Cleanup()
    {
        if(root != null) Object.DestroyImmediate(root);
        if(config != null) Object.DestroyImmediate(config);
        Time.timeScale = 1;
    }

    [UnityTest] public IEnumerator RedobleUsesBothBoundariesAndTheConfiguredDurationAndPauses()
    {
        Create(bars: 5.7f);
        float start = match.RoundHealthStartTime, end = start + match.RoundHealthDuration;
        Assert.Greater(match.RoundHealthDuration,5.6f);
        Set(match,"RoundResultElapsed",start-.001f); yield return null;
        Assert.IsFalse(Roll.isPlaying); Assert.IsFalse(RoundResultAudioPlayer.InHealthWindow(match));
        Set(match,"RoundResultElapsed",start); yield return null;
        Assert.IsTrue(Roll.isPlaying); Assert.IsTrue(Roll.loop); Assert.AreEqual("desempate_redoble_loop",Roll.clip.name);
        Set(match,"RoundResultElapsed",end-.001f); yield return null;
        Assert.IsTrue(Roll.isPlaying); Assert.AreEqual(0,player.ResultCueCount);
        Set(match,"Paused",true); yield return null; Assert.IsFalse(Roll.isPlaying);
        float frozen=match.RoundResultElapsed; match.Advance(10); Assert.AreEqual(frozen,match.RoundResultElapsed);
        Set(match,"Paused",false); yield return null; Assert.IsTrue(Roll.isPlaying);
        Set(match,"RoundResultElapsed",end); yield return null;
        Assert.IsFalse(RoundResultAudioPlayer.InHealthWindow(match)); Assert.AreEqual(1,player.ResultCueCount);
        // The fade is updated in LateUpdate; a slow editor frame may resume a
        // realtime coroutine before that update has run. Wait for the audio state.
        float deadline=Time.realtimeSinceStartup+2;
        while(Roll.isPlaying&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(Roll.isPlaying);
        Assert.IsTrue(Result.isPlaying); Assert.AreNotSame(Roll,Result);
    }

    [UnityTest] public IEnumerator LocalOutcomeHasOneReceiptAcrossReconfigureRebuildMuteAndMenu()
    {
        foreach(var local in new[]{BoardSide.Blue,BoardSide.Red})
        foreach(bool win in new[]{false,true})
        {
            Create(local,win,bars:.7f);
            Set(match,"RoundResultElapsed",match.RoundCardsStartTime+.01f); volume=0; yield return null;
            string expected=win?"desempate_platillo":"desempate_derrota_trompetas";
            Assert.AreEqual(expected,player.LastResultClip); Assert.AreEqual(1,player.ResultCueCount); Assert.AreEqual(0,Result.volume);
            Assert.IsFalse(RoundResultAudioPlayer.FinalMusicReady(match));
            var ko=root.AddComponent<AudioSource>(); ko.clip=Resources.Load<AudioClip>("MonsterPouch/Sfx/Round/KO_ally"); ko.Play();
            player.Configure(match,()=>volume); yield return null;
            Assert.AreEqual(1,player.ResultCueCount); Assert.IsTrue(ko.isPlaying,"Result reconfiguration must not stop KO.");
            Object.DestroyImmediate(player);
            player=root.AddComponent<RoundResultAudioPlayer>(); player.Configure(match,()=>volume); yield return null;
            Assert.AreEqual(0,player.ResultCueCount,"A reconstructed component cannot replay the receipt.");
            Set(match,"RoundResultElapsed",match.RoundCardsStartTime+RoundResultAudioPlayer.LocalResultDuration(match)-.001f);
            Assert.IsFalse(RoundResultAudioPlayer.FinalMusicReady(match));
            Set(match,"RoundResultElapsed",match.RoundCardsStartTime+RoundResultAudioPlayer.LocalResultDuration(match));
            Assert.IsTrue(RoundResultAudioPlayer.FinalMusicReady(match));
            volume=.65f; yield return null; Assert.AreEqual(0,player.ResultCueCount);
            Set(match,"Phase",MatchPhase.Menu); yield return null; Assert.IsFalse(player.IsPlaying);
            Object.DestroyImmediate(root); Object.DestroyImmediate(config); root=null;config=null;
        }
    }

    [UnityTest] public IEnumerator MoreHealthContributorsExtendTheRollWithTheExistingOrbSchedule()
    {
        foreach(int count in new[]{2,12})
        {
            Create(bars:.1f);
            var units=new List<BattleUnit>();
            for(int i=0;i<count;i++)
            {
                var go=new GameObject("Health contributor "+i);go.transform.SetParent(root.transform);
                var unit=go.AddComponent<WhelpUnit>();unit.Initialize("health-"+i,i%2==0?BoardSide.Blue:BoardSide.Red,new UnitStats(100,0));units.Add(unit);
            }
            Set(match.Simulation,"HealthSummary",new RoundHealthSummary(units));
            Assert.AreEqual(RoundHealthOrbSchedule.Duration(.1f,count),match.RoundHealthDuration,.00001f);
            Set(match,"RoundResultElapsed",match.RoundHealthStartTime+match.RoundHealthDuration-.001f);yield return null;
            Assert.IsTrue(Roll.isPlaying);Assert.AreEqual(0,player.ResultCueCount);
            Set(match,"RoundResultElapsed",match.RoundCardsStartTime);yield return null;
            Assert.AreEqual(1,player.ResultCueCount);
            Object.DestroyImmediate(root);Object.DestroyImmediate(config);root=null;config=null;
        }
    }

    [UnityTest] public IEnumerator SessionAndRoundChangesAllowANewResultButPauseAndDisableNeverRepeatIt()
    {
        Create(); Set(match,"RoundResultElapsed",match.RoundCardsStartTime); Set(match,"Paused",true);
        yield return null; Assert.AreEqual(0,player.ResultCueCount);
        Set(match,"Paused",false); yield return null; Assert.AreEqual(1,player.ResultCueCount);
        player.enabled=false; yield return null; Assert.IsFalse(player.IsPlaying);
        player.enabled=true; yield return null; Assert.AreEqual(1,player.ResultCueCount);
        Set(match,"Round",match.Round+1); yield return null; Assert.AreEqual(2,player.ResultCueCount);
        Set(match,"SessionId",Guid.NewGuid().ToString("N")); yield return null; Assert.AreEqual(3,player.ResultCueCount);
        player.SendMessage("OnApplicationPause",true); yield return null; Assert.IsFalse(player.IsPlaying);
        player.SendMessage("OnApplicationPause",false); yield return null; Assert.AreEqual(3,player.ResultCueCount);
    }

    [UnityTest] public IEnumerator FinalMusicWaitsForActualLocalClipAndLateVerificationEvenWithMutedFx()
    {
        foreach(bool win in new[]{true,false})
        {
            Create(win:win); volume=0;
            bool verified=false;
            var music=root.AddComponent<EronyaMusicPlayer>(); music.Configure(match,()=>verified);
            var select=typeof(EronyaMusicPlayer).GetMethod("Select",BindingFlags.Instance|BindingFlags.NonPublic);
            string Role()
            {
                var cue=select.Invoke(music,null);
                return (string)cue.GetType().GetField("role").GetValue(cue);
            }
            float duration=Resources.Load<AudioClip>("MonsterPouch/Sfx/Round/"+(win?"desempate_platillo":"desempate_derrota_trompetas")).length;
            Assert.AreEqual(duration,RoundResultAudioPlayer.LocalResultDuration(match),.0001f);
            Set(match,"RoundResultElapsed",match.RoundHealthStartTime); Assert.IsTrue(RoundResultAudioPlayer.DucksMusic(match));
            verified=true;
            Set(match,"RoundResultElapsed",match.RoundCardsStartTime+duration-.001f); Assert.AreNotEqual(win?"win":"loss",Role());
            verified=false;
            Set(match,"RoundResultElapsed",match.RoundCardsStartTime+duration); Assert.AreNotEqual(win?"win":"loss",Role());
            verified=true;
            string state=$"phase={match.Phase}, wins={match.PlayerWins}/{match.WinsToWin}, online={match.IsOnline}, ready={RoundResultAudioPlayer.FinalMusicReady(match)}, clock={match.RoundResultElapsed:R}, deadline={(match.RoundCardsStartTime+RoundResultAudioPlayer.LocalResultDuration(match)):R}, clip={duration:R}";
            Assert.IsTrue(RoundResultAudioPlayer.FinalMusicReady(match),state);
            Assert.AreEqual(win?"win":"loss",Role(),state);
            Set(match,"Phase",MatchPhase.RoundResult); Assert.AreNotEqual("win",Role()); Assert.AreNotEqual("loss",Role());
            yield return null;
            Object.DestroyImmediate(root); Object.DestroyImmediate(config);root=null;config=null;
        }
    }

    [TestCase(BoardSide.Blue)] [TestCase(BoardSide.Red)]
    public void KnockoutSelectorUsesRoundSideAndKeepsTerminalReceipt(BoardSide local)
    {
        Create(local); match.Menu();
        Assert.IsTrue(match.StartOnlineMatch(local,"bugaloo",new[]{"tsu"},"popow",new[]{"tsu"},9123));
        match.SetReady(true);match.SetOpponentReady(true);
        Assert.IsTrue(match.RevealOpponent(Array.Empty<PreparationCommand>(),match.Round));
        Assert.IsTrue(match.StartOnlineCombat(match.Round));
        var calls=new List<string>(); match.Sound+=id=>{if(id.StartsWith("KO_"))calls.Add(id);};
        var play=typeof(MatchController).GetMethod("PlayKnockoutSound",BindingFlags.Instance|BindingFlags.NonPublic);
        var ally=match.Actors.Values.First(a=>a.RoundSide==local);
        var rival=match.Actors.Values.First(a=>a.RoundSide!=local);
        play.Invoke(match,new object[]{ally}); Assert.IsEmpty(calls,"Living actors cannot emit KO.");
        ally.ApplyDamage(ally.CurrentHealth);
        typeof(BattleUnit).GetProperty("IsReviving").SetValue(ally,true); play.Invoke(match,new object[]{ally}); Assert.IsEmpty(calls);
        typeof(BattleUnit).GetProperty("IsReviving").SetValue(ally,false);Set(ally,"IsRoundFrozen",true); play.Invoke(match,new object[]{ally});Assert.IsEmpty(calls);
        Set(ally,"IsRoundFrozen",false); play.Invoke(match,new object[]{ally}); play.Invoke(match,new object[]{ally});
        rival.ApplyDamage(rival.CurrentHealth); play.Invoke(match,new object[]{rival}); play.Invoke(match,new object[]{rival});
        CollectionAssert.AreEqual(new[]{"KO_ally","KO_01"},calls);
    }
}
