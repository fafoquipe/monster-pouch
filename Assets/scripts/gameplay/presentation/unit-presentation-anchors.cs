using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    /// <summary>Read-only render geometry. Status lifetime and eligibility remain in the simulation.</summary>
    public readonly struct UnitPresentationAnchors
    {
        public readonly BattleUnit Unit;
        public readonly int UnitResetVersion;
        public readonly BoardCell OccupiedCell;
        public readonly Vector3 GroundWorldPosition, FootPivotWorldPosition, HeadWorldPosition;
        public readonly Bounds OccupiedCellWorldBounds;
        public readonly Vector2 ReferenceBodyWorldSize;
        public readonly bool HasCalibratedBodyReference;
        public readonly UnitFacing Facing;
        public readonly int BodySortingLayerId, BodySortingOrder;

        public UnitPresentationAnchors(BattleUnit unit, Vector3 ground, Vector3 foot, Vector3 head,
            Bounds cellBounds, Vector2 referenceSize, bool calibrated, UnitFacing facing,
            int sortingLayerId, int sortingOrder)
        {
            Unit = unit; UnitResetVersion = unit.CombatResetVersion; OccupiedCell = unit.CurrentCell;
            GroundWorldPosition = ground; FootPivotWorldPosition = foot; HeadWorldPosition = head;
            OccupiedCellWorldBounds = cellBounds; ReferenceBodyWorldSize = referenceSize;
            HasCalibratedBodyReference = calibrated; Facing = facing;
            BodySortingLayerId = sortingLayerId; BodySortingOrder = sortingOrder;
        }
    }

    public sealed partial class UnitPresentation
    {
        Bounds lastAnchorCellBounds;
        bool hasAnchorCellBounds;

        /// <summary>Rotating body contact; the upright VitalsHeadWorldPosition remains the HUD anchor.</summary>
        public Vector3 VisibleHeadWorldPosition
        {
            get
            {
                if(visualRoot==null)return transform.position;
                // Vitals already applies calibrated world scale, flip and roll-pivot compensation.
                // Rotate that world-sized offset once; never scale it a second time.
                return visualRoot.position+visualRoot.rotation*(VitalsHeadWorldPosition-visualRoot.position);
            }
        }

        void CacheAnchorCellBounds(BoardCell cell=null)
        {
            if(mapper==null || !mapper.TryGetWorldPosition(cell??unit?.CurrentCell,out var center))return;
            lastAnchorCellBounds=new Bounds(center,new Vector3(Mathf.Abs(mapper.CellSize.x),Mathf.Abs(mapper.CellSize.y),0));
            hasAnchorCellBounds=true;
        }

        public bool TryGetPresentationAnchors(out UnitPresentationAnchors anchors)
        {
            anchors = default;
            if (unit == null || art == null || visualRoot == null || body == null || mapper == null) return false;
            CacheAnchorCellBounds();
            if(!hasAnchorCellBounds)return false;
            // A dead actor no longer occupies a cell. Retain the last measured cell
            // only as size/reference geometry, while body/ground follow the visible tail.
            Vector3 ground = VisibleGroundWorldPosition;
            Vector3 parentScale = transform.lossyScale;
            // AuthoredWorldWidth is the measured body width, not current weapon/swing bounds.
            var referenceArt=art.CosmeticSizeReference??art;float referenceScale=baseScale;
            if(!object.ReferenceEquals(referenceArt,art)&&art.Portrait!=null&&referenceArt.Portrait!=null)
                referenceScale*=art.ReferencePixelWidth*referenceArt.Portrait.pixelsPerUnit/
                    Mathf.Max(.001f,referenceArt.ReferencePixelWidth*art.Portrait.pixelsPerUnit);
            float width=referenceArt.Portrait!=null?referenceArt.ReferencePixelWidth/referenceArt.Portrait.pixelsPerUnit*Mathf.Abs(referenceScale*parentScale.x):0;
            // Effect reference dimensions inherit the canonical body. HUD world position
            // still uses the costume's separately registered feet/head offset above.
            float height=referenceArt.VitalsHeadAnchor.y*Mathf.Abs(referenceScale*parentScale.y);
            bool calibrated = width > 0 && height > 0 && !float.IsNaN(width) && !float.IsInfinity(width) &&
                !float.IsNaN(height) && !float.IsInfinity(height);
            if (!calibrated) { width = 0; height = 0; } // Never substitute attack/weapon bounds.
            var cellBounds = lastAnchorCellBounds;
            anchors = new UnitPresentationAnchors(unit, ground, visualRoot.position, VisibleHeadWorldPosition,
                cellBounds, new Vector2(width, height), calibrated, facing, body.sortingLayerID, body.sortingOrder);
            return true;
        }
    }
}
