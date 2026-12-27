using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Gameplay.Match
{
    // Faction-owned staging. All combat mutations go through the central API.
    // Contract 1.8. Post-damage effects run only on the settled valid primary packet.
    public sealed partial class CombatSimulation
    {
        private const string EronyaAireolaWinds = "alveyr-escudo-de-los-vientos";
        private const string EronyaAireolaDiscipline = "alveyr-viento-disciplinado";
        private const string EronyaAireolaCloudStep = "alveyr-paso-de-nube";
        private const string EronyaAireolaSphere = "zephalontropo-esfera-comprimida";
        private const string EronyaAireolaExpanded = "zephalontropo-carga-expandida";
        private const string EronyaAireolaShock = "zephalontropo-onda-de-choque";
        private const string EronyaAireolaTempo = "alboguera-compas-ascendente";
        private const string EronyaAireolaProtection = "alboguera-armonia-protectora";
        private const string EronyaAireolaSustain = "alboguera-final-sostenido";
        private const string EronyaAireolaGale = "palista-golpe-de-vendaval";

        private sealed class EronyaAireolaActorState
        {
            public int ResetVersion;
            public int WindsAppliedTick, WindsUntil;
            public long WindsInstanceId, WindsRevision;
            public decimal ReceivedDamage;
            public decimal ManaGranted;
        }
        private readonly Dictionary<ActorClock, EronyaAireolaActorState> EronyaAireolaStates =
            new Dictionary<ActorClock, EronyaAireolaActorState>();
        private readonly HashSet<long> EronyaAireolaProcessedImpacts = new HashSet<long>();

        private static bool EronyaAireolaOwns(ActorClock actor)
        {
            string id = Id(actor);
            return id == "alveyr" || id == "zephalontropo" || id == "alboguera" || id == "palista";
        }

        private EronyaAireolaActorState EronyaAireolaState(ActorClock actor)
        {
            if (actor?.Unit == null) return null;
            return EronyaAireolaStates.TryGetValue(actor, out var value) &&
                value.ResetVersion == actor.Unit.CombatResetVersion ? value : null;
        }

        private static int EronyaAireolaInteger(ActorClock actor, string effect, string key, float fallback) =>
            Math.Max(0, (int)Math.Round(V(actor, effect, key, fallback), MidpointRounding.AwayFromZero));
        private int EronyaAireolaTicks(ActorClock actor, string effect, string key, float fallback) =>
            FactionParameterTicks(key, V(actor, effect, key, fallback));

        private void EronyaAireolaBegin(ActorClock actor)
        {
            if (!EronyaAireolaOwns(actor)) return;
            EronyaAireolaStates[actor] = new EronyaAireolaActorState { ResetVersion = actor.Unit.CombatResetVersion };
            BeginAlvora(actor);
            if (Id(actor) == "alboguera"&&!CurrentAlvora(actor))
            {
                const string effect = "alboguera-afinacion";
                var allies = SelectAbilityArea(actor,effect,actor.Unit.CurrentCell,actor.Unit.Side,
                    ()=>EronyaAllies(actor,1,false),includeSource:false,excluded:actor.Unit.CurrentCell);
                PrepareOpeningFlash(actor,effect,() => {
                    foreach(var ally in allies)if(EronyaValidActor(ally))VisualGrantMana(ally,V(actor,effect,"mana",10));
                    EronyaEmitAbility(actor,effect,allies.Where(EronyaValidActor).Select(a=>a.Unit.CurrentCell).ToArray());
                });
            }
            // Palista's stun immunity is enforced by core before control side effects.
        }

        private bool EronyaAireolaWindsActive(ActorClock actor)
        {
            var state = EronyaAireolaState(actor);
            return state != null && state.WindsUntil > EronyaNowTick;
        }

        // The super can still reflect after another reduction wins the slot or Frenzy
        // shortens its protection. Read the cast's clock without creating a status.
        public bool TryCaptureAireolaWinds(MonsterPouch.Gameplay.Units.BattleUnit unit, out CombatStatusSnapshot snapshot)
        {
            snapshot = default;
            var actor = unit == null ? null : Clock(unit);
            var winds = EronyaAireolaState(actor);
            if (!begun || Finished || winds == null || !unit.IsAlive || unit.IsReviving || winds.WindsUntil <= tick) return false;
            float reduction = 0f;
            if (eronyaStates.TryGetValue(actor, out var state) &&
                state.Statuses.TryGetValue(EronyaStatusKind.DamageReduction, out var slot) &&
                slot.Active(tick) && slot.EffectId == EronyaAireolaWinds)
                reduction = (float)slot.Magnitude;
            else if (!InFrenzy)
                reduction = V(actor,EronyaAireolaWinds,"reduction",.4f);
            snapshot = new CombatStatusSnapshot("damage-reduction", EronyaAireolaWinds, unit.UnitId, winds.WindsInstanceId,
                unit.CombatResetVersion, winds.WindsAppliedTick, winds.WindsUntil, 0, reduction, tick, winds.WindsRevision);
            return true;
        }

        private void EronyaAireolaFinishWinds(ActorClock actor)
        {
            var state = EronyaAireolaState(actor);
            if (state == null || state.WindsUntil == 0 || state.WindsUntil > EronyaNowTick) return;
            state.WindsUntil = 0;
            state.ReceivedDamage = state.ManaGranted = 0m;
        }
        private void EronyaAireolaTick(ActorClock actor)
        {
            EronyaAireolaFinishWinds(actor);
        }
        // Only settled enemy impacts belonging to this super can refund its energy.
        // The allowance is per release and independent of the unit's energy-bar capacity.
        private void AlveyrSuperImpact(ActorClock source, EronyaHit hit)
        {
            if (Id(source) != "alveyr" || !EronyaHasTrick(source,0) || !EronyaValidActor(source) ||
                !EronyaAireolaWindsActive(source) || hit == null || !hit.Settled || !hit.ValidContact ||
                !hit.Landed || hit.EffectId != EronyaAireolaWinds || hit.Source != source ||
                (hit.Origin != EronyaDamageOrigin.Reflection && hit.Origin != EronyaDamageOrigin.Ability) ||
                hit.SourceResetVersion != source.Unit.CombatResetVersion || hit.Target?.Unit == null ||
                hit.Target.Unit.CombatResetVersion != hit.TargetResetVersion ||
                hit.Target.Unit.Side == source.Unit.Side || hit.PreciseHealthDamage + hit.PreciseShieldDamage <= 0m)
                return;
            if (!EronyaAireolaProcessedImpacts.Add(hit.EventId)) return;
            var state = EronyaAireolaState(source);
            decimal cap = (decimal)V(source,EronyaAireolaCloudStep,"manaPerCastCap",12);
            decimal amount = Math.Min((decimal)V(source,EronyaAireolaCloudStep,"energyPerImpact",2),
                Math.Max(0m,cap-state.ManaGranted));
            if (amount <= 0m) return;
            state.ManaGranted += amount;
            AlveyrGrantTrickEnergy(source,(float)amount);
        }
        private bool AlveyrBlocksNormalEnergy(ActorClock actor) => Id(actor)=="alveyr"&&EronyaAireolaWindsActive(actor);
        private void AlveyrGrantTrickEnergy(ActorClock actor,float amount)
        {
            if(!EronyaValidActor(actor)||amount<=0)return;
            var state=EronyaState(actor);if(state.Mana==null)return;
            state.Mana.Add((decimal)amount);EronyaSyncMana(actor);
        }
        private void AlveyrHealed(ActorClock actor)
        {
            if(Id(actor)=="alveyr"&&EronyaHasTrick(actor,1))
                AlveyrGrantTrickEnergy(actor,V(actor,EronyaAireolaDiscipline,"energyOnHeal",1));
        }
        private void EronyaAireolaEndTick(ActorClock actor) { EronyaAireolaFinishWinds(actor); }

        private bool EronyaAireolaTryPlanCast(ActorClock actor, out EronyaCastPlan plan)
        {
            plan = null;
            if (actor?.Unit == null || !actor.Unit.IsAlive) return false;
            ActorClock target;
            switch (Id(actor))
            {
                case "alveyr":
                    if (EronyaAireolaWindsActive(actor)) return false;
                    plan = new EronyaCastPlan { EffectId = EronyaAireolaWinds, Target = actor.Unit };
                    return true;
                case "zephalontropo":
                    target = ZephTargets(actor).FirstOrDefault();
                    if (target != null) plan = new EronyaCastPlan { EffectId = EronyaAireolaSphere, Target = target.Unit };
                    break;
                case "alboguera":
                    if(CurrentAlvora(actor))return false;
                    target = EronyaHighestBasicDamageAlly(actor, EronyaAireolaInteger(actor, EronyaAireolaTempo, "range", 4));
                    if (target != null) plan = new EronyaCastPlan { EffectId = EronyaAireolaTempo, Target = target.Unit };
                    break;
                case "palista":
                    var basic = EronyaSelectBasicAction(actor);
                    target = basic.Status == CombatTargetSelectionStatus.ReadyToAttack ? Clock(basic.Target) : null;
                    if (target != null) plan = new EronyaCastPlan { EffectId = CurrentPalko(actor)?PalkoBurst:EronyaAireolaGale, Target = target.Unit };
                    break;
            }
            return plan != null;
        }

        private void EronyaAireolaResolveCast(ActorClock actor, EronyaCastPlan plan)
        {
            if (plan == null || actor?.Unit == null || !actor.Unit.IsAlive) return;
            switch (Id(actor))
            {
                case "alveyr": EronyaAireolaReleaseWinds(actor); break;
                case "zephalontropo": EronyaAireolaReleaseSphere(actor, Clock(plan.Target)); break;
                case "alboguera": EronyaAireolaReleaseTempo(actor, Clock(plan.Target)); break;
                case "palista": if(CurrentPalko(actor))ReleasePalkoBurst(actor);else EronyaAireolaReleaseGale(actor, Clock(plan.Target)); break;
            }
        }

        private void EronyaAireolaReleaseWinds(ActorClock actor)
        {
            EronyaAireolaFinishWinds(actor);
            var state = EronyaAireolaState(actor);
            if (state == null || EronyaAireolaWindsActive(actor)) return;
            int duration = EronyaAireolaTicks(actor, EronyaAireolaWinds, "duration", 5);
            state.WindsAppliedTick = EronyaNowTick;
            state.WindsUntil = EronyaNowTick + duration;
            state.ReceivedDamage = state.ManaGranted = 0m;
            bool granted = EronyaApplyStatus(actor,actor,EronyaStatusKind.DamageReduction,EronyaAireolaWinds,V(actor,EronyaAireolaWinds,"reduction",.4f),duration);
            // Preserve the original application even if the slot is replaced later.
            // A blocked reduction borrows the actor identity without consuming combat IDs.
            var protection = granted ? EronyaSlot(actor,EronyaStatusKind.DamageReduction) : null;
            state.WindsInstanceId = protection?.InstanceId ?? EronyaState(actor).Identity;
            state.WindsRevision = protection?.ApplicationRevision ?? (1L + tick);

            var reachable = SelectAbilityArea(actor,EronyaAireolaWinds,actor.Unit.CurrentCell,
                actor.Unit.Side==BoardSide.Blue?BoardSide.Red:BoardSide.Blue,
                ()=>EronyaEnemies(actor,4).Where(e=>Math.Max(Math.Abs(e.Unit.CurrentCell.X-actor.Unit.CurrentCell.X),
                    Math.Abs(e.Unit.CurrentCell.Y-actor.Unit.CurrentCell.Y))<=EronyaAireolaInteger(actor,EronyaAireolaWinds,"radius",2)).ToList());
            foreach (var enemy in reachable)
                EronyaApplyStatus(actor, enemy, EronyaStatusKind.Taunt, EronyaAireolaWinds, 1, duration);
            if (Has(actor, "alveyr-circulo-de-calma"))
                foreach (var ally in SelectAbilityArea(actor,"alveyr-circulo-de-calma",actor.Unit.CurrentCell,actor.Unit.Side,
                    ()=>EronyaAllies(actor,EronyaAireolaInteger(actor,"alveyr-circulo-de-calma","radius",2)),includeSource:true)) EronyaCleanse(ally);
            EronyaEmitAbility(actor, EronyaAireolaWinds,
                reachable.Select(e => e.Unit.CurrentCell).Concat(new[] { actor.Unit.CurrentCell }).ToArray());
        }

        private List<ActorClock> ZephTargets(ActorClock actor)
        {
            int range=EronyaAireolaInteger(actor,EronyaAireolaSphere,"range",7);
            return EronyaEnemies(actor,int.MaxValue).Where(e=>CombatTargetSelector.IsInAttackRange(actor.Unit.CurrentCell,e.Unit.CurrentCell,range)).ToList();
        }
        private void EronyaAireolaReleaseSphere(ActorClock actor,ActorClock primary)
        {
            int count=1+(EronyaHasTrick(actor,1)?EronyaAireolaInteger(actor,EronyaAireolaExpanded,"extraProjectiles",1):0);
            foreach(var target in ZephTargets(actor).Take(count))
                EronyaQueueAreaProjectile(actor,target,EronyaAireolaSphere,cell=>ZephImpact(actor,target,cell));
        }
        private void EronyaAireolaImpactSphere(ActorClock actor,ActorClock primary)=>ZephImpact(actor,primary,primary.Unit.CurrentCell);
        private void ZephImpact(ActorClock actor,ActorClock primary,BoardCell center)
        {
            if(center==null)return;
            float damage=V(actor,EronyaAireolaSphere,"damage",12);
            EronyaDealDamage(actor,primary,damage,EronyaAireolaSphere);
            if(EronyaHasTrick(actor,0))
            {
                const string burst="zephalontropo-camara-de-precision";
                var square=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=EronyaAireolaInteger(actor,burst,"width",3),IncludeCenter=true};
                foreach(var enemy in SelectAbilityArea(actor,burst,center,primary.Unit.Side,
                    ()=>EronyaEnemies(actor,int.MaxValue).Where(e=>AbilityAreaResolver.Contains(square,e.Unit.CurrentCell.X-center.X,e.Unit.CurrentCell.Y-center.Y)).ToList()))
                    if(enemy!=primary)EronyaDealDamage(actor,enemy,damage,EronyaAireolaSphere);
            }
            if(EronyaValidActor(primary))EronyaPush(actor,primary,EronyaAireolaInteger(actor,EronyaAireolaSphere,"pushCells",2),V(actor,EronyaAireolaSphere,"pushTravelSeconds",.3f));
            EronyaEmitAbility(actor,EronyaAireolaSphere,new[]{center});
        }

        private void EronyaAireolaReleaseTempo(ActorClock actor, ActorClock primary)
        {
            if (primary == null || !primary.Unit.IsAlive) return;
            bool sustained = Has(actor, EronyaAireolaSustain);
            int duration = EronyaAireolaTicks(actor, sustained ? EronyaAireolaSustain : EronyaAireolaTempo,
                "duration", sustained ? 6 : 4);
            var affected = SelectAbilityArea(actor,EronyaAireolaTempo,primary.Unit.CurrentCell,actor.Unit.Side,()=>
                EronyaInRadius(primary.Unit.CurrentCell,actor.Unit.Side,EronyaAireolaInteger(actor,EronyaAireolaTempo,"radius",1)));
            foreach (var ally in affected)
            {
                float haste = V(actor, EronyaAireolaTempo, "attackSpeed", .2f);
                if (Has(actor, "alboguera-tempo-vivo"))
                    haste = V(actor, "alboguera-tempo-vivo", ally == primary ? "primaryAttackSpeed" : "secondaryAttackSpeed", ally == primary ? .3f : .2f);
                EronyaApplyStatus(actor, ally, EronyaStatusKind.AttackSpeed, EronyaAireolaTempo, haste, duration);
                if (Has(actor, EronyaAireolaProtection))
                    EronyaShield(actor, ally, EronyaAireolaProtection,
                        EronyaAireolaInteger(actor, EronyaAireolaProtection, "shield", 7),
                        sustained ? duration : EronyaAireolaTicks(actor, EronyaAireolaProtection, "duration", 4));
            }
            EronyaEmitAbility(actor, EronyaAireolaTempo, affected.Select(a => a.Unit.CurrentCell).ToArray());
        }

        private void EronyaAireolaReleaseGale(ActorClock actor, ActorClock target)
        {
            if (target == null || !target.Unit.IsAlive) return;
            const string firm = "palista-palma-firme";
            EronyaDealDamage(actor, target, V(actor, Has(actor, firm) ? firm : EronyaAireolaGale, "damage", Has(actor, firm) ? 16 : 12),
                EronyaAireolaGale);
            EronyaEmitAbility(actor, EronyaAireolaGale, new[] { target.Unit.CurrentCell });
        }

        private void EronyaAireolaBeforeOutgoing(ActorClock source, EronyaDamage damage)
        {
            float visualBefore=damage.Amount;
            PalkoBeforeOutgoing(source,damage);
            if(Id(source)!="zephalontropo"||!EronyaHasTrick(source,2)||!EronyaHasTemporaryShield(damage.Target))return;
            if(damage.Origin==EronyaDamageOrigin.Basic)damage.Amount*=1+V(source,EronyaAireolaShock,"basicShieldPercent",50)/100f;
            else if(damage.EffectId==EronyaAireolaSphere)damage.Amount*=1+V(source,EronyaAireolaShock,"superShieldPercent",100)/100f;
                    if(damage.Amount>visualBefore)damage.ShieldBreakerVisual=true;
        }

        private void EronyaAireolaBeforeDamage(ActorClock defender, EronyaDamage damage)
        {
            if (Id(defender) != "alveyr" || !EronyaAireolaWindsActive(defender)) return;
            var protection = EronyaSlot(defender, EronyaStatusKind.DamageReduction);
            if (InFrenzy && (!protection.Active(tick) || protection.EffectId != EronyaAireolaWinds)) return;
            damage.Reduction = V(defender,EronyaAireolaWinds,"reduction",.4f);
            damage.ReductionEffectId = EronyaAireolaWinds;
        }

        private void EronyaAireolaAfterDamage(ActorClock defender, EronyaHit hit)
        {
            if (Id(defender) != "alveyr" || !EronyaAireolaWindsActive(defender)) return;
            if(hit.CanReflect&&hit.PreciseHealthDamage+hit.PreciseShieldDamage>0m)
            {
                var target=EronyaEnemies(defender,int.MaxValue).FirstOrDefault();
                if(target!=null)EronyaDealDamage(defender,target,
                    (float)(hit.PreciseHealthDamage+hit.PreciseShieldDamage)*V(defender,EronyaAireolaWinds,"reflectPercent",100)/100f,
                    EronyaAireolaWinds,EronyaDamageOrigin.Reflection,0,false);
            }
        }

        private void EronyaAireolaBasicImpact(ActorClock actor, EronyaHit hit) { }
        private void EronyaAireolaAfterOwnDamage(ActorClock source, EronyaHit hit) { }
        private void EronyaAireolaAfterOwnImpact(ActorClock source, EronyaHit hit)
        {
            AlveyrSuperImpact(source,hit);
            PalkoHitContact(source,hit);
            if (hit.Settled && hit.ValidContact && hit.Origin == EronyaDamageOrigin.Basic &&
                hit.Target?.Unit != null && hit.Target.Unit.CombatResetVersion == hit.TargetResetVersion)
            {
                // Contact only: includes fully prevented hits, excludes ability/periodic/reflection packets.
                AreaEffect?.Invoke(source.Unit, "aireola-basic-contact", new[] { hit.Target.Unit.CurrentCell });
                return;
            }
            if (!hit.Settled || !hit.ValidContact || hit.Origin != EronyaDamageOrigin.Ability || hit.PacketIndex != 0) return;
            if (hit.EffectId != EronyaAireolaSphere && hit.EffectId != EronyaAireolaGale) return;
            if (!EronyaAireolaProcessedImpacts.Add(hit.EventId)) return;
            var target = hit.Target;
            if (Id(source) == "palista" && hit.EffectId == EronyaAireolaGale)
            {
                if (source.Unit.IsAlive && Has(source, "palista-paso-ligero"))
                    EronyaApplyStatus(source, source, EronyaStatusKind.AttackSpeed, "palista-paso-ligero",
                        V(source, "palista-paso-ligero", "attackSpeed", .2f), EronyaAireolaTicks(source, "palista-paso-ligero", "duration", 3));
                if (target?.Unit == null || !target.Unit.IsAlive) return;
                EronyaPush(source, target, EronyaAireolaInteger(source, EronyaAireolaGale, "pushCells", 1),V(source,EronyaAireolaGale,"pushTravelSeconds",.3f));
                if (Has(source, "palista-aire-cortante"))
                    EronyaApplyStatus(source, target, EronyaStatusKind.Slow, "palista-aire-cortante",
                        V(source, "palista-aire-cortante", "slow", .25f), EronyaAireolaTicks(source, "palista-aire-cortante", "duration", 3));
            }
        }
        private void EronyaAireolaKilled(ActorClock killer, ActorClock victim, EronyaHit hit) { }
        private void EronyaAireolaStatusAttempt(ActorClock target, ActorClock source, EronyaStatusKind kind, string effectId) { }
        private void EronyaAireolaShieldEnded(ActorClock owner, EronyaShieldEvent ended) { }
        private void EronyaAireolaMovementStarted(ActorClock actor) { }
        private void EronyaAireolaMoved(ActorClock actor, BoardCell from, BoardCell to, bool forced) { }
        private void EronyaAireolaInterrupt(ActorClock actor, EronyaInterruptReason reason)
        {
            if(CurrentPalko(actor))ResetPalkoBurst(actor);
            if(reason==EronyaInterruptReason.Stun&&Id(actor)=="alveyr"&&EronyaHasTrick(actor,1))
                AlveyrGrantTrickEnergy(actor,V(actor,EronyaAireolaDiscipline,"energyOnStun",3));
            if (reason == EronyaInterruptReason.Death || reason == EronyaInterruptReason.Reset || reason == EronyaInterruptReason.End)
                EronyaAireolaStates.Remove(actor);
            // A post-release winds effect is not an active cast preparation. Stun does not recast/refund it.
        }
        private void EronyaAireolaDied(ActorClock actor) { EronyaAireolaStates.Remove(actor); }
        private void EronyaAireolaEnd(ActorClock actor) { EronyaAireolaStates.Remove(actor); }
        private void EronyaAireolaClear() { ClearAlvoraNotes();EronyaAireolaStates.Clear(); EronyaAireolaProcessedImpacts.Clear(); }
    }
}
