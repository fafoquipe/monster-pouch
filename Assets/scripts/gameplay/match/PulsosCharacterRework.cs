using System;
using System.Linq;

namespace MonsterPouch.Gameplay.Match
{
    // Migrate behavior by slot; Id is intentionally kept for saved purchases.
    public static class PulsosCharacterRework
    {
        static TrickDefinition Slot(TrickDefinition old,string effect,string name,string description,params AbilityParameter[] parameters)=>new TrickDefinition
        {Id=old?.Id??effect,EffectId=effect,Name=name,Description=description,Cost=old?.Cost??3,Trigger=AbilityTrigger.Passive,Parameters=parameters};
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d==null)return null;
            if(d.Id=="pokrak"&&d.Tricks?.Length==3&&d.Tricks[0]?.EffectId!="pokrak-expanded-bubbles")
            {
                d.BaseAbility.Parameters=new[]{P("width",3),P("reduction",25),P("duration",3),P("energyPerAlly",2),P("castDuration",.3f),P("holdDuration",.1f),P("recoveryDuration",.25f)};
                d.BaseAbility.Description="Escudo reductor: {reduction} %. Área: {width}×{width}. Duración: {duration} s.";
                d.EnergyMax=30;d.EnergyPerAttack=1;d.EnergyOnDamage=2;d.EnergyPerSecond=0;
                d.Tricks[0]=Slot(d.Tricks[0],"pokrak-expanded-bubbles","Burbujas Expansivas","Área del súper: rombo de radio {radius}.",P("radius",2));
                d.Tricks[1]=Slot(d.Tricks[1],"pokrak-reinforced-bubbles","Escudos Reforzados","Escudo reductor del súper: {reduction} %.",P("reduction",30));
                d.Tricks[2]=Slot(d.Tricks[2],"pokrak-pulse-bubbles","Pulso de Burbujas","Pulsa {damage} de daño cada {interval} s en {width}×{width} durante el súper.",P("damage",1),P("interval",.5f),P("width",3));
            }
            if(d.Id=="jabalinero")
            {
                bool migrate=d.Tricks?.Length==3&&d.Tricks[0]?.EffectId!="zarek-twin-javelins";
                // Zarek has no passive and cannot charge or cast any energy Super.
                d.BaseAbility=d.PassiveAbility=null;d.EnergyMax=d.EnergyPerAttack=d.EnergyOnDamage=d.EnergyPerSecond=0;
                if(migrate)
                {
                    d.BasicSlowPercent=15;d.BasicSlowDuration=2;
                    d.Tricks[0]=Slot(d.Tricks[0],"zarek-twin-javelins","Doble Jabalina","Básico: +{projectiles} proyectil a otro enemigo lejano.",P("projectiles",1));
                    d.Tricks[1]=Slot(d.Tricks[1],"zarek-reactive-rage","Furia Reactiva","Cada aumento de daño añade {attackSpeed} % de velocidad de ataque.",P("attackSpeed",15));
                    d.Tricks[2]=Slot(d.Tricks[2],"zarek-growing-pride","Orgullo Acumulado","Alarde: gana daño al derrotar a un enemigo.");
                    d.Effects=new CharacterEffectProfiles{Alarde=new[]{new CompositeEffectProfile{Enabled=true,RequiredTrick=2,Trigger=EffectTrigger.Kills,Every=1,Payloads=new[]{new EffectPayload{Effect=RuleEffectId.DamageAdd,Amount=1,DurationSeconds=0,Target=EffectTarget.Self,Stacking=EffectStacking.Accumulate,MaxStacks=int.MaxValue}}}}};
                }
            }
            return d;
        }
    }
}
