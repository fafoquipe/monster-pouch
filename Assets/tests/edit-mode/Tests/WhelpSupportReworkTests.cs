using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class WhelpSupportReworkTests
    {
        GameObject root;BoardManager board;CombatSimulation sim;
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        [SetUp]public void Setup(){root=new GameObject("support-whelps");board=root.AddComponent<BoardManager>();board.BuildBoard();}
        [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
        object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] supplied){var m=typeof(CombatSimulation).GetMethod(name,Hidden);var args=m.GetParameters().Select(p=>p.DefaultValue).ToArray();Array.Copy(supplied,args,supplied.Length);return m.Invoke(sim,args);}
        BattleUnit Unit(UnitDefinition d,int x,int y,BoardSide side=BoardSide.Blue,params int[] tricks)
        {var go=new GameObject(d.Id+x+y);go.transform.SetParent(root.transform);var owned=new OwnedUnit(d);foreach(var t in tricks)owned.Tricks[t]=true;var u=go.AddComponent<WhelpUnit>();u.Initialize(go.name,side,UnitStats.FromDefinition(d,owned));Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
        BattleUnit Dummy(int x,int y,BoardSide side=BoardSide.Blue,int hp=200)=>Unit(new UnitDefinition{Id="fixture",MaxHealth=hp,Damage=0,AttackInterval=100,MoveInterval=100,EnergyMax=100},x,y,side);
        void Begin(params BattleUnit[] units){sim=new CombatSimulation(board);sim.Begin(units);foreach(var u in units){var a=Actor(u);a.GetType().GetField("NextMove").SetValue(a,99999);a.GetType().GetField("NextAttack").SetValue(a,99999);}}
        static void Set(TrickDefinition d,string key,float value)=>d.Parameters=AbilityBalance.Resolve(d).Where(p=>p.Key!=key).Concat(new[]{new AbilityParameter{Key=key,Value=value}}).ToArray();
        void Damage(BattleUnit source,BattleUnit target,int amount){Call("DirectDamage",Actor(source),Actor(target),amount);Call("EronyaFlushPackets");}
        BattleUnit Enemy(int x,int y,bool coexistence){if(!coexistence)return Dummy(x,y,BoardSide.Red);var d=EronyaRoster.CreateAll().Single(u=>u.Id=="jabalinero");d.MaxHealth=200;return Unit(d,x,y,BoardSide.Red);}
        [Test]public void AllThreeHaveCurrentCanonicalKitsAndKeepTheirSavedPurchaseIds()
        {
            var r=DocumentedRoster.CreateRosie();Assert.AreEqual(25,AbilityBalance.Value(r.BaseAbility,"heal"));Assert.AreEqual(2,AbilityBalance.Value(r.BaseAbility,"width"));Assert.AreEqual("rosie-shield",r.Tricks[1].Id);Assert.AreEqual("rosie-steadfast-bloom",r.Tricks[1].EffectId);
            var t=DocumentedRoster.CreateStein();Assert.AreEqual("Stenko",t.DisplayName);Assert.AreEqual(5,AbilityBalance.Value(t.BaseAbility,"damage"));Assert.AreEqual(2.5f,AbilityBalance.Value(t.BaseAbility,"stunDuration"));Assert.AreEqual("stenko-more-targets",t.Tricks[0].EffectId);
            var s=DocumentedRoster.CreateSuki();Assert.AreEqual("Suka",s.DisplayName);Assert.AreEqual(10,AbilityBalance.Value(s.BaseAbility,"shield"));Assert.AreEqual(3,AbilityBalance.Value(s.BaseAbility,"duration"));Assert.AreEqual("suki-opening-shield",s.Tricks[1].Id);Assert.AreEqual("suka-shield-burst",s.Tricks[1].EffectId);
            foreach(var d in new[]{r,t,s})Assert.IsNull(d.PassiveAbility,"A missing passive rubric must not create one.");
        }
        [TestCase(false)][TestCase(true)]public void RosieAimsNearestFromEveryRowHealsFlatTwentyFiveAndRefundsOnlyActualHealing(bool coexistence)
        {
            var d=DocumentedRoster.CreateRosie();Set(d.BaseAbility,"projectileSpeed",100);var r=Unit(d,2,5);var near=Dummy(2,3);var far=Dummy(5,5);var enemy=coexistence?Unit(EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero"),5,0,BoardSide.Red):Dummy(5,0,BoardSide.Red);Begin(r,near,far,enemy);near.ApplyDamage(100);far.ApplyDamage(100);
            CombatSimulation.HealingRoseFlight flight=null;sim.HealingRoseLaunched+=f=>flight=f;Call("LaunchHealingRose",Actor(r));Assert.AreSame(near.CurrentCell,flight.Destination);Assert.AreEqual(0,r.Energy);
            sim.Step(.1f);Assert.AreEqual(125,near.CurrentHealth);Assert.AreEqual(100,far.CurrentHealth);Assert.AreEqual(1,r.Energy);Assert.AreEqual(0,r.Shield);
        }
        [Test]public void RosieReceivesCreditForActualHealingEvenWhenTheSameTickHasNetHealthLoss()
        {
            var r=Unit(DocumentedRoster.CreateRosie(),2,5);var d=EronyaRoster.CreateAll().Single(x=>x.Id=="jabalinero");d.MaxHealth=200;var ally=Unit(d,2,4);var enemy=Dummy(3,4,BoardSide.Red);Begin(r,ally,enemy);ally.ApplyDamage(100);
            Call("EronyaDealDamage",Actor(enemy),Actor(ally),30f,"fixture");Call("ApplyHealingRose",Actor(r),Actor(ally));Call("EronyaFlushPackets");
            Assert.AreEqual(95,ally.PreciseHealth);Assert.AreEqual(1,r.Energy);
        }
        [Test]public void RosieTricksAffectBothSpeedsAndWidenTheSameFlightWithoutAddingAnAbsorptionShield()
        {
            var d=DocumentedRoster.CreateRosie();var r=Unit(d,2,5,BoardSide.Blue,0,1,2);var enemy=Dummy(5,0,BoardSide.Red);Begin(r,enemy);
            CombatSimulation.HealingRoseFlight flight=null;sim.HealingRoseLaunched+=f=>flight=f;Call("LaunchHealingRose",Actor(r));Assert.AreEqual(3,flight.Width);Assert.AreEqual(0,r.Shield);Assert.AreEqual(1.5f,(float)Call("AttackSpeed",Actor(r),true),.001);
            Assert.AreEqual(.5f,(float)Call("RuleMoveBonus",Actor(r)),.001);Assert.IsTrue((bool)Call("RuleBlocks",Actor(r),RuleEffectId.Stun));
        }
        [TestCase(false,3,2.5f)][TestCase(true,5,4f)]public void StenkoUsesSeparateSuperRangeDistinctTargetsAndTrickSlots(bool tricks,int count,float stunSeconds)
        {
            var d=DocumentedRoster.CreateStein();var t=Unit(d,2,8,BoardSide.Blue,tricks?new[]{0,1}:Array.Empty<int>());var enemies=new[]{Dummy(0,0,BoardSide.Red),Dummy(1,0,BoardSide.Red),Dummy(2,0,BoardSide.Red),Dummy(3,0,BoardSide.Red),Dummy(4,0,BoardSide.Red),Dummy(5,0,BoardSide.Red)};Begin(new[]{t}.Concat(enemies).ToArray());
            Assert.IsTrue((bool)Call("CastStenkoLightning",Actor(t)));sim.Step(.1f);Assert.AreEqual(count,enemies.Count(e=>e.CurrentHealth==195));Assert.AreEqual(count,enemies.Count(e=>e.IsStunned));Assert.AreEqual(count,t.Energy);
            foreach(var e in enemies.Where(e=>e.IsStunned)) {
                Assert.IsTrue(e.IsElectrocuted);var states=new List<ActiveStatus>();sim.CollectStatuses(e,states);
                Assert.That(states.Single(s=>s.Id=="electric-stun").Remaining,Is.EqualTo(stunSeconds).Within(.001));
            }
        }
        [Test]public void SukaGivesTenAbsorptionToSelfAndThreeOthersAndRefreshesWithoutStacking()
        {
            var d=DocumentedRoster.CreateSuki();Set(d.BaseAbility,"travelDuration",.1f);var s=Unit(d,2,5);var a=Dummy(2,4);var b=Dummy(1,5);var c=Dummy(3,5);var fourth=Dummy(5,8);var enemy=Dummy(5,0,BoardSide.Red);Begin(s,a,b,c,fourth,enemy);
            Call("LaunchFishShields",Actor(s));sim.Step(.1f);foreach(var u in new[]{s,a,b,c})Assert.AreEqual(10,u.Shield);Assert.AreEqual(0,fourth.Shield);
            Call("LaunchFishShields",Actor(s));sim.Step(.1f);foreach(var u in new[]{s,a,b,c})Assert.AreEqual(10,u.Shield,"Shield refresh must never add another absorption layer.");
            Call("DirectDamage",Actor(enemy),Actor(a),7);Assert.AreEqual(200,a.CurrentHealth);Assert.AreEqual(3,a.Shield);
        }
        [TestCase(false)][TestCase(true)]public void SukaRechargeGoesToTheCastingSukaOncePerFullyConsumedAlliedShield(bool coexistence)
        {
            var d=DocumentedRoster.CreateSuki();Set(d.BaseAbility,"travelDuration",.1f);var s=Unit(d,2,5,BoardSide.Blue,0);var a=Dummy(2,4);var b=Dummy(3,5);var enemy=Enemy(3,4,coexistence);Begin(s,a,b,enemy);Call("LaunchFishShields",Actor(s));sim.Step(.1f);
            Damage(enemy,a,5);Call("ResolveSukaConsumptionEvents");Assert.AreEqual(0,s.Energy);
            Damage(enemy,a,5);Call("ResolveSukaConsumptionEvents");Assert.AreEqual(2,s.Energy);Assert.AreEqual(0,a.Energy);Assert.AreEqual(0,b.Energy);
            Damage(enemy,b,10);Call("ResolveSukaConsumptionEvents");Assert.AreEqual(4,s.Energy);Assert.AreEqual(0,a.Energy);Assert.AreEqual(0,b.Energy);Assert.AreEqual(10,s.Shield);
        }
        [TestCase(1,10,10)][TestCase(2,8,6)]public void StenkoRechargeIsFlashAndKeepsTheIntegerRemainder(int allies,int own,int each)
        {
            var t=Unit(DocumentedRoster.CreateStein(),2,5,BoardSide.Blue,2);var a=Dummy(2,4);var b=allies==2?Dummy(2,6):Dummy(5,8);var enemy=Dummy(5,0,BoardSide.Red);Begin(t,a,b,enemy);
            Assert.AreEqual(own,t.Energy);Assert.AreEqual(each,a.Energy);Assert.AreEqual(allies==2?each:0,b.Energy);
        }
        [TestCase(false,0,20,0)][TestCase(true,0,20,0)]
        [TestCase(false,1,10,10)][TestCase(true,1,10,10)]
        [TestCase(false,2,8,6)][TestCase(true,2,8,6)]
        [TestCase(false,3,5,5)][TestCase(true,3,5,5)]
        [TestCase(false,4,4,4)][TestCase(true,4,4,4)]
        public void StenkoFlashSharesTwentyAcrossTheWholeCrossIncludingSelf(bool authored,int count,int own,int each)
        {
            var d=authored?Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/stein/Character").CreateRuntimeDefinition():DocumentedRoster.CreateStein();
            Assert.AreEqual(20,d.EnergyMax);Assert.AreEqual(20,AbilityBalance.Value(d.Tricks[2],"energy"));
            var t=Unit(d,2,5,BoardSide.Blue,2);
            // Horizontal neighbors first: the previous vertical-only area missed them.
            var positions=new[]{new Vector2Int(1,5),new Vector2Int(3,5),new Vector2Int(2,4),new Vector2Int(2,6)};
            var allies=positions.Take(count).Select(p=>Dummy(p.x,p.y)).ToArray();
            var diagonal=Dummy(1,4);var distant=Dummy(5,8);var enemy=Dummy(5,0,BoardSide.Red);
            Begin(new[]{t,diagonal,distant,enemy}.Concat(allies).ToArray());
            Assert.AreEqual(own,t.Energy);foreach(var ally in allies)Assert.AreEqual(each,ally.Energy);
            Assert.AreEqual(20,t.Energy+allies.Sum(a=>a.Energy));Assert.AreEqual(0,diagonal.Energy);Assert.AreEqual(0,distant.Energy);Assert.AreEqual(0,enemy.Energy);
        }
        [Test]public void StenkoCrossDoesNotShareWithAnAdjacentEnemy()
        {
            var t=Unit(DocumentedRoster.CreateStein(),2,5,BoardSide.Blue,2);var ally=Dummy(1,5);var enemy=Dummy(3,5,BoardSide.Red);
            Begin(t,ally,enemy);Assert.AreEqual(10,t.Energy);Assert.AreEqual(10,ally.Energy);Assert.AreEqual(0,enemy.Energy);
        }
        [TestCase(false)][TestCase(true)]public void StenkoAuthoredDamageHitsLegacyAndEronyaTargets(bool coexistence)
        {
            var d=Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/stein/Character").CreateRuntimeDefinition();
            var t=Unit(d,2,5);var enemy=Enemy(2,3,coexistence);Begin(t,enemy);enemy.IsPassiveTrainingTarget=true;
            Actor(t).GetType().GetField("NextAttack").SetValue(Actor(t),0);
            for(int i=0;i<20&&enemy.CurrentHealth==200;i++)sim.Step(.1f);
            Assert.AreEqual(196,enemy.CurrentHealth,"One scheduled basic must deal four damage.");
            Actor(t).GetType().GetField("NextAttack").SetValue(Actor(t),99999);
            Assert.IsTrue((bool)Call("CastStenkoLightning",Actor(t)));sim.Step(.1f);
            Assert.AreEqual(191,enemy.CurrentHealth,"The super must deal five damage as well as stun.");Assert.IsTrue(enemy.IsStunned);
        }
        [TestCase(false,false)][TestCase(true,false)][TestCase(false,true)][TestCase(true,true)]public void SukaExplosionOnlyOccursWhenDamageCompletelyConsumesTheShield(bool expire,bool coexistence)
        {
            var d=DocumentedRoster.CreateSuki();Set(d.BaseAbility,"travelDuration",.1f);var s=Unit(d,2,5,BoardSide.Blue,1);var ally=Dummy(2,4);var enemy=Enemy(3,4,coexistence);Begin(s,ally,enemy);Call("LaunchFishShields",Actor(s));sim.Step(.1f);
            if(expire)sim.Step(3);else{Damage(enemy,ally,5);Call("ResolveSukaConsumptionEvents");Assert.AreEqual(200,enemy.CurrentHealth);Damage(enemy,ally,5);Call("ResolveSukaConsumptionEvents");}
            Assert.AreEqual(expire?200:197,enemy.CurrentHealth);Assert.AreEqual(0,ally.Shield);
        }
        [Test]public void SukaRoundLongShieldUsesTheSameFinalDeadlineAfterProjectileTravel()
        {
            var d=DocumentedRoster.CreateSuki();Set(d.BaseAbility,"duration",40);var s=Unit(d,2,5);var ally=Dummy(2,4);var enemy=Dummy(5,0,BoardSide.Red);Begin(s,ally,enemy);
            typeof(CombatSimulation).GetField("tick",Hidden).SetValue(sim,350);typeof(CombatSimulation).GetProperty("TimeoutTickLimit",Hidden).SetValue(sim,600);
            Call("LaunchFishShields",Actor(s));sim.Step(.8f);
            Assert.AreEqual(601,typeof(BattleUnit).GetProperty("FishShieldExpiresAt",Hidden).GetValue(s));Assert.AreEqual(601,typeof(BattleUnit).GetProperty("FishShieldExpiresAt",Hidden).GetValue(ally));
        }
        [TestCase(20f,6f)][TestCase(5f,5f)]public void StenkoFlashCreditsAnEronyaLeaderLedgerAndSurvivesTheFollowingTick(float capacity,float expected)
        {
            var t=Unit(DocumentedRoster.CreateStein(),2,5,BoardSide.Blue,2);
            var d=EronyaRoster.CreateAll().Single(u=>u.Id=="alveyr");d.EnergyMax=capacity;d.EnergyPerSecond=0;
            var leader=Unit(d,2,4);var other=Dummy(2,6);var enemy=Dummy(5,0,BoardSide.Red);Begin(t,leader,other,enemy);leader.IsPassiveTrainingTarget=true;
            var state=Call("EronyaState",Actor(leader));var ledger=(EronyaManaLedger)state.GetType().GetField("Mana").GetValue(state);
            Assert.AreEqual(expected,leader.Energy);Assert.AreEqual((decimal)expected,ledger.Value,"FLASH must credit the authoritative ledger immediately.");
            Assert.AreEqual(8,t.Energy);Assert.AreEqual(6,other.Energy);
            sim.Step(.1f);Assert.AreEqual(expected,leader.Energy);Assert.AreEqual((decimal)expected,ledger.Value);
        }
    }
}
