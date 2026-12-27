using System;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        bool CanHymalReach(ActorClock source,BattleUnit target)=>source?.Unit?.CurrentCell!=null&&target!=null&&target.IsAlive&&!target.IsFlying&&
            !target.IsProtectedDuringJump&&!IsInvisible(target)&&CombatTargetSelector.IsValidBoardPlacement(board,target)&&
            Distance(source.Unit.CurrentCell,target.CurrentCell)<=N(source,HymalReworkDefinition.Main,"range",10);
        void ApplyHymalSuperEffects(ActorClock source,ActorClock target)
        {
            if(source?.Unit==null||!source.Unit.IsAlive||source.Unit.CurrentCell==null||target?.Unit==null||!target.Unit.IsAlive||target.Unit.IsProtectedDuringJump)return;
            var origin=source.Unit.CurrentCell;
            if(Has(source,HymalReworkDefinition.Weakness))ApplyRulePayload(source,target,new EffectPayload{Effect=RuleEffectId.WeaknessPercent,Amount=V(source,HymalReworkDefinition.Weakness,"reduction",50),DurationSeconds=V(source,HymalReworkDefinition.Weakness,"duration",3),Stacking=EffectStacking.RefreshStrongest,MaxStacks=1},"hymal-personal-weakness");
            if(Has(source,HymalReworkDefinition.Focus))
            {
                var cells=ResolveAbilityArea(source,HymalReworkDefinition.Focus,origin,Array.Empty<BoardCell>());
                foreach(var ally in actors.Where(a=>a.Unit!=null&&a.Unit.IsAlive&&!a.Unit.IsProtectedDuringJump&&a.Unit.Side==source.Unit.Side&&cells.Contains(a.Unit.CurrentCell)&&!RuleBlocks(a,RuleEffectId.Focus)))
                {ally.FocusTarget=target.Unit;ally.FocusTargetVersion=target.Unit.CombatResetVersion;ally.FocusUntil=tick+FrenzyDuration(RuleEffectId.Focus, EffectDurationTicks(V(source,HymalReworkDefinition.Focus,"duration",3)));SetTarget(ally,target.Unit);RecordOverheadOrigin(ally,RuleEffectId.Focus,ally.FocusUntil);}
            }
            var destination=ResolvePullDestination(target.Unit.CurrentCell,origin);
            bool canPull=!target.Unit.IsFlying&&!RuleBlocks(target,RuleEffectId.Pull)&&target.RootUntil<=tick&&destination!=null&&(destination==target.Unit.CurrentCell||Free(destination));
            bool moving=canPull&&destination!=target.Unit.CurrentCell;
            bool pulled=canPull&&StartHookPull(source,target,destination);
            if(pulled&&moving)CreditWhelpEnergy(source,N(source,HymalReworkDefinition.Main,"recharge",2));
            if(!pulled)Stun(target,EffectDurationTicks(HymalStunSeconds(source)));
            if(Has(source,HymalReworkDefinition.Backstep))TryHymayRetreat(source,N(source,HymalReworkDefinition.Backstep,"distance",5));
        }
        float HymalStunSeconds(ActorClock source)=>Has(source,HymalReworkDefinition.Backstep)?V(source,HymalReworkDefinition.Backstep,"stunDuration",3):V(source,HymalReworkDefinition.Main,"stunDuration",1);
        void ExpireHymalFocus()
        {
            foreach(var actor in actors)
                if(actor.FocusTarget!=null&&(actor.FocusUntil>0&&(tick>=actor.FocusUntil||actor.FocusTarget.CombatResetVersion!=actor.FocusTargetVersion)||!actor.FocusTarget.IsAlive))
                {if(actor.LockedTarget==actor.FocusTarget)actor.LockedTarget=null;actor.FocusTarget=null;actor.FocusUntil=0;}
        }
    }
}
