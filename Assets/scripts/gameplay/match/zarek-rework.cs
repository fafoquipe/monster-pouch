using System;
using System.Linq;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        // Rule-effect damage grants notify every event, including multiple grants in a tick.
        partial void NotifyZarekDamageGain(ActorClock actor)
        {
            if(Id(actor)!="jabalinero"||!EronyaHasTrick(actor,1))return;
            var state=EronyaAquarionStateFor(actor);
            state.ZarekSpeed+=Math.Max(0,V(actor,"zarek-reactive-rage","attackSpeed",15))/100f;
            state.ZarekLastDamage=EronyaRawBasicDamage(actor);
        }
        private float ZarekAttackSpeed(ActorClock actor)=>Id(actor)=="jabalinero"?EronyaAquarionStateFor(actor).ZarekSpeed:0;
        private void TickZarekDamageGains(ActorClock actor)
        {
            if(Id(actor)!="jabalinero")return;
            var state=EronyaAquarionStateFor(actor);decimal damage=EronyaRawBasicDamage(actor);
            if(damage>state.ZarekLastDamage)NotifyZarekDamageGain(actor);
            state.ZarekLastDamage=damage;
        }
        private void QueueZarekAttack(ActorClock actor,MonsterPouch.Gameplay.Units.BattleUnit primary,int damage)
        {
            int extra=EronyaHasTrick(actor,0)?Math.Max(0,(int)Math.Round(V(actor,"zarek-twin-javelins","projectiles",1))):0;
            var others=actors.Where(a=>a!=actor&&a.Unit!=primary&&EronyaValidActor(a)&&a.Unit.Side!=actor.Unit.Side&&
                !IsInvisible(a.Unit)&&CombatTargetSelector.SelectTarget(board,actor.Unit,new[]{a.Unit}).Status==CombatTargetSelectionStatus.ReadyToAttack)
                .OrderByDescending(a=>EronyaDistance(actor.Unit.CurrentCell,a.Unit.CurrentCell)).ThenBy(EronyaTeamSlot).ThenBy(a=>a.Unit.UnitId,StringComparer.Ordinal).Take(extra);
            QueueImpact(actor,primary,damage,"jabalinero");
            foreach(var other in others)QueueImpact(actor,other.Unit,damage,"jabalinero",secondary:true);
        }
        private void ApplyZarekSlow(ActorClock source,ActorClock target)
        {
            float percent=source.Unit.BaseStats.BasicSlowPercent,duration=source.Unit.BaseStats.BasicSlowDuration;
            if(percent>0&&duration>0)EronyaApplyStatus(source,target,EronyaStatusKind.Slow,"zarek-javelin-slow",percent/100f,EffectDurationTicks(duration));
        }
    }
}
