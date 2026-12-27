using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        const string NidraPetal="nidra-healing-petal",PalkoBurst="palko-whirling-burst";
        sealed class PalkoPulse {public ActorClock Source;public int Version,Due;public long AttackId;public EronyaAttackContext Context;}
        readonly List<PalkoPulse> palkoPulses=new List<PalkoPulse>();
        readonly HashSet<long> palkoContacts=new HashSet<long>();
        bool CurrentNidra(ActorClock a)=>a!=null&&Has(a,NidraPetal);
        bool CurrentPalko(ActorClock a)=>a!=null&&Has(a,PalkoBurst);
        ActorClock NidraPetalTarget(ActorClock source)=>actors.Where(a=>a!=source&&RoseRecipient(a)&&a.Unit.Side==source.Unit.Side)
            .OrderByDescending(a=>CombatTargetSelector.DistanceSquared(source.Unit.CurrentCell,a.Unit.CurrentCell)).ThenBy(a=>a.Unit.UnitId,StringComparer.Ordinal).FirstOrDefault()??source;
        void LaunchNidraPetal(ActorClock source)
        {
            var origin=source.Unit.CurrentCell;if(origin==null)return;
            var target=NidraPetalTarget(source);var destination=target==source?board.GetCell(origin.X,source.Unit.Side==BoardSide.Blue?0:BoardManager.Height-1):target.Unit.CurrentCell;
            Vector2 start=RoseCell(origin),delta=RoseCell(destination)-start,direction=delta.sqrMagnitude>.0001f?delta.normalized:Vector2.up*Forward(source.Unit);
            float width=Mathf.Max(0,V(source,NidraPetal,"width",3)),length=RoseExitDistance(start,direction,width*.5f);
            var flight=new HealingRoseFlight{Source=source.Unit,Origin=origin,Destination=destination,End=start+direction*length,Width=width,Duration=Mathf.Max(TickDuration,ToTicks(length/Mathf.Max(.1f,V(source,NidraPetal,"projectileSpeed",3)))*TickDuration),StartedAt=Elapsed};
            var side=source.Unit.Side;
            var rose=new HealingRose{Caster=source,Flight=flight,Start=start,Direction=direction,Length=length,StartTick=tick,TravelTicks=ToTicks(flight.Duration),SourceVersion=source.Unit.CombatResetVersion,HitsEnemies=true,Hit=recipient=>NidraPetalContact(source,recipient,recipient.Unit.Side==side)};
            rose.Reached.Add(source.Unit);NidraPetalContact(source,source,true);healingRoses.Add(rose);HealingRoseLaunched?.Invoke(flight);SweepHealingRose(rose,0,0);lastChangeTick=tick;
        }
        void NidraPetalContact(ActorClock source,ActorClock target,bool ally)
        {
            if(ally) {
                decimal missing=Math.Max(0m,target.Unit.BaseStats.MaxHealth-target.Unit.PreciseHealth),heal=missing*(decimal)V(source,NidraPetal,"missingHealthPercent",30)/100m;
                EronyaHealPreciseCore(source,target,heal,NidraPetal,false,applied=>{if(applied>0)EronyaAddMana(source,V(source,NidraPetal,"energyPerAlly",1));});
                if(Has(source,"nidra-cleansing-petal"))ApplyRuleAntidote(target,ruleGlobals.Cures);
                if(Has(source,"nidra-recharging-petal"))VisualGrantMana(target,V(source,"nidra-recharging-petal","energy",5));
            }
            else if(Has(source,"nidra-poisoned-petal")) {
                const string poison="nidra-poisoned-petal";
                EronyaPeriodic(source,target,EronyaStatusKind.Poison,poison,Mathf.Max(0,Mathf.RoundToInt(V(source,poison,"damage",2))),EffectDurationTicks(V(source,poison,"duration",2)),Math.Max(1,ToTicks(V(source,poison,"interval",.5f))));
            }
        }
        BoardCell[] PalkoBurstCells(ActorClock source)=>ResolveAbilityArea(source,PalkoBurst,source.Unit.CurrentCell,AreaCells(source.Unit.CurrentCell,Mathf.Max(0,Mathf.RoundToInt(V(source,PalkoBurst,"width",3))/2)));
        void ReleasePalkoBurst(ActorClock source)
        {
            int count=Math.Max(0,Mathf.RoundToInt(V(source,PalkoBurst,"strikes",3)+(Has(source,"palko-longer-burst")?V(source,"palko-longer-burst","extraStrikes",2):0))),gap=Math.Max(1,ToTicks(V(source,PalkoBurst,"strikeInterval",.2f)));
            var context=eronyaAttackContext;
            if(context==null||context.Source!=source||context.SourceVersion!=source.Unit.CombatResetVersion)
                context=new EronyaAttackContext{Source=source,SourceVersion=source.Unit.CombatResetVersion,AttackId=++eronyaAttackSequence};
            for(int i=0;i<count;i++)palkoPulses.Add(new PalkoPulse{Source=source,Version=source.Unit.CombatResetVersion,Due=tick+i*gap,AttackId=context.AttackId,Context=context});
            source.AbilityMotionUntil=Math.Max(source.AbilityMotionUntil,tick+Math.Max(0,count-1)*gap+1);TickEronyPetalBursts();
        }
        void TickEronyPetalBursts()
        {
            foreach(var pulse in palkoPulses.Where(p=>p.Due<=tick).OrderBy(p=>p.Due).ToArray()) {
                palkoPulses.Remove(pulse);var source=pulse.Source;
                if(!EronyaValidActor(source)||source.Unit.CombatResetVersion!=pulse.Version||source.StunUntil>tick)continue;
                var cells=new HashSet<BoardCell>(PalkoBurstCells(source));
                // EndTick clears the shared cache; the remaining burst pulses retain this cast-owned ledger.
                eronyaAttackContexts[pulse.AttackId]=pulse.Context;
                EronyaWithAttack(source,pulse.AttackId,()=>{
                    foreach(var target in EronyaEnemies(source,int.MaxValue).Where(a=>cells.Contains(a.Unit.CurrentCell)))EronyaDealDamage(source,target,(float)EronyaRawBasicDamage(source),PalkoBurst);
                });
                EronyaEmitAbility(source,PalkoBurst,cells.ToArray());
            }
        }
        void PalkoHitContact(ActorClock source,EronyaHit hit)
        {
            if(!CurrentPalko(source)||hit==null||!hit.Settled||!hit.Landed||!palkoContacts.Add(hit.EventId)||!(hit.Origin==EronyaDamageOrigin.Basic||hit.EffectId==PalkoBurst))return;
            RuleTrigger(source,EffectTrigger.BasicHits);
        }
        void PalkoBeforeOutgoing(ActorClock source,EronyaDamage damage)
        {
            float visualBefore=damage.Amount;
            if(CurrentPalko(source)&&Has(source,"palko-shieldbreaker")&&(damage.Origin==EronyaDamageOrigin.Basic||damage.EffectId==PalkoBurst)&&EronyaHasTemporaryShield(damage.Target))damage.Amount*=1+V(source,"palko-shieldbreaker","shieldDamagePercent",100)/100f;
                    if(damage.Amount>visualBefore)damage.ShieldBreakerVisual=true;
        }
        void ResetPalkoBurst(ActorClock source){palkoPulses.RemoveAll(p=>p.Source==source);}
        void ClearEronyPetalBursts(){palkoPulses.Clear();palkoContacts.Clear();}
    }
}
