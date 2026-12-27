using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class EronyPetalBurstTests
    {
        const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
        GameObject root;BoardManager board;CombatSimulation sim;MatchConfig config;readonly List<UnitDefinition> definitions=new List<UnitDefinition>();
        [SetUp]public void Setup(){root=new GameObject("eronys-petal-burst");board=root.AddComponent<BoardManager>();board.BuildBoard();definitions.Clear();}
        [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);if(config!=null)Object.DestroyImmediate(config);}
        object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
        object Call(string name,params object[] supplied){var m=typeof(CombatSimulation).GetMethod(name,Hidden);var args=m.GetParameters().Select(p=>p.DefaultValue).ToArray();Array.Copy(supplied,args,supplied.Length);return m.Invoke(sim,args);}
        static UnitDefinition Definition(string id)=>EronyaRoster.CreateAll().Single(d=>d.Id==id);
        static object Status(string id)=>Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),id);
        static void Set(TrickDefinition d,string key,float value)=>d.Parameters=AbilityBalance.Resolve(d).Where(p=>p.Key!=key).Concat(new[]{new AbilityParameter{Key=key,Value=value}}).ToArray();
        BattleUnit Unit(UnitDefinition d,int x,int y,BoardSide side=BoardSide.Blue,params int[] slots)
        {definitions.Add(d);var go=new GameObject(d.Id+x+y);go.transform.SetParent(root.transform);var owned=new OwnedUnit(d);foreach(var slot in slots)owned.Tricks[slot]=true;var unit=go.AddComponent<WhelpUnit>();unit.Initialize(go.name,side,UnitStats.FromDefinition(d,owned));Assert.IsTrue(board.TryOccupyCell(unit,x,y));return unit;}
        BattleUnit Dummy(int x,int y,BoardSide side=BoardSide.Blue,int hp=100)=>Unit(new UnitDefinition{Id="fixture"+x+y,MaxHealth=hp,Damage=0,AttackInterval=100,MoveInterval=100,EnergyMax=100},x,y,side);
        void Begin(params BattleUnit[] units){config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=definitions.ToArray();sim=new CombatSimulation(board);sim.ConfigureRuleEffects(config);sim.Begin(units);foreach(var u in units){Actor(u).GetType().GetField("NextMove").SetValue(Actor(u),99999);Actor(u).GetType().GetField("NextAttack").SetValue(Actor(u),99999);}}
        float Speed(BattleUnit u)=>(float)Call("AttackSpeed",Actor(u),true);
        [Test]public void CurrentCanonicalKitsHaveNoInventedSeparatePassivesAndPreserveProgressionIds()
        {
            var n=Definition("antidota");Assert.AreEqual("Nidra",n.DisplayName);Assert.IsNull(n.PassiveAbility);Assert.AreEqual(25,n.EnergyMax);Assert.AreEqual("antidota-brote-vital",n.BaseAbility.Id);Assert.AreEqual("nidra-healing-petal",n.BaseAbility.EffectId);Assert.AreEqual(30,AbilityBalance.Value(n.BaseAbility,"missingHealthPercent"));
            var p=Definition("palista");Assert.AreEqual("Palko",p.DisplayName);Assert.IsNull(p.PassiveAbility);Assert.AreEqual(20,p.EnergyMax);Assert.AreEqual("palista-golpe-de-vendaval",p.BaseAbility.Id);Assert.AreEqual("palko-whirling-burst",p.BaseAbility.EffectId);Assert.AreEqual(3,AbilityBalance.Value(p.BaseAbility,"strikes"));
        }
        [TestCase(false)][TestCase(true)]public void NidraAimsFarthestHealsThirtyPercentMissingAndIncludesHerself(bool recharge)
        {
            var d=Definition("antidota");Set(d.BaseAbility,"projectileSpeed",100);var n=Unit(d,2,8,BoardSide.Blue,recharge?new[]{2}:Array.Empty<int>());var near=Dummy(2,4);var far=Dummy(2,0);var enemy=Dummy(5,0,BoardSide.Red,1000);Begin(n,near,far,enemy);n.ApplyDamage(10);near.ApplyDamage(50);far.ApplyDamage(80);
            CombatSimulation.HealingRoseFlight flight=null;sim.HealingRoseLaunched+=f=>flight=f;Call("LaunchNidraPetal",Actor(n));Assert.AreSame(far.CurrentCell,flight.Destination);Assert.AreEqual(3,flight.Width);sim.Step(.2f);
            Assert.AreEqual(28,n.CurrentHealth);Assert.AreEqual(65,near.CurrentHealth);Assert.AreEqual(44,far.CurrentHealth);Assert.AreEqual(recharge?8:3,n.Energy);Assert.AreEqual(recharge?5:0,near.Energy);Assert.AreEqual(recharge?5:0,far.Energy);
        }
        [Test]public void NidraRechargeUsesTheOtherAllysLedgerAcrossTheNextTick()
        {
            var d=Definition("antidota");Set(d.BaseAbility,"projectileSpeed",100);var n=Unit(d,2,8,BoardSide.Blue,2);var a=Definition("serya");a.EnergyMax=100;var ally=Unit(a,2,4);var e=Dummy(5,0,BoardSide.Red,1000);Begin(n,ally,e);Call("LaunchNidraPetal",Actor(n));sim.Step(.2f);Assert.AreEqual(5,ally.Energy);sim.Step(.1f);Assert.AreEqual(5,ally.Energy);
        }
        [Test]public void NidraPetalPoisonDealsTwoEveryHalfSecondWithoutStackingOrOldRegeneration()
        {
            var d=Definition("antidota");Set(d.BaseAbility,"projectileSpeed",100);var n=Unit(d,2,8,BoardSide.Blue,1);var a=Dummy(2,0);var e=Dummy(3,4,BoardSide.Red,1000);Begin(n,a,e);a.ApplyDamage(50);Call("LaunchNidraPetal",Actor(n));Call("LaunchNidraPetal",Actor(n));sim.Step(2.2f);Assert.AreEqual(992,e.CurrentHealth);Assert.AreEqual(80,a.CurrentHealth,"Simultaneous petals snapshot the same missing health; no regeneration is added.");
        }
        [Test]public void NidraAntidoteCleansTheGloballyConfiguredStatusesOnContact()
        {
            var d=Definition("antidota");Set(d.BaseAbility,"projectileSpeed",100);var n=Unit(d,2,8,BoardSide.Blue,0);var a=Dummy(2,0);var e=Dummy(5,0,BoardSide.Red,1000);Begin(n,a,e);Call("EronyaApplyStatus",Actor(e),Actor(a),Status("Root"),"fixture-root",1f,100);Assert.IsTrue(a.IsRooted);Call("LaunchNidraPetal",Actor(n));sim.Step(.2f);Assert.IsFalse(a.IsRooted);
        }
        [TestCase(false,1f)][TestCase(true,1.21f)]public void PalkoBasicHitsAllAdjacentEnemiesButCreditsOneNormalBasic(bool escalator,float speed)
        {
            var d=Definition("palista");d.AttackWindup=.1f;d.AttackHold=d.AttackRecovery=0;var p=Unit(d,2,5,BoardSide.Blue,escalator?new[]{0}:Array.Empty<int>());var es=new[]{Dummy(1,4,BoardSide.Red,1000),Dummy(2,4,BoardSide.Red,1000),Dummy(3,4,BoardSide.Red,1000)};Begin(new[]{p}.Concat(es).ToArray());Call("QueueBasicAttack",Actor(p),es[1]);sim.Step(.2f);foreach(var e in es)Assert.AreEqual(997,e.CurrentHealth);Assert.AreEqual(1,p.Energy);Assert.AreEqual(speed,Speed(p),.001);
        }
        [TestCase(false,3)][TestCase(true,5)]public void PalkoSuperHitsThreeTimesOrFiveWithTrickTwo(bool more,int count)
        {
            var d=Definition("palista");Set(d.BaseAbility,"strikeInterval",.2f);var p=Unit(d,2,5,BoardSide.Blue,more?new[]{1}:Array.Empty<int>());var es=new[]{Dummy(1,4,BoardSide.Red,1000),Dummy(2,4,BoardSide.Red,1000),Dummy(3,4,BoardSide.Red,1000)};Begin(new[]{p}.Concat(es).ToArray());Call("ReleasePalkoBurst",Actor(p));Assert.AreEqual(6,p.Energy);for(int pulse=1;pulse<count;pulse++){sim.Step(.2f);Assert.AreEqual(6,p.Energy,"Later burst strikes never recharge an enemy already affected by this cast.");}foreach(var e in es)Assert.AreEqual(1000-3*count,e.CurrentHealth);Assert.AreEqual(6,p.Energy,"Super recharge counts each affected enemy once for the cast.");
        }
        [Test]public void PalkoNewCastCanRechargeTheSameEnemyAgain()
        {
            var p=Unit(Definition("palista"),2,5);var e=Dummy(2,4,BoardSide.Red,1000);Begin(p,e);Call("ReleasePalkoBurst",Actor(p));sim.Step(.5f);Assert.AreEqual(2,p.Energy);Call("ReleasePalkoBurst",Actor(p));sim.Step(.4f);Assert.AreEqual(4,p.Energy);Assert.AreEqual(982,e.CurrentHealth);
        }
        [Test]public void NidraPetalDoesNotHealAFrozenLegacyRecipient()
        {
            var d=Definition("antidota");Set(d.BaseAbility,"projectileSpeed",100);var n=Unit(d,2,8);var a=Dummy(2,0);var e=Dummy(5,0,BoardSide.Red,1000);Begin(n,a,e);a.ApplyDamage(1);a.IsRoundFrozen=true;Call("LaunchNidraPetal",Actor(n));sim.Step(.2f);Assert.AreEqual(99m,a.PreciseHealth);Assert.AreEqual(0,n.Energy);
        }
        [Test]public void PalkoShieldbreakerChecksTheShieldAtEachBurstStrike()
        {
            var d=Definition("palista");Set(d.BaseAbility,"strikeInterval",.2f);var p=Unit(d,2,5,BoardSide.Blue,2);var e=Dummy(2,4,BoardSide.Red,1000);Begin(p,e);e.AddShield(10);Call("ReleasePalkoBurst",Actor(p));sim.Step(.4f);Assert.AreEqual(995,e.CurrentHealth);Assert.AreEqual(0,e.Shield);
        }
        [Test]public void PalkoHasNoStunImmunityFromHisRetiredPassive()
        {
            var p=Unit(Definition("palista"),2,5);var e=Dummy(2,4,BoardSide.Red,1000);Begin(p,e);Assert.IsTrue((bool)Call("EronyaApplyStatus",Actor(e),Actor(p),Status("Stun"),"fixture-stun",1f,10));Assert.IsTrue(p.IsStunned);
        }
        [Test]public void NidraRetainsFractionalMissingHealthHealing()
        {
            var d=Definition("antidota");Set(d.BaseAbility,"projectileSpeed",100);var n=Unit(d,2,8);var a=Dummy(2,0);var e=Dummy(5,0,BoardSide.Red,1000);Begin(n,a,e);n.ApplyDamage(1);a.ApplyDamage(1);Call("LaunchNidraPetal",Actor(n));sim.Step(.2f);Assert.AreEqual(34.3m,n.PreciseHealth);Assert.AreEqual(99.3m,a.PreciseHealth);Assert.AreEqual(2,n.Energy);Call("LaunchNidraPetal",Actor(n));sim.Step(.2f);Assert.AreEqual(34.51m,n.PreciseHealth);Assert.AreEqual(99.51m,a.PreciseHealth);Assert.AreEqual(4,n.Energy,"Each actual fractional heal still credits the caster.");
        }
        [Test]public void NidraThirdBasicDoesNotTriggerTheRetiredHealingPassive()
        {
            var d=Definition("antidota");d.AttackWindup=.1f;d.AttackHold=d.AttackRecovery=0;d.ProjectileSpeed=100;var n=Unit(d,2,8);var a=Dummy(2,0);var e=Dummy(2,7,BoardSide.Red,1000);Begin(n,a,e);n.ApplyDamage(10);a.ApplyDamage(50);for(int i=0;i<3;i++){Call("QueueBasicAttack",Actor(n),e);sim.Step(.2f);}Assert.AreEqual(25,n.CurrentHealth);Assert.AreEqual(50,a.CurrentHealth);Assert.AreEqual(994,e.CurrentHealth);
        }
        [Test]public void PalkoEscalatorCapsAtTenAndCombinesWithAnotherEnrage()
        {
            var d=Definition("palista");Set(d.BaseAbility,"strikeInterval",.2f);var p=Unit(d,2,5,BoardSide.Blue,0,1);var es=new[]{Dummy(1,4,BoardSide.Red,1000),Dummy(2,4,BoardSide.Red,1000),Dummy(3,4,BoardSide.Red,1000)};Begin(new[]{p}.Concat(es).ToArray());Call("ReleasePalkoBurst",Actor(p));sim.Step(.8f);Assert.AreEqual(1.7f,Speed(p),.001);Call("ApplyRulePayload",Actor(p),Actor(p),new EffectPayload{Effect=RuleEffectId.Enrage,Amount=50,DurationSeconds=3},"fixture-enrage");Assert.AreEqual(2.2f,Speed(p),.001);
        }
        [TestCase("antidota")][TestCase("palista")]
        public void AuthoredResourcesExposeTheCurrentKitAndNoSeparatePassive(string id)
        {
            var character=Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.IsNotNull(character);var d=character.CreateRuntimeDefinition();Assert.IsNull(d.PassiveAbility);Assert.AreEqual(Definition(id).BaseAbility.EffectId,d.BaseAbility.EffectId);if(id=="palista"){Assert.AreEqual(7,d.Effects.Escalator.Single().Payloads.Single().Amount);Assert.AreEqual(3,d.BasicImpactArea.SquareSize);Assert.IsTrue(d.BasicImpactAtCaster);}
        }
        [TestCase("nidra-healing-petal")][TestCase("nidra-cleansing-petal")][TestCase("nidra-poisoned-petal")][TestCase("nidra-recharging-petal")]
        [TestCase("palko-whirling-burst")][TestCase("palko-rising-momentum")][TestCase("palko-longer-burst")][TestCase("palko-shieldbreaker")]
        public void CurrentEffectsKeepExistingSlotArtwork(string id)
        {Assert.IsNotNull(MonsterPouch.Local.AbilityArtwork.Get(id),id);}
        [Test]public void NidraDoesNotExposeHerRetiredAttackCounter()
        {
            var n=Unit(Definition("antidota"),2,8);var e=Dummy(5,0,BoardSide.Red,1000);Begin(n,e);var progress=new List<PassiveProgress>();sim.CollectPassiveProgress(n,progress);Assert.IsEmpty(progress);
        }
        [TestCase(false)][TestCase(true)]public void NidraRoundLongPoisonDurationIsHiddenInBothLanguages(bool spanish)
        {
            var n=Definition("antidota");Set(n.Tricks[1],"duration",40);var text=MonsterPouch.Local.AbilitySummaryDescriptions.Describe(n.Tricks[1],n,spanish);StringAssert.DoesNotContain("40",text);StringAssert.Contains(spanish?"venen":"poison",text.ToLowerInvariant());
        }
    }
}
