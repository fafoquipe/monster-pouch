using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        // Reuse the already-owned torso/left-foot renderers as two peg arms. No extra GOs, Materials or Update loops.
        WoodenDummyRigSettings woodenSettings;
        MonsterPouch.Gameplay.Units.BattleUnit woodenArrivalUnit;
        int woodenArrivalResetVersion;
        float woodenArrivalElapsed;
        bool woodenArrivalActive;
        int woodenLeftDepth, woodenRightDepth;

        void ResetWoodenDummyRig()
        {
            if (!woodenDummy) { woodenArrivalActive = false; woodenArrivalUnit = null; return; }
            woodenSettings = Resources.Load<WoodenDummyRigSettings>("MonsterPouch/WoodenDummy/rig-settings");
            woodenArrivalActive = unit != null && (unit != woodenArrivalUnit ||
                unit.CombatResetVersion != woodenArrivalResetVersion);
            woodenArrivalUnit = unit;
            woodenArrivalResetVersion = unit?.CombatResetVersion ?? 0;
            woodenArrivalElapsed = 0;
        }

        // Disable/reuse cancels the old entrance without rearming it on the next frame.
        void CancelWoodenDummyArrival() => woodenArrivalActive = false;

        void ApplyWoodenDummyRig(float dt)
        {
            if (!woodenDummy || !WoodenDummyArt.IsWooden(art) || body == null) return;
            if (woodenArrivalActive && (unit == null || unit != woodenArrivalUnit ||
                unit.CombatResetVersion != woodenArrivalResetVersion)) CancelWoodenDummyArrival();
            bool controlled = displacementActive || flightMotion || pullMotion || dashMotion || backflipMotion ||
                unit != null && (unit.IsStunned || unit.IsUnderground);
            bool strike = attacking && !dead && !reviving && !controlled && !frozen;
            float windup = attackContactDelay <= 0 ? 1 : Mathf.Clamp01(attackElapsed / attackContactDelay);
            bool contact = attackElapsed + .00001f >= attackContactDelay;
            float recovery = Mathf.Clamp01((attackElapsed - attackContactDelay - attackHoldDuration) /
                Mathf.Max(.0001f, attackRecoveryDuration));
            var idle = IdlePose;
            float hop = moving && !controlled ? Mathf.Sin(Mathf.Clamp01(moveElapsed / Mathf.Max(.001f, moveDuration)) * Mathf.PI) * dummyHopSide : 0;
            var pose = WoodenDummyRigMotion.Sample(facing, strike, windup, recovery, contact,
                !moving && !strike && !dead && !reviving && !frozen && !controlled ? idle.Envelope * idle.Amount : 0,
                hop, woodenSettings);
            if (strike)
            {
                float reach = woodenSettings != null ? woodenSettings.AttackReach : .09f;
                float lean = woodenSettings != null ? woodenSettings.AttackLeanDegrees : 8;
                // Attack direction is committed by the existing Attack event, shared by body and peg thrust.
                RockWoodenDummy(-attackDirection.x * lean * (pose.Drive - pose.Coil * .5f), 0);
                visualRoot.localPosition += attackDirection * reach * (pose.Drive - pose.Coil * .35f);
                visualRoot.localScale = Vector3.one * baseScale;
            }
            // The movement owner samples the authorized lethal push before this rig.
            // Keep its world-space offset and shadow until landing; it alone advances deathElapsed.
            if (dead && !IsFinishingLethalPush)
            {
                float t = Mathf.Clamp01(deathElapsed / DeathDuration);
                float fallEnd = woodenSettings != null ? Mathf.Clamp(woodenSettings.DefeatFallEnd, .25f, .85f) : .65f;
                float fall = Mathf.SmoothStep(0, 1, Mathf.Clamp01(t / fallEnd));
                float sign = WoodenDummyRigMotion.Direction(facing).x < 0 ? -1 : 1;
                float degrees = woodenSettings != null ? woodenSettings.DefeatDegrees : 78;
                // Rigid fall about the grounded base. Actor world position, board reservation and death clock stay untouched.
                RockWoodenDummy(sign * degrees * fall, 0);
                visualRoot.localScale = Vector3.one * baseScale;
                float fadeStart = woodenSettings != null ? Mathf.Clamp(woodenSettings.DefeatFadeStart, .4f, .9f) : .68f;
                float alpha = 1 - Mathf.InverseLerp(fadeStart, 1, t);
                body.color = new Color(body.color.r, body.color.g, body.color.b, alpha);
                body.enabled = t < 1;
                shadow.enabled = false;
                pose.Left.Angle -= fall * 22; pose.Right.Angle += fall * 22;
            }
            if (woodenArrivalActive)
            {
                // Root blocks locomotion/entrance only; rooted units may still strike.
                if (dead || reviving || attacking || moving || controlled || frozen ||
                    unit != null && unit.IsRooted) CancelWoodenDummyArrival();
                else
                {
                    woodenArrivalElapsed += Mathf.Max(0, dt);
                    float duration = woodenSettings != null ? woodenSettings.ArrivalSeconds : .24f;
                    float t = duration <= 0 ? 1 : Mathf.Clamp01(woodenArrivalElapsed / duration);
                    float reveal = Mathf.SmoothStep(0, 1, t);
                    body.color = new Color(body.color.r, body.color.g, body.color.b, body.color.a * reveal);
                    visualRoot.localPosition += Vector3.up * Mathf.Sin(t * Mathf.PI) *
                        (woodenSettings != null ? woodenSettings.ArrivalLift : .08f);
                    if (t >= 1) woodenArrivalActive = false;
                }
            }
            // Character/skin systems never own the dummy's two rig slots; shadow remains the existing team renderer.
            SetWoodenArm(torso, pose.Left);
            SetWoodenArm(leftFoot, pose.Right);
            rightFoot.enabled = false;
            woodenLeftDepth = pose.Left.Depth; woodenRightDepth = pose.Right.Depth;
            SortWoodenDummyRig();
        }

        void SetWoodenArm(SpriteRenderer renderer, WoodenDummyRigMotion.ArmPose pose)
        {
            var sprite = WoodenDummyArt.Arm(pose.Shortened);
            renderer.sprite = sprite;
            renderer.enabled = body.enabled && sprite != null;
            renderer.forceRenderingOff = body.forceRenderingOff;
            renderer.color = body.color;
            renderer.flipX = renderer.flipY = false;
            renderer.sharedMaterial = body.sharedMaterial;
            renderer.transform.localPosition = pose.Shoulder;
            renderer.transform.localRotation = Quaternion.Euler(0, 0, pose.Angle);
            if (sprite != null)
                renderer.transform.localScale = new Vector3(pose.Size.x / sprite.bounds.size.x, pose.Size.y / sprite.bounds.size.y, 1);
        }
        void SortWoodenDummyRig()
        {
            if (!woodenDummy || body == null) return;
            torso.sortingLayerID = leftFoot.sortingLayerID = body.sortingLayerID;
            torso.sortingOrder = body.sortingOrder + woodenLeftDepth;
            leftFoot.sortingOrder = body.sortingOrder + woodenRightDepth;
        }
    }
}
