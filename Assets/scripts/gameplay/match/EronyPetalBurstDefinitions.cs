using System;
using System.Linq;
namespace MonsterPouch.Gameplay.Match {
    public static class EronyPetalBurstDefinitions {
        static AbilityParameter P(string k,float v)=>new AbilityParameter{Key=k,Value=v};
        static TrickDefinition Slot(TrickDefinition old,string effect,string es,string en,string text,params AbilityParameter[] values) {
            foreach(var p in values)if(p.Key=="castDuration"||p.Key=="holdDuration"||p.Key=="recoveryDuration"||p.Key=="projectileSpeed"){var saved=old?.Parameters?.FirstOrDefault(v=>v.Key==p.Key);if(saved!=null)p.Value=saved.Value;}
            return new TrickDefinition{Id=old?.Id??effect,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=values,Cost=old?.Cost??3};
        }
        public static CharacterEffectProfiles PalkoEffects()=>new CharacterEffectProfiles{Escalator=new[]{new CompositeEffectProfile{Enabled=true,RequiredTrick=0,Trigger=EffectTrigger.BasicHits,Every=1,Payloads=new[]{new EffectPayload{Effect=RuleEffectId.Enrage,Amount=7,DurationSeconds=0,Stacking=EffectStacking.Accumulate,MaxStacks=10}}}}};
        public static UnitDefinition Apply(UnitDefinition d) {
            if(d?.Tricks?.Length!=3)return d;
            if(d.Id=="antidota"||d.Id=="palista")d.PassiveAbility=null;
            if(d.Id=="antidota"&&d.BaseAbility?.EffectId!="nidra-healing-petal") {
                d.DisplayName="Nidra";d.BasicAttackName=d.BasicAttackNameEs="Ataque de Nidra";d.BasicAttackNameEn="Nidra’s Attack";d.HasProvisionalBalance=false;
                d.MaxHealth=35;d.Damage=2;d.AttackRange=4;d.AttackInterval=.5f;d.AttackWindup=.8f;d.MoveInterval=1;d.IQSpeed=4;d.BaseCost=3;d.Formation=FormationPreference.Back;d.EnergyMax=25;d.EnergyPerAttack=2;d.EnergyOnDamage=1;d.EnergyPerSecond=0;
                d.BaseAbility=Slot(d.BaseAbility,"nidra-healing-petal","Pétalo Sanador","Healing Petal","Lanza un pétalo hacia el aliado más lejano. Cura el {missingHealthPercent} % de la vida faltante a los aliados a su paso y a {unit}. Anchura: {width}. Recupera {energyPerAlly} de energía por aliado curado.",P("missingHealthPercent",30f),P("width",3f),P("energyPerAlly",1f),P("projectileSpeed",3f),P("castDuration",0.3f),P("holdDuration",0.1f),P("recoveryDuration",0.2f));
                d.Tricks[0]=Slot(d.Tricks[0],"nidra-cleansing-petal","Antídoto Floral","Floral Antidote","El pétalo aplica Antídoto a sus aliados.");
                d.Tricks[1]=Slot(d.Tricks[1],"nidra-poisoned-petal","Pétalo Tóxico","Toxic Petal","El pétalo envenena: {damage} de daño cada {interval} s durante {duration} s.",P("damage",2f),P("duration",2f),P("interval",0.5f),P("antiHealPercent",0f));
                d.Tricks[2]=Slot(d.Tricks[2],"nidra-recharging-petal","Recarga Floral","Floral Charge","Los aliados alcanzados por el pétalo ganan {energy} de energía.",P("energy",5f));
                d.BaseAbility.Trigger=AbilityTrigger.Energy;
            }
            if(d.Id=="palista"&&d.BaseAbility?.EffectId!="palko-whirling-burst") {
                d.DisplayName="Palko";d.BasicAttackName=d.BasicAttackNameEs="Barrido de Palko";d.BasicAttackNameEn="Palko’s Sweep";d.HasProvisionalBalance=false;
                d.MaxHealth=55;d.Damage=3;d.AttackRange=1;d.AttackInterval=1.2f;d.AttackWindup=.9f;d.MoveInterval=.7f;d.IQSpeed=10;d.BaseCost=3;d.Formation=FormationPreference.FrontMiddle;d.EnergyMax=20;d.EnergyPerAttack=1;d.EnergyOnDamage=d.EnergyPerSecond=0;d.Effects=PalkoEffects();d.BasicImpactArea=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3,IncludeCenter=true};d.BasicImpactAtCaster=true;
                d.BaseAbility=Slot(d.BaseAbility,"palko-whirling-burst","Ráfaga Circular","Circular Burst","Lanza {strikes} ataques básicos en ráfaga alrededor suyo.",P("strikes",3f),P("strikeInterval",0.2f),P("width",3f),P("rechargePerTarget",2f),P("castDuration",0.3f),P("holdDuration",0.1f),P("recoveryDuration",0.2f));
                d.Tricks[0]=Slot(d.Tricks[0],"palko-rising-momentum","Ímpetu de Barrido","Sweeping Momentum","Escalador: gana velocidad de ataque por cada enemigo alcanzado.");
                d.Tricks[1]=Slot(d.Tricks[1],"palko-longer-burst","Ráfaga Extendida","Extended Burst","Ataques de la ráfaga: +{extraStrikes}.",P("extraStrikes",2f));
                d.Tricks[2]=Slot(d.Tricks[2],"palko-shieldbreaker","Rompeescudos","Shieldbreaker","Daño contra escudos: +{shieldDamagePercent} %.",P("shieldDamagePercent",100f));
                d.BaseAbility.Trigger=AbilityTrigger.Energy;
            }
            return d;
        }
    }
}
