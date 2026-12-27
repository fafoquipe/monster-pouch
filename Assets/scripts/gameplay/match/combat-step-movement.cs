using System.Collections.Generic;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        private sealed class MovementRetry
        {
            public int Attempts, Due, ResetVersion;
            public ulong BoardStamp;
        }
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ActorClock,MovementRetry> movementRetries =
            new System.Runtime.CompilerServices.ConditionalWeakTable<ActorClock,MovementRetry>();

        private ulong MovementBoardStamp()
        {
            // Only used to invalidate backoff; never participates in arbitration.
            ulong stamp=14695981039346656037UL;
            unchecked
            {
                for(int y=0;y<BoardManager.Height;y++) for(int x=0;x<BoardManager.Width;x++)
                {
                    var cell=board.GetCell(x,y);
                    stamp=(stamp^(cell.IsBlocked?1UL:0UL))*1099511628211UL;
                    foreach(char c in cell.OccupiedBy?.UnitId ?? "") stamp=(stamp^c)*1099511628211UL;
                    stamp=(stamp^255UL)*1099511628211UL;
                    foreach(char c in cell.ReservedBy?.UnitId ?? "") stamp=(stamp^c)*1099511628211UL;
                    stamp=(stamp^254UL)*1099511628211UL;
                }
            }
            return stamp;
        }
        private bool IsMovementRetryDeferred(ActorClock actor)
        {
            if(!movementRetries.TryGetValue(actor,out var retry)) return false;
            if(retry.ResetVersion!=actor.Unit.CombatResetVersion || retry.BoardStamp!=MovementBoardStamp() ||
                (actor.LockedTarget!=null && actor.LockedTarget.IsAlive &&
                CombatTargetSelector.InContact(actor.Unit,actor.LockedTarget)))
            { movementRetries.Remove(actor); actor.NextMove=System.Math.Min(actor.NextMove,tick); return false; }
            return tick<retry.Due;
        }
        private void DeferMovementRetry(ActorClock actor)
        {
            var retry=movementRetries.GetValue(actor,_=>new MovementRetry());
            ulong stamp=MovementBoardStamp();
            if(retry.BoardStamp!=stamp || retry.ResetVersion!=actor.Unit.CombatResetVersion) retry.Attempts=0;
            retry.Attempts=System.Math.Min(4,retry.Attempts+1);
            retry.Due=tick+(1 << (retry.Attempts-1)); // 1,2,4,8 ticks, bounded.
            retry.BoardStamp=stamp; retry.ResetVersion=actor.Unit.CombatResetVersion;
            actor.NextMove=retry.Due;
        }
        private void ClearMovementRetry(ActorClock actor) => movementRetries.Remove(actor);

        private bool IsTravelling(ActorClock actor) =>
            actor.MovementStep != null && actor.MovementStep.IsValid(board);

        private void BeginMovementStep(ActorClock actor,BoardCell destination=null,bool underground=false)
        {
            var step = new CombatMovementStep(actor.Unit, actor.NextMove,destination,underground);
            actor.MovementStep = step;
            if(eronyaStates.TryGetValue(actor,out var state))state.Module?.MovementStarted?.Invoke();
            actor.Unit.SetState(UnitState.Moving);
            lastChangeTick = tick;
            // Presentation still starts at departure, with the same route and duration.
            Moved?.Invoke(actor.Unit, step.Origin, step.Destination);
            if(actor.Unit.IsUnderground&&Id(actor)=="la-minera")
                EronyaPublishDisplacement(new CombatDisplacementSnapshot(actor.Unit,step.Origin,step.Destination,
                    CombatDisplacementKind.Tunnel,++eronyaEventSequence,tick,step.ArrivalTick,false));
        }

        // Projection is exclusively for selection/waiting. CurrentCell remains the
        // last reached cell and attack validation never reads the reservation.
        private BoardCell IncomingBasicDestination(ActorClock actor, BattleUnit target)
        {
            if (actor?.Unit == null || target == null || target.Side == actor.Unit.Side ||
                target.IsProtectedDuringJump || target.IsUnderground ||
                CombatTargetSelector.InContact(actor.Unit,target)) return null;
            var incoming = Clock(target);
            if (incoming == null || !IsTravelling(incoming) || incoming.MovementStep.ArrivalTick <= tick) return null;
            var destination = incoming.MovementStep.Destination;
            return IncomingMeleeDestination(actor, incoming, destination) ? destination : null;
        }

        private bool ShouldWaitForIncomingMelee(ActorClock actor, BattleUnit target) =>
            IncomingBasicDestination(actor, target) != null;

        // Also used for simultaneous departures before the steps are created.
        // Keep this shared by melee and ranged basics with edited range areas.
        private bool IncomingMeleeDestination(ActorClock actor, ActorClock target, BoardCell destination) =>
            target != null && target.Unit.IsAlive && !target.Unit.IsReviving && target.Unit.isActiveAndEnabled &&
            !target.Unit.IsProtectedDuringJump && !target.Unit.IsUnderground &&
            actor.Unit.Side != target.Unit.Side && destination != null &&
            ReferenceEquals(target.Unit.ReservedCell, destination) && ReferenceEquals(destination.ReservedBy, target.Unit) &&
            !CombatTargetSelector.InContact(actor.Unit,target.Unit) &&
            CombatTargetSelector.IsInAttackRange(actor.Unit.BaseStats,actor.Unit.CurrentCell,destination) &&
            CombatTargetSelector.DistanceSquared(actor.Unit.CurrentCell,destination) <
                CombatTargetSelector.DistanceSquared(actor.Unit.CurrentCell,target.Unit.CurrentCell);

        private void FilterIncomingMeleeMoves(List<BoardMovementIntent> moves,List<ActorClock> moving,List<BoardMovementResult> results)
        {
            for (int i=0;i<moving.Count;i++)
            {
                if (results[i].Status != BoardMovementStatus.Reserved) continue;
                var actor=moving[i]; bool wait=ShouldWaitForIncomingMelee(actor,actor.LockedTarget);
                if (!wait)
                    for (int j=0;j<moving.Count;j++)
                    {
                        if(i==j || results[j].Status!=BoardMovementStatus.Reserved) continue;
                        var other=moving[j];
                        if(!IncomingMeleeDestination(actor,other,other.Unit.ReservedCell)) continue;
                        if(GetTauntTarget(actor)!=null || (documentedCombat && actor.FocusTarget==actor.LockedTarget && CanKeepTarget(actor))) continue;
                        var selectedCell=actor.LockedTarget?.CurrentCell;
                        if(selectedCell!=null && CombatTargetSelector.DistanceSquared(actor.Unit.CurrentCell,other.Unit.ReservedCell) >
                            CombatTargetSelector.DistanceSquared(actor.Unit.CurrentCell,selectedCell)) continue;
                        // Mutual approach: retain exactly one departure, using geometry,
                        // independently of reaction IQ and enumeration order.
                        if(IncomingMeleeDestination(other,actor,actor.Unit.ReservedCell))
                        {
                            int a=BoardPriorityResolver.CenterDistanceSquaredTimesFour(actor.Unit.CurrentCell);
                            int b=BoardPriorityResolver.CenterDistanceSquaredTimesFour(other.Unit.CurrentCell);
                            int cells=BoardManager.Width*BoardManager.Height;
                            int ka=(actor.Unit.CurrentCell.Y*BoardManager.Width+actor.Unit.CurrentCell.X+tick)%cells;
                            int kb=(other.Unit.CurrentCell.Y*BoardManager.Width+other.Unit.CurrentCell.X+tick)%cells;
                            if(a<b || (a==b && ka<kb)) continue;
                        }
                        wait=true; break;
                    }
                if(!wait)continue;
                board.CancelReservation(actor.Unit);
                results[i]=new BoardMovementResult(actor.Unit,moves[i].TargetCell,null,BoardMovementStatus.ReservationRejected);
                actor.Unit.SetState(UnitState.Idle);
                ClearMovementRetry(actor);
                actor.NextMove = tick;
            }
        }

        private void CompleteMovementSteps()
        {
            foreach (ActorClock actor in actors)
            {
                CombatMovementStep step = actor.MovementStep;
                if (step == null || !step.Advance(board, tick)) continue;
                actor.MovementStep = null;
                if (!step.Arrived && actor.Unit != null && actor.Unit.IsAlive)
                    actor.NextMove = tick + 1;
                if (step.Arrived) { actor.LastCell = step.Destination; lastChangeTick = tick;
                    if(eronyaStates.TryGetValue(actor,out var state))state.Module?.Moved?.Invoke(step.Origin,step.Destination,false); }
                if (actor.Unit != null && actor.Unit.IsAlive && actor.Unit.State == UnitState.Moving)
                    actor.Unit.SetState(UnitState.Idle);
            }
        }

        private void CancelMovementStep(ActorClock actor)
        {
            actor.MovementStep?.Cancel(board);
            actor.MovementStep = null;
        }
    }
}
