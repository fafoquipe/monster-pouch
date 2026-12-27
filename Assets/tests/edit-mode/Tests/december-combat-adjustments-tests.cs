using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class DecemberCombatAdjustmentsTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;MatchConfig config;
        readonly List<UnitDefinition> definitions=new List<UnitDefinition>();
        [SetUp]public void Setup(){root=new GameObject("december-combat");board=root.AddComponent<BoardManager>();board.BuildBoard();definitions.Clear();}
        [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);if(config!=null)Object.DestroyImmediate(config);}
        object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] supplied){var m=typeof(CombatSimulation).GetMethod(name,Hidden);var p=m.GetParameters();var args=p.Select(x=>x.DefaultValue).ToArray();Array.Copy(supplied,args,supplied.Length);return m.Invoke(sim,args);}
        BattleUnit Add(UnitDefinition d,string id,int x,int y,BoardSide side=BoardSide.Blue,bool summon=false,params int[] tricks)
        {
            definitions.Add(d);var own=new OwnedUnit(d);foreach(int t in tricks)own.Tricks[t]=true;
            var go=new GameObject(id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(id,side,UnitStats.FromDefinition(d,own),summon);
            u.IsPassiveTrainingTarget=true;Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;
        }
        BattleUnit Dummy(int x=5,int y=0)=>Add(new UnitDefinition{Id="december-target",MaxHealth=1000000,Damage=0,AttackInterval=100,MoveInterval=100},"target",x,y,BoardSide.Red);
        void Begin(){config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=definitions.GroupBy(d=>d.Id).Select(g=>g.First()).ToArray();sim=new CombatSimulation(board,713);sim.ConfigureRuleEffects(config);sim.Begin(root.GetComponentsInChildren<BattleUnit>());}
        [TestCase(false)][TestCase(true)]public void SummonsRejectDirectAreaRegenerationAndLifestealHealing(bool eronya)
        {
            var d=new UnitDefinition{Id="invoked",MaxHealth=100,Damage=0,UsesDocumentedRules=true};
            var summoned=Add(d,"invoked",2,5,summon:true);var ordinary=Add(d,"ordinary",3,5);
            if(eronya)Add(EronyaRoster.CreateAll().Single(a=>a.Id=="jabalinero"),"eronya-spectator",5,8);
            Dummy();Begin();summoned.ApplyDamage(40);ordinary.ApplyDamage(40);
            Assert.AreEqual(0,summoned.Heal(20));Assert.AreEqual(20,ordinary.Heal(20));
            Call("EronyaHeal",Actor(ordinary),Actor(summoned),20,"area-heal");
            Call("EronyaHealPersistent",Actor(ordinary),Actor(summoned),20,"regeneration");
            Call("EronyaHealPreciseCore",Actor(summoned),Actor(summoned),20m,"lifesteal",false,null);
            Call("EronyaFlushPackets");Assert.AreEqual(60m,summoned.PreciseHealth);
            typeof(BattleUnit).GetMethod("SetPreciseCombatHealth",Hidden).Invoke(summoned,new object[]{99m});Assert.AreEqual(60m,summoned.PreciseHealth);
            summoned.AddShield(9);Assert.AreEqual(9,summoned.Shield);summoned.ApplyDamage(1);Assert.AreEqual(59m,summoned.PreciseHealth);
            summoned.ResetForCombat();Assert.AreEqual(100,summoned.CurrentHealth,"Round reset initializes HP and is not healing.");
        }
        [Test]public void CategorySummonWithoutFlagAlsoCannotHeal()
        {
            var u=root.AddComponent<SummonUnit>();u.Initialize("category-only",BoardSide.Blue,new UnitStats(100,0));u.ApplyDamage(30);
            Assert.AreEqual(0,u.Heal(20));Assert.AreEqual(70,u.CurrentHealth);
        }
        [Test]public void NormalTreeLimitIsPerOwnerExcludesGroveAndReleasesOnDeathAndReset()
        {
            var d=EronyaRoster.CreateAll().Single(x=>x.Id=="arboreo");
            var a=Add(d,"brol-a",0,8,BoardSide.Blue,false,2);var b=Add(d,"brol-b",5,8);Dummy();Begin();
            Assert.NotNull(Call("SpawnBrolTree",Actor(a),board.GetCell(0,5),40,false));
            Assert.NotNull(Call("SpawnBrolTree",Actor(a),board.GetCell(1,5),40,false));
            Assert.IsNull(Call("SpawnBrolTree",Actor(a),board.GetCell(2,5),40,false));
            Assert.NotNull(Call("SpawnBrolTree",Actor(b),board.GetCell(3,5),40,false));
            Assert.NotNull(Call("SpawnBrolTree",Actor(a),board.GetCell(4,5),40,false,true),"Third-star tree has its own existing grove limit.");
            var normal=sim.CombatOnlyUnits.First(u=>u.UnitId.StartsWith("brol-a/")&&u.CurrentCell==board.GetCell(0,5));normal.ApplyDamage(1000);sim.Step(.1f);
            Assert.NotNull(Call("SpawnBrolTree",Actor(a),board.GetCell(2,5),40,false));
            sim.Begin(new[]{a,b,root.GetComponentsInChildren<BattleUnit>().Single(u=>u.UnitId=="target")});
            Assert.AreEqual(0,sim.CombatOnlyUnits.Count);
            Assert.NotNull(Call("SpawnBrolTree",Actor(a),board.GetCell(2,4),40,false));
        }
        [Test]public void BarrelLimitCountsFlyingLivingBarrelsPerOwnerAndFreesDeadSlots()
        {
            var d=DocumentedRoster.CreateJazar();
            var a=Add(d,"jazzy-a",0,8,BoardSide.Blue,false,2);var b=Add(d,"jazzy-b",5,8,BoardSide.Blue,false,2);Dummy(2,3);Begin();
            Assert.IsTrue((bool)Call("SpawnJazzyBarrels",Actor(a)));Assert.AreEqual(3,sim.CombatOnlyUnits.Count);
            Assert.IsFalse((bool)Call("SpawnJazzyBarrels",Actor(a)));Assert.IsTrue((bool)Call("SpawnJazzyBarrels",Actor(b)));
            Assert.AreEqual(6,sim.CombatOnlyUnits.Count);Assert.IsTrue(sim.CombatOnlyUnits.All(u=>u.CurrentHealth==3));
            var landed=sim.CombatOnlyUnits.First();
            Assert.IsTrue(landed.IsFlying,"Flying barrels count against the owner limit.");
            Assert.AreEqual(0,landed.ApplyDamage(3),"Flight protection must remain intact.");
            typeof(BattleUnit).GetMethod("EndFlight",Hidden).Invoke(landed,null);
            Assert.IsFalse(landed.IsFlying);
            Assert.AreEqual(3,landed.ApplyDamage(3));Assert.IsFalse(landed.IsAlive);
            Assert.AreEqual(1,((BoardCell[])Call("JazzyBarrelCells",Actor(a))).Length);
        }
        (int attacks,int health,string times) PrecisionRun(float[] steps)
        {
            var d=DocumentedRoster.CreateBugui();d.ProjectileSpeed=100;
            var p=Add(d,"pinny",2,5,BoardSide.Blue,false,1);var target=Dummy(3,5);Begin();p.IsPassiveTrainingTarget=false;
            for(int i=0;i<2000;i++)Call("RuleTrigger",Actor(p),EffectTrigger.BasicHits);
            Assert.Greater((float)Call("AttackSpeed",Actor(p),true),100,"No hidden 50-stack cap.");
            var emitted=new List<float>();sim.Attacked+=(s,t,projectile)=>{if(s==p)emitted.Add(sim.CurrentAttackPresentation.EmittedAtSeconds);};
            foreach(float dt in steps)sim.Step(dt);
            Assert.GreaterOrEqual(emitted.Count,70,"100 Hz attacks must not be lost behind one action per 100 ms tick.");
            for(int i=1;i<emitted.Count;i++)Assert.AreEqual(.01f,emitted[i]-emitted[i-1],.00002f);
            return (emitted.Count,target.CurrentHealth,string.Join(",",emitted.Select(t=>t.ToString("F2",System.Globalization.CultureInfo.InvariantCulture))));
        }
        [Test]public void PinnyOneLongFrameAndManyShortFramesHaveIdenticalAttacksDamageAndVisualSchedule()
        {
            var first=PrecisionRun(new[]{1f});Cleanup();Setup();var second=PrecisionRun(Enumerable.Repeat(.01f,100).ToArray());Assert.AreEqual(first,second);
        }
        [Test]public void RobtronCriticalBeforeSettledContactStillProducesExactlyOneVisualPulse()
        {
            var robot=Add(DocumentedRoster.CreateAtong(),"robot",2,5);var target=Dummy(3,5);Begin();
            var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,Vector2.one,Vector2.zero);
            var match=root.AddComponent<MatchController>();match.Configure(config,board,mapper);
            typeof(MatchController).GetField("<Phase>k__BackingField",Hidden).SetValue(match,MatchPhase.Combat);
            typeof(MatchController).GetField("<Simulation>k__BackingField",Hidden).SetValue(match,sim);
            var camera=root.AddComponent<Camera>();var feedback=root.AddComponent<CombatCharacterAnimationFeedback>();feedback.Configure(match,camera);
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/atong/Character");
            var profile=character.Animations.Resolve(character,"robtron-alternating-critical");
            bool oldOverride=profile.OverrideImpactDefaults,oldShake=profile.ShakeOnImpact;float oldAmplitude=profile.ShakeAmplitude;
            try
            {
                profile.OverrideImpactDefaults=false;profile.ShakeOnImpact=false;profile.ShakeAmplitude=.015f;
                var type=typeof(CombatCharacterAnimationFeedback);
                type.GetMethod("Critical",Hidden).Invoke(feedback,new object[]{robot,target});Assert.AreEqual(0,feedback.ActivePulseCount);
                var ctor=typeof(CombatImpactPresentationSnapshot).GetConstructors(Hidden).Single();
                var snapshot=ctor.Invoke(new object[]{1L,robot,target,"atong",false,false,true,true});
                typeof(CombatSimulation).GetField("<CurrentImpactPresentation>k__BackingField",Hidden).SetValue(sim,snapshot);
                type.GetMethod("Impact",Hidden).Invoke(feedback,new object[]{robot,target,35});
                Assert.AreEqual(1,feedback.ActivePulseCount);
                type.GetMethod("Impact",Hidden).Invoke(feedback,new object[]{robot,target,35});
                type.GetMethod("Critical",Hidden).Invoke(feedback,new object[]{robot,target});Assert.AreEqual(1,feedback.ActivePulseCount);
            }
            finally{profile.OverrideImpactDefaults=oldOverride;profile.ShakeOnImpact=oldShake;profile.ShakeAmplitude=oldAmplitude;}
        }
    }
}
