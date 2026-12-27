using System;
using MonsterPouch.Gameplay.Units;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        // Query existing absorbing shields and Pokrak's active protective bubbles.
        // Bubbles are shield-like reduction, not HP layers or arbitrary damage reduction.
        // Fractional legacy/fish and Eronya layers qualify before rounded HUD refresh.
        private bool EronyaHasTemporaryShield(ActorClock target) => target?.Unit!=null &&
            (target.Unit.HasLegacyShield || EronyaState(target).Shields.Total>0m ||
                PokrakBubbleReduction(target.Unit)>0f);
        // Legacy-only matches never enter this route. Existing legacy burn instances
        // and fish-shield layers retain their own lifetimes and source attribution.
        private bool EronyaRouteLegacyImpact(PendingImpact impact,ActorClock defender)
        {
            bool preciseAttack=impact.PreciseDamage.HasValue&&impact.PreciseDamage.Value%1m!=0m;
            if(!eronyaCombat&&!preciseAttack)return false;
            if (impact.Effect == "tokoro-super" && impact.Damage <= 0)
            {
                if (!defender.Unit.IsUnderground && defender.InvulnerableUntil <= tick)
                    ApplyHitEffects(impact, defender);
                return true;
            }
            bool reflected=impact.Effect=="bugaloo-reflected-moon";
            bool lethal=impact.Effect=="tauris-super";
            float raw=lethal?(float)(EronyaHealth(defender)+EronyaState(defender).Shields.Total+defender.Unit.LegacyShield):
                impact.PreciseDamage.HasValue?(float)impact.PreciseDamage.Value:impact.Damage;
            float visualShieldBonus=PinnyShieldDamage(impact,defender);raw+=visualShieldBonus;
            // Existing packets use general damage; reflection remains an origin safeguard.
            var hit=WithPushOrigin(impact.PushOrigin,()=>WithoutBasicEffectDispatch(()=>WithBasicAttackContext(impact,()=>EronyaDealDamageCore(impact.Source,defender,raw,impact.Effect,reflected?EronyaDamageOrigin.Reflection:impact.Super?EronyaDamageOrigin.Ability:EronyaDamageOrigin.Basic,
                0,!reflected,lethal,preciseReflection:reflected,preciseAttack:preciseAttack,preciseAmount:impact.PreciseDamage,basicEnergy:impact.BasicEnergy))));
            hit.ShieldBreakerVisual|=visualShieldBonus>0;
            if(!hit.ValidContact)return true;
            if(hit.Landed){PinnyLandedBasic(impact);if(lethal)CreditWhelpEnergy(impact.Source,V(impact.Source,"tauris-execute","recharge",10));}
            ApplyHitEffects(impact,defender);
            if(impact.Critical&&hit.Landed){CriticalImpacted?.Invoke(impact.Source.Unit,defender.Unit);AbilityUsed?.Invoke(impact.Source.Unit,"robtron-alternating-critical");}
            if(lethal)LethalImpacted?.Invoke(impact.Source.Unit,defender.Unit);
            return true;
        }
        private EronyaHit WithBasicAttackContext(PendingImpact impact,Func<EronyaHit> apply)
        {
            long id=impact.BasicEnergy?.AttackId??0;
            // Keep existing per-contact triggers for additional area victims. Palko
            // already shares one attack for the swing and tracks its contacts by event.
            if(id==0 || (eronyaAttackContexts.ContainsKey(id)&&!CurrentPalko(impact.Source)))return apply();
            EronyaHit result=null;
            EronyaWithAttack(impact.Source,id,()=>result=apply());
            return result;
        }
        private bool EronyaRouteDirectDamage(ActorClock source,ActorClock defender,int amount)
        {
            if(!eronyaCombat||source==null||defender==null)return false;
            EronyaDealDamage(source,defender,amount,"legacy-direct",EronyaDamageOrigin.Periodic);
            return true;
        }
        private decimal EronyaAbsorbLegacyShield(BattleUnit target,decimal damage) => target.AbsorbPreciseLegacyShieldWithConsumption(damage,(source,version,absorbed)=>
        {
            if(source!=null&&source!=target&&source.IsAlive&&source.isActiveAndEnabled&&source.Side==target.Side&&
                source.CombatResetVersion==version&&source.BaseStats.HasEffect("suki-shield-energy"))
                {float visualEnergyBefore=source.Energy;source.AddEnergy((float)absorbed*source.BaseStats.AbilityValue("suki-shield-energy","energyPerShieldDamage",1));NotifyEnergyReceipt(source,visualEnergyBefore);}
        },(source,version)=>RecordSukaConsumption(target,source,version));
    }
}
