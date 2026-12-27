using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        // Sample the existing death drawing, including its post-round tail and lethal push.
        // No second clock, cooldown, death call or animation event drives these cosmetics.
        // Enter only after the fall is readable. This remains the native death clock,
        // so lethal push, pause, round tail and reuse have one timing authority.
        public const float CosmeticFallEffectStartProgress = .8f;
        public bool CosmeticFallEffectReady => dead && !PresentingForcedPush && deathElapsed >= DeathDuration * CosmeticFallEffectStartProgress;
        public float CosmeticFallEffectElapsed => CosmeticFallEffectReady ? Mathf.Max(0,deathElapsed-DeathDuration*CosmeticFallEffectStartProgress) : 0;
        public float CosmeticDeathProgress => dead ? Mathf.Clamp01(deathElapsed/DeathDuration) : 0;
        public float CosmeticPostDeathElapsed => DeathFinished ? Mathf.Max(0,deathElapsed-DeathDuration) : 0;
    }
}
