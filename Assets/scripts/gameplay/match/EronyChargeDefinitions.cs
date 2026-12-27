using System.Linq;
namespace MonsterPouch.Gameplay.Match {
 public static class EronyChargeDefinitions {
 static AbilityParameter P(string k,float v)=>new AbilityParameter{Key=k,Value=v};
 static TrickDefinition Slot(TrickDefinition old,string effect,string es,string en,string text,params AbilityParameter[] p){foreach(var v in p)if(v.Key=="castDuration"||v.Key=="holdDuration"||v.Key=="recoveryDuration"){var saved=old?.Parameters?.FirstOrDefault(x=>x.Key==v.Key);if(saved!=null)v.Value=saved.Value;}return new TrickDefinition{Id=old?.Id??effect,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=p,Cost=old?.Cost??0};}
 public static CharacterEffectProfiles Effects()=>new CharacterEffectProfiles{Alarde=new[]{new CompositeEffectProfile{Enabled=true,RequiredTrick=2,Every=1,Payloads=new[]{new EffectPayload{Effect=RuleEffectId.Recharge,Amount=20,Target=EffectTarget.Self,DurationSeconds=0}}}}};
 public static UnitDefinition Apply(UnitDefinition d){if(d?.Id!="titanica"||d.Tricks?.Length!=3||d.BaseAbility?.EffectId=="tina-frost-charge")return d;
 d.DisplayName="Tina";d.MaxHealth=80;d.Damage=9;d.AttackRange=1;d.AttackInterval=1.7f;d.AttackWindup=1.4f;d.MoveInterval=1.6f;d.IQSpeed=3;d.BaseCost=4;d.Formation=FormationPreference.Front;d.EnergyMax=25;d.EnergyPerAttack=0;d.EnergyOnDamage=1;d.EnergyPerSecond=0;d.HasProvisionalBalance=false;d.Effects=Effects();
d.PassiveAbility=Slot(d.PassiveAbility,"tina-periodic-guard","Escarcha Protectora","Protective Frost","Obtiene invulnerabilidad durante {duration} s cada {interval} s.",P("duration",0.5f),P("interval",4f));
d.BaseAbility=Slot(d.BaseAbility,"tina-frost-charge","Embate Titánico","Titanic Charge","Se lanza contra el enemigo con menor porcentaje de vida. Daño: {healthPercent} % de la vida máxima del objetivo.",P("healthPercent",20f),P("chargeSpeed",10f),P("castDuration",0.3f),P("holdDuration",0.1f),P("recoveryDuration",0.2f));
d.Tricks[0]=Slot(d.Tricks[0],"tina-lethal-charge","Embestida Titánica","Titanic Charge","Daño del súper: {healthPercent} % de la vida máxima de cada objetivo.",P("healthPercent",30f));
d.Tricks[1]=Slot(d.Tricks[1],"tina-frost-impact","Impacto Aturdidor","Stunning Impact","El súper inflige su daño normal en un rombo de radio {radius} y aturde durante {stunDuration} s. Gana {energyPerTarget} de energía por enemigo alcanzado.",P("radius",2f),P("stunDuration",2f),P("energyPerTarget",1f));
d.Tricks[2]=Slot(d.Tricks[2],"tina-victory-recharge","Reserva de Energía","Energy Reserve","Alarde: gana energía al eliminar a un enemigo.");
d.BaseAbility.Trigger=AbilityTrigger.Energy;return d;}
 }
}
