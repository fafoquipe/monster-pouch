using System.Linq;
namespace MonsterPouch.Gameplay.Match {
    public static class EronyForestDefinitions {
        static AbilityParameter P(string k,float v)=>new AbilityParameter{Key=k,Value=v};
        static TrickDefinition Slot(TrickDefinition old,string effect,string es,string en,string text,params AbilityParameter[] values) {
            foreach(var p in values)if(p.Key=="castDuration"||p.Key=="holdDuration"||p.Key=="recoveryDuration"){var saved=old?.Parameters?.FirstOrDefault(v=>v.Key==p.Key);if(saved!=null)p.Value=saved.Value;}
            return new TrickDefinition{Id=old?.Id??effect,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=values,Cost=old?.Cost??0};
        }
        public static UnitDefinition Apply(UnitDefinition d) {
            if(d?.Id!="guarda-veterano"||d.Tricks?.Length!=3||d.BaseAbility?.EffectId=="veldor-rooting-seeds")return d;
            d.DisplayName="Veldor";d.BasicAttackName=d.BasicAttackNameEs="Ataque de Veldor";d.BasicAttackNameEn="Veldor’s Attack";d.HasProvisionalBalance=false;
            d.MaxHealth=60;d.Damage=2;d.AttackRange=3;d.AttackInterval=.6f;d.AttackWindup=1;d.MoveInterval=.9f;d.IQSpeed=5;d.BaseCost=2;d.Formation=FormationPreference.Front;d.EnergyMax=10;d.EnergyPerAttack=2;d.EnergyOnDamage=d.EnergyPerSecond=0;
            d.PassiveAbility=Slot(d.PassiveAbility,"veldor-stillness","Reposo Vital","Restorative Stillness","Se cura {heal} PV cada {interval} s sin moverse.",P("heal",5f),P("interval",5f));
            d.BaseAbility=Slot(d.BaseAbility,"veldor-rooting-seeds","Semillas Enraizantes","Rooting Seeds","Planta una semilla en la casilla libre más cercana de su carril frontal, con un límite de {seedLimit} semillas activas. Enraíza durante {rootDuration} s al pisarla.",P("rootDuration",2f),P("seedLimit",3f),P("width",1f),P("rows",10f),P("seedDuration",0f),P("castDuration",0.3f),P("holdDuration",0.1f),P("recoveryDuration",0.2f));
            d.Tricks[0]=Slot(d.Tricks[0],"veldor-harmful-seeds","Semillas Dañinas","Harmful Seeds","Los enemigos enraizados por sus semillas reciben {damage} de daño cada {interval} s.",P("damage",4f),P("interval",1f));
            d.Tricks[1]=Slot(d.Tricks[1],"veldor-lasting-roots","Raíces Duraderas","Lasting Roots","Duración de raíces: +{extraDuration} s.",P("extraDuration",1.5f));
            d.Tricks[2]=Slot(d.Tricks[2],"veldor-broad-sowing","Siembra Amplia","Broad Sowing","Añade {extraColumns} carriles laterales: centro, derecha e izquierda. Siembra los huecos de la primera fila frontal disponible, sin límite de semillas activas.",P("extraColumns",2f),P("seedLimit",0f));
            d.BaseAbility.Trigger=AbilityTrigger.Energy;return d;
        }
    }
}
