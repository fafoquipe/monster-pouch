using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    [Serializable]
    public sealed class EightDirectionAttackFxClip
    {
        public string UnitId, Action, Layer, Kind, Anchor;
        public Sprite[] Frames = Array.Empty<Sprite>();
        public Rect[] VisibleRects = Array.Empty<Rect>();
        public bool Directional;
        public Sprite Sample(int direction, float progress)
        {
            if (Frames == null || Frames.Length != 64 || progress < 0 || progress >= 1) return null;
            return Frames[Mathf.Clamp(direction, 0, 7) * 8 + Mathf.Min(7, Mathf.FloorToInt(progress * 8))];
        }
    }

    // Presentation data only. The importer and player never register combat events.
    public sealed class EightDirectionAttackFxLibrary : ScriptableObject
    {
        public EightDirectionAttackFxClip[] Clips = Array.Empty<EightDirectionAttackFxClip>();
        public EightDirectionAttackFxClip Get(string unit, string action, string layer)
        {
            foreach (var clip in Clips)
                if (clip != null && clip.UnitId == unit && clip.Action == action && clip.Layer == layer) return clip;
            return null;
        }
    }

    public static class EightDirectionAttackFx
    {
        // Direction order matches UnitFacing: n ne e se s sw w nw.
        // Call with a phase from the simulation-owned visual clock. An impact layer
        // must be sampled only after the authoritative impact event, never a timer guess.
        // Use this on the existing visual producer slot: do not add a second producer.
        public static bool Apply(SpriteRenderer view, EightDirectionAttackFxClip clip,
            int direction, float phase, Vector3 source, Vector3 target,
            float displayWorldUnits, bool authoritativeContact = false)
        {
            if (view == null) return false;
            bool impact = clip != null && clip.Anchor == "target";
            var sprite = impact && !authoritativeContact ? null : clip?.Sample(direction, phase);
            if (sprite == null || displayWorldUnits <= 0) { view.enabled = false; return false; }
            view.sprite = sprite;
            var position = impact ? target : clip.Anchor == "projectile" ? Vector3.Lerp(source, target, phase) : source;
            if (!impact && clip.Anchor == "projectile" &&
                (clip.UnitId == "jabalinero" || clip.UnitId == "canonero-del-orvek" && clip.Action == "special"))
                position += Vector3.up * (4 * .65f * displayWorldUnits * phase * (1 - phase));
            view.transform.position = position;
            view.transform.rotation = Quaternion.identity; // Direction is already drawn in the atlas.
            view.transform.localScale = Vector3.one * (displayWorldUnits * sprite.pixelsPerUnit / sprite.rect.width);
            view.color = Color.white;
            view.enabled = true;
            return true;
        }
    }
}
