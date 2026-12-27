using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    // A flight consumer's last valid sample of the existing presentation-anchor contract.
    // Never resolves a cell, writes a Transform, retargets combat or owns unit presentation.
    public sealed class ProjectileVisualTarget
    {
        readonly BattleUnit unit;
        readonly UnitPresentation view;
        readonly int reset;
        readonly Vector3 offset;
        readonly bool hadView;
        readonly bool bodyCenter;
        Vector3 last;
        public bool IsCurrent=>unit==null||unit.CombatResetVersion==reset;
        // Use this for a victim/attached contact. Emission sockets and ground effects
        // deliberately retain the foot+offset constructor below.
        public static ProjectileVisualTarget Center(BattleUnit target)
            =>new ProjectileVisualTarget(target,Vector3.zero,true);
        public ProjectileVisualTarget(BattleUnit target,Vector3 visualOffset)
            :this(target,visualOffset,false) { }
        ProjectileVisualTarget(BattleUnit target,Vector3 visualOffset,bool center)
        {
            bodyCenter=center;
            unit=target;reset=target!=null?target.CombatResetVersion:0;offset=visualOffset;
            view=target!=null?target.GetComponent<UnitPresentation>():null;
            hadView=view!=null;
            // Viewless actors occur in isolated fixtures. Never return to this fallback after capture.
            var root=view!=null?view.VisualRoot:null;
            last=root!=null?root.position+root.rotation*offset:
                (target!=null?target.transform.position:Vector3.zero)+offset;
            Sample();
        }
        public Vector3 Sample()
        {
            if(!IsCurrent)return last;
            if(view!=null)
            {
                if(view.gameObject.activeInHierarchy&&!view.DeathFinished&&view.Renderer!=null&&view.Renderer.enabled&&
                    view.TryGetPresentationAnchors(out var anchors)&&anchors.Unit==unit&&anchors.UnitResetVersion==reset)
                    // Offset is already calibrated in world units. Rotate with the body
                    // during a fall/roll, without applying its size a second time.
                    // Calibrated body geometry excludes weapon/particle/transparent bounds.
                    // Both endpoints already include the current hop, squash, flip and roll.
                    last=bodyCenter
                        ? Vector3.Lerp(anchors.FootPivotWorldPosition,anchors.HeadWorldPosition,.5f)
                        : anchors.FootPivotWorldPosition+view.VisualRoot.rotation*offset;
            }
            else if(!hadView&&unit!=null&&unit.IsAlive&&unit.isActiveAndEnabled)
                last=unit.transform.position+offset;
            return last;
        }
    }
}
