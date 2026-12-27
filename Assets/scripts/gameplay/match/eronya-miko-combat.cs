using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        sealed class MikoState
        {
            public int Version,NextStrike,LastStrike,JumpUntil,Bonus,MeleeContactAt;
            public bool FirstContact,DismountPending;
            public int LaunchAt,TargetGeneration,AttackGeneration;
            public ActorClock Host,Previous;
        }
        readonly Dictionary<ActorClock,MikoState> mikoStates=new Dictionary<ActorClock,MikoState>();
        public BattleUnit MikoHost(BattleUnit unit) => unit!=null&&unit.IsAlive&&
            unit.HasValidMikoAttachment(board)?unit.MikoHost:null;
        public int MikoChainBonus(BattleUnit unit) => unit!=null&&Clock(unit) is ActorClock actor&&mikoStates.TryGetValue(actor,out var state)&&
            state.Version==unit.CombatResetVersion?state.Bonus:0;

        // The destination is reserved at takeoff. That reservation alone is not
        // melee contact. The clock is independent of the first palm strike: a
        // stun can cancel the strike without bringing the rider down sooner.
        bool MikoBetweenCells(BattleUnit target)
        {
            if(target.BaseStats.DefinitionId!=MikoDefinition.Id)return false;
            var rider=Clock(target);
            return rider!=null&&mikoStates.TryGetValue(rider,out var state)&&
                state.Version==target.CombatResetVersion&&tick<state.MeleeContactAt;
        }
        void BindMiko(ActorClock actor)
        {
            var state=new MikoState{Version=actor.Unit.CombatResetVersion};mikoStates[actor]=state;
            EronyaState(actor).Module=new EronyaModuleCallbacks {
                Killed=(victim,hit)=>MikoKilled(actor,victim,hit),
                Died=()=>EndMiko(actor), End=()=>EndMiko(actor),
                Interrupt=reason=> {
                    CancelMikoWindup(actor.Unit,state);
                    if(reason==EronyaInterruptReason.Reset||reason==EronyaInterruptReason.Death||reason==EronyaInterruptReason.End)
                        EndMiko(actor);
                    else {state.Bonus=0;state.FirstContact=false;state.JumpUntil=0;
                        state.NextStrike=Math.Max(state.NextStrike,tick+MikoInterval(actor,false));}
                },
                Clear=()=>mikoStates.Clear()
            };
        }
        int MikoInterval(ActorClock actor,bool chain) => Math.Max(1,ToTicks(
            (chain?V(actor,MikoDefinition.Grip,"chainInterval",.5f):actor.Unit.BaseStats.AttackInterval)/AttackSpeed(actor)));
        int MikoRange(ActorClock actor) => Math.Max(1,(int)Math.Round(EronyaHasTrick(actor,0)?
            V(actor,MikoDefinition.Reach,"chainRange",2):V(actor,MikoDefinition.Grip,"chainRange",1)));
        bool MikoMountable(ActorClock actor,ActorClock target) => target!=null&&target!=actor&&EronyaValidActor(target)&&
            target.Unit.Side!=actor.Unit.Side&&!IsInvisible(target.Unit)&&!target.Unit.IsMikoAttached&&
            !target.Unit.IsFlying&&!target.Unit.IsUnderground;
        ActorClock MikoNext(ActorClock actor,MikoState state)
        {
            // Only a relay gains extra reach. The first grab always needs
            // contact, including when Miko returns to the ground after a KO.
            var center=state.Host==null?actor.Unit.CurrentCell:state.Host.Unit.CurrentCell;
            if(center==null)return null;
            int range=state.Host==null?1:MikoRange(actor);
            ActorClock best=null;
            // Compare remaining HP before any positional preference. Compare
            // decimals directly, so even a fractional health lead is respected.
            for(int i=0;i<actors.Count;i++)
            {
                var candidate=actors[i];
                if(candidate==state.Host||candidate==actor||candidate.Unit==null||
                   candidate.Unit.Side==actor.Unit.Side||Distance(center,candidate.Unit.CurrentCell)>range||
                   !MikoMountable(actor,candidate))continue;
                if(best==null){best=candidate;continue;}
                int compare=EronyaHealth(candidate).CompareTo(EronyaHealth(best));
                if(compare==0 && state.Host!=null)compare=(candidate==state.Previous).CompareTo(best==state.Previous);
                if(compare==0)compare=EronyaDistance(center,candidate.Unit.CurrentCell).CompareTo(EronyaDistance(center,best.Unit.CurrentCell));
                if(compare==0)compare=EronyaTeamSlot(candidate).CompareTo(EronyaTeamSlot(best));
                if(compare==0)compare=string.CompareOrdinal(candidate.Unit.UnitId,best.Unit.UnitId);
                if(compare<0)best=candidate;
            }
            return best;
        }
        static void CancelMikoWindup(BattleUnit unit,MikoState state)
        {
            state.LaunchAt=state.TargetGeneration=state.AttackGeneration=0;
            if(unit==null)return;
            unit.MikoGroundTarget=null;
            unit.MikoWindupSeconds=0;
        }
        bool MikoGroundReady(ActorClock actor,MikoState state,ActorClock target)
        {
            var unit=actor.Unit;
            if(unit.MikoGroundTarget!=target.Unit||state.LaunchAt==0)
            {
                int delay=Math.Max(0,ToTicks(unit.BaseStats.AttackWindup/AttackSpeed(actor)));
                state.LaunchAt=tick+delay;
                state.TargetGeneration=target.Unit.CombatResetVersion;
                state.AttackGeneration=unit.AttackResetVersion;
                SetTarget(actor,target.Unit);
                unit.MikoGroundTarget=target.Unit;
                unit.MikoWindupSeconds=delay*TickDuration;
                unit.SetState(UnitState.Attacking);
            }
            if(tick<state.LaunchAt)return false;
            CancelMikoWindup(unit,state);
            return true;
        }
        void TickMikoAttachments()
        {
            if(mikoStates.Count==0)return;
            foreach(var pair in mikoStates)
            {
                var actor=pair.Key;var state=pair.Value;var unit=actor.Unit;
                if(unit==null)continue;
                if(state.Host==null)
                {
                    // The first strike prepares on the original cell. Losing the
                    // target, crowd control or an interrupted attack cancels it.
                    if(state.LaunchAt!=0)
                    {
                        var target=unit.MikoGroundTarget;
                        if(target==null||!unit.IsAlive||!unit.isActiveAndEnabled||unit.IsReviving||
                            state.Version!=unit.CombatResetVersion||state.AttackGeneration!=unit.AttackResetVersion||
                            state.TargetGeneration!=target.CombatResetVersion||unit.HasMikoRider||
                            unit.IsStunned||actor.StunUntil>tick||unit.IsRooted||actor.RootUntil>tick||
                            unit.IsBeingPulled||unit.IsBeingPushed||unit.IsFlying||unit.IsUnderground||
                            FullMovementSlow(actor)||IsTravelling(actor)||EronyaState(actor).AttackBlocked.Active(tick)||
                            !MikoMountable(actor,Clock(target))||Distance(unit.CurrentCell,target.CurrentCell)!=1)
                            CancelMikoWindup(unit,state);
                    }
                    continue;
                }
                unit.MikoPalmReady=false;
                if(actor.StunUntil>tick||unit.IsStunned||unit.IsBeingPulled||unit.IsBeingPushed||unit.IsRooted||
                    actor.RootUntil>tick||IsInvisible(unit)||EronyaState(actor).AttackBlocked.Active(tick))
                    state.Bonus=0;
                if(state.DismountPending||state.Version!=unit.CombatResetVersion||!unit.IsAlive||
                    !unit.isActiveAndEnabled||!unit.HasValidMikoAttachment(board)||
                    !MikoMountable(actor,state.Host)||unit.IsFlying||unit.IsUnderground)
                    DismountMiko(actor,state,false);
            }
        }
        bool ActMiko(ActorClock actor)
        {
            if(Id(actor)!=MikoDefinition.Id)return false;
            if(!mikoStates.TryGetValue(actor,out var state))return true;
            var unit=actor.Unit;
            if(state.DismountPending){DismountMiko(actor,state,false);return true;}
            if(state.Host==null)
            {
                // Normal AI/pathfinding supplies the first target and approach. No star changes this gate.
                var action=EronyaSelectBasicAction(actor);
                if(action.Status!=CombatTargetSelectionStatus.ReadyToAttack)
                {CancelMikoWindup(unit,state);return false;}
                var target=Clock(action.Target);
                // The regular approach, target reaction, taunt, focus and
                // attack commitments still gate a ground attack. Pick once at
                // the start of anticipation and finish the chosen animation.
                if(GetTauntTarget(actor)==null &&
                    !(documentedCombat&&actor.FocusTarget!=null&&actor.FocusTarget==actor.LockedTarget&&CanKeepTarget(actor)) &&
                    !HasCommittedBasicAttackTarget(actor))
                    target=unit.MikoGroundTarget!=null?Clock(unit.MikoGroundTarget):MikoNext(actor,state);
                if(!MikoMountable(actor,target)||unit.HasMikoRider)
                {CancelMikoWindup(unit,state);return false;}
                if(tick<actor.NextAttack||actor.RootUntil>tick||unit.IsRooted||FullMovementSlow(actor))
                {CancelMikoWindup(unit,state);return true;}
                if(Distance(unit.CurrentCell,target.Unit.CurrentCell)!=1)
                {CancelMikoWindup(unit,state);return false;}
                if(MikoGroundReady(actor,state,target))BeginMikoGrip(actor,state,target,true);
                return true;
            }
            if(!unit.HasValidMikoAttachment(board)){DismountMiko(actor,state,false);return true;}
            if(state.FirstContact)
            {
                if(tick>=state.JumpUntil&&tick>=state.NextStrike){state.FirstContact=false;StrikeMiko(actor,state);}
                return true;
            }
            var forced=GetTauntTarget(actor);
            if(forced!=null&&forced!=state.Host.Unit){DismountMiko(actor,state,false);return true;}
            var next=MikoNext(actor,state);
            bool rooted=actor.RootUntil>tick||unit.IsRooted||FullMovementSlow(actor);
            bool canChain=next!=null&&!rooted&&forced==null&&!IsInvisible(unit);
            if(!canChain)state.Bonus=0;
            int interval=MikoInterval(actor,canChain);
            int lead=canChain?Math.Min(interval-1,AbilityTiming.Ticks(V(actor,MikoDefinition.Grip,"jumpDuration",.2f))):0;
            if(tick<state.LastStrike+interval-lead)
            {
                unit.MikoPalmReady=!canChain&&tick>=state.LastStrike+interval-2;
                return true;
            }
            if(canChain)
            {
                int bonus=EronyaHasTrick(actor,1)?Math.Max(0,(int)Math.Round(V(actor,MikoDefinition.Momentum,"damagePerJump",1))):0;
                state.Bonus=Math.Min(Math.Max(0,(int)Math.Round(V(actor,MikoDefinition.Momentum,"maxBonus",6))),state.Bonus+bonus);
                // The cadence includes the visual jump; damage only occurs once at its arrival.
                if(!BeginMikoGrip(actor,state,next,false))return true;
                state.JumpUntil=state.NextStrike=tick+lead;
                if(lead==0){state.FirstContact=false;StrikeMiko(actor,state);}
                return true;
            }
            state.FirstContact=false;
            StrikeMiko(actor,state);
            return true;
        }
        bool BeginMikoGrip(ActorClock actor,MikoState state,ActorClock host,bool initial)
        {
            var from=actor.Unit.CurrentCell;
            if(!actor.Unit.AttachMiko(board,host.Unit))return false;
            CancelMovementStep(actor);ClearMovementRetry(actor);InterruptAttack(actor);
            state.Previous=initial?null:state.Host;
            state.Host=host;state.DismountPending=false;state.FirstContact=true;
            if(initial)state.Bonus=0;
            int flight=AbilityTiming.Ticks(V(actor,MikoDefinition.Grip,"jumpDuration",.2f));
            state.JumpUntil=tick+(initial?Math.Max(1,flight):Math.Min(MikoInterval(actor,true)-1,flight));
            state.MeleeContactAt=state.JumpUntil;
            state.NextStrike=initial?state.JumpUntil:tick;
            actor.NextAttack=actor.NextMove=state.JumpUntil;
            SetTarget(actor,host.Unit);actor.Unit.SetState(UnitState.Moving);
            // This targetable motion deliberately does not call BeginFlight or BindJumpProtection.
            actor.Unit.MikoJumpSeconds=(state.JumpUntil-tick)*TickDuration;
            MikoGripChanged?.Invoke(actor.Unit,host.Unit,from,host.Unit.CurrentCell,
                (state.JumpUntil-tick)*TickDuration);
            lastChangeTick=tick;return true;
        }
        public event Action<BattleUnit,BattleUnit,BoardCell,BoardCell,float> MikoGripChanged;
        void StrikeMiko(ActorClock actor,MikoState state)
        {
            var host=state.Host;if(!MikoMountable(actor,host)){DismountMiko(actor,state,false);return;}
            long attackId=++eronyaAttackSequence;
            actor.Attacks++;actor.Unit.SetState(UnitState.Attacking);SetTarget(actor,host.Unit);
            actor.Unit.AttackWindupOverride=0;actor.Unit.CommitMikoImpact();
            Attacked?.Invoke(actor.Unit,host.Unit,false);EmitCombatSound(actor.Unit,"basicLaunch");
            decimal raw=EronyaRawBasicDamage(actor)+state.Bonus;
            EronyaWithAttack(actor,attackId,()=>EronyaDealDamageCore(actor,host,(float)raw,MikoDefinition.Grip,
                EronyaDamageOrigin.Basic,preciseAmount:raw));
            if(state.Host!=host||state.DismountPending||!host.Unit.IsAlive||!actor.Unit.IsAlive)return;
            state.LastStrike=tick;
            state.NextStrike=tick+MikoInterval(actor,MikoNext(actor,state)!=null&&actor.RootUntil<=tick&&!FullMovementSlow(actor));
            actor.NextAttack=actor.NextMove=state.NextStrike;
        }
        BoardCell MikoLanding(ActorClock actor)
        {
            var center=actor.Unit.CurrentCell??actor.LastCell;
            if(center==null)return null;
            if(ReferenceEquals(center.OccupiedBy,actor.Unit))return center;
            bool red=actor.Unit.Side==BoardSide.Red;
            return board.GetAllCells().Where(EronyaIsFree).OrderBy(c=>Distance(center,c))
                .ThenBy(c=>EronyaSelection.OwnerRow(c.Y,BoardManager.Height,red))
                .ThenBy(c=>EronyaSelection.OwnerColumn(c.X,BoardManager.Width,red)).FirstOrDefault();
        }
        bool DismountMiko(ActorClock actor,MikoState state,bool ending)
        {
            state.Bonus=0;state.FirstContact=false;state.JumpUntil=0;
            var unit=actor.Unit;if(unit==null){state.Host=null;return true;}
            var from=unit.CurrentCell;
            if(!unit.IsAlive||!unit.isActiveAndEnabled)
            {unit.ClearMikoAttachment();state.Host=null;state.DismountPending=false;return true;}
            var landing=MikoLanding(actor);
            if(landing==null&&!ending){state.DismountPending=true;return false;}
            if(!ReferenceEquals(landing?.OccupiedBy,unit))
            {
                board.ReleaseUnit(unit);
                if(landing!=null&&!board.TryOccupyCell(unit,landing))throw new InvalidOperationException("Miko landing changed during a deterministic commit.");
            }
            unit.ClearMikoAttachment();state.Host=null;state.DismountPending=false;
            InterruptAttack(actor);actor.LockedTarget=null;actor.TargetWasInRange=false;
            int ready=tick+Math.Max(1,ToTicks(GetTargetReactionDelay(unit)))+
                Math.Max(0,ToTicks(V(actor,MikoDefinition.Grip,"dismountDuration",.2f)));
            actor.NextAttack=state.NextStrike=Math.Max(actor.NextAttack,ready);actor.NextMove=Math.Max(actor.NextMove,ready);
            actor.LastCell=landing??from;
            if(!unit.IsReviving&&!unit.IsBeingPushed&&!unit.IsBeingPulled)unit.SetState(UnitState.Idle);
            unit.MikoJumpSeconds=V(actor,MikoDefinition.Grip,"dismountDuration",.2f);
            state.MeleeContactAt=ending?tick:tick+Math.Max(0,ToTicks(unit.MikoJumpSeconds));
            MikoGripChanged?.Invoke(unit,null,from,landing,unit.MikoJumpSeconds);
            return true;
        }
        void GroundRevivingMiko(ActorClock actor)
        {
            if(!actor.Unit.IsMikoAttached)return;
            var landing=MikoLanding(actor);
            if(landing==null)return;
            board.ReleaseUnit(actor.Unit);
            if(!board.TryOccupyCell(actor.Unit,landing))throw new InvalidOperationException("Revive cell unavailable.");
            actor.LastCell=landing;
            if(mikoStates.TryGetValue(actor,out var state)){state.Host=null;state.Bonus=0;state.DismountPending=false;}
        }
        void EndMiko(ActorClock actor)
        {
            if(!mikoStates.TryGetValue(actor,out var state))return;
            CancelMikoWindup(actor.Unit,state);
            if(state.Host!=null)DismountMiko(actor,state,true);
        }
        void MikoHostDied(ActorClock victim)
        {
            foreach(var pair in mikoStates)
                if(pair.Value.Host==victim)DismountMiko(pair.Key,pair.Value,false);
        }
        void MikoKilled(ActorClock actor,ActorClock victim,EronyaHit hit)
        {
            // Only the final settled health-damage packet owns the kill, not proximity or a host link.
            if(hit.Source!=actor||hit.SourceResetVersion!=actor.Unit.CombatResetVersion||!actor.Unit.IsAlive||
                !actor.Unit.isActiveAndEnabled||hit.Target!=victim||hit.PreciseHealthDamage<=0m||!EronyaHasTrick(actor,2)||
                hit.TargetResetVersion!=victim.Unit.CombatResetVersion||victim.LastDamager!=actor.Unit||
                victim.Unit.Side==actor.Unit.Side||hit.SettledTick!=tick)return;
            ApplyFishShield(actor,actor.Unit,Math.Max(0,(int)Math.Round(V(actor,MikoDefinition.Shield,"shield",20))),
                EffectDurationTicks(V(actor,MikoDefinition.Shield,"duration",3)));
            // The common absorption layer retains its source for rendering. This passive never casts.
        }
    }
}
