using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        static readonly Vector2[] MoonkenCoinCenters={new Vector2(-.08690f,1.27776f),new Vector2(-.05015f,1.26630f),new Vector2(.10322f,1.19315f),new Vector2(.21184f,1.25238f),new Vector2(-.00331f,1.16588f),new Vector2(-.02820f,1.24951f),new Vector2(-.12628f,1.26129f),new Vector2(-.03362f,1.22268f)};
        // Local units from the pose owner's final moonken.json, N NE E SE S SW W NW.
        // Read the displayed sprite, not a second estimated animation clock.
        public bool TryGetMoonkenCoinAnchor(out int frame,out Vector3 world)
        {
            frame=-1;world=Vector3.zero;
            if(art?.Id!="blotan"||unit==null||!unit.IsAlive||dead||reviving||body==null)return false;
            var passive=animationProfiles?.Passive;
            // Income is a Passive reaction, never a fabricated Super or a basic.
            if(passive==null||!ReferenceEquals(authoredReaction,passive))return false;
            var frames=passive.Frames(facing);if(frames==null)return false;
            frame=System.Array.IndexOf(frames,body.sprite);if(frame<0)return false;
            Vector3 local=MoonkenCoinCenters[(int)facing];
            if(body.flipX)local.x=-local.x;if(body.flipY)local.y=-local.y;
            world=body.transform.TransformPoint(local);return true;
        }
    }
}
