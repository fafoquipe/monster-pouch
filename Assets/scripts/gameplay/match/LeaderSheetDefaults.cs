using System;
namespace MonsterPouch.Gameplay.Match {
 public static class LeaderSheetDefaults {
  public static void Apply(UnitDefinition unit) {
   if(unit.Id=="alveyr") {unit.EnergyMax=20f;unit.EnergyPerAttack=1f;unit.EnergyOnDamage=2f;unit.EnergyPerSecond=0f;unit.BaseCost=0;unit.IsMonster=true;}
   if(unit.Id=="cael") {unit.EnergyMax=25f;unit.EnergyPerAttack=2f;unit.EnergyOnDamage=2f;unit.EnergyPerSecond=0f;unit.BaseCost=0;unit.IsMonster=true;}
   if(unit.Id=="drayven") {unit.EnergyMax=20f;unit.EnergyPerAttack=2f;unit.EnergyOnDamage=2f;unit.EnergyPerSecond=0f;unit.BaseCost=0;unit.IsMonster=true;}
   if(unit.Id=="korran") {unit.EnergyMax=30f;unit.EnergyPerAttack=2f;unit.EnergyOnDamage=2f;unit.EnergyPerSecond=0f;unit.BaseCost=0;unit.IsMonster=true;}
   if(unit.Id=="serya") {unit.EnergyMax=20f;unit.EnergyPerAttack=2f;unit.EnergyOnDamage=2f;unit.EnergyPerSecond=0f;unit.BaseCost=0;unit.IsMonster=true;}
   if(unit.Id=="canonero-del-orvek") {unit.EnergyMax=25f;unit.EnergyPerAttack=2f;unit.EnergyOnDamage=1f;unit.EnergyPerSecond=0f;unit.BaseCost=3;unit.IsMonster=false;}
   if(unit.Id=="golem-tectonico") {unit.EnergyMax=30f;unit.EnergyPerAttack=1f;unit.EnergyOnDamage=2f;unit.EnergyPerSecond=0f;unit.BaseCost=4;unit.IsMonster=false;}
   if(unit.Id=="zephalontropo") {unit.EnergyMax=20f;unit.EnergyPerAttack=2f;unit.EnergyOnDamage=0f;unit.EnergyPerSecond=0f;unit.BaseCost=3;unit.IsMonster=false;}

   if(unit.Id=="alveyr") {unit.MaxHealth=115;unit.Damage=2;unit.AttackInterval=1.4f;unit.AttackWindup=1f;unit.AttackRange=1;unit.MoveInterval=1.4f;unit.IQSpeed=8;unit.Formation=(FormationPreference)0;}
   if(unit.Id=="cael") {unit.MaxHealth=70;unit.Damage=3;unit.AttackInterval=0.7f;unit.AttackWindup=1f;unit.AttackRange=3;unit.MoveInterval=0.9f;unit.IQSpeed=5;unit.Formation=(FormationPreference)1;}
   if(unit.Id=="drayven") {unit.MaxHealth=110;unit.Damage=4;unit.AttackInterval=1.2f;unit.AttackWindup=0.6f;unit.AttackRange=1;unit.MoveInterval=1f;unit.IQSpeed=5;unit.Formation=(FormationPreference)3;}
   if(unit.Id=="korran") {unit.MaxHealth=130;unit.Damage=5;unit.AttackInterval=1.5f;unit.AttackWindup=0.6f;unit.AttackRange=1;unit.MoveInterval=1.25f;unit.IQSpeed=3;unit.Formation=(FormationPreference)0;}
   if(unit.Id=="serya") {unit.BasicBurnDamage=2;unit.BasicBurnDuration=3;unit.MaxHealth=75;unit.Damage=3;unit.AttackInterval=0.9f;unit.AttackWindup=0.6f;unit.AttackRange=1;unit.MoveInterval=0.7f;unit.IQSpeed=8;unit.Formation=(FormationPreference)3;}
   if(unit.Id=="alveyr") { unit.PassiveAbility=null;
    unit.BaseAbility.Name="Juicio del Guardián"; unit.BaseAbility.NameEs="Juicio del Guardián"; unit.BaseAbility.NameEn="Guardian’s Judgment"; unit.BaseAbility.Description="Provoca a los enemigos del área. Recibe {reduction:percent} % menos de daño y refleja {reflectPercent} % del daño recibido al enemigo más cercano.\nDuración: {duration} s.";
    unit.BaseAbility.Parameters=new AbilityParameter[] {new AbilityParameter{Key="duration",Value=5f},new AbilityParameter{Key="reduction",Value=0.4f},new AbilityParameter{Key="reflectPercent",Value=100f},new AbilityParameter{Key="radius",Value=2f}};
    unit.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=5,DiamondRadius=2,IncludeCenter=true};
    unit.Tricks[0].Name="Energía Persistente"; unit.Tricks[0].NameEs="Energía Persistente"; unit.Tricks[0].NameEn="Lasting Charge"; unit.Tricks[0].Description="SUPER gana RECARGA al impactar a un enemigo.\nEnergía recibida: {energyPerImpact}.\nEnergía máxima por lanzamiento: {manaPerCastCap}.";
    unit.Tricks[0].Parameters=new AbilityParameter[] {new AbilityParameter{Key="energyPerImpact",Value=2f},new AbilityParameter{Key="manaPerCastCap",Value=12f}};
    unit.Tricks[1].Name="Energía de Resistencia"; unit.Tricks[1].NameEs="Energía de Resistencia"; unit.Tricks[1].NameEn="Resilience Charge"; unit.Tricks[1].Description="Gana {energyOnStun} de energía al quedar aturdida y {energyOnHeal} al recibir curación efectiva.";
    unit.Tricks[1].Parameters=new AbilityParameter[] {new AbilityParameter{Key="energyOnStun",Value=3f},new AbilityParameter{Key="energyOnHeal",Value=1f}};
    unit.Tricks[2].Name="Antídoto Radial"; unit.Tricks[2].NameEs="Antídoto Radial"; unit.Tricks[2].NameEn="Antidote Ring"; unit.Tricks[2].Description="Al usar su habilidad aplica Antídoto a los aliados del área.";
    unit.Tricks[2].Parameters=new AbilityParameter[] {new AbilityParameter{Key="radius",Value=2f}};
    unit.Tricks[2].Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Diamond,SquareSize=5,DiamondRadius=2,IncludeCenter=true};
   }
   if(unit.Id=="cael") { unit.PassiveAbility=null;
    unit.BaseAbility.Name="Tajo de Raíces"; unit.BaseAbility.NameEs="Tajo de Raíces"; unit.BaseAbility.NameEn="Rootbound Slash"; unit.BaseAbility.Description="Lanza un espadazo de {damage} de daño. Empuja {pushCells} casillas y enraíza al objetivo.\nRaíces: {rootDuration} s.\nPropaga las raíces a {propagationTargets} rivales, uno cada {propagationInterval} s, en {propagationWidth}×{propagationWidth}.";
    unit.BaseAbility.Parameters=new AbilityParameter[] {new AbilityParameter{Key="rechargePerTarget",Value=5f},new AbilityParameter{Key="damage",Value=12f},new AbilityParameter{Key="range",Value=3f},new AbilityParameter{Key="rootDuration",Value=2f},new AbilityParameter{Key="pushCells",Value=1f},new AbilityParameter{Key="propagationTargets",Value=2f},new AbilityParameter{Key="propagationInterval",Value=0.5f},new AbilityParameter{Key="propagationWidth",Value=3f}};
    unit.Tricks[0].Name="Raíces Duraderas"; unit.Tricks[0].NameEs="Raíces Duraderas"; unit.Tricks[0].NameEn="Lasting Roots"; unit.Tricks[0].Description="Raíces: +{extraRootDuration} s.";
    unit.Tricks[0].Parameters=new AbilityParameter[] {new AbilityParameter{Key="extraRootDuration",Value=1f}};
    unit.Tricks[1].Name="Raíces Expansivas"; unit.Tricks[1].NameEs="Raíces Expansivas"; unit.Tricks[1].NameEn="Spreading Roots"; unit.Tricks[1].Description="Propagación: +{extraPropagationTargets} rivales y +{extraPropagationWidth} al lado del área cuadrada.";
    unit.Tricks[1].Parameters=new AbilityParameter[] {new AbilityParameter{Key="extraPropagationTargets",Value=2f},new AbilityParameter{Key="extraPropagationWidth",Value=2f}};
    unit.Tricks[2].Name="Vulnerabilidad Enraizada"; unit.Tricks[2].NameEs="Vulnerabilidad Enraizada"; unit.Tricks[2].NameEn="Rooted Exposure"; unit.Tricks[2].Description="Los enemigos enraizados por su habilidad reciben {vulnerabilityPercent} % más daño mientras duren esas raíces.";
    unit.Tricks[2].Parameters=new AbilityParameter[] {new AbilityParameter{Key="vulnerabilityPercent",Value=25f}};
   }
   if(unit.Id=="drayven") {
    unit.PassiveAbility.Description="Cada {everyHits} ataques añade {damage} de daño y ralentiza {slowPercent} %.\nDuración: {duration} s."; unit.PassiveAbility.Parameters=new AbilityParameter[]{new AbilityParameter{Key="everyHits",Value=3f},new AbilityParameter{Key="damage",Value=3f},new AbilityParameter{Key="slowPercent",Value=25f},new AbilityParameter{Key="duration",Value=2f}};
    unit.BaseAbility.Name="Bombardeo de Marea"; unit.BaseAbility.NameEs="Bombardeo de Marea"; unit.BaseAbility.NameEn="Tidal Bombardment";
    unit.BaseAbility.Description="Lanza {targets} bolas de agua a enemigos distintos. Daño: {damage}. Ralentización: {slowPercent} %.\nDuración: {duration} s."; unit.BaseAbility.Parameters=new AbilityParameter[]{new AbilityParameter{Key="rechargePerTarget",Value=1f},new AbilityParameter{Key="damage",Value=7f},new AbilityParameter{Key="targets",Value=3f},new AbilityParameter{Key="range",Value=4f},new AbilityParameter{Key="slowPercent",Value=25f},new AbilityParameter{Key="duration",Value=4f}};
    unit.Tricks[0].Name="Lluvia de Bombas"; unit.Tricks[0].NameEs="Lluvia de Bombas"; unit.Tricks[0].NameEn="Bombardment";
    unit.Tricks[0].Description="Alcance: +{extraRange} casillas. Objetivos: +{extraTargets}."; unit.Tricks[0].Parameters=new AbilityParameter[]{new AbilityParameter{Key="extraRange",Value=1f},new AbilityParameter{Key="extraTargets",Value=3f}};
    unit.Tricks[1].Name="Bombas Detonantes"; unit.Tricks[1].NameEs="Bombas Detonantes"; unit.Tricks[1].NameEn="Bursting Bombs";
    unit.Tricks[1].Description="Las bombas explotan en {explosionWidth}×{explosionWidth}: {explosionDamage} de daño y la ralentización del súper."; unit.Tricks[1].Parameters=new AbilityParameter[]{new AbilityParameter{Key="explosionDamage",Value=3f},new AbilityParameter{Key="explosionWidth",Value=3f}};
    unit.Tricks[2].Name="Marea Ralentizadora"; unit.Tricks[2].NameEs="Marea Ralentizadora"; unit.Tricks[2].NameEn="Slowing Tide";
    unit.Tricks[2].Description="Ralentización del súper: +{extraSlowPercent} %. Duración: +{extraDuration} s."; unit.Tricks[2].Parameters=new AbilityParameter[]{new AbilityParameter{Key="extraSlowPercent",Value=20f},new AbilityParameter{Key="extraDuration",Value=2f}};
   }
   if(unit.Id=="korran") {
    unit.PassiveAbility.Description="Tras permanecer {stationarySeconds} s en la misma casilla, recibe {damageReductionPercent} % menos de daño hasta moverse."; unit.PassiveAbility.Parameters=new AbilityParameter[]{new AbilityParameter{Key="stationarySeconds",Value=5f},new AbilityParameter{Key="damageReductionPercent",Value=20f}};
    unit.BaseAbility.Name="Martillazo Sísmico"; unit.BaseAbility.NameEs="Martillazo Sísmico"; unit.BaseAbility.NameEn="Seismic Hammer";
    unit.BaseAbility.Description="Golpea el suelo: {damage} de daño, empuje de {pushCells} casillas y aturdimiento tras el empuje.\nAturdimiento: {stunDuration} s."; unit.BaseAbility.Parameters=new AbilityParameter[]{new AbilityParameter{Key="rechargePerTarget",Value=1f},new AbilityParameter{Key="damage",Value=15f},new AbilityParameter{Key="range",Value=1f},new AbilityParameter{Key="radius",Value=2f},new AbilityParameter{Key="pushCells",Value=1f},new AbilityParameter{Key="stunDuration",Value=2f}};
    unit.Tricks[0].Name="Golpe Devastador"; unit.Tricks[0].NameEs="Golpe Devastador"; unit.Tricks[0].NameEn="Crushing Blow";
    unit.Tricks[0].Description="Daño del súper: +{extraDamage}. Aturdimiento: +{extraStunDuration} s."; unit.Tricks[0].Parameters=new AbilityParameter[]{new AbilityParameter{Key="extraDamage",Value=10f},new AbilityParameter{Key="extraStunDuration",Value=0.5f}};
    unit.Tricks[1].Name="Fuerza Aislada"; unit.Tricks[1].NameEs="Fuerza Aislada"; unit.Tricks[1].NameEn="Lone Strength";
    unit.Tricks[1].Description="Si el objetivo no tiene aliados a {isolationRadius} casillas, daño básico +{basicBonusDamage} y daño de habilidad +{superBonusDamage}."; unit.Tricks[1].Parameters=new AbilityParameter[]{new AbilityParameter{Key="isolationRadius",Value=1f},new AbilityParameter{Key="basicBonusDamage",Value=3f},new AbilityParameter{Key="superBonusDamage",Value=6f}};
    unit.Tricks[2].Name="Vitalidad Triunfante"; unit.Tricks[2].NameEs="Vitalidad Triunfante"; unit.Tricks[2].NameEn="Victorious Vigor";
    unit.Tricks[2].Description="Alarde: obtiene vida máxima y curación por baja según el conjunto de efectos de este Trick. La vida máxima persiste entre rondas."; unit.Tricks[2].Parameters=new AbilityParameter[]{};
    unit.Effects=new CharacterEffectProfiles{Alarde=new[]{new CompositeEffectProfile{Enabled=true,RequiredTrick=2,Trigger=EffectTrigger.Kills,Every=1,
        Payloads=new[]{new EffectPayload{Effect=RuleEffectId.MaxHealthAdd,Amount=5,SecondaryAmount=5,Target=EffectTarget.Self,DurationSeconds=0,PersistBetweenRounds=true}}}}};
   }
   if(unit.Id=="serya") {unit.BasicBurnDamage=2;unit.BasicBurnDuration=3;
    unit.PassiveAbility=null;
    unit.BaseAbility.Name="Llama Compartida"; unit.BaseAbility.NameEs="Llama Compartida"; unit.BaseAbility.NameEn="Shared Flame";
    unit.BaseAbility.Description="Sus aliados y ella añaden quemaduras acumulables a sus ataques: {burnDamage} de daño por segundo.\nQuemadura: {burnDuration} s.\nDuración de la mejora: {duration} s."; unit.BaseAbility.Parameters=new AbilityParameter[]{new AbilityParameter{Key="duration",Value=5f},new AbilityParameter{Key="radius",Value=2f},new AbilityParameter{Key="burnDamage",Value=1f},new AbilityParameter{Key="burnDuration",Value=3f}};
    unit.BaseAbility.Area=new AbilityAreaDefinition{Shape=AbilityAreaShape.Square,SquareSize=5,IncludeCenter=true};
    unit.Tricks[0].Name="Fuego Propagado"; unit.Tricks[0].NameEs="Fuego Propagado"; unit.Tricks[0].NameEn="Spreading Flame";
    unit.Tricks[0].Description="Sus quemaduras y las de sus aliados se propagan a {propagationTargets} rivales en {propagationWidth}×{propagationWidth}, uno cada {propagationInterval} s."; unit.Tricks[0].Parameters=new AbilityParameter[]{new AbilityParameter{Key="propagationWidth",Value=3f},new AbilityParameter{Key="propagationTargets",Value=2f},new AbilityParameter{Key="propagationInterval",Value=0.5f}};
    unit.Tricks[1].Name="Furia Ígnea"; unit.Tricks[1].NameEs="Furia Ígnea"; unit.Tricks[1].NameEn="Ember Fury";
    unit.Tricks[1].Description="Gana {attackSpeedPerBurningEnemy} % de velocidad de ataque por enemigo quemado."; unit.Tricks[1].Parameters=new AbilityParameter[]{new AbilityParameter{Key="attackSpeedPerBurningEnemy",Value=5f}};
    unit.Tricks[2].Name="Vitalidad en Llamas"; unit.Tricks[2].NameEs="Vitalidad en Llamas"; unit.Tricks[2].NameEn="Burning Vitality";
    unit.Tricks[2].Description="Se cura {healPerBurningEnemy} de vida por segundo por enemigo quemado."; unit.Tricks[2].Parameters=new AbilityParameter[]{new AbilityParameter{Key="healPerBurningEnemy",Value=5f}};
   }
   if(unit.Id=="canonero-del-orvek") {unit.PassiveAbility=null;unit.DisplayName="Branko";unit.MaxHealth=50;unit.Damage=6;unit.AttackInterval=1.5f;unit.AttackWindup=1f;unit.AttackRange=4;unit.MoveInterval=1.2f;unit.IQSpeed=4;unit.Formation=(FormationPreference)1;
    unit.BaseAbility.Name="Cohete de Orvek"; unit.BaseAbility.NameEs="Cohete de Orvek"; unit.BaseAbility.NameEn="Orvek Rocket"; unit.BaseAbility.Description="Lanza un cohete al enemigo más cercano. Explota en {width}×{width}: {damage} de daño.";
    unit.BaseAbility.Parameters=new AbilityParameter[]{new AbilityParameter{Key="damage",Value=15f},new AbilityParameter{Key="range",Value=8f},new AbilityParameter{Key="width",Value=3f},new AbilityParameter{Key="rechargePerTarget",Value=1f}};
    unit.Tricks[0].Name="Cohetes Múltiples"; unit.Tricks[0].NameEs="Cohetes Múltiples"; unit.Tricks[0].NameEn="Multi-Rocket Strike"; unit.Tricks[0].Description="Lanza {extraProjectiles} cohetes adicionales a enemigos distintos: los dos más cercanos y el más lejano. Las explosiones del mismo lanzamiento no suman daño sobre un rival.";
    unit.Tricks[0].Parameters=new AbilityParameter[]{new AbilityParameter{Key="extraProjectiles",Value=2f}};
    unit.Tricks[1].Name="Suelo Abrasador"; unit.Tricks[1].NameEs="Suelo Abrasador"; unit.Tricks[1].NameEn="Scorched Ground"; unit.Tricks[1].Description="Las explosiones dejan suelo abrasador: {damagePerPulse} de daño cada {pulseInterval} s.\nDuración: {duration} s.";
    unit.Tricks[1].Parameters=new AbilityParameter[]{new AbilityParameter{Key="damagePerPulse",Value=3f},new AbilityParameter{Key="duration",Value=3f},new AbilityParameter{Key="pulseInterval",Value=1f}};
    unit.Tricks[2].Name="Impacto Diamante"; unit.Tricks[2].NameEs="Impacto Diamante"; unit.Tricks[2].NameEn="Diamond Impact"; unit.Tricks[2].Description="Área de explosión: rombo de radio {radius}.";
    unit.Tricks[2].Parameters=new AbilityParameter[]{new AbilityParameter{Key="radius",Value=4f}};
   }
   if(unit.Id=="golem-tectonico") {unit.PassiveAbility=null;unit.DisplayName="Tergon";unit.MaxHealth=110;unit.Damage=4;unit.AttackInterval=2f;unit.AttackWindup=1.6f;unit.AttackRange=1;unit.MoveInterval=1.6f;unit.IQSpeed=2;unit.Formation=(FormationPreference)0;
    unit.BasicStunDuration=.5f;
    unit.BaseAbility.Name="Golpe Tectónico"; unit.BaseAbility.NameEs="Golpe Tectónico"; unit.BaseAbility.NameEn="Tectonic Slam"; unit.BaseAbility.Description="Golpea el suelo en {width}×{width}: {damage} de daño y aturdimiento.\nAturdimiento: {stunDuration} s.";
    unit.BaseAbility.Parameters=new AbilityParameter[]{new AbilityParameter{Key="damage",Value=5f},new AbilityParameter{Key="width",Value=3f},new AbilityParameter{Key="range",Value=1f},new AbilityParameter{Key="stunDuration",Value=2f},new AbilityParameter{Key="rechargePerTarget",Value=1f}};
    unit.Tricks[0].Name="Aturdimiento Sísmico"; unit.Tricks[0].NameEs="Aturdimiento Sísmico"; unit.Tricks[0].NameEn="Seismic Stun"; unit.Tricks[0].Description="Aturdimiento del súper: +{extraStunDuration} s.";
    unit.Tricks[0].Parameters=new AbilityParameter[]{new AbilityParameter{Key="extraStunDuration",Value=2f}};
    unit.Tricks[1].Name="Impacto Diamante"; unit.Tricks[1].NameEs="Impacto Diamante"; unit.Tricks[1].NameEn="Diamond Quake"; unit.Tricks[1].Description="Área del súper: rombo de radio {radius}.";
    unit.Tricks[1].Parameters=new AbilityParameter[]{new AbilityParameter{Key="radius",Value=5f}};
    unit.Tricks[2].Name="Recarga de Combate"; unit.Tricks[2].NameEs="Recarga de Combate"; unit.Tricks[2].NameEn="Combat Charge"; unit.Tricks[2].Description="Al recibir daño gana {energyOnReceivedHit} de energía adicional.";
    unit.Tricks[2].Parameters=new AbilityParameter[]{new AbilityParameter{Key="energyOnReceivedHit",Value=3f}};
   }
   if(unit.Id=="zephalontropo") {unit.PassiveAbility=null;unit.DisplayName="Zeph";unit.MaxHealth=40;unit.Damage=4;unit.AttackInterval=0.95f;unit.AttackWindup=0.4f;unit.AttackRange=4;unit.MoveInterval=1f;unit.IQSpeed=6;unit.Formation=(FormationPreference)2;
    unit.BaseAbility.Name="Aire Comprimido"; unit.BaseAbility.NameEs="Aire Comprimido"; unit.BaseAbility.NameEn="Compressed Air"; unit.BaseAbility.Description="Lanza aire comprimido: {damage} de daño y empuje de {pushCells} casillas. Alcance: {range} casillas.";
    unit.BaseAbility.Parameters=new AbilityParameter[]{new AbilityParameter{Key="damage",Value=12f},new AbilityParameter{Key="range",Value=7f},new AbilityParameter{Key="pushCells",Value=2f},new AbilityParameter{Key="rechargePerTarget",Value=2f}};
    unit.Tricks[0].Name="Ráfaga de Viento"; unit.Tricks[0].NameEs="Ráfaga de Viento"; unit.Tricks[0].NameEn="Wind Burst"; unit.Tricks[0].Description="El súper inflige su daño en {width}×{width}. Sólo empuja al objetivo directo.";
    unit.Tricks[0].Parameters=new AbilityParameter[]{new AbilityParameter{Key="width",Value=3f}};
    unit.Tricks[1].Name="Doble Descarga"; unit.Tricks[1].NameEs="Doble Descarga"; unit.Tricks[1].NameEn="Double Blast"; unit.Tricks[1].Description="Súper: +{extraProjectiles} proyectil al siguiente enemigo más cercano. Cada proyectil tiene un objetivo distinto.";
    unit.Tricks[1].Parameters=new AbilityParameter[]{new AbilityParameter{Key="extraProjectiles",Value=1f}};
    unit.Tricks[2].Name="Rompeescudos"; unit.Tricks[2].NameEs="Rompeescudos"; unit.Tricks[2].NameEn="Shieldbreaker"; unit.Tricks[2].Description="Daño contra escudos: básicos +{basicShieldPercent} %; súper +{superShieldPercent} %.";
    unit.Tricks[2].Parameters=new AbilityParameter[]{new AbilityParameter{Key="basicShieldPercent",Value=50f},new AbilityParameter{Key="superShieldPercent",Value=100f}};
   }
  }
 }
}
