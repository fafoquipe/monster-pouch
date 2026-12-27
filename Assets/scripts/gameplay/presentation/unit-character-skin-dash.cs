using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // One optional, presentation-only sampler. No Local assembly dependency.
    public sealed partial class UnitPresentation
    {
        Func<UnitFacing,float,Sprite> characterSkinDash;
        public void BindCharacterSkinDash(Func<UnitFacing,float,Sprite> sample){characterSkinDash=sample;}
        // Cosmetics read the existing motion clock, including interrupted walks.
        public Vector3 DashVisualOrigin => moveFrom;
        public float DashVisualProgress => Mathf.Clamp01(moveElapsed/Mathf.Max(.001f,moveDuration));
        void ApplyCharacterSkinDash()
        {
            if(characterSkinDash==null||!dashMotion||body==null||dead||reviving)return;
            var sprite=characterSkinDash(facing,DashVisualProgress);if(sprite==null)return;
            RestoreSmoothPose();
            body.enabled=true;body.sprite=sprite;body.flipX=false;
            body.transform.localPosition=Vector3.zero;body.transform.localRotation=Quaternion.identity;body.transform.localScale=Vector3.one;
            if(torso!=null)torso.enabled=false;if(leftFoot!=null)leftFoot.enabled=false;if(rightFoot!=null)rightFoot.enabled=false;
            // visualRoot, route, dash completion, contact and simulation remain owned by AnimateDash.
        }
    }
}
