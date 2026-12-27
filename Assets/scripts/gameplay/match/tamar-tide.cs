using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
namespace MonsterPouch.Gameplay.Match {
 public sealed partial class CombatSimulation {
  const string TamarTide="tamar-pushing-tide",TamarWide="tamar-widening-tide",TamarDamage="tamar-crushing-tide",TamarSlow="tamar-slowing-tide";
  bool CurrentTamar(ActorClock a)=>a?.Unit!=null&&Id(a)=="maestro-de-las-mareas"&&Has(a,TamarTide);
  AbilityAreaDefinition TamarFootprint(ActorClock a){
   var area=EronyaHasTrick(a,0)?a.Unit.BaseStats.AreaFor(TamarWide):null;
   if(area?.IsEdited==true)return area;
   area=a.Unit.BaseStats.AreaFor(TamarTide);if(area?.IsEdited==true)return area;
   return TamarArea(a.Unit.BaseStats,EronyaHasTrick(a,0));
  }
  internal static AbilityAreaDefinition TamarArea(UnitStats stats,bool expanded)=>new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,IncludeCenter=true,UpWidth=1,UpDepth=1,DownWidth=1,DownDepth=1,LeftWidth=1,LeftDepth=1,RightWidth=1,RightDepth=1+(expanded?Math.Max(0,(int)Math.Round(stats.AbilityValue(TamarWide,"extraRight",2))):0)};
  MaestroWaveFlight TamarWave(ActorClock a)=>new MaestroWaveFlight(a.Unit.CurrentCell.X,a.Unit.CurrentCell.Y,Forward(a.Unit),3,
   Math.Max(1,(int)Math.Round(V(a,TamarTide,"length",8)+(EronyaHasTrick(a,0)?V(a,TamarWide,"extraLength",2):0))),V(a,TamarTide,"waveSpeed",5.5f),
   (x,y)=>board.GetCell(x,y)==null||board.GetCell(x,y).IsBlocked,TamarFootprint(a));
  ActorClock TamarWaveTarget(ActorClock a){var w=TamarWave(a);return EronyaEnemies(a,BoardManager.Width+BoardManager.Height).Where(e=>w.ContainsPath(e.Unit.CurrentCell.X,e.Unit.CurrentCell.Y)).OrderBy(e=>Math.Abs(e.Unit.CurrentCell.Y-a.Unit.CurrentCell.Y)).ThenBy(e=>e.Unit.UnitId,StringComparer.Ordinal).FirstOrDefault();}
  void ReleaseTamarWave(ActorClock a){
   var target=TamarWaveTarget(a);if(target==null)return;
   var wave=TamarWave(a);var side=a.Unit.Side;var origin=a.Unit.CurrentCell;var visited=new HashSet<BattleUnit>();
   float damage=V(a,TamarTide,"damage",7)+(EronyaHasTrick(a,1)?V(a,TamarDamage,"extraDamage",7):0);
   EronyaQueueWave(a,target,wave,(from,to)=>{
    foreach(var other in EronyaOrder(actors,origin)){
     if(!EronyaValidActor(other)||other.Unit.Side==side||other.Unit.IsFlying||other.Unit.IsProtectedDuringJump||IsInvisible(other.Unit))continue;
     var c=other.Unit.CurrentCell;if(!wave.ContainsSweep(c.X,c.Y,from,to)||!visited.Add(other.Unit))continue;
     var hit=EronyaDealDamage(a,other,damage,TamarTide);
     if(hit.Landed){TamarPush(other,wave.Forward,Math.Max(0,(int)Math.Round(V(a,TamarTide,"push",1))),V(a,TamarTide,"pushTravelSeconds",.3f));
      if(EronyaHasTrick(a,2))EronyaApplyStatus(a,other,EronyaStatusKind.Slow,TamarSlow,V(a,TamarSlow,"slowPercent",25)/100,EffectDurationTicks(V(a,TamarSlow,"duration",2)));
     }
    }
   },TamarTide);
  }
  void TamarPush(ActorClock target,int forward,int count,float travelSeconds=.3f){
   if(!EronyaValidActor(target)||count<=0||RuleBlocks(target,RuleEffectId.Push)||target.Unit.IsFlying)return;
   // A released crest carries every target along its frozen travel axis, never radially.
   var from=target.Unit.CurrentCell;var to=from;int step=forward<0?-1:1;
   for(int i=0;i<count;i++){var next=board.GetCell(to.X,to.Y+step);if(!EronyaIsFree(next))break;to=next;}
   if(to!=from)EronyaReposition(target,to,true,CombatDisplacementKind.ForcedPush,AbilityTiming.Ticks(travelSeconds));
  }
 }
}
