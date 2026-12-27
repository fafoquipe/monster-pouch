using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class CombatSoundEventTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;
        readonly List<string> cues=new List<string>();readonly List<BattleUnit> barrels=new List<BattleUnit>();
        [SetUp] public void Setup(){root=new GameObject("combat-sound-contract");board=root.AddComponent<BoardManager>();board.BuildBoard();cues.Clear();barrels.Clear();}
        [TearDown] public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        BattleUnit Unit(string id,BoardSide side,int x,int y,UnitStats stats,bool passive=false)
        {var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,stats);u.IsPassiveTrainingTarget=passive;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        void Begin(params BattleUnit[] units)
        {sim=new CombatSimulation(board,15,0);sim.CombatSound+=(u,c)=>cues.Add(c);sim.Summoned+=(u,d)=>{if(d.Id=="toxic-barrel")barrels.Add(u);};sim.Begin(units);}
        object Clock(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] values)
        {var method=typeof(CombatSimulation).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic);var p=method.GetParameters();var args=new object[p.Length];for(int i=0;i<args.Length;i++)args[i]=i<values.Length?values[i]:p[i].DefaultValue;return method.Invoke(sim,args);}
        [Test] public void RangedReleasePrecedesItsRealImpactAndDoesNotRepeatDuringFlight()
        {
            var a=Unit("ranged",BoardSide.Blue,2,6,new UnitStats(100,4,6,5,100,attackWindup:.3f));
            var b=Unit("target",BoardSide.Red,2,2,new UnitStats(100,0),true);Begin(a,b);sim.Step(.1f);Assert.IsEmpty(cues);
            for(int i=0;i<10&&!cues.Contains("basicLaunch");i++)sim.Step(.1f);
            Assert.AreEqual(1,cues.Count(c=>c=="basicLaunch"));Assert.IsFalse(cues.Contains("basicImpact"));Assert.AreEqual(100,b.CurrentHealth);
            sim.Step(1);Assert.AreEqual(1,cues.Count(c=>c=="basicLaunch"));Assert.AreEqual(1,cues.Count(c=>c=="basicImpact"));Assert.AreEqual(96,b.CurrentHealth);
        }
        [Test] public void TargetLeavingDuringWindupDoesNotProduceLaunchOrImpact()
        {
            var a=Unit("melee",BoardSide.Blue,2,6,new UnitStats(100,4,1,5,100,attackWindup:.5f));var b=Unit("target",BoardSide.Red,2,5,new UnitStats(100,0),true);Begin(a,b);
            sim.Step(.1f);Assert.IsTrue(board.TryRepositionUnit(b,board.GetCell(5,0)));sim.Step(.7f);Assert.IsEmpty(cues);Assert.AreEqual(100,b.CurrentHealth);
        }
        [Test] public void ProjectileWithDeadRecipientDoesNotInventAnArrival()
        {
            var a=Unit("ranged",BoardSide.Blue,2,6,new UnitStats(100,4,6,5,100,attackWindup:.2f));var b=Unit("target",BoardSide.Red,2,1,new UnitStats(100,0),true);Begin(a,b);
            for(int i=0;i<10&&!cues.Contains("basicLaunch");i++)sim.Step(.1f);Assert.Contains("basicLaunch",cues);b.ApplyDamage(1000);sim.Step(1);Assert.IsFalse(cues.Contains("basicImpact"));
        }
        [TestCase(-1,1)] [TestCase(2,3)] public void JazzyHasOneCastAndEachRealBarrelLandsAndBurstsOnlyOnce(int trick,int count)
        {
            var d=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/jazar/Character").CreateRuntimeDefinition();var own=new OwnedUnit(d);if(trick>=0)own.Tricks[trick]=true;
            var a=Unit("jazzy",BoardSide.Blue,2,6,UnitStats.FromDefinition(d,own),true);var b=Unit("target",BoardSide.Red,2,3,new UnitStats(200,0),true);Begin(a,b);
            a.AddEnergy(20);Assert.IsTrue((bool)Call("TryEnergyAbility",Clock(a),b));sim.Step(.8f);
            Assert.AreEqual(count,barrels.Count);Assert.AreEqual(1,cues.Count(c=>c=="superCast"));Assert.AreEqual(count,cues.Count(c=>c=="barrelLand"));
            // A burst is physical even when its area contains no opponent.
            Assert.IsTrue(board.TryRepositionUnit(b,board.GetCell(5,0)));
            foreach(var barrel in barrels)barrel.ApplyDamage(1);sim.Step(.2f);
            Assert.AreEqual(count,cues.Count(c=>c=="barrelBurst"));Assert.IsFalse(cues.Contains("basicImpact"));Assert.IsFalse(cues.Contains("superImpact"));
            sim.Step(.5f);Assert.AreEqual(count,cues.Count(c=>c=="barrelLand"));Assert.AreEqual(count,cues.Count(c=>c=="barrelBurst"));
        }
        [Test] public void PeriodicDamageDoesNotGenerateContactSounds()
        {
            var d=EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero");var a=Unit("source",BoardSide.Blue,2,6,UnitStats.FromDefinition(d),true);var b=Unit("target",BoardSide.Red,2,3,UnitStats.FromDefinition(d),true);Begin(a,b);
            var origin=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Periodic");
            Call("EronyaDealDamage",Clock(a),Clock(b),2f,"test-periodic",origin);Call("EronyaFlushPackets");Assert.IsEmpty(cues);
        }
        [Test] public void LiveRosterProducesBasicReleasesAndEnergyCastsForEveryConfiguredCharacter()
        {
            var catalog=JsonUtility.FromJson<CombatSfxCatalog>(Resources.Load<TextAsset>("MonsterPouch/Sfx/Combat/catalog").text);
            var failures=new List<string>();int basics=0,casts=0;
            foreach(var entry in catalog.entries)
            {
                sim?.Stop();Object.DestroyImmediate(root);Setup();
                var definition=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+entry.characterId+"/Character").CreateRuntimeDefinition();
                var a=Unit(entry.characterId,BoardSide.Blue,2,6,UnitStats.FromDefinition(definition));
                var b=Unit("target",BoardSide.Red,2,5,new UnitStats(10000,0),true);
                var ally=Unit("injured-ally",BoardSide.Blue,3,6,new UnitStats(10000,0),true);Begin(a,b,ally);ally.ApplyDamage(5000);
                for(int i=0;i<120&&!cues.Contains("basicImpact")&&!sim.Finished;i++)sim.Step(.1f);
                bool basic=cues.Contains("basicLaunch")&&cues.Contains("basicImpact");
                if(basic)basics++;else failures.Add(entry.characterId+" basic:"+string.Join(",",cues));
                if(!string.IsNullOrEmpty(entry.superCast))
                {
                    cues.Clear();a.AddEnergy(definition.EnergyMax);
                    for(int i=0;i<120&&!cues.Contains("superCast")&&!sim.Finished;i++)sim.Step(.1f);
                    if(cues.Contains("superCast"))casts++;else failures.Add(entry.characterId+" cast:"+string.Join(",",cues));
                    if(entry.characterId=="canonero-del-orvek"||entry.characterId=="zephalontropo")
                    {
                        if(cues.Contains("superImpact"))failures.Add(entry.characterId+" impact occurred at release before flight");
                        for(int i=0;i<80&&!cues.Contains("superImpact")&&!sim.Finished;i++)sim.Step(.1f);
                        if(!cues.Contains("superImpact"))failures.Add(entry.characterId+" missing settled super impact");
                    }
                }
                TestContext.WriteLine(entry.characterId+": basic="+basic+", hasEnergySuper="+!string.IsNullOrEmpty(entry.superCast));
            }
            TestContext.WriteLine("Basic releases/impacts="+basics+"; energy casts="+casts);
            Assert.IsEmpty(failures,string.Join("; ",failures));Assert.AreEqual(45,basics);Assert.AreEqual(32,casts);
        }
        [Test] public void CombatCatalogCoversAllFortyFiveStableCharacterIdsAndLoadsEveryDeclaredClip()
        {
            var asset=Resources.Load<TextAsset>("MonsterPouch/Sfx/Combat/catalog");Assert.NotNull(asset);
            var catalog=JsonUtility.FromJson<CombatSfxCatalog>(asset.text);Assert.AreEqual(45,catalog.entries.Length);
            Assert.AreEqual(45,catalog.entries.Select(e=>e.characterId).Distinct().Count());
            foreach(var entry in catalog.entries)
            {
                Assert.IsNotEmpty(entry.basicLaunch,entry.characterId);Assert.IsNotEmpty(entry.basicImpact,entry.characterId);
                foreach(var cue in new[]{"basicLaunch","basicImpact","superCast","superImpact","barrelLand","barrelBurst","moonkenFlash"})
                {var clip=entry.ClipFor(cue);if(!string.IsNullOrEmpty(clip))Assert.NotNull(Resources.Load<AudioClip>("MonsterPouch/Sfx/Combat/"+clip),entry.characterId+"/"+cue+"/"+clip);}
            }
            foreach(var status in catalog.statusEntries)Assert.NotNull(Resources.Load<AudioClip>("MonsterPouch/Sfx/Combat/"+status.clip),status.status);
        }
    }
}
