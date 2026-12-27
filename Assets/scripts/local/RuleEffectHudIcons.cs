using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Authored catalog medallions and cropped HUD symbols share the stable RuleEffectId.
    public static class RuleEffectHudIcons
    {
        static readonly Dictionary<RuleEffectId,Sprite> cache=new Dictionary<RuleEffectId,Sprite>();
        static readonly Dictionary<RuleEffectId,Sprite> small=new Dictionary<RuleEffectId,Sprite>();
        public static string ExistingSymbol(RuleEffectId id)
        {
            switch(id)
            {
                case RuleEffectId.Regeneration:return "regeneration";
                case RuleEffectId.ReductionShield:return "damage-reduction";
                case RuleEffectId.AbsorptionShield:return "shield";
                case RuleEffectId.Invulnerable:return "invulnerable";
                case RuleEffectId.Burn:return "burn";
                case RuleEffectId.Poison:return "poison";
                case RuleEffectId.DamageAdd:return "attack-up";
                case RuleEffectId.VulnerabilityPercent:return "weakness";
                case RuleEffectId.Slow:return "slow";
                case RuleEffectId.Enrage:return "haste";
                case RuleEffectId.RootGum:return "root";
                case RuleEffectId.Stun:return "stun";
                case RuleEffectId.AntiHeal:return "anti-heal";
                case RuleEffectId.Invisible:return "stealth";
                case RuleEffectId.Taunt:return "taunt";
                case RuleEffectId.Immovable:return "control-immunity";
                case RuleEffectId.Pull:return "pull";
                default:return null;
            }
        }
        public static string Reference(RuleEffectId id)=>"MonsterPouch/UI/EffectMedallions/"+id;
        public static string SmallReference(RuleEffectId id)=>"MonsterPouch/UI/EffectHud/"+id;
        public static Color Tint(RuleEffectId id)
        {
            string symbol=ExistingSymbol(id);if(symbol!=null)return CombatHudSymbols.Tint(symbol);
            switch(id)
            {
                case RuleEffectId.Heal:case RuleEffectId.Antidote:case RuleEffectId.RootVines:case RuleEffectId.MaxHealthAdd:return new Color(.25f,.87f,.43f);
                case RuleEffectId.DamageMultiply:case RuleEffectId.DirectDamage:case RuleEffectId.Execute:case RuleEffectId.Disarm:
                case RuleEffectId.VulnerabilityAdd:case RuleEffectId.WeaknessPercent:case RuleEffectId.WeaknessSubtract:return new Color(.94f,.28f,.38f);
                case RuleEffectId.Totem:case RuleEffectId.Curse:case RuleEffectId.Inhibit:case RuleEffectId.Confusion:
                case RuleEffectId.ReflectConcentrated:case RuleEffectId.ReflectJoint:case RuleEffectId.ReflectMirror:return new Color(.72f,.51f,1);
                case RuleEffectId.Recharge:case RuleEffectId.RechargeOverTime:case RuleEffectId.EnergyDrain:case RuleEffectId.Triumph:
                case RuleEffectId.Escalator:return new Color(1,.79f,.27f);
                default:return new Color(.31f,.79f,.94f);
            }
        }
        public static Sprite Get(RuleEffectId id)
        {
            if(cache.TryGetValue(id,out var sprite)&&sprite!=null)return sprite;
            sprite=Resources.Load<Sprite>(Reference(id));
            if(sprite!=null){cache[id]=sprite;return sprite;}
            string legacy=ExistingSymbol(id);return legacy==null?null:CombatHudSymbols.Get(legacy);
        }
        public static Sprite Small(RuleEffectId id)
        {
            if(small.TryGetValue(id,out var sprite)&&sprite!=null)return sprite;
            sprite=Resources.Load<Sprite>(SmallReference(id));if(sprite!=null)small[id]=sprite;
            return sprite??Get(id);
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache(){cache.Clear();small.Clear();}
    }
}
