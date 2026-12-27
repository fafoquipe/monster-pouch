using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public static class BrolReworkDefinition
    {
        public const string Passive="brol-decoy",Main="brol-tree",Burst="brol-tree-burst",Pull="brol-root-pull",Grove="brol-death-grove",Tree="brol-tree-summon";
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static TrickDefinition Slot(TrickDefinition old,string id,string effect,string es,string en,string text,params AbilityParameter[] values)=>new TrickDefinition
        {Id=old?.Id??id,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=values,Cost=old?.Cost??0,AttackIntervalMultiplier=1};
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Id!="arboreo"||d.BaseAbility?.EffectId==Main)return d;
            d.DisplayName="Brol";
            d.PassiveAbility=Slot(d.PassiveAbility,"arboreo-raices-profundas",Passive,"Señuelo enraizado","Rooted Decoy","Inamovible. Al recolocarlo durante la preparación, deja un árbol con {health} PV en su casilla de colocación de la ronda anterior.",P("health",40));
            d.BaseAbility=Slot(d.BaseAbility,"arboreo-abrazo-del-bosque",Main,"Árbol del bosque","Forest Tree","Planta un árbol con {health} PV en el centro de los enemigos. Máximo: 2 árboles normales vivos por invocador; los árboles de la tercera estrella no ocupan estas plazas.",P("health",40));d.BaseAbility.Trigger=AbilityTrigger.Energy;
            var old=d.Tricks;d.Tricks=new[]{
                Slot(old?[0],"arboreo-corteza-renovada",Burst,"Semillas explosivas","Bursting Seeds","Al ser derrotado, el árbol inflige {damage} de daño en el área.",P("damage",12)),
                Slot(old?[1],"arboreo-bosque-cerrado",Pull,"Raíces que atraen","Drawing Roots","Cada {interval} s, el árbol atrae a los {targets} enemigos más cercanos del área.",P("interval",5),P("targets",2),P("pullDuration",.45f)),
                Slot(old?[2],"arboreo-corazon-ancestral",Grove,"El bosque continúa","The Forest Lives On","Al ser derrotado Brol, planta un árbol con {health} PV en su casilla. Después crece otro árbol cada {interval} s, hasta {maxTrees} árboles vivos.",P("health",40),P("interval",5),P("maxTrees",8))};
            d.Tricks[0].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3,IncludeCenter=true};
            d.Tricks[1].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=4,IncludeCenter=true};
            d.MaxHealth=110;d.Damage=6;d.AttackRange=1;d.AttackInterval=1.3f;d.AttackWindup=1.5f;d.MoveInterval=1.4f;d.IQSpeed=2;d.BaseCost=4;
            d.EnergyMax=25;d.EnergyPerAttack=1;d.EnergyOnDamage=2;d.EnergyPerSecond=0;return d;
        }
        public static UnitDefinition TreeDefinition(int health)=>new UnitDefinition{Id=Tree,DisplayName="Árbol de Brol",MaxHealth=System.Math.Max(1,health),Damage=0,AttackRange=1,AttackInterval=100,MoveInterval=100,UsesDocumentedRules=true};
    }
}
