using System;
using UnityEngine;

namespace MonsterPouch.Local
{
    // One texture per actual artwork, shared by every source of that pouch.
    // Character-only legacy saves keep their own painting; never substitute a
    // differently shaped pouch merely to make its animation available.
    static class CasePouchPoseLibrary
    {
        public static Texture2D Load(Sprite artwork)
        {
            if (artwork == null) return null;
            string key = artwork.name;
            switch (key)
            {
                case "blue": case "naturalis": case "aquarion":
                case "geothar": case "volkanar": case "aireola": case "royal":
                    return Resources.Load<Texture2D>("MonsterPouch/PouchOpening/" + key);
                default: return null;
            }
        }

        // Nearest authored pose. 1/3 and 2/3 are the existing tap targets.
        public static int Frame(float amount)
        {
            if (float.IsNaN(amount)) return 0;
            return amount < 1f / 6f ? 0 : amount < .5f ? 1 : amount < 5f / 6f ? 2 : 3;
        }

        public static Rect UV(int frame, Texture2D sheet)
        {
            frame = Mathf.Clamp(frame, 0, 3);
            // Rows in the delivered PNG read top to bottom. Sample half a texel
            // inside each cell; transparent gutters also survive ASTC blocks.
            float x = (frame % 2) * .5f, y = frame < 2 ? .5f : 0;
            float dx = .5f / sheet.width, dy = .5f / sheet.height;
            return new Rect(x + dx, y + dy, .5f - 2 * dx, .5f - 2 * dy);
        }
    }
}
