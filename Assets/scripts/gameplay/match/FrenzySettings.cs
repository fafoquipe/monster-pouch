using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    [Serializable]
    public sealed class FrenzySettings
    {
        [InspectorName("Activar Frenesí")] public bool Enabled = true;
        [Min(0), InspectorName("Segundos finales")] public float DurationSeconds = 10f;
        [Min(0), InspectorName("Multiplicador ofensivo")] public float OffensiveMultiplier = 1.5f;
        [Min(0), InspectorName("Multiplicador defensivo y de control")] public float DefensiveMultiplier = .5f;
        [Min(.01f), InspectorName("Velocidad de ataque")] public float AttackSpeedMultiplier = 1.7f;
        [Min(.01f), InspectorName("Velocidad de movimiento")] public float MoveSpeedMultiplier = 1.7f;

        internal FrenzySettings Snapshot() => new FrenzySettings
        {
            Enabled = Enabled,
            DurationSeconds = Safe(DurationSeconds, 10f, 0),
            OffensiveMultiplier = Safe(OffensiveMultiplier, 1.5f, 0),
            DefensiveMultiplier = Safe(DefensiveMultiplier, .5f, 0),
            AttackSpeedMultiplier = Safe(AttackSpeedMultiplier, 1.7f, .01f),
            MoveSpeedMultiplier = Safe(MoveSpeedMultiplier, 1.7f, .01f)
        };

        static float Safe(float value, float fallback, float minimum) =>
            float.IsNaN(value) || float.IsInfinity(value) ? fallback : Mathf.Clamp(value, minimum, 1000f);
    }

    public readonly struct FrenzyState
    {
        public readonly bool IsActive;
        public readonly float DurationSeconds, ElapsedSeconds, RemainingSeconds, Progress01;

        internal FrenzyState(bool active, float duration, float elapsed)
        {
            IsActive = active;
            DurationSeconds = duration;
            ElapsedSeconds = Mathf.Clamp(elapsed, 0f, duration);
            RemainingSeconds = active ? duration - ElapsedSeconds : 0f;
            Progress01 = duration > 0f ? ElapsedSeconds / duration : 0f;
        }
    }
}
