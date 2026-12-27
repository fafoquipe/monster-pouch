using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    // Shared by balance, the editor and combat. The value is elapsed COMBAT time,
    // never a clip length or an effect duration (40 does not mean "whole round").
    public static class OpeningFlashTiming
    {
        public const string ActivationKey = "activationDelay";
        public const string MinraEffect = "la-minera-tunel-subterraneo";
        static readonly HashSet<string> Effects = new HashSet<string>(StringComparer.Ordinal)
        {
            "alvora-opening-confusion", "robtron-unshakable", "baltrik-opening-rage",
            "baltrik-opening-shield", "legionario-segunda-marcha", "stenko-shared-recharge",
            "tauris-mark", "stein-energy-gift", "jazar-front-row", "alboguera-afinacion",
            "suka-opening-shield", "suki-opening-shield", "trimol-opening-boulder", "aky-opening-flight",
            MinraEffect
        };

        // Callers pass EffectId, not a purchase/slot Id reused by a later rework.
        public static bool Contains(string effect) => effect != null && Effects.Contains(effect);
        public static bool IsActivationParameter(string effect, string key) =>
            Contains(effect) && (key == ActivationKey || key == "openingDelay");

        public static float NormalizeDelay(float value, float fallback = 0) =>
            float.IsNaN(value) || float.IsInfinity(value) ? Math.Max(0, fallback) : Math.Max(0, value);

        // Saturation prevents very large, finite editor values wrapping into an immediate cast.
        public static int DelayTicks(float seconds)
        {
            // Reuse the authored float/tick conversion: promoting to double exposes
            // storage noise (32.4f became 325 ticks). Saturate before its integer cast.
            float normalized = NormalizeDelay(seconds);
            if (normalized / CombatSimulation.TickDuration >= int.MaxValue) return int.MaxValue;
            return AbilityTiming.Ticks(normalized);
        }
        internal static int AddTicks(int start, int duration) =>
            (int)Math.Min(int.MaxValue, (long)start + duration);

        public static AbilityParameter[] WithPhases(string effect, AbilityParameter[] parameters)
        {
            if (!Contains(effect) || effect == MinraEffect) return parameters;
            var result = new List<AbilityParameter>(parameters ?? Array.Empty<AbilityParameter>());
            foreach (var phase in new[] {
                new AbilityParameter { Key = "castDuration", Value = .2f },
                new AbilityParameter { Key = "holdDuration", Value = 0 },
                new AbilityParameter { Key = "recoveryDuration", Value = 0 }
            })
                if (!result.Exists(p => p.Key == phase.Key)) result.Add(phase);
            return result.ToArray();
        }

        public static AbilityParameter[] Resolve(TrickDefinition effect, AbilityParameter[] parameters)
        {
            string id = effect?.EffectId ?? effect?.Id;
            if (!Contains(id)) return parameters;
            var result = WithPhases(id, parameters).Select(p => {
                // Preserve domain normalization already applied by ResolveCore.
                if (parameters.Any(original => original.Key == p.Key))
                    return new AbilityParameter { Key = p.Key, Value = p.Value };
                var edited = effect.Parameters?.FirstOrDefault(value => value != null && value.Key == p.Key);
                float value = edited == null ? p.Value : edited.Value;
                if (float.IsNaN(value) || float.IsInfinity(value)) value = p.Value;
                return new AbilityParameter { Key = p.Key, Value = p.Key == "castDuration" && value < 0 ? -1 : Mathf.Max(0, value) };
            }).Where(p => p.Key != ActivationKey).ToList();
            var activation = effect.Parameters?.FirstOrDefault(p => p != null && p.Key == ActivationKey);
            // Keep omission intact through ownership/copy/save roundtrips. It means legacy
            // timing, including cast=-1 and the owning unit's customized attack windup.
            // Invalid non-finite input also falls back; explicit negative input clamps to 0.
            if (activation != null && !float.IsNaN(activation.Value) && !float.IsInfinity(activation.Value))
                result.Add(new AbilityParameter { Key = ActivationKey, Value = NormalizeDelay(activation.Value) });
            return result.ToArray();
        }

        static float LegacySeconds(string effect, Func<string, float, float> value, float attackWindup)
        {
            if (effect == MinraEffect) return 0; // Previously began entry directly at Begin().
            float cast = value("castDuration", .2f);
            if (cast < 0) cast = attackWindup;
            return Math.Max(DelayTicks(cast), DelayTicks(value("openingDelay", 0))) * CombatSimulation.TickDuration;
        }

        public static float ActivationSeconds(TrickDefinition effect, float attackWindup = .2f)
        {
            if (effect == null || !Contains(effect.EffectId ?? effect.Id)) return 0;
            var parameters = AbilityBalance.Resolve(effect);
            float Value(string key, float fallback) => parameters.FirstOrDefault(p => p.Key == key)?.Value ?? fallback;
            return NormalizeDelay(Value(ActivationKey, float.NaN),
                LegacySeconds(effect.EffectId ?? effect.Id, Value, attackWindup));
        }

        // Compatibility name retained for existing fixtures/readers; now the logical deadline.
        public static int PreparationTicks(UnitStats stats, string effect) => DelayTicks(
            NormalizeDelay(stats.AbilityValue(effect, ActivationKey, float.NaN),
                LegacySeconds(effect, (key, fallback) => stats.AbilityValue(effect, key, fallback), stats.AttackWindup)));
    }
}
