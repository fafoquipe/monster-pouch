using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Status;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Public build pins, never credentials. Changing online rules requires a new
    // reviewed server/client release; these values do not enable matchmaking.
    public static class OnlineAuthorityRelease
    {
        public const string Endpoint = "https://moe-rooms-beta.fafo-quipe.workers.dev";
        public const string Protocol = "mp-2026-12-24-v31-combat60";
        public const string Rules = "ranked-v5";
        public const string Mechanics = "eronya-20261203-shared-combat-math-1.22";
        public const string CatalogueSha256 = "6c890f0b87e42eba94192fd4bf9b70b94570a793d9331c520825f67914def8de";
        public const string StatusesSha256 = "54f8c98bfdb0e2fd1750acd349b69bbb3dcfed29e33319f5a9fb926f455ec4dd";
        public const string AbilitySignature = "8c061edd151d440722eedd2da32c4ca0d77a1af7093eae108a58774ff38bf941";

        // The birth catalogue stays immutable on server-created accounts. This
        // exception applies only to that receipt. Every loadout and match is v31.
        internal const string PreviousCatalogueSha256 = "bbebcd7c7078d032418fceefb12e4c31d93c44920d028fe607acd82242c70399";
        internal static bool RecognizedEnrollment(string birth, string active)
            => birth == active || (active == CatalogueSha256 && birth == PreviousCatalogueSha256);
        public const int RosterSize = 45;
        public static UnitDefinition[] PublishedUnits(MatchConfig config)
        {
            if (config == null || config.TeamWhelpLimit != 7 || config.Units == null ||
                config.Units.Any(u=>u==null)) throw new InvalidOperationException("authoritative-catalogue-mismatch");
            var units=config.Units;
            if (units.Length!=RosterSize || units.Count(u=>u.Id=="miko" && !u.IsMonster)!=1)
                throw new InvalidOperationException("authoritative-catalogue-mismatch");
            return units;
        }

        public static string VerifyCatalogue(MatchConfig config) => VerifyCatalogue(config,PublishedUnits(config));

        static string VerifyCatalogue(MatchConfig config,UnitDefinition[] units)
        {
            if (
                EronyaMechanics.Version != Mechanics || EronyaAbilityParameters.Signature != AbilitySignature ||
                EronyaCatalogueFingerprint.ForRoster(config,units) != CatalogueSha256)
                throw new InvalidOperationException("authoritative-catalogue-mismatch");
            var statuses = Resources.LoadAll<StatusEffectDefinition>("MonsterPouch/StatusEffects");
            if (statuses.Length != 15 || EronyaCatalogueFingerprint.Statuses(statuses) != StatusesSha256)
                throw new InvalidOperationException("authoritative-status-catalogue-mismatch");
            return CatalogueSha256;
        }

        public static OnlineCanonicalCatalogue CreateCatalogue(MatchConfig config)
        {
            var units=PublishedUnits(config);
            string hash = VerifyCatalogue(config,units);
            return new OnlineCanonicalCatalogue(hash, units.Select(unit => new OnlineCanonicalUnit(unit.Id, unit.IsMonster,
                (unit.Tricks ?? Array.Empty<TrickDefinition>()).Where(trick => trick != null && !string.IsNullOrEmpty(trick.Id))
                    .Select(trick => trick.Id).OrderBy(id => id, StringComparer.Ordinal))));
        }
    }
}
