using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        sealed class BasicEffectGround
        {
            public ActorClock Source;public int Version,Until,Next,Interval;
            public BasicEffectAssignment Assignment;public BoardCell[] Cells;public string Key;
            public readonly HashSet<ActorClock> Inside=new HashSet<ActorClock>();
        }
        readonly List<BasicEffectGround> basicEffectGround=new List<BasicEffectGround>();
        IEnumerable<CombatGroundEffect> BasicGroundEffects()=>basicEffectGround.Where(g=>g.Source.Unit!=null&&
            g.Source.Unit.CombatResetVersion==g.Version&&g.Until>tick).SelectMany(g=>g.Cells.Select(cell=>new CombatGroundEffect {
                Cell=cell,Kind="area-tile",Side=g.Source.Unit.Side,
                RemainingSeconds=g.Until==int.MaxValue?float.PositiveInfinity:Mathf.Max(0,(g.Until-tick)*TickDuration)}));
        int basicEffectDispatchDepth;
        T WithoutBasicEffectDispatch<T>(Func<T> action)
        {basicEffectDispatchDepth++;try{return action();}finally{basicEffectDispatchDepth--;}}
        bool BasicEffectEligible(ActorClock source,ActorClock target,RuleEffectId effect)=>target?.Unit!=null&&target.Unit.IsAlive&&
            target.Unit.CurrentCell!=null&&!target.Unit.IsFlying&&!target.Unit.IsProtectedDuringJump&&
            (source.Unit.Side==target.Unit.Side)==BasicEffectAssignment.Friendly(effect);
        void ApplyAuthoredBasicAllyContact(ActorClock source,ActorClock target)
        {
            for(int i=0;i<source.Unit.BaseStats.BasicEffects.Length;i++) {
                var assignment=source.Unit.BaseStats.BasicEffects[i];
                if(assignment.Destination==BasicEffectDestination.OneTarget&&BasicEffectAssignment.Friendly(assignment.Payload.Effect))
                    ApplyRulePayload(source,target,assignment.Payload,source.Unit.UnitId+":basic:"+i);
            }
        }
        // Pending impacts call once with their actual selected target. Direct basic packets use the same hook.
        void ApplyAuthoredBasicEffects(ActorClock source,ActorClock impact)
        {
            if(source?.Unit==null||!source.Unit.BaseStats.BasicEffectsAuthored||impact?.Unit==null||!impact.Unit.IsAlive||
                impact.Unit.IsFlying||impact.Unit.IsProtectedDuringJump||impact.Unit.CurrentCell==null)return;
            var assignments=source.Unit.BaseStats.BasicEffects;
            for(int i=0;i<assignments.Length;i++) {
                var assignment=assignments[i];var payload=assignment.Payload;
                string key=source.Unit.UnitId+":basic:"+i;
                if(assignment.Destination==BasicEffectDestination.OneTarget) {
                    // Alvora's note has real ally contacts. Its healing must not also fire on enemy contacts.
                    if(CurrentAlvora(source)&&BasicEffectAssignment.Friendly(payload.Effect))continue;
                    var target=BasicEffectEligible(source,impact,payload.Effect)?impact:
                        BasicEffectAssignment.Friendly(payload.Effect)?actors.Where(a=>BasicEffectEligible(source,a,payload.Effect))
                            .OrderBy(a=>Distance(impact.Unit.CurrentCell,a.Unit.CurrentCell)).ThenBy(a=>a.Unit.UnitId,StringComparer.Ordinal).FirstOrDefault():null;
                    if(target!=null)ApplyRulePayload(source,target,payload,key);
                    continue;
                }
                var origin=assignment.AtCaster?source.Unit.CurrentCell:impact.Unit.CurrentCell;
                var from=source.Unit.CurrentCell;if(origin==null||from==null)continue;
                int turns=BasicEffectAssignment.Turns(assignment.Orientation,impact.Unit.CurrentCell.X-from.X,impact.Unit.CurrentCell.Y-from.Y);
                var cells=board.GetAllCells().Where(c=>assignment.Contains(c.X-origin.X,c.Y-origin.Y,turns)).ToArray();
                AreaEffect?.Invoke(source.Unit,"basic-effect-area",cells);
                if(assignment.Destination==BasicEffectDestination.Area) {
                    foreach(var target in actors.Where(a=>BasicEffectEligible(source,a,payload.Effect)&&cells.Contains(a.Unit.CurrentCell)).ToArray())
                        ApplyRulePayload(source,target,payload,key);
                } else {
                    var ground=new BasicEffectGround {Source=source,Version=source.Unit.CombatResetVersion,Assignment=assignment.Copy(),Cells=cells,Key=key,
                        Until=assignment.GroundDuration<=0?int.MaxValue:EffectUntilTick(assignment.GroundDuration),
                        Interval=Math.Max(1,ToTicks(assignment.GroundInterval)),Next=tick+Math.Max(1,ToTicks(assignment.GroundInterval))};
                    basicEffectGround.Add(ground);TickBasicEffectGround(ground,true);
                }
            }
        }
        void TickBasicEffectGround()
        {
            foreach(var ground in basicEffectGround.ToArray()) {
                if(ground.Source.Unit==null||ground.Source.Unit.CombatResetVersion!=ground.Version||ground.Until<=tick)
                {basicEffectGround.Remove(ground);continue;}
                TickBasicEffectGround(ground,false);
            }
        }
        void TickBasicEffectGround(BasicEffectGround ground,bool created)
        {
            var assignment=ground.Assignment;
            var current=actors.Where(a=>BasicEffectEligible(ground.Source,a,assignment.Payload.Effect)&&ground.Cells.Contains(a.Unit.CurrentCell)).ToArray();
            bool pulse=tick>=ground.Next;
            if(pulse)ground.Next=tick+ground.Interval;
            foreach(var actor in current) {
                bool entry=!ground.Inside.Contains(actor);
                bool apply=(entry&&assignment.Activation!=BasicGroundActivation.Pulses)||
                    (assignment.Activation!=BasicGroundActivation.OnEntry&&(pulse||created));
                if(apply)WithGroundEffect(()=>ApplyRulePayload(ground.Source,actor,assignment.Payload,ground.Key+":ground"));
            }
            ground.Inside.Clear();foreach(var actor in current)ground.Inside.Add(actor);
        }
    }
}
