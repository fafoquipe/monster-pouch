using System.Linq;
using MonsterPouch.Gameplay.Board;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        static bool IsGocharLeaf(PendingImpact p)=>p.Effect=="gochan"||p.Effect=="gochan-super";
        string GocharAreaEffect(ActorClock actor)=>Has(actor,GocharReworkDefinition.Expanded)?GocharReworkDefinition.Expanded:GocharReworkDefinition.Main;
        BoardCell GocharImpactCell(PendingImpact impact)=>impact.Target.CurrentCell??Clock(impact.Target)?.LastCell;
        void ApplyGocharHitEffects(PendingImpact impact,ActorClock defender)
        {
            var source=impact.Source;
            if(Has(source,"gochan-burn"))
            {
                // A target owns one personal burn stream, shared by basics and Super, even from different Gochar actors.
                const string key="gochar-personal-burn";
                float amount=V(source,"gochan-burn","damage",2);
                var previous=ruleStatuses.FirstOrDefault(s=>s.Target==defender&&s.Key==key&&s.Id==RuleEffectId.Burn&&RuleLive(s));
                if(previous!=null)amount=Mathf.Max(amount,previous.Amount);
                ApplyRulePayload(source,defender,new EffectPayload{Effect=RuleEffectId.Burn,Amount=amount,DurationSeconds=V(source,"gochan-burn","duration",3),IntervalSeconds=1,Stacking=EffectStacking.RefreshStrongest,MaxStacks=1},key);
            }
            if(!impact.Super&&Has(source,"gochan-anti-heal"))
                ApplyRulePayload(source,defender,new EffectPayload{Effect=RuleEffectId.AntiHeal,Amount=V(source,"gochan-anti-heal","reduction",80),DurationSeconds=V(source,"gochan-anti-heal","duration",2),Stacking=EffectStacking.RefreshStrongest,MaxStacks=1},"gochar-personal-antiheal");
        }
    }
}
