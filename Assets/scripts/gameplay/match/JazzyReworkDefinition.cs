using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public static class JazzyReworkDefinition
    {
        public const string Main="jazzy-toxic-barrel",Slow="jazzy-potent-slow",Expanded="jazzy-wide-barrels",Extra="jazzy-extra-barrels";
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static TrickDefinition Slot(TrickDefinition old,string id,string effect,string es,string en,string text,params AbilityParameter[] values)=>new TrickDefinition
        {Id=old?.Id??id,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=values,Cost=old?.Cost??3,AttackIntervalMultiplier=1};
        public static AbilityAreaDefinition BasicCross(int width=1,int depth=1)=>new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,IncludeCenter=true,UpWidth=width,UpDepth=depth,RightWidth=width,RightDepth=depth,DownWidth=width,DownDepth=depth,LeftWidth=width,LeftDepth=depth};
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Id!="jazar")return d;
            // Unity can deserialize an absent inline ability as an empty instance. This kit has no extra passive.
            d.PassiveAbility=null;
            if(d.BaseAbility?.EffectId==Main)return d;
            var old=d.BaseAbility;var tricks=d.Tricks;
            d.BaseAbility=Slot(old,"jazar-radiation",Main,"Barril tóxico","Toxic Barrel","Lanza un barril detrás del enemigo más cercano. Tiene {health} PV y, al recibir daño, explota: inflige {damage} de daño y aplica la ralentización de sus básicos. Recupera {recharge} de energía. Máximo: 3 barriles vivos por invocador.",P("health",3),P("damage",5),P("recharge",2),P("travelDuration",.4f),P("castDuration",.35f),P("holdDuration",.1f),P("recoveryDuration",.2f));
            d.BaseAbility.Trigger=AbilityTrigger.Energy;d.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3,IncludeCenter=true};
            d.Tricks=new[]{
                Slot(tricks?.FirstOrDefault(t=>t.EffectId=="jazar-intense-radiation"),"jazar-intense-radiation",Slow,"Toxina concentrada","Concentrated Toxin","La ralentización de básicos y barriles aumenta a {reduction}%.",P("reduction",100)),
                Slot(tricks?.FirstOrDefault(t=>t.EffectId=="jazar-cross"),"jazar-cross",Expanded,"Salpicadura extendida","Wider Splash","Los básicos afectan una cruz de brazos {basicWidth} × {basicDepth}. Aumenta el área de los barriles.",P("basicWidth",1),P("basicDepth",1)),
                Slot(tricks?.FirstOrDefault(t=>t.EffectId=="jazar-front-row"),"jazar-front-row",Extra,"Trío tóxico","Toxic Trio","Lanza {additionalBarrels} barriles adicionales.",P("additionalBarrels",2))};
            d.Tricks[1].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=5,IncludeCenter=true};
            d.DisplayName="Jazzy";d.Formation=FormationPreference.BackMiddle;d.MaxHealth=50;d.Damage=4;d.AttackRange=4;d.AttackInterval=1.5f;d.AttackWindup=1;d.MoveInterval=.7f;d.IQSpeed=3;d.BaseCost=2;
            d.BasicSlowPercent=50;d.BasicSlowDuration=3;d.EnergyMax=20;d.EnergyPerAttack=2;d.EnergyOnDamage=0;d.EnergyPerSecond=0;return d;
        }
    }
}
