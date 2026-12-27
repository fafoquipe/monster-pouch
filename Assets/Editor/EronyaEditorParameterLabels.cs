using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;

// Editor presentation only. Serialized effect keys and combat magnitudes are unchanged.
public static class EronyaEditorParameterLabels
{
    static readonly Dictionary<string,string[]> Labels=new Dictionary<string,string[]>(StringComparer.Ordinal) {
        {"activeEnergyPerSecond",new[]{"Energy per second while active","Energía por segundo mientras está activo"}},
        {"attackSpeedPerBurningEnemy",new[]{"Attack speed per burning enemy (%)","Velocidad de ataque por enemigo quemándose (%)"}},
        {"attacksRequired",new[]{"Required attacks","Ataques necesarios"}},
        {"basicBonusDamage",new[]{"Bonus basic damage","Daño básico adicional"}},
        {"basicShieldPercent",new[]{"Shield against basic attacks (%)","Escudo contra ataques básicos (%)"}},
        {"damagePerPulse",new[]{"Damage per pulse","Daño por pulso"}},
        {"energyOnHeal",new[]{"Energy when healed","Energía al recibir curación"}},
        {"energyOnReceivedHit",new[]{"Energy per received hit","Energía por impacto recibido"}},
        {"energyOnStun",new[]{"Energy when stunned","Energía al recibir aturdimiento"}},
        {"energyPerImpact",new[]{"Energy per impact","Energía por impacto"}},
        {"entryDuration",new[]{"Entry duration (s)","Duración de entrada (s)"}},
        {"exitDuration",new[]{"Exit duration (s)","Duración de salida (s)"}},
        {"explosionDamage",new[]{"Explosion damage","Daño de explosión"}},
        {"explosionWidth",new[]{"Explosion width (tiles)","Anchura de explosión (casillas)"}},
        {"extraDamage",new[]{"Additional damage","Daño adicional"}},
        {"extraProjectiles",new[]{"Additional projectiles","Proyectiles adicionales"}},
        {"extraPropagationTargets",new[]{"Additional propagation targets","Objetivos adicionales de propagación"}},
        {"extraPropagationWidth",new[]{"Additional propagation width (tiles)","Anchura adicional de propagación (casillas)"}},
        {"extraRange",new[]{"Additional range (tiles)","Alcance adicional (casillas)"}},
        {"extraRootDuration",new[]{"Additional immobilization (s)","Inmovilización adicional (s)"}},
        {"extraSlowPercent",new[]{"Additional slow (%)","Ralentización adicional (%)"}},
        {"extraStunDuration",new[]{"Additional stun (s)","Aturdimiento adicional (s)"}},
        {"extraTargets",new[]{"Additional targets","Objetivos adicionales"}},
        {"healPerBurningEnemy",new[]{"Healing per burning enemy","Curación por enemigo quemándose"}},
        {"isolationRadius",new[]{"Isolation radius (tiles)","Radio de aislamiento (casillas)"}},
        {"maxTrees",new[]{"Maximum trees","Árboles máximos"}},
        {"propagationInterval",new[]{"Propagation interval (s)","Intervalo de propagación (s)"}},
        {"propagationTargets",new[]{"Propagation targets","Objetivos de propagación"}},
        {"propagationWidth",new[]{"Propagation width (tiles)","Anchura de propagación (casillas)"}},
        {"pulseInterval",new[]{"Pulse interval (s)","Intervalo de pulsos (s)"}},
        {"rechargePerTarget",new[]{"Self-recharge per affected target","Autorrecarga por objetivo afectado"}},
        {"superBonusDamage",new[]{"Bonus super damage","Daño adicional del súper"}},
        {"superShieldPercent",new[]{"Shield against supers (%)","Escudo contra súpers (%)"}},
        {"vulnerabilityPercent",new[]{"Additional incoming damage (%)","Daño recibido adicional (%)"}},
            {"shieldBonusDamage",new[]{"Bonus damage against shields","Daño extra contra escudos"}},
            {"castDuration",new[]{"Preparation / release (s)","Preparación / lanzamiento (s)"}},
            {"holdDuration",new[]{"Impact pose (s)","Pose de impacto (s)"}},
            {"recoveryDuration",new[]{"Return to idle (s)","Regreso a reposo (s)"}},
            {"allyHeal",new[]{"Ally healing","Cura a aliados"}},
            {"allyShield",new[]{"Allied shield health","Vida del escudo aliado"}},
            {"antiHealPercent",new[]{"Healing reduction (%)","Reducción de cura (%)"}},
            {"armor",new[]{"Armor","Armadura"}},
            {"armorPenetration",new[]{"Armor penetration (%)","Penetración de armadura (%)"}},
            {"armorReduction",new[]{"Armor reduction","Reducción de armadura"}},
            {"attackSpeed",new[]{"Bonus attack speed (%)","Velocidad de ataque adicional (%)"}},
            {"attackSpeedPercent",new[]{"Bonus attack speed (%)","Velocidad de ataque adicional (%)"}},
            {"bonusDamage",new[]{"Additional damage","Daño adicional"}},
            {"breakDamage",new[]{"Damage when shield breaks","Daño al romperse el escudo"}},
            {"burnDamage",new[]{"Burn damage per second","Daño de quemadura por segundo"}},
            {"burnDuration",new[]{"Burn duration (s)","Duración de quemadura (s)"}},
            {"damage",new[]{"Damage","Daño"}},
            {"damagePerHit",new[]{"Damage per hit","Daño por impacto"}},
            {"damagePerSecond",new[]{"Damage per second","Daño por segundo"}},
            {"damageReductionPercent",new[]{"Damage reduction (%)","Reducción de daño (%)"}},
            {"distance",new[]{"Distance (tiles)","Distancia (casillas)"}},
            {"duration",new[]{"Duration (s)","Duración (s)"}},
            {"everyAttacks",new[]{"Every N basic attacks","Cada N ataques básicos"}},
            {"everyHits",new[]{"Every N basic hits","Cada N impactos básicos"}},
            {"heal",new[]{"Healing","Cura"}},
            {"healPerSecond",new[]{"Healing per second","Cura por segundo"}},
            {"healingReduction",new[]{"Healing reduction (%)","Reducción de cura (%)"}},
            {"maxTriggers",new[]{"Activations per round (0 unlimited)","Activaciones por ronda (0 ilimitadas)"}},{"bonusToAllies",new[]{"Damage bonus to affected allies (0 self only)","Bono de daño a aliados afectados (0 sólo Selora)"}},{"healthThreshold",new[]{"Health threshold (%)","Umbral de vida (%)"}},
            {"healthThresholdPercent",new[]{"Health threshold (%)","Umbral de vida (%)"}},
            {"hitCount",new[]{"Hit count","Cantidad de impactos"}},
            {"nearbyRange",new[]{"Nearby enemy range (tiles)","Alcance de enemigos cercanos (casillas)"}},
            {"burstInterval",new[]{"Time between burst hits (s)","Intervalo entre impactos de ráfaga (s)"}},
            {"mirrorPercent",new[]{"Mirror reflection (%)","Reflejación espejo (%)"}},
            {"superEnergy",new[]{"Energy per reflected impact","Energía por impacto reflejado"}},
            {"triggerDelay",new[]{"Mine trigger delay (s)","Retraso de activación de mina (s)"}},
            {"length",new[]{"Length (tiles)","Longitud (casillas)"}},
            {"limitPerRound",new[]{"Maximum per round","Máximo por ronda"}},
            {"magicEvery",new[]{"Received attacks per block","Ataques recibidos por anulación"}},
            {"mana",new[]{"Energy","Energía"}},
            {"manaDrain",new[]{"Energy drained","Energía drenada"}},
            {"manaPerCastCap",new[]{"Energy limit per use","Límite de energía por uso"}},
            {"manaPerThreshold",new[]{"Energy gained","Energía ganada"}},
            {"maxActivations",new[]{"Maximum activations per round","Activaciones máximas por ronda"}},
            {"physicalEvery",new[]{"Received attacks per block","Ataques recibidos por anulación"}},
            {"poisonDamage",new[]{"Poison damage per second","Daño de veneno por segundo"}},
            {"poisonDuration",new[]{"Poison duration (s)","Duración de veneno (s)"}},
            {"primaryAttackSpeed",new[]{"Primary target attack speed bonus (%)","Velocidad de ataque del objetivo principal (%)"}},
            {"pushTravelSeconds",new[]{"Push flight time (s; 0.1 s steps; 0 = instant)","Tiempo de vuelo del empuje (s; pasos de 0,1 s; 0 = instantáneo)"}},
            {"pushCells",new[]{"Push distance (tiles)","Empuje (casillas)"}},
            {"radius",new[]{"Radius (tiles)","Radio (casillas)"}},
            {"range",new[]{"Range (tiles)","Alcance (casillas)"}},
            {"receivedDamageThreshold",new[]{"Damage needed to gain energy","Daño para ganar energía"}},
            {"reduction",new[]{"Damage reduction (%)","Reducción de daño (%)"}},
            {"regen",new[]{"Regeneration per second","Regeneración por segundo"}},
            {"rootDuration",new[]{"Immobilization duration (s)","Duración de inmovilización (s)"}},
            {"secondaryAttackSpeed",new[]{"Other allies attack speed bonus (%)","Velocidad de ataque de los demás aliados (%)"}},
            {"secondaryDamage",new[]{"Damage to other targets","Daño a los demás objetivos"}},
            {"selfShield",new[]{"Own shield health","Vida del escudo propio"}},
            {"shield",new[]{"Shield health","Vida del escudo"}},
            {"slow",new[]{"Slow (%)","Ralentización (%)"}},
            {"slowPercent",new[]{"Slow (%)","Ralentización (%)"}},
            {"speedPercent",new[]{"Bonus attack speed (%)","Velocidad de ataque adicional (%)"}},
            {"startingMana",new[]{"Starting energy","Energía inicial"}},
            {"stationaryDuration",new[]{"Time without moving (s)","Tiempo sin moverse (s)"}},
            {"stationarySeconds",new[]{"Time without moving (s)","Tiempo sin moverse (s)"}},
            {"stunDuration",new[]{"Stun duration (s)","Duración de aturdimiento (s)"}},
            {"targetCount",new[]{"Target count","Cantidad de objetivos"}},
            {"tauntDuration",new[]{"Taunt duration (s)","Duración de provocación (s)"}},
            {"thresholdPercent",new[]{"Health threshold (%)","Umbral de vida (%)"}},
            {"width",new[]{"Width (tiles)","Anchura (casillas)"}},
            {"waveSpeed",new[]{"Wave speed (tiles/s)","Velocidad de la ola (casillas/s)"}},
    };
    // Same fractional units as the existing {key:percent} descriptions.
    static readonly HashSet<string> Fractions=new HashSet<string>(StringComparer.Ordinal) {
            "alboguera-compas-ascendente:attackSpeed",
            "alboguera-tempo-vivo:primaryAttackSpeed",
            "alboguera-tempo-vivo:secondaryAttackSpeed",
            "alveyr-escudo-de-los-vientos:reduction",
            "alveyr-paso-de-nube:attackSpeed",
            "alveyr-viento-disciplinado:healthThreshold",
            "alveyr-viento-disciplinado:reduction",
            "palista-aire-cortante:slow",
            "palista-paso-ligero:attackSpeed",
            "zephalontropo-camara-de-precision:armorPenetration",
            "zephalontropo-presion-calibrada:armorPenetration",
    };
    public static string Label(string effect,string key,bool spanish)
    {
        if(effect=="miko-canopy-grip")
            switch(key)
            {
                case "jumpDuration": return spanish?"Tiempo de vuelo del salto (s)":"Jump flight time (s)";
                case "dismountDuration": return spanish?"Tiempo de bajada (s)":"Dismount time (s)";
                case "chainInterval": return spanish?"Intervalo entre saltos (s)":"Time between jumps (s)";
                case "chainRange": return spanish?"Alcance entre enemigos (casillas)":"Range between enemies (tiles)";
            }
        if(effect=="miko-long-vines"&&key=="chainRange")return spanish?"Alcance mejorado (casillas)":"Upgraded range (tiles)";
        if(effect=="miko-branch-rhythm"&&key=="damagePerJump")return spanish?"Daño adicional por salto":"Bonus damage per jump";
        if(effect=="miko-branch-rhythm"&&key=="maxBonus")return spanish?"Bonificación máxima":"Maximum bonus";
        if(effect=="veldor-rooting-seeds"&&key=="rows")return spanish?"Alcance de búsqueda frontal (casillas)":"Forward search reach (tiles)";
        if(effect=="veldor-rooting-seeds"&&key=="width")return spanish?"Anchura de carriles frontales (casillas)":"Forward lane width (tiles)";
        if(effect=="veldor-broad-sowing"&&key=="extraColumns")return spanish?"Columnas adicionales":"Additional columns";
        if((effect=="veldor-rooting-seeds"||effect=="veldor-broad-sowing")&&key=="seedLimit")return spanish?"Límite de semillas activas (0 = sin límite)":"Active seed limit (0 = unlimited)";
        if(effect=="alveyr-paso-de-nube")
        {
            if(key=="energyPerImpact")return spanish?"Energía recibida por impacto":"Energy received per impact";
            if(key=="manaPerCastCap")return spanish?"Energía máxima por lanzamiento":"Maximum energy per cast";
        }
        if(effect=="la-minera-veta-expuesta")
        {
            if(key=="entryDuration")return spanish?"Tiempo para enterrarse (s)":"Burrow entry time (s)";
            if(key=="exitDuration")return spanish?"Tiempo para emerger (s)":"Burrow exit time (s)";
            if(key=="burrowDepth")return spanish?"Profundidad visual (casillas)":"Visual depth (tiles)";
            if(key=="dustSize")return spanish?"Tamaño de las partículas de tierra":"Earth particle size";
            if(key=="dustCount")return spanish?"Cantidad de partículas de tierra":"Earth particle count";
        }
        if(effect=="la-minera-recuperacion-de-veta"&&key=="healPerSecond")return spanish?"Vida por entrada":"Health per entry";
        if(effect=="la-minera-derrumbe"&&key=="attacksRequired")return spanish?"Ataques antes del golpe potenciado":"Attacks before empowered hit";
        if(key=="maxStacks")return spanish?"Acumulaciones máximas":"Maximum stacks";
        if(key=="tickInterval")return spanish?"Intervalo entre pulsos (s)":"Tick interval (s)";
        if(key=="refreshOnHit")return spanish?"Renovar al golpear (0=no, 1=sí)":"Refresh on hit (0=no, 1=yes)";
        if(key=="boostDuration")return spanish?"Duración del impulso (s)":"Boost duration (s)";
        if(key=="visualSize")return spanish?"Tamaño visual":"Visual size";
        if(key=="onBreak")return spanish?"Activar al romperse (0=no, 1=sí)":"Trigger on break (0=no, 1=yes)";
        if(key=="onExpire")return spanish?"Activar al expirar (0=no, 1=sí)":"Trigger on expiry (0=no, 1=yes)";
        if(effect=="dagata-entrada-entre-humo")
            switch(key)
            {
                case "castDuration":return spanish?"Preparación del salto (s)":"Jump preparation (s)";
                case "travelDuration":return spanish?"Desplazamiento / vuelo (s)":"Travel / flight (s)";
                case "holdDuration":return spanish?"Pose de llegada (s)":"Landing pose (s)";
                case "recoveryDuration":return spanish?"Recuperación hasta reposo (s)":"Recovery to idle (s)";
                case "airborneProtection":return spanish?"Protección e indetectabilidad en el aire":"Protected and untargetable in the air";
                case "landingBonusDamage":return spanish?"Daño adicional del primer golpe al aterrizar":"First-hit bonus after landing";
                case "jumpHeight":return spanish?"Altura del salto (casillas)":"Jump height (tiles)";
            }
        if(effect=="la-minera-tunel-subterraneo"&&key=="initialStepSeconds")return spanish?"Velocidad del flash inicial (s/casilla)":"Opening flash speed (s/tile)";
        if(effect=="la-minera-tunel-subterraneo"&&key=="distance")return spanish?"Casillas del avance inicial":"Opening advance (tiles)";
        return effect=="la-minera-tunel-subterraneo"&&key=="duration"?(spanish?"Duración antigua (sin efecto)":"Legacy duration (unused)"):
            EronyaAbilityParameters.Knows(effect)&&Labels.TryGetValue(key,out var pair)?pair[spanish?1:0]:null;
    }
    public static string CommonLabel(string key,bool spanish)=>Labels.TryGetValue(key,out var pair)?pair[spanish?1:0]:null;
    public static bool IsFraction(string effect,string key)=>Fractions.Contains(effect+":"+key);
    public static float EditorValue(string effect,string key,float stored,UnitDefinition owner)
    {
        float value=AbilityBalance.ParameterEditorValue(effect,key,stored,owner);
        return IsFraction(effect,key)?value*100:value;
    }
    public static float StoredValue(string effect,string key,float edited,UnitDefinition owner)
        =>AbilityBalance.ParameterStoredValue(effect,key,IsFraction(effect,key)?edited/100:edited,owner);
}
