using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        public const float CloneBodyOpacity=.68f;
        Func<bool> cloneAppearance;
        public void BindCloneAppearance(Func<bool> identity)
        {cloneAppearance=identity;ApplyCloneAppearance();}
        void ApplyCloneAppearance()
        {
            if(cloneAppearance?.Invoke()!=true)return;
            // A cap preserves invisibility and death/revival fades. Never touch
            // renderer visibility, the ground circle, shadows, effects or HUD.
            Cap(body);Cap(torso);Cap(leftFoot);Cap(rightFoot);Cap(hammerJaw);Cap(hammerNeck);
        }
        static void Cap(SpriteRenderer renderer)
        {
            if(renderer==null)return;var tint=renderer.color;
            tint.a=Mathf.Min(tint.a,CloneBodyOpacity);renderer.color=tint;
        }
    }
}
