using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // No MonoBehaviour, state machine, clock, random source or gameplay event. All phases come from UnitPresentation.
    public static class WoodenDummyRigMotion
    {
        public struct ArmPose
        {
            public Vector2 Shoulder, Size;
            public float Angle;
            public bool Shortened;
            public int Depth;
        }
        public struct Pose
        {
            public ArmPose Left, Right;
            public float Coil, Drive;
        }
        public static Vector2 Direction(UnitFacing facing)
        {
            float angle = (int)facing * Mathf.PI / 4;
            return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
        }
        public static Pose Sample(UnitFacing facing, bool attacking, float windup, float recovery,
            bool contact, float idle, float hop, WoodenDummyRigSettings settings)
        {
            windup = Mathf.Clamp01(windup); recovery = Mathf.Clamp01(recovery);
            float start = settings != null ? Mathf.Clamp(settings.ExtensionStarts, .1f, .9f) : .48f;
            float extension = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(start, 1, windup));
            float drive = !attacking ? 0 : contact ? 1 - Mathf.SmoothStep(0, 1, recovery) : extension;
            float coil = attacking && !contact ? Mathf.Sin(windup * Mathf.PI) * (1 - extension) : 0;
            var forward = Direction(facing);
            float side = Mathf.Abs(forward.x), sign = forward.x < 0 ? -1 : 1;
            float sway = idle * (settings != null ? settings.IdleArmDegrees : 2) +
                hop * (settings != null ? settings.HopArmDegrees : 11);
            var pose = new Pose { Coil = coil, Drive = drive };
            pose.Left = Arm(-1, forward, side, sign, sway, drive, coil);
            pose.Right = Arm(1, forward, side, sign, sway, drive, coil);
            return pose;
        }
        static ArmPose Arm(float armSide, Vector2 forward, float side, float sign, float sway, float drive, float coil)
        {
            float spread = Mathf.Lerp(.70f, .22f, side);
            var shoulder = new Vector2(armSide * spread, 1.83f + armSide * sign * .10f * side);
            // Front/back use two simultaneous peg jabs. Profile uses the near peg, with the far peg counterbalancing.
            bool near = side < .1f || armSide == -sign;
            float weight = near ? 1 : Mathf.Lerp(1, .35f, side);
            float rest = armSide > 0 ? -25 - sway : 205 + sway;
            float profileRest = near ? sign > 0 ? -65 : 245 : sign > 0 ? 35 : 145;
            rest = Mathf.LerpAngle(rest, profileRest, side * side);
            float target = Mathf.Atan2(forward.y, forward.x) * Mathf.Rad2Deg;
            float turn = drive * weight;
            float angle = Mathf.LerpAngle(rest + armSide * coil * 22, target, turn);
            // Stable sprite selection for the entire action; no one-frame long/short arm swaps at contact.
            bool shortArm = side > .92f && !near;
            float length = shortArm ? .50f : Mathf.Lerp(.92f, .78f, drive * (1 - side));
            return new ArmPose
            {
                Shoulder = shoulder, Size = new Vector2(length, .66f), Angle = angle, Shortened = shortArm,
                Depth = side > .1f ? near ? 1 : -1 : 1
            };
        }
    }
}
