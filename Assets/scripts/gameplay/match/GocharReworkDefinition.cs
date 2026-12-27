using System.Linq;
namespace MonsterPouch.Gameplay.Match
{
    public static class GocharReworkDefinition
    {
        public const string Main="gochar-explosive-leaf",Expanded="gochar-expanded-leaf";
        static AbilityParameter P(string key,float value)=>new AbilityParameter{Key=key,Value=value};
        static TrickDefinition Slot(TrickDefinition old,string id,string effect,string es,string en,string text,params AbilityParameter[] values)=>new TrickDefinition
        {Id=old?.Id??id,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=values,Cost=old?.Cost??3,AttackIntervalMultiplier=1};
        public static AbilityAreaDefinition BasicCross()=>new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,IncludeCenter=true,UpWidth=1,UpDepth=1,RightWidth=1,RightDepth=1,DownWidth=1,DownDepth=1,LeftWidth=1,LeftDepth=1};
        public static UnitDefinition Apply(UnitDefinition d)
        {
            if(d?.Id!="gochan"||d.BaseAbility?.EffectId==Main)return d;
            var old=d.BaseAbility;var tricks=d.Tricks;d.PassiveAbility=null;
            d.BaseAbility=Slot(old,"gochan-seal-burst",Main,"Hoja explosiva","Explosive Leaf","Lanza una hoja que inflige {damage} de daño en el área y recupera {recharge} de energía.",P("damage",20),P("recharge",2),P("castDuration",old?.Parameters?.FirstOrDefault(p=>p.Key=="castDuration")?.Value??.4f),P("holdDuration",.1f),P("recoveryDuration",.2f));
            d.BaseAbility.Trigger=AbilityTrigger.Energy;d.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=3,IncludeCenter=true};
            d.Tricks=new[]{
                Slot(tricks?.FirstOrDefault(t=>t.EffectId=="gochan-burn"),"gochan-burn","gochan-burn","Hojas ardientes","Burning Leaves","Los básicos y el súper aplican quemadura no acumulable: {damage} de daño por segundo durante {duration} s.",P("damage",2),P("duration",3)),
                Slot(tricks?.FirstOrDefault(t=>t.EffectId=="gochan-expanded-seal"),"gochan-expanded-seal",Expanded,"Hojas extendidas","Wider Leaves","Los básicos afectan un cuadrado de {basicWidth} × {basicWidth}. El súper aumenta su área.",P("basicWidth",3)),
                Slot(tricks?.FirstOrDefault(t=>t.EffectId=="gochan-anti-heal"),"gochan-anti-heal","gochan-anti-heal","Hojas marchitantes","Withering Leaves","Los básicos reducen la curación recibida en {reduction}% durante {duration} s.",P("reduction",80),P("duration",2))};
            d.Tricks[1].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,DiamondRadius=2,IncludeCenter=true};
            d.BasicAttackName=d.BasicAttackNameEs="Hoja cruzada";d.BasicAttackNameEn="Cross Leaf";d.BasicAttackDescription="Lanza una hoja que daña en cruz alrededor del objetivo.";
            d.DisplayName="Gochar";d.Formation=FormationPreference.BackMiddle;d.MaxHealth=35;d.MoveInterval=.7f;d.IQSpeed=4;d.BaseCost=2;d.Damage=5;d.AttackRange=5;d.AttackInterval=1.1f;d.AttackWindup=1;d.BasicImpactArea=BasicCross();d.BasicImpactAtCaster=false;
            d.EnergyMax=20;d.EnergyPerAttack=2;d.EnergyOnDamage=0;d.EnergyPerSecond=0;return d;
        }
    }
}
