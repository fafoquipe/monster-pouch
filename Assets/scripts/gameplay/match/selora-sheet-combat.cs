using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match {
 public sealed partial class CombatSimulation {
  sealed class SeloraClock {public int Version,VeilTriggers;public bool VeilArmed=true,StormActive;public float Refund;public readonly HashSet<BattleUnit> Recharged=new HashSet<BattleUnit>();}
  readonly Dictionary<ActorClock,SeloraClock> seloraClocks=new Dictionary<ActorClock,SeloraClock>();
  bool seloraImpactHook;
  bool CurrentSelora(ActorClock a)=>a?.Unit!=null&&Id(a)=="sepora"&&Has(a,"sepora-storm");
  SeloraClock SeloraState(ActorClock a){if(!seloraClocks.TryGetValue(a,out var s)||s.Version!=a.Unit.CombatResetVersion)seloraClocks[a]=s=new SeloraClock{Version=a.Unit.CombatResetVersion};return s;}
  void BeginSeloraCombat(){if(seloraImpactHook)Impacted-=SeloraStormImpact;seloraClocks.Clear();seloraImpactHook=true;Impacted+=SeloraStormImpact;}
  void ClearSeloraCombat(){if(seloraImpactHook)Impacted-=SeloraStormImpact;seloraImpactHook=false;seloraClocks.Clear();}
  int SeloraBasicTargets(ActorClock a)=>Math.Max(0,1+(Has(a,"sepora-multishot")?N(a,"sepora-multishot","targets",2):0));
  List<BattleUnit> SeloraStormTargets(ActorClock a){
   var origin=a.Unit.CurrentCell;if(origin==null)return new List<BattleUnit>();int range=Math.Max(0,N(a,"sepora-storm","range",6));
   var cells=new HashSet<BoardCell>(ResolveAbilityArea(a,"sepora-storm",origin,board.GetAllCells().Where(c=>Math.Abs(c.X-origin.X)+Math.Abs(c.Y-origin.Y)<=range),emitEffect:false));
   return Enemies(a,true).Where(e=>cells.Contains(e.CurrentCell)).ToList();
  }
  int SeloraStormDamage(ActorClock a){
   float authored=V(a,Has(a,"sepora-multishot")?"sepora-multishot":"sepora-storm","damageOverride",Has(a,"sepora-multishot")?3:5);
   float external=a.ExternalDamageUntil>tick?a.ExternalDamageMultiplier-1:0;
   return Math.Max(0,Mathf.RoundToInt((float)RuleDamageForScope(a,(decimal)Math.Max(0,authored),a.DamageBonus+(a.ExternalDamageUntil>tick?a.ExternalDamageBonus:0),(decimal)(a.DamageMultiplier+external),EffectDamageScope.Super)));
  }
  void StartSeloraStorm(ActorClock a){var s=SeloraState(a);s.StormActive=true;s.Refund=0;s.Recharged.Clear();}
  void FinishSeloraStorm(ActorClock a){var s=SeloraState(a);a.Unit.ClearEnergy();if(s.StormActive){s.StormActive=false;EronyaAddMana(a,s.Refund);}s.Refund=0;s.Recharged.Clear();}
  void SeloraStormImpact(BattleUnit source,BattleUnit target,int damage){
   var a=source==null?null:Clock(source);var shot=CurrentImpactPresentation;
   if(!CurrentSelora(a)||!source.IsAlive||damage<=0||shot==null||!shot.IsAbility||!seloraClocks.TryGetValue(a,out var s)||!s.StormActive||!s.Recharged.Add(target))return;
   s.Refund+=Math.Max(0,V(a,"sepora-storm","rechargePerTarget",1));
  }
  bool QueueSeloraStorm(ActorClock a,BattleUnit primary=null){
   var targets=SeloraStormTargets(a);if(targets.Count==0)return false;
   if(primary==null)primary=a.LockedTarget;if(primary!=null&&targets.Remove(primary))targets.Insert(0,primary);
   int count=Math.Max(0,N(a,"sepora-storm","targets",3)+(Has(a,"sepora-multishot")?N(a,"sepora-multishot","superTargets",5):0));int damage=SeloraStormDamage(a);
   foreach(var target in targets.Take(count)){
    pending.Add(new PendingImpact{Source=a,Target=target,Damage=damage,Effect="sepora",Super=true,Projectile=false,RequiresRange=false,ReleaseTick=tick,DueTick=tick,SourceResetVersion=a.Unit.CombatResetVersion,TargetResetVersion=target.CombatResetVersion});
    PublishAttackPresentation(a,target,"sepora-storm",true,0);
   }
   return true;
  }
  void TriggerSeloraVeil(ActorClock a){
   if(!CurrentSelora(a)||!Has(a,"sepora-stealth")||!a.Unit.IsAlive||a.Unit.CurrentCell==null)return;
   var s=SeloraState(a);decimal threshold=a.Unit.BaseStats.MaxHealth*(decimal)V(a,"sepora-stealth","threshold",50)/100m;
   if(a.Unit.PreciseHealth>threshold){s.VeilArmed=true;return;}
   int limit=Math.Max(0,N(a,"sepora-stealth","maxTriggers",1));if(!s.VeilArmed||limit>0&&s.VeilTriggers>=limit)return;s.VeilArmed=false;s.VeilTriggers++;a.StealthUsed=true;
   int duration=EffectDurationTicks(V(a,"sepora-stealth","duration",4));if(duration<=0)return;
   var cells=new HashSet<BoardCell>(ResolveAbilityArea(a,"sepora-stealth",a.Unit.CurrentCell,AreaCells(a.Unit.CurrentCell,Math.Max(0,N(a,"sepora-stealth","width",3)/2)),emitEffect:false));
   var allies=actors.Where(other=>other.Unit!=null&&other.Unit.IsAlive&&!other.Unit.IsReviving&&!other.Unit.IsProtectedDuringJump&&other.Unit.Side==a.Unit.Side&&cells.Contains(other.Unit.CurrentCell)).ToArray();
   foreach(var ally in allies){ally.StealthUntil=statusRules.Apply("stealth",tick,ally.StealthUntil,FrenzyDuration(RuleEffectId.Invisible, duration));ally.Unit.IsInvisible=true;foreach(var enemy in actors)if(enemy.LockedTarget==ally.Unit)enemy.LockedTarget=null;}
   var boosted=V(a,"sepora-stealth","bonusToAllies",0)>0?allies:new[]{a};
   foreach(var ally in boosted)ApplyDamageBoost(ally,0,1+Math.Max(0,V(a,"sepora-stealth","damagePercent",25))/100f,tick+duration);
   AbilityUsed?.Invoke(a.Unit,"sepora-stealth");AreaEffect?.Invoke(a.Unit,"sepora-stealth",cells.ToArray());
  }
 }
}
