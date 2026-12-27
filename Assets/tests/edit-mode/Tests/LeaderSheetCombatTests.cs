using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
 public sealed class LeaderSheetCombatTests
 {
  GameObject root;BoardManager board;CombatSimulation sim;
  const BindingFlags P=BindingFlags.Instance|BindingFlags.NonPublic;
  [SetUp]public void Setup(){root=new GameObject("leader-sheet");board=root.AddComponent<BoardManager>();board.BuildBoard();}
  [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
  UnitDefinition Def(string id)=>EronyaRoster.CreateAll().Single(d=>d.Id==id);
  BattleUnit Unit(UnitDefinition d,BoardSide side,int x,int y,params int[] tricks)
  {
   var owned=new OwnedUnit(d);foreach(var i in tricks)owned.Tricks[i]=true;
   var go=new GameObject(d.Id);go.transform.SetParent(root.transform);var unit=go.AddComponent<WhelpUnit>();
   unit.Initialize(d.Id+"-"+x+"-"+y,side,UnitStats.FromDefinition(d,owned));unit.IsPassiveTrainingTarget=true;
   Assert.True(board.TryOccupyCell(unit,x,y));return unit;
  }
  BattleUnit Enemy(int x,int y)=>Unit(new UnitDefinition{Id="target",MaxHealth=1000,Damage=0,AttackInterval=100,MoveInterval=100,UsesDocumentedRules=true},BoardSide.Red,x,y);
  void Begin(params BattleUnit[] units){sim=new CombatSimulation(board,17,0);sim.Begin(units);}
  object Clock(BattleUnit unit)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",P).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==unit);
  object Call(string name,params object[] supplied)
  {
   var m=typeof(CombatSimulation).GetMethod(name,P);Assert.NotNull(m,name);var ps=m.GetParameters();var args=new object[ps.Length];
   for(int i=0;i<args.Length;i++)args[i]=i<supplied.Length?supplied[i]:ps[i].DefaultValue;
   return m.Invoke(sim,args);
  }
  void Step(float seconds){for(int i=0;i<Mathf.RoundToInt(seconds*10);i++)sim.Step(.1f);}
  object Plan(BattleUnit target,string effect)
  {
   var type=typeof(CombatSimulation).GetNestedType("EronyaCastPlan",BindingFlags.NonPublic);var plan=Activator.CreateInstance(type);
   type.GetField("Target").SetValue(plan,target);type.GetField("EffectId").SetValue(plan,effect);return plan;
  }
  void CaelCast(BattleUnit source,BattleUnit target){Call("EronyaNaturalisCaelCast",Clock(source),Plan(target,"cael-torbellino-de-hojas"));Call("EronyaFlushPackets");}
  [Test]public void LeadersWithoutSheetPassivesDoNotKeepTheirOldOpeningOrRootCounter()
  {
   var a=Def("alveyr");var c=Def("cael");Assert.Null(a.PassiveAbility);Assert.Null(c.PassiveAbility);
   var unit=Unit(a,BoardSide.Blue,2,6);var enemy=Enemy(2,5);Begin(unit,enemy);
   var kind=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"Root");
   Assert.False((bool)Call("EronyaHasStatus",enemy==null?null:Clock(enemy),kind));
   var hit=Call("EronyaDealDamage",Clock(enemy),Clock(unit),10f,"test");Call("EronyaFlushPackets");
   Assert.AreEqual(105,unit.CurrentHealth,"Alveyr's retired opening cannot cancel the attack.");
  }
  [Test]public void AlveyrReflectsReceivedDamageToOneNearestEnemyAndSuppressesNormalEnergy()
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6);var near=Enemy(2,5);var far=Enemy(4,4);Begin(a,near,far);
   Call("EronyaAireolaReleaseWinds",Clock(a));
   Call("EronyaDealDamage",Clock(far),Clock(a),10f,"test");Call("EronyaFlushPackets");
   Assert.AreEqual(109,a.CurrentHealth);Assert.AreEqual(994,near.CurrentHealth);Assert.AreEqual(1000,far.CurrentHealth);
   Assert.AreEqual(0,a.Energy);Call("EronyaAddMana",Clock(a),10f);Assert.AreEqual(0,a.Energy);
  }
  const string Winds="alveyr-escudo-de-los-vientos";
  [Test]public void AlveyrLandsRepeatedBasicsDuringAScheduledSuper()
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6);a.IsPassiveTrainingTarget=false;
   var e=Enemy(2,5);Begin(a,e);
   int releases=0,basics=0;
   sim.AbilityUsed+=(unit,id)=>{if(unit==a&&id==Winds)releases++;};
   sim.Impacted+=(source,target,damage)=>
   {
    var hit=sim.CurrentImpactPresentation;
    if(source!=a||target!=e||hit==null||!hit.IsBasic||!hit.Applied)return;
    Assert.True(sim.TryCaptureAireolaWinds(a,out _),"The basic must land during the super.");
    Assert.AreEqual(2,damage);basics++;
   };
   // Drive the normal cast, recovery and basic attack scheduler, without calling ReleaseWinds.
   a.AddEnergy(a.BaseStats.EnergyMax);
   for(int i=0;i<20&&releases==0;i++)sim.Step(CombatSimulation.TickDuration);
   Assert.AreEqual(1,releases);
   Assert.True(sim.TryCaptureAireolaWinds(a,out var start));
   Assert.AreEqual(50,start.ExpiresTick-start.AppliedTick);
   Step(4.9f);
   Assert.GreaterOrEqual(basics,2);
   Assert.AreEqual(1000m-2m*basics,e.PreciseHealth);
   Assert.AreEqual(0f,a.Energy,"Normal attacks still deal damage without recharging the super.");
   Assert.AreEqual(1,releases);
   Assert.True(sim.TryCaptureAireolaWinds(a,out var last));
   Assert.AreEqual(.1f,last.RemainingSeconds,.0001f);
   Assert.AreEqual(start.InstanceId,last.InstanceId);
  }

  [Test]public void AlveyrReflectsOneSettledHitIncludingShieldLossAndRetargetsTheNearestSurvivor()
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6);
   var near=Enemy(2,5);var next=Enemy(3,5);var attacker=Enemy(5,1);
   Begin(a,near,next,attacker);
   Call("EronyaAireolaReleaseWinds",Clock(a));
   Call("EronyaShield",Clock(a),Clock(a),"test-shield",4,80);
   int waves=0;BattleUnit recipient=null;
   sim.Impacted+=(source,target,damage)=>
   {
    var hit=sim.CurrentImpactPresentation;
    if(source!=a||hit==null||hit.EffectId!=Winds)return;
    Assert.True(hit.Applied);
    Assert.False(hit.IsBasic||hit.IsAbility||hit.IsPeriodic);
    Assert.AreEqual(6,damage);
    recipient=target;waves++;
   };
   Call("EronyaDealDamage",Clock(attacker),Clock(a),10f,"first");
   Call("EronyaFlushPackets");
   Assert.AreEqual(113m,a.PreciseHealth,"Four points go to the shield and two to health.");
   Assert.AreEqual(1,waves);Assert.AreSame(near,recipient);
   Assert.AreEqual(994m,near.PreciseHealth);Assert.AreEqual(1000m,next.PreciseHealth);

   // Both hits settle in one batch. The closest opponent has just died.
   Call("EronyaDealDamage",Clock(a),Clock(near),1000f,"finish");
   var periodic=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Periodic");
   Call("EronyaDealDamage",Clock(attacker),Clock(a),10f,"second",periodic);
   Call("EronyaFlushPackets");
   Assert.False(near.IsAlive);Assert.AreEqual(107m,a.PreciseHealth);
   Assert.AreEqual(2,waves);Assert.AreSame(next,recipient);
   Assert.AreEqual(994m,next.PreciseHealth);Assert.AreEqual(1000m,attacker.PreciseHealth);
   Assert.AreEqual(0f,a.Energy);
  }

  [Test]public void AlveyrHonorsEditedShieldValuesAndCannotReflectAReflection()
  {
   var def=Def("alveyr");
   def.BaseAbility.Parameters.Single(p=>p.Key=="reduction").Value=.5f;
   def.BaseAbility.Parameters.Single(p=>p.Key=="reflectPercent").Value=50f;
   def.BaseAbility.Parameters.Single(p=>p.Key=="duration").Value=2f;
   var a=Unit(def,BoardSide.Blue,2,6);var b=Unit(Def("alveyr"),BoardSide.Red,2,5);Begin(a,b);
   Call("EronyaAireolaReleaseWinds",Clock(a));Call("EronyaAireolaReleaseWinds",Clock(b));
   int waves=0;
   sim.Impacted+=(source,target,damage)=>{if(sim.CurrentImpactPresentation?.EffectId==Winds)waves++;};
   Call("EronyaDealDamage",Clock(b),Clock(a),20f,"test");Call("EronyaFlushPackets");
   Assert.AreEqual(105m,a.PreciseHealth);
   Assert.AreEqual(112m,b.PreciseHealth,"Five points reflected, reduced by the other Alveyr's 40 percent.");
   Assert.AreEqual(1,waves);
   Step(1.9f);Assert.True(sim.TryCaptureAireolaWinds(a,out _));
   Step(.1f);Assert.False(sim.TryCaptureAireolaWinds(a,out _));
   Assert.True(sim.TryCaptureAireolaWinds(b,out _));
  }

  [TestCase(true)][TestCase(false)]
  public void AlveyrWindsClockSurvivesAStrongerReduction(bool strongerFirst)
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6);var e=Enemy(2,5);Begin(a,e);
   var kind=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"DamageReduction");
   void Stronger()=>Assert.True((bool)Call("EronyaApplyStatus",Clock(a),Clock(a),kind,"stronger",.5f,80));
   if(strongerFirst)Stronger();
   Call("EronyaAireolaReleaseWinds",Clock(a));
   Assert.True(sim.TryCaptureAireolaWinds(a,out var start));
   if(!strongerFirst)Stronger();
   Step(1);
   Assert.True(sim.TryCaptureAireolaWinds(a,out var current));
   Assert.AreEqual(Winds,current.EffectId);Assert.AreEqual(a.UnitId,current.SourceUnitId);
   Assert.AreEqual(start.InstanceId,current.InstanceId);
   Assert.AreEqual(start.ApplicationRevision,current.ApplicationRevision);
   Assert.AreEqual(4f,current.RemainingSeconds,.0001f);
   Call("EronyaDealDamage",Clock(e),Clock(a),10f,"test");Call("EronyaFlushPackets");
   Assert.AreEqual(110m,a.PreciseHealth,"The highest reduction wins without stacking.");
   Assert.AreEqual(995m,e.PreciseHealth);
   Step(4);
   Assert.False(sim.TryCaptureAireolaWinds(a,out _),"The longer outside buff must not extend reflection.");
   Call("EronyaDealDamage",Clock(e),Clock(a),10f,"test");Call("EronyaFlushPackets");
   Assert.AreEqual(105m,a.PreciseHealth);Assert.AreEqual(995m,e.PreciseHealth);
   Assert.AreEqual(2f,a.Energy);
  }

  [Test]public void AlveyrWindsShowsRemainingReflectionAfterFrenzyShortensProtection()
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6);var e=Enemy(2,5);
   sim=new CombatSimulation(board,17,0,new FrenzySettings{DurationSeconds=60f,OffensiveMultiplier=1f,DefensiveMultiplier=.5f});
   sim.Begin(new[]{a,e});Assert.True(sim.Frenzy.IsActive);
   Call("EronyaAireolaReleaseWinds",Clock(a));
   Assert.True(sim.TryCaptureAireolaWinds(a,out var start));
   Assert.AreEqual(.2f,start.Magnitude,.0001f);
   Step(2.5f);
   Assert.True(sim.TryCaptureAireolaWinds(a,out var reflection));
   Assert.AreEqual(0f,reflection.Magnitude);
   Assert.AreEqual(2.5f,reflection.RemainingSeconds,.0001f);
   Call("EronyaDealDamage",Clock(e),Clock(a),10f,"test");Call("EronyaFlushPackets");
   Assert.AreEqual(105m,a.PreciseHealth);Assert.AreEqual(990m,e.PreciseHealth);
   Step(2.5f);Assert.False(sim.TryCaptureAireolaWinds(a,out _));
  }

  [TestCase("death")][TestCase("reset")][TestCase("stop")]
  public void AlveyrWindsCannotOutliveItsOwnerOrRound(string end)
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6);var e=Enemy(2,5);Begin(a,e);
   Call("EronyaAireolaReleaseWinds",Clock(a));
   Assert.True(sim.TryCaptureAireolaWinds(a,out _));
   if(end=="death")
   {
    Call("EronyaDealDamage",Clock(e),Clock(a),1000f,"fatal");Call("EronyaFlushPackets");
    Assert.False(a.IsAlive);
   }
   else if(end=="reset")a.ResetForCombat();
   else sim.Stop();
   Assert.False(sim.TryCaptureAireolaWinds(a,out _));
  }

  [Test]public void AlveyrFirstTrickNeedsARealSuperImpact()
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6,0);var e=Enemy(2,5);Begin(a,e);
   Call("EronyaAireolaReleaseWinds",Clock(a));Step(1);Assert.AreEqual(0,a.Energy,"Time active cannot recharge.");
   Call("EronyaDealDamage",Clock(e),Clock(a),10f,"test");Call("EronyaFlushPackets");
   Assert.AreEqual(2,a.Energy,"The settled reflected super hit gives exactly two energy.");
  }
  [Test]public void AlveyrFirstTrickCapsAtTwelveAndRenewsOnTheNextRelease()
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6,0);var e=Enemy(2,5);Begin(a,e);
   Call("EronyaAireolaReleaseWinds",Clock(a));
   for(int i=0;i<8;i++){Call("EronyaDealDamage",Clock(e),Clock(a),2f,"test");Call("EronyaFlushPackets");}
   Assert.AreEqual(12,a.Energy);
   typeof(CombatSimulation).GetField("tick",P).SetValue(sim,60);
   Call("EronyaAireolaFinishWinds",Clock(a));Call("EronyaAireolaReleaseWinds",Clock(a));
   Call("EronyaDealDamage",Clock(e),Clock(a),2f,"test");Call("EronyaFlushPackets");Assert.AreEqual(14,a.Energy);
  }
  [Test]public void AlveyrFirstTrickKeepsBarCapacitySeparateFromItsCastAllowance()
  {
   var d=Def("alveyr");d.EnergyMax=37;d.Tricks[0].Parameters.Single(p=>p.Key=="energyPerImpact").Value=3;
   d.Tricks[0].Parameters.Single(p=>p.Key=="manaPerCastCap").Value=5;
   var a=Unit(d,BoardSide.Blue,2,6,0);var e=Enemy(2,5);Begin(a,e);Call("EronyaAireolaReleaseWinds",Clock(a));
   for(int i=0;i<3;i++){Call("EronyaDealDamage",Clock(e),Clock(a),2f,"test");Call("EronyaFlushPackets");}
   Assert.AreEqual(5,a.Energy);Assert.AreEqual(37,a.BaseStats.EnergyMax);
  }
  [Test]public void AlveyrFirstTrickRejectsUnrelatedPacketsAndStatuses()
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6,0);var e=Enemy(2,5);Begin(a,e);Call("EronyaAireolaReleaseWinds",Clock(a));
   var origin=typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic);
   foreach(string kind in new[]{"Basic","Periodic","Absorption"})
    Call("EronyaDealDamage",Clock(a),Clock(e),2f,"alveyr-escudo-de-los-vientos",Enum.Parse(origin,kind));
   Call("EronyaDealDamage",Clock(a),Clock(e),2f,"unrelated",Enum.Parse(origin,"Reflection"));
   var status=typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic);
   Call("EronyaApplyStatus",Clock(a),Clock(e),Enum.Parse(status,"Taunt"),"alveyr-escudo-de-los-vientos",1f,10);
   Call("EronyaFlushPackets");Assert.AreEqual(0,a.Energy);
  }
  [Test]public void AlveyrSecondTrickRespondsToActualStunAndHealing()
  {
   var a=Unit(Def("alveyr"),BoardSide.Blue,2,6,1);var e=Enemy(2,5);Begin(a,e);Call("EronyaAireolaReleaseWinds",Clock(a));
   var kind=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"Stun");
   Call("EronyaApplyStatus",Clock(e),Clock(a),kind,"test",1f,10);Assert.AreEqual(3,a.Energy);
   Call("EronyaHeal",Clock(a),Clock(a),10,"test");Call("EronyaFlushPackets");Assert.AreEqual(3,a.Energy,"Full-health healing grants nothing.");
   Call("EronyaDealDamage",Clock(e),Clock(a),10f,"test");Call("EronyaFlushPackets");
   Call("EronyaHeal",Clock(a),Clock(a),3,"test");Call("EronyaFlushPackets");Assert.AreEqual(4,a.Energy);
  }
  [Test]public void CaelPushesAndSpreadsRootsOncePerTargetWithoutOldSplashDamage()
  {
   var c=Unit(Def("cael"),BoardSide.Blue,2,6);var first=Enemy(2,4);var second=Enemy(3,3);var third=Enemy(4,3);Begin(c,first,second,third);
   CaelCast(c,first);Assert.AreEqual(988,first.CurrentHealth);Assert.AreEqual(3,first.CurrentCell.Y);Assert.True(first.IsRooted);
   Assert.False(second.IsRooted);Step(.5f);Assert.True(second.IsRooted);Assert.False(third.IsRooted);
   Step(.5f);Assert.True(third.IsRooted);Assert.AreEqual(1000,second.CurrentHealth);Assert.AreEqual(1000,third.CurrentHealth);
   Step(.5f);Assert.AreEqual(1000,second.CurrentHealth);
  }
  [Test]public void CaelVulnerabilityOnlyLastsForRootsAndRespectsImmovable()
  {
   var c=Unit(Def("cael"),BoardSide.Blue,2,6,2);var e=Enemy(2,4);Begin(c,e);CaelCast(c,e);
   decimal before=e.PreciseHealth;Call("EronyaDealDamage",Clock(c),Clock(e),4f,"test");Call("EronyaFlushPackets");
   Assert.AreEqual(5,before-e.PreciseHealth);Step(2.1f);before=e.PreciseHealth;
   Call("EronyaDealDamage",Clock(c),Clock(e),4f,"test");Call("EronyaFlushPackets");Assert.AreEqual(4,before-e.PreciseHealth);
  }
  [TestCase(true)][TestCase(false)]public void LeaderDescriptionsAreTranslatedAndUseEditableValues(bool spanish)
  {
   foreach(var id in new[]{"alveyr","cael"})
   {
    var d=Def(id);foreach(var ability in new[]{d.BaseAbility}.Concat(d.Tricks))
    {var text=GameText.AbilityDescription(ability,d,spanish);Assert.IsNotEmpty(text);Assert.That(text,Does.Not.Contain("{").And.Not.Contain("(").And.Not.Contain(" 0 "));}
   }
   var cael=Def("cael");cael.BaseAbility.Parameters.Single(p=>p.Key=="damage").Value=17;
   Assert.That(GameText.AbilityDescription(cael.BaseAbility,cael,spanish),Does.Contain("17"));
   var alveyr=Def("alveyr");alveyr.BaseAbility.Parameters.Single(p=>p.Key=="duration").Value=40;
   string desc=GameText.AbilityDescription(alveyr.BaseAbility,alveyr,spanish);
   Assert.That(desc,Does.Not.Contain("40 s").And.Not.Contain("Duration:").And.Not.Contain("DuraciÃ³n:"));
   cael.BaseAbility.NameEs="Raíces editadas";cael.BaseAbility.NameEn="Edited Roots";
   cael.Tricks[2].Parameters.Single(p=>p.Key=="vulnerabilityPercent").Value=37;
   string exposure=GameText.AbilityDescription(cael.Tricks[2],cael,spanish);
   string first=exposure.Split('\n')[0];
   Assert.That(first,Does.Contain(spanish?"VULNERABILIDAD":"VULNERABILITY"));
   Assert.That(first,Does.Contain(spanish?"Raíces editadas":"Edited Roots").And.Not.Contain("37"));
   Assert.That(exposure,Does.Contain(spanish?"\nDaño recibido adicional: 37 %.":"\nAdditional damage taken: 37 %."));
  }
 }
}
