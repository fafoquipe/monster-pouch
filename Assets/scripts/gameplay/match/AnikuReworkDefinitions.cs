using System;
using System.Linq;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public static class AnikuReworkDefinitions
    {
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static TrickDefinition Ability(string id,string effect,string es,string en,string text,params AbilityParameter[] parameters)=>new TrickDefinition
        {Id=id,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=parameters,AttackIntervalMultiplier=1};
        // Migrate the authored old contract once. Subsequent edits to the new contract remain authoritative.
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Id!="anuik")return d;
            if(d.BaseAbility?.EffectId!="anuik-clone")
            {
                d.BaseAbility=Ability(d.BaseAbility?.Id??"anuik-revive","anuik-clone","Réplicas de Aniku","Aniku’s Replicas",
                    "Crea un clon con {health} PV, {damage} de daño y {range} de alcance. Máximo: {maxClones} clones. Comparte su Trick con {trickEfficiency} % de eficacia.",
                    P("health",1),P("damage",2),P("range",2),P("maxClones",2),P("trickEfficiency",50),P("cloneRevives",1),P("cloneBouncePercent",50),P("castDuration",.3f),P("holdDuration",.1f),P("recoveryDuration",.2f));
                d.BaseAbility.Trigger=AbilityTrigger.Energy;
                var old=d.Tricks??Array.Empty<TrickDefinition>();
                d.Tricks=new[]{
                    Ability("anuik-second-revive","anuik-second-revive","Una vez más","One More Time","Revive {revives} veces con {healthPercent} % de vida.",P("revives",2),P("healthPercent",50)),
                    Ability("anuik-bounce","anuik-bounce","Corazones rebote","Ricochet Hearts","Cada básico rebota una vez. Daño: {bouncePercent} %. Alcance: {bounceRange}. Energía por rebote: {energy}.",P("bounceDamageMultiplier",.8f),P("bounceRange",3),P("energy",1)),
                    Ability("anuik-revive-impact","anuik-revive-impact","Último corazón","Last Heart","Al caer definitivamente, explota en rombo. Daño: {damage}. Empuje: {pushCells} casillas. Aturdimiento: {stunDuration} s.",P("damage",10),P("pushCells",2),P("stunDuration",2))};
                foreach(var trick in d.Tricks)trick.Cost=old.FirstOrDefault(t=>t?.Id==trick.Id)?.Cost??3;
                d.Tricks[2].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=2,IncludeCenter=true};
                d.MaxHealth=65;d.Damage=4;d.AttackRange=4;d.AttackInterval=1.1f;d.AttackWindup=.6f;d.MoveInterval=.65f;d.IQSpeed=6;
                d.EnergyMax=25;d.EnergyPerAttack=2;d.EnergyOnDamage=d.EnergyPerSecond=0;
            }
            if(d.PassiveAbility==null)d.PassiveAbility=Ability("anuik-totem","anuik-totem","Siempre de pie","Back on His Feet","Tótem: revive una vez con {healthPercent} % de vida.",P("healthPercent",50));
            return d;
        }
    }
}
