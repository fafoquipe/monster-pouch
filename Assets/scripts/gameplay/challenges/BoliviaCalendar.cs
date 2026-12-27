using System;
using System.Globalization;

namespace MonsterPouch.Gameplay.Challenges
{
    // Gameplay receives UTC instants. The operating-system zone never selects a reset.
    // This clock conversion is not a source of trusted time; online callers use server UTC.
    public static class BoliviaCalendar
    {
        public const string ZoneId = "America/La_Paz";
        public static readonly TimeSpan Offset = TimeSpan.FromHours(-4);
        public static DateTime Local(DateTime utc)
        {
            if (utc.Kind != DateTimeKind.Utc) throw new ArgumentException("UTC time is required.", nameof(utc));
            return DateTime.SpecifyKind(utc.Add(Offset), DateTimeKind.Unspecified);
        }
        public static string Day(DateTime utc) => Local(utc).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        public static DateTime MidnightUtc(string boliviaDay)
        {
            var day = DateTime.ParseExact(boliviaDay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None);
            return DateTime.SpecifyKind(day.Subtract(Offset), DateTimeKind.Utc);
        }
        public static DateTime NextMidnightUtc(DateTime utc) => MidnightUtc(Day(utc)).AddDays(1);
    }
}
