using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // Cosmetic identity; it need not register a combat map or progression stage.
    [CreateAssetMenu(menuName = "Monster Pouch/Lobby artwork")]
    public sealed class LobbyArtwork : ScriptableObject
    {
        public string Id;
        public Sprite Background;
        public Sprite ProgressionBackdrop;
        [Tooltip("Inicio del suelo libre en el fondo activo / Clear floor start in the active background (top-left normalized).") ]
        [Range(0,1)] public float BackgroundFloorStart;
        public Sprite Pedestal;
        [Tooltip("Surface center where the character's feet rest; normalized from the top left of the pedestal sprite.")]
        public Vector2 PedestalFootAnchor = new Vector2(.5f, .23f);
        [Tooltip("Pedestal width in the existing 540 x 960 UI. Character scale is independent.")]
        [Min(1)] public float DisplayPedestalWidth = 256;

        [Tooltip("Centre of the base footprint, normalized in the cropped pedestal sprite from its top left. Measured from the painted contact curve, not the badge or PNG margins.")]
        public Vector2 PedestalGroundCenter = new Vector2(.5f,.72f);
        [Tooltip("Width and perspective depth of the ground footprint, relative to the cropped sprite. Does not scale the pedestal or character.")]
        public Vector2 PedestalGroundSize = new Vector2(1,.54f);
        [Tooltip("Soft contact edge in the existing 540 x 960 UI.")]
        [Range(1,8)] public float PedestalGroundSoftness = 3;

        public Rect PedestalGroundFrame(Rect pedestalFrame)
        {
            Vector2 center=pedestalFrame.position+Vector2.Scale(pedestalFrame.size,PedestalGroundCenter);
            Vector2 size=Vector2.Scale(pedestalFrame.size,PedestalGroundSize)+Vector2.one*(Mathf.Clamp(PedestalGroundSoftness,1,8)*2);
            return new Rect(center-size*.5f,size);
        }

        public static LobbyArtwork Find(string mapId) =>
            Resources.Load<LobbyArtwork>("MonsterPouch/Styles/Lobbies/" + mapId);

        // Fill the physical viewport uniformly, cropping at its edges. Only the excess
        // width beyond 21:9 may form side margins; characters never affect framing.
        public const float MaximumCoverAspect = 21f / 9f;
        public Rect Frame(Rect viewport)
        {
            return Background == null ? default : Frame(viewport, Background.rect.size);
        }

        // Shared by the startup background; keep one coverage policy for both screens.
        public static Rect Frame(Rect viewport, Vector2 sourceSize)
        {
            if (viewport.width <= 0 || viewport.height <= 0 || sourceSize.x <= 0 || sourceSize.y <= 0) return default;
            float aspect = sourceSize.x / sourceSize.y;
            float coveredWidth = Mathf.Min(viewport.width, viewport.height * MaximumCoverAspect);
            float height = Mathf.Max(viewport.height, coveredWidth / aspect);
            float width = height * aspect;
            return new Rect(viewport.center.x - width * .5f,
                viewport.center.y - height * .5f, width, height);
        }

        public Rect PedestalFrame(Vector2 feet, float width = 0)
        {
            if (Pedestal == null) return default;
            if (width <= 0) width = DisplayPedestalWidth;
            float height = width * Pedestal.rect.height / Pedestal.rect.width;
            return new Rect(feet.x - width * PedestalFootAnchor.x,
                feet.y - height * PedestalFootAnchor.y, width, height);
        }
    }
}
