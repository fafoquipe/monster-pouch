using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;
public sealed class CombatSfxPlaybackTests
{
    GameObject root;MatchController match;CombatSfxPlayer player;BattleUnit actor;float volume;
    [SetUp] public void Setup()
    {
        root=new GameObject("Combat SFX playback fixture");match=root.AddComponent<MatchController>();match.enabled=false;
        typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.Combat);
        var go=new GameObject("zephalontropo");go.transform.SetParent(root.transform);actor=go.AddComponent<WhelpUnit>();
        var definition=Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/zephalontropo/Character").CreateRuntimeDefinition();actor.Initialize("zeph",BoardSide.Blue,UnitStats.FromDefinition(definition));
        volume=.8f;player=root.AddComponent<CombatSfxPlayer>();player.Configure(match,()=>volume);
    }
    [TearDown] public void Cleanup(){Object.DestroyImmediate(root);Time.timeScale=1;}
    AudioSource[] Voices=>root.GetComponentsInChildren<AudioSource>();
    [Test] public void InterfaceKnockoutAndRoundResourcesLoadWithTheirOriginalRates()
    {
        var reborn=Resources.LoadAll<AudioClip>("MonsterPouch/Sfx/Reborn");
        Assert.AreEqual(48,reborn.Length); // 47 OGG plus the existing 44.1 kHz paper rustle WAV.
        foreach(var clip in reborn)
        {
            Assert.AreEqual(clip.name=="UI_roce_papel"?44100:48000,clip.frequency,clip.name);
            Assert.AreEqual(AudioClipLoadType.DecompressOnLoad,clip.loadType,clip.name);
            Assert.AreEqual(AudioDataLoadState.Loaded,clip.loadState,clip.name);
        }
        CollectionAssert.AreEquivalent(new[]{"flag-local","flag-rival","revive","result","KO_ally",
            "desempate_redoble_loop","desempate_platillo","desempate_derrota_trompetas"},
            Resources.LoadAll<AudioClip>("MonsterPouch/Sfx/Round").Select(clip=>clip.name));
        foreach(var id in new[]{"KO_ally","desempate_redoble_loop","desempate_platillo","desempate_derrota_trompetas"})
        {
            var clip=Resources.Load<AudioClip>("MonsterPouch/Sfx/Round/"+id);
            Assert.AreEqual(48000,clip.frequency,id);
            Assert.AreEqual(AudioClipLoadType.DecompressOnLoad,clip.loadType,id);
            Assert.AreEqual(AudioDataLoadState.Loaded,clip.loadState,id);
        }
    }
    [UnityTest] public IEnumerator OptionsMuteAndPausePreserveRoleGainAndNeverLeakOutsideCombat()
    {
        Assert.GreaterOrEqual(player.LoadedClipCount,170);Assert.AreEqual(CombatSfxPlayer.VoiceLimit,Voices.Length);
        match.PresentCombatSound(actor,"basicLaunch");Assert.AreEqual("zephalontropo_release",player.LastClip);
        var active=Voices.Single(v=>v.isPlaying);Assert.AreEqual(.8f*.30f,active.volume,.001f);int played=player.PlayedCount;
        match.PresentCombatSound(actor,"basicLaunch");Assert.AreEqual(played,player.PlayedCount,"Immediate duplicate must coalesce");
        volume=.4f;yield return null;Assert.AreEqual(.4f*.30f,active.volume,.001f);
        volume=0;yield return null;Assert.AreEqual(0,active.volume,.001f);match.PresentCombatSound(actor,"basicImpact");Assert.AreEqual(played,player.PlayedCount);
        volume=.8f;match.Pause(true);yield return null;Assert.IsFalse(Voices.Any(v=>v.isPlaying));
        match.PresentCombatSound(actor,"superCast");Assert.AreEqual(played,player.PlayedCount);match.Pause(false);yield return null;
        typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.RoundResult);yield return null;Assert.IsFalse(Voices.Any(v=>v.isPlaying));
        match.PresentCombatSound(actor,"superCast");Assert.AreEqual(played,player.PlayedCount);
    }
    [UnityTest] public IEnumerator ImportantCuesHaveReservedVoicesAndKoChannelRemainsIndependent()
    {
        // Fill every normal slot with different short accents in the same frame.
        var catalog=JsonUtility.FromJson<CombatSfxCatalog>(Resources.Load<TextAsset>("MonsterPouch/Sfx/Combat/catalog").text);
        foreach(var status in catalog.statusEntries.Take(12))match.PresentCombatStatusSound(actor,status.status);
        Assert.AreEqual(6,Voices.Count(v=>v.isPlaying));int before=player.PlayedCount;
        var states=Voices.Where(v=>v.isPlaying).ToArray();
        match.PresentCombatSound(actor,"basicImpact");
        Assert.AreEqual(before+1,player.PlayedCount);
        Assert.IsTrue(states.All(v=>v.isPlaying && v.clip.name.StartsWith("status_")));
        Assert.IsTrue(Voices.Any(v=>v.isPlaying && v.clip.name=="zephalontropo_hit" && Mathf.Abs(v.volume-.8f*.44f)<.001f));
        before=player.PlayedCount;
        var ko=root.AddComponent<AudioSource>();ko.priority=64;ko.clip=Resources.LoadAll<AudioClip>("MonsterPouch/Sfx/Reborn").First(c=>c.name.StartsWith("KO_"));ko.Play();
        match.PresentCombatSound(actor,"superCast");Assert.AreEqual(before+1,player.PlayedCount);Assert.IsTrue(ko.isPlaying);
        Assert.IsTrue(Voices.Any(v=>v!=ko&&v.isPlaying&&Mathf.Abs(v.volume-.8f*.50f)<.001f));
        match.PresentCombatStatusSound(actor,"heal");Assert.LessOrEqual(Voices.Count(v=>v!=ko&&v.isPlaying),CombatSfxPlayer.VoiceLimit);
        yield return null;Assert.IsTrue(ko.isPlaying);
    }
    [UnityTest] public IEnumerator StereoFollowsTheVisibleBoardAndUnplacedCuesStayCentered()
    {
        yield return null;
        match.PresentCombatSound(actor,"basicLaunch");
        Assert.AreEqual("zephalontropo_release",player.LastClip,"A launch must play before positioning its voice.");
        Assert.AreEqual(0f,Voices.Single(v=>v.isPlaying).panStereo,.001f);
        var board=root.AddComponent<BoardManager>();board.BuildBoard();
        var mapper=root.AddComponent<BoardWorldMapper>();
        mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
        typeof(MatchController).GetProperty("Board").SetValue(match,board);
        typeof(MatchController).GetProperty("Mapper").SetValue(match,mapper);
        Assert.IsTrue(board.TryOccupyCell(actor,0,6));
        match.PresentCombatSound(actor,"basicImpact");
        Assert.AreEqual("zephalontropo_hit",player.LastClip);
        Assert.AreEqual(-.30f,Voices.Single(v=>v.clip!=null && v.clip.name=="zephalontropo_hit").panStereo,.001f);
        mapper.Flipped=true;
        match.PresentCombatSound(actor,"superCast");
        Assert.AreEqual("zephalontropo_cast",player.LastClip);
        Assert.AreEqual(.30f,Voices.Single(v=>v.clip!=null && v.clip.name=="zephalontropo_cast").panStereo,.001f);
    }
    [UnityTest] public IEnumerator PeriodicVisualNoticesRemainSilentWhileAnInstantHealStillPlays()
    {
        var board=root.AddComponent<BoardManager>();board.BuildBoard();var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
        typeof(MatchController).GetProperty("Board").SetValue(match,board);typeof(MatchController).GetProperty("Mapper").SetValue(match,mapper);
        var canvas=new GameObject("Status canvas",typeof(RectTransform)).GetComponent<RectTransform>();canvas.transform.SetParent(root.transform);
        var camera=root.AddComponent<Camera>();var fx=root.AddComponent<CombatStatusEffects>();fx.Configure(match,canvas,camera);
        var spawn=typeof(CombatStatusEffects).GetMethod("Spawn",BindingFlags.NonPublic|BindingFlags.Instance);int before=player.PlayedCount;
        foreach(string kind in new[]{"notice:dot","notice:regen"})spawn.Invoke(fx,new object[]{kind,actor,actor.transform.position,.4f,1f,false});
        Assert.AreEqual(before,player.PlayedCount);spawn.Invoke(fx,new object[]{"notice:heal",actor,actor.transform.position,.4f,1f,false});
        Assert.AreEqual(before+1,player.PlayedCount);Assert.AreEqual("status_heal",player.LastClip);yield return null;
    }
    [UnityTest] public IEnumerator SustainedRegenerationDoesNotReplayItsStatusCueForEachPulse(){yield return VerifyPeriodicStatus("Regeneration","regeneration");}
    [UnityTest] public IEnumerator SustainedBurnDoesNotReplayItsStatusCueForEachPulse(){yield return VerifyPeriodicStatus("Burn","burn");}
    [UnityTest] public IEnumerator SustainedPoisonDoesNotReplayItsStatusCueForEachPulse(){yield return VerifyPeriodicStatus("Poison","poison");}
    IEnumerator VerifyPeriodicStatus(string statusKind,string statusId)
    {
        // The same application receipt remains stable while NextPulseTick advances.
        var simRoot=new GameObject("Sustained status simulation");simRoot.transform.SetParent(root.transform);
        var board=simRoot.AddComponent<BoardManager>();board.BuildBoard();
        var d=EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero");var ally=new GameObject("recipient").AddComponent<WhelpUnit>();ally.transform.SetParent(simRoot.transform);ally.Initialize("recipient",statusKind=="Regeneration"?BoardSide.Blue:BoardSide.Red,UnitStats.FromDefinition(d));
        var enemy=new GameObject("passive-target").AddComponent<WhelpUnit>();enemy.transform.SetParent(simRoot.transform);enemy.Initialize("passive-target",BoardSide.Red,new UnitStats(10000,0));foreach(var passive in new BattleUnit[]{enemy,actor,ally})typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(passive,true);
        Assert.IsTrue(board.TryOccupyCell(actor,2,6));Assert.IsTrue(board.TryOccupyCell(ally,3,6));Assert.IsTrue(board.TryOccupyCell(enemy,2,2));
        var sim=new CombatSimulation(board,25,0);typeof(MatchController).GetProperty("Simulation").SetValue(match,sim);
        var dictionary=(System.Collections.IDictionary)typeof(MatchController).GetField("actors",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(match);
        dictionary.Add(new OwnedUnit(d),ally);sim.Begin(new BattleUnit[]{actor,ally,enemy});
        var clocks=((System.Collections.IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.NonPublic|BindingFlags.Instance).GetValue(sim)).Cast<object>().ToArray();
        object Clock(BattleUnit u)=>clocks.Single(c=>(BattleUnit)c.GetType().GetField("Unit").GetValue(c)==u);
        var periodic=typeof(CombatSimulation).GetMethod("EronyaPeriodic",BindingFlags.NonPublic|BindingFlags.Instance);
        var parameters=periodic.GetParameters();var args=new object[parameters.Length];
        for(int i=0;i<args.Length;i++)args[i]=parameters[i].HasDefaultValue?parameters[i].DefaultValue:null;
        var kind=System.Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),statusKind);
        args[0]=Clock(actor);args[1]=Clock(ally);args[2]=kind;args[3]="test-regeneration";args[4]=1;args[5]=60;args[6]=5;
        ally.ApplyDamage(20);int health=ally.CurrentHealth;periodic.Invoke(sim,args);yield return null;
        Assert.AreEqual("status_"+statusId,player.LastClip);int played=player.PlayedCount;
        for(int i=0;i<4;i++){sim.Step(.5f);yield return null;Assert.AreEqual(played,player.PlayedCount,"A periodic pulse must not replay its application timbre");}
        if(statusKind=="Regeneration")Assert.Greater(ally.CurrentHealth,health);else Assert.Less(ally.CurrentHealth,health);
        sim.Stop();yield return null;
    }
}
