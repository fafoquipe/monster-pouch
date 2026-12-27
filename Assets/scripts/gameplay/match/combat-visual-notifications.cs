using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        // Receipts only: listeners can draw, but cannot resolve another hit, heal or timer.
        public event Action<BattleUnit,string> VisualEffectResolved;
        readonly Dictionary<BattleUnit,(int Tick,int Version)> visualHealingReceipts=new Dictionary<BattleUnit,(int,int)>();
        int visualRegenerationDepth;
        public bool CurrentHealingIsRegeneration=>visualRegenerationDepth>0;
        void WithRegenerationVisual(Action action)
        {visualRegenerationDepth++;try{action();}finally{visualRegenerationDepth--;}}
        void NotifyEnergyReceipt(BattleUnit unit,float before)
        {if(unit!=null&&unit.Energy>before)NotifyEffectVisual(Clock(unit),"energy");}
        void NotifyEffectVisual(ActorClock target,string clip)
        {if(target?.Unit!=null)VisualEffectResolved?.Invoke(target.Unit,clip);}
        public bool HasSettledHealingVisual(BattleUnit unit)=>unit!=null&&visualHealingReceipts.TryGetValue(unit,out var receipt)&&receipt.Tick==tick&&receipt.Version==unit.CombatResetVersion;
        void NotifyHealingVisual(ActorClock target,bool periodic)
        {
            visualHealingReceipts[target.Unit]=(tick,target.Unit.CombatResetVersion);
            NotifyEffectVisual(target,periodic?"regen":"heal");
        }
        void VisualGrantMana(ActorClock target,float amount)
        {
            if(target?.Unit==null)return;
            float before=target.Unit.Energy;EronyaAddMana(target,amount);
            if(target.Unit.Energy>before)NotifyEffectVisual(target,"energy");
        }
        int VisualCleanseCount(ActorClock target,Func<RuleEffectId,bool> cures)
        {
            int count=ruleStatuses.Count(s=>s.Target==target&&RuleLive(s)&&cures(s.Id));
            foreach(var status in CaptureStatusFrame(target.Unit).Statuses)
                if(RuleEffectSymbolCatalog.TryFromStatus(status.Id,out var effect)&&cures(effect))count++;
            var legacy=new List<MonsterPouch.Gameplay.Status.ActiveStatus>();CollectStatuses(target.Unit,legacy);
            foreach(var status in legacy)
                if(RuleEffectSymbolCatalog.TryFromStatus(status.Id,out var effect)&&cures(effect))count++;
            return count;
        }
    }
}
