using System.Collections.Generic;
using MonsterPouch.Gameplay.Status;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Gameplay.Match
{
    public sealed partial class CombatSimulation
    {
        // Read-only projection of the same speed calculation used by combat.
        // Keeps attack cadence distinct from movement, including Storm and Escalador.
        public void CaptureVisualSpeedBonuses(BattleUnit unit,out bool attack,out bool movement)
        {
            attack=movement=false;
            if(!begun||Finished||unit==null||!unit.IsAlive||unit.IsReviving)return;
            var actor=Clock(unit);if(actor==null||actor.UnitResetVersion!=unit.CombatResetVersion)return;
            // Positive grants remain visible if a simultaneous Slow cancels the net cadence.
            float rhythm=Id(actor)=="bugui"&&!IsPinnyEscalation(actor)?
                (Has(actor,"bugui-unlimited-stacks")?actor.Attacks*V(actor,"bugui-unlimited-stacks","speedPercent",5)/100:
                Mathf.Min(actor.Attacks,N(actor,"bugui-rhythm","stacks",10))*V(actor,"bugui-rhythm","speedPercent",5)/100):0;
            float external=Mathf.Max(actor.ExternalSpeedUntil>tick?actor.ExternalSpeedBonus:0,(float)EronyaMagnitude(actor,EronyaStatusKind.AttackSpeed));
            attack=actor.SpeedBonus+rhythm+external+RuleAttackBonus(actor)+LegionarioAttackSpeed(actor)+ProtectoraAttackSpeed(actor)+ZarekAttackSpeed(actor)>.001f||
                Id(actor)=="sepora"&&actor.SuperUntil>tick&&V(actor,"sepora-storm","speedPercent",50)>0;
            movement=actor.SpeedBonus+actor.ExternalMoveBonus+RuleMoveBonus(actor)+BaltrikChaseMoveBonus(actor)>.001f;
        }
        // Supplementary personal states whose legacy storage is outside the canonical ledger.
        public void CollectSupplementalVisualStates(BattleUnit unit,List<string> output)
        {
            output.Clear();if(!begun||Finished||unit==null||!unit.IsAlive||unit.IsReviving)return;
            var actor=Clock(unit);if(actor==null||actor.UnitResetVersion!=unit.CombatResetVersion)return;
            if(RuleImmovable(actor))output.Add("immovable");
            foreach(var status in ruleStatuses)
            {
                if(status.Target!=actor||!RuleLive(status)||status.GroundOrigin)continue;
                switch(status.Id)
                {
                    case RuleEffectId.Confusion:output.Add("confuse");break;
                    case RuleEffectId.VulnerabilityAdd:case RuleEffectId.VulnerabilityPercent:output.Add("weakness");break;
                    case RuleEffectId.WeaknessSubtract:case RuleEffectId.WeaknessPercent:output.Add("outgoing-weakness");break;
                }
            }
            foreach(var source in actors)
                if(source.FocusTarget==unit&&source.Unit.IsAlive&&(source.FocusUntil<=0||source.FocusUntil>tick))
                {output.Add("focus-target");break;}
        }
        StatusRules statusRules = new StatusRules(System.Array.Empty<StatusEffectDefinition>());
        // Read-only projection: all expiry, intensity and counters belong to combat.
        public void CollectStatuses(BattleUnit unit, List<ActiveStatus> output)
        {
            output.Clear();
            if (!begun || Finished || unit == null || !unit.IsAlive || unit.IsReviving) return;
            var actor = Clock(unit); if (actor == null || actor.UnitResetVersion != unit.CombatResetVersion) return;
            float Remaining(int until) => Mathf.Max(0, (until - tick) * TickDuration);
            void Add(string id, float remaining = -1, float intensity = 1) => output.Add(new ActiveStatus(id, remaining, intensity));
            if(EronyaState(actor).AttackBlocked.Active(tick))Add("disarm",Remaining(EronyaState(actor).AttackBlocked.Until));
            if (unit.IsStunned) Add(unit.IsElectrocuted ? "electric-stun" : "stun", Remaining(actor.StunUntil));
            if (unit.IsRooted) Add("root", Remaining(actor.RootUntil));
            if (unit.IsSlowed) Add("slow", -1, 1 - actor.AttackSpeedMultiplier);
            if (actor.ExternalSpeedUntil > tick) Add(actor.ExternalSpeedId,
                actor.ExternalSpeedUntil == int.MaxValue ? -1 : Remaining(actor.ExternalSpeedUntil), actor.ExternalSpeedBonus);
            if (actor.SpeedBonus > 0) Add("haste", -1, actor.SpeedBonus);
            if(IsPinnyEscalation(actor)&&PinnyEscalationStacks(actor)>0)Add("rhythm",-1,PinnyEscalationStacks(actor));
            if (Id(actor) == "bugui" && !IsPinnyEscalation(actor) && actor.Attacks > 0)
                Add("rhythm", -1, Has(actor, "bugui-unlimited-stacks") ? actor.Attacks : Mathf.Min(actor.Attacks, N(actor, "bugui-rhythm", "stacks", 10)));
            if (Id(actor) == "sepora" && actor.SuperUntil > tick) Add("storm", Remaining(actor.SuperUntil));
            if (actor.DamageMultiplier > 1 || actor.DamageBonus > 0) Add("attack-up");
            else if (actor.ExternalDamageUntil > tick) Add("attack-up",
                actor.ExternalDamageUntil == int.MaxValue ? -1 : Remaining(actor.ExternalDamageUntil),
                actor.ExternalDamageBonus > 0 ? actor.ExternalDamageBonus : actor.ExternalDamageMultiplier - 1);
            if (actor.NextBasicBonus > 0) Add("empowered");
            if (ExternalReduction(actor) > 0) Add(actor.DamageReductionId,
                actor.DamageReductionUntil == int.MaxValue ? -1 : Remaining(actor.DamageReductionUntil), actor.DamageReduction);
            int armorUntil = OpeningDefenseUntil(V(actor, "atori-hard-head", "duration", 5));
            if (Has(actor, "atori-hard-head") && tick < armorUntil) Add("opening-guard", Remaining(armorUntil));
            if (Immune(actor)) Add("control-immunity", Remaining(ControlImmunityUntil(actor)));
            if (unit.Shield > 0) Add("shield", unit.ShieldExpiresAt == int.MaxValue ? -1 : Remaining(unit.ShieldExpiresAt), unit.Shield);
            if (actor.WeakUntil > tick) Add("weakness", Remaining(actor.WeakUntil), actor.Weakness);
            if (actor.AntiHealUntil > tick) Add("anti-heal", Remaining(actor.AntiHealUntil), actor.AntiHealMultiplier);
            if (unit.IsInvisible) Add("stealth", Remaining(actor.StealthUntil));
            if (unit.IsSleeping) Add("sleep", Remaining(actor.OpeningRecoveryUntil));
            if (unit.IsProtected) Add("protection", Remaining(BugrumDefenseUntil(actor)));
            if (unit.IsReflecting) Add("reflect", Remaining(actor.SuperUntil));
            if (unit.IsTaunted) Add("taunt", Remaining(actor.TauntUntil));
            if (actor.InvulnerableUntil > tick || unit.IsFlying)
                Add("invulnerable", Mathf.Max(Remaining(actor.InvulnerableUntil), unit.FlightRemaining));
            if (unit.IsBeingPulled) Add("pull", unit.PullRemaining);
            if (actor.ChocolateSource != null && actor.RootUntil > tick) Add("chocolate", Remaining(actor.RootUntil));
            // Gochan explicitly stacks marks; every mark still expires independently.
            float burnRemaining = 0;
            foreach (var burn in burns)
                if (burn.Target == unit) burnRemaining = Mathf.Max(burnRemaining, Remaining(burn.Next + (burn.Remaining - 1) * 10));
            if (burnRemaining > 0) Add("burn", burnRemaining);
        }
    }
}
