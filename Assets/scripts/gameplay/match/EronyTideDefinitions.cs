using System.Linq;
namespace MonsterPouch.Gameplay.Match {
 public static class EronyTideDefinitions {
 static AbilityParameter P(string k,float v)=>new AbilityParameter{Key=k,Value=v};
 static TrickDefinition Slot(TrickDefinition old,string effect,string es,string en,string text,params AbilityParameter[] p){foreach(var v in p)if(v.Key=="castDuration"||v.Key=="holdDuration"||v.Key=="recoveryDuration"){var saved=old?.Parameters?.FirstOrDefault(x=>x.Key==v.Key);if(saved!=null)v.Value=saved.Value;}return new TrickDefinition{Id=old?.Id??effect,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=p,Cost=old?.Cost??0};}
 public static UnitDefinition Apply(UnitDefinition d){if(d?.Id!="maestro-de-las-mareas"||d.Tricks?.Length!=3)return d;d.PassiveAbility=null;if(d.BaseAbility?.EffectId=="tamar-pushing-tide")return d;
 d.DisplayName="Tamar";d.MaxHealth=35;d.Damage=4;d.AttackRange=5;d.AttackInterval=1.9f;d.AttackWindup=.4f;d.MoveInterval=1;d.IQSpeed=4;d.BaseCost=3;d.Formation=FormationPreference.Back;d.EnergyMax=20;d.EnergyPerAttack=2;d.EnergyOnDamage=d.EnergyPerSecond=0;d.HasProvisionalBalance=false;
d.BaseAbility=Slot(d.BaseAbility,"tamar-pushing-tide","Ola de Marea","Tidal Wave","Lanza una ola delante suyo: {damage} de daño y empuje de {push} casilla. Alcance: {length}. Área en cruz.",P("damage",7f),P("push",1f),P("length",8f),P("waveSpeed",5.5f),P("rechargePerTarget",2f),P("castDuration",0.3f),P("holdDuration",0.1f),P("recoveryDuration",0.2f));
d.Tricks[0]=Slot(d.Tricks[0],"tamar-widening-tide","Marea Amplificada","Greater Tide","Amplía el área en cruz de la ola. Alcance: +{extraLength}.",P("extraLength",2f),P("extraRight",2f));
d.Tricks[1]=Slot(d.Tricks[1],"tamar-crushing-tide","Ola Demoledora","Crushing Wave","Daño de la ola: +{extraDamage}.",P("extraDamage",7f));
d.Tricks[2]=Slot(d.Tricks[2],"tamar-slowing-tide","Oleada Ralentizadora","Slowing Surge","La ola ralentiza ataque y movimiento un {slowPercent} % durante {duration} s.",P("slowPercent",25f),P("duration",2f));
d.BaseAbility.Trigger=AbilityTrigger.Energy;return d;}
 }
}
