using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
namespace MonsterPouch.Gameplay.Match {
 public sealed partial class CombatSimulation {
  sealed class ConfusionOwner{public ActorClock Target;public int Version;public RuleStatus Status;}
  readonly Dictionary<ActorClock,ConfusionOwner> confusionOwners=new Dictionary<ActorClock,ConfusionOwner>();
  readonly Dictionary<ActorClock,float> ruleReviveFractions=new Dictionary<ActorClock,float>();
  bool AcceptRuleConfusion(ActorClock source,ActorClock target,int until){
   if(!EronyaValidActor(target)||source?.Unit==null||source.Unit.Side==target.Unit.Side&&!confusionOwners.ContainsKey(target))return false;
   if(confusionOwners.TryGetValue(target,out var old)&&old.Version==target.Unit.CombatResetVersion&&RuleLive(old.Status)&&old.Status.Until>=until)return false;
   foreach(var prior in ruleStatuses.Where(s=>s.Target==target&&s.Id==RuleEffectId.Confusion).ToArray())ruleStatuses.Remove(prior);
   target.Unit.SetTemporaryCombatSide(source.Unit.Side);InterruptAttack(target);CancelMovementStep(target);board.CancelReservation(target.Unit);target.LockedTarget=null;
   var state=EronyaState(target);if(state.Cast.Preparing&&state.Mana!=null){state.Cast.LostTarget(state.Mana,tick);state.Plan=null;EronyaSyncMana(target);}
   foreach(var actor in actors)if(actor.LockedTarget==target.Unit&&actor.Unit.Side==target.Unit.Side){actor.LockedTarget=null;InterruptAttack(actor);}
   return true;
  }
  void TrackRuleConfusion(ActorClock target,RuleStatus status){confusionOwners[target]=new ConfusionOwner{Target=target,Version=target.Unit.CombatResetVersion,Status=status};}
  void TickRuleConfusion(){foreach(var pair in confusionOwners.ToArray()){var owner=pair.Value;if(owner.Target.Unit==null||owner.Version!=owner.Target.Unit.CombatResetVersion||!ruleStatuses.Contains(owner.Status)||!RuleLive(owner.Status)){RestoreRuleConfusion(owner.Target);}}}
  void RestoreRuleConfusion(ActorClock a){if(a?.Unit!=null){a.Unit.RestoreCombatSide();a.LockedTarget=null;InterruptAttack(a);}confusionOwners.Remove(a);}
  void ClearTemporaryAllyEffects(){foreach(var actor in confusionOwners.Keys.ToArray())RestoreRuleConfusion(actor);confusionOwners.Clear();ruleReviveFractions.Clear();}
  bool TryBeginRuleRevival(ActorClock actor){
   var totem=ruleStatuses.Where(s=>s.Target==actor&&s.Id==RuleEffectId.Totem&&s.Version==actor.Unit.CombatResetVersion&&s.Until>tick).OrderByDescending(s=>s.Amount).ThenByDescending(s=>s.Until).FirstOrDefault();if(totem==null)return false;
   ruleStatuses.RemoveAll(s=>s.Target==actor&&s.Id==RuleEffectId.Totem);ruleReviveFractions[actor]=Math.Max(.000001f,Math.Min(1,totem.Amount/100f));
   int duration=Math.Max(1,ToTicks(Math.Max(0,totem.Secondary)));actor.ReviveDueTick=tick+duration;actor.Unit.BeginReviving();board.CancelReservation(actor.Unit);lastChangeTick=tick;Reviving?.Invoke(actor.Unit,duration*TickDuration);return true;
  }
  float ConsumeRuleRevivalFraction(ActorClock actor,float fallback){if(!ruleReviveFractions.TryGetValue(actor,out var health))return fallback;ruleReviveFractions.Remove(actor);return health;}
 }
}
