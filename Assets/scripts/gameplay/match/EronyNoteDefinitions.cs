namespace MonsterPouch.Gameplay.Match {
 public static class EronyNoteDefinitions {
 static AbilityParameter P(string k,float v)=>new AbilityParameter{Key=k,Value=v};
 static TrickDefinition Slot(TrickDefinition old,string effect,string es,string en,string text,params AbilityParameter[] p)=>new TrickDefinition{Id=old?.Id??effect,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=p,Cost=old?.Cost??0};
 public static UnitDefinition Apply(UnitDefinition d){if(d?.Id!="alboguera"||d.Tricks?.Length!=3)return d;d.PassiveAbility=null;d.EnergyMax=d.EnergyPerAttack=d.EnergyOnDamage=d.EnergyPerSecond=0;if(d.BaseAbility?.EffectId=="alvora-resounding-note")return d;
 d.DisplayName="Alvora";d.BasicAttackName=d.BasicAttackNameEs="Notas Musicales Perforantes";d.BasicAttackNameEn="Piercing Musical Notes";d.MaxHealth=40;d.Damage=3;d.AttackRange=5;d.AttackInterval=.9f;d.AttackWindup=.2f;d.MoveInterval=.4f;d.IQSpeed=4;d.BaseCost=4;d.Formation=FormationPreference.Back;d.BasicPiercing=true;d.BasicAllyHeal=4;d.BasicProjectileRange=7;d.BasicProjectileWidth=1;d.HasProvisionalBalance=false;
d.BaseAbility=Slot(d.BaseAbility,"alvora-resounding-note","Nota Resonante","Resonant Note","Cada {every} ataques, lanza una nota de {width} casillas de anchura que inflige {damage} de daño y cura {heal} PV a los aliados.",P("every",3f),P("width",3f),P("damage",8f),P("heal",8f));
d.Tricks[0]=Slot(d.Tricks[0],"alvora-triple-notes","Notas Multiplicadas","Split Notes","Lanza {extraProjectiles} notas adicionales con sus básicos y su nota especial.",P("extraProjectiles",2f),P("angleDegrees",30f));
d.Tricks[1]=Slot(d.Tricks[1],"alvora-reviving-notes","Totem Musical","Musical Totem","Las notas otorgan Tótem durante {duration} s. Los aliados afectados reviven con el {healthPercent} % de su vida máxima.",P("duration",0.2f),P("healthPercent",10f),P("reviveDelay",0.8f));
d.Tricks[2]=Slot(d.Tricks[2],"alvora-opening-confusion","Confusión Temprana","Early Confusion","Flash: aplica Confusión a un enemigo a {range} casillas durante {duration} s.",P("range",5f),P("duration",10f),P("openingDelay",0.2f));
d.BaseAbility.Trigger=AbilityTrigger.Passive;return d;}
 }
}
