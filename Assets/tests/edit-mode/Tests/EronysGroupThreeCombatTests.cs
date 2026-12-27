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
 public sealed class EronysGroupThreeCombatTests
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
  [Test]public void BrankoMultipleRocketsDoNotStackOverlappingExplosionDamage()
  {
   var b=Unit(Def("canonero-del-orvek"),BoardSide.Blue,2,7,0);var a=Enemy(2,4);var near=Enemy(3,4);var far=Enemy(4,3);Begin(b,a,near,far);
   Call("BrankoLaunch",Clock(b));Step(2);
   foreach(var e in new[]{a,near,far})Assert.AreEqual(985,e.CurrentHealth);
   Assert.AreEqual(3,b.Energy,"One recharge per distinct damaged enemy.");
  }
  [Test]public void BrankoRocketStillExplodesWhenItsTargetDiesInFlight()
  {
   var b=Unit(Def("canonero-del-orvek"),BoardSide.Blue,2,7);var doomed=Enemy(2,4);var neighbor=Enemy(3,4);Begin(b,doomed,neighbor);
   Call("BrankoLaunch",Clock(b));Call("EronyaDealDamage",Clock(b),Clock(doomed),1000f,"test");Call("EronyaFlushPackets");Step(1);
   Assert.AreEqual(985,neighbor.CurrentHealth,"The released rocket reaches the last known cell and still affects neighbors.");
  }
  [Test]public void BrankoGroundPersistsThroughAntidoteAndStopsWhenEnemyLeaves()
  {
   var b=Unit(Def("canonero-del-orvek"),BoardSide.Blue,2,7,1);var e=Enemy(2,4);Begin(b,e);
   Call("EronyaVolkanarImpactBomb",Clock(b),Clock(e),"canonero-del-orvek-bomba-de-crater");Call("EronyaFlushPackets");
   Call("EronyaCleanse",Clock(e));Step(1);Assert.AreEqual(982,e.CurrentHealth);
   Assert.True(board.TryRepositionUnit(e,board.GetCell(5,0)));decimal hp=e.PreciseHealth;Step(1);Assert.AreEqual(hp,e.PreciseHealth);
  }
  [Test]public void TergonBasicStunsAndReceivedDamageTrickGrantsAdditionalEnergy()
  {
   var t=Unit(Def("golem-tectonico"),BoardSide.Blue,2,6,2);var e=Enemy(2,5);Begin(t,e);
   var basic=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Basic");
   Call("EronyaDealDamage",Clock(t),Clock(e),4f,"test",basic);Call("EronyaFlushPackets");Assert.True(e.IsStunned);
   float before=t.Energy;Call("EronyaDealDamage",Clock(e),Clock(t),1f,"test");Call("EronyaFlushPackets");Assert.AreEqual(5,t.Energy-before);
  }
  [Test]public void TergonDiamondTrickUsesItsActualRadiusAndAppliesDamageAndStun()
  {
   var t=Unit(Def("golem-tectonico"),BoardSide.Blue,2,7,1);var e=Enemy(5,5);var outside=Enemy(5,4);Begin(t,e,outside);
   Call("TergonSlam",Clock(t));Call("EronyaFlushPackets");Assert.AreEqual(995,e.CurrentHealth);Assert.True(e.IsStunned);Assert.AreEqual(1000,outside.CurrentHealth);
  }
  [Test]public void ZephAreaDamagesNeighborsButOnlyPushesTheDirectTarget()
  {
   var z=Unit(Def("zephalontropo"),BoardSide.Blue,2,7,0);var e=Enemy(2,4);var neighbor=Enemy(3,4);Begin(z,e,neighbor);
   Call("EronyaAireolaImpactSphere",Clock(z),Clock(e));Call("EronyaFlushPackets");
   Assert.AreEqual(988,e.CurrentHealth);Assert.AreEqual(988,neighbor.CurrentHealth);Assert.AreEqual(2,e.CurrentCell.Y);Assert.AreEqual(4,neighbor.CurrentCell.Y);
  }
  [Test]public void ZephShieldTrickMultiplesBasicDamageAndAbilityDamageSeparately()
  {
   var z=Unit(Def("zephalontropo"),BoardSide.Blue,2,7,2);var e=Enemy(2,4);Begin(z,e);
   Call("EronyaShield",Clock(e),Clock(e),"shield",100,100);
   var basic=Enum.Parse(typeof(CombatSimulation).GetNestedType("EronyaDamageOrigin",BindingFlags.NonPublic),"Basic");
   var hit=Call("EronyaDealDamage",Clock(z),Clock(e),4f,"test",basic);Call("EronyaFlushPackets");
   Assert.AreEqual(6m,hit.GetType().GetField("PreciseShieldDamage").GetValue(hit));
   hit=Call("EronyaDealDamage",Clock(z),Clock(e),12f,"zephalontropo-esfera-comprimida");Call("EronyaFlushPackets");
   Assert.AreEqual(24m,hit.GetType().GetField("PreciseShieldDamage").GetValue(hit));
  }
  [Test]public void SuperRechargeCreditsEachTargetOncePerCastIncludingAreaPackets()
  {
   var z=Unit(Def("zephalontropo"),BoardSide.Blue,2,7);var a=Enemy(2,4);var b=Enemy(3,4);Begin(z,a,b);
   Call("EronyaWithAttack",Clock(z),900L,(Action)(()=>{
    Call("EronyaDealDamage",Clock(z),Clock(a),12f,"zephalontropo-esfera-comprimida");
    Call("EronyaDealDamage",Clock(z),Clock(a),12f,"zephalontropo-esfera-comprimida");
    Call("EronyaDealDamage",Clock(z),Clock(b),12f,"zephalontropo-esfera-comprimida");}));Call("EronyaFlushPackets");
   Assert.AreEqual(4,z.Energy);
  }
  [TestCase(true)][TestCase(false)]public void EronysDescriptionsAreTranslatedCompleteAndReflectEditableValues(bool spanish)
  {
   foreach(var id in new[]{"canonero-del-orvek","golem-tectonico","zephalontropo"})
   {
    var d=Def(id);Assert.Null(d.PassiveAbility);foreach(var a in new[]{d.BaseAbility}.Concat(d.Tricks))
    {string text=GameText.AbilityDescription(a,d,spanish);Assert.IsNotEmpty(text,a.EffectId);Assert.That(text,Does.Not.Contain("{").And.Not.Contain("("));}
   }
   foreach(var asset in Resources.LoadAll<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters"))
   {
    var d=asset.CreateRuntimeDefinition();
    foreach(var a in new[]{d.BaseAbility,d.PassiveAbility}.Concat(d.Tricks??Array.Empty<TrickDefinition>()).Where(a=>a!=null&&!string.IsNullOrWhiteSpace(a.EffectId)))
    {Assert.True(AbilitySummaryDescriptions.HasSummary(a.EffectId),d.Id+" / "+a.EffectId);Assert.IsNotEmpty(GameText.AbilityDescription(a,d,spanish),d.Id+" / "+a.EffectId);}
   }
  }
  [Test]public void SavedEronyAssetsContainTheirCurrentPayloadsRatherThanOnlyRelyingOnFactoryDefaults()
  {
   foreach(var id in new[]{"canonero-del-orvek","golem-tectonico","zephalontropo"})
   {
    var asset=Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(asset,id);
    var d=asset.CreateRuntimeDefinition();Assert.Null(d.PassiveAbility);Assert.AreEqual(id,d.Id);
    Assert.That(d.BaseAbility.Parameters.Any(p=>p.Key=="rechargePerTarget"),Is.True,id);
    var damage=d.BaseAbility.Parameters.Single(p=>p.Key=="damage").Value;
    Assert.AreEqual(id=="canonero-del-orvek"?15:id=="golem-tectonico"?5:12,damage,id);
   }
   var korran=Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/korran/Character").CreateRuntimeDefinition();
   Assert.AreEqual(15,korran.BaseAbility.Parameters.Single(p=>p.Key=="damage").Value);
  }
 }
}
