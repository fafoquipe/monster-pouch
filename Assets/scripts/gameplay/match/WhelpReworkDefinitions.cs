using System;
using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public static class WhelpReworkDefinitions
    {
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static TrickDefinition Slot(TrickDefinition old,string effect,string es,string en,string text,params AbilityParameter[] values)=>new TrickDefinition
        {Id=old?.Id??effect,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Cost=old?.Cost??3,Trigger=AbilityTrigger.Passive,Parameters=values};
        static TrickDefinition Main(TrickDefinition old,string effect,string es,string en,string text,params AbilityParameter[] values)
        {
            var result=Slot(old,effect,es,en,text,values);result.Trigger=AbilityTrigger.Energy;
            foreach(var parameter in values.Where(p=>p.Key=="projectileSpeed"||p.Key=="travelDuration")) {
                var saved=old?.Parameters?.FirstOrDefault(p=>p.Key==parameter.Key);if(saved!=null)parameter.Value=saved.Value;
            }
            result.Parameters=values.Concat(new[]{"castDuration","holdDuration","recoveryDuration"}.Select((key,index)=>
                P(key,old?.Parameters?.FirstOrDefault(p=>p.Key==key)?.Value??(index==0?.3f:index==1?.1f:.2f)))).ToArray();return result;
        }
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d==null||d.Tricks?.Length!=3)return d;
            if(d.Id=="rosie"||d.Id=="stein"||d.Id=="suki")d.PassiveAbility=null;
            if(d.Id=="rosie"&&d.BaseAbility?.EffectId!="rosie-healing-bloom")
            {
                d.HasProvisionalBalance=false;
                d.DisplayName="Rosie";d.MaxHealth=35;d.Damage=3;d.AttackRange=5;d.AttackInterval=.9f;d.AttackWindup=1;d.MoveInterval=.6f;d.IQSpeed=5;d.BaseCost=3;d.Formation=FormationPreference.Back;
                d.EnergyMax=20;d.EnergyPerAttack=2;d.EnergyOnDamage=d.EnergyPerSecond=0;d.PassiveAbility=null;
                d.BaseAbility=Main(d.BaseAbility,"rosie-healing-bloom","Rosa Sanadora","Healing Rose","Lanza una rosa al aliado más cercano. Cura {heal} PV. Anchura: {width}.",P("heal",25),P("width",2),P("energyPerAlly",1),P("projectileSpeed",3));
                d.Tricks[0]=Slot(d.Tricks[0],"rosie-swift-bloom","Rosa Veloz","Swift Rose","La rosa da {attackSpeed} % de velocidad de ataque y {moveSpeed} % de movimiento durante {duration} s.",P("attackSpeed",50),P("moveSpeed",50),P("duration",3));
                d.Tricks[1]=Slot(d.Tricks[1],"rosie-steadfast-bloom","Rosa Protectora","Protective Rose","La rosa da Inamovible durante {duration} s.",P("duration",5));
                d.Tricks[2]=Slot(d.Tricks[2],"rosie-wider-bloom","Rosa Amplia","Wider Rose","Anchura de la rosa: +{widthBonus}.",P("widthBonus",1));
            }
            else if(d.Id=="stein"&&d.BaseAbility?.EffectId!="stenko-chain-lightning")
            {
                d.HasProvisionalBalance=false;
                d.DisplayName="Stenko";d.MaxHealth=35;d.Damage=4;d.AttackRange=5;d.AttackInterval=1.5f;d.AttackWindup=.7f;d.MoveInterval=.9f;d.IQSpeed=6;d.BaseCost=4;d.Formation=FormationPreference.Back;
                d.EnergyMax=20;d.EnergyPerAttack=2;d.EnergyOnDamage=d.EnergyPerSecond=0;d.PassiveAbility=null;
                d.BaseAbility=Main(d.BaseAbility,"stenko-chain-lightning","Cadena de Rayos","Chain Lightning","Lanza rayos a {targets} rivales. Daño: {damage}. Aturdimiento: {stunDuration} s. Alcance: {range}.",P("damage",5),P("targets",3),P("stunDuration",2.5f),P("range",10),P("energyPerTarget",1));
                d.Tricks[0]=Slot(d.Tricks[0],"stenko-more-targets","Cadena Ampliada","Extended Chain","Objetivos del súper: +{targetBonus}.",P("targetBonus",2));
                d.Tricks[1]=Slot(d.Tricks[1],"stenko-longer-stun","Descarga Aturdidora","Stunning Bolt","Aturdimiento del súper: +{extraDuration} s.",P("extraDuration",1.5f));
                d.Tricks[2]=Slot(d.Tricks[2],"stenko-shared-recharge","Impulso Compartido","Shared Charge","FLASH: reparte {energy} de energía entre Stenko y aliados del área.",P("energy",20),P("openingDelay",0));
                d.Tricks[2].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,UpWidth=1,UpDepth=1,RightWidth=1,RightDepth=1,DownWidth=1,DownDepth=1,LeftWidth=1,LeftDepth=1,IncludeCenter=true};
            }
            else if(d.Id=="suki"&&d.BaseAbility?.EffectId!="suka-absorption-shield")
            {
                d.HasProvisionalBalance=false;
                d.DisplayName="Suka";d.MaxHealth=75;d.Damage=2;d.AttackRange=1;d.AttackInterval=1.1f;d.AttackWindup=.5f;d.MoveInterval=.9f;d.IQSpeed=3;d.BaseCost=4;d.Formation=FormationPreference.FrontMiddle;
                d.EnergyMax=20;d.EnergyPerAttack=1;d.EnergyOnDamage=2;d.EnergyPerSecond=0;d.PassiveAbility=null;
                d.BaseAbility=Main(d.BaseAbility,"suka-absorption-shield","Escudo Compartido","Shared Shield","Suka y {targets} aliados reciben {shield} de absorción durante {duration} s.",P("shield",10),P("duration",3),P("targets",3),P("travelDuration",.7f));
                d.Tricks[0]=Slot(d.Tricks[0],"suka-shield-recharge","Escudo Energizante","Energizing Shield","Suka gana {energy} de energía cuando su escudo se consume por completo.",P("energy",2));
                d.Tricks[1]=Slot(d.Tricks[1],"suka-shield-burst","Escudo Explosivo","Explosive Shield","Al consumirse, explota e inflige {damage} de daño en {width}×{width}.",P("damage",3),P("width",3));
                d.Tricks[2]=Slot(d.Tricks[2],"suka-opening-shield","Rosa de Apertura","Opening Rose","Lanza el súper al comenzar la ronda.",P("openingDelay",0),P("castDuration",.2f),P("holdDuration",.35f),P("recoveryDuration",.25f));
            }
            return d;
        }
    }
}
