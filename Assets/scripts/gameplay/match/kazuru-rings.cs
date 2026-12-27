using System.Linq;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        public event System.Action<BattleUnit, BattleUnit, float> KazuruRingLaunched;

        static int KazuruBurstTicks(BattleUnit unit) => unit != null && unit.BaseStats.HasEffect("kazuru-ring-throw")
            ? Mathf.Max(1, AbilityTiming.Ticks(unit.BaseStats.AbilityValue("kazuru-ring-throw", "burstInterval", .2f))) : 0;

        bool PreparingKazuruBurst(ActorClock actor) => pending.Any(p => p.Source == actor &&
            p.Effect == "kazuru-ring-followup" && !p.RangeValidated && p.ReleaseTick >= tick);

        void QueueKazuruBurst(ActorClock actor, BattleUnit target, int firstDamage)
        {
            // Unlike a multi-target volley, each ring earns a separate basic credit.
            ScheduleImpact(actor, target, firstDamage, NewBasicEnergy(actor), "kazuru");
            if (target == null) return;
            int gap = KazuruBurstTicks(actor.Unit);
            int preparation = AbilityTiming.Ticks(GetAttackWindup(actor.Unit));
            int travel = AbilityTiming.Ticks(GetProjectileTravelTime(actor.Unit, target));
            // Snapshot this attack's damage; a buff gained/expired between rings cannot change their ratio.
            pending.Add(new PendingImpact { Source = actor, Target = target,
                Damage = Mathf.Max(0, Mathf.RoundToInt(firstDamage * V(actor, "kazuru-ring-throw", "secondRingPercent", 50) / 100f)),
                Effect = "kazuru-ring-followup", Secondary = true, Projectile = true, RequiresRange = true,
                BasicEnergy = NewBasicEnergy(actor),
                PreciseDamage=(decimal)firstDamage*(decimal)V(actor,"kazuru-ring-throw","secondRingPercent",50)/100m,
                SourceResetVersion=actor.Unit.CombatResetVersion,TargetResetVersion=target.CombatResetVersion,
                ReleaseTick = tick + preparation + gap, DueTick = tick + preparation + gap + travel });
        }

        // Exactly one received damage buff. Compare their actual added damage now;
        // innate rewards remain independent. A discarded buff never returns later.
        void ApplyDamageBoost(ActorClock actor, int flat, float multiplier, int until)
        {
            flat=Mathf.Max(0,flat);multiplier=Mathf.Max(1,multiplier);
            if(flat==0&&multiplier<=1)return;
            float basis = actor.Unit.BaseStats.Attack + actor.DamageBonus;
            float strength = flat * actor.DamageMultiplier + basis * (multiplier - 1);
            float previous = actor.ExternalDamageBonus * actor.DamageMultiplier +
                basis * (actor.ExternalDamageMultiplier - 1);
            // A percentage gift is still valid at zero base damage: an innate
            // damage gain later in the round must benefit from the received gift.
            // The same offset preserves comparisons while admitting zero strength.
            if (!EffectWins(1+strength, until, 1+previous, actor.ExternalDamageUntil)) return;
            actor.ExternalDamageBonus = Mathf.Max(0, flat);
            actor.ExternalDamageMultiplier = Mathf.Max(1, multiplier);
            actor.ExternalDamageUntil = until;
        }

        void CastKazuruRings(ActorClock caster)
        {
            var source = caster.Unit;
            if (source == null || !source.IsAlive || source.CurrentCell == null) return;
            int width = Mathf.RoundToInt(V(caster, "kazuru-rising-rings", "width", 3));
            var cells = PokrakBubbleCells(source.CurrentCell.Coordinates, width)
                .Select(p => board.GetCell(p.x, p.y)).Where(c => c != null).ToArray();
            cells = ResolveAbilityArea(caster,"kazuru-rising-rings",source.CurrentCell,cells);
            int until = tick + EffectDurationTicks(V(caster, "kazuru-rising-rings", "duration", 3.5f));
            int bonus = Mathf.Max(0, Mathf.RoundToInt(V(caster, "kazuru-rising-rings", "damage", 6)));
            foreach (var actor in actors)
                if (actor.Unit != null && actor.Unit.IsAlive && actor.Unit.isActiveAndEnabled &&
                    !actor.Unit.IsReviving && !actor.Unit.IsProtectedDuringJump && actor.Unit.Side == source.Side && cells.Contains(actor.Unit.CurrentCell))
                    ApplyDamageBoost(actor, bonus, 1, until);
            if (Has(caster, "kazuru-renewal"))
            {
                // Recast replaces the schedule; no concurrent healing stacks or extra instant tick.
                caster.KazuruHealAmount = Mathf.Max(0, Mathf.RoundToInt(V(caster, "kazuru-renewal", "heal", 20)));
                caster.KazuruHealTicks = FrenzyDuration(RuleEffectId.Regeneration, EffectDurationTicks(V(caster, "kazuru-renewal", "duration", 3))) / 10;
                caster.KazuruHealNext = tick + AbilityTiming.Ticks(1);
            }
            if (!HasEditedArea(caster,"kazuru-rising-rings")) AreaEffect?.Invoke(source, "kazuru-rising-rings", cells);
            lastChangeTick = tick;
        }

        // Called after reductions and health shields, for impacts, executes, DoT and reflections.
        int ApplyCombatDamage(ActorClock defender, int amount)=>EronyaMechanics.Display(ApplyPreciseCombatDamage(defender,amount));
        decimal ApplyPreciseCombatDamage(ActorClock defender,decimal amount)
        {
            var unit=defender?.Unit;
            if(unit==null||!unit.IsAlive||unit.IsRoundFrozen||unit.IsFlying||unit.IsProtectedDuringJump||defender.InvulnerableUntil>tick||amount<=0)return 0m;
            decimal before=unit.PreciseHealth,remaining=System.Math.Max(0m,before-amount);
            if(amount>=before&&Has(defender,"kazuru-last-halo")&&!defender.KazuruHaloUsed)
            {
                defender.KazuruHaloUsed=true;
                defender.KazuruHaloUntil=tick+FrenzyDuration(RuleEffectId.Invulnerable, EffectDurationTicks(V(defender,"kazuru-last-halo","duration",2)));
                defender.InvulnerableUntil=Mathf.Max(defender.InvulnerableUntil,defender.KazuruHaloUntil);
                remaining=1m;AbilityUsed?.Invoke(unit,"kazuru-last-halo");
            }
            unit.SetPreciseCombatHealth(remaining);
            return System.Math.Max(0m,before-unit.PreciseHealth);
        }

        void TickKazuruEffects()
        {
            foreach (var actor in actors)
            {
                if (actor.Unit == null || !actor.Unit.IsAlive || actor.Unit.IsReviving || !actor.Unit.isActiveAndEnabled)
                { actor.KazuruHealTicks = actor.KazuruHaloUntil = 0; continue; }
                if (actor.KazuruHealTicks > 0 && tick >= actor.KazuruHealNext)
                {
                    actor.KazuruHealTicks--;
                    actor.KazuruHealNext += AbilityTiming.Ticks(1);
                    WithRegenerationVisual(()=>Heal(actor, actor.KazuruHealAmount));
                }
            }
        }

        public bool KazuruHaloActive(BattleUnit unit) => begun && !Finished && unit != null &&
            unit.IsAlive && Clock(unit) is ActorClock actor && actor.KazuruHaloUntil > tick;
    }
}
