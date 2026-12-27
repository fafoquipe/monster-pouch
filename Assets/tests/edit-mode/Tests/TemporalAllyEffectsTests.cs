using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode {
 public sealed class TemporalAllyEffectsTests {
  const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;GameObject root;BoardManager board;CombatSimulation sim;
  [SetUp]public void Setup(){root=new GameObject("temporal-ally-effects");board=root.AddComponent<BoardManager>();board.BuildBoard();}
  [TearDown]public void Cleanup(){sim?.Stop();Object.DestroyImmediate(root);}
  object Actor(BattleUnit u)=>((IEnumerable)typeof(CombatSimulation).GetField("actors",Hidden).GetValue(sim)).Cast<object>().Single(a=>(BattleUnit)a.GetType().GetField("Unit").GetValue(a)==u);
  object Call(string id,params object[] a){var m=typeof(CombatSimulation).GetMethod(id,Hidden);return m.Invoke(sim,a);}
  BattleUnit Unit(int x,int y,BoardSide side,bool eronya=false){var d=eronya?EronyaRoster.CreateAll().Single(v=>v.Id=="antidota"):new UnitDefinition{Id="fixture"+x+y,MaxHealth=100,Damage=0,AttackInterval=100,MoveInterval=100};var go=new GameObject(d.Id);go.transform.SetParent(root.transform);var u=go.AddComponent<WhelpUnit>();u.Initialize(go.name,side,UnitStats.FromDefinition(d,new OwnedUnit(d)));Assert.IsTrue(board.TryOccupyCell(u,x,y));return u;}
  void Begin(params BattleUnit[] units){sim=new CombatSimulation(board);sim.Begin(units);foreach(var u in units){var a=Actor(u);a.GetType().GetField("NextMove").SetValue(a,99999);a.GetType().GetField("NextAttack").SetValue(a,99999);}}
  void Grant(BattleUnit source,BattleUnit target,RuleEffectId kind,float duration,float amount=10,float delay=.3f)=>Call("ApplyRulePayload",Actor(source),Actor(target),new EffectPayload{Effect=kind,DurationSeconds=duration,Amount=amount,SecondaryAmount=delay},source.UnitId+":"+kind);
  [TestCase(false)][TestCase(true)]public void TotemIsConsumedOnceAndRevivesWithItsOwnFractionWithoutSpendingInnateLives(bool eronya){var source=Unit(2,8,BoardSide.Blue,eronya);var ally=Unit(3,8,BoardSide.Blue);var foe=Unit(2,3,BoardSide.Red);Begin(source,ally,foe);Grant(source,ally,RuleEffectId.Totem,.2f);ally.ApplyDamage(100);sim.Step(.1f);Assert.IsTrue(ally.IsReviving);Assert.AreEqual(0,(int)Actor(ally).GetType().GetField("RevivesUsed").GetValue(Actor(ally)));sim.Step(.3f);Assert.IsTrue(ally.IsAlive);Assert.AreEqual(10,ally.CurrentHealth);ally.ApplyDamage(100);sim.Step(.1f);Assert.IsFalse(ally.IsReviving);Assert.IsFalse(ally.IsAlive);}
  [Test]public void ExpiredTotemNeverAddsAPermanentRevival(){var s=Unit(2,8,BoardSide.Blue,true);var a=Unit(3,8,BoardSide.Blue);var f=Unit(2,3,BoardSide.Red);Begin(s,a,f);Grant(s,a,RuleEffectId.Totem,.2f);sim.Step(.2f);a.ApplyDamage(100);sim.Step(.1f);Assert.IsFalse(a.IsReviving);Assert.AreEqual(0,a.BaseStats.RevivesPerCombat);}
  [Test]public void ConfusionChangesRealTargetAndDamageTeamsWithoutEliminatingTheOriginalTeam(){var s=Unit(2,8,BoardSide.Blue,true);var e=Unit(2,3,BoardSide.Red);Begin(s,e);Grant(s,e,RuleEffectId.Confusion,.5f);Assert.AreEqual(BoardSide.Blue,e.Side);Assert.AreEqual(BoardSide.Red,e.RoundSide);sim.Step(.1f);Assert.IsFalse(sim.Finished);Grant(s,e,RuleEffectId.Confusion,.5f);sim.Step(.5f);Assert.AreEqual(BoardSide.Red,e.Side);Assert.IsFalse(sim.Finished);}
  [Test]public void ConfusedUnitDamagesItsFormerAlliesAndCannotDamageItsTemporaryAllies(){var s=Unit(2,8,BoardSide.Blue,true);var e=Unit(2,3,BoardSide.Red);var f=Unit(3,3,BoardSide.Red);Begin(s,e,f);Grant(s,e,RuleEffectId.Confusion,10);Call("DirectDamage",Actor(e),Actor(f),7);Call("DirectDamage",Actor(e),Actor(s),7);Call("EronyaFlushPackets");Assert.AreEqual(93,f.CurrentHealth);Assert.AreEqual(35,s.CurrentHealth);}
  [Test]public void ConfusionRestoresOnStopAndResetAndRoundHealthKeepsOriginalOwnership(){var s=Unit(2,8,BoardSide.Blue,true);var e=Unit(2,3,BoardSide.Red);Begin(s,e);Grant(s,e,RuleEffectId.Confusion,10);var health=new RoundHealthSummary(new[]{s,e});Assert.AreEqual(BoardSide.Red,health.Contributions.Single(c=>c.Unit==e).Side);e.ResetForCombat();Assert.AreEqual(BoardSide.Red,e.Side);sim.Step(.1f);Grant(s,e,RuleEffectId.Confusion,10);sim.Stop();Assert.AreEqual(BoardSide.Red,e.Side);}
  [Test]public void TotemAndConfusionHaveValidatedGenericConsumers(){foreach(var kind in new[]{RuleEffectId.Totem,RuleEffectId.Confusion}){Assert.IsTrue(EffectCatalog.CanPayload(kind));EffectCatalog.Validate(new CompositeEffectProfile{Enabled=true,Payloads=new[]{new EffectPayload{Effect=kind,Amount=10,DurationSeconds=.2f}}});}}
  [Test]public void GlobalAntidoteCanRestoreConfusionImmediately(){var s=Unit(2,8,BoardSide.Blue,true);var e=Unit(2,3,BoardSide.Red);Begin(s,e);Grant(s,e,RuleEffectId.Confusion,10);Call("ApplyRuleAntidote",Actor(e),new Func<RuleEffectId,bool>(id=>id==RuleEffectId.Confusion));Assert.AreEqual(BoardSide.Red,e.Side);}
  [Test]public void FortySecondConfusionLastsToTheConfiguredRoundEnd(){var s=Unit(2,8,BoardSide.Blue,true);var e=Unit(2,3,BoardSide.Red);Begin(s,e);sim.TimeoutTickLimit=600;Grant(s,e,RuleEffectId.Confusion,40);sim.Step(41);Assert.AreEqual(BoardSide.Blue,e.Side);Assert.IsFalse(sim.Finished);sim.Stop();Assert.AreEqual(BoardSide.Red,e.Side);}
 }
}
