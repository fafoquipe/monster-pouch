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
 public sealed class AlvoraReworkTests {
  const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;GameObject root;BoardManager board;CombatSimulation sim;
  [SetUp]public void Setup(){root=new GameObject("alvora-notes");board=root.AddComponent<BoardManager>();board.BuildBoard();}
  [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
  static UnitDefinition Definition()=>EronyaRoster.CreateAll().Single(d=>d.Id=="alboguera");
  object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
  object Call(string id,params object[] a){var m=typeof(CombatSimulation).GetMethod(id,Hidden);var args=m.GetParameters().Select(p=>p.DefaultValue).ToArray();Array.Copy(a,args,a.Length);return m.Invoke(sim,args);}
  BattleUnit Unit(UnitDefinition d,int x,int y,BoardSide side=BoardSide.Blue,params int[] slots){var go=new GameObject(d.Id+x+y);go.transform.SetParent(root.transform);var owned=new OwnedUnit(d);foreach(int s in slots)owned.Tricks[s]=true;var u=go.AddComponent<WhelpUnit>();u.Initialize(go.name,side,UnitStats.FromDefinition(d,owned));Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
  BattleUnit Dummy(int x,int y,BoardSide side=BoardSide.Red)=>Unit(new UnitDefinition{Id="fixture"+x+y,MaxHealth=100,Damage=0,AttackInterval=100,MoveInterval=100},x,y,side);
  void Begin(params BattleUnit[] units){sim=new CombatSimulation(board);sim.Begin(units);foreach(var u in units){var a=Actor(u);a.GetType().GetField("NextMove").SetValue(a,99999);a.GetType().GetField("NextAttack").SetValue(a,99999);}}
  void Queue(BattleUnit a,BattleUnit e){Call("QueueBasicAttack",Actor(a),e);Actor(a).GetType().GetField("NextAttack").SetValue(Actor(a),99999);}
  [Test]public void CanonicalAlvoraUsesNotesAndEveryThirdAttackWithoutEnergyOrExtraPassive(){var d=Definition();Assert.AreEqual("Alvora",d.DisplayName);Assert.AreEqual(40,d.MaxHealth);Assert.AreEqual(3,d.Damage);Assert.AreEqual(7,d.BasicProjectileRange);Assert.AreEqual(4,d.BasicAllyHeal);Assert.IsTrue(d.BasicPiercing);Assert.IsNull(d.PassiveAbility);Assert.AreEqual(0,d.EnergyMax);Assert.AreEqual("alboguera-compas-ascendente",d.BaseAbility.Id);Assert.AreEqual("alvora-resounding-note",d.BaseAbility.EffectId);Assert.AreEqual(3,AbilityBalance.Value(d.BaseAbility,"every"));}
  [Test]public void NormalNotePiercesEnemiesAndHealsAlliesOnceWithoutHealingTheCaster(){var a=Unit(Definition(),2,8);var e=Dummy(2,5);var f=Dummy(2,2);var ally=Dummy(2,6,BoardSide.Blue);Begin(a,e,f,ally);a.ApplyDamage(10);ally.ApplyDamage(20);Queue(a,e);sim.Step(1.2f);Assert.AreEqual(97,e.CurrentHealth);Assert.AreEqual(97,f.CurrentHealth);Assert.AreEqual(84,ally.CurrentHealth);Assert.AreEqual(30,a.CurrentHealth);Assert.AreEqual(0,a.Energy);}
  [Test]public void ThirdReleasedNoteUsesThreeTileWidthAndEightDamageAndHealing(){var a=Unit(Definition(),2,8);var e=Dummy(2,5);var side=Dummy(3,5);var ally=Dummy(3,6,BoardSide.Blue);Begin(a,e,side,ally);ally.ApplyDamage(30);Queue(a,e);sim.Step(1);Queue(a,e);sim.Step(1);Assert.AreEqual(100,side.CurrentHealth);Assert.AreEqual(70,ally.CurrentHealth);Queue(a,e);sim.Step(1);Assert.AreEqual(86,e.CurrentHealth);Assert.AreEqual(92,side.CurrentHealth);Assert.AreEqual(78,ally.CurrentHealth);}
  [Test]public void CanceledPreparationDoesNotAdvanceTheReleasedNoteCounter(){
   var a=Unit(Definition(),2,8);var e=Dummy(2,5);Begin(a,e);int released=0;sim.AlvoraNoteLaunched+=note=>released++;
   Queue(a,e);Call("InterruptAttack",Actor(a));
   Assert.AreEqual(1,Actor(a).GetType().GetField("NextAttack").GetValue(Actor(a)),"Interruption preserves the shared next-tick retry policy.");
   Assert.IsEmpty((IEnumerable)typeof(CombatSimulation).GetField("pending",Hidden).GetValue(sim),"The canceled preparation must leave no projectile reservation.");
   Actor(a).GetType().GetField("NextAttack").SetValue(Actor(a),99999);sim.Step(1);
   var p=new List<PassiveProgress>();sim.CollectPassiveProgress(a,p);Assert.AreEqual(0,p.Single().Completed);Assert.AreEqual(100,e.CurrentHealth);Assert.AreEqual(0,released);
   Queue(a,e);sim.Step(1);sim.CollectPassiveProgress(a,p);Assert.AreEqual(1,p.Single().Completed);Assert.AreEqual(97,e.CurrentHealth);Assert.AreEqual(1,released);
  }
  [Test]public void FanReleaseKeepsOneBasicAttackAnimationAndThreeIndependentFlightEvents(){var a=Unit(Definition(),2,8,BoardSide.Blue,0);var e=Dummy(2,4);Begin(a,e);int attacks=0,notes=0;sim.Attacked+=(s,t,p)=>{if(s==a)attacks++;};sim.AlvoraNoteLaunched+=n=>notes++;Queue(a,e);sim.Step(.3f);Assert.AreEqual(1,attacks);Assert.AreEqual(3,notes);}
  [Test]public void FanTrickReleasesThreeAnglesIncludingTheLargeNote(){var a=Unit(Definition(),2,8,BoardSide.Blue,0);var e=Dummy(2,3);Begin(a,e);var seen=new List<CombatSimulation.AlvoraNoteFlight>();sim.AlvoraNoteLaunched+=seen.Add;for(int i=0;i<3;i++){Queue(a,e);sim.Step(1);}Assert.AreEqual(9,seen.Count);Assert.AreEqual(3,seen.Skip(6).Count(n=>n.Width==3));Assert.AreEqual(3,seen.Take(3).Select(n=>Math.Round(n.Direction.x,4)).Distinct().Count());}
  [Test]public void ProjectileStopsAtItsEditableTravelRangeRatherThanItsSelectedTarget(){var d=Definition();d.BasicProjectileRange=4;var a=Unit(d,2,8);var e=Dummy(2,5);var far=Dummy(2,2);Begin(a,e,far);Queue(a,e);sim.Step(1.2f);Assert.AreEqual(97,e.CurrentHealth);Assert.AreEqual(100,far.CurrentHealth);}
  [Test]public void TotemNotePromisesOneTenPercentRevivalWithinItsShortWindow(){var a=Unit(Definition(),2,8,BoardSide.Blue,1);var ally=Dummy(2,7,BoardSide.Blue);var e=Dummy(2,4);Begin(a,ally,e);Queue(a,e);sim.Step(.3f);ally.ApplyDamage(100);sim.Step(.1f);Assert.IsTrue(ally.IsReviving);sim.Step(.8f);Assert.AreEqual(10,ally.CurrentHealth);Assert.IsFalse(ally.IsReviving);}
  [Test]public void ExpiredNoteTotemDoesNotLeaveAPermanentLife(){var a=Unit(Definition(),2,8,BoardSide.Blue,1);var ally=Dummy(2,7,BoardSide.Blue);var e=Dummy(2,4);Begin(a,ally,e);Queue(a,e);sim.Step(1);ally.ApplyDamage(100);sim.Step(.1f);Assert.IsFalse(ally.IsReviving);}
  [Test]public void OpeningConfusionUsesOneEnemyWithinRangeAndDoesNotGrantRetiredEnergy(){var a=Unit(Definition(),2,8,BoardSide.Blue,2);var e=Dummy(2,4);var other=Dummy(3,4);var far=Dummy(5,0);Begin(a,e,other,far);sim.Step(.2f);Assert.AreEqual(1,new[]{e,other,far}.Count(u=>u.Side==BoardSide.Blue));Assert.AreEqual(BoardSide.Red,far.Side);Assert.AreEqual(0,a.Energy);Assert.IsFalse(sim.Finished);sim.Step(10);Assert.IsTrue(new[]{e,other,far}.All(u=>u.Side==BoardSide.Red));}
  [Test]public void ReleasedNotesSurviveCasterDeathAndRemainVisibleThroughTheirFlightSnapshot(){var a=Unit(Definition(),2,8);var ally=Dummy(5,8,BoardSide.Blue);var e=Dummy(2,3);Begin(a,ally,e);CombatSimulation.AlvoraNoteFlight note=null;sim.AlvoraNoteLaunched+=n=>note=n;Queue(a,e);sim.Step(.2f);Assert.IsNotNull(note);Call("DirectDamage",Actor(e),Actor(a),1000);Call("EronyaFlushPackets");sim.Step(1);Assert.AreEqual(97,e.CurrentHealth);Assert.IsFalse(note.Active);}
  [Test]public void NewBasicFieldsSurviveTheOwnedCombatSnapshot(){var d=Definition();d.BasicAllyHeal=6;d.BasicProjectileRange=9;d.BasicProjectileWidth=2;var stats=UnitStats.FromDefinition(d,new OwnedUnit(d));Assert.AreEqual(6,stats.BasicAllyHeal);Assert.AreEqual(9,stats.BasicProjectileRange);Assert.AreEqual(2,stats.BasicProjectileWidth);Assert.IsTrue(stats.BasicPiercing);}
  [Test]public void AuthoredAlvoraHasOneAttackCounterAbilityAndNoEnergy(){var d=Resources.Load<MonsterPouch.Gameplay.Characters.CharacterDefinition>("MonsterPouch/Characters/alboguera/Character").CreateRuntimeDefinition();Assert.IsNull(d.PassiveAbility);Assert.AreEqual(0,d.EnergyMax);Assert.AreEqual("alvora-resounding-note",d.BaseAbility.EffectId);Assert.AreEqual(4,d.BasicAllyHeal);}
  [TestCase("alvora-resounding-note")][TestCase("alvora-triple-notes")][TestCase("alvora-reviving-notes")][TestCase("alvora-opening-confusion")]
  public void CurrentAlvoraSlotsRetainTheirArtwork(string effect){Assert.IsNotNull(MonsterPouch.Local.AbilityArtwork.Get(effect));}
 }
}
