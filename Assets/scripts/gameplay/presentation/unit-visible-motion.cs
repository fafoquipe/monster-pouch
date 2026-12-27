using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        UnitVisibleMotionTiming.Clock visibleClock;
        int visibleResetVersion, deathObservedTick = -1;
        bool visibleControlHold;
        Vector3 heldGround, deathGround;
        float heldLift, heldElapsed, deathLift, displacementLift, moveCarryLift, displacementCarryLift;
        float visibleMoveStartedAt=float.NaN;
        bool visibleRecoveryFirstSample;

        /// <summary>Presentation ground, never a cell or an occupancy/reservation input.</summary>
        public Vector3 VisibleGroundWorldPosition => displacementActive ? displacementGroundWorldPosition :
            transform.position - Vector3.up * groundLift;
        /// <summary>Stable body contact, following lift/pose and available during visual death.</summary>
        public Vector3 VisibleTargetWorldPosition => visualRoot != null
            ? Vector3.Lerp(visualRoot.position, VisibleHeadWorldPosition, .5f) : transform.position;
        public bool IsHoldingVisiblePosition => visibleControlHold;
        public bool IsFinishingLethalPush => dead && PresentingForcedPush;
        bool FinishingDeathAfterRound => dead && (frozen || unit != null && unit.IsRoundFrozen);

        void ApplyVisibleBoardFigureOffset()
        {
            // Upright-art compensation scales the silhouette and its transparent
            // baseline, never the world-space route/arc stored as a child offset.
            float travelY=displacementActive
                ? transform.InverseTransformVector(displacementGroundWorldPosition-transform.position+Vector3.up*displacementLift).y : 0;
            ApplyBoardFigureOffset();
            if(mapper==null || !displacementActive)return;
            var upright=mapper.UprightArtScale;
            float vertical=upright.x>.0001f?upright.y/upright.x:1;
            visualRoot.localPosition+=Vector3.up*(travelY*(1-vertical));
        }

        void ResetVisibleMotion()
        {
            ClearOrthogonalTravel();
            visibleClock.Reset();
            visibleClock.Bind(displacementClock != null ? displacementClock() : float.NaN);
            visibleResetVersion = unit?.CombatResetVersion ?? 0;
            visibleControlHold = false;
            heldLift = heldElapsed = deathLift = displacementLift = moveCarryLift = displacementCarryLift = 0;
            deathObservedTick = -1;
            visibleMoveStartedAt=float.NaN;
            visibleRecoveryFirstSample=false;
        }

        void StartVisibleMovementClock()
        {
            visibleRecoveryFirstSample=false;
            visibleMoveStartedAt=displacementTickClock!=null?displacementTickClock():
                displacementClock!=null?displacementClock():float.NaN;
        }

        float VisibleMovementElapsed(float dt)
        {
            if(visibleRecoveryFirstSample){visibleRecoveryFirstSample=false;return 0;}
            float now=displacementClock!=null?displacementClock():float.NaN;
            return UnitVisibleMotionTiming.Finite(now)&&UnitVisibleMotionTiming.Finite(visibleMoveStartedAt)
                ? Mathf.Max(0,now-visibleMoveStartedAt) : moveElapsed+dt;
        }

        float VisiblePresentationDelta(float fallback)
        {
            // Core's interpolation clock stops at round result. Only an already-dead
            // body's bounded tail may finish there, using scaled dt (Pause sets timeScale=0).
            bool tailAfterRound = FinishingDeathAfterRound;
            float now = displacementClock != null ? displacementClock() : float.NaN;
            return visibleClock.Sample(now, fallback, displacementClock != null && !tailAfterRound);
        }

        void SyncVisibleGeneration()
        {
            if (unit == null) return;
            if (visibleResetVersion != unit.CombatResetVersion)
            {
                SnapToCell();
                ResetVisibleMotion();
                dead = reviving = attacking = specialActive = frozen = false;
                deathElapsed = 0;
            }
        }

        void ObserveVisibleLifecycle()
        {
            SyncVisibleGeneration();
            // A queued event can be observed after health/occupancy has already been cleared.
            if (unit != null && !unit.IsAlive && !dead && !reviving) Die();
        }

        void HoldControlledTravel()
        {
            if (dead || reviving || frozen || unit == null || visibleControlHold ||
                !(unit.IsStunned || unit.IsRooted) || PresentingForcedPush || pullMotion ||
                !(moving || displacementActive)) return;
            heldGround = VisibleGroundWorldPosition;
            heldLift = displacementActive ? displacementLift : groundLift;
            heldElapsed = 0;
            ClearOrthogonalTravel();
            ClearReservedMovementTracking();
            ClearDisplacementPresentation();
            moving = dashMotion = flightMotion = backflipMotion = false;
            visibleControlHold = true;
            groundLift = heldLift;
            transform.position = heldGround + Vector3.up * groundLift;
        }

        void AdvanceControlledTravel(float dt)
        {
            if (!visibleControlHold || dead) return;
            heldElapsed += dt;
            groundLift = UnitVisibleMotionTiming.RemainingLift(heldLift, heldElapsed);
            transform.position = heldGround + Vector3.up * groundLift;
            if (unit != null && (unit.IsStunned || unit.IsRooted)) return;
            // Core cancels a reservation on control. Never resurrect that cancelled
            // route. A new Move takes over from this point; otherwise return smoothly
            // to the actual occupied cell, without changing the board.
            if (unit == null || mapper == null || !mapper.TryGetWorldPosition(unit.CurrentCell, out var target)) return;
            bool wasAttacking = attacking;
            bool wasSpecial = specialActive;
            BeginVisibleRecovery(target);
            attacking = wasAttacking;
            specialActive = wasSpecial;
        }

        void BeginVisibleRecovery(Vector3 target)
        {
            Vector3 start = VisibleGroundWorldPosition;
            visibleControlHold = false;
            float distance = Vector3.Distance(start, target);
            float cell = Mathf.Max(.001f, Mathf.Abs(mapper != null ? mapper.CellSize.x : ReferenceTileWidth));
            StartOrthogonalTravel(start,target,Mathf.Max(.08f,Mathf.Min(.3f,distance/cell*.3f)),true);
            // This route begins in the render sample, not at the previous Core tick.
            // Its creation frame consumes no old delta, including unbound previews.
            visibleMoveStartedAt=displacementClock!=null?displacementClock():float.NaN;
            visibleRecoveryFirstSample=true;
        }

        bool AcceptSameTickLethalPush(CombatDisplacementSnapshot motion) => dead && deathElapsed <= .000001f &&
            motion.Kind == CombatDisplacementKind.ForcedPush && !motion.IsAuthoritativeInstant &&
            motion.EndTick > motion.StartTick && deathObservedTick >= 0 && motion.StartTick == deathObservedTick;

        void BeginVisibleDeath()
        {
            ClearOrthogonalTravel();
            float tickTime = displacementTickClock != null ? displacementTickClock() :
                displacementClock != null ? displacementClock() : float.NaN;
            deathObservedTick = UnitVisibleMotionTiming.Finite(tickTime)
                ? Mathf.RoundToInt(tickTime / CombatSimulation.TickDuration) : -1;
            deathGround = VisibleGroundWorldPosition;
            deathLift = displacementActive ? displacementLift : groundLift;
            visibleControlHold = false;
            ClearReservedMovementTracking();
            if (!PresentingForcedPush)
            {
                ClearDisplacementPresentation();
                transform.position = deathGround + Vector3.up * deathLift;
                groundLift = deathLift;
            }
        }

        void AnimateVisibleDeath(float dt)
        {
            if (PresentingForcedPush)
            {
                float remaining = Mathf.Max(0, displacementDuration - displacementElapsed);
                Vector3 landing = displacementTo;
                AnimateDisplacement(dt);
                if (PresentingForcedPush) return;
                deathGround = landing;
                deathLift = groundLift = 0;
                transform.position = landing;
                dt = UnitVisibleMotionTiming.AfterTravel(dt, remaining);
            }
            groundLift = UnitVisibleMotionTiming.RemainingLift(deathLift, deathElapsed + dt);
            transform.position = deathGround + Vector3.up * groundLift;
            AnimateDeath(dt);
        }
    }
}
