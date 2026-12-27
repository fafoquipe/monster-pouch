using System;
using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public static class TaurukSheetDefinition
    {
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Id!="tauris")return d;
            d.Effects=d.Effects??new CharacterEffectProfiles();
            // Saved profiles become the sole balance source after migration.
            if(d.Effects.Alarde?.Any(p=>p!=null&&p.RequiredTrick==1&&p.Payloads?.Any(e=>e.Effect==RuleEffectId.MaxHealthAdd)==true)==true)return d;
            d.Effects.Alarde=(d.Effects.Alarde??Array.Empty<CompositeEffectProfile>()).Concat(new[]{
                new CompositeEffectProfile{Enabled=true,RequiredTrick=1,Trigger=EffectTrigger.Kills,Every=1,Payloads=new[]{
                    new EffectPayload{Effect=RuleEffectId.MaxHealthAdd,Amount=10,SecondaryAmount=0,DurationSeconds=0,Target=EffectTarget.Self,PersistBetweenRounds=true}}},
                new CompositeEffectProfile{Enabled=true,RequiredTrick=2,Trigger=EffectTrigger.Kills,Every=1,Payloads=new[]{
                    new EffectPayload{Effect=RuleEffectId.Enrage,Amount=50,DurationSeconds=40,Target=EffectTarget.Self,Stacking=EffectStacking.RefreshStrongest,MaxStacks=1},
                    new EffectPayload{Effect=RuleEffectId.DamageAdd,Amount=2,DurationSeconds=40,Target=EffectTarget.Self,Stacking=EffectStacking.RefreshStrongest,MaxStacks=1},
                    new EffectPayload{Effect=RuleEffectId.Invulnerable,Amount=1,DurationSeconds=.5f,Target=EffectTarget.Self,Stacking=EffectStacking.RefreshStrongest,MaxStacks=1}}}
            }).ToArray();
            d.Tricks[1].Name="Vitalidad del Cazador";d.Tricks[2].Name="Furia Imparable";
            d.Tricks[1].Parameters=Array.Empty<AbilityParameter>();
            d.Tricks[2].Parameters=Array.Empty<AbilityParameter>();
            d.Tricks[1].Description="ALARDE: por cada enemigo derrotado gana vida máxima, acumulable y persistente entre rondas. Valores en su perfil personal.";
            d.Tricks[2].Description="ALARDE: gana velocidad de ataque, daño e invulnerabilidad. No acumulable. Valores en su perfil personal.";
            if(!d.BaseAbility.Parameters.Any(p=>p.Key=="recharge"))d.BaseAbility.Parameters=d.BaseAbility.Parameters.Concat(new[]{new AbilityParameter{Key="recharge",Value=10}}).ToArray();
            return d;
        }
    }
}
