using System;
namespace MonsterPouch.Gameplay.Match
{
    public static class WhelpFieldCoreDefinitions
    {
        static AbilityParameter P(string k,float v)=>new AbilityParameter{Key=k,Value=v};
        static TrickDefinition Slot(TrickDefinition old,string effect,string es,string en,string text,params AbilityParameter[] p)=>new TrickDefinition{Id=old?.Id??effect,EffectId=effect,Name=es,NameEs=es,NameEn=en,AutoNameEs=es,AutoNameEn=en,Description=text,Parameters=p,Cost=old?.Cost??3};
        public static CharacterEffectProfiles BaltrikEffects()=>new CharacterEffectProfiles {Alarde=new[]{new CompositeEffectProfile{Enabled=true,RequiredTrick=1,Trigger=EffectTrigger.Kills,Every=1,Payloads=new[]{new EffectPayload{Effect=RuleEffectId.Enrage,Amount=10,DurationSeconds=20,Stacking=EffectStacking.Accumulate,MaxStacks=10000}}}}};
        public static UnitDefinition Apply(UnitDefinition d) {
            if(d?.Tricks?.Length!=3)return d;
            if(d.Id=="aky"||d.Id=="blotan")d.PassiveAbility=null;
            if(d.Id=="aky"&&d.BaseAbility?.EffectId!="akryn-draining-spin"){
                d.DisplayName="Akryn";d.BasicAttackName=d.BasicAttackNameEs="Golpe Disipador";d.BasicAttackNameEn="Draining Strike";d.HasProvisionalBalance=false;d.PassiveAbility=null;
                d.MaxHealth=65;d.Damage=3;d.AttackRange=1;d.AttackInterval=.85f;d.AttackWindup=.4f;d.MoveInterval=.8f;d.IQSpeed=4;d.BaseCost=2;d.Formation=FormationPreference.FrontMiddle;d.BasicEnergyDrain=5;d.EnergyMax=d.EnergyPerAttack=d.EnergyOnDamage=d.EnergyPerSecond=0;
                d.BaseAbility=Slot(d.BaseAbility,"akryn-draining-spin","Giro Disipador","Draining Spin","Cada {every} ataques gira: {damage} de daño y {energyDrain} de disipación en el área.",P("every",3f),P("damage",5f),P("energyDrain",10f),P("width",3f));
                d.Tricks[1]=Slot(d.Tricks[1],"akryn-vital-drain","Disipación Vital","Vital Drain","Cura {heal} PV por enemigo al que disipa energía.",P("heal",10f));
                d.Tricks[2]=Slot(d.Tricks[2],"akryn-emergency-veil","Velo de Emergencia","Emergency Veil","Al llegar al {threshold} % de vida, invisible durante {duration} s una vez por ronda.",P("threshold",50f),P("duration",3f));
                d.BaseAbility.Trigger=AbilityTrigger.EveryAttacks;d.BaseAbility.EveryAttacks=3;
            }
            // Apply the corrected targeting rule to already reworked authored/catalogue kits too.
            if(d.Id=="atori")d.TargetPolicy=TargetPolicy.LowestHealth;
            if(d.Id=="atori"&&d.BaseAbility?.EffectId!="baltrik-stunning-headbutt"){
                d.DisplayName="Baltrik";d.BasicAttackName=d.BasicAttackNameEs="Ataque de Baltrik";d.BasicAttackNameEn="Baltrik’s Attack";d.HasProvisionalBalance=false;d.PassiveAbility=null;
                d.MaxHealth=60;d.Damage=5;d.AttackRange=1;d.AttackInterval=1.2f;d.AttackWindup=1.3f;d.MoveInterval=.45f;d.IQSpeed=8;d.BaseCost=2;d.Formation=FormationPreference.Middle;d.TargetPolicy=TargetPolicy.LowestHealth;d.EnergyMax=20;d.EnergyPerAttack=d.EnergyOnDamage=1;d.EnergyPerSecond=0;d.Effects=BaltrikEffects();
                d.PassiveAbility=Slot(null,"baltrik-opening-rage","Enfado Inicial","Opening Rage","FLASH: movimiento +{moveSpeed} % durante {duration} s.",P("moveSpeed",15),P("attackSpeed",0),P("duration",2));
                d.BaseAbility=Slot(d.BaseAbility,"baltrik-stunning-headbutt","Cabezazo Aturdidor","Stunning Headbutt","Cabezazo: {damage} de daño y {stunDuration} s de aturdimiento.",P("damage",7f),P("stunDuration",2f),P("energyPerTarget",1f),P("castDuration",0.3f),P("holdDuration",0.1f),P("recoveryDuration",0.2f));
                d.Tricks[0]=Slot(d.Tricks[0],"baltrik-opening-shield","Escudo Inicial","Opening Shield","FLASH: escudo reductor del {reduction} % durante {duration} s.",P("reduction",50f),P("duration",5f));
                d.Tricks[1]=Slot(d.Tricks[1],"baltrik-hunters-fury","Furia de Caza","Hunter’s Fury","Alarde: gana velocidad de ataque al eliminar un enemigo.");
                d.Tricks[2]=Slot(d.Tricks[2],"baltrik-haste-chase","Persecución Acelerada","Haste Chase","Mientras persigue, gana +{moveSpeed} % de movimiento cada {interval} s hasta alcanzar a su presa.",P("moveSpeed",20f),P("interval",0.5f));
                d.BaseAbility.Trigger=AbilityTrigger.Energy;
            }
            if(d.Id=="blotan"&&d.BaseAbility?.EffectId!="blotun-moonken-generation"){
                d.DisplayName="Blotun";d.BasicAttackName=d.BasicAttackNameEs="Desarme en Cruz";d.BasicAttackNameEn="Cross Disarm";d.HasProvisionalBalance=false;d.PassiveAbility=null;
                d.MaxHealth=25;d.Damage=1;d.AttackRange=1;d.AttackInterval=.7f;d.AttackWindup=1;d.MoveInterval=.7f;d.IQSpeed=2;d.BaseCost=2;d.Formation=FormationPreference.Back;d.BasicDisarmDuration=.5f;d.EnergyMax=d.EnergyPerAttack=d.EnergyOnDamage=d.EnergyPerSecond=0;d.BasicRangeArea=new AbilityAreaDefinition{Shape=AbilityAreaShape.Cross,UpWidth=1,UpDepth=1,RightWidth=1,RightDepth=1,DownWidth=1,DownDepth=1,LeftWidth=1,LeftDepth=1};
                d.BaseAbility=Slot(d.BaseAbility,"blotun-moonken-generation","Generación de Moonkens","Moonken Generation","Genera {coins} Moonken cada {interval} s.",P("interval",15f),P("coins",1f),P("animationDuration",0f));
                d.Tricks[0]=Slot(d.Tricks[0],"blotun-faster-income","Renta Acelerada","Faster Income","Reduce {intervalReduction} s el intervalo de generación.",P("intervalReduction",5f));
                d.Tricks[1]=Slot(d.Tricks[1],"blotun-vanishing-escape","Escape Mercurial","Vanishing Escape","Al generar Moonkens, invisible durante {duration} s y teletransporte a una casilla libre del área.",P("duration",1f),P("width",3f));
                d.Tricks[2]=Slot(d.Tricks[2],"blotun-coin-heist","Robo de Monedas","Coin Heist","Si sobrevive hasta el final de la ronda, roba {coins} Moonken.",P("coins",1f));
            }
            return d;
        }
    }
}
