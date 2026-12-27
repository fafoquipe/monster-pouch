using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public static class FloruReworkDefinition
    {
        public const string Main="floru-daisy",Expanded="floru-expanded-daisy";
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static TrickDefinition Slot(TrickDefinition old,string id,string effect,string es,string en,string text,params AbilityParameter[] parameters)=>new TrickDefinition
        {Id=old?.Id??id,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=parameters,Cost=old?.Cost??3,AttackIntervalMultiplier=1};
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Id!="flo"||d.BaseAbility?.EffectId==Main)return d;
            var old=d.BaseAbility;d.PassiveAbility=null;
            d.BaseAbility=Slot(old,"flo-flower",Main,"Margarita sanadora","Healing Daisy","Planta una margarita con {health} PV. Al ser destruida, cura {heal} PV a sus aliados en el área.",P("health",25),P("heal",20),P("castDuration",old?.Parameters?.FirstOrDefault(p=>p.Key=="castDuration")?.Value??.45f),P("holdDuration",0),P("recoveryDuration",0));
            d.BaseAbility.Trigger=AbilityTrigger.Energy;d.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=2,IncludeCenter=true};
            var tricks=d.Tricks;d.Tricks=new[]{
                Slot(tricks?[0],"flo-flower-heal","flo-flower-heal","Floración intensa","Stronger Bloom","La margarita cura {heal} PV al ser destruida.",P("heal",30)),
                Slot(tricks?[1],"flo-full-energy",Expanded,"Floración extendida","Wider Bloom","Aumenta el área de curación de la margarita."),
                Slot(tricks?[2],"flo-flower-invulnerability","flo-flower-invulnerability","Margarita protegida","Protected Daisy","La margarita tiene {health} PV y es invulnerable durante {duration} s.",P("health",5),P("duration",2))};
            d.Tricks[1].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=4,IncludeCenter=true};
            d.DisplayName="Floru";d.Formation=FormationPreference.Front;d.MaxHealth=85;d.Damage=3;d.AttackRange=1;d.AttackInterval=1.1f;d.AttackWindup=1;d.MoveInterval=1.2f;d.IQSpeed=4;d.BaseCost=4;
            d.EnergyMax=20;d.EnergyPerAttack=1;d.EnergyOnDamage=2;d.EnergyPerSecond=0;return d;
        }
    }
}
