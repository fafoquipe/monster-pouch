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
 public sealed class EnergySuperActionTests
 {
  GameObject root;BoardManager board;CombatSimulation sim;
  [SetUp]public void Setup(){root=new GameObject("energy-super-tests");board=root.AddComponent<BoardManager>();board.BuildBoard();}
  [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
  static void Set(TrickDefinition ability,string key,float value)
  {ability.Parameters=AbilityBalance.Resolve(ability).Where(p=>p.Key!=key).Concat(new[]{new AbilityParameter{Key=key,Value=value}}).ToArray();}
  BattleUnit Unit(UnitDefinition def,int x,int y,BoardSide side)
  {var go=new GameObject(def.Id+x);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(go.name,side,UnitStats.FromDefinition(def));Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
  object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(sim)).Cast<object>().Single(c=>(BattleUnit)c.GetType().GetField("Unit").GetValue(c)==unit);
  static int Count(object c)=>(int)c.GetType().GetField("Attacks").GetValue(c);
  // A real scheduled shot starts on tick 1, launches on 3 and reaches the target on 13.
  // A slow projectile makes both the preparation and the in-flight interval observable.
  BattleUnit Shot(string id,out BattleUnit target,float initial,float gain=2,float period=5,
   bool mixed=false,int trick=-1,bool secondTarget=false,FrenzySettings frenzy=null,float winds=0)
  {
   var d=DocumentedRoster.CreateAll().Single(u=>u.Id==id);
   d.AttackRange=3;d.BasicRangeArea=null;d.AttackInterval=period;d.AttackWindup=.2f;
   d.AttackHold=d.AttackRecovery=0;d.ProjectileSpeed=2;d.Damage=4;
   d.EnergyMax=10;d.EnergyPerAttack=gain;d.EnergyOnDamage=d.EnergyPerSecond=0;
   if(winds>0)Set(d.BaseAbility,"duration",winds);
   if(id=="antidota"||id=="rosie")
   {
    Set(d.BaseAbility,"castDuration",.2f);
    Set(d.BaseAbility,"holdDuration",.1f);
    Set(d.BaseAbility,"recoveryDuration",.2f);
   }
   var owned=new OwnedUnit(d);
   if(trick>=0)owned.Tricks[trick]=true;
   var actor=Unit(d,2,7,BoardSide.Blue);
   var dummy=new UnitDefinition{Id="target",MaxHealth=1000,Damage=0,AttackInterval=100,MoveInterval=100};
   target=Unit(dummy,2,5,BoardSide.Red);
   var units=new List<BattleUnit>{actor,target};
   if(secondTarget)units.Add(Unit(dummy,3,5,BoardSide.Red));
   if(mixed)units.Add(Unit(EronyaRoster.CreateAll().Single(u=>u.Id=="jabalinero"),5,9,BoardSide.Blue));
   foreach(var other in units)if(other!=actor)other.IsPassiveTrainingTarget=true;
   sim=new CombatSimulation(board,frenzy:frenzy);
   sim.Begin(units,new Dictionary<BattleUnit,OwnedUnit>{{actor,owned}});
   actor.AddEnergy(initial);
   return actor;
  }

  [TestCase("antidota",8f,false)]
  [TestCase("antidota",9.25f,false)]
  [TestCase("rosie",8f,false)]
  [TestCase("rosie",9.25f,true)]
  public void Qa17FinishingLaunchSpendsOnSuperBeforeAnotherBasicAndNeverPaysTwice(string id,float initial,bool mixed)
  {
   var actor=Shot(id,out var target,initial,period:.4f,mixed:mixed);
   var clock=Clock(actor);
   var actions=new List<string>();
   sim.Attacked+=(source,victim,projectile)=>{
    if(source==actor&&sim.CurrentAttackPresentation?.IsAbility==false)actions.Add("basic");
   };
   sim.HealingRoseLaunched+=flight=>{if(flight.Source==actor)actions.Add("super");};
   sim.Step(.2f);
   Assert.AreEqual(1,Count(clock));Assert.AreEqual(initial,actor.Energy);
   sim.Step(.1f);
   Assert.AreEqual(10,actor.Energy);Assert.AreEqual(1000,target.CurrentHealth);
   Assert.AreEqual(1,sim.PendingImpactCount);
   sim.Step(.1f);
   Assert.AreEqual(0,actor.Energy,"The actual super must have spent the bar.");
   Assert.AreEqual(1,Count(clock));
   sim.Step(.2f);
   CollectionAssert.AreEqual(new[]{"basic","super"},actions);
   Assert.AreEqual(1000,target.CurrentHealth);
   actor.IsPassiveTrainingTarget=true;
   sim.Step(.7f);
   Assert.AreEqual(996,target.CurrentHealth);
   Assert.AreEqual(0,actor.Energy,"The old shot cannot credit the new cycle.");
  }

  [TestCase("antidota",false,2.25f)]
  [TestCase("rosie",false,2.25f)]
  [TestCase("rosie",true,2.25f)]
  [TestCase("suki",false,2f)]
  [TestCase("pokrak",true,2f)]
  [TestCase("antidota",false,0f)]
  [TestCase("rosie",false,0f)]
  public void Qa17OtherCreditsWaitForPositiveImpact(string id,bool mixed,float gain)
  {
   var actor=Shot(id,out var target,5,gain,mixed:mixed);
   sim.Step(.2f);Assert.AreEqual(5,actor.Energy);
   sim.Step(.1f);Assert.AreEqual(5,actor.Energy);
   sim.Step(.9f);Assert.AreEqual(5,actor.Energy);Assert.AreEqual(1000,target.CurrentHealth);
   sim.Step(.1f);Assert.AreEqual(5+gain,actor.Energy);Assert.AreEqual(996,target.CurrentHealth);
   sim.Step(.2f);Assert.AreEqual(5+gain,actor.Energy);
  }

  [TestCase("antidota",false)]
  [TestCase("rosie",false)]
  [TestCase("rosie",true)]
  public void Qa17TwoFlightsKeepTheOlderUnpaidImpactAndSkipOnlyTheFinisher(string id,bool mixed)
  {
   var actor=Shot(id,out var target,3,period:.4f,mixed:mixed);
   sim.Step(.6f);
   Assert.AreEqual(2,Count(Clock(actor)));Assert.AreEqual(2,sim.PendingImpactCount);
   Assert.AreEqual(3,actor.Energy,"Unlanded attacks are not projected into the next balance.");
   actor.AddEnergy(5); // External gift during the second windup.
   sim.Step(.1f);Assert.AreEqual(10,actor.Energy);
   sim.Step(.1f);Assert.AreEqual(0,actor.Energy);
   sim.Step(.2f);actor.IsPassiveTrainingTarget=true;
   sim.Step(.3f);Assert.AreEqual(996,target.CurrentHealth);Assert.AreEqual(2,actor.Energy);
   sim.Step(.4f);Assert.AreEqual(992,target.CurrentHealth);Assert.AreEqual(2,actor.Energy);
  }

  [TestCase("antidota",true)]
  [TestCase("antidota",false)]
  [TestCase("rosie",true)]
  [TestCase("rosie",false)]
  public void Qa17CancelledPreparationNeverEarnsEnergy(string id,bool stun)
  {
   var actor=Shot(id,out var target,8);
   int launches=0;sim.CombatSound+=(u,cue)=>{if(u==actor&&cue=="basicLaunch")launches++;};
   sim.Step(.2f);Assert.AreEqual(1,sim.PendingImpactCount);
   if(stun)
    typeof(CombatSimulation).GetMethod("Stun",BindingFlags.Instance|BindingFlags.NonPublic)
     .Invoke(sim,new object[]{Clock(actor),30,"impact"});
   else Assert.IsTrue(board.TryRepositionUnit(target,board.GetCell(5,0)));
   actor.IsPassiveTrainingTarget=true;
   sim.Step(1.3f);
   Assert.AreEqual(0,launches);Assert.AreEqual(8,actor.Energy);
   Assert.AreEqual(1000,target.CurrentHealth);Assert.AreEqual(0,sim.PendingImpactCount);
  }

  [TestCase("antidota",false)]
  [TestCase("rosie",true)]
  public void Qa17DrainDuringWindupChangesTheDecisionAndStunAfterReleaseKeepsTheHit(string id,bool mixed)
  {
   var actor=Shot(id,out var target,8,mixed:mixed);
   sim.Step(.2f);actor.AddEnergy(-3);sim.Step(.1f);Assert.AreEqual(5,actor.Energy);
   typeof(CombatSimulation).GetMethod("Stun",BindingFlags.Instance|BindingFlags.NonPublic)
    .Invoke(sim,new object[]{Clock(actor),30,"impact"});
   sim.Step(1);
   Assert.AreEqual(996,target.CurrentHealth);Assert.AreEqual(7,actor.Energy);
   Assert.IsTrue(actor.IsStunned);
  }

  [TestCase("antidota",false)]
  [TestCase("rosie",false)]
  [TestCase("rosie",true)]
  public void Qa17MissedNonFinisherAndZeroCapacityDoNotCharge(string id,bool mixed)
  {
   var actor=Shot(id,out var target,3,mixed:mixed);
   sim.Step(.3f);Assert.AreEqual(3,actor.Energy);
   var victim=Clock(target);
   victim.GetType().GetField("InvulnerableUntil").SetValue(victim,30);
   sim.Step(1);Assert.AreEqual(1000,target.CurrentHealth);Assert.AreEqual(3,actor.Energy);
   var d=DocumentedRoster.CreateAll().Single(u=>u.Id==id);
   d.EnergyMax=0;d.EnergyPerAttack=50;d.AttackWindup=.2f;d.ProjectileSpeed=2;
   sim.Begin(new[]{actor,target},new Dictionary<BattleUnit,OwnedUnit>{{actor,new OwnedUnit(d)}});
   sim.Step(1.3f);
   Assert.Less(target.CurrentHealth,1000);Assert.AreEqual(0,actor.Energy);
  }

  [TestCase("suki",false)]
  [TestCase("pokrak",true)]
  [TestCase("gochan",false)]
  [TestCase("gochan",true)]
  [TestCase("palista",false)]
  public void Qa17FinisherStaysPaidAfterDrainAcrossBothImpactPaths(string id,bool mixed)
  {
   var actor=Shot(id,out var target,8,mixed:mixed,secondTarget:true);
   sim.Step(.2f);Assert.AreEqual(8,actor.Energy);
   sim.Step(.1f);Assert.AreEqual(10,actor.Energy);
   actor.AddEnergy(-10);
   sim.Step(1);Assert.AreEqual(996,target.CurrentHealth);
   Assert.AreEqual(0,actor.Energy);
  }

  [TestCase("gochan",false)]
  [TestCase("gochan",true)]
  [TestCase("sepora",false)]
  [TestCase("sepora",true)]
  public void Qa17MultiTargetHitsOnlyPayOneNormalCredit(string id,bool mixed)
  {
   var actor=Shot(id,out var target,1,mixed:mixed,trick:id=="sepora"?1:-1,secondTarget:true);
   var other=(BattleUnit)board.GetCell(3,5).OccupiedBy;
   sim.Step(1.3f);
   Assert.Less(target.CurrentHealth,1000);Assert.Less(other.CurrentHealth,1000);
   Assert.AreEqual(3,actor.Energy);
  }

  [TestCase(false,8f,1f)]
  [TestCase(true,8f,1f)]
  [TestCase(false,3f,6f)]
  [TestCase(true,3f,6f)]
  public void Qa17AnikuBonusRequiresARealBounceAndHasNoSecondNormalCredit(bool mixed,float initial,float expected)
  {
   var actor=Shot("anuik",out var target,initial,mixed:mixed,trick:1,secondTarget:true);
   int bounces=0;sim.ProjectileBounced+=(u,first,next,flight)=>{if(u==actor)bounces++;};
   sim.Step(.3f);
   Assert.AreEqual(initial==8?10:3,actor.Energy);Assert.AreEqual(0,bounces);
   if(initial==8)actor.AddEnergy(-10);
   sim.Step(1.6f);
   Assert.AreEqual(1,bounces);Assert.AreEqual(996,target.CurrentHealth);
   Assert.Less(((BattleUnit)board.GetCell(3,5).OccupiedBy).PreciseHealth,1000m);
   Assert.AreEqual(expected,actor.Energy);
  }

  [TestCase(false,1f)]
  [TestCase(true,1f)]
  [TestCase(false,8f)]
  [TestCase(true,8f)]
  public void Qa17KazuruRingsHaveIndependentReleaseChecksAndNeverPayAfterSpending(bool mixed,float initial)
  {
   var actor=Shot("kazuru",out var target,initial,mixed:mixed,trick:0);
   int rings=0;sim.KazuruRingLaunched+=(u,t,travel)=>rings++;
   sim.Step(.3f);Assert.AreEqual(initial==8?10:1,actor.Energy);
   sim.Step(.2f);Assert.AreEqual(1,rings);Assert.AreEqual(initial==8?10:1,actor.Energy);
   if(initial==8)actor.AddEnergy(-10);
   sim.Step(.8f);Assert.AreEqual(996,target.CurrentHealth);Assert.AreEqual(initial==8?0:3,actor.Energy);
   sim.Step(.2f);Assert.AreEqual(994,target.CurrentHealth);Assert.AreEqual(initial==8?0:5,actor.Energy);
  }

  [TestCase("antidota")]
  [TestCase("rosie")]
  public void Qa17FrenzyCannotScheduleAnotherBasicOnTheFinishingReleaseTick(string id)
  {
   var rules=new FrenzySettings{Enabled=true,DurationSeconds=59.8f,AttackSpeedMultiplier=2f};
   var actor=Shot(id,out var target,8,period:.3f,frenzy:rules);
   var clock=Clock(actor);
   int launches=0;
   float atLaunch=-1;
   sim.CombatSound+=(source,cue)=>{
    if(source==actor && cue=="basicLaunch"){launches++;atLaunch=actor.Energy;}
   };
   // Verify the turn at the actual release signal, including a faster first
   // preparation. An earlier valid launch must never queue a second basic.
   for(int frame=1;frame<=3&&launches==0;frame++)
   {
    Assert.AreEqual(8,actor.Energy,"Early charge before tick "+frame);
    sim.Step(.1f);
    Assert.AreEqual(1,Count(clock),"A second basic started at tick "+frame);
   }
   Assert.IsTrue(sim.Frenzy.IsActive);
   Assert.AreEqual(1,launches);Assert.AreEqual(10,atLaunch);
   Assert.AreEqual(1,sim.PendingImpactCount);Assert.AreEqual(1000,target.CurrentHealth);
   Assert.AreEqual(10,actor.Energy);
   sim.Step(.1f);
   Assert.AreEqual(0,actor.Energy);Assert.AreEqual(1,Count(clock));
   Assert.AreEqual(1,launches);
  }

  [Test]public void Qa17AlveyrNormalImpactCanChargeAfterWindsExpire()
  {
   var actor=Shot("alveyr",out var target,0,gain:2,winds:.5f);
   typeof(CombatSimulation).GetMethod("EronyaAireolaReleaseWinds",BindingFlags.Instance|BindingFlags.NonPublic)
    .Invoke(sim,new[]{Clock(actor)});
   sim.Step(.3f);
   Assert.IsTrue(sim.TryCaptureAireolaWinds(actor,out _));Assert.AreEqual(0,actor.Energy);
   sim.Step(.9f);
   Assert.IsFalse(sim.TryCaptureAireolaWinds(actor,out _));Assert.AreEqual(0,actor.Energy);
   sim.Step(.1f);
   Assert.AreEqual(996,target.CurrentHealth);Assert.AreEqual(2,actor.Energy);
  }

  [Test]public void Qa17ActiveAlveyrWindsBlockEvenAFullBarBasic()
  {
   var actor=Shot("alveyr",out var target,0,gain:10);
   typeof(CombatSimulation).GetMethod("EronyaAireolaReleaseWinds",BindingFlags.Instance|BindingFlags.NonPublic)
    .Invoke(sim,new[]{Clock(actor)});
   sim.Step(.3f);Assert.IsTrue(sim.TryCaptureAireolaWinds(actor,out _));
   Assert.AreEqual(0,actor.Energy);Assert.AreEqual(1000,target.CurrentHealth);
   sim.Step(1);Assert.AreEqual(996,target.CurrentHealth);Assert.AreEqual(0,actor.Energy);
  }

  [TestCase("antidota")]
  [TestCase("rosie")]
  public void Qa17FirstBasicOfNewCycleEarnsItsOwnImpactWhileOldShotIsInFlight(string id)
  {
   var actor=Shot(id,out var target,8,period:.4f);
   var clock=Clock(actor);
   sim.Step(.3f);Assert.AreEqual(10,actor.Energy);
   sim.Step(.3f);Assert.AreEqual(0,actor.Energy);Assert.AreEqual(1,Count(clock));
   sim.Step(.3f);Assert.AreEqual(2,Count(clock),"The next windup resumes after recovery.");
   Assert.AreEqual(2,sim.PendingImpactCount);
   actor.IsPassiveTrainingTarget=true;
   sim.Step(.4f);Assert.AreEqual(996,target.CurrentHealth);Assert.AreEqual(0,actor.Energy);
   sim.Step(.8f);Assert.AreEqual(992,target.CurrentHealth);Assert.AreEqual(2,actor.Energy);
  }

  [TestCase("antidota")]
  [TestCase("rosie")]
  public void Qa17ValidFinisherKeepsItsEnergyIfTheTargetBecomesInvulnerableInFlight(string id)
  {
   var actor=Shot(id,out var target,8);
   sim.Step(.3f);Assert.AreEqual(10,actor.Energy);
   actor.IsPassiveTrainingTarget=true;
   var victim=Clock(target);victim.GetType().GetField("InvulnerableUntil").SetValue(victim,30);
   sim.Step(1);Assert.AreEqual(1000,target.CurrentHealth);Assert.AreEqual(10,actor.Energy);
  }


  [TestCase("bugaloo")][TestCase("sepora")][TestCase("popow")][TestCase("kayon")][TestCase("flo")]
  [TestCase("stein")][TestCase("tokoro")][TestCase("tauris")][TestCase("gochan")][TestCase("hymay")]
  [TestCase("suki")][TestCase("pokrak")][TestCase("kazuru")][TestCase("rosie")]
  public void EveryEnergySuperBlocksBasicsAndRestartsFirstHitPreparation(string id)
  {
   var def=DocumentedRoster.CreateAll().Single(d=>d.Id==id);
   def.AttackInterval=5;def.AttackWindup=.4f;def.AttackHold=def.AttackRecovery=0;
   def.AttackRange=9;def.IQSpeed=10;def.Damage=7;def.MaxHealth=10000;
   def.EnergyPerAttack=def.EnergyOnDamage=def.EnergyPerSecond=0;
   Set(def.BaseAbility,"castDuration",.4f);Set(def.BaseAbility,"holdDuration",.2f);Set(def.BaseAbility,"recoveryDuration",.3f);
   Set(def.BaseAbility,"duration",.8f);Set(def.BaseAbility,"travelDuration",.3f);Set(def.BaseAbility,"pullDuration",.2f);
   var actor=Unit(def,2,5,BoardSide.Blue);
   var enemyDef=new UnitDefinition{Id="target",MaxHealth=100000,Damage=0,AttackRange=9,AttackInterval=100,MoveInterval=100,IQSpeed=10};
   var a=Unit(enemyDef,2,3,BoardSide.Red);var b=Unit(enemyDef,3,3,BoardSide.Red);
   sim=new CombatSimulation(board);sim.Begin(new[]{actor,a,b});actor.AddEnergy(actor.BaseStats.EnergyMax);
   var clock=Clock(actor);float cast=-1,first=-1;
   sim.AbilityUsed+=(u,kind)=>{if(u==actor&&kind==id+"-super")cast=sim.Elapsed;};
   for(int i=0;i<40;i++) {
    int count=Count(clock);sim.Step(.1f);
    if(Count(clock)>count) {
     Assert.IsFalse((bool)clock.GetType().GetField("EnergySuperActive").GetValue(clock),"Basic started during Super: "+id);
     Assert.GreaterOrEqual(sim.Elapsed,1f-.001f,"Preparation/hold/recovery was cut short.");
     if(first<0){first=sim.Elapsed;Assert.AreEqual(.4f,CombatSimulation.GetAttackWindup(actor),.001f);}
    }
   }
   Assert.AreEqual(.1f,cast,.001f);Assert.Greater(first,cast,"Basic never resumed.");
   Assert.Less(first,4f,"The previous five-second basic cooldown must not be reused after Super.");
  }
  [Test]public void BugalooDoesNotHitUntilSuperEndsPlusFullWindup()
  {
   var def=DocumentedRoster.CreateBugaloo();def.AttackWindup=.4f;def.AttackInterval=5;def.AttackHold=def.AttackRecovery=0;
   def.Damage=7;def.EnergyPerAttack=def.EnergyOnDamage=def.EnergyPerSecond=0;
   Set(def.BaseAbility,"duration",1);Set(def.BaseAbility,"castDuration",0);Set(def.BaseAbility,"holdDuration",0);Set(def.BaseAbility,"recoveryDuration",0);
   var actor=Unit(def,2,5,BoardSide.Blue);var enemy=Unit(new UnitDefinition{Id="target",MaxHealth=1000,Damage=0,AttackInterval=100,MoveInterval=100},2,4,BoardSide.Red);
   sim=new CombatSimulation(board);sim.Begin(new[]{actor,enemy});actor.AddEnergy(100);
   sim.Step(1);Assert.AreEqual(0,Count(Clock(actor)));Assert.AreEqual(1000,enemy.CurrentHealth);
   sim.Step(.1f);Assert.AreEqual(1,Count(Clock(actor)));Assert.AreEqual(1000,enemy.CurrentHealth);
   sim.Step(.3f);Assert.AreEqual(1000,enemy.CurrentHealth);
   sim.Step(.1f);Assert.AreEqual(993,enemy.CurrentHealth);
  }
 }
}

