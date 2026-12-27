using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public static class HymalReworkDefinition
    {
        public const string Main="hymal-stunning-pull",Focus="hymal-cross-focus",Weakness="hymal-withering-pull",Backstep="hymal-long-backstep";
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static TrickDefinition Slot(TrickDefinition old,string id,string effect,string es,string en,string text,params AbilityParameter[] values)=>new TrickDefinition
        {Id=old?.Id??id,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=values,Cost=old?.Cost??3,AttackIntervalMultiplier=1};
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Id!="hymay"||d.BaseAbility?.EffectId==Main)return d;
            var old=d.BaseAbility;var tricks=d.Tricks;d.PassiveAbility=null;
            d.BaseAbility=Slot(old,"hymay-pull",Main,"Tirón aturdidor","Stunning Pull","Atrae al enemigo frente a Hymal, inflige {damage} de daño y lo aturde {stunDuration} s al llegar. Recupera {recharge} de energía por enemigo arrastrado.",P("damage",8),P("stunDuration",1),P("recharge",2),P("range",10),P("pullDuration",.6f),P("castDuration",old?.Parameters?.FirstOrDefault(p=>p.Key=="castDuration")?.Value??.3f),P("holdDuration",.2f),P("recoveryDuration",.15f));
            d.BaseAbility.Trigger=AbilityTrigger.Energy;
            d.Tricks=new[]{
                Slot(tricks?[0],"hymay-focus",Focus,"Presa señalada","Marked Prey","Los aliados del área concentran sus ataques en el enemigo alcanzado durante {duration} s.",P("duration",3)),
                Slot(tricks?[1],"hymay-weakness",Weakness,"Tirón debilitante","Weakening Pull","El súper reduce el daño infligido por el enemigo en {reduction}% durante {duration} s.",P("reduction",50),P("duration",3)),
                Slot(tricks?[2],"hymay-backstep",Backstep,"Tirón acrobático","Acrobatic Pull","Al usar el súper, retrocede hasta {distance} casillas y aumenta el aturdimiento a {stunDuration} s.",P("distance",5),P("stunDuration",3),P("travelDuration",.7f))};
            d.Tricks[0].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,IncludeCenter=true,UpWidth=1,UpDepth=1,RightWidth=1,RightDepth=1,DownWidth=1,DownDepth=1,LeftWidth=1,LeftDepth=1};
            d.BasicAttackDescription="Golpea con su látigo a un enemigo.";d.DisplayName="Hymal";d.Formation=FormationPreference.BackMiddle;d.MaxHealth=50;d.Damage=3;d.AttackRange=6;d.AttackInterval=1.4f;d.AttackWindup=1;d.MoveInterval=.8f;d.IQSpeed=3;d.BaseCost=3;d.EnergyMax=10;d.EnergyPerAttack=2;d.EnergyOnDamage=0;d.EnergyPerSecond=0;return d;
        }
    }
}
