using System;
using System.Collections.Generic;
using System.Linq;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        private sealed class EronyaProjectileImpact
        {
            public ActorClock Source, Target;
            public MonsterPouch.Gameplay.Board.BoardCell PushOrigin;
            public int SourceVersion, TargetVersion, DueTick;
            public long AttackId;
            public Action Resolve;
            public Action<MonsterPouch.Gameplay.Board.BoardCell> ResolveAtCell;
            public MonsterPouch.Gameplay.Board.BoardCell LastTargetCell;
            public Action<float,float> Sweep;
            public int ReleaseTick, LastTick;
        }
        private readonly List<EronyaProjectileImpact> eronyaProjectiles=new List<EronyaProjectileImpact>();

        private void EronyaQueueProjectile(ActorClock source,ActorClock target,string effect,Action impact,bool allowDefeatedSource=false,Action<MonsterPouch.Gameplay.Board.BoardCell> areaImpact=null)
        {
            bool validSource=EronyaValidActor(source)||(allowDefeatedSource&&source?.Unit!=null&&source.Unit.CombatResetVersion==source.UnitResetVersion&&source.Unit.CurrentCell!=null);
            if(!validSource||!EronyaValidActor(target)||target.Unit.IsFlying||target.Unit.IsProtectedDuringJump)return;
            var from=source.Unit.CurrentCell;var to=target.Unit.CurrentCell;
            int distance=Math.Max(Math.Abs(from.X-to.X),Math.Abs(from.Y-to.Y));
            float speed=effect=="canonero-del-orvek-bomba-de-crater"?
                source.Unit.BaseStats.AbilityValue(effect,"projectileSpeed",source.Unit.BaseStats.ProjectileSpeed):source.Unit.BaseStats.ProjectileSpeed;
            float travel=GetProjectileTravelTime(distance,speed);
            eronyaProjectiles.Add(new EronyaProjectileImpact {Source=source,Target=target,PushOrigin=from,
                SourceVersion=source.Unit.CombatResetVersion,TargetVersion=target.Unit.CombatResetVersion,
                DueTick=tick+AbilityTiming.Ticks(travel),AttackId=eronyaAttackContext?.AttackId??++eronyaAttackSequence,Resolve=impact,ResolveAtCell=areaImpact,LastTargetCell=to});
            // Launch and impact are separate facts. Area/control/damage are emitted by Resolve at arrival.
            PublishAttackPresentation(source,target.Unit,effect,true,travel);
            AbilityUsed?.Invoke(source.Unit,effect);
        }
        private void EronyaQueueAreaProjectile(ActorClock source,ActorClock target,string effect,Action<MonsterPouch.Gameplay.Board.BoardCell> impact)
            =>EronyaQueueProjectile(source,target,effect,null,false,impact);
        private void EronyaQueueWave(ActorClock source, ActorClock target, MaestroWaveFlight wave, Action<float,float> sweep,string effect=MaestroWaveFlight.EffectId)
        {
            eronyaProjectiles.Add(new EronyaProjectileImpact { Source=source, Sweep=sweep,PushOrigin=source.Unit.CurrentCell,
                SourceVersion=source.Unit.CombatResetVersion, ReleaseTick=tick, LastTick=tick,
                DueTick=tick+AbilityTiming.Ticks(wave.TravelSeconds),
                AttackId=eronyaAttackContext?.AttackId??++eronyaAttackSequence });
            PublishAttackPresentation(source,target.Unit,effect,true,wave.TravelSeconds,wave);
            AbilityUsed?.Invoke(source.Unit,effect);
        }
        private void ResolveEronyaProjectileImpacts()
        {
            bool due=false;
            foreach(var tracking in eronyaProjectiles)
            {
                if(tracking.Target?.Unit!=null&&tracking.Target.Unit.CombatResetVersion==tracking.TargetVersion&&tracking.Target.Unit.CurrentCell!=null)
                    tracking.LastTargetCell=tracking.Target.Unit.CurrentCell;
                if(tracking.Sweep!=null||tracking.DueTick<=tick)due=true;
            }
            // Tracking above must still run while a homing projectile is in flight.
            if(!due)return;
            foreach(var shot in eronyaProjectiles.Where(p=>p.Sweep!=null||p.DueTick<=tick).OrderBy(p=>p.DueTick)
                .ThenBy(p=>p.Source.Unit.UnitId,StringComparer.Ordinal).ThenBy(p=>p.AttackId).ToArray())
            {
                if(shot.Sweep!=null)
                {
                    if(shot.Source.Unit==null||shot.Source.Unit.CombatResetVersion!=shot.SourceVersion)
                    { eronyaProjectiles.Remove(shot);continue; }
                    int next=Math.Min(tick,shot.DueTick);
                    if(next>shot.LastTick)
                        WithPushOrigin(shot.PushOrigin,()=>EronyaWithAttack(shot.Source,shot.AttackId,()=>shot.Sweep(
                            (shot.LastTick-shot.ReleaseTick)*TickDuration,(next-shot.ReleaseTick)*TickDuration)));
                    shot.LastTick=next;
                    if(tick>=shot.DueTick)eronyaProjectiles.Remove(shot);
                    continue;
                }
                eronyaProjectiles.Remove(shot);
                if(shot.ResolveAtCell!=null)
                {
                    if(shot.Source.Unit==null||shot.Source.Unit.CombatResetVersion!=shot.SourceVersion||
                        shot.Target?.Unit==null||shot.Target.Unit.CombatResetVersion!=shot.TargetVersion)continue;
                    WithPushOrigin(shot.PushOrigin,()=>EronyaWithAttack(shot.Source,shot.AttackId,()=>shot.ResolveAtCell(shot.LastTargetCell)));continue;
                }
                if(shot.Source.Unit==null||shot.Source.Unit.CombatResetVersion!=shot.SourceVersion||
                    !EronyaValidActor(shot.Target)||shot.Target.Unit.CombatResetVersion!=shot.TargetVersion||shot.Target.Unit.IsFlying||shot.Target.Unit.IsProtectedDuringJump)continue;
                // A released targeted projectile follows legacy semantics: no second range test;
                // source death does not recall it, but reset/end invalidates its identity.
                WithPushOrigin(shot.PushOrigin,()=>EronyaWithAttack(shot.Source,shot.AttackId,shot.Resolve));
            }
        }
    }
}
