using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        readonly HashSet<ActorClock> whelpEnergyTransactions=new HashSet<ActorClock>();
        readonly Dictionary<ActorClock,float> whelpEnergyRefunds=new Dictionary<ActorClock,float>();
        void CreditWhelpEnergy(ActorClock actor,float amount)
        {if(amount<=0||actor?.Unit==null)return;if(whelpEnergyTransactions.Contains(actor)){whelpEnergyRefunds.TryGetValue(actor,out var prior);whelpEnergyRefunds[actor]=prior+amount;}else actor.Unit.AddEnergy(amount);}
        void FlushWhelpEnergy(ActorClock actor)
        {whelpEnergyTransactions.Remove(actor);if(whelpEnergyRefunds.TryGetValue(actor,out var amount)){whelpEnergyRefunds.Remove(actor);actor.Unit.AddEnergy(amount);}}
        void RosieHeal(ActorClock caster,ActorClock recipient,int amount)
        {
            int version=caster.Unit.CombatResetVersion;
            Action<decimal> credit=healed=>{if(healed>0&&caster.Unit.CombatResetVersion==version)CreditWhelpEnergy(caster,V(caster,"rosie-healing-bloom","energyPerAlly",1));};
            if(eronyaCombat){float multiplier=Has(recipient,"bugaloo-healing")?1+V(recipient,"bugaloo-healing","bonusPercent",50)/100f:1;EronyaHealCore(caster,recipient,Mathf.RoundToInt(amount*multiplier),"rosie-healing-bloom",false,credit);}
            else{int before=recipient.Unit.CurrentHealth;Heal(recipient,amount);credit(recipient.Unit.CurrentHealth-before);}
        }
        ActorClock[] StenkoTargets(ActorClock actor)
        {
            int count=Math.Max(0,Mathf.RoundToInt(V(actor,"stenko-chain-lightning","targets",3)+(Has(actor,"stenko-more-targets")?V(actor,"stenko-more-targets","targetBonus",2):0)));
            float range=V(actor,"stenko-chain-lightning","range",10);
            return actors.Where(a=>a.Unit!=null&&a.Unit.IsAlive&&a.Unit.Side!=actor.Unit.Side&&!IsInvisible(a.Unit)&&a.Unit.CurrentCell!=null&&Distance(actor.Unit.CurrentCell,a.Unit.CurrentCell)<=range)
                .OrderBy(a=>Distance(actor.Unit.CurrentCell,a.Unit.CurrentCell)).ThenBy(a=>RingDistance(actor.Unit.CurrentCell,a.Unit.CurrentCell)).ThenBy(a=>a.Unit.UnitId,StringComparer.Ordinal).Take(count).ToArray();
        }
        bool CastStenkoLightning(ActorClock actor)
        {
            var targets=StenkoTargets(actor);if(targets.Length==0)return false;
            int damage=Math.Max(0,Mathf.RoundToInt(V(actor,"stenko-chain-lightning","damage",5)));
            foreach(var target in targets)pending.Add(new PendingImpact{Source=actor,Target=target.Unit,Damage=damage,Effect="stein-super",Super=true,Projectile=false,RequiresRange=false,ReleaseTick=tick,DueTick=tick});
            return true;
        }
        void ApplyStenkoStun(ActorClock source,ActorClock target)
        {
            int before=target.StunUntil;float duration=V(source,"stenko-chain-lightning","stunDuration",2.5f)+(Has(source,"stenko-longer-stun")?V(source,"stenko-longer-stun","extraDuration",1.5f):0);
            if(EronyaOwns(target))EronyaApplyStatus(source,target,EronyaStatusKind.Stun,"stenko-chain-lightning",1,EffectDurationTicks(duration));
            else Stun(target,EffectDurationTicks(duration),"electric");
            if(target.StunUntil>before)CreditWhelpEnergy(source,V(source,"stenko-chain-lightning","energyPerTarget",1));
            if(target.Unit.CurrentCell!=null)AreaEffect?.Invoke(source.Unit,"stein-lightning",new[]{target.Unit.CurrentCell});
        }
        sealed class SukaConsumption
        {public ActorClock Source,Recipient;public int SourceVersion,RecipientVersion;public BoardCell Cell;}
        readonly List<SukaConsumption> sukaConsumptions=new List<SukaConsumption>();
        void RecordSukaConsumption(BattleUnit recipient,BattleUnit source,int version)
        {
            var caster=source==null?null:Clock(source);var target=recipient==null?null:Clock(recipient);
            if(caster==null||target==null||Id(caster)!="suki"||source.CombatResetVersion!=version)return;
            sukaConsumptions.Add(new SukaConsumption{Source=caster,Recipient=target,SourceVersion=version,RecipientVersion=recipient.CombatResetVersion,Cell=recipient.CurrentCell});
        }
        void ResolveSukaConsumptionEvents()
        {
            int waves=0;
            while(sukaConsumptions.Count>0) {
            if(++waves>128)throw new InvalidOperationException("Non-terminating Suka shield consumption chain.");
            foreach(var e in sukaConsumptions.ToArray())
            {
                sukaConsumptions.Remove(e);if(e.Source.Unit==null||e.Recipient.Unit==null||e.Source.Unit.CombatResetVersion!=e.SourceVersion||e.Recipient.Unit.CombatResetVersion!=e.RecipientVersion)continue;
                if(Has(e.Source,"suka-shield-recharge"))CreditWhelpEnergy(e.Source,V(e.Source,"suka-shield-recharge","energy",2));
                if(Has(e.Source,"suka-shield-burst")&&e.Cell!=null)
                {
                    const string effect="suka-shield-burst";int damage=Math.Max(0,Mathf.RoundToInt(V(e.Source,effect,"damage",3)));
                    var cells=ResolveAbilityArea(e.Source,effect,e.Cell,PokrakBubbleCells(e.Cell.Coordinates,Mathf.RoundToInt(V(e.Source,effect,"width",3))).Select(p=>board.GetCell(p.x,p.y)).Where(c=>c!=null).ToArray());
                    foreach(var enemy in actors.ToArray())if(enemy.Unit!=null&&enemy.Unit.IsAlive&&enemy.Unit.Side!=e.Source.Unit.Side&&cells.Contains(enemy.Unit.CurrentCell))DirectDamage(e.Source,enemy,damage);
                    if(!HasEditedArea(e.Source,effect))AreaEffect?.Invoke(e.Source.Unit,effect,cells);
                }
            }
            if(eronyaCombat)EronyaFlushPackets();
            }
        }
        void BeginWhelpSupport()
        {
            sukaConsumptions.Clear();whelpEnergyTransactions.Clear();whelpEnergyRefunds.Clear();
            foreach(var actor in actors)if(Has(actor,"suka-opening-shield"))
                PrepareOpeningFlash(actor,"suka-opening-shield",() => OpenFishShields(actor));
            foreach(var actor in actors)if(Has(actor,"stenko-shared-recharge"))
                PrepareOpeningFlash(actor,"stenko-shared-recharge",() => ShareStenkoEnergy(actor));
        }
        void ShareStenkoEnergy(ActorClock source)
        {
            const string effect="stenko-shared-recharge";var center=source.Unit.CurrentCell;if(center==null)return;
            var fallback=board.GetAllCells().Where(c=>Math.Abs(c.X-center.X)+Math.Abs(c.Y-center.Y)<=1).ToArray();
            var cells=ResolveAbilityArea(source,effect,center,fallback);
            var allies=actors.Where(a=>a!=source&&a.Unit!=null&&a.Unit.IsAlive&&a.Unit.Side==source.Unit.Side&&cells.Contains(a.Unit.CurrentCell)).OrderBy(a=>a.Unit.UnitId,StringComparer.Ordinal).ToArray();
            int amount=Math.Max(0,Mathf.RoundToInt(V(source,effect,"energy",20))),share=amount/(allies.Length+1);
            foreach(var ally in allies)VisualGrantMana(ally,share);
            VisualGrantMana(source,amount-share*allies.Length);AbilityUsed?.Invoke(source.Unit,effect);
        }
    }
}
