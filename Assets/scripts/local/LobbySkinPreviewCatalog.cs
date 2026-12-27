using UnityEngine;

namespace MonsterPouch.Local
{
    // Colors copied from the existing style/nation assets. No asset references: reading
    // card metadata must not load combat panoramas, miniature maps or lobby pedestals.
    internal static class LobbySkinPreviewCatalog
    {
        internal static string ResourcePath(string id) => "MonsterPouch/UI/LobbyPreviews/lobby-preview-" + id;
        internal static Color Background(string id)
        {
            switch (id)
            {
                case "classic": return new Color(.16f, .22f, .27f);
                case "lounge": return new Color(.14f, .24f, .24f);
                case "royal": return new Color(.27f, .18f, .17f);
                case "casino-night": return new Color(.098f, .133f, .22f);
                default: return new Color(.03f, .15f, .43f);
            }
        }

    }
}
