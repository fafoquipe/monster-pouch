using System;
using System.Linq;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
namespace MonsterPouch.Gameplay.Match
{
    public static class WudoReworkDefinition
    {
        public const string Main="wudo-wooden-dolls",Extra="wudo-extra-dolls",Health="wudo-reinforced-dolls",Legacy="wudo-doll-legacy";
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static TrickDefinition Slot(TrickDefinition old,string id,string effect,string es,string en,string text,params AbilityParameter[] values)=>new TrickDefinition
        {Id=old?.Id??id,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=values,Cost=old?.Cost??3,AttackIntervalMultiplier=1};
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Id!="kayon"||d.BaseAbility?.EffectId==Main)return d;
            var old=d.BaseAbility;var tricks=d.Tricks;d.PassiveAbility=null;
            d.BaseAbility=Slot(old,"kayon-summon",Main,"Muñecos de madera","Wooden Dolls","Invoca {count} muñecos de madera: {health} PV, {damage} de daño, alcance {range}, intervalo de ataque {attackInterval} s, primer ataque {firstAttack} s, movimiento {moveInterval} s por casilla e IQ {iq}.",P("count",2),P("health",3),P("damage",7),P("range",1),P("attackInterval",1),P("firstAttack",.5f),P("moveInterval",.8f),P("iq",5),P("maxSummons",20),P("castDuration",.35f),P("holdDuration",0),P("recoveryDuration",.2f));
            d.BaseAbility.Trigger=AbilityTrigger.Energy;
            d.Tricks=new[]{
                Slot(tricks?.FirstOrDefault(t=>t.EffectId=="kayon-double-summon"),"kayon-double-summon",Extra,"Refuerzos de madera","Wooden Reinforcements","Invoca {additionalSummons} muñecos adicionales por súper.",P("additionalSummons",3),P("maxSummons",25)),
                Slot(tricks?.FirstOrDefault(t=>t.EffectId=="kayon-dummy-health"),"kayon-dummy-health",Health,"Madera reforzada","Reinforced Wood","Los muñecos obtienen {health} PV adicionales.",P("health",7)),
                Slot(tricks?.FirstOrDefault(t=>t.EffectId=="kayon-dummy-legacy"),"kayon-dummy-legacy",Legacy,"Legado de madera","Wooden Legacy","Al morir un muñeco, los aliados del área ganan {damage} de daño sumado.",P("damage",10),P("duration",40),P("maxStacks",1))};
            d.Tricks[2].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=2,IncludeCenter=true};
            d.DisplayName="Wudo";d.Formation=FormationPreference.Back;d.TargetPolicy=TargetPolicy.NearestReachable;d.MaxHealth=40;d.Damage=4;d.AttackRange=5;d.AttackInterval=.9f;d.AttackWindup=1;d.MoveInterval=.6f;d.IQSpeed=3;d.BaseCost=4;
            d.SummonHealth=3;d.SummonDamage=7;d.SummonAttackInterval=1;d.SummonMoveInterval=.8f;d.EnergyMax=20;d.EnergyPerAttack=2;d.EnergyOnDamage=0;d.EnergyPerSecond=0;return d;
        }
        public static UnitDefinition CreateDoll(UnitStats owner)
        {
            float V(string key,float fallback)=>owner.AbilityValue(Main,key,fallback);
            return new UnitDefinition{Id="dummy",DisplayName="Muñeco de madera",BasicAttackName="Golpe de madera",BasicAttackNameEs="Golpe de madera",BasicAttackNameEn="Wooden Strike",BasicAttackDescription="Golpea a un enemigo cercano.",UsesDocumentedRules=true,MaxHealth=Mathf.Max(1,Mathf.RoundToInt(V("health",3)+(owner.HasEffect(Health)?owner.AbilityValue(Health,"health",7):0))),Damage=Mathf.Max(0,Mathf.RoundToInt(V("damage",7))),AttackRange=Mathf.Max(1,Mathf.RoundToInt(V("range",1))),AttackInterval=Mathf.Max(.01f,V("attackInterval",1)),AttackWindup=Mathf.Max(0,V("firstAttack",.5f)),MoveInterval=Mathf.Max(.01f,V("moveInterval",.8f)),IQSpeed=Mathf.Clamp(Mathf.RoundToInt(V("iq",5)),1,5),TargetPolicy=TargetPolicy.NearestReachable,Formation=FormationPreference.Front,BaseCost=0,BaseAbility=null,PassiveAbility=null,Tricks=Array.Empty<TrickDefinition>()};
        }
    }
}
