using System;

namespace MonsterPouch.Gameplay.Match
{
    public static class RoundEffectDuration
    {
        public const float FullRoundSeconds = 40f;

        public static bool IsRoundLong(float seconds) => seconds >= FullRoundSeconds;

        public static bool IsDurationParameter(string key)
        {
            switch (key)
            {
                case "duration":
                case "lifetime":
                case "lifetimeSeconds":
                case "durationSeconds":
                case "boostDuration":
                case "burnDuration":
                case "poisonDuration":
                case "rootDuration":
                case "stunDuration":
                case "tauntDuration":
                case "shieldDuration":
                case "extraDuration":
                    return true;
                default:
                    return false;
            }
        }

        public static int DurationTicks(float seconds, int now, int lastRoundTick)
        {
            if (!IsRoundLong(seconds)) return AbilityTiming.Ticks(seconds);
            // Status ledgers use an exclusive deadline. Include the round's final tick.
            long end = Math.Min((long)int.MaxValue, (long)lastRoundTick + 1);
            return (int)Math.Max(0, end - now);
        }
    }

    public sealed partial class CombatSimulation
    {
        int EffectDurationTicks(float seconds) =>
            RoundEffectDuration.DurationTicks(seconds, tick, TimeoutTickLimit);

        int EffectUntilTick(float seconds) => tick + EffectDurationTicks(seconds);

        int FactionParameterTicks(string key, float seconds)
        {
            if (RoundEffectDuration.IsDurationParameter(key) && RoundEffectDuration.IsRoundLong(seconds))
                return EffectDurationTicks(seconds);
            return Math.Max(0, (int)Math.Round(seconds * 10d, MidpointRounding.AwayFromZero));
        }
    }
}
