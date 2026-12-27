using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
namespace MonsterPouch.Gameplay.Match {
 public sealed partial class CombatSimulation {
  const string TinaGuard="tina-periodic-guard",TinaCharge="tina-frost-charge",TinaDamage="tina-lethal-charge",TinaArea="tina-frost-impact";
  sealed class TinaClock{public int Version,NextGuard;}
  sealed class TinaRun{public ActorClock Source,Target;public int SourceVersion,TargetVersion,AttackVersion,Due;public long AttackId;}
  readonly Dictionary<ActorClock,TinaClock> tinaClocks=new Dictionary<ActorClock,TinaClock>();
  readonly List<TinaRun> tinaRuns=new List<TinaRun>();
  bool CurrentTina(ActorClock a)=>a?.Unit!=null&&Id(a)=="titanica"&&Has(a,TinaCharge);
  void BeginTina(ActorClock a){if(CurrentTina(a))tinaClocks[a]=new TinaClock{Version=a.Unit.CombatResetVersion,NextGuard=tick+Math.Max(1,ToTicks(V(a,TinaGuard,"interval",4)))};}
  void TickTina(ActorClock a){if(!CurrentTina(a))return;if(!tinaClocks.TryGetValue(a,out var c)||c.Version!=a.Unit.CombatResetVersion){BeginTina(a);c=tinaClocks[a];}if(tick<c.NextGuard)return;c.NextGuard=tick+Math.Max(1,ToTicks(V(a,TinaGuard,"interval",4)));if(V(a,TinaGuard,"duration",.5f)>0)ApplyRulePayload(a,a,new EffectPayload{Effect=RuleEffectId.Invulnerable,DurationSeconds=V(a,TinaGuard,"duration",.5f)},a.Unit.UnitId+":"+TinaGuard);AbilityUsed?.Invoke(a.Unit,TinaGuard);}
  ActorClock TinaChargeTarget(ActorClock a)=>!CurrentTina(a)||a.RootUntil>tick?null:EronyaEnemies(a,BoardManager.Width+BoardManager.Height).OrderBy(e=>e.Unit.PreciseHealth/Math.Max(1,e.Unit.BaseStats.MaxHealth)).ThenBy(e=>Distance(a.Unit.CurrentCell,e.Unit.CurrentCell)).ThenBy(e=>e.Unit.UnitId,StringComparer.Ordinal).FirstOrDefault();
  BoardCell TinaDestination(ActorClock a,ActorClock target){var origin=a.Unit.CurrentCell;var cell=target.Unit.CurrentCell;if(Distance(origin,cell)<=1)return origin;return board.GetAllCells().Where(c=>EronyaIsFree(c)&&Distance(c,cell)<=1).OrderBy(c=>Distance(origin,c)).ThenBy(c=>c.Y).ThenBy(c=>c.X).FirstOrDefault()??origin;}
  void ReleaseTinaCharge(ActorClock a,ActorClock target){
   if(!CurrentTina(a)||!EronyaValidActor(a)||!EronyaValidActor(target)||a.RootUntil>tick)return;
   var origin=a.Unit.CurrentCell;var destination=TinaDestination(a,target);int distance=Distance(origin,destination);int travel=Math.Max(Math.Max(1,ToTicks(V(a,TinaCharge,"travelDuration",.6f))),ToTicks(Math.Max(1,distance)/Math.Max(.1f,V(a,TinaCharge,"chargeSpeed",10))));
   if(destination!=origin&&!EronyaReposition(a,destination,false,CombatDisplacementKind.Charge,travel))return;
   if(destination==origin)EronyaPublishDisplacement(new CombatDisplacementSnapshot(a.Unit,origin,origin,
    CombatDisplacementKind.Charge,++eronyaEventSequence,tick,tick+travel,false));
   a.AbilityMotionUntil=Math.Max(a.AbilityMotionUntil,tick+travel+AbilityTiming.Ticks(AbilityTiming.Hold(a.Unit.BaseStats,TinaCharge)+AbilityTiming.Recovery(a.Unit.BaseStats,TinaCharge)));
   a.DashUntilTick=tick+travel;a.NextAttack=a.NextMove=a.AbilityMotionUntil;
   var run=new TinaRun{Source=a,Target=target,SourceVersion=a.Unit.CombatResetVersion,TargetVersion=target.Unit.CombatResetVersion,AttackVersion=a.Unit.AttackResetVersion,Due=tick+travel,AttackId=eronyaAttackContext?.AttackId??++eronyaAttackSequence};
   AbilityUsed?.Invoke(a.Unit,TinaCharge);if(travel==0)EronyaWithAttack(a,run.AttackId,()=>ResolveTinaCharge(run));else tinaRuns.Add(run);
  }
  void ResolveTinaCharge(TinaRun run){
   var a=run.Source;var target=run.Target;if(!EronyaValidActor(a)||!EronyaValidActor(target)||a.Unit.CombatResetVersion!=run.SourceVersion||target.Unit.CombatResetVersion!=run.TargetVersion||a.Unit.AttackResetVersion!=run.AttackVersion||a.StunUntil>tick||a.RootUntil>tick)return;
   var impact=target.Unit.CurrentCell;var targets=new List<ActorClock>{target};if(EronyaHasTrick(a,1)){var area=a.Unit.BaseStats.AreaFor(TinaArea);if(area?.IsEdited!=true)area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=Math.Max(0,(int)Math.Round(V(a,TinaArea,"radius",2)))};targets.AddRange(EronyaEnemies(a,BoardManager.Width+BoardManager.Height).Where(e=>AbilityAreaResolver.Contains(area,e.Unit.CurrentCell.X-impact.X,e.Unit.CurrentCell.Y-impact.Y)));}
   float percent=EronyaHasTrick(a,0)?V(a,TinaDamage,"healthPercent",30):V(a,TinaCharge,"healthPercent",20);var cells=new List<BoardCell>();
   foreach(var e in targets.Distinct()){
    var hit=EronyaDealDamageCore(a,e,(float)(e.Unit.BaseStats.MaxHealth*(decimal)percent/100m),TinaCharge,preciseAttack:true);cells.Add(e.Unit.CurrentCell);
    if(EronyaHasTrick(a,1)&&hit.Landed){EronyaApplyStatus(a,e,EronyaStatusKind.Stun,TinaArea,1,EffectDurationTicks(V(a,TinaArea,"stunDuration",2)));EronyaAddMana(a,V(a,TinaArea,"energyPerTarget",1));}
   }
   a.DashUntilTick=0;AreaEffect?.Invoke(a.Unit,TinaCharge,cells.Distinct().ToArray());
  }
  void TickTinaRuns(){foreach(var run in tinaRuns.ToArray()){var a=run.Source;if(!EronyaValidActor(a)||a.Unit.CombatResetVersion!=run.SourceVersion||a.Unit.AttackResetVersion!=run.AttackVersion||a.RootUntil>tick||a.StunUntil>tick){tinaRuns.Remove(run);continue;}if(run.Due>tick)continue;tinaRuns.Remove(run);EronyaWithAttack(a,run.AttackId,()=>ResolveTinaCharge(run));}}
  void CancelTina(ActorClock a){tinaRuns.RemoveAll(r=>r.Source==a);a.DashUntilTick=0;}
  void ClearTina(){tinaRuns.Clear();tinaClocks.Clear();}
 }
}
