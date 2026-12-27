using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;

public static class BalanceText
{
    public static bool Spanish=>EditorPrefs.GetBool("MonsterPouch.Balance.Spanish",false);
    public static string L(string en,string es)=>Spanish?es:en;
    public static void Language()
    {
        int choice=EditorGUILayout.Popup("Language / Idioma",Spanish?1:0,new[]{"English","Español"});
        if((choice==1)!=Spanish){EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",choice==1);UnityEditorInternal.InternalEditorUtility.RepaintAllViews();}
    }
    // Explicit units and first-hit timing replace serialized variable names.
    static readonly Dictionary<string,string[]> labels=new Dictionary<string,string[]> {
        {"DisplayName",new[]{"Display name","Nombre"}},{"IsMonster",new[]{"Hero slot","Puesto de héroe"}},
        {"MaxHealth",new[]{"Health","Vida"}},{"MoveInterval",new[]{"Movement interval (s/tile)","Intervalo de movimiento (s/casilla)"}},
        {"IQSpeed",new[]{"IQ / reaction","IQ / reacción"}},{"BaseCost",new[]{"Cost (Moonkens)","Coste (Moonkens)"}},
        {"TargetPolicy",new[]{"Target selection","Selección de objetivo"}},{"Formation",new[]{"Formation","Formación"}},
        {"EnergyMax",new[]{"Energy bar capacity","Capacidad de energía"}},{"EnergyPerAttack",new[]{"Energy per basic attack","Energía por ataque básico"}},
        {"EnergyOnDamage",new[]{"Energy on damage taken","Energía al recibir daño"}},{"EnergyPerSecond",new[]{"Energy per second","Energía por segundo"}},
        {"RevivesPerCombat",new[]{"Revivals per combat","Resurrecciones por combate"}},{"ReviveHealthFraction",new[]{"Revival health (0–1)","Vida al resucitar (0–1)"}},
        {"ReviveDelay",new[]{"Revival delay (s)","Demora de resurrección (s)"}},{"MaxLivingSummons",new[]{"Living Dummy limit","Límite de Dummys vivos"}},
        {"SummonHealth",new[]{"Dummy health","Vida del Dummy"}},{"SummonDamage",new[]{"Dummy damage","Daño del Dummy"}},
        {"SummonAttackInterval",new[]{"Dummy attack interval (s)","Intervalo de ataque del Dummy (s)"}},{"SummonMoveInterval",new[]{"Dummy movement interval (s)","Intervalo de movimiento del Dummy (s)"}},
        {"Piercing",new[]{"Piercing notes","Notas perforantes"}},{"AllyHeal",new[]{"Ally healing","Curación a aliados"}},{"TravelRange",new[]{"Note travel (tiles)","Recorrido de nota (casillas)"}},{"Width",new[]{"Note width (tiles)","Anchura de nota (casillas)"}},{"EnergyDrain",new[]{"Energy drained per basic","Energía disipada por básico"}},{"DisarmDuration",new[]{"Disarm duration (s)","Duración de desarmar (s)"}},{"Kind",new[]{"Attack type","Tipo de ataque"}},{"Damage",new[]{"Damage","Daño"}},{"Range",new[]{"Range (tiles)","Alcance (casillas)"}},
        {"Interval",new[]{"Attack interval (s)","Intervalo de ataque (s)"}},{"Windup",new[]{"Time to first attack (s)","Tiempo hasta el primer ataque (s)"}},
        {"Hold",new[]{"Impact pose (s)","Pose de impacto (s)"}},{"Recovery",new[]{"Return to idle (s)","Regreso a reposo (s)"}},
        {"ProjectileSpeed",new[]{"Projectile speed (tiles/s)","Velocidad del proyectil (casillas/s)"}},
        {"Cost",new[]{"Cost (Moonkens)","Coste (Moonkens)"}},{"HealthBonus",new[]{"Bonus health","Vida adicional"}},
        {"DamageBonus",new[]{"Bonus damage","Daño adicional"}},{"AttackIntervalMultiplier",new[]{"Attack interval multiplier","Multiplicador del intervalo"}},
        {"RangeBonus",new[]{"Bonus range (tiles)","Alcance adicional (casillas)"}},{"Armor",new[]{"Armor","Armadura"}},
        {"HealOnHit",new[]{"Healing per hit","Cura por golpe"}},{"BonusEveryHits",new[]{"Bonus every N hits","Bonus cada N golpes"}},
        {"BonusDamage",new[]{"Bonus hit damage","Daño del golpe adicional"}},{"Icon",new[]{"Icon","Icono"}},
        {"Effect",new[]{"Effect prefab","Prefab del efecto"}},{"Sound",new[]{"Sound","Sonido"}},{"Portrait",new[]{"Portrait","Retrato"}},
        {"Card",new[]{"Card artwork","Arte de la ficha"}},{"Prefab",new[]{"Character prefab","Prefab del personaje"}},
        {"Visuals",new[]{"Animations and visuals","Animaciones y aspecto"}}
    };
    public static string Field(string key)=>labels.TryGetValue(key,out var p)?L(p[0],p[1]):BalanceEditorLabels.Field(key,Spanish);
    public static void Property(SerializedProperty p,string key)
    {
        if(p==null)return;
        if(key=="Visuals"){CharacterEditorVisualLabels.Draw(p);return;}
        BalanceEditorLabels.Draw(p,Field(key));
    }
    static readonly Dictionary<string,string[]> parameters=new Dictionary<string,string[]> {
        {"activationDelay",new[]{"Activate Flash at (s)","Activar Flash a los (s)"}},
        {"angleDegrees",new[]{"Spread angle (degrees)","Ángulo de dispersión (grados)"}},
        {"reviveDelay",new[]{"Revival delay (s)","Demora de resurrección (s)"}},
        {"openingDelay",new[]{"Opening delay (s)","Demora inicial (s)"}},
        {"reflectPercent",new[]{"Reflected damage (%)","Daño reflejado (%)"}},
        {"missingHealthPercent",new[]{"Missing health restored (%)","Vida faltante recuperada (%)"}},
        {"energyPerAlly",new[]{"Energy per affected ally","Energía por aliado afectado"}},
        {"maxClones",new[]{"Maximum clones","Clones máximos"}},
        {"trickEfficiency",new[]{"Shared Trick effectiveness (%)","Eficacia del Truco compartido (%)"}},
        {"cloneRevives",new[]{"Revivals per clone","Resurrecciones por clon"}},
        {"cloneBouncePercent",new[]{"Clone bounce damage (%)","Daño de rebote del clon (%)"}},
        {"revives",new[]{"Revivals","Resurrecciones"}},
        {"energyPerTarget",new[]{"Energy per affected target","Energía por objetivo afectado"}},
        {"moveSpeed",new[]{"Movement speed bonus (%)","Velocidad de movimiento adicional (%)"}},
        {"tauntGroundDuration",new[]{"Ground taunt duration (s)","Duración de provocación en el suelo (s)"}},
        {"absorbPercent",new[]{"Damage absorbed (%)","Daño absorbido (%)"}},
        {"seedDuration",new[]{"Seed duration (s)","Duración de semilla (s)"}},
        {"projectiles",new[]{"Projectiles","Proyectiles"}},
        {"push",new[]{"Push distance (tiles)","Distancia de empuje (casillas)"}},
        {"extraLength",new[]{"Additional length (tiles)","Longitud adicional (casillas)"}},
        {"extraRight",new[]{"Additional right-side reach (tiles)","Alcance adicional a la derecha (casillas)"}},
        {"strikes",new[]{"Strikes","Golpes"}},
        {"strikeInterval",new[]{"Time between strikes (s)","Intervalo entre golpes (s)"}},
        {"extraStrikes",new[]{"Additional strikes","Golpes adicionales"}},
        {"shieldDamagePercent",new[]{"Bonus damage against shields (%)","Daño adicional contra escudos (%)"}},
        {"energyPerEnemy",new[]{"Energy per affected enemy","Energía por enemigo afectado"}},
        {"sideCells",new[]{"Side tiles","Casillas laterales"}},
        {"healPerEnemy",new[]{"Healing per affected enemy","Curación por enemigo afectado"}},
        {"widthBonus",new[]{"Additional width (tiles)","Anchura adicional (casillas)"}},
        {"targetBonus",new[]{"Additional targets","Objetivos adicionales"}},
        {"chargeSpeed",new[]{"Charge speed (tiles/s)","Velocidad de embestida (casillas/s)"}},
        {"energyRefund",new[]{"Energy refunded","Energía devuelta"}},
        {"stunEnergy",new[]{"Energy while stunned","Energía durante el aturdimiento"}},
        {"maxTrees",new[]{"Maximum trees","Árboles máximos"}},
        {"basicDepth",new[]{"Basic arm depth (tiles)","Profundidad de los brazos del básico (casillas)"}},
        {"additionalBarrels",new[]{"Extra barrels","Barriles adicionales"}},
        {"additionalSummons",new[]{"Extra dolls","Muñecos adicionales"}},
        {"maxSummons",new[]{"Maximum living summons","Máximo de invocaciones vivas"}},
        {"maxStacks",new[]{"Maximum stacks","Acumulaciones máximas"}},
        {"attackInterval",new[]{"Attack interval (s)","Intervalo de ataque (s)"}},
        {"firstAttack",new[]{"First attack preparation (s)","Preparación del primer ataque (s)"}},
        {"moveInterval",new[]{"Movement interval (s/tile)","Intervalo de movimiento (s/casilla)"}},
        {"iq",new[]{"Reaction IQ","IQ de reacción"}},
        {"recharge",new[]{"Super self-recharge","Autorecarga del súper"}},

        {"basicWidth",new[]{"Basic area width (tiles)","Anchura del área básica (casillas)"}},
        {"intervalReduction",new[]{"Interval reduction (s)","Reducción del intervalo (s)"}},{"energyDrain",new[]{"Energy drained","Energía disipada"}},{"duration",new[]{"Duration (s)","Duración (s)"}},{"damage",new[]{"Damage","Daño"}},{"damageOverride",new[]{"Ability damage","Daño de habilidad"}},
        {"multiplier",new[]{"Damage (× basic attack)","Daño (× ataque básico)"}},{"bounceDamageMultiplier",new[]{"Bounce damage (× hit)","Daño de rebote (× golpe)"}},
        {"damagePercent",new[]{"Bonus damage (%)","Daño adicional (%)"}},{"bonusPercent",new[]{"Bonus (%)","Bonus (%)"}},
        {"speedPercent",new[]{"Bonus speed (%)","Velocidad adicional (%)"}},{"weaknessPercent",new[]{"Additional damage taken (%)","Daño recibido adicional (%)"}},
        {"extraDuration",new[]{"Additional duration (s)","Duración adicional (s)"}},{"every",new[]{"Every N attacks","Cada N ataques"}},
        {"health",new[]{"Health","Vida"}},{"heal",new[]{"Healing","Cura"}},{"healthPercent",new[]{"Health (%)","Vida (%)"}},
        {"healPercent",new[]{"Healing (%)","Cura (%)"}},{"reduction",new[]{"Reduction (%)","Reducción (%)"}},{"energy",new[]{"Energy","Energía"}},
        {"coins",new[]{"Moonkens","Moonkens"}},{"interval",new[]{"Interval (s)","Intervalo (s)"}},{"stacks",new[]{"Maximum stacks","Acumulaciones máximas"}},
        {"count",new[]{"Summons","Invocaciones"}},{"targets",new[]{"Targets","Objetivos"}},{"superTargets",new[]{"Super targets","Objetivos de súper"}},
        {"radius",new[]{"Radius (tiles)","Radio (casillas)"}},{"radiusX",new[]{"Horizontal range (tiles each side)","Alcance horizontal (casillas por lado)"}},
        {"radiusY",new[]{"Vertical range (tiles each side)","Alcance vertical (casillas por lado)"}},{"width",new[]{"Width (tiles)","Anchura (casillas)"}},
        {"height",new[]{"Height (tiles)","Altura (casillas)"}},{"projectileSpeed",new[]{"Projectile speed (tiles/s)","Velocidad del proyectil (casillas/s)"}},
        {"pushTravelSeconds",new[]{"Push flight time (s; 0.1 s steps; 0 = instant)","Tiempo de vuelo del empuje (s; pasos de 0,1 s; 0 = instantáneo)"}},
        {"distance",new[]{"Distance (tiles)","Distancia (casillas)"}},{"bounceRange",new[]{"Bounce range (tiles)","Alcance de rebote (casillas)"}},
        {"threshold",new[]{"Health threshold (%)","Umbral de vida (%)"}},{"shieldPercent",new[]{"Damage reduction (%)","Reducción de daño (%)"}},
        {"tauntDuration",new[]{"Taunt duration (s)","Duración de provocación (s)"}},{"travelDuration",new[]{"Travel time (s)","Tiempo de recorrido (s)"}},
        {"airborneProtection",new[]{"Protected and untargetable in the air","Protección e indetectabilidad en el aire"}},
        {"landingBonusDamage",new[]{"First-hit bonus after landing","Daño adicional del primer golpe al aterrizar"}},
        {"jumpHeight",new[]{"Jump height (tiles)","Altura del salto (casillas)"}},
        {"castDuration",new[]{"Preparation / release (s)","Preparación / lanzamiento (s)"}},{"holdDuration",new[]{"Impact pose (s)","Pose de impacto (s)"}},
        {"recoveryDuration",new[]{"Recovery (s)","Recuperación (s)"}},{"animationDuration",new[]{"Animation duration (s)","Duración de animación (s)"}},
        {"pullDuration",new[]{"Pull time (s; 0.1 s steps; 0 = instant)","Tiempo de jalón (s; pasos de 0,1 s; 0 = instantáneo)"}},{"postArrivalStun",new[]{"Stun after arrival (s)","Aturdimiento al llegar (s)"}},
        {"maxPerRound",new[]{"Maximum per round","Máximo por ronda"}},
        {"firstMoonDamage",new[]{"First moon damage","Daño de la primera luna"}},
        {"secondMoonDamage",new[]{"Second moon damage","Daño de la segunda luna"}},
        {"marsDamage",new[]{"Mars damage","Daño de Marte"}},
        {"travelRange",new[]{"Travel range (tiles)","Recorrido (casillas)"}},
        {"lateralTravelRange",new[]{"Side group travel (tiles)","Recorrido lateral (casillas)"}},
        {"fanAngleDegrees",new[]{"Fan angle per side (degrees)","Ángulo por lado (grados)"}},
        {"antiHealPercent",new[]{"Healing reduction (%)","Reducción de cura (%)"}},
        {"blockActions",new[]{"Block actions (0=no, 1=yes)","Bloquear acciones (0=no, 1=sí)"}},
        {"blockEnergy",new[]{"Block energy (0=no, 1=yes)","Bloquear energía (0=no, 1=sí)"}},
        {"burstInterval",new[]{"Burst interval (s)","Intervalo de ráfaga (s)"}},
        {"extension",new[]{"Area extension (tiles)","Ampliación del área (casillas)"}},
        {"healthPerKill",new[]{"Health per defeat","Vida por baja"}},
        {"range",new[]{"Range (tiles)","Alcance (casillas)"}},
        {"secondRingPercent",new[]{"Second ring damage (%)","Daño del segundo aro (%)"}},
        {"stunDuration",new[]{"Stun duration (s)","Duración de aturdimiento (s)"}}
    };
    public static string Parameter(string effect,string key)
    {
        string eronya=EronyaEditorParameterLabels.Label(effect,key,Spanish);
        if(eronya!=null)return eronya;
        if(effect=="rosie-haste" && key=="speedPercent")return L("Attack speed bonus (%)","Velocidad de ataque adicional (%)");
        if(key=="shield")return L("Shield health","Vida del escudo");
        if(key=="shieldBonus")return L("Additional shield (+)","Escudo adicional (+)");
        if(key=="energyPerShieldDamage")return L("Energy per allied shield damage (+)","Energía por daño al escudo aliado (+)");
        if(key=="shieldHealthPercent")return L("Shield (% of maximum health)","Escudo (% de vida máxima)");
        if(AbilityBalance.IsFactorParameter(effect,key))return key=="reflectPercent"?L("Reflected damage (× received)","Daño reflejado (× recibido)"):L("Critical damage (× attack)","Daño crítico (× ataque)");
        if(Spanish&&AbilityBalance.IsRelativeParameter(effect,key))return AbilityBalance.ParameterLabel(effect,key);
        string name=parameters.TryGetValue(key,out var pair)?L(pair[0],pair[1]):EronyaEditorParameterLabels.CommonLabel(key,Spanish)??ObjectNames.NicifyVariableName(key);
        if(!Spanish&&AbilityBalance.IsRelativeParameter(effect,key))return key=="interval"?"Payout interval change (s; negative = sooner)":"Additional "+name.ToLowerInvariant();
        return name;
    }
    public static bool Timing(string key)=>key=="castDuration"||key=="holdDuration"||key=="recoveryDuration"||key=="animationDuration"||key=="travelDuration"||key=="jumpHeight"||key=="entryDuration"||key=="exitDuration";
}
[CustomEditor(typeof(CharacterAttack))]
public sealed class MonsterPouchAttackEditor:Editor
{
    public CharacterDefinition OwnerSource;
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var attack=(CharacterAttack)target;
        string attackPath=AssetDatabase.GetAssetPath(target);
        var character=OwnerSource??(string.IsNullOrEmpty(attackPath)?null:AssetDatabase.LoadAssetAtPath<CharacterDefinition>(System.IO.Path.GetDirectoryName(attackPath)+"/Character.asset"));
        string catalogKey=character?.Id+"/basic";
        MonsterPouchSkillArtworkPreview.Draw(catalogKey);
        if(character?.Id=="hymay")
        {
            var owner=new SerializedObject(character);owner.Update();
            var width=owner.FindProperty("Visuals.BasicWhipWidth");
            if(width!=null)
            {
                EditorGUI.BeginChangeCheck();
                float next=EditorGUILayout.Slider(new GUIContent(CharacterAnimationPanel.WhipWidthLabel,
                    CharacterAnimationPanel.WhipWidthHelp),CharacterVfxGeometry.WhipWidth(width.floatValue),.01f,1);
                if(EditorGUI.EndChangeCheck()){width.floatValue=next;owner.ApplyModifiedProperties();}
                EditorGUILayout.HelpBox(CharacterAnimationPanel.WhipWidthHelp,MessageType.None);
            }
        }
        MonsterPouchAuthoredNameControls.Draw(serializedObject,"DisplayNameEs","DisplayNameEn","AutoDisplayNameEs","AutoDisplayNameEn",
            AbilityUiCatalog.Title(catalogKey,true)??attack.DisplayName,AbilityUiCatalog.Title(catalogKey,false)??attack.DisplayName);
        foreach(string key in new[]{"Kind","Damage","Range","Interval","Windup","Piercing","TravelRange","Width"}) {
            if((key=="Piercing"||key=="TravelRange"||key=="Width")&&character?.Id!="alboguera")continue;
            var p=serializedObject.FindProperty(key);
            float previousWindup=key=="Windup"?p.floatValue:0;
            if(key=="Windup"&&character?.Id=="miko")
                BalanceEditorLabels.Draw(p,BalanceText.L("Time to first attack (s)","Velocidad de primer ataque (s)"));
            else BalanceText.Property(p,key);
            if(key=="Windup")ApplyAttackWindup(serializedObject,character,previousWindup);
        }
        MonsterPouchAbilityAreaEditor.DrawBasicArea(serializedObject.FindProperty("RangeArea"),
            BalanceText.L("Basic range area", "Área de alcance básico"), attack.Range);
        MonsterPouchAbilityAreaEditor.DrawBasicArea(serializedObject.FindProperty("ImpactArea"),
            BalanceText.L("Basic impact area", "Área de impacto básico"), 0, serializedObject.FindProperty("ImpactAtCaster"));
        MonsterPouchBasicEffectsEditor.Draw(serializedObject);
        serializedObject.ApplyModifiedProperties();
        if(character!=null)
        {
            var owner=character.CreateRuntimeDefinition();
            MonsterPouchPlayerDescriptionPreview.Draw(PlayerDescriptionFormatter.Content(PlayerFacingDescription.Clean(SheetDescriptionCatalog.Basic(new OwnedUnit(owner),BalanceText.Spanish)),owner,BalanceText.Spanish));
        }
    }

    // The attack and its separate ability assets form one edit/Undo operation.
    // Previous windup is captured before drawing the serialized field.
    public static void ApplyAttackWindup(SerializedObject attack,CharacterDefinition character,float previousWindup)
    {
        if(attack.FindProperty("Windup").floatValue.Equals(previousWindup))return;
        int group=Undo.GetCurrentGroup();
        if(character!=null&&character.Attack==attack.targetObject)
        {
            using(var owner=new SerializedObject(character))
            {
                MonsterPouchBalanceInspector.PreserveOpeningBeforeAttackWindup(owner.FindProperty("General.PassiveAbility"),previousWindup);
                MonsterPouchBalanceInspector.PreserveOpeningBeforeAttackWindup(owner.FindProperty("General.MonsterUpgrade"),previousWindup);
                if(character.Ability==null)
                    MonsterPouchBalanceInspector.PreserveOpeningBeforeAttackWindup(owner.FindProperty("General.BaseAbility"),previousWindup);
                if(character.Upgrades==null||character.Upgrades.Length!=3||character.Upgrades.Any(a=>a==null))
                {
                    var tricks=owner.FindProperty("General.Tricks");
                    if(tricks!=null)for(int i=0;i<tricks.arraySize;i++)
                        MonsterPouchBalanceInspector.PreserveOpeningBeforeAttackWindup(tricks.GetArrayElementAtIndex(i),previousWindup);
                }
                owner.ApplyModifiedProperties();
            }
            var abilities=new[]{character.Ability}.Concat(character.Upgrades??Array.Empty<CharacterAbility>()).Where(a=>a!=null).Distinct();
            foreach(var ability in abilities)
                using(var source=new SerializedObject(ability))
                {
                    if(MonsterPouchBalanceInspector.PreserveOpeningBeforeAttackWindup(source.FindProperty("Definition"),previousWindup))
                        source.ApplyModifiedProperties();
                }
        }
        attack.ApplyModifiedProperties();
        Undo.CollapseUndoOperations(group);
    }
}
[CustomEditor(typeof(CharacterAbility))]
public sealed class MonsterPouchAbilityEditor:Editor
{
    public UnitDefinition Owner;
    public CharacterDefinition OwnerSource;
    bool assets,bonuses;
    public void RefreshOwner()
    {
        var character=OwnerSource;
        if(character==null)
        {
            var path=System.IO.Path.GetDirectoryName(AssetDatabase.GetAssetPath(target))+"/Character.asset";
            character=AssetDatabase.LoadAssetAtPath<CharacterDefinition>(path);
        }
        Owner=character==null?null:character.CreateRuntimeDefinition();
    }
    void OnEnable(){Undo.undoRedoPerformed+=DependencyChanged;EditorApplication.projectChanged+=DependencyChanged;}
    void OnDisable(){Undo.undoRedoPerformed-=DependencyChanged;EditorApplication.projectChanged-=DependencyChanged;}
    void DependencyChanged(){Owner=null;Repaint();}
    public override void OnInspectorGUI()
    {
        RefreshOwner();
        serializedObject.Update();var ability=(CharacterAbility)target;var d=serializedObject.FindProperty("Definition");
        string effectId=ability.Definition?.EffectId??ability.Definition?.Id;
        if(Owner!=null&&((Owner.Id=="dagata"&&effectId=="dagata-doble-ascua")||
            (Owner.Id=="la-minera"&&effectId=="la-minera-fractura")||
            (Owner.Id=="legionario"&&effectId=="legionario-tajo-de-forja")))
        {
            EditorGUILayout.LabelField(BalanceText.L("Retired ability","Habilidad retirada"),EditorStyles.boldLabel);
            return;
        }
        if(AbilityBalance.IsRetiredArmorEffect(ability.Definition.EffectId??ability.Definition.Id)) {
            EditorGUILayout.HelpBox(BalanceText.L("This effect is retired.","Este efecto está retirado."),MessageType.None);return;
        }
        MonsterPouchSkillArtworkPreview.Draw(effectId);
        EditorGUILayout.LabelField(GameText.AbilityName(ability.Definition,BalanceText.Spanish),EditorStyles.boldLabel);
        MonsterPouchAuthoredNameControls.Draw(serializedObject,"Definition.NameEs","Definition.NameEn","Definition.AutoNameEs","Definition.AutoNameEn",
            GameText.AbilityName(ability.Definition,true),GameText.AbilityName(ability.Definition,false));
        using(new EditorGUI.DisabledScope(true))EditorGUILayout.TextField("ID",d.FindPropertyRelative("EffectId").stringValue);
        EditorGUILayout.LabelField(BalanceText.L("Activation","Activación"),ability.Definition.Trigger==AbilityTrigger.Energy?
            BalanceText.L("Super · energy bar","Súper · barra de energía"):ability.Definition.Trigger==AbilityTrigger.EveryAttacks?
            BalanceText.L("Every N basic attacks","Cada N ataques básicos"):BalanceText.L("Passive","Pasiva"));
        DrawParameters(d,false);
        BalanceText.Property(d.FindPropertyRelative("Cost"),"Cost");
        // These generic bonuses are consumed by legacy rules, including zero
        // values edited into nonzero bonuses. Eronya uses its effect parameters.
        if(Owner?.Ruleset!=CombatRuleset.Eronya) {
            bonuses=EditorGUILayout.Foldout(bonuses,BalanceText.L("Stat bonuses","Bonificaciones de estadísticas"),true);
            if(bonuses)foreach(string field in new[]{"HealthBonus","DamageBonus","AttackIntervalMultiplier","RangeBonus","HealOnHit","BonusEveryHits","BonusDamage"})
                BalanceText.Property(d.FindPropertyRelative(field),field);
        }
        assets=EditorGUILayout.Foldout(assets,BalanceText.L("Artwork and sound","Arte y sonido"),true);
        if(assets)foreach(string field in new[]{"Icon","Effect","Sound"})BalanceText.Property(serializedObject.FindProperty(field),field);
        serializedObject.ApplyModifiedProperties();
        RefreshOwner();
        MaestroWaveFieldPreview.Draw(ability);
        MonsterPouchPlayerDescriptionPreview.Draw(GameText.AbilityDescriptionContent(ability.Definition,Owner,BalanceText.Spanish));
    }
    void DrawParameters(SerializedProperty d,bool animation) => DrawParametersFor(((CharacterAbility)target).Definition,Owner,d,animation);
    public static void DrawParametersFor(TrickDefinition definition,UnitDefinition owner,SerializedProperty d,bool animation)
    {
        if (!animation)
        {
            MonsterPouchAbilityAreaEditor.Draw(d, definition, owner);
            MonsterPouchBalanceInspector.DrawOpeningActivation(d,owner);
        }
        float openingActivation=MonsterPouchBalanceInspector.OpeningActivationSeconds(definition,owner?.AttackWindup??.2f);
        var stored=d.FindPropertyRelative("Parameters");
        foreach(var fallback in AbilityBalance.Resolve(definition)) {
            if(OpeningFlashTiming.IsActivationParameter(definition.EffectId,fallback.Key))continue;
            if(MonsterPouchAbilityAreaEditor.HidesOriginalParameter(d,fallback.Key))continue;
            if(BalanceText.Timing(fallback.Key)!=animation||AbilityBalance.IsRetiredArmorParameter(definition.EffectId??definition.Id,fallback.Key))continue;
            SerializedProperty value=null;
            for(int i=0;i<stored.arraySize;i++) {
                var entry=stored.GetArrayElementAtIndex(i);
                if(entry.FindPropertyRelative("Key").stringValue==fallback.Key){value=entry.FindPropertyRelative("Value");break;}
            }
            string effect=d.FindPropertyRelative("EffectId").stringValue,key=fallback.Key;
            if(EronyaAbilityParameters.IsRetiredParameter(effect,key))continue;
            float current=value?.floatValue??fallback.Value;
            if(EronyaAbilityParameters.Knows(effect))current=EronyaAbilityParameters.Normalize(effect,key,current);
            float next=current;string label=BalanceText.Parameter(effect,key);
            if(AbilityBalance.IsReadOnlyParameter(effect,key))
            {
                using(new EditorGUI.DisabledScope(true))EditorGUILayout.FloatField(label,fallback.Value);
                continue;
            }
            EditorGUI.BeginChangeCheck();
            if(effect=="dagata-entrada-entre-humo"&&key=="airborneProtection" ||
                effect=="legionario-fuego-interior"&&key=="refreshOnHit" ||
                effect=="protectora-del-mausoleo-ultima-inscripcion"&&(key=="onBreak"||key=="onExpire"))
                next=EditorGUILayout.Toggle(label,current>0)?1:0;
            else if(key=="damageOverride"||(key=="castDuration"&&effect!="dagata-entrada-entre-humo")) {
                bool selected=EditorGUILayout.Toggle(label+" · "+BalanceText.L("automatic","automático"),current<0);
                if(selected){next=-1;if(key=="damageOverride")EditorGUILayout.LabelField(BalanceText.L("Formula","Fórmula"),AbilityBalance.DamageFormula(definition,BalanceText.Spanish));}
                else next=Mathf.Max(0,EditorGUILayout.FloatField(label,Mathf.Max(0,current)));
            } else next=EronyaEditorParameterLabels.StoredValue(effect,key,EditorGUILayout.FloatField(label,EronyaEditorParameterLabels.EditorValue(effect,key,current,owner)),owner);
            if(!EditorGUI.EndChangeCheck()||float.IsNaN(next)||float.IsInfinity(next))continue;
            if(value==null) {
                int index=stored.arraySize;stored.InsertArrayElementAtIndex(index);var entry=stored.GetArrayElementAtIndex(index);
                entry.FindPropertyRelative("Key").stringValue=key;value=entry.FindPropertyRelative("Value");
            }
            value.floatValue=EronyaAbilityParameters.Knows(effect)?EronyaAbilityParameters.Normalize(effect,key,next):next;
            // Same Flash contract as the legacy inspector: visual edits preserve the logical deadline.
            if(animation&&OpeningFlashTiming.Contains(definition.EffectId)&&
                !MonsterPouchBalanceInspector.HasExplicitOpeningActivation(definition))
                MonsterPouchBalanceInspector.StoreOpeningActivation(d,openingActivation);
        }
    }
}
[CustomEditor(typeof(CharacterDefinition))]
public sealed class MonsterPouchCharacterEditor:Editor
{
    Editor nested;int tab,trick=-1;bool rawReferences;
    readonly CharacterAnimationPanel animationPanel=new CharacterAnimationPanel();
    public bool ShowsAnimations => tab==4;
    public override bool RequiresConstantRepaint() => ShowsAnimations && animationPanel.Playing;
    public override void OnInspectorGUI()
    {
        var c=(CharacterDefinition)target;serializedObject.Update();

        var runtime=c.CreateRuntimeDefinition();
        var primary=runtime.BaseAbility??runtime.PassiveAbility;
        bool extraPassive=runtime.BaseAbility!=null&&!string.IsNullOrEmpty(runtime.PassiveAbility?.EffectId)&&
            runtime.PassiveAbility.EffectId!=runtime.BaseAbility.EffectId;
        string ability=primary==null?BalanceText.L("Ability","Habilidad"):GameText.AbilityName(primary,BalanceText.Spanish);
        var tabs=new System.Collections.Generic.List<string>{BalanceText.L("Stats","Estadísticas"),BalanceText.L("Basic attack","Ataque básico"),ability,BalanceText.L("Tricks","Trucos"),BalanceText.L("Animations","Animaciones")};
        if(extraPassive)tabs.Add(BalanceText.L("Passive","Pasiva"));
        tab=GUILayout.Toolbar(Mathf.Clamp(tab,0,tabs.Count-1),tabs.ToArray());
        EditorGUILayout.Space(10);
        if(tab==0) {
            MonsterPouchRuleEffectsPanel.DrawCharacter(serializedObject,runtime);
            rawReferences=EditorGUILayout.Foldout(rawReferences,BalanceText.L("Resource references (advanced)","Referencias de recursos (avanzado)"),true);
            if(rawReferences)foreach(string field in new[]{"Portrait","Card","Icon","Prefab","Attack","Ability","Upgrades","Visuals"})
                BalanceText.Property(serializedObject.FindProperty(field),field);
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField(BalanceText.L("Identity and movement","Identidad y movimiento"),EditorStyles.boldLabel);
            var g=serializedObject.FindProperty("General");
            foreach(string field in new[]{"DisplayName","IsMonster","MaxHealth","MoveInterval","IQSpeed","BaseCost","TargetPolicy","Formation"})BalanceText.Property(g.FindPropertyRelative(field),field);
            if(c.Id=="anuik")foreach(string field in new[]{"RevivesPerCombat","ReviveHealthFraction","ReviveDelay"})BalanceText.Property(g.FindPropertyRelative(field),field);
            if(c.Id=="kayon")foreach(string field in new[]{"MaxLivingSummons","SummonHealth","SummonDamage","SummonAttackInterval","SummonMoveInterval"})BalanceText.Property(g.FindPropertyRelative(field),field);
        } else if(tab==1)DrawNested(c.Attack,c);
        else if(tab==2)
        {
            if(primary?.Trigger==AbilityTrigger.Energy)
            {
                EditorGUILayout.LabelField(BalanceText.L("Super · energy bar","Súper · barra de energía"),EditorStyles.boldLabel);
                var general=serializedObject.FindProperty("General");
                foreach(string field in new[]{"EnergyMax","EnergyPerAttack","EnergyOnDamage","EnergyPerSecond"})
                    BalanceText.Property(general.FindPropertyRelative(field),field);
            }
            if(primary==null||string.IsNullOrEmpty(primary.EffectId))
                EditorGUILayout.LabelField(BalanceText.L("No ability","Sin habilidad"));
            else if(primary.EffectId==c.Ability?.Definition?.EffectId)DrawNested(c.Ability,c);
            else DrawPassive(c,runtime);
        }
        else if(tab==3) {
            var visible=runtime.TrickDisplayOrder().Where(i=>c.Upgrades!=null&&i<c.Upgrades.Length&&c.Upgrades[i]!=null&&!AbilityBalance.IsRetiredArmorEffect(c.Upgrades[i].Definition.EffectId??c.Upgrades[i].Definition.Id)).ToArray();
            if(visible.Length>0) {
                int choice=GUILayout.Toolbar(Mathf.Max(0,Array.IndexOf(visible,trick)),visible.Select((slot,position)=>BalanceText.L("Trick ","Truco ")+(position+1)).ToArray());
                trick=visible[choice];EditorGUILayout.Space(8);DrawNested(c.Upgrades[trick],c);
            } else EditorGUILayout.HelpBox(BalanceText.L("No active Tricks.","Sin Trucos activos."),MessageType.None);
        } else if(tab==5&&extraPassive)DrawPassive(c,runtime);
        else if(tab==4)animationPanel.Draw(serializedObject,c);
        serializedObject.ApplyModifiedProperties();
        if(c.Attack==null||(primary!=null&&runtime.BaseAbility!=null&&c.Ability==null))EditorGUILayout.HelpBox(BalanceText.L("Assign an attack and an ability asset.","Asigna los recursos de ataque y habilidad."),MessageType.Error);
    }
    void DrawPassive(CharacterDefinition c,UnitDefinition owner)
    {
        if(c.General.PassiveAbility==null)return;
        DrawPassiveNames(c);
        MonsterPouchAbilityEditor.DrawParametersFor(c.General.PassiveAbility,owner,serializedObject.FindProperty("General.PassiveAbility"),false);
        MonsterPouchPlayerDescriptionPreview.Draw(GameText.AbilityDescriptionContent(c.General.PassiveAbility,owner,BalanceText.Spanish));
    }
    void DrawPassiveNames(CharacterDefinition c)
    {
        if(c.General.PassiveAbility==null)return;
        MonsterPouchAuthoredNameControls.Draw(serializedObject,"General.PassiveAbility.NameEs","General.PassiveAbility.NameEn","General.PassiveAbility.AutoNameEs","General.PassiveAbility.AutoNameEn",
            GameText.AbilityName(c.General.PassiveAbility,true),GameText.AbilityName(c.General.PassiveAbility,false));
    }
    void DrawNested(UnityEngine.Object asset,CharacterDefinition c)
    {
        if(asset==null){EditorGUILayout.HelpBox(BalanceText.L("Missing configuration.","Falta configuración."),MessageType.Error);return;}
        CreateCachedEditor(asset,null,ref nested);
        if(nested is MonsterPouchAbilityEditor a)a.OwnerSource=c;
        if(nested is MonsterPouchAttackEditor attack)attack.OwnerSource=c;
        nested.OnInspectorGUI();
    }
    void OnDisable(){animationPanel.Dispose();if(nested!=null)DestroyImmediate(nested);}
}
public sealed class MonsterPouchBalanceEditor:EditorWindow
{
    CharacterDefinition selected;CharacterDefinition[] characters=Array.Empty<CharacterDefinition>();Editor editor;
    readonly MonsterPouchBalanceIdlePreview idlePreview=new MonsterPouchBalanceIdlePreview();
    Vector2 listScroll,detailScroll;int filter;string search="";bool dirty=true;
    [MenuItem("Monster Pouch/Balance Editor")]
    public static void Open(){var w=GetWindow<MonsterPouchBalanceEditor>("Monster Pouch — Balance");w.minSize=new Vector2(1040,640);}
    void OnEnable(){EditorApplication.projectChanged+=Invalidate;Undo.undoRedoPerformed+=Invalidate;EditorApplication.update+=AnimatePreview;}
    double nextAnimationFrame;
    void AnimatePreview()
    {
        if(editor is MonsterPouchCharacterEditor c && c.ShowsAnimations)
        {
            double now=EditorApplication.timeSinceStartup;
            if(c.RequiresConstantRepaint() && now>=nextAnimationFrame){nextAnimationFrame=now+1.0/24;Repaint();}
        }
        else if(idlePreview.NeedsRepaint())Repaint();
    }
    void Invalidate(){dirty=true;idlePreview.Invalidate();Repaint();}
    public static CharacterDefinition[] FindEditableCharacters(MatchConfig config)
    {
        const string root="Assets/Resources/MonsterPouch/Characters";
        var imported=AssetDatabase.IsValidFolder(root)
            ?AssetDatabase.FindAssets("t:CharacterDefinition",new[]{root})
                .Select(guid=>AssetDatabase.LoadAssetAtPath<CharacterDefinition>(AssetDatabase.GUIDToAssetPath(guid)))
            :Enumerable.Empty<CharacterDefinition>();
        // Discover actual editable assets independently of runtime activation.
        // Keep configured assets from other folders, without creating or enrolling any.
        return (config?.Characters??Array.Empty<CharacterDefinition>()).Concat(imported)
            .Where(c=>c!=null&&c.General!=null).Distinct()
            .OrderByDescending(c=>c.General.IsMonster).ThenBy(c=>c.General.DisplayName,StringComparer.OrdinalIgnoreCase)
            .ThenBy(c=>c.Id,StringComparer.Ordinal).ToArray();
    }
    void Reload()
    {
        characters=FindEditableCharacters(Resources.Load<MatchConfig>("MonsterPouch/MatchConfig"));
        if(selected==null||!characters.Contains(selected))selected=characters.FirstOrDefault();dirty=false;
    }
    int effectSection;
    readonly MonsterPouchRuleEffectsPanel ruleEffectsPanel=new MonsterPouchRuleEffectsPanel();
    void OnGUI()
    {
        if(dirty)Reload();
        using(new EditorGUILayout.HorizontalScope(EditorStyles.toolbar)) {
            GUILayout.Label(BalanceText.L("MONSTER POUCH  /  BALANCE","MONSTER POUCH  /  BALANCE"),EditorStyles.boldLabel);GUILayout.FlexibleSpace();
            if(GUILayout.Button(BalanceText.L("Save changes","Guardar cambios"),EditorStyles.toolbarButton))AssetDatabase.SaveAssets();
        }
        BalanceText.Language();
        effectSection=GUILayout.Toolbar(effectSection,new[]{BalanceText.L("Characters","Personajes"),BalanceText.L("Effects","Efectos")});
        if(effectSection==1){ruleEffectsPanel.Draw(Resources.Load<MatchConfig>("MonsterPouch/MatchConfig"));return;}
        using(new EditorGUILayout.HorizontalScope()) {
            using(new EditorGUILayout.VerticalScope(GUILayout.Width(208))) {
                filter=GUILayout.Toolbar(filter,new[]{BalanceText.L("All","Todos"),CharacterCatalogLabels.Group(true,BalanceText.Spanish),CharacterCatalogLabels.Group(false,BalanceText.Spanish)});
                search=EditorGUILayout.TextField(search,GUI.skin.FindStyle("ToolbarSearchTextField")??EditorStyles.textField);
                listScroll=EditorGUILayout.BeginScrollView(listScroll);
                foreach(var c in characters) {
                    if(filter>0&&c.General.IsMonster!=(filter==1))continue;
                    string kind=CharacterCatalogLabels.Kind(c.Id,c.General.IsMonster,BalanceText.Spanish);
                    if(!string.IsNullOrWhiteSpace(search)&&c.General.DisplayName.IndexOf(search,StringComparison.OrdinalIgnoreCase)<0&&c.Id.IndexOf(search,StringComparison.OrdinalIgnoreCase)<0&&kind.IndexOf(search,StringComparison.OrdinalIgnoreCase)<0)continue;
                    bool was=selected==c;
                    if(GUILayout.Toggle(was,c.General.DisplayName,GUI.skin.button,GUILayout.Height(34))&&!was){selected=c;detailScroll=Vector2.zero;}
                }
                EditorGUILayout.EndScrollView();EditorGUILayout.LabelField(characters.Length+" "+BalanceText.L("characters","personajes"),EditorStyles.miniLabel);
            }
            using(new EditorGUILayout.VerticalScope()) {
                if(selected==null){EditorGUILayout.HelpBox(BalanceText.L("No editable character assets found.","No se encontraron recursos de personaje editables."),MessageType.Warning);return;}
                EditorGUILayout.LabelField(selected.General.DisplayName,EditorStyles.largeLabel);
                EditorGUILayout.LabelField(CharacterCatalogLabels.Group(selected.General.IsMonster,BalanceText.Spanish)+" / "+CharacterCatalogLabels.Kind(selected.Id,selected.General.IsMonster,BalanceText.Spanish)+" · ID: "+selected.Id,EditorStyles.miniLabel);
                detailScroll=EditorGUILayout.BeginScrollView(detailScroll);
                float previousLabelWidth=EditorGUIUtility.labelWidth;
                try {
                    EditorGUIUtility.labelWidth=Mathf.Clamp((position.width-420)*.48f,180,320);
                    Editor.CreateCachedEditor(selected,null,ref editor);editor.OnInspectorGUI();
                } finally {EditorGUIUtility.labelWidth=previousLabelWidth;}
                EditorGUILayout.EndScrollView();
            }
            if(!(editor is MonsterPouchCharacterEditor cEditor && cEditor.ShowsAnimations))idlePreview.Draw(selected,position.height);
        }
    }
    void OnDisable(){EditorApplication.projectChanged-=Invalidate;Undo.undoRedoPerformed-=Invalidate;EditorApplication.update-=AnimatePreview;idlePreview.Dispose();if(editor!=null)DestroyImmediate(editor);}
}
