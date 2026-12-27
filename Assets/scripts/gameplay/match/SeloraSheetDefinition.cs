using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
namespace MonsterPouch.Gameplay.Match {
 public static class SeloraSheetDefinition {
  static AbilityParameter P(string k,float v)=>new AbilityParameter{Key=k,Value=v};
  public static bool Current(UnitDefinition d)=>d?.Id=="sepora"&&d.MechanicsRevision>=1;
  static float Legacy(string id,string key){switch(id+":"+key){
   case "sepora-storm:duration":return 5;case "sepora-storm:targets":return 3;case "sepora-storm:speedPercent":return 50;case "sepora-storm:damageOverride":return -1;case "sepora-storm:castDuration":return .6f;case "sepora-storm:holdDuration":return .1f;case "sepora-storm:recoveryDuration":return .2f;
   case "sepora-stealth:threshold":return 50;case "sepora-stealth:duration":return 2;case "sepora-stealth:animationDuration":return 0;
   case "sepora-multishot:targets":return 2;case "sepora-multishot:superTargets":return 5;case "sepora-kill-power:damage":return 1;case "sepora-kill-power:maxPerRound":return 3;default:return float.NaN;
  }}
  static string KeepName(string value,string automatic,string legacy,string initial)=>!string.IsNullOrWhiteSpace(value)&&value!=automatic&&value!=legacy&&value!=initial?value:initial;
  static TrickDefinition Slot(TrickDefinition old,string id,string es,string en,string text,int cost,params AbilityParameter[] values){
   foreach(var p in values){var saved=old?.Parameters?.FirstOrDefault(v=>v.Key==p.Key);float legacy=Legacy(id,p.Key);if(saved!=null&&(float.IsNaN(legacy)||Math.Abs(saved.Value-legacy)>.00001f))p.Value=saved.Value;}
   // Preserve custom extra data and geometry, including copied configurations predating this revision.
   var keys=new HashSet<string>(values.Select(p=>p.Key));var all=values.Concat(old?.Parameters?.Where(p=>!keys.Contains(p.Key)).Select(p=>P(p.Key,p.Value))??Array.Empty<AbilityParameter>()).ToArray();
   string oldName=id=="sepora-storm"?"Tormenta Eléctrica":id=="sepora-stealth"?"Velo de Tormenta":id=="sepora-multishot"?"Descarga Múltiple":"Poder Acumulado";
   string automaticEs=es,automaticEn=en;es=KeepName(old?.NameEs??old?.Name,old?.AutoNameEs,oldName,es);en=KeepName(old?.NameEn,old?.AutoNameEn,null,en);
   return new TrickDefinition{Id=old?.Id??id,EffectId=id,Name=es,NameEs=es,NameEn=en,AutoNameEs=automaticEs,AutoNameEn=automaticEn,Description=text,Parameters=all,Cost=old!=null&&old.Cost!=(id=="sepora-storm"?0:4)?old.Cost:cost,Area=old?.Area?.Copy()??new AbilityAreaDefinition()};
  }
  public static CharacterEffectProfiles Effects(int cap=2,float basic=2,float super=1)=>new CharacterEffectProfiles{Alarde=new[]{new CompositeEffectProfile{Enabled=cap>0,RequiredTrick=2,Trigger=EffectTrigger.Kills,Every=1,Charges=cap,Payloads=new[]{new EffectPayload{Effect=RuleEffectId.DamageAdd,Amount=basic,DamageScope=EffectDamageScope.Basic,DurationSeconds=0,Stacking=EffectStacking.Accumulate,MaxStacks=Math.Max(1,cap)},new EffectPayload{Effect=RuleEffectId.DamageAdd,Amount=super,DamageScope=EffectDamageScope.Super,DurationSeconds=0,Stacking=EffectStacking.Accumulate,MaxStacks=Math.Max(1,cap)}}}}};
  static float Stock(float edited,float old,float current)=>Math.Abs(edited-old)<.00001f?current:edited;
  public static string AlardeText(UnitDefinition d,bool es){var profile=d?.Effects?.Alarde?.FirstOrDefault(p=>p.Enabled&&p.RequiredTrick==2);float amount(EffectDamageScope s)=>profile?.Payloads?.Where(p=>p.Effect==RuleEffectId.DamageAdd&&(p.DamageScope==EffectDamageScope.All||p.DamageScope==s)).Sum(p=>p.Amount)??0;string n(float v)=>v.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);return (es?"ALARDE: por cada enemigo derrotado:\nDaño básico: +":"TRIUMPH: for each defeated enemy:\nBasic damage: +")+n(amount(EffectDamageScope.Basic))+(es?".\nDaño de SUPER: +":".\nSUPER damage: +")+n(amount(EffectDamageScope.Super))+(es?".\nLímite por ronda: ":".\nLimit per round: ")+(profile?.Charges??0)+".";}
 public static UnitDefinition Apply(UnitDefinition d){
   if(d?.Id!="sepora"||d.Tricks?.Length!=3)return d;d.PassiveAbility=null;if(Current(d))return d;
   var prior=d.Tricks[2];var cap=prior?.Parameters?.FirstOrDefault(p=>p.Key=="maxPerRound");var damage=prior?.Parameters?.FirstOrDefault(p=>p.Key=="damage");
   d.Effects=d.Effects??new CharacterEffectProfiles();if(d.Effects.Alarde==null||d.Effects.Alarde.Length==0){int limit=cap!=null&&cap.Value!=3?Math.Max(0,(int)Math.Round(cap.Value)):2;bool customized=damage!=null&&damage.Value!=1;d.Effects.Alarde=Effects(limit,customized?damage.Value:2,customized?damage.Value:1).Alarde;}
   d.DisplayName=d.DisplayName=="Sepora"||string.IsNullOrEmpty(d.DisplayName)?"Selora":d.DisplayName;d.HasProvisionalBalance=false;
   d.BasicAttackName=d.BasicAttackNameEs=KeepName(d.BasicAttackNameEs??d.BasicAttackName,null,"Rayo","Tiro de Selora");d.BasicAttackNameEn=KeepName(d.BasicAttackNameEn,null,null,"Selora’s Shot");
   d.MaxHealth=(int)Stock(d.MaxHealth,80,60);d.Damage=(int)Stock(d.Damage,6,3);d.AttackRange=(int)Stock(d.AttackRange,4,6);d.AttackInterval=Stock(d.AttackInterval,1.2f,1.3f);d.AttackWindup=Stock(d.AttackWindup,.3f,.3f);d.MoveInterval=Stock(d.MoveInterval,.55f,.55f);d.IQSpeed=(int)Stock(d.IQSpeed,5,10);d.EnergyMax=Stock(d.EnergyMax,100,30);d.EnergyPerAttack=Stock(d.EnergyPerAttack,2,1);d.EnergyOnDamage=Stock(d.EnergyOnDamage,1,0);
   d.BaseAbility=Slot(d.BaseAbility,"sepora-storm","Ráfaga Multiblanco","Multi-Target Volley","Durante {duration} s, ataca a {targets} enemigos con rayos de {abilityDamage} y +{speedPercent}% de velocidad de ataque. Alcance: {range}.",0,P("duration",5f),P("targets",3f),P("speedPercent",100f),P("damageOverride",5f),P("range",6f),P("rechargePerTarget",1f),P("castDuration",0.6f),P("holdDuration",0.1f),P("recoveryDuration",0.2f));
   d.Tricks[0]=Slot(d.Tricks[0],"sepora-stealth","Velo de Emergencia","Emergency Veil","Al llegar al {threshold}% de vida, ella y los aliados del área obtienen invisibilidad durante {duration} s. Aumento de daño: {damagePercent}%.",3,P("threshold",50f),P("duration",4f),P("damagePercent",25f),P("width",3f),P("maxTriggers",1f),P("bonusToAllies",1f),P("animationDuration",0.4f));
   d.Tricks[1]=Slot(d.Tricks[1],"sepora-multishot","Múltiples Blancos","Multiple Targets","Objetivos adicionales: +{targets} en básicos y +{superTargets} en el súper. Daño del súper: {abilityDamage}.",4,P("targets",2f),P("superTargets",5f),P("damageOverride",3f));
   d.Tricks[2]=Slot(d.Tricks[2],"sepora-kill-power","Cosecha Triunfal","Victorious Harvest","Alarde: gana daño de básico y de súper por cada enemigo derrotado.",3);
   d.BaseAbility.Trigger=AbilityTrigger.Energy;d.MechanicsRevision=1;return d;
  }
 }
}
