using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // Art review data only. This type does not register a selectable map or a progression reward.
    [CreateAssetMenu(menuName = "Monster Pouch/Art review/Nation board artwork")]
    public sealed class NationBoardArtwork : ScriptableObject
    {
        public string NationId, DisplayName;
        public Sprite Miniature, LobbyBackground;
        // One continuous painted environment. Coordinates are normalized from the TOP LEFT.
        // The source's quiet courtyard is mapped to the existing logical board, never vice versa.
        public Sprite CombatPanorama;
        [Tooltip("Continuous overhead painting behind the registered frame and cells.")]
        public Sprite EnvironmentPlate;
        [Tooltip("Optional seamless floor material and transparent scenery painted above it.")]
        public Texture2D GroundPattern, GroundDecorations;
        [Tooltip("Opt-in: original painted canvas is registered to the existing board by geometry, not by editing pixels or moving the camera.")]
        public bool RegisterPaintedCanvas;
        [Tooltip("Playable opening in original full-canvas coordinates, normalized TOP LEFT: TL, TR, BR, BL. Include virtual intersections under rounded corners.")]
        public Vector2[] PaintedBoardQuad = new Vector2[0];
        [Tooltip("Optional frame-only opening anchors TL, TR, BR, BL in its own full canvas. Exactly four entries override the common source quad; any other length uses PaintedBoardQuad.")]
        public Vector2[] FramePaintedBoardQuad = new Vector2[0];
        [Tooltip("Opaque clean full-canvas ground, without frame, grid or duplicated decorations. Shares registration with every painted-canvas piece.")]
        public Texture2D PaintedCanvasGround;
        [System.Serializable]
        public sealed class ArtworkPiece
        {
            public string Name;
            public Texture2D Texture;
            [Tooltip("Draw this decoration over the registered board rim.")]
            public bool AboveFrame;
            [Tooltip("Only with RegisterPaintedCanvas. Texture is an unrectified painted layer. BoardRect=(0,0,1,1) preserves its approved source placement; x/y move in board units.")]
            public bool UsePaintedCanvas;
            [Tooltip("Location of this already-cropped texture inside the original canvas, normalized TOP LEFT. This does not crop pixels from the assigned texture. Full-canvas alpha layers use (0,0,1,1).")]
            public Rect CanvasSourceRect = new Rect(0, 0, 1, 1);
            [Tooltip("Bottom-left normalized rectangle relative to BoardWorldBounds (6 columns x 10 rows). Values outside 0..1 are allowed. Texture is already rectified to the world plane.")]
            public Rect BoardRect = new Rect(0, 0, 1, 1);
        }
        [Tooltip("Optional independent cutouts, ordered back to front. Above the ground, below playable cells and characters. An empty list preserves the original scenery.")]
        public ArtworkPiece[] ArtworkPieces = new ArtworkPiece[0];
        [Tooltip("Optional transparent fissures, using the exact same world UVs as GroundPattern, below GroundDecorations.")]
        public Texture2D GroundFissures;
        [Tooltip("Optional monochrome cell surface. Import as linear data (sRGB off); 0.92-1.0 multiplies the existing cell and frenzy colours. Bilinear, one full texture per cell.")]
        public Texture2D BoardCellGrain;
        [Tooltip("Width of one ground pattern repeat measured in logical board widths.")]
        [Range(.125f, 8)] public float GroundPatternBoardWidths = .75f;
        [Tooltip("Ground pattern UV phase at the logical board centre; shared by floor and decorations.")]
        public Vector2 GroundPatternPhase = new Vector2(.15f, .46f);
        [Tooltip("Cutout of the original frame. Keep transparent padding around all four edges.")]
        public Texture2D RegisteredFrame;
        [Tooltip("The registered rim has a transparent centre and covers the four edges of the playable path.")]
        public bool FrameMasksPlayablePath;
        [Tooltip("Transparent opening in the separate rim texture, normalized from its top-left corner.")]
        public Rect RegisteredOpening;
        [Tooltip("Crop of the original painting used by RegisteredFrame, in bottom-left normalized coordinates.")]
        public Rect FrameSourceRect;
        public Rect PlayableArea = new Rect(.42105263f, .30851064f, .15071770f, .37340426f);
        // Phones have a separately composed environment around the same logical courtyard.
        public Sprite CombatPortrait;
        public Rect PortraitPlayableArea = new Rect(.19286224f, .280444f, .6142755f, .394726f);
        // Optional painted grid intersections, row-major, normalized from the top left.
        // Register original artwork to the existing cells; never resize the logical board.
        public Vector2[] PaintedGrid = new Vector2[0];
        public Color GridLine = new Color(.035f, .075f, .075f, .48f);
        [Range(.2f, 2)] public float GridLineWidth = 1.35f;
        public Sprite FloorTexture, TileTexture, HorizontalFrame, VerticalFrame, Backdrop, FlowerCluster;
        public Color Light = new Color(.72f, .82f, .62f, 1);
        public Color Dark = new Color(.40f, .61f, .43f, 1);
        public Color FrameTint = Color.white;
        public Color FloorTint = Color.white;
        [Min(16)] public float FloorTileWidth = 160;
        [Min(16)] public float BackdropWidth = 320;
        [Min(8)] public float FlowerWidth = 36;
    }
}
