using System;

namespace MonsterPouch.Gameplay.Presentation
{
    // Pure presentation arithmetic, also exercised without loading Unity.
    public static class UnitVisibleMotionTiming
    {
        public const float SettleSeconds = .14f;
        public static float SafeDelta(float value) => Finite(value) ? Math.Max(0, value) : 0;
        public static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);
        public static float RemainingLift(float initial, float elapsed)
        {
            float t = Math.Min(1, SafeDelta(elapsed) / SettleSeconds);
            return initial * (1 - t * t * (3 - 2 * t));
        }
        public static float AfterTravel(float delta, float remaining) =>
            Math.Max(0, SafeDelta(delta) - Math.Max(0, remaining));

        public struct Clock
        {
            float previous;
            bool sampled;
            public void Reset() { sampled = false; previous = 0; }
            public void Bind(float now)
            {
                if (sampled || !Finite(now)) return;
                previous = now; sampled = true;
            }
            public float Sample(float now, float fallback, bool useClock)
            {
                if (!useClock || !Finite(now)) { Reset(); return SafeDelta(fallback); }
                if (!sampled) { Bind(now); return 0; }
                float delta = SafeDelta(now - previous);
                previous = now;
                return delta;
            }
        }
    }
}
