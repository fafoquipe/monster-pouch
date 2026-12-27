using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        private BoardCell reservedMoveOrigin, reservedMoveDestination;
        private int reservedMoveResetVersion;

        private void ClearReservedMovementTracking()
        {
            reservedMoveOrigin = reservedMoveDestination = null;
        }

        private void TrackReservedMovement()
        {
            ClearReservedMovementTracking();
            if (unit == null || flightMotion || pullMotion || dashMotion || unit.ReservedCell == null) return;
            reservedMoveOrigin = unit.CurrentCell;
            reservedMoveDestination = unit.ReservedCell;
            reservedMoveResetVersion = unit.CombatResetVersion;
        }

        private void ValidateReservedMovement()
        {
            if (reservedMoveDestination == null || dead || visibleControlHold) return;
            if (unit != null && unit.IsAlive && unit.isActiveAndEnabled &&
                unit.CombatResetVersion == reservedMoveResetVersion)
            {
                if (ReferenceEquals(unit.CurrentCell, reservedMoveDestination) &&
                    ReferenceEquals(reservedMoveDestination.OccupiedBy, unit))
                {
                    ClearReservedMovementTracking();
                    if (!moving) SnapToCell();
                    return;
                }
                if (ReferenceEquals(unit.CurrentCell, reservedMoveOrigin) &&
                    ReferenceEquals(unit.ReservedCell, reservedMoveDestination) &&
                    ReferenceEquals(reservedMoveDestination.ReservedBy, unit)) return;
            }
            // A cancelled ordinary step returns along its edge; no snap or diagonal
            // shortcut to the next target. Lifecycle resets still discard the pose.
            if(unit!=null&&unit.IsAlive&&unit.isActiveAndEnabled&&
                unit.CombatResetVersion==reservedMoveResetVersion&&ReferenceEquals(unit.CurrentCell,reservedMoveOrigin)&&
                mapper!=null&&mapper.TryGetWorldPosition(unit.CurrentCell,out var target))
            {ClearReservedMovementTracking();BeginVisibleRecovery(target);return;}
            SnapToCell();
        }

        private void OnDisable()
        {
            RestoreSmoothPose();
            CancelWoodenDummyArrival();
            ClearDisplacementPresentation();
            ClearBoundActionPresentation(true);
            ResetVisibleMotion();
            moving = attacking = specialActive = dashMotion = flightMotion = pullMotion = backflipMotion = false;
            if(dead)deathElapsed=DeathDuration;
            ClearReservedMovementTracking();
            groundLift = 0;
            if (unit != null && mapper != null && unit.CurrentCell != null &&
                mapper.TryGetWorldPosition(unit.CurrentCell, out Vector3 position)) transform.position = position;
            if (visualRoot != null) ResetPose();
            if(dead && body!=null){body.enabled=false;if(shadow!=null)shadow.enabled=false;}
            // No route, hold or death tail survives disable/scene teardown.
        }
    }
}
