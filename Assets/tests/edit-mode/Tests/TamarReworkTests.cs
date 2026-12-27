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
namespace MonsterPouch.Gameplay.Tests.EditMode {
 public sealed class TamarReworkTests {
  const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
  GameObject root;BoardManager board;CombatSimulation sim;
  [SetUp]public void Setup(){root=new GameObject("tamar-tide");board=root.AddComponent<BoardManager>();board.BuildBoard();}
  [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
  static UnitDefinition Definition()=>EronyaRoster.CreateAll().Single(d=>d.Id=="maestro-de-las-mareas");
  object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
  object Call(string id,params object[] a){var m=typeof(CombatSimulation).GetMethod(id,Hidden);var args=m.GetParameters().Select(p=>p.DefaultValue).ToArray();Array.Copy(a,args,a.Length);return m.Invoke(sim,args);}
  BattleUnit Unit(UnitDefinition d,int x,int y,BoardSide side=BoardSide.Blue,params int[] slots){var go=new GameObject(d.Id+x+y);go.transform.SetParent(root.transform);var owned=new OwnedUnit(d);foreach(int s in slots)owned.Tricks[s]=true;var u=go.AddComponent<WhelpUnit>();u.Initialize(go.name,side,UnitStats.FromDefinition(d,owned));Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
  BattleUnit Dummy(int x,int y,BoardSide side=BoardSide.Red)=>Unit(new UnitDefinition{Id="fixture"+x+y,MaxHealth=1000,Damage=0,AttackInterval=100,MoveInterval=1},x,y,side);
  void Begin(params BattleUnit[] units){sim=new CombatSimulation(board);sim.Begin(units);foreach(var u in units){var a=Actor(u);a.GetType().GetField("NextMove").SetValue(a,99999);a.GetType().GetField("NextAttack").SetValue(a,99999);}}
  [Test]public void CanonicalTamarHasNoRetiredPassiveAndKeepsHisSavedSlots(){var d=Definition();Assert.AreEqual("Tamar",d.DisplayName);Assert.IsNull(d.PassiveAbility);Assert.AreEqual(35,d.MaxHealth);Assert.AreEqual(4,d.Damage);Assert.AreEqual(20,d.EnergyMax);Assert.AreEqual("maestro-de-las-mareas-oleaje",d.BaseAbility.Id);Assert.AreEqual("tamar-pushing-tide",d.BaseAbility.EffectId);Assert.AreEqual(7,AbilityBalance.Value(d.BaseAbility,"damage"));Assert.AreEqual(8,AbilityBalance.Value(d.BaseAbility,"length"));Assert.AreEqual("maestro-de-las-mareas-luz-sobre-el-agua",d.Tricks[0].Id);}
  [Test]public void TamarDoesNotReceiveHisRetiredStartingEnergy(){var t=Unit(Definition(),2,8);var e=Dummy(2,3);Begin(t,e);Assert.AreEqual(0,t.Energy);}
  [TestCase(false,7)][TestCase(true,14)]public void WaveHitsEachEnemyOncePushesOneAndRefundsPerDistinctTarget(bool stronger,int damage){var t=Unit(Definition(),2,8,BoardSide.Blue,stronger?new[]{1}:Array.Empty<int>());var a=Dummy(2,6);var b=Dummy(3,4);var behind=Dummy(2,9);Begin(t,a,b,behind);Call("ReleaseTamarWave",Actor(t));sim.Step(2);Assert.AreEqual(1000-damage,a.CurrentHealth);Assert.AreEqual(1000-damage,b.CurrentHealth);Assert.AreEqual(1000,behind.CurrentHealth);Assert.AreEqual(5,a.CurrentCell.Y);Assert.AreEqual(3,b.CurrentCell.Y);Assert.AreEqual(4,t.Energy);Assert.IsFalse(a.IsStunned);Assert.AreEqual(0,t.EronyaShieldDisplay);}
  [TestCase(BoardSide.Blue,8,7,4,6)][TestCase(BoardSide.Red,1,2,4,3)]
  public void WideWavePushesLateralTargetStraightAlongFrozenForward(BoardSide side,int casterY,int targetY,int targetX,int expectedY){
   var t=Unit(Definition(),1,casterY,side,0);var e=Dummy(targetX,targetY,side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue);
   Begin(t,e);Call("ReleaseTamarWave",Actor(t));sim.Step(2);
   Assert.AreEqual(993,e.CurrentHealth);Assert.AreEqual(targetX,e.CurrentCell.X,"No lateral/radial push.");Assert.AreEqual(expectedY,e.CurrentCell.Y);
  }
  [TestCase(true)][TestCase(false)]public void StraightWavePushStopsAtBlockedOrOccupiedLanding(bool blocked){
   var t=Unit(Definition(),1,8,BoardSide.Blue,0);var e=Dummy(4,7);var guard=blocked?null:Dummy(4,6,BoardSide.Blue);
   Begin(new[]{t,e,guard}.Where(u=>u!=null).ToArray());if(blocked)board.TrySetCellBlocked(4,6,true);
   Call("ReleaseTamarWave",Actor(t));sim.Step(2);Assert.AreEqual(993,e.CurrentHealth);Assert.AreEqual(4,e.CurrentCell.X);Assert.AreEqual(7,e.CurrentCell.Y);
  }
  [Test]public void SlowAffectsBothAttackAndLegacyMovementOnceAndExpires(){var t=Unit(Definition(),2,8,BoardSide.Blue,2);var a=Dummy(2,6);Begin(t,a);Call("ReleaseTamarWave",Actor(t));sim.Step(.4f);Assert.Less(a.CurrentHealth,1000);Assert.IsTrue(a.IsSlowed);Assert.AreEqual(14,Call("LegacyMoveTicks",Actor(a)));sim.Step(2.1f);Assert.IsFalse(a.IsSlowed);Assert.AreEqual(10,Call("LegacyMoveTicks",Actor(a)));}
  [Test]public void ExpandedCrossHasEditableArmsAndUsesTheSameReleaseAndInspectorGeometry(){var d=Definition();var extra=d.Tricks[0];extra.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,IncludeCenter=true,UpWidth=1,UpDepth=1,DownWidth=1,DownDepth=1,LeftWidth=1,LeftDepth=1,RightWidth=1,RightDepth=3};var t=Unit(d,1,8,BoardSide.Blue,0);var e=Dummy(4,4);Begin(t,e);var w=(MaestroWaveFlight)Call("TamarWave",Actor(t));Assert.IsTrue(w.ContainsPath(4,4));Assert.AreEqual(10,w.Length);Call("ReleaseTamarWave",Actor(t));sim.Step(2);Assert.AreEqual(993,e.CurrentHealth);Assert.IsTrue(AbilityAreaCatalog.Supports(extra.EffectId));}
  [Test]public void EditedDiamondDoesNotKeepTheRetiredThreeColumnCorridor(){var d=Definition();d.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=0};var t=Unit(d,2,8);var mid=Dummy(2,4);var side=Dummy(3,4);Begin(t,mid,side);Call("ReleaseTamarWave",Actor(t));sim.Step(2);Assert.AreEqual(993,mid.CurrentHealth);Assert.AreEqual(1000,side.CurrentHealth);}
  [Test]public void ReleasedWaveSurvivesCasterDeathWithoutRestoringOldHealing(){var t=Unit(Definition(),2,8);var ally=Dummy(2,5,BoardSide.Blue);var e=Dummy(2,3);Begin(t,ally,e);ally.ApplyDamage(100);Call("ReleaseTamarWave",Actor(t));Call("DirectDamage",Actor(e),Actor(t),1000);Call("EronyaFlushPackets");sim.Step(2);Assert.AreEqual(900,ally.CurrentHealth);Assert.AreEqual(993,e.CurrentHealth);}
  [Test]public void WaveCannotCrossABlockedColumn(){var t=Unit(Definition(),2,8);var e=Dummy(2,3);Begin(t,e);board.TrySetCellBlocked(2,5,true);var w=(MaestroWaveFlight)Call("TamarWave",Actor(t));Assert.IsFalse(w.ContainsPath(2,3));}
  [Test]public void AuthoredResourceHasNoRetiredPassive(){var c=Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/maestro-de-las-mareas/Character");var d=c.CreateRuntimeDefinition();Assert.IsNull(d.PassiveAbility);Assert.AreEqual("tamar-pushing-tide",d.BaseAbility.EffectId);}
  [TestCase("tamar-pushing-tide")][TestCase("tamar-widening-tide")][TestCase("tamar-crushing-tide")][TestCase("tamar-slowing-tide")]
  public void CurrentTamarSlotsRetainTheirArtwork(string effect){Assert.IsNotNull(MonsterPouch.Local.AbilityArtwork.Get(effect));}
 }
}
