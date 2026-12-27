using System;
using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public static class WhelpCriticalRhythmDefinitions
    {
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static TrickDefinition Slot(TrickDefinition old,string effect,string es,string en,string text,params AbilityParameter[] values)=>new TrickDefinition {Id=old?.Id??effect,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Cost=old?.Cost??3,Parameters=values};
        public static CharacterEffectProfiles PinnyEffects()=>new CharacterEffectProfiles {Escalator=new[]{new CompositeEffectProfile {Enabled=true,RequiredTrick=-1,Trigger=EffectTrigger.BasicHits,Every=1,Payloads=new[]{new EffectPayload {Effect=RuleEffectId.Enrage,Amount=15,DurationSeconds=0,Stacking=EffectStacking.Accumulate,MaxStacks=10,StackLimitTrick=1,AdditionalStacks=40}}}}};
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Tricks?.Length!=3)return d;
            if(d.Id=="atong"&&d.BaseAbility?.EffectId!="robtron-alternating-critical") {
                d.HasProvisionalBalance=false;d.PassiveAbility=null;d.EnergyMax=d.EnergyPerAttack=d.EnergyOnDamage=d.EnergyPerSecond=0;
                d.BasicAttackName=d.BasicAttackNameEs="Golpe de Robtron";d.BasicAttackNameEn="Robtron’s Strike";
                d.DisplayName="Robtron";d.MaxHealth=90;d.Damage=35;d.AttackRange=1;d.AttackInterval=3;d.AttackWindup=2.5f;d.MoveInterval=2.5f;d.IQSpeed=3;d.BaseCost=3;d.Formation=FormationPreference.Front;
                d.BaseAbility=Slot(d.BaseAbility,"robtron-alternating-critical","Impacto Crítico","Critical Strike","Alterna un golpe normal y un crítico. Daño crítico: {damagePercent} %.",P("every",2f),P("damagePercent",150f),P("castDuration",-1f),P("holdDuration",0f),P("recoveryDuration",0f),P("damageOverride",-1f));
                d.Tricks[0]=Slot(d.Tricks[0],"robtron-critical-force","Fuerza Crítica","Critical Force","Daño crítico: {damagePercent} %.",P("damagePercent",200f),P("damageOverride",-1f));
                d.Tricks[1]=Slot(d.Tricks[1],"robtron-perfect-strike","Impacto Perfecto","Perfect Strike","Todos sus golpes son críticos.");
                d.Tricks[2]=Slot(d.Tricks[2],"robtron-unshakable","Firmeza Imperturbable","Unshakable Resolve","FLASH: Inamovible durante {duration} s.",P("duration",15f));
                d.BaseAbility.Trigger=AbilityTrigger.EveryAttacks;d.BaseAbility.EveryAttacks=2;
            }
            if(d.Id=="bugui"&&d.BaseAbility?.EffectId!="pinny-landed-escalation") {
                d.HasProvisionalBalance=false;d.PassiveAbility=null;d.EnergyMax=d.EnergyPerAttack=d.EnergyOnDamage=d.EnergyPerSecond=0;
                d.BasicAttackName=d.BasicAttackNameEs="Ataque de Pinny";d.BasicAttackNameEn="Pinny’s Attack";
                d.DisplayName="Pinny";d.MaxHealth=35;d.Damage=3;d.AttackRange=3;d.AttackInterval=2.8f;d.AttackWindup=.3f;d.MoveInterval=.6f;d.IQSpeed=7;d.BaseCost=3;d.Formation=FormationPreference.Back;d.Effects=PinnyEffects();
                d.BaseAbility=Slot(d.BaseAbility,"pinny-landed-escalation","Escalador de Pinny","Pinny’s Escalation","Cada básico acertado da +{speedPercent} % de velocidad de ataque. Máximo: {stacks} acumulaciones.",P("speedPercent",15f),P("stacks",10f),P("initialInterval",2.8f));
                d.Tricks[0]=Slot(d.Tricks[0],"pinny-extended-reach","Alcance Extendido","Extended Reach","Alcance: +{range} casillas.",P("range",20f));
                d.Tricks[1]=Slot(d.Tricks[1],"pinny-peak-momentum","Escalador Máximo","Peak Momentum","Escalador se acumula sin límite. Intervalo mínimo real y visual: 0,01 s.");
                d.Tricks[2]=Slot(d.Tricks[2],"pinny-shieldbreaker","Rompeescudos","Shieldbreaker","Contra escudos, daño básico: +{damage}.",P("damage",5f));
                d.Tricks[0].RangeBonus=20;
            }
            return d;
        }
    }
}
