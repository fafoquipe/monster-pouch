using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        sealed class OpeningFlash
        {
            public ActorClock Actor;
            public string Effect;
            public int ResetVersion, Started, Due, End;
            public int PriorMotion, PriorAttack, PriorMove;
            public bool Released, Cancelled;
            public Action Apply;
        }

        // Terminal entries are the once-per-round ledger, including cancelled entries.
        // A revival/reset in the same combat cannot re-arm its opening effect.
        readonly List<OpeningFlash> openingFlashes = new List<OpeningFlash>();
        readonly Dictionary<ActorClock, int> robtronOpeningImmunity = new Dictionary<ActorClock, int>();

        void PrepareOpeningFlash(ActorClock actor, string effect, Action apply)
        {
            if (!begun || Finished || actor?.Unit == null || !actor.Unit.IsAlive ||
                !actor.Unit.isActiveAndEnabled || actor.Unit.IsRoundFrozen ||
                openingFlashes.Any(f => f.Actor == actor && f.Effect == effect)) return;
            int duration = OpeningFlashTiming.PreparationTicks(actor.Unit.BaseStats, effect);
            int due = OpeningFlashTiming.AddTicks(tick, duration);
            int windup = effect == OpeningFlashTiming.MinraEffect ? 0 :
                OpeningFlashTiming.DelayTicks(AbilityTiming.Cast(actor.Unit.BaseStats, effect));
            var flash = new OpeningFlash {
                Actor = actor, Effect = effect, ResetVersion = actor.Unit.CombatResetVersion,
                // Fit the visual windup before the logical deadline. It cannot postpone it.
                Started = Math.Max(tick, due - windup), Due = due, Apply = apply,
                PriorMotion = actor.AbilityMotionUntil, PriorAttack = actor.NextAttack, PriorMove = actor.NextMove,
                End = effect == OpeningFlashTiming.MinraEffect ? due : OpeningFlashTiming.AddTicks(due,
                    OpeningFlashTiming.AddTicks(OpeningFlashTiming.DelayTicks(AbilityTiming.Hold(actor.Unit.BaseStats, effect)),
                        OpeningFlashTiming.DelayTicks(AbilityTiming.Recovery(actor.Unit.BaseStats, effect))))
            };
            openingFlashes.Add(flash);
            actor.NextAttack = Math.Max(actor.NextAttack, flash.End);
            actor.NextMove = Math.Max(actor.NextMove, flash.End);
            actor.AbilityMotionUntil = Math.Max(actor.AbilityMotionUntil, flash.End);
            if (InvalidOpeningFlash(flash)) CancelOpeningFlashes(actor, flash.ResetVersion);
            else if (duration == 0) ReleaseOpeningFlash(flash);
        }

        bool InvalidOpeningFlash(OpeningFlash flash)
        {
            var unit = flash.Actor.Unit;
            return unit == null || !unit.IsAlive || unit.IsReviving || !unit.isActiveAndEnabled ||
                unit.IsRoundFrozen || unit.CombatResetVersion != flash.ResetVersion ||
                (!flash.Released && (unit.IsStunned || flash.Actor.StunUntil > tick));
        }

        void ReleaseOpeningFlash(OpeningFlash flash)
        {
            if (flash.Released || flash.Cancelled || !begun || Finished) return;
            flash.Released = true; // Commit before callback: re-entry cannot apply twice.
            var apply = flash.Apply;
            flash.Apply = null;
            apply?.Invoke();
        }

        void TickOpeningFlashes()
        {
            if (!begun || Finished) return;
            // Stable insertion order: existing canonical actor/event ordering is retained.
            foreach (var flash in openingFlashes.ToArray())
            {
                if (flash.Cancelled || !openingFlashes.Contains(flash)) continue;
                if (InvalidOpeningFlash(flash))
                {
                    CancelOpeningFlashes(flash.Actor, flash.ResetVersion);
                    continue;
                }
                if (!flash.Released && tick >= flash.Due) ReleaseOpeningFlash(flash);
            }
        }

        void CancelOpeningFlashes(ActorClock actor, int version)
        {
            var owned = openingFlashes.Where(f => f.Actor == actor && f.ResetVersion == version && !f.Cancelled).ToArray();
            if (owned.Length == 0) return;
            int until = owned.Max(f => f.End);
            var first = owned[0];
            // Do not restore old clocks over a newly reset actor or another action.
            if (actor.Unit != null && actor.Unit.CombatResetVersion == version)
            {
                if (actor.AbilityMotionUntil == until) actor.AbilityMotionUntil = Math.Max(tick, first.PriorMotion);
                if (actor.NextAttack == until) actor.NextAttack = Math.Max(tick, first.PriorAttack);
                if (actor.NextMove == until) actor.NextMove = Math.Max(tick, first.PriorMove);
            }
            foreach (var flash in owned) { flash.Cancelled = true; flash.Apply = null; }
        }

        bool OpeningFlashPending(ActorClock actor, string effect) => openingFlashes.Any(f =>
            f.Actor == actor && f.Effect == effect && !f.Released && !f.Cancelled &&
            f.ResetVersion == actor.Unit.CombatResetVersion);

        bool OpeningFlashBusy(ActorClock actor) => actor?.Unit != null && openingFlashes.Any(f =>
            f.Actor == actor && !f.Cancelled && f.ResetVersion == actor.Unit.CombatResetVersion && tick < f.End);

        int OpeningRobtronImmunityUntil(ActorClock actor)
        {
            if (!robtronOpeningImmunity.TryGetValue(actor, out int until) ||
                !openingFlashes.Any(f => f.Actor == actor && f.Effect == "robtron-unshakable" &&
                    f.ResetVersion == actor.Unit.CombatResetVersion && f.Released && !f.Cancelled)) return 0;
            if (!InFrenzy || until <= FrenzyStartTick) return until;
            return FrenzyStartTick + (int)Math.Ceiling((until - FrenzyStartTick) * (double)DefensiveFactor);
        }

        CombatActionPreparation CaptureOpeningFlash(BattleUnit unit)
        {
            var flash = openingFlashes.FirstOrDefault(f => !f.Cancelled && f.Actor.Unit == unit &&
                f.ResetVersion == unit.CombatResetVersion && PresentationElapsed >= f.Started * TickDuration &&
                PresentationElapsed < f.End * TickDuration);
            if (flash == null) return default;
            float now = PresentationElapsed / TickDuration;
            bool released = flash.Released;
            int length = released ? flash.End - flash.Due : flash.Due - flash.Started;
            float progress = length <= 0 ? 1 : (now - (released ? flash.Due : flash.Started)) / length;
            return new CombatActionPreparation(unit, null, true, Mathf.Clamp01(progress), flash.Effect, released);
        }

        void ClearOpeningFlashes()
        {
            openingFlashes.Clear();
            robtronOpeningImmunity.Clear();
        }
    }
}
