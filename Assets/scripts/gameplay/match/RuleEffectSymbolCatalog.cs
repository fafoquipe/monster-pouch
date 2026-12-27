using System;
using System.Collections.Generic;

namespace MonsterPouch.Gameplay.Match
{
    // Stable visual identities. This catalog does not apply or own gameplay effects.
    public static class RuleEffectSymbolCatalog
    {
        static readonly Dictionary<string,RuleEffectId> ids=BuildIds();
        static Dictionary<string,RuleEffectId> BuildIds()
        {
            var result=new Dictionary<string,RuleEffectId>(StringComparer.Ordinal);
            foreach(RuleEffectId value in Enum.GetValues(typeof(RuleEffectId)))result.Add(StatusId(value),value);
            return result;
        }
        public static string StatusId(RuleEffectId id)
        {
            switch(id)
            {
                case RuleEffectId.Heal:return "heal";
                case RuleEffectId.Regeneration:return "regeneration";
                case RuleEffectId.ReductionShield:return "damage-reduction";
                case RuleEffectId.AbsorptionShield:return "shield";
                case RuleEffectId.Invulnerable:return "invulnerable";
                case RuleEffectId.Burn:return "burn";
                case RuleEffectId.Poison:return "poison";
                case RuleEffectId.DamageAdd:return "attack-up";
                case RuleEffectId.DamageMultiply:return "attack-multiply";
                case RuleEffectId.VulnerabilityPercent:return "weakness";
                case RuleEffectId.Slow:return "slow";
                case RuleEffectId.Enrage:return "haste";
                case RuleEffectId.RootGum:return "root-gum";
                case RuleEffectId.RootVines:return "root-vines";
                case RuleEffectId.Stun:return "stun";
                case RuleEffectId.AntiHeal:return "anti-heal";
                case RuleEffectId.Invisible:return "stealth";
                case RuleEffectId.Taunt:return "taunt";
                case RuleEffectId.Immovable:return "control-immunity";
                case RuleEffectId.Pull:return "pull";
                default:return "rule-"+id.ToString().ToLowerInvariant();
            }
        }
        public static bool TryFromStatus(string id,out RuleEffectId effect)
        {
            effect=default;
            if(string.IsNullOrEmpty(id))return false;
            if(ids.TryGetValue(id,out effect))return true;
            switch(id)
            {
                case "guard":case "opening-guard":case "protection":case "pokrak-guard":effect=RuleEffectId.ReductionShield;return true;
                case "rose-haste":case "rhythm":case "storm":effect=RuleEffectId.Enrage;return true;
                case "root":effect=RuleEffectId.RootVines;return true;
                case "electric-stun":case "sleep":effect=RuleEffectId.Stun;return true;
                case "empowered":effect=RuleEffectId.DamageAdd;return true;
                case "reflect":effect=RuleEffectId.ReflectJoint;return true;
                case "chocolate":effect=RuleEffectId.GumExplosives;return true;
                case "disarm": case "damage-suppressed":effect=RuleEffectId.Disarm;return true;
                case "stun-immunity":case "root-immunity":case "push-immunity":effect=RuleEffectId.Immovable;return true;
                default:return false;
            }
        }
        // Excludes instant transactions and attack/projectile properties. Cloning is
        // supplied separately by a living clone's actor identity, never its caster.
        public static bool IsPersonalState(RuleEffectId effect)
        {
            switch(effect)
            {
                case RuleEffectId.Heal:case RuleEffectId.DirectDamage:case RuleEffectId.EnergyDrain:
                case RuleEffectId.Recharge:case RuleEffectId.Push:case RuleEffectId.JumpCells:case RuleEffectId.JumpTarget:
                case RuleEffectId.Clone:case RuleEffectId.Piercing:case RuleEffectId.Propagation:
                case RuleEffectId.Isolation:case RuleEffectId.Solitary:case RuleEffectId.Execute:
                case RuleEffectId.ShieldBreakerAdd:case RuleEffectId.ShieldBreakerMultiply:case RuleEffectId.Triumph:return false;
                default:return true;
            }
        }
    }
}
