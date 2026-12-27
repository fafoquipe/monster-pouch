using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        sealed class BaltrikChase {public int Version,Next,Stacks;public BattleUnit Target;}
        readonly Dictionary<ActorClock,BaltrikChase> baltrikChases=new Dictionary<ActorClock,BaltrikChase>();
        void BeginWhelpFieldCore()
        {
            baltrikChases.Clear();
            foreach(var actor in actors) {
                if(Has(actor,"blotun-moonken-generation"))actor.NextIncome=tick+BlotunIncomeTicks(actor);
                if(Has(actor,"baltrik-opening-rage"))
                    PrepareOpeningFlash(actor,"baltrik-opening-rage",() => {
                        ApplyRulePayload(actor,actor,new EffectPayload{Effect=RuleEffectId.Enrage,Amount=V(actor,"baltrik-opening-rage","attackSpeed",0),SecondaryAmount=V(actor,"baltrik-opening-rage","moveSpeed",15),DurationSeconds=V(actor,"baltrik-opening-rage","duration",2)},"baltrik-opening-rage");
                        AbilityUsed?.Invoke(actor.Unit,"baltrik-opening-rage");
                    });
                if(Has(actor,"baltrik-opening-shield"))
                    PrepareOpeningFlash(actor,"baltrik-opening-shield",() => {
                        ApplyReduction(actor,V(actor,"baltrik-opening-shield","reduction",50)/100f,tick+EffectDurationTicks(V(actor,"baltrik-opening-shield","duration",5)),"opening-guard");
                        AbilityUsed?.Invoke(actor.Unit,"baltrik-opening-shield");
                    });
            }
            foreach(var actor in actors)if(Has(actor,"baltrik-stunning-headbutt"))TrackBaltrikPrey(actor);
        }
        int BlotunIncomeTicks(ActorClock actor)=>Math.Max(1,ToTicks(Math.Max(TickDuration,V(actor,"blotun-moonken-generation","interval",15)-(Has(actor,"blotun-faster-income")?V(actor,"blotun-faster-income","intervalReduction",5):0))));
        void TickWhelpFieldCore()
        {
            foreach(var actor in actors.ToArray()) {
                if(actor.Unit==null||!actor.Unit.IsAlive)continue;
                if(Has(actor,"akryn-emergency-veil")&&!actor.StealthUsed&&actor.Unit.PreciseHealth<=(decimal)(actor.Unit.BaseStats.MaxHealth*V(actor,"akryn-emergency-veil","threshold",50)/100f)) {
                    actor.StealthUsed=true;actor.StealthUntil=Math.Max(actor.StealthUntil,tick+FrenzyDuration(RuleEffectId.Invisible, EffectDurationTicks(V(actor,"akryn-emergency-veil","duration",3))));actor.Unit.IsInvisible=actor.StealthUntil>tick;
                    foreach(var enemy in actors)if(enemy.LockedTarget==actor.Unit)enemy.LockedTarget=null;
                }
                if(Has(actor,"blotun-moonken-generation")&&tick>=actor.NextIncome) {
                    int coins=Math.Max(0,Mathf.RoundToInt(V(actor,"blotun-moonken-generation","coins",1)));CurrencyEarned?.Invoke(actor.Unit.Side,coins);MoonkensProduced?.Invoke(actor.Unit,coins);
                    actor.NextIncome=tick+BlotunIncomeTicks(actor);
                    if(Has(actor,"blotun-vanishing-escape"))BlotunFieldEscape(actor);else InterruptAttack(actor);
                    ReserveAbilityMotion(actor,"blotun-moonken-generation");ReserveSuperRecovery(actor);actor.EnergySuperUntil=Math.Max(actor.EnergySuperUntil,actor.StealthUntil);actor.Unit.SetState(UnitState.Attacking);AbilityUsed?.Invoke(actor.Unit,"blotun-moonken-generation");
                }
                if(Has(actor,"baltrik-stunning-headbutt"))TrackBaltrikPrey(actor);
            }
        }
        void TrackBaltrikPrey(ActorClock actor)
        {
            var forced=GetTauntTarget(actor)??(actor.FocusTarget!=null&&actor.FocusTarget.IsAlive?actor.FocusTarget:null);var selected=forced??CombatTargetSelector.SelectTarget(board,actor.Unit,Enemies(actor)).Target;
            if(selected!=actor.LockedTarget) {
                if(selected!=null){SetTarget(actor,selected);RedirectBaltrikPreparingAttack(actor,selected);}else actor.LockedTarget=null;
            }
            if(!Has(actor,"baltrik-haste-chase"))return;
            if(!baltrikChases.TryGetValue(actor,out var state)||state.Version!=actor.Unit.CombatResetVersion)baltrikChases[actor]=state=new BaltrikChase{Version=actor.Unit.CombatResetVersion,Next=tick};
            int interval=Math.Max(1,ToTicks(V(actor,"baltrik-haste-chase","interval",.5f)));
            if(selected==null||CanReach(actor,selected)){state.Stacks=0;state.Next=tick+interval;state.Target=selected;return;}
            if(state.Target!=selected){state.Target=selected;state.Stacks=0;state.Next=tick+interval;}
            if(tick>=state.Next){state.Stacks++;state.Next=tick+interval;}
        }
        void RedirectBaltrikPreparingAttack(ActorClock actor,BattleUnit target)
        {
            if(!CanReach(actor,target)){RedirectPreparingAttack(actor,target,true);return;}
            // Keep elapsed preparation, damage, energy and release time. The release
            // tick is still uncommitted until validation; never create a second hit.
            foreach(var impact in pending)
                if(impact.Source==actor&&!impact.Secondary&&!impact.RangeValidated&&impact.ReleaseTick>=tick)
                {impact.Target=target;impact.TargetResetVersion=target.CombatResetVersion;}
        }
        float BaltrikChaseMoveBonus(ActorClock actor)=>baltrikChases.TryGetValue(actor,out var s)&&s.Version==actor.Unit.CombatResetVersion&&s.Target!=null&&!CanReach(actor,s.Target)?s.Stacks*V(actor,"baltrik-haste-chase","moveSpeed",20)/100f:0;
        void BlotunFieldEscape(ActorClock actor)
        {
            actor.StealthUntil=Math.Max(actor.StealthUntil,tick+FrenzyDuration(RuleEffectId.Invisible, EffectDurationTicks(V(actor,"blotun-vanishing-escape","duration",1))));actor.Unit.IsInvisible=actor.StealthUntil>tick;InterruptAttack(actor);
            actor.NextMove=Math.Max(actor.NextMove,actor.StealthUntil);actor.NextAttack=Math.Max(actor.NextAttack,actor.StealthUntil);
            foreach(var enemy in actors)if(enemy.LockedTarget==actor.Unit)enemy.LockedTarget=null;
            var origin=actor.Unit.CurrentCell;if(origin==null)return;
            var choices=ResolveAbilityArea(actor,"blotun-vanishing-escape",origin,AreaCells(origin,Mathf.Max(0,(int)V(actor,"blotun-vanishing-escape","width",3)/2))).Where(c=>c!=origin&&Free(c)).ToArray();if(choices.Length==0)return;
            var destination=choices[combatRandom.Next(choices.Length)];if(!board.TryRepositionUnit(actor.Unit,destination))return;
            CancelMovementStep(actor);actor.LastCell=destination;lastChangeTick=tick;Teleported?.Invoke(actor.Unit,origin,destination);
        }
        void FinishWhelpFieldRewards()
        {
            foreach(var actor in actors)if(actor.Unit!=null&&actor.Unit.IsAlive&&Has(actor,"blotun-coin-heist"))CurrencyStolen?.Invoke(actor.Unit.Side,Math.Max(0,Mathf.RoundToInt(V(actor,"blotun-coin-heist","coins",1))));
        }
        void ApplyWhelpFieldHit(PendingImpact impact,ActorClock defender)
        {
            var source=impact.Source;
            float drain=impact.Super||source.Unit.BaseStats.BasicEffectsAuthored?0:impact.Effect=="akryn-draining-spin"?V(source,"akryn-draining-spin","energyDrain",10):source.Unit.BaseStats.BasicEnergyDrain;
            if(drain>0) {
                var mana=EronyaState(defender).Mana;decimal before=mana?.Value??(decimal)defender.Unit.Energy;EronyaDrainMana(defender,drain);decimal after=mana?.Value??(decimal)defender.Unit.Energy;
                if(before>after&&Has(source,"akryn-vital-drain"))Heal(source,Math.Max(0,Mathf.RoundToInt(V(source,"akryn-vital-drain","heal",10))));
            }
            if(!impact.Super&&!source.Unit.BaseStats.BasicEffectsAuthored&&source.Unit.BaseStats.BasicDisarmDuration>0)ApplyBasicDisarm(source,defender,source.Unit.BaseStats.BasicDisarmDuration);
            if(impact.Effect=="atori-super"&&Has(source,"baltrik-stunning-headbutt")) {
                int before=defender.StunUntil;Stun(defender,EffectDurationTicks(V(source,"baltrik-stunning-headbutt","stunDuration",2)));
                if(defender.StunUntil>before)EronyaAddMana(source,V(source,"baltrik-stunning-headbutt","energyPerTarget",1));
            }
        }
        void ApplyBasicDisarm(ActorClock source,ActorClock target,float seconds)
        {
            if(seconds<=0||RuleBlocks(target,RuleEffectId.Disarm))return;
            int duration = FrenzyDuration(RuleEffectId.Disarm, EffectDurationTicks(seconds));
            if (duration <= 0) return;
            EronyaSetAttackBlocked(target,Id(source)+"-basic-disarm",tick+duration);
            bool cancelled=pending.RemoveAll(p=>p.Source==target&&!p.Super&&p.ReleaseTick>tick)>0;
            if(cancelled){CancelEronyaBasicMotion(target);target.Unit.InterruptAttack();AttackReset?.Invoke(target.Unit);}
        }
    }
}
