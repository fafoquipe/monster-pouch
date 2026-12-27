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
 public sealed class LeaderGroupTwoCombatTests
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
  [Test]public void DrayvenTargetsDistinctEnemiesAndNeverSendsTwoBombsToOneEnemy()
  {
   var d=Unit(Def("drayven"),BoardSide.Blue,2,6);var a=Enemy(2,4);var b=Enemy(1,4);var c=Enemy(3,4);Begin(d,a,b,c);
   Call("DrayvenRelease",Clock(d));
   var flights=((IEnumerable)typeof(CombatSimulation).GetField("eronyaProjectiles",P).GetValue(sim)).Cast<object>().ToArray();
   Assert.AreEqual(3,flights.Length);Step(2);
   foreach(var enemy in new[]{a,b,c})Assert.AreEqual(993,enemy.CurrentHealth);
  }
  [Test]public void DrayvenExplosionAndSlowTricksReplaceOldDamageAndShieldTricks()
  {
   var d=Unit(Def("drayven"),BoardSide.Blue,2,6,1,2);var a=Enemy(2,4);var b=Enemy(3,4);Begin(d,a,b);
   Call("DrayvenBomb",Clock(d),Clock(a));Call("EronyaFlushPackets");
   Assert.AreEqual(990,a.CurrentHealth);Assert.AreEqual(997,b.CurrentHealth);
   var slow=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"Slow");
   Assert.AreEqual(.45m,(decimal)Call("EronyaMagnitude",Clock(a),slow));
  }
  [Test]public void KorranRequiresMeleeTargetThenDealsAreaDamageBeforePushAndStun()
  {
   var k=Unit(Def("korran"),BoardSide.Blue,2,6,0);var target=Enemy(2,5);Begin(k,target);
   Call("KorranImpact",Clock(k),Clock(target));Call("EronyaFlushPackets");
   Assert.AreEqual(975,target.CurrentHealth);Assert.AreEqual(4,target.CurrentCell.Y);Assert.True(target.IsStunned);
  }
  [Test]public void KorranIsolationUsesTargetsAlliesAndDoesNotGrantAnAlliedShield()
  {
   var k=Unit(Def("korran"),BoardSide.Blue,2,6,1);var isolated=Enemy(2,5);var group=Enemy(4,3);var groupAlly=Enemy(4,2);Begin(k,isolated,group,groupAlly);
   Call("EronyaDealDamage",Clock(k),Clock(isolated),5f,"test",Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Basic"));
   Call("EronyaDealDamage",Clock(k),Clock(group),5f,"test",Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Basic"));Call("EronyaFlushPackets");
   Assert.AreEqual(992,isolated.CurrentHealth);Assert.AreEqual(995,group.CurrentHealth);
  }
  [Test]public void KorranTriumphUsesEditablePayloadAndEmitsPersistentHealthOnce()
  {
   var def=Def("korran");var k=Unit(def,BoardSide.Blue,2,6,2);var e=Enemy(2,5);var spare=Enemy(4,3);
   var config=ScriptableObject.CreateInstance<MatchConfig>();config.Characters=Array.Empty<MonsterPouch.Gameplay.Characters.CharacterDefinition>();config.Units=new[]{def};
   sim=new CombatSimulation(board,17,0);sim.ConfigureRuleEffects(config);int earned=0;sim.PermanentHealthEarned+=(u,n)=>{if(u==k)earned+=n;};sim.Begin(new[]{k,e,spare});
   Call("EronyaDealDamage",Clock(k),Clock(e),1000f,"test");Call("EronyaFlushPackets");Step(.2f);
   Assert.AreEqual(5,earned);Assert.AreEqual(135,k.BaseStats.MaxHealth);Assert.AreEqual(135,k.CurrentHealth);Object.DestroyImmediate(config);
  }
  [Test]public void SeryaAlliedSharedBurnStacksAndIsRemovedByAntidote()
  {
   var s=Unit(Def("serya"),BoardSide.Blue,2,6);var ally=Unit(new UnitDefinition{Id="ally",MaxHealth=100,Damage=1,UsesDocumentedRules=true},BoardSide.Blue,3,6);var e=Enemy(2,4);Begin(s,ally,e);
   Call("SeryaShareFlame",Clock(s));var origin=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Basic");
   Call("EronyaDealDamage",Clock(ally),Clock(e),1f,"test",origin);Call("EronyaDealDamage",Clock(ally),Clock(e),1f,"test",origin);Call("EronyaFlushPackets");
   Step(1);Assert.AreEqual(996,e.CurrentHealth,"Two independent allied burn stacks each tick once.");
   Call("EronyaCleanse",Clock(e));decimal before=e.PreciseHealth;Step(1);Assert.AreEqual(before,e.PreciseHealth);
  }
  [Test]public void SeryaCountsBurningEnemiesOnceDespiteMultipleStacks()
  {
   var s=Unit(Def("serya"),BoardSide.Blue,2,6,1,2);var e=Enemy(2,4);Begin(s,e);
   Call("EronyaDealDamage",Clock(e),Clock(s),20f,"test");Call("EronyaFlushPackets");
   Call("SeryaBurn",Clock(s),Clock(s),Clock(e),1f,3f,true);Call("SeryaBurn",Clock(s),Clock(s),Clock(e),1f,3f,true);Step(1);
   var speed=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaStatusKind",BindingFlags.NonPublic),"AttackSpeed");
   Assert.AreEqual(.05m,(decimal)Call("EronyaMagnitude",Clock(s),speed));Assert.AreEqual(60,s.CurrentHealth,"One burning enemy grants 5 health, regardless of stacks.");
  }
  [TestCase(true)][TestCase(false)]public void SecondLeaderGroupDescriptionsShowCurrentMechanicsAndEditableNumbers(bool spanish)
  {
   foreach(var id in new[]{"drayven","korran","serya"})
   {
    var d=Def(id);foreach(var a in new[]{d.BaseAbility}.Concat(d.Tricks))
    {string text=GameText.AbilityDescription(a,d,spanish);Assert.IsNotEmpty(text,a.EffectId);Assert.That(text,Does.Not.Contain("{").And.Not.Contain("("));}
   }
   var k=Def("korran");k.Effects.Alarde[0].Payloads[0].Amount=9;
   Assert.That(GameText.AbilityDescription(k.Tricks[2],k,spanish),Does.Contain("9"));
  }
 }
}
