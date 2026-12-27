using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        private bool displacementActive, displacementTimedTunnel, displacementReservedTunnel, displacementUnoccupiedTunnel;
        System.Func<float> displacementClock, displacementTickClock;
        float displacementStartedAt, displacementEndsAt, pullStartedAt;
        public void BindDisplacementClock(System.Func<float> elapsed,System.Func<float> tickElapsed=null)
        {displacementClock=elapsed;displacementTickClock=tickElapsed;
            visibleClock.Bind(elapsed!=null?elapsed():float.NaN);}
        float PullPresentationElapsed()
        {
            float now=displacementClock!=null?displacementClock():float.NaN;
            return !float.IsNaN(now)&&!float.IsInfinity(now)
                ? Mathf.Clamp(now-pullStartedAt,0,moveDuration)
                : Mathf.Clamp(moveDuration-unit.PullRemaining,0,moveDuration);
        }
        bool PresentingForcedPush => displacementActive&&displacementKind==CombatDisplacementKind.ForcedPush;
        bool PresentingQuickHop => displacementActive&&displacementKind==CombatDisplacementKind.QuickHop;
        float QuickHopElapsed(float dt)
        {
            float now=displacementClock!=null?displacementClock():float.NaN;
            if(float.IsNaN(now)||float.IsInfinity(now))return displacementElapsed+dt;
            // Compare the authored absolute tick deadline before subtracting floats.
            // E.g. 1.9f-1.7f is slightly shorter than the authored 0.2 s hop.
            if(now+.000001f>=displacementEndsAt)return displacementDuration;
            return Mathf.Clamp(now-displacementStartedAt,0,displacementDuration);
        }
        float ForcedPushElapsed(float dt)
        {
            if(dead && (FinishingDeathAfterRound || displacementClock==null))
                return Mathf.Min(displacementDuration,displacementElapsed+dt);
            float now=displacementClock!=null?displacementClock():float.NaN;
            float elapsed=UnitVisibleMotionTiming.Finite(now)
                ? Mathf.Clamp(now-displacementStartedAt,0,displacementDuration)
                : Mathf.Clamp(displacementDuration-unit.PushRemaining,0,displacementDuration);
            return Mathf.Max(displacementElapsed,elapsed);
        }
        private CombatDisplacementKind displacementKind;
        private BoardCell displacementDestination, displacementOrigin;
        private Vector3 displacementFrom, displacementTo, displacementGroundWorldPosition;
        private float displacementElapsed, displacementDuration, displacementGroundY;
        private int displacementResetVersion, latestDisplacementTick = -1;
        private readonly System.Collections.Generic.HashSet<long> displacementEvents =
            new System.Collections.Generic.HashSet<long>();

        public bool IsPresentingDisplacement => displacementActive;

        private void ResetDisplacementTracking()
        {
            displacementActive = displacementTimedTunnel = displacementTimedDagata = false;
            displacementReservedTunnel=displacementUnoccupiedTunnel=false;displacementOrigin=null;
            displacementDestination = null;
            displacementEvents.Clear();
            latestDisplacementTick = -1;
            displacementResetVersion = unit?.CombatResetVersion ?? 0;
        }

        private void ClearDisplacementPresentation()
        {
            if (!displacementActive) return;
            displacementActive = displacementTimedTunnel = displacementTimedDagata = false;
            displacementReservedTunnel=displacementUnoccupiedTunnel=false;displacementOrigin=null;
            displacementDestination = null;
            displacementElapsed = displacementDuration = 0;
            if (visualRoot != null && art != null) ResetPose();
        }

        /// <summary>Consumes a committed relocation or a reserved tunnel step. Never changes occupancy.</summary>
        public void PresentDisplacement(CombatDisplacementSnapshot motion, float openingWindowRemaining = 0)
        {
            if (art?.Id == "dagata" && dagataJumpSource != null && motion.Kind == CombatDisplacementKind.OpeningJump) return;
            if (unit!=null && motion.Unit==unit && motion.UnitResetVersion==unit.CombatResetVersion)
            {SyncVisibleGeneration();SyncUndergroundVisibility();}
            bool reserved=motion.Kind==CombatDisplacementKind.Tunnel&&unit!=null&&unit.IsUnderground&&
                ReferenceEquals(unit.CurrentCell,motion.From)&&ReferenceEquals(unit.ReservedCell,motion.To)&&ReferenceEquals(motion.To?.ReservedBy,unit);
            // Opening flash travels below occupied surface cells. Its authoritative
            // snapshot owns the route; presentation must not require a surface reservation.
            bool unoccupied=motion.Kind==CombatDisplacementKind.Tunnel&&unit!=null&&unit.IsUnderground&&
                unit.BaseStats.DefinitionId=="la-minera"&&unit.ReservedCell==null&&
                ReferenceEquals(unit.CurrentCell,motion.From)&&!ReferenceEquals(motion.From?.OccupiedBy,unit)&&
                !ReferenceEquals(motion.From,motion.To)&&motion.EndTick>motion.StartTick;
            bool lateLethalPush=AcceptSameTickLethalPush(motion);
            if (unit == null || motion.Unit != unit || (!unit.IsAlive && !lateLethalPush) || !unit.isActiveAndEnabled ||
                (dead && !lateLethalPush) || reviving || (frozen && !lateLethalPush) || visualRoot == null || art == null || mapper == null ||
                motion.UnitResetVersion != unit.CombatResetVersion ||
                (!lateLethalPush&&!reserved&&!unoccupied&&(!ReferenceEquals(unit.CurrentCell, motion.To) || !ReferenceEquals(motion.To?.OccupiedBy, unit))) ||
                !mapper.TryGetWorldPosition(motion.From, out var from) ||
                !mapper.TryGetWorldPosition(motion.To, out var to)) return;
            if (displacementResetVersion != motion.UnitResetVersion) ResetDisplacementTracking();
            if (motion.StartTick < latestDisplacementTick || !displacementEvents.Add(motion.EventId)) return;
            latestDisplacementTick = motion.StartTick;
            bool forcedPush=motion.Kind==CombatDisplacementKind.ForcedPush;
            bool quickHop=motion.Kind==CombatDisplacementKind.QuickHop;
            float inheritedLift=displacementActive?displacementLift:groundLift;
            // A second impulse starts at the currently drawn position instead of teleporting to the prior landing.
            if(motion.Kind!=CombatDisplacementKind.Teleport &&
                (moving || displacementActive || visibleControlHold || lateLethalPush))from=VisibleGroundWorldPosition;
            SnapToCell();
            if((forcedPush||quickHop||(motion.Kind==CombatDisplacementKind.Charge&&art.Id=="titanica"))&&
                !motion.IsAuthoritativeInstant&&motion.EndTick>motion.StartTick)
            {
                ClearBoundActionPresentation();
                attacking=specialActive=flowerPreparing=false;attackElapsed=abilityRemaining=0;
                observedAttackReset=unit.AttackResetVersion;
                if(motion.Kind==CombatDisplacementKind.Charge&&art.Id=="titanica")authoredReaction=null;
            }
            ResetPose();
            // The collider and gameplay target transform remain at the committed destination.
            transform.position = reserved||unoccupied?from:to;
            CacheAnchorCellBounds(motion.To);
            float window = float.IsNaN(openingWindowRemaining) || float.IsInfinity(openingWindowRemaining)
                ? 0 : Mathf.Max(0, openingWindowRemaining);
            float authoredDuration = motion.IsAuthoritativeInstant ? 0 :
                Mathf.Max(0, motion.EndTick - motion.StartTick) * CombatSimulation.TickDuration;
            bool timedTunnel = motion.Kind == CombatDisplacementKind.Tunnel && authoredDuration > 0;
            float duration = motion.Kind == CombatDisplacementKind.OpeningJump ? window : authoredDuration;
            if (motion.Kind == CombatDisplacementKind.Teleport || duration <= 0 || (!forcedPush&&!quickHop&&motion.Kind!=CombatDisplacementKind.Charge&&(attacking || specialActive)) ||
                (forcedPush&&!unit.IsBeingPushed&&!lateLethalPush) || (timedTunnel ? !(unit.IsFlying||unit.IsUnderground||unit.BurrowEntryRemaining>0||unit.BurrowExitRemaining>0) : unit.IsFlying) || unit.IsBeingPulled) return;
            // Core reuses the legacy travel lifecycle; Tunnel still uses its own authored drawings.
            displacementTimedTunnel = timedTunnel;
            displacementReservedTunnel=reserved||unoccupied;displacementUnoccupiedTunnel=unoccupied;displacementOrigin=motion.From;
            displacementKind = motion.Kind;
            displacementFrom = from;
            displacementTo = to;
            displacementDestination = motion.To;
            displacementElapsed = 0;
            displacementDuration = duration;
            displacementCarryLift=inheritedLift;
            displacementStartedAt=motion.StartTick*CombatSimulation.TickDuration;
            displacementEndsAt=motion.EndTick*CombatSimulation.TickDuration;
            displacementActive = true;
            if(!forcedPush)FaceWorld(to - from);
            AnimateDisplacement(0);
            ApplyVisibleBoardFigureOffset();
            UpdateSorting();
        }

        private void ValidateDisplacementPresentation()
        {
            if (!displacementActive || displacementTimedDagata) return;
            // Death releases the cell and push flag immediately. Its authorized
            // visual path remains valid until landing, but never across reset/disable.
            if(dead && PresentingForcedPush && unit!=null && unit.isActiveAndEnabled &&
                unit.CombatResetVersion==displacementResetVersion)return;
            bool validCell=unit!=null&&(displacementUnoccupiedTunnel?
                unit.IsUnderground&&unit.ReservedCell==null&&
                (ReferenceEquals(unit.CurrentCell,displacementOrigin)||ReferenceEquals(unit.CurrentCell,displacementDestination)):
                displacementReservedTunnel?
                (ReferenceEquals(unit.CurrentCell,displacementOrigin)&&ReferenceEquals(unit.ReservedCell,displacementDestination)&&ReferenceEquals(displacementDestination?.ReservedBy,unit))||
                (ReferenceEquals(unit.CurrentCell,displacementDestination)&&ReferenceEquals(displacementDestination?.OccupiedBy,unit)):
                ReferenceEquals(unit.CurrentCell,displacementDestination)&&ReferenceEquals(displacementDestination?.OccupiedBy,unit));
            if (unit == null || !unit.IsAlive || !unit.isActiveAndEnabled ||
                unit.CombatResetVersion != displacementResetVersion ||
                !validCell ||
                dead || reviving || frozen ||
                (displacementTimedTunnel ? !(unit.IsFlying||unit.IsUnderground||unit.BurrowEntryRemaining>0||unit.BurrowExitRemaining>0) : unit.IsFlying) ||
                unit.IsBeingPulled || (!PresentingForcedPush&&!PresentingQuickHop&&displacementKind!=CombatDisplacementKind.Charge&&(moving || attacking || specialActive)))
            {
                SnapToCell();
                ResetPose();
            }
        }

        private void AnimateDisplacement(float dt)
        {
            if (displacementTimedDagata) { AnimateDagataJump(); return; }
            // Do not create a second travel clock or advance it from rendering while paused.
            displacementElapsed = PresentingQuickHop ? QuickHopElapsed(dt) : PresentingForcedPush ? ForcedPushElapsed(dt) : displacementTimedTunnel
                ? Mathf.Clamp(displacementDuration - (unit.IsUnderground?unit.UndergroundRemaining:unit.BurrowEntryRemaining>0?unit.BurrowEntryRemaining:unit.BurrowExitRemaining>0?unit.BurrowExitRemaining:unit.FlightRemaining), 0, displacementDuration)
                : displacementElapsed + dt;
            if(displacementKind==CombatDisplacementKind.Charge&&art.Id=="titanica"&&displacementClock!=null)
                displacementElapsed=Mathf.Clamp(displacementClock()-displacementStartedAt,0,displacementDuration);
            float phase = Mathf.Clamp01(displacementElapsed / displacementDuration);
            if (phase >= 1)
            {
                transform.position=displacementTo;
                displacementGroundWorldPosition=displacementTo;
                displacementLift=groundLift=0;
                ClearDisplacementPresentation();
                if(!dead){if(unit.IsUnderground)AnimateMineraUnderground();else AnimateIdle();}
                return;
            }
            var clip = art.Animation(facing);
            var profile = TileHopProfile.For(art.Id);
            float flight = profile.Flight(phase);
            float travel = displacementReservedTunnel || (displacementKind == CombatDisplacementKind.ForcedPush||displacementKind==CombatDisplacementKind.Charge)
                ? phase : Mathf.SmoothStep(0, 1, flight);
            Vector3 ground = Vector3.Lerp(displacementFrom, displacementTo, travel);
            displacementGroundWorldPosition = ground;
            displacementGroundY = ground.y;
            Vector3 offset = transform.InverseTransformVector(ground - transform.position);
            bool tinaJump=displacementKind==CombatDisplacementKind.Charge&&art.Id=="titanica";
            float arc = tinaJump
                ? 4f*phase*(1f-phase)*Mathf.Abs(mapper.CellSize.y)*
                    Mathf.Max(0,unit.BaseStats.AbilityValue("tina-frost-charge","jumpHeight",1.5f))
                : Mathf.Sin(flight*Mathf.PI)*Mathf.Abs(mapper.CellSize.y)*profile.Height;
            Sprite[] poses = displacementKind==CombatDisplacementKind.Charge?null:displacementKind == CombatDisplacementKind.Tunnel ? clip?.Tunnel : clip?.OpeningJump;
            if ((displacementKind == CombatDisplacementKind.OpeningJump||PresentingQuickHop) && (poses == null || poses.Length < 3))
                poses = clip?.HopLeft;
            if (poses != null && poses.Length >= 3 && displacementKind != CombatDisplacementKind.ForcedPush)
            {
                int index = unit.BurrowEntryRemaining>0?(phase<.5f?0:1):unit.BurrowExitRemaining>0?2:unit.IsUnderground?1:
                    phase < profile.Prepare ? 0 : phase < profile.Prepare + profile.Air ? 1 : 2;
                if(NativeEightFrameAnimation.Complete(poses))index=NativeEightFrameAnimation.SequenceFrame(phase);
                ShowFrame(poses[index], clip);
            }
            float lift = tinaJump||displacementKind == CombatDisplacementKind.OpeningJump||PresentingQuickHop ? arc :
                displacementKind == CombatDisplacementKind.Tunnel ? -arc : 0;
            float depth=Mathf.Max(0,unit.BaseStats.AbilityValue("la-minera-veta-expuesta","burrowDepth",.15f));
            if(displacementKind==CombatDisplacementKind.Tunnel&&unit.IsUnderground)lift=-Mathf.Abs(mapper.CellSize.y)*depth;
            if(displacementKind==CombatDisplacementKind.Tunnel&&unit.BurrowEntryRemaining>0)lift=-Mathf.Abs(mapper.CellSize.y)*depth*phase;
            if(displacementKind==CombatDisplacementKind.Tunnel&&unit.BurrowExitRemaining>0)lift=-Mathf.Abs(mapper.CellSize.y)*depth*(1-phase);
            lift+=UnitVisibleMotionTiming.RemainingLift(displacementCarryLift,displacementElapsed);
            displacementLift=lift;
            visualRoot.localPosition = offset + transform.InverseTransformVector(Vector3.up * lift);
            // These dive/traverse/emerge drawings do not decide Core targetability or travel duration.
            shadow.transform.localPosition = offset + new Vector3(0,-.035f,.02f);
            if (tinaJump||displacementKind == CombatDisplacementKind.OpeningJump||PresentingQuickHop)
            {
                float air = tinaJump?4f*phase*(1f-phase):Mathf.Sin(flight*Mathf.PI);
                shadow.transform.localScale *= 1 - air * (tinaJump?.22f:.09f);
                shadow.color = new Color(.015f, .025f, .035f, ShadowOpacity - air * .05f);
            }
        }
        private void AnimateMineraUnderground()
        {
            var clip=art.Animation(facing);var poses=clip?.Tunnel;
            if(poses!=null&&poses.Length>=3)ShowFrame(poses[NativeEightFrameAnimation.Complete(poses)?4:1],clip);
            float depth=Mathf.Max(0,unit.BaseStats.AbilityValue("la-minera-veta-expuesta","burrowDepth",.15f));
            visualRoot.localPosition=transform.InverseTransformVector(Vector3.down*Mathf.Abs(mapper!=null?mapper.CellSize.y:1)*depth);
        }
    }
}
