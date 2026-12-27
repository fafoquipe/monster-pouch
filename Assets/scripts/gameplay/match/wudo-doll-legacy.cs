using System;
using System.Linq;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        MonsterPouch.Gameplay.Board.BoardCell FindWudoDollCell(ActorClock source)
        {
            var adjacent=FindSummonCell(source.Unit);if(adjacent!=null)return adjacent;
            var origin=source.Unit.CurrentCell;if(origin==null)return null;
            // Five dolls cannot fit into four orthogonal neighbours. Continue into the nearest free ring.
            return board.GetAllCells().Where(Free).OrderBy(c=>Math.Max(Math.Abs(c.X-origin.X),Math.Abs(c.Y-origin.Y)))
                .ThenBy(c=>Math.Abs(c.X-origin.X)+Math.Abs(c.Y-origin.Y)).ThenByDescending(c=>(c.Y-origin.Y)*Forward(source.Unit)).ThenBy(c=>Math.Abs(c.X-origin.X)).ThenBy(c=>c.X).FirstOrDefault();
        }
        int WudoLivingDolls(ActorClock source)=>actors.Count(a=>a.Summoner==source.Unit&&a.SummonKind=="dummy"&&a.Unit!=null&&a.Unit.IsAlive);
        int WudoSummonCount(ActorClock source)
        {
            bool extra=Has(source,WudoReworkDefinition.Extra);
            int limit=N(source,extra?WudoReworkDefinition.Extra:WudoReworkDefinition.Main,"maxSummons",extra?25:20);
            int requested=N(source,WudoReworkDefinition.Main,"count",2)+(extra?N(source,WudoReworkDefinition.Extra,"additionalSummons",3):0);
            return Math.Max(0,Math.Min(requested,limit-WudoLivingDolls(source)));
        }
        void ResolveWudoDollDeath(ActorClock doll,ActorClock owner)
        {
            if(owner?.Unit==null||!Has(owner,WudoReworkDefinition.Legacy)||doll.Unit.CurrentCell==null)return;
            var cells=ResolveAbilityArea(owner,WudoReworkDefinition.Legacy,doll.Unit.CurrentCell,AreaCells(doll.Unit.CurrentCell,2));
            int cap=Math.Max(1,N(owner,WudoReworkDefinition.Legacy,"maxStacks",1));float amount=V(owner,WudoReworkDefinition.Legacy,"damage",10);
            foreach(var ally in actors.Where(a=>a.Unit!=null&&a.Unit.IsAlive&&!a.Unit.IsProtectedDuringJump&&a.Unit.Side==doll.Unit.Side&&cells.Contains(a.Unit.CurrentCell)).ToArray())
            {
                const string key="wudo-personal-doll-legacy";
                var previous=ruleStatuses.FirstOrDefault(s=>s.Target==ally&&s.Id==RuleEffectId.DamageAdd&&s.Key==key&&RuleLive(s));
                if(cap==1&&previous!=null&&previous.Amount>amount)continue;
                ApplyRulePayload(owner,ally,new EffectPayload{Effect=RuleEffectId.DamageAdd,Amount=amount,DurationSeconds=V(owner,WudoReworkDefinition.Legacy,"duration",40),Stacking=EffectStacking.Accumulate,MaxStacks=cap},key);
            }
        }
    }
}
