using System;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        private bool EronyaReposition(ActorClock actor,BoardCell destination,bool forced) =>
            EronyaReposition(actor,destination,forced,forced?CombatDisplacementKind.ForcedPush:CombatDisplacementKind.Teleport);
        private bool EronyaReposition(ActorClock actor,BoardCell destination,bool forced,CombatDisplacementKind kind,int travelTicks=0)
        {
            if(!EronyaValidActor(actor)||!EronyaIsFree(destination)||actor.Unit.CurrentCell==destination)return false;
            if(forced&&RuleBlocks(actor,RuleEffectId.Push))return false;
            if(!forced&&(actor.RootUntil>tick||actor.StunUntil>tick||actor.Unit.IsRooted||actor.Unit.IsStunned))return false;
            var origin=actor.Unit.CurrentCell;
            if(actor.Unit.IsUnderground&&EronyaGeotharStates.TryGetValue(actor,out var tunnel)&&tunnel.InitialTunnelActive&&
                !ReferenceEquals(origin.OccupiedBy,actor.Unit))
            {
                // A control displacement may move an opening flash through the surface layer too.
                if(!destination.TryOccupy(actor.Unit))return false;
                actor.Unit.SetCurrentCell(destination);
            }
            else if(!board.TryRepositionUnit(actor.Unit,destination))return false;
            actor.Unit.EndPush();
            if(kind==CombatDisplacementKind.ForcedPush){CancelControlMotions(actor);actor.Unit.EndPull();actor.PullUntilTick=0;}
            CancelMovementStep(actor);actor.LastCell=destination;actor.Unit.SetState(UnitState.Idle);lastChangeTick=tick;
            // Optional real tunnel interval shares the existing legacy non-interacting travel lifecycle.
            int duration=kind==CombatDisplacementKind.Tunnel||kind==CombatDisplacementKind.Charge||kind==CombatDisplacementKind.ForcedPush?Math.Max(0,travelTicks):0;
            if(duration>0&&kind==CombatDisplacementKind.Charge){actor.NextAttack=actor.NextMove=tick+duration;actor.Unit.SetState(UnitState.Moving);}
            if(duration>0&&kind==CombatDisplacementKind.Tunnel)
            {
                actor.Unit.BeginFlight(duration*TickDuration);
                actor.NextAttack=actor.NextMove=tick+duration;
                actor.LockedTarget=null;
                foreach(var enemy in actors)if(enemy.LockedTarget==actor.Unit)enemy.LockedTarget=null;
                actor.Unit.SetState(UnitState.Moving);
            }
            if(kind==CombatDisplacementKind.ForcedPush)
            {
                actor.Unit.EndPush();
                if(duration>0)
                {
                    var state=EronyaState(actor);
                    if(state.Mana!=null)state.Cast.Interrupt(state.Mana,tick,actor.Unit.IsAlive,tick+duration);
                    state.Plan=null;state.Attack.Reset();state.Module?.Interrupt?.Invoke(EronyaInterruptReason.InvalidTarget);
                    if(state.Mana!=null)EronyaSyncMana(actor);
                    InterruptAttack(actor);preparedBoulders.RemoveAll(b=>b.Source==actor);
                    actor.NextAttack=Math.Max(actor.NextAttack,tick+duration);
                    actor.NextMove=Math.Max(actor.NextMove,tick+duration);
                    actor.Unit.BeginPush(duration*TickDuration);actor.Unit.SetState(UnitState.Moving);
                }
            }
            EronyaState(actor).Module?.Moved?.Invoke(origin,destination,forced);
            EronyaPublishDisplacement(new CombatDisplacementSnapshot(actor.Unit,origin,destination,kind,++eronyaEventSequence,tick,tick+duration,duration==0));
            return true;
        }
        private BoardCell pushAttackOrigin;
        private void WithPushOrigin(BoardCell origin,Action action)
        {var previous=pushAttackOrigin;pushAttackOrigin=origin;try{action();}finally{pushAttackOrigin=previous;}}
        private T WithPushOrigin<T>(BoardCell origin,Func<T> action)
        {var previous=pushAttackOrigin;pushAttackOrigin=origin;try{return action();}finally{pushAttackOrigin=previous;}}
        private bool EronyaPush(ActorClock source,ActorClock target,int cells,float travelSeconds=.3f)
        {
            if(source?.Unit==null||source.Unit.CombatResetVersion!=source.UnitResetVersion)return false;
            return PushFromOrigin(target,pushAttackOrigin??source.Unit.CurrentCell,cells,travelSeconds);
        }
        private bool PushFromOrigin(ActorClock target,BoardCell origin,int cells,float travelSeconds)
        {
            if(!EronyaValidActor(target)||origin==null||cells<=0||RuleBlocks(target,RuleEffectId.Push)||target.Unit.IsFlying)return false;
            var from=target.Unit.CurrentCell;
            var destination=ResolvePushDestination(from,origin,cells);
            if(from==origin&&target.Unit.IsMikoAttached)
            {
                // When the attack has no ray (the host is the source), dislodge towards the takeoff tile.
                int x=target.Unit.MikoEntryX,y=target.Unit.MikoEntryY;
                double length=Math.Sqrt(x*x+y*y);
                if(length>0)destination=LastFreePushCell(from,from.X+(int)Math.Round(cells*x/length,MidpointRounding.AwayFromZero),
                    from.Y+(int)Math.Round(cells*y/length,MidpointRounding.AwayFromZero),false);
            }
            return destination!=from&&EronyaReposition(target,destination,true,CombatDisplacementKind.ForcedPush,AbilityTiming.Ticks(travelSeconds));
        }
        private void TickForcedPushes()
        {
            foreach(var actor in actors)
                if(actor.Unit!=null)
                {
                    if(!actor.Unit.IsAlive||actor.Unit.IsRoundFrozen)actor.Unit.EndPush();
                    else {actor.Unit.AdvancePush(TickDuration);actor.Unit.AdvancePull(TickDuration);}
                }
        }
        // Project the authored distance along the attack ray in tile coordinates.
        // Near a forward exit edge, choose its neighbour rather than its centre.
        private BoardCell ResolvePushDestination(BoardCell from,BoardCell origin,int cells)
            =>ResolveDirectionalDisplacement(from,origin,cells,false);
        private BoardCell ResolvePullDestination(BoardCell from,BoardCell origin)
        {
            if(from==null||origin==null)return from;
            double dx=origin.X-from.X,dy=origin.Y-from.Y;
            return ResolveDirectionalDisplacement(from,origin,Math.Sqrt(dx*dx+dy*dy),true);
        }
        private BoardCell ResolveDirectionalDisplacement(BoardCell from,BoardCell origin,double distance,bool towardOrigin)
        {
            if(from==null||origin==null||distance<=0)return from;
            double dx=from.X-origin.X,dy=from.Y-origin.Y,length=Math.Sqrt(dx*dx+dy*dy);
            if(length<=0)return from;
            dx/=length;dy/=length;
            if(towardOrigin){dx=-dx;dy=-dy;distance=Math.Min(distance,length);}
            double px=from.X+dx*distance,py=from.Y+dy*distance;
            int x=(int)Math.Floor(px+.5),y=(int)Math.Floor(py+.5),sx=Math.Sign(dx),sy=Math.Sign(dy);
            double cx=px-x,cy=py-y,center=Math.Sqrt(cx*cx+cy*cy);
            double edgeX=sx==0?double.PositiveInfinity:.5-sx*cx;
            double edgeY=sy==0?double.PositiveInfinity:.5-sy*cy;
            const double epsilon=1e-9;
            if(center>epsilon&&Math.Min(edgeX,edgeY)<=center+epsilon)
            {
                if(edgeX<=edgeY+epsilon)x+=sx;
                if(edgeY<=edgeX+epsilon)y+=sy;
            }
            return LastFreePushCell(from,x,y,towardOrigin);
        }
        // Push stops at the first blocked crossing. Pull crosses intermediate obstacles
        // and keeps the last free landing before its occupied source, without overshoot.
        private BoardCell LastFreePushCell(BoardCell from,int targetX,int targetY,bool ignoreIntermediate=false)
        {
            int x=from.X,y=from.Y,dx=targetX-x,dy=targetY-y,sx=Math.Sign(dx),sy=Math.Sign(dy);
            double stepX=sx==0?double.PositiveInfinity:1d/Math.Abs(dx);
            double stepY=sy==0?double.PositiveInfinity:1d/Math.Abs(dy),nextX=stepX*.5,nextY=stepY*.5;
            var last=from;
            while(x!=targetX||y!=targetY)
            {
                bool crossX=nextX<=nextY+1e-9,crossY=nextY<=nextX+1e-9;
                if(!ignoreIntermediate&&crossX&&crossY&&(!EronyaIsFree(board.GetCell(x+sx,y))||!EronyaIsFree(board.GetCell(x,y+sy))))break;
                int nx=x+(crossX?sx:0),ny=y+(crossY?sy:0);
                var next=board.GetCell(nx,ny);bool free=EronyaIsFree(next);if(!free&&!ignoreIntermediate)break;
                x=nx;y=ny;if(free)last=next;
                if(crossX)nextX+=stepX;if(crossY)nextY+=stepY;
            }
            return last;
        }
    }
}
