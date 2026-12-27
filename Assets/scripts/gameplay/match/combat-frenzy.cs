using System;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        readonly FrenzySettings frenzySettings;
        bool executingTick;
        int FrenzyTicks => frenzySettings.Enabled
            ? Math.Min(TimeoutTickLimit, AbilityTiming.Ticks(frenzySettings.DurationSeconds)) : 0;
        int FrenzyStartTick => TimeoutTickLimit - FrenzyTicks;

        // Tick N resolves the interval [N-1, N). Between steps, show the phase just reached.
        int FrenzyClock => executingTick ? tick - 1 : tick;
        bool InFrenzy => begun && !Finished && FrenzyClock >= FrenzyStartTick && FrenzyClock < TimeoutTickLimit;
        public FrenzyState Frenzy => new FrenzyState(InFrenzy, FrenzyTicks * TickDuration,
            (FrenzyClock - FrenzyStartTick) * TickDuration);

        float FrenzyAttackRate => InFrenzy ? frenzySettings.AttackSpeedMultiplier : 1f;
        float FrenzyMoveRate => InFrenzy ? frenzySettings.MoveSpeedMultiplier : 1f;
        float OffensiveFactor => InFrenzy ? frenzySettings.OffensiveMultiplier : 1f;
        float DefensiveFactor => InFrenzy ? frenzySettings.DefensiveMultiplier : 1f;

        int FrenzyDuration(RuleEffectId effect, int ticks)
        {
            if (!InFrenzy || ticks <= 0 || frenzySettings.DefensiveMultiplier == 1f) return ticks;
            switch (effect)
            {
                case RuleEffectId.AbsorptionShield:
                case RuleEffectId.ReductionShield:
                case RuleEffectId.Regeneration:
                case RuleEffectId.Totem:
                case RuleEffectId.Absorb:
                case RuleEffectId.Invulnerable:
                case RuleEffectId.Invisible:
                case RuleEffectId.Immovable:
                case RuleEffectId.Antidote:
                case RuleEffectId.Stun:
                case RuleEffectId.Slow:
                case RuleEffectId.RootGum:
                case RuleEffectId.RootVines:
                case RuleEffectId.Taunt:
                case RuleEffectId.Disarm:
                case RuleEffectId.Confusion:
                case RuleEffectId.Focus:
                case RuleEffectId.Inhibit:
                case RuleEffectId.Shorten:
                case RuleEffectId.Shrink:
                    int remaining = ticks == int.MaxValue ? TimeoutTickLimit - tick + 1 : ticks;
                    return (int)Math.Min(int.MaxValue - tick, Math.Ceiling(remaining * (double)DefensiveFactor));
                default:
                    return ticks;
            }
        }

        public event Action<BattleUnit, float> MovementTimingChanged;
        public float MovementSecondsRemaining(BattleUnit unit)
        {
            var step = unit == null ? null : Clock(unit)?.MovementStep;
            return step == null ? unit?.BaseStats.MoveInterval ?? 0f :
                Math.Max(0, step.ArrivalTick - tick) * TickDuration;
        }

        int RetimeDeadline(int due, float speed) => due <= tick || due == int.MaxValue ? due :
            tick + Math.Max(1, (int)Math.Ceiling((due - tick) / (double)speed - .00001));

        // A single pass at entry changes absolute deadlines in place. Scale the remaining HP of partially consumed shields.
        // Effect identities, sources, stacks and pulse schedules survive the transition.
        int FrenzyExpiry(int until)
        {
            if (until <= tick || DefensiveFactor == 1f) return until;
            int remaining = until == int.MaxValue ? TimeoutTickLimit - tick + 1 : until - tick;
            return tick + (int)Math.Min(int.MaxValue - tick, Math.Ceiling(remaining * (double)DefensiveFactor));
        }

        int FrenzyExpiry(RuleEffectId effect, int until)
        {
            if (until <= tick) return until;
            int duration = FrenzyDuration(effect, until == int.MaxValue ? until : until - tick);
            return duration == int.MaxValue ? duration : tick + duration;
        }

        int OpeningDefenseUntil(float seconds)
        {
            int until = RoundEffectDuration.DurationTicks(seconds, 0, TimeoutTickLimit);
            if (!InFrenzy || until <= FrenzyStartTick) return until;
            return FrenzyStartTick + (int)Math.Ceiling((until - FrenzyStartTick) * (double)DefensiveFactor);
        }

        void RetimeActiveEffects(ActorClock actor)
        {
            int previousStun = actor.StunUntil;
            actor.StunUntil = FrenzyExpiry(previousStun);
            actor.SuperDefenseUntil = FrenzyExpiry(actor.SuperDefenseUntil);
            actor.ElectricStunUntil = FrenzyExpiry(actor.ElectricStunUntil);
            actor.PopowStunUntil = FrenzyExpiry(actor.PopowStunUntil);
            actor.RootUntil = FrenzyExpiry(actor.RootUntil);
            actor.TauntUntil = FrenzyExpiry(actor.TauntUntil);
            actor.FocusUntil = FrenzyExpiry(actor.FocusUntil);
            actor.InvulnerableUntil = FrenzyExpiry(actor.InvulnerableUntil);
            actor.StealthUntil = FrenzyExpiry(actor.StealthUntil);
            actor.RoseControlUntil = FrenzyExpiry(actor.RoseControlUntil);
            actor.KazuruHaloUntil = FrenzyExpiry(actor.KazuruHaloUntil);
            if (actor.AntiHealUntil > tick)
                actor.AntiHealMultiplier = 1f - Mathf.Clamp01((1f - actor.AntiHealMultiplier) * OffensiveFactor);
            if (actor.DamageReductionUntil > tick) actor.DamageReduction *= DefensiveFactor;
            actor.DamageReductionUntil = FrenzyExpiry(actor.DamageReductionUntil);
            actor.Unit.RetimeShields(FrenzyExpiry, (decimal)DefensiveFactor);
            actor.FishShieldUntil = actor.Unit.FishShieldExpiresAt;
            if (gumRootVersions.TryGetValue(actor.Unit, out var gum))
                gumRootVersions[actor.Unit] = (gum.Version, FrenzyExpiry(gum.Until));
            if (actor.KazuruHealTicks > 0)
            {
                int lastPulse = actor.KazuruHealNext + (actor.KazuruHealTicks - 1) * 10;
                int until = FrenzyExpiry(lastPulse);
                actor.KazuruHealTicks = until < actor.KazuruHealNext ? 0 : 1 + (until - actor.KazuruHealNext) / 10;
            }
            if (overheadOrigins.TryGetValue(actor, out var origins))
                foreach (var pair in origins)
                {
                    pair.Value.PersonalUntil = FrenzyExpiry(pair.Key, pair.Value.PersonalUntil);
                    pair.Value.GroundUntil = FrenzyExpiry(pair.Key, pair.Value.GroundUntil);
                }
            if (!eronyaStates.TryGetValue(actor, out var state)) return;
            state.Control.RetimeExpiry(FrenzyExpiry);
            if (previousStun > tick)
                state.Cast.RetimeInterruptedStun(previousStun, actor.StunUntil, tick);
            state.AttackBlocked.RetimeExpiry(FrenzyExpiry(state.AttackBlocked.Until));
            foreach (var pair in state.Statuses)
            {
                var slot = pair.Value;
                int until = FrenzyExpiry(RuleStatusId(pair.Key, slot.EffectId), slot.Until);
                if (pair.Key == EronyaStatusKind.DamageReduction && slot.Active(tick))
                    slot.ScaleMagnitude((decimal)DefensiveFactor);
                if (pair.Key == EronyaStatusKind.AntiHeal && slot.Active(tick))
                    slot.ScaleMagnitude((decimal)OffensiveFactor, 1m);
                if (until == slot.Until) continue;
                slot.RetimeExpiry(until);
                state.Timing[pair.Key] = CombatStatusTimingKind.Timed;
            }
            foreach (var shield in state.Shields.Layers)
            {
                shield.Until = FrenzyExpiry(shield.Until);
                shield.Amount *= (decimal)DefensiveFactor;
            }
            actor.Unit.EronyaShieldDisplay = EronyaMechanics.Display(state.Shields.Total);
        }

        void EnterFrenzyInterval()
        {
            foreach (var status in ruleStatuses)
            {
                if (status.Id == RuleEffectId.AbsorptionShield || status.Id == RuleEffectId.ReductionShield ||
                    status.Id == RuleEffectId.Totem) status.Amount *= DefensiveFactor;
                if (status.Id == RuleEffectId.WeaknessPercent || status.Id == RuleEffectId.AntiHeal)
                    status.Amount = Mathf.Min(100f, status.Amount * OffensiveFactor);
                int until = FrenzyExpiry(status.Id, status.Until);
                if (until != status.Until) status.RoundLong = false;
                status.Until = until;
            }
            foreach (var bubble in pokrakBubbles)
            {
                bubble.Until = FrenzyExpiry(bubble.Until);
                bubble.Reduction *= DefensiveFactor;
            }
            foreach (var effect in eronyaPeriodic.Effects)
            {
                if (effect.Kind == EronyaPeriodicKind.Regeneration) effect.Until = FrenzyExpiry(effect.Until);
                if (effect.Kind == EronyaPeriodicKind.Poison)
                    effect.AntiHeal = Math.Min(1m, effect.AntiHeal * (decimal)OffensiveFactor);
            }
            foreach (var pull in hookPulls)
            {
                pull.StunUntil = FrenzyExpiry(pull.StunUntil);
                pull.PreviousStun = FrenzyExpiry(pull.PreviousStun);
            }
            foreach (var actor in actors)
            {
                if (actor.Unit == null || !actor.Unit.IsAlive) continue;
                int previousStun = actor.StunUntil;
                RetimeActiveEffects(actor);
                bool moving = IsTravelling(actor);
                int oldArrival = moving ? actor.MovementStep.ArrivalTick : 0;
                if (moving)
                {
                    int arrival = RetimeDeadline(oldArrival, FrenzyMoveRate);
                    actor.MovementStep.RetimeArrival(arrival);
                    if (actor.NextMove == oldArrival) actor.NextMove = arrival;
                    MovementTimingChanged?.Invoke(actor.Unit, MovementSecondsRemaining(actor.Unit));
                }
                if (actor.AbilityMotionUntil > tick || actor.EnergySuperActive ||
                    actor.EnergyCastDue > tick || actor.DashUntilTick > tick || actor.PullUntilTick > tick)
                {
                    actor.NextStormPulse = RetimeDeadline(actor.NextStormPulse, FrenzyAttackRate);
                    continue;
                }
                int ready = previousStun > tick && actor.NextAttack == previousStun ? actor.StunUntil :
                    moving && actor.NextAttack == oldArrival ? actor.MovementStep.ArrivalTick :
                    RetimeDeadline(actor.NextAttack, FrenzyAttackRate);
                actor.NextAttack = Math.Max(ready, Math.Max(actor.StunUntil, actor.SuperRecoveryUntil));
                if (!moving)
                    actor.NextMove = actor.NextMove == previousStun && previousStun > tick ? actor.StunUntil :
                        Math.Max(actor.StunUntil, RetimeDeadline(actor.NextMove, FrenzyAttackRate));
                actor.EronyaBasicMotionUntil = RetimeDeadline(actor.EronyaBasicMotionUntil, FrenzyAttackRate);
                actor.Unit.AttackPhaseSpeed *= FrenzyAttackRate;
                foreach (var hit in pending)
                {
                    if (hit.Source != actor || hit.Super || !hit.RequiresRange || hit.ReleaseTick <= tick) continue;
                    int release = RetimeDeadline(hit.ReleaseTick, FrenzyAttackRate);
                    hit.DueTick -= hit.ReleaseTick - release;
                    hit.ReleaseTick = release;
                    // Rounding can collapse the next decision onto the launch tick.
                    // Release validation runs after decisions, so leave the launch first.
                    if (hit.BasicEnergy != null && hit.BasicEnergy.Phase == BasicEnergyPhase.PendingRelease)
                        actor.NextAttack = Math.Max(actor.NextAttack, release + 1);
                }
            }
        }
    }
}
