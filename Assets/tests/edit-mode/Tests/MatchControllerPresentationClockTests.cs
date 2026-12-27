using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
 public sealed class MatchControllerPresentationClockTests
 {
  MatchConfig config;readonly List<MatchController> matches=new List<MatchController>();
  [SetUp]public void Setup(){config=MatchConfig.CreateDocumented();config.OpeningAbilityWindowSeconds=0;config.RoundIncome=new[]{0};}
  [TearDown]public void Cleanup(){foreach(var m in matches){if(m==null)continue;m.Menu();Object.DestroyImmediate(m.gameObject);}matches.Clear();Object.DestroyImmediate(config);Time.timeScale=1;}
  MatchController NewMatch(string name)
  {
   var root=new GameObject(name);var board=root.AddComponent<BoardManager>();board.BuildBoard();
   var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,root.transform,new Vector2(1,-1),Vector2.zero);
   var match=root.AddComponent<MatchController>();match.Configure(config,board,mapper);match.enabled=false;matches.Add(match);return match;
  }
  MatchController Ready(string whelp,out BattleUnit source)
  {
   var m=NewMatch(whelp);Assert.IsTrue(m.StartMatch("bugaloo",new[]{whelp},145));m.Player.AddCombatCoins(100);
   var offer=m.Player.Offers.First(o=>o!=null&&o.UnitId==whelp);int index=m.Player.Offers.ToList().IndexOf(offer);
   Assert.IsTrue(m.BuyAndPlace(index,offer.Token,m.Board.GetCell(2,7)));
   Assert.IsTrue(m.Player.TrySetLocation(m.Player.Monster.Definition.Id,UnitLocation.Field,new Vector2Int(3,7),out _));
   Assert.IsTrue(m.Bot.TrySetLocation(m.Bot.Monster.Definition.Id,UnitLocation.Field,new Vector2Int(2,4),out _));
   m.Ready();source=m.Actors[m.Player.Owned[whelp]];
   foreach(var a in m.Actors.Values)if(a!=source)a.IsPassiveTrainingTarget=true;
   return m;
  }
  [TestCase("dagata")][TestCase("rosie")][TestCase("suki")][TestCase("martio")]
  public void NormalAdvanceFeedsFractionalTimeToRealJumpRoseFishAndPlanetFlights(string id)
  {
   var m=Ready(id,out var source);var sim=m.Simulation;
   CombatSimulation.HealingRoseFlight rose=null;CombatSimulation.FishShieldFlight fish=null;
   m.HealingRoseLaunched+=f=>{if(f.Source==source)rose=f;};m.FishShieldLaunched+=f=>{if(f.Source==source)fish=f;};
   if(id=="rosie"||id=="suki")source.AddEnergy(source.BaseStats.EnergyMax);
   bool active=false;
   for(int i=0;i<100&&!active&&!sim.Finished;i++)
   {
    if(id=="dagata") {var jump=sim.CaptureDagataJump(source);active=jump.Active&&sim.Elapsed/CombatSimulation.TickDuration>=jump.Timing.Depart&&sim.Elapsed/CombatSimulation.TickDuration<jump.Timing.Land;}
    else if(id=="rosie")active=rose!=null&&rose.Active;
    else if(id=="suki")active=fish!=null&&fish.Active;
    else active=sim.MartioVolleys.Any(v=>v.Source==source&&v.Active&&v.Flight.Progress>0);
    if(!active)m.Advance(CombatSimulation.TickDuration);
   }
   Assert.IsTrue(active,"The normal MatchController route must launch the actual "+id+" action before testing interpolation.");
   Func<double> shown;
   double authoritative=0;CombatSimulation.MartioVolley volley=null;
   if(id=="dagata")shown=()=>{var jump=sim.CaptureDagataJump(source);return jump.Timing.TravelProgress(sim.PresentationElapsed/CombatSimulation.TickDuration);};
   else if(id=="rosie")shown=()=>Mathf.Clamp01((sim.PresentationElapsed-rose.StartedAt)/rose.Duration);
   else if(id=="suki")shown=()=>Mathf.Clamp01((sim.PresentationElapsed-fish.StartedAt)/fish.Duration);
   else {volley=sim.MartioVolleys.First(v=>v.Source==source&&v.Active);authoritative=volley.Flight.Progress;shown=()=>Math.Max(0,volley.Flight.Progress-volley.Speed*(CombatSimulation.TickDuration-(sim.PresentationElapsed-sim.Elapsed)));}
   float logical=sim.Elapsed,remaining=m.Remaining;var cell=source.CurrentCell;decimal hp=source.PreciseHealth;int pending=sim.PendingImpactCount;
   double before=shown();m.Advance(.025f);double first=shown();m.Advance(.025f);double second=shown();
   Assert.That(sim.Elapsed,Is.EqualTo(logical).Within(.00001f));Assert.That(sim.PresentationElapsed,Is.EqualTo(logical+.05f).Within(.00001f));
   Assert.Greater(first,before);Assert.Greater(second,first,"The same timeline sampled by the presentation must move between ticks.");
   Assert.AreEqual(cell,source.CurrentCell);Assert.AreEqual(hp,source.PreciseHealth);Assert.AreEqual(pending,sim.PendingImpactCount);Assert.AreEqual(remaining,m.Remaining);
   if(volley!=null)Assert.AreEqual(authoritative,volley.Flight.Progress,"Rendering must not advance the authoritative planet flight.");
   m.Pause(true);m.Advance(.5f);Assert.That(sim.PresentationElapsed,Is.EqualTo(logical+.05f).Within(.00001f));Assert.AreEqual(second,shown());
   m.Pause(false);m.Advance(.025f);Assert.Greater(shown(),second);Assert.That(sim.Elapsed,Is.EqualTo(logical).Within(.00001f));
  }
  [Test]public void ActionPreparationInterpolatesBetweenTicksWithoutReleasingEarlyOrChangingCombat()
  {
   var m=Ready("suki",out var source);var sim=m.Simulation;source.AddEnergy(source.BaseStats.EnergyMax);
   CombatActionPreparation prep=default;
   for(int i=0;i<100&&!sim.Finished;i++)
   {prep=sim.CaptureActionPreparation(source);if(prep.Source!=null&&prep.IsSuper&&prep.Progress<.8f)break;m.Advance(CombatSimulation.TickDuration);}
   Assert.NotNull(prep.Source,"A real Super preparation must start before sampling.");Assert.True(prep.IsSuper);
   string state=State(m);float logical=sim.Elapsed;float before=prep.Progress;
   m.Advance(.025f);float first=sim.CaptureActionPreparation(source).Progress;
   m.Advance(.025f);float second=sim.CaptureActionPreparation(source).Progress;
   Assert.Greater(first,before);Assert.Greater(second,first);Assert.Less(second,1);
   Assert.AreEqual(logical,sim.Elapsed);Assert.AreEqual(state,State(m));
   m.Pause(true);m.Advance(.5f);Assert.AreEqual(second,sim.CaptureActionPreparation(source).Progress);m.Pause(false);
  }
  static string State(MatchController m)=>m.Simulation.Elapsed+"|"+m.Simulation.PendingImpactCount+"|"+string.Join(";",m.Actors.Values.OrderBy(a=>a.UnitId,StringComparer.Ordinal).Select(a=>a.UnitId+":"+a.CurrentCell.Coordinates+":"+a.PreciseHealth+":"+a.Energy));
  [Test]public void FramePartitionsKeepTheSameFixedTickStateAndRejectInvalidOrPausedTime()
  {
   var a=Ready("martio",out _);var b=Ready("martio",out _);
   for(int n=0;n<20;n++){a.Advance(.025f);a.Advance(.075f);b.Advance(.1f);}Assert.AreEqual(State(a),State(b));
   Assert.That(a.Simulation.PresentationElapsed,Is.EqualTo(b.Simulation.PresentationElapsed).Within(.00001f));
   var saved=State(a);float time=a.Simulation.PresentationElapsed;
   foreach(float invalid in new[]{0f,-1f,float.NaN,float.PositiveInfinity})a.Advance(invalid);
   a.Pause(true);a.Advance(.37f);Assert.AreEqual(saved,State(a));Assert.AreEqual(time,a.Simulation.PresentationElapsed);a.Pause(false);
  }
  [Test]public void TrainingUsesTheSameFractionalClockAndKeepsItsResultOutsideRoundCounters()
  {
   var m=NewMatch("training clock");Assert.IsTrue(m.StartTraining("bugaloo",new[]{"trimol"},TrainingLesson.AttacksHealth));
   Assert.IsTrue(m.Player.TrySetLocation(m.Player.Monster.Definition.Id,UnitLocation.Field,new Vector2Int(4,7),out _));
   Assert.IsTrue(m.BeginTrainingCombat());foreach(var actor in m.Actors.Values)actor.IsPassiveTrainingTarget=true;
   m.Advance(.025f);Assert.AreEqual(0,m.Simulation.Elapsed);Assert.That(m.Simulation.PresentationElapsed,Is.EqualTo(.025f).Within(.00001f));
   m.Pause(true);m.Advance(.2f);Assert.That(m.Simulation.PresentationElapsed,Is.EqualTo(.025f).Within(.00001f));m.Pause(false);
   m.Advance(.075f);Assert.That(m.Simulation.Elapsed,Is.EqualTo(.1f).Within(.00001f));Assert.AreEqual(0,m.PlayerWins);Assert.AreEqual(0,m.BotWins);
  }
 }
}
