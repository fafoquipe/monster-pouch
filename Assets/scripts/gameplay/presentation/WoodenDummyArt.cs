using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    /// <summary>One shared, non-readable atlas. Sprite geometry is registered at import-independent UVs.</summary>
    public static class WoodenDummyArt
    {
        public const string ResourcePath = "MonsterPouch/WoodenDummy/wooden-dummy-rig";
        [Serializable] sealed class Atlas { public Part[] parts; }
        [Serializable] sealed class Part { public string name; public float[] rect; public float height; }
        static readonly Sprite[] parts = new Sprite[8];
        static readonly int[] Views = { 4, 3, 2, 1, 0, 1, 2, 3 };
        static bool attempted;
        public static Sprite LobbySprite { get { Load(); return parts[7]; } }
        public static Sprite Arm(bool shortened) { Load(); return parts[shortened ? 6 : 5]; }
        public static bool IsWooden(UnitArt art) => art != null && art.Id == "dummy" &&
            parts[7] != null && art.Portrait == parts[7] && art.PreferDirectionalClips;

        static void Load()
        {
            if (attempted) return;
            attempted = true;
            var texture = Resources.Load<Texture2D>(ResourcePath);
            var json = Resources.Load<TextAsset>(ResourcePath + ".parts");
            if (texture == null || json == null) return;
            var atlas = JsonUtility.FromJson<Atlas>(json.text);
            if (atlas?.parts == null || atlas.parts.Length != parts.Length) return;
            // Validate the entire descriptor before creating any native Sprite objects.
            foreach (var p in atlas.parts)
            {
                if (p?.rect == null || p.rect.Length != 4 || p.height <= 0) return;
                var r = p.rect;
                for (int i = 0; i < 4; i++) if (float.IsNaN(r[i]) || float.IsInfinity(r[i])) return;
                if (r[0] < 0 || r[1] < 0 || r[2] <= 0 || r[3] <= 0 ||
                    r[0] + r[2] > 1.00001f || r[1] + r[3] > 1.00001f) return;
            }
            for (int i = 0; i < parts.Length; i++)
            {
                var p = atlas.parts[i]; var r = p.rect;
                var rect = new Rect(r[0] * texture.width, r[1] * texture.height,
                    r[2] * texture.width, r[3] * texture.height);
                // All body views have the same height and base anchor; arm pivots sit at the shoulder end.
                parts[i] = Sprite.Create(texture, rect, i == 5 || i == 6 ? new Vector2(0, .5f) : new Vector2(.5f, 0),
                    rect.height / p.height, 0, SpriteMeshType.FullRect);
                parts[i].name = "wooden-dummy-clean-" + p.name;
                parts[i].hideFlags = HideFlags.DontSave;
            }
        }

        // Supports Enter Play Mode without domain reload. Only our eight runtime sprites are owned here.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache()
        {
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] != null)
                {
                    if (Application.isPlaying) UnityEngine.Object.Destroy(parts[i]);
                    else UnityEngine.Object.DestroyImmediate(parts[i]);
                }
                parts[i] = null;
            }
            attempted = false;
        }

        public static UnitArt Create(UnitArt source)
        {
            if (source == null || source.Id != "dummy") return source;
            Load();
            if (parts[7] == null || IsWooden(source)) return source;
            var portrait = parts[7];
            var art = new UnitArt
            {
                Id = source.Id, Portrait = portrait, ReferencePixelWidth = portrait.rect.width,
                FootPivot = new Vector2(.5f, 0), WorldWidth = source.WorldWidth,
                DisplayScale = source.DisplayScale, InGameSizePercent = source.InGameSizePercent,
                LobbySizePercent = source.LobbySizePercent, BriefSizePercent = source.BriefSizePercent,
                SelectionSizePercent = source.SelectionSizePercent, ShelfSizePercent = source.ShelfSizePercent,
                SizeDefinition = source.SizeDefinition, RosterBaseHealth = source.RosterBaseHealth,
                MoveEase = source.MoveEase, HitFlashDuration = source.HitFlashDuration,
                AbilityPulseDuration = source.AbilityPulseDuration, AbilityPulseScale = source.AbilityPulseScale,
                SuperReadyPulseScale = source.SuperReadyPulseScale, IdlePlaybackSpeed = source.IdlePlaybackSpeed,
                IdlePauseMin = source.IdlePauseMin, IdlePauseMax = source.IdlePauseMax,
                IdleGestureDuration = source.IdleGestureDuration, IdleVariation = source.IdleVariation,
                IdleMotionAmount = source.IdleMotionAmount, PreferDirectionalClips = true,
                VitalsHeadAnchor = new Vector2(0, 4.26f),
                SourceNotes = "Wooden dummy matches Duelo/Amistosa lobby buttons: rounded block head, two vertical eyes, cylindrical pawn body; no mouth, legs or weapons. Five registered views / eight facings; continuous stub-arm rig. Presentation only."
            };
            for (int d = 0; d < 8; d++)
            {
                var sprite = parts[Views[d]];
                art.IdleDirections[d] = art.AttackDirections[d] = sprite;
                art.DirectionalAnimations[d] = new UnitDirectionalAnimation
                { Idle = new[] { sprite }, FlipX = d >= 5 };
            }
            return art;
        }
    }
}
