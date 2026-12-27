using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public enum CharacterVfxKind { None, EarthTrail, Ray, Whip }

    public static class CharacterVfxGeometry
    {
        public const int Segments = 9;

        public static CharacterVfxKind Kind(string characterId, string action)
        {
            if (characterId == "la-minera" && (action == "la-minera-tunel-subterraneo" || action == "la-minera-veta-expuesta"))
                return CharacterVfxKind.EarthTrail;
            if (characterId == "sepora" && (action == "basic" || action == "sepora-storm") ||
                characterId == "stein" && action == "stenko-chain-lightning")
                return CharacterVfxKind.Ray;
            if (characterId == "hymay" && action == "basic") return CharacterVfxKind.Whip;
            return CharacterVfxKind.None;
        }

        public const int WhipSegments = 16;
        public static float WhipWidth(float tiles)
            => float.IsNaN(tiles) || float.IsInfinity(tiles) || tiles <= 0 ? .1f : Mathf.Clamp(tiles, .01f, 1);
        // Full outer thickness and inner strand use the same tile-to-pixel conversion in field and preview.
        public static float WhipThickness(int pass, float tiles, float cellPixels)
            => WhipWidth(tiles) * cellPixels * (pass == 0 ? 1 : .4f);
        public static Vector2 WhipPoint(Vector2 source, Vector2 target, int index, float reach, float extension, bool retract)
        {
            if (index <= 0) return source;
            var delta = target - source;
            var normal = delta.sqrMagnitude > .01f ? new Vector2(-delta.y, delta.x).normalized : Vector2.up;
            float t = Mathf.Clamp01(index / (float)WhipSegments);
            float amplitude = Mathf.Min(30, delta.magnitude * .2f) * (retract ? .7f : 1 - extension * .88f);
            return source + delta * (t * reach) + normal * Mathf.Sin(t * Mathf.PI * 2 - extension * 2) * Mathf.Sin(t * Mathf.PI) * amplitude;
        }

        public static float Width(float scale)
            => float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0 ? 1 : Mathf.Clamp(scale, .1f, 5);

        public static Vector2 RayPoint(Vector2 from, Vector2 to, int i)
        {
            if (i <= 0) return from;
            if (i >= Segments) return to;
            Vector2 direction = (to - from).normalized;
            Vector2 perpendicular = new Vector2(-direction.y, direction.x);
            return Vector2.Lerp(from, to, i / (float)Segments) + perpendicular * (i % 2 == 0 ? -5 : 5);
        }

        public static float RayThickness(int pass, float width) => (pass == 0 ? 7 : 2) * Width(width);

        static float DustPhase(int i, int count, float clock) => Mathf.Repeat(clock * 2 + i / (float)Mathf.Max(1, count), 1);

        public static Vector2 EarthMote(int i, int count, float clock, float width, float size)
        {
            float phase = DustPhase(i, count, clock);
            float spread = (i - (count - 1) * .5f) * 8 + Mathf.Sin((i + 1) * 2.4f) * phase * 3;
            return new Vector2(spread * Width(width), phase * 9) * size;
        }

        public static float EarthAlpha(int i, int count, float clock) => (1 - DustPhase(i, count, clock)) * .8f;
    }
}
