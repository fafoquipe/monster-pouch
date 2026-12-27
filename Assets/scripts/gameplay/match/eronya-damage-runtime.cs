using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        private sealed class EronyaAttackContext
        {public ActorClock Source;public int SourceVersion,NextPacket;public long AttackId;public readonly HashSet<ActorClock> RechargedTargets=new HashSet<ActorClock>();public readonly List<EronyaMirrorPayload> MirrorPayloads=new List<EronyaMirrorPayload>();}
        private sealed class EronyaMirrorPayload{public ActorClock Target;public Action<ActorClock,ActorClock> Apply;}
        private void CaptureMirrorPayload(ActorClock source,ActorClock target,Action<ActorClock,ActorClock> apply)
        {if(eronyaAttackContext?.Source==source&&source.Unit.Side!=target.Unit.Side)eronyaAttackContext.MirrorPayloads.Add(new EronyaMirrorPayload{Target=target,Apply=apply});}
        private sealed class EronyaQueuedDamage
        {public EronyaHit Hit;public decimal Amount,LegacyShieldDamage;public bool PreciseReflection;public EronyaVitalLedger.Receipt Receipt;}
        private sealed class EronyaQueuedHeal
        {public ActorClock Source,Target;public int TargetVersion;public decimal Amount;public bool Persistent,Accepted,VisualRegeneration;public Action<decimal> Applied;}
        private EronyaAttackContext eronyaAttackContext;
        private readonly Dictionary<long,EronyaAttackContext> eronyaAttackContexts=new Dictionary<long,EronyaAttackContext>();
        private readonly List<EronyaQueuedDamage> eronyaDamageQueue=new List<EronyaQueuedDamage>();
        private readonly List<EronyaQueuedHeal> eronyaHealQueue=new List<EronyaQueuedHeal>();
        private void EronyaWithAttack(ActorClock source,long attackId,Action action)
        {
            if(!eronyaAttackContexts.TryGetValue(attackId,out var current))
                eronyaAttackContexts[attackId]=current=new EronyaAttackContext {Source=source,SourceVersion=source.Unit.CombatResetVersion,AttackId=attackId};
            var previous=eronyaAttackContext;eronyaAttackContext=current;
            try{action();}finally{eronyaAttackContext=previous;}
        }
        private EronyaHit EronyaDealDamage(ActorClock source,ActorClock target,float amount,
            string effectId,EronyaDamageOrigin origin=EronyaDamageOrigin.Ability,float armorPenetration=0,bool canReflect=true,bool execute=false)=>
            EronyaDealDamageCore(source,target,amount,effectId,origin,armorPenetration,canReflect,execute,false);
        private EronyaHit EronyaDealDamageCore(ActorClock source,ActorClock target,float amount,
            string effectId,EronyaDamageOrigin origin=EronyaDamageOrigin.Ability,float armorPenetration=0,bool canReflect=true,bool execute=false,bool preciseReflection=false,bool preciseAttack=false,decimal? preciseAmount=null,
            BasicEnergyCredit basicEnergy=null)
        {
            // Zero damage still makes contact: independent control/burn payloads remain valid.
            var hit=new EronyaHit {Source=source,Target=target,EffectId=effectId,Origin=origin};
            if(!EronyaValidActor(target)||source?.Unit==null||source.Unit.CombatResetVersion!=source.UnitResetVersion||
                source.Unit.Side==target.Unit.Side||target.Unit.IsFlying||target.Unit.IsProtectedDuringJump||amount<0||float.IsNaN(amount)||float.IsInfinity(amount))return hit;
            bool attack=origin==EronyaDamageOrigin.Basic||origin==EronyaDamageOrigin.Ability;
            if(target.Unit.IsUnderground&&attack)return hit;
            EronyaAttackContext context=attack&&eronyaAttackContext?.Source==source&&eronyaAttackContext.SourceVersion==source.Unit.CombatResetVersion?eronyaAttackContext:null;
            long attackId=context?.AttackId??++eronyaAttackSequence;
            if(attack&&context==null)eronyaAttackContexts[attackId]=context=new EronyaAttackContext {Source=source,SourceVersion=source.Unit.CombatResetVersion,AttackId=attackId};
            var request=new EronyaDamage {Source=source,Target=target,EffectId=effectId,Origin=origin,Amount=amount,
                CanReflect=canReflect&&origin!=EronyaDamageOrigin.Reflection,IsAttack=attack,
                AttackId=attackId,EventId=++eronyaEventSequence,PacketIndex=context==null?0:context.NextPacket++,
                SourceResetVersion=source.Unit.CombatResetVersion,TargetResetVersion=target.Unit.CombatResetVersion};
            var defender=EronyaState(target);var attacker=EronyaState(source);
            if(origin!=EronyaDamageOrigin.Absorption)attacker.Module?.BeforeOutgoing?.Invoke(request);defender.Module?.BeforeDamage?.Invoke(request);
            hit.EventId=request.EventId;hit.AttackId=attackId;hit.PacketIndex=request.PacketIndex;hit.IsAttack=attack;
            hit.SourceResetVersion=request.SourceResetVersion;hit.TargetResetVersion=request.TargetResetVersion;
            hit.CanReflect=request.CanReflect;hit.ValidContact=true;hit.ShieldBreakerVisual=request.ShieldBreakerVisual;hit.IsolationVisual=request.IsolationVisual;
            decimal raw=Math.Max(0m,preciseAmount.HasValue&&request.Amount==(float)preciseAmount.Value?preciseAmount.Value:(decimal)request.Amount);
            if (!execute && origin != EronyaDamageOrigin.Reflection && origin != EronyaDamageOrigin.Absorption) raw = RuleWeakenedDamage(source, raw) * (decimal)OffensiveFactor;
            decimal reduction=EronyaMagnitude(target,EronyaStatusKind.DamageReduction);
            string reductionId=defender.Statuses.TryGetValue(EronyaStatusKind.DamageReduction,out var reductionSlot)&&reductionSlot.Active(tick)?reductionSlot.EffectId:null;
            decimal requested=EronyaMechanics.Clamp((decimal)(request.Reduction * DefensiveFactor),0m,EronyaMechanics.ReductionCap);
            if(requested>reduction){reduction=requested;reductionId=request.ReductionEffectId;}
            reduction=EronyaMechanics.Clamp(reduction,0m,EronyaMechanics.ReductionCap);
            decimal external=(decimal)ExternalReduction(target);
            if(external>reduction){reduction=external;reductionId=target.DamageReductionId;}
            reduction=execute?0m:reduction;
            // The origin retains reflection safeguards; saved physical/magical flags
            // no longer choose armor, reductions, packet routing or block counters.
            bool reflected=origin==EronyaDamageOrigin.Reflection;
            // Eronya damage remains fractional after reduction, including packets
            // received from or sent to Legacy actors. Legacy-to-Legacy rounding
            // keeps its existing contract even when a spectator enables this adapter.
            bool exactIncoming=preciseAttack||EronyaOwns(source)||EronyaOwns(target);
            decimal beforeReduction=execute?raw:reflected?(preciseReflection?raw:ReflectedIncomingWithReduction(EronyaMechanics.Display(raw),0)):
                exactIncoming?IncomingWithDefenseExact(target,raw,0):IncomingWithDefense(target,raw,0);
            decimal reduced=execute?raw:reflected?(preciseReflection?raw*(1m-reduction):ReflectedIncomingWithReduction(EronyaMechanics.Display(raw),(float)reduction)):
                exactIncoming?IncomingWithDefenseExact(target,raw,(float)reduction):IncomingWithDefense(target,raw,(float)reduction);
            bool cancelled=request.Cancel||attacker.DamageSuppressed.Active(tick)||target.InvulnerableUntil>tick;
            hit.ReductionEffectId=reductionId;
            hit.PreciseOwnReductionPrevented=cancelled?0m:beforeReduction-reduced;
            hit.PrecisePreventedDamage=cancelled?beforeReduction:beforeReduction-reduced;
            hit.PreventedDamage=EronyaMechanics.Display(hit.PrecisePreventedDamage);
            decimal beforeSharing=reduced;
            if(!cancelled)reduced=RedirectBugrumDamage(source,target,reduced,origin,execute);
            if(!cancelled&&origin!=EronyaDamageOrigin.Reflection&&raw>0m&&beforeSharing>0m)
                QueueReflectedMoon(target,source,raw*reduced/beforeSharing);
            hit.Landed=!cancelled&&reduced>0m;
            if(hit.Landed&&origin==EronyaDamageOrigin.Ability&&effectId==source.Unit.BaseStats.EnergyAbilityEffectId&&context!=null&&context.RechargedTargets.Add(target))
                EronyaAddMana(source,V(source,effectId,"rechargePerTarget",0));
            if(hit.Landed&&origin==EronyaDamageOrigin.Basic&&!source.Unit.BaseStats.BasicEffectsAuthored&&Id(source)=="jabalinero")ApplyZarekSlow(source,target);
            eronyaDamageQueue.Add(new EronyaQueuedDamage {Hit=hit,Amount=cancelled?0m:reduced,PreciseReflection=preciseReflection||reduced%1m!=0m||origin==EronyaDamageOrigin.Absorption});
            if(origin==EronyaDamageOrigin.Basic&&hit.ValidContact&&basicEffectDispatchDepth==0)ApplyAuthoredBasicEffects(source,target);
            if(origin==EronyaDamageOrigin.Basic&&hit.Landed) {
                if(!source.Unit.BaseStats.BasicEffectsAuthored&&EronyaOwns(source)){if(source.Unit.BaseStats.BasicEnergyDrain>0)EronyaDrainMana(target,source.Unit.BaseStats.BasicEnergyDrain);if(source.Unit.BaseStats.BasicDisarmDuration>0)ApplyBasicDisarm(source,target,source.Unit.BaseStats.BasicDisarmDuration);}
                if(!source.Unit.BaseStats.BasicEffectsAuthored&&source.Unit.BaseStats.BasicBurnDamage>0&&source.Unit.BaseStats.BasicBurnDuration>0)
                    SeryaBurn(source,source,target,source.Unit.BaseStats.BasicBurnDamage,source.Unit.BaseStats.BasicBurnDuration,false);
                SeryaAlliedBasic(source,target);
                if(!source.Unit.BaseStats.BasicEffectsAuthored&&source.Unit.BaseStats.BasicStunDuration>0)EronyaApplyStatus(source,target,EronyaStatusKind.Stun,
                    Id(source)+"-basic-stun",1,EffectDurationTicks(source.Unit.BaseStats.BasicStunDuration));
            }
            if(origin==EronyaDamageOrigin.Basic&&hit.Landed&&attacker.LandedBasics.Add(attackId))
            {
                if(basicEnergy!=null)ResolveBasicEnergy(source,basicEnergy,atRelease:false);
                else if(attacker.Mana!=null&&!AlveyrBlocksNormalEnergy(source)&&attacker.Mana.CreditBasic(attackId,true,true))
                    EronyaSyncMana(source);
                EronyaWithAttack(source,attackId,()=>attacker.Module?.BasicImpact?.Invoke(hit));
                if(!IsPinnyEscalation(source)&&!CurrentPalko(source))RuleTrigger(source,EffectTrigger.BasicHits);
            }
            return hit;
        }
        private int EronyaHeal(ActorClock source,ActorClock target,int amount,string effectId) =>
            EronyaHealCore(source,target,amount,effectId,false);
        private int EronyaHealPersistent(ActorClock source,ActorClock target,int amount,string effectId) =>
            EronyaHealCore(source,target,amount,effectId,true);
        private int EronyaHealCore(ActorClock source,ActorClock target,int amount,string effectId,bool persistent,Action<decimal> applied=null)=>
            EronyaHealPreciseCore(source,target,amount,effectId,persistent,applied);
        private int EronyaHealPreciseCore(ActorClock source,ActorClock target,decimal amount,string effectId,bool persistent,Action<decimal> applied=null)
        {
            if(!EronyaValidActor(target)||!SummonCombatRules.CanReceiveHealing(target.Unit.Category,target.Unit.IsCombatSummon)||(!persistent&&target.Unit.IsProtectedDuringJump)||amount<=0)return 0;
            decimal effective=EronyaMechanics.HealAmount(amount * (decimal)DefensiveFactor,EronyaAntiHeal(target));
            eronyaHealQueue.Add(new EronyaQueuedHeal {Source=source,Target=target,TargetVersion=target.Unit.CombatResetVersion,Amount=effective,Persistent=persistent,Applied=applied,VisualRegeneration=persistent||CurrentHealingIsRegeneration});
            return EronyaMechanics.Display(effective);
        }
        private long EronyaShield(ActorClock source,ActorClock target,string effectId,int amount,int durationTicks)
        {
            if(!EronyaValidActor(target)||target.Unit.IsProtectedDuringJump||source?.Unit==null||amount<=0||durationTicks<=0)return 0;
            durationTicks = FrenzyDuration(RuleEffectId.AbsorptionShield, durationTicks);
            if (durationTicks <= 0) return 0;
            if (durationTicks == int.MaxValue) durationTicks -= tick;
            var state=EronyaState(target);var before=state.Shields.Layers.FirstOrDefault();long revision=before?.ApplicationRevision??0;
            decimal strength = amount * (decimal)DefensiveFactor;
            if (strength <= 0m) return 0;
            var layer=state.Shields.Grant(source.Unit.UnitId,source.Unit.CombatResetVersion,target.Unit.CombatResetVersion,effectId,
                strength,target.Unit.BaseStats.MaxHealth,tick,durationTicks);
            if(!ReferenceEquals(layer,before))layer.InstanceId=++eronyaInstanceSequence;
            if(!ReferenceEquals(layer,before)||layer.ApplicationRevision!=revision)state.Revision++;
            return layer.InstanceId;
        }
        private void EronyaSettlePackets()
        {
            var vitals=new Dictionary<ActorClock,EronyaVitalLedger>();
            EronyaVitalLedger Get(ActorClock actor)
            {if(!vitals.TryGetValue(actor,out var ledger))vitals[actor]=ledger=new EronyaVitalLedger(EronyaMaxHealth(actor),EronyaHealth(actor),EronyaState(actor).Shields);return ledger;}
            var packets=eronyaDamageQueue.ToArray();eronyaDamageQueue.Clear();
            var heals=eronyaHealQueue.ToArray();eronyaHealQueue.Clear();
            foreach(var packet in packets)
                if(packet.Hit.Target.Unit.CombatResetVersion==packet.Hit.TargetResetVersion&&EronyaValidActor(packet.Hit.Target)&&!packet.Hit.Target.Unit.IsProtectedDuringJump)
                {
                    decimal remaining=EronyaAbsorbLegacyShield(packet.Hit.Target.Unit,packet.Amount);
                    packet.LegacyShieldDamage=packet.Amount-remaining;
                    packet.Receipt=Get(packet.Hit.Target).Damage(packet.Hit.EventId,remaining);
                }
            foreach(var heal in heals)
                if(heal.Target.Unit.CombatResetVersion==heal.TargetVersion&&EronyaValidActor(heal.Target)&&(heal.Persistent||!heal.Target.Unit.IsProtectedDuringJump)){Get(heal.Target).Heal(heal.Amount);heal.Accepted=true;}
            foreach(var pair in vitals)
            {
                decimal before=EronyaHealth(pair.Key),shieldBefore=EronyaState(pair.Key).Shields.Total;pair.Value.Commit();
                if(EronyaOwns(pair.Key))pair.Key.Unit.SetPreciseCombatHealth(pair.Value.Health);
                else if(pair.Value.Health<before)
                {
                    decimal applied=packets.Any(p=>p.Hit.Target==pair.Key&&p.PreciseReflection)
                        ?ApplyPreciseCombatDamage(pair.Key,before-pair.Value.Health)
                        :ApplyCombatDamage(pair.Key,EronyaMechanics.Display(before-pair.Value.Health));
                    // Kazuru's last halo can reduce the settled net health loss.
                    decimal prevented=Math.Max(0m,before-pair.Value.Health-applied);
                    foreach(var packet in packets.Where(p=>p.Hit.Target==pair.Key&&p.Receipt!=null).OrderByDescending(p=>p.Hit.EventId))
                    {decimal cut=Math.Min(prevented,packet.Receipt.HealthDamage);packet.Receipt.HealthDamage-=cut;prevented-=cut;}
                }
                else if(pair.Value.Health>before&&!pair.Key.Unit.IsRoundFrozen&&pair.Key.Unit.IsAlive)
                    pair.Key.Unit.SetPreciseCombatHealth(pair.Value.Health);
                if(pair.Value.Health!=before||shieldBefore!=EronyaState(pair.Key).Shields.Total){lastChangeTick=tick;EronyaState(pair.Key).Revision++;}
                decimal healingApplied=Math.Max(0m,EronyaHealth(pair.Key)-before+packets.Where(p=>p.Hit.Target==pair.Key&&p.Receipt!=null).Sum(p=>p.Receipt.HealthDamage));
                foreach(var heal in heals.Where(h=>h.Accepted&&h.Target==pair.Key&&h.TargetVersion==pair.Key.Unit.CombatResetVersion)) {
                    decimal amount=Math.Min(healingApplied,heal.Amount);healingApplied-=amount;heal.Applied?.Invoke(amount);if(amount>0m)NotifyHealingVisual(pair.Key,heal.VisualRegeneration);
                }
                if(EronyaHealth(pair.Key)>before){Healed?.Invoke(pair.Key.Unit,EronyaMechanics.Display(EronyaHealth(pair.Key)-before));AlveyrHealed(pair.Key);}
            }
            // Match Bugrum's existing legacy settlement: one grant per recipient
            // for simultaneous attack packets; each direct periodic application is separate.
            foreach(var group in packets.Where(p=>p.Receipt!=null&&p.Receipt.HealthDamage>0m)
                .GroupBy(p=>p.Hit.Target))
            {
                if(Id(group.Key)=="suki"||Id(group.Key)=="pokrak")continue;
                int credits=group.Count(p=>p.Hit.Origin==EronyaDamageOrigin.Periodic)+
                    (group.Any(p=>p.Hit.Origin!=EronyaDamageOrigin.Periodic)?1:0);
                for(int i=0;i<credits;i++)CreditReceivedDamageEnergy(group.Key);
            }
            foreach(var packet in packets.OrderBy(p=>p.Hit.EventId))
            {
                var hit=packet.Hit;if(packet.Receipt==null){hit.ValidContact=false;continue;}
                hit.PreciseHealthDamage=packet.Receipt.HealthDamage;hit.PreciseShieldDamage=packet.Receipt.ShieldDamage+packet.LegacyShieldDamage;
                hit.HealthDamage=EronyaMechanics.Display(hit.PreciseHealthDamage);hit.ShieldDamage=EronyaMechanics.Display(hit.PreciseShieldDamage);hit.Settled=true;hit.SettledTick=tick;
                if(hit.PreciseHealthDamage+hit.PreciseShieldDamage>0m)
                {
                    if(hit.ShieldBreakerVisual)NotifyEffectVisual(hit.Target,"breaker");
                    if(hit.IsolationVisual)NotifyEffectVisual(hit.Target,"isolation");
                    if(hit.Origin==EronyaDamageOrigin.Absorption){NotifyEffectVisual(hit.Target,"absorb");if(hit.VisualAbsorbedAlly!=null)NotifyEffectVisual(hit.VisualAbsorbedAlly,"absorb");}
                    if(hit.Origin==EronyaDamageOrigin.Periodic&&hit.EffectId=="veldor-harmful-seeds")NotifyEffectVisual(hit.Target,"dot");
                }
                // Capture before settled callbacks can displace the recipient. Presentation only.
                var presentation=CaptureImpactPresentation(hit.Source.Unit,hit.Target.Unit,hit.EffectId,
                    hit.Origin==EronyaDamageOrigin.Ability,hit.Origin==EronyaDamageOrigin.Periodic,
                    hit.PreciseHealthDamage+hit.PreciseShieldDamage>0m,hit.Origin==EronyaDamageOrigin.Basic);
                WithImpactPresentation(presentation,()=>
                {
                EronyaRecordDamage(hit);
                EronyaState(hit.Target).Module?.AfterDamage?.Invoke(hit);
                ReflectMaraHit(hit);
                if(hit.Source.Unit.CombatResetVersion==hit.SourceResetVersion)
                {
                    var module=EronyaState(hit.Source).Module;
                    if(hit.PreciseHealthDamage+hit.PreciseShieldDamage>0m)
                    {
                        hit.Target.LastDamager=hit.Source.Unit;eronyaLastHits[hit.Target]=hit;module?.AfterOwnDamage?.Invoke(hit);
                        if(Id(hit.Target)=="suki"||Id(hit.Target)=="pokrak")
                            CreditReceivedDamageEnergy(hit.Target);
                    }
                    module?.AfterOwnImpact?.Invoke(hit);
                }
                Impacted?.Invoke(hit.Source.Unit,hit.Target.Unit,hit.HealthDamage+hit.ShieldDamage);
                });
            }
        }
        private void CreditReceivedDamageEnergy(ActorClock actor)
        {
            if(AlveyrBlocksNormalEnergy(actor))return;
            // BattleUnit owns alive/locked/opening/frozen/capacity semantics.
            actor.Unit.AddEnergy(actor.Unit.BaseStats.EnergyOnDamage);
            if(eronyaStates.TryGetValue(actor,out var state)&&state.ResetVersion==actor.Unit.CombatResetVersion&&state.Mana!=null)
                state.Mana.Add((decimal)actor.Unit.Energy-state.Mana.Value);
        }
    }
}
