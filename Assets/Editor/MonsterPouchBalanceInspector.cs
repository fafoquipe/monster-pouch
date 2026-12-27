using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;

/// <summary>Balance editing preserves the identity and exclusive mechanics of each character.</summary>
[CustomEditor(typeof(MatchConfig))]
public sealed partial class MonsterPouchBalanceInspector : Editor
{
    int selected;
    [SerializeField] string selectedId;
    bool matchSettings;
    bool roundPresentation;
    Dictionary<string, UnitDefinition> references;
    bool referenceMode;
    UnitArtCatalog presentationCatalog;

    static readonly string[] Stats = { "MaxHealth", "Damage", "AttackRange", "AttackInterval", "ProjectileSpeed", "MoveInterval", "IQSpeed", "BaseCost", "TargetPolicy", "Formation" };
    static readonly string[] Energy = { "EnergyMax", "EnergyPerAttack", "EnergyOnDamage", "EnergyPerSecond" };
    static readonly string[] Revival = { "RevivesPerCombat", "ReviveHealthFraction" };
    static readonly string[] Summoning = { "MaxLivingSummons", "SummonHealth", "SummonDamage", "SummonAttackInterval", "SummonMoveInterval" };
    static readonly string[] EffectBalance = { "HealthBonus", "DamageBonus", "AttackIntervalMultiplier", "RangeBonus", "Armor", "HealOnHit", "BonusEveryHits", "BonusDamage" };

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        BalanceText.Language();
        if(((MatchConfig)target).Characters?.Length>0)
        {
            if(GUILayout.Button(BalanceText.L("Open Monster Pouch — Balance Editor","Abrir Monster Pouch — Editor de balance")))MonsterPouchBalanceEditor.Open();
            BalanceText.Property(serializedObject.FindProperty("Characters"),"Characters");
            foreach(string field in new[]{"Frenzy","RoundUI","RoundIncome","ReturnSoldCopies","TeamWhelpLimit","BlueDeployment","RedDeployment"})BalanceText.Property(serializedObject.FindProperty(field),field);
            serializedObject.ApplyModifiedProperties();return;
        }
        var units = serializedObject.FindProperty("Units");
        if (units == null || units.arraySize == 0)
        {
            EditorGUILayout.HelpBox(BalanceText.L("The catalog contains no characters.","El catálogo no contiene personajes."), MessageType.Info);
            return;
        }
        selected = Mathf.Clamp(selected, 0, units.arraySize - 1);
        var order=CharacterDisplayOrder(units);
        if(!string.IsNullOrEmpty(selectedId))
        {
            int current=Array.FindIndex(order,index=>units.GetArrayElementAtIndex(index).FindPropertyRelative("Id").stringValue==selectedId);
            if(current>=0)selected=order[current];
        }
        var names=order.Select(index=>CharacterMenuLabel(units.GetArrayElementAtIndex(index))).ToArray();
        int displaySelection=EditorGUILayout.Popup(BalanceText.L("Character","Personaje"),Array.IndexOf(order,selected),names);
        selected=order[Mathf.Clamp(displaySelection,0,order.Length-1)];
        var unit = units.GetArrayElementAtIndex(selected);
        string id = unit.FindPropertyRelative("Id").stringValue;
        selectedId=id;
        bool documented = unit.FindPropertyRelative("UsesDocumentedRules")?.boolValue ?? false;
        UnitDefinition reference = Reference(id, documented);

        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(true))
        {
            Draw(unit, "Id", BalanceText.L("Character identity","Identidad del personaje"));
            Draw(unit, "IsMonster", BalanceText.L("Hero slot","Puesto de héroe"));
            Draw(unit, "AttackKind", BalanceText.L("Attack type","Tipo de ataque"));
        }
        EditorGUILayout.HelpBox(BalanceText.L("Edit each ability’s bonuses (+), multipliers (×) and timings. Its description updates automatically. ×2 means twice the attack damage; +2 adds two points.","Edita los bonus (+), multiplicadores (×) y tiempos de cada habilidad. Su descripción se actualiza automáticamente. ×2 significa el doble del daño de ataque; +2 añade dos puntos."), MessageType.Info);
        EditorGUI.BeginChangeCheck();
        Draw(unit, "DisplayName", BalanceText.L("Name","Nombre"));
        EditorGUILayout.LabelField(BalanceText.L("Stats","Estadísticas"), EditorStyles.boldLabel);
        foreach (string field in Stats) Draw(unit, field);
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(BalanceText.L("Basic attack animation","Animación del ataque normal"),EditorStyles.boldLabel);
        float previousWindup=unit.FindPropertyRelative("AttackWindup").floatValue;
        Draw(unit,"AttackWindup",BalanceText.L("Attack preparation (s)","Carga del golpe (s)"));
        if(!unit.FindPropertyRelative("AttackWindup").floatValue.Equals(previousWindup))
            PreserveUnitOpeningBeforeAttackWindup(unit,previousWindup);
        var basicTail=BasicAttackTiming.DefaultTail(id);
        DrawAttackPhase(unit,"AttackHold",BalanceText.L("Hold impact pose (s)","Mantener el golpe (s)"),basicTail.x);
        DrawAttackPhase(unit,"AttackRecovery",BalanceText.L("Attack recovery (s)","Retraer el golpe (s)"),basicTail.y);
        EditorGUILayout.HelpBox(BalanceText.L("Preparation determines when the hit lands or the projectile is released. Hold keeps the pose; recovery returns to idle. 0 removes that phase. If the animation exceeds the interval, the next attack waits for it to end.","Carga marca cuándo impacta o sale el proyectil. Golpe mantiene la pose; retraer vuelve al reposo. 0 elimina esa fase. Si la animación supera el intervalo, el siguiente ataque espera a que termine."),MessageType.None);

        if (reference != null && Number(reference, "EnergyMax") > 0)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(BalanceText.L("Ability energy","Energía de su habilidad"), EditorStyles.boldLabel);
            foreach (string field in Energy) Draw(unit, field);
        }
        if (id == "anuik")
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(BalanceText.L("Anuik revival","Resurrección de Anuik"), EditorStyles.boldLabel);
            foreach (string field in Revival) Draw(unit, field);
        }
        else if (id == "tauris" && !documented)
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(BalanceText.L("Tauris bite","Mordisco de Tauris"), EditorStyles.boldLabel);
            Draw(unit, "LethalEveryHits", BalanceText.L("Hits per lethal bite","Impactos por mordisco letal"));
        }
        else if (id == "kayon")
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField(BalanceText.L("Kayon dolls","Dummies de Kayon"), EditorStyles.boldLabel);
            if (!documented) Draw(unit, "SummonInterval", BalanceText.L("Summon interval","Intervalo de invocación"));
            foreach (string field in Summoning) Draw(unit, field);
        }

        DrawAbility(unit.FindPropertyRelative("BaseAbility"), reference?.BaseAbility, BalanceText.L("Main ability","Habilidad propia"), false, unit);
        var tricks = unit.FindPropertyRelative("Tricks");
        if (documented || !unit.FindPropertyRelative("IsMonster").boolValue)
        {
            var saved = new UnitDefinition
            {
                Id = id,
                Tricks = Enumerable.Range(0, tricks?.arraySize ?? 0)
                    .Select(index => ReadDescriptionEffect(tricks.GetArrayElementAtIndex(index))).ToArray()
            };
            int number = 0;
            foreach (int i in saved.TrickDisplayOrder())
                DrawAbility(tricks.GetArrayElementAtIndex(i), reference?.Tricks != null && i < reference.Tricks.Length ? reference.Tricks[i] : null, BalanceText.L("Trick ","Truco ") + (++number), true, unit);
        }
        else DrawAbility(unit.FindPropertyRelative("MonsterUpgrade"), reference?.MonsterUpgrade, BalanceText.L("Own upgrade","Mejora propia"), true, unit);

        if (EditorGUI.EndChangeCheck())
        {
            // A balance edit cannot activate another unit's hidden legacy mechanic.
            ClearForeignEnablers(unit, id);
            serializedObject.ApplyModifiedProperties();
        }

        DrawRoundPresentation();
        EditorGUILayout.Space();
        matchSettings = EditorGUILayout.Foldout(matchSettings, BalanceText.L("Match rules","Reglas de la partida"), true);
        if (matchSettings)
        {
            foreach (string field in new[] { "Frenzy", "RoundIncome", "ReturnSoldCopies", "TeamWhelpLimit", "BlueDeployment", "RedDeployment" })
            {
                var property = serializedObject.FindProperty(field);
                if (property != null) BalanceText.Property(property,field);
            }
            serializedObject.ApplyModifiedProperties();
        }
    }

    static void DrawAttackPhase(SerializedProperty unit,string field,string label,float fallback)
    {
        var prop=unit.FindPropertyRelative(field);
        EditorGUI.BeginChangeCheck();
        float value=EditorGUILayout.FloatField(label,BasicAttackTiming.Resolve(prop.floatValue,fallback));
        if(EditorGUI.EndChangeCheck()&&!float.IsNaN(value)&&!float.IsInfinity(value))prop.floatValue=Mathf.Max(0,value);
    }

    void DrawRoundPresentation()
    {
        EditorGUILayout.Space();
        roundPresentation = EditorGUILayout.Foldout(roundPresentation, BalanceText.L("Rounds · flags and transition","Rondas · banderitas y transición"), true);
        if (!roundPresentation) return;
        var settings = serializedObject.FindProperty("RoundUI");
        if (settings == null) return;
        EditorGUILayout.HelpBox(BalanceText.L("The first to win 3 rounds wins the match. Progress is automatic and independent of the animation. Positions are measured from the top left of the 540 × 960 canvas.","El primero en ganar 3 rondas gana la partida. El avance es automático y no depende de la animación. Las posiciones se miden desde arriba a la izquierda en el lienzo de 540 × 960."), MessageType.Info);
        Draw(settings, "maxRoundsToWin", BalanceText.L("Wins required","Victorias para ganar"));
        EditorGUILayout.LabelField(BalanceText.L("Timings (seconds)","Tiempos (segundos)"), EditorStyles.boldLabel);
        Draw(settings, "delayBeforeBetweenRoundsUI", BalanceText.L("Pause after combat","Pausa al terminar combate"));
        Draw(settings, "timeoutBannerDuration", BalanceText.L("Timeout banner","Cartel de tiempo agotado"));
        Draw(settings, "healthComparisonDuration", BalanceText.L("Health tiebreaker bars","Barras del desempate por vida"));
        Draw(settings, "betweenRoundsPanelAnimationDuration", BalanceText.L("Card entrance","Entrada de tarjetas"));
        Draw(settings, "flagStampAnimationDuration", BalanceText.L("Flag stamp","Estampa de banderita"));
        Draw(settings, "delayAfterFlagStamp", BalanceText.L("Pause after stamp","Pausa tras estampa"));
        Draw(settings, "nextRoundStartDelay", BalanceText.L("Transition to next round","Salida hacia siguiente ronda"));
        EditorGUILayout.LabelField("Audio", EditorStyles.boldLabel);
        Draw(settings, "tiebreakRollGainDb", BalanceText.L("Drumroll volume (dB)","Volumen del redoble (dB)"));
        EditorGUILayout.LabelField(BalanceText.L("Positions and spacing","Posiciones y separación"), EditorStyles.boldLabel);
        Draw(settings, "enemyPanelPosition", BalanceText.L("Enemy panel (X, Y)","Panel enemigo (X, Y)"));
        Draw(settings, "playerPanelPosition", BalanceText.L("Player panel (X, Y)","Panel jugador (X, Y)"));
        Draw(settings, "roundLabelPositionOffset", BalanceText.L("Round label offset","Desplazamiento de Round"));
        Draw(settings, "timerPositionOffset", BalanceText.L("Timer offset","Desplazamiento del reloj"));
        Draw(settings, "spacingBetweenFlags", BalanceText.L("Flag spacing","Espacio entre banderitas"));
        serializedObject.ApplyModifiedProperties();
    }

    void DrawAbility(SerializedProperty property, TrickDefinition reference, string heading, bool hasCost, SerializedProperty unit)
    {
        if (property == null || reference == null) return;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(heading + " · " + GameText.AbilityName(ReadDescriptionEffect(property),BalanceText.Spanish), EditorStyles.boldLabel);
        var identity = property.FindPropertyRelative("Id");
        var effectId = property.FindPropertyRelative("EffectId");
        string expectedEffect = typeof(TrickDefinition).GetField("EffectId")?.GetValue(reference) as string;
        bool wrongOwner = identity != null && identity.stringValue != reference.Id ||
                          effectId != null && effectId.stringValue != (expectedEffect ?? "");
        if (wrongOwner)
        {
            EditorGUILayout.HelpBox(BalanceText.L("This entry contains another character’s ability. Restore the correct ability before adjusting its balance.","Esta entrada contiene una habilidad ajena. Restaura la habilidad propia antes de ajustar su balance."), MessageType.Error);
            if (GUILayout.Button(BalanceText.L("Restore ","Restaurar ") + GameText.AbilityName(reference,BalanceText.Spanish))) CopyAbility(property, reference);
            return;
        }
        using (new EditorGUI.DisabledScope(true))
        {
            EditorGUILayout.TextField(BalanceText.L("Ability","Habilidad"),GameText.AbilityName(ReadDescriptionEffect(property),BalanceText.Spanish));
            Draw(property, "Trigger", BalanceText.L("Activation","Activación"));
        }
        if (hasCost) Draw(property, "Cost", BalanceText.L("Cost","Coste"));
        var owner=ReadDescriptionOwner(unit);
        MonsterPouchAbilityAreaEditor.Draw(property, reference, owner);
        DrawOpeningActivation(property,owner);
        var parameters=property.FindPropertyRelative("Parameters");
        if(parameters!=null)for(int i=0;i<parameters.arraySize;i++)
        {
            var parameter=parameters.GetArrayElementAtIndex(i);
            string key=parameter.FindPropertyRelative("Key").stringValue;
            if(OpeningFlashTiming.IsActivationParameter(effectId.stringValue,key))continue;
            if(MonsterPouchAbilityAreaEditor.HidesOriginalParameter(property,key))continue;
            if(IsAnimationParameter(effectId.stringValue,key)||EronyaAbilityParameters.IsRetiredParameter(effectId.stringValue,key))continue;
            // This old total is not read by combat; extraDuration is the editable bonus.
            if(effectId.stringValue=="stein-long-stun"&&key=="duration")continue;
            var stored=parameter.FindPropertyRelative("Value");
            EditorGUI.BeginChangeCheck();
            float value=EditorGUILayout.FloatField(AbilityParameterLabel(effectId.stringValue,key),
                AbilityBalance.ParameterEditorValue(effectId.stringValue,key,stored.floatValue,owner));
            if(EditorGUI.EndChangeCheck()&&!float.IsNaN(value)&&!float.IsInfinity(value))
                stored.floatValue=AbilityBalance.ParameterStoredValue(effectId.stringValue,key,value,owner);
        }
        // New balance parameters remain editable in existing assets, without running a
        // content migration that could overwrite the designer's other balance values.
        if(parameters!=null)foreach(var fallback in AbilityBalance.Resolve(reference))
        {
            if(OpeningFlashTiming.IsActivationParameter(effectId.stringValue,fallback.Key))continue;
            if(MonsterPouchAbilityAreaEditor.HidesOriginalParameter(property,fallback.Key))continue;
            if(IsAnimationParameter(effectId.stringValue,fallback.Key)||EronyaAbilityParameters.IsRetiredParameter(effectId.stringValue,fallback.Key))continue;
            if(effectId.stringValue=="stein-long-stun"&&fallback.Key=="duration")continue;
            bool exists=false;
            for(int i=0;i<parameters.arraySize;i++)
                if(parameters.GetArrayElementAtIndex(i).FindPropertyRelative("Key").stringValue==fallback.Key){exists=true;break;}
            if(exists)continue;
            // Existing Bugaloo assets inherit their customized reflect duration until
            // the designer explicitly sets an independent taunt duration.
            float initialValue=fallback.Value;
            if(effectId.stringValue=="bugaloo-reflect"&&fallback.Key=="tauntDuration")
                for(int i=0;i<parameters.arraySize;i++)
                {
                    var existing=parameters.GetArrayElementAtIndex(i);
                    if(existing.FindPropertyRelative("Key").stringValue=="duration")
                        initialValue=existing.FindPropertyRelative("Value").floatValue;
                }
            EditorGUI.BeginChangeCheck();
            float value=EditorGUILayout.FloatField(AbilityParameterLabel(effectId.stringValue,fallback.Key),
                AbilityBalance.ParameterEditorValue(effectId.stringValue,fallback.Key,initialValue,owner));
            if(EditorGUI.EndChangeCheck()&&!float.IsNaN(value)&&!float.IsInfinity(value))
            {
                int index=parameters.arraySize;parameters.InsertArrayElementAtIndex(index);
                var added=parameters.GetArrayElementAtIndex(index);
                added.FindPropertyRelative("Key").stringValue=fallback.Key;
                added.FindPropertyRelative("Value").floatValue=AbilityBalance.ParameterStoredValue(effectId.stringValue,fallback.Key,value,owner);
            }
        }
        foreach (string field in EffectBalance)
        {
            double value = Number(reference, field);
            bool active = field == "AttackIntervalMultiplier" ? Math.Abs(value - 1) > .00001 : Math.Abs(value) > .00001;
            if (active) Draw(property, field);
        }
        DrawAbilityAnimation(property,unit);
        EditorGUILayout.LabelField(BalanceText.L("Effect · updates with stats","Efecto · se actualiza con las estadísticas"), EditorStyles.miniLabel);
        MonsterPouchPlayerDescriptionPreview.Draw(DescriptionPreviewContent(property,unit));
    }

    // Shared logical parameter lives in Habilidad/Trick, independently of animation.
    public static void DrawOpeningActivation(SerializedProperty ability,UnitDefinition owner)
    {
        var effect=ReadDescriptionEffect(ability);
        if(!OpeningFlashTiming.Contains(effect.EffectId))return;
        var label=new GUIContent(BalanceText.L("Activate Flash at (s)","Activar Flash a los (s)"),
            BalanceText.L("Combat seconds from round start. 0 activates immediately. Pausing does not advance this clock.",
                "Segundos de combate desde el inicio de la ronda. 0 activa inmediatamente. La pausa no avanza este reloj."));
        EditorGUI.BeginChangeCheck();
        float value=EditorGUILayout.FloatField(label,OpeningActivationSeconds(effect,owner?.AttackWindup??.2f));
        if(EditorGUI.EndChangeCheck())StoreOpeningActivation(ability,value);
    }

    // Match UnitStats' effective windup, including authored values below its 0.1 s minimum.
    public static float OpeningActivationSeconds(TrickDefinition effect,float attackWindup)
        =>OpeningFlashTiming.ActivationSeconds(effect,Mathf.Max(.1f,attackWindup));

    public static bool HasExplicitOpeningActivation(TrickDefinition effect)
    {
        var value=effect?.Parameters?.FirstOrDefault(p=>p!=null&&p.Key==OpeningFlashTiming.ActivationKey);
        return value!=null&&!float.IsNaN(value.Value)&&!float.IsInfinity(value.Value);
    }

    // Called only after a real Windup edit. No migration on repaint/read/save.
    // Operates on the caller's serialized properties so its normal Apply/Undo owns the edit.
    public static bool PreserveOpeningBeforeAttackWindup(SerializedProperty ability,float previousWindup)
    {
        var effect=ReadDescriptionEffect(ability);
        string id=effect?.EffectId??effect?.Id;
        if(!OpeningFlashTiming.Contains(id)||id==OpeningFlashTiming.MinraEffect||HasExplicitOpeningActivation(effect))return false;
        var cast=AbilityBalance.Resolve(effect).FirstOrDefault(p=>p.Key=="castDuration");
        if(cast==null||cast.Value>=0)return false;
        StoreOpeningActivation(ability,OpeningActivationSeconds(effect,previousWindup));
        return true;
    }

    public static void PreserveUnitOpeningBeforeAttackWindup(SerializedProperty unit,float previousWindup)
    {
        PreserveOpeningBeforeAttackWindup(unit.FindPropertyRelative("BaseAbility"),previousWindup);
        PreserveOpeningBeforeAttackWindup(unit.FindPropertyRelative("PassiveAbility"),previousWindup);
        PreserveOpeningBeforeAttackWindup(unit.FindPropertyRelative("MonsterUpgrade"),previousWindup);
        var tricks=unit.FindPropertyRelative("Tricks");
        if(tricks!=null)for(int i=0;i<tricks.arraySize;i++)
            PreserveOpeningBeforeAttackWindup(tricks.GetArrayElementAtIndex(i),previousWindup);
    }

    // Public for native SerializedObject/Undo roundtrip fixtures; never changes IDs or phases.
    public static void StoreOpeningActivation(SerializedProperty ability,float value)
    {
        if(float.IsNaN(value)||float.IsInfinity(value))return;
        var parameters=ability.FindPropertyRelative("Parameters");
        if(parameters==null)return;
        for(int i=0;i<parameters.arraySize;i++)
        {
            var item=parameters.GetArrayElementAtIndex(i);
            if(item.FindPropertyRelative("Key").stringValue!=OpeningFlashTiming.ActivationKey)continue;
            item.FindPropertyRelative("Value").floatValue=OpeningFlashTiming.NormalizeDelay(value);return;
        }
        int index=parameters.arraySize;parameters.InsertArrayElementAtIndex(index);
        var added=parameters.GetArrayElementAtIndex(index);
        added.FindPropertyRelative("Key").stringValue=OpeningFlashTiming.ActivationKey;
        added.FindPropertyRelative("Value").floatValue=OpeningFlashTiming.NormalizeDelay(value);
    }

    static string AbilityParameterLabel(string effect,string key)
    {
        if(key=="castDuration")return BalanceText.L("Preparation (s; 0 instant; -1 basic attack)","Preparación (s; 0 instantáneo; -1 ataque base)");
        if(key=="holdDuration")return BalanceText.L("Hold impact pose (s)","Mantener pose de impacto (s)");
        if(key=="recoveryDuration")return BalanceText.L("Recovery animation (s)","Animación de regreso (s)");
        if(key=="animationDuration")return BalanceText.L("Animation duration (0 = original)","Duración de esta animación (0 = original)");
        if(effect=="tokoro-ice-cream"&&key=="travelDuration")return BalanceText.L("Ice cream travel (s)","Recorrido de los helados (s)");
        if(effect=="hymay-backstep"&&key=="travelDuration")return BalanceText.L("Backflip time (s)","Tiempo de voltereta (s)");
        if(effect=="hymay-pull"&&key=="pullDuration")return BalanceText.L("Pull time (s)","Tiempo de arrastre (s)");
        if(effect=="hymay-pull"&&key=="postArrivalStun")return BalanceText.L("Stun after arrival (s)","Aturdimiento tras llegar (s)");
        if(effect=="anuik-revive-impact"&&key=="stunDuration")return BalanceText.L("Stun duration (s)","Duración del aturdimiento (s)");
        return effect=="aky-opening-flight"&&key=="duration"?BalanceText.L("Flight time (s)","Tiempo de vuelo (s)"):BalanceText.Parameter(effect,key);
    }

    // Read pending serialized values too: the preview changes in the same GUI pass as an edit,
    // without saving text into the asset or interfering with Undo/Redo.
    public static string DescriptionPreview(SerializedProperty property, SerializedProperty unit)
        =>DescriptionPreviewContent(property,unit).Plain;
    public static PlayerDescriptionContent DescriptionPreviewContent(SerializedProperty property,SerializedProperty unit)
        =>GameText.AbilityDescriptionContent(ReadDescriptionEffect(property),ReadDescriptionOwner(unit),BalanceText.Spanish);

    static UnitDefinition ReadDescriptionOwner(SerializedProperty unit)=>new UnitDefinition
    {
        Id=unit.FindPropertyRelative("Id").stringValue,
        DisplayName=unit.FindPropertyRelative("DisplayName").stringValue,
        Ruleset=(CombatRuleset)unit.FindPropertyRelative("Ruleset").enumValueIndex,
        BasicEffectsAuthored=unit.FindPropertyRelative("BasicEffectsAuthored").boolValue,
        BasicEffects=ReadDescriptionBasicEffects(unit.FindPropertyRelative("BasicEffects")),
        BasicSlowPercent=unit.FindPropertyRelative("BasicSlowPercent").floatValue,
        BasicSlowDuration=unit.FindPropertyRelative("BasicSlowDuration").floatValue,
        MaxHealth=unit.FindPropertyRelative("MaxHealth").intValue,
        Damage=unit.FindPropertyRelative("Damage").intValue,
        AttackRange=unit.FindPropertyRelative("AttackRange").intValue,
        EnergyMax=unit.FindPropertyRelative("EnergyMax").floatValue,
        EnergyPerAttack=unit.FindPropertyRelative("EnergyPerAttack").floatValue,
        EnergyPerSecond=unit.FindPropertyRelative("EnergyPerSecond").floatValue,
        EnergyOnDamage=unit.FindPropertyRelative("EnergyOnDamage").floatValue,
        PassiveAbility=ReadDescriptionEffect(unit.FindPropertyRelative("PassiveAbility")),
        Tricks=Enumerable.Range(0,unit.FindPropertyRelative("Tricks").arraySize)
            .Select(i=>ReadDescriptionEffect(unit.FindPropertyRelative("Tricks").GetArrayElementAtIndex(i))).ToArray(),
        AttackWindup=unit.FindPropertyRelative("AttackWindup").floatValue,
        AttackInterval=unit.FindPropertyRelative("AttackInterval").floatValue,
        RevivesPerCombat=unit.FindPropertyRelative("RevivesPerCombat").intValue,
        ReviveHealthFraction=unit.FindPropertyRelative("ReviveHealthFraction").floatValue,
        ReviveDelay=unit.FindPropertyRelative("ReviveDelay").floatValue,
        Effects=new CharacterEffectProfiles {
            Alarde=ReadDescriptionProfiles(unit.FindPropertyRelative("Effects")?.FindPropertyRelative("Alarde")),
            Escalator=ReadDescriptionProfiles(unit.FindPropertyRelative("Effects")?.FindPropertyRelative("Escalator"))
        },
        BaseAbility=ReadDescriptionEffect(unit.FindPropertyRelative("BaseAbility"))
    };
    static EffectPayload ReadDescriptionPayload(SerializedProperty p)
    {
        if(p==null)return null;
        return new EffectPayload {
            Effect=(RuleEffectId)p.FindPropertyRelative("Effect").enumValueIndex,
            DamageScope=(EffectDamageScope)p.FindPropertyRelative("DamageScope").enumValueIndex,
            Amount=p.FindPropertyRelative("Amount").floatValue,
            SecondaryAmount=p.FindPropertyRelative("SecondaryAmount").floatValue,
            DurationSeconds=p.FindPropertyRelative("DurationSeconds").floatValue,
            IntervalSeconds=p.FindPropertyRelative("IntervalSeconds").floatValue,
            Target=(EffectTarget)p.FindPropertyRelative("Target").enumValueIndex,
            TargetLimit=p.FindPropertyRelative("TargetLimit").intValue,
            Stacking=(EffectStacking)p.FindPropertyRelative("Stacking").enumValueIndex,
            MaxStacks=p.FindPropertyRelative("MaxStacks").intValue,
            AdditionalStacks=p.FindPropertyRelative("AdditionalStacks").intValue,
            StackLimitTrick=p.FindPropertyRelative("StackLimitTrick").intValue,
            PersistBetweenRounds=p.FindPropertyRelative("PersistBetweenRounds").boolValue
        };
    }
    static BasicEffectAssignment[] ReadDescriptionBasicEffects(SerializedProperty items)
    {
        if(items==null)return Array.Empty<BasicEffectAssignment>();
        return Enumerable.Range(0,items.arraySize).Select(i=>{
            var p=items.GetArrayElementAtIndex(i);
            return new BasicEffectAssignment {
                Payload=ReadDescriptionPayload(p.FindPropertyRelative("Payload")),
                Destination=(BasicEffectDestination)p.FindPropertyRelative("Destination").enumValueIndex,
                Activation=(BasicGroundActivation)p.FindPropertyRelative("Activation").enumValueIndex,
                GroundDuration=p.FindPropertyRelative("GroundDuration").floatValue,
                GroundInterval=p.FindPropertyRelative("GroundInterval").floatValue
            };
        }).ToArray();
    }
    static CompositeEffectProfile[] ReadDescriptionProfiles(SerializedProperty profiles)
    {
        if(profiles==null)return Array.Empty<CompositeEffectProfile>();
        return Enumerable.Range(0,profiles.arraySize).Select(i=>{
            var profile=profiles.GetArrayElementAtIndex(i);var payloads=profile.FindPropertyRelative("Payloads");
            return new CompositeEffectProfile {
                Enabled=profile.FindPropertyRelative("Enabled").boolValue,
                RequiredTrick=profile.FindPropertyRelative("RequiredTrick").intValue,
                Trigger=(EffectTrigger)profile.FindPropertyRelative("Trigger").enumValueIndex,
                Every=profile.FindPropertyRelative("Every").floatValue,
                Charges=profile.FindPropertyRelative("Charges").intValue,
                LifetimeSeconds=profile.FindPropertyRelative("LifetimeSeconds").floatValue,
                Payloads=Enumerable.Range(0,payloads.arraySize).Select(j=>ReadDescriptionPayload(payloads.GetArrayElementAtIndex(j))).ToArray()
            };
        }).ToArray();
    }
    static TrickDefinition ReadDescriptionEffect(SerializedProperty property)
    {
        if(property==null)return null;
        var effect=new TrickDefinition
        {
            Id=property.FindPropertyRelative("Id").stringValue,
            EffectId=property.FindPropertyRelative("EffectId").stringValue,
            Name=property.FindPropertyRelative("Name").stringValue,
            NameEs=property.FindPropertyRelative("NameEs").stringValue,
            NameEn=property.FindPropertyRelative("NameEn").stringValue,
            Description=property.FindPropertyRelative("Description").stringValue,
            EveryAttacks=property.FindPropertyRelative("EveryAttacks").intValue,
            HealthBonus=property.FindPropertyRelative("HealthBonus").intValue,
            DamageBonus=property.FindPropertyRelative("DamageBonus").intValue,
            RangeBonus=property.FindPropertyRelative("RangeBonus").intValue
        };
        var parameters=property.FindPropertyRelative("Parameters");
        effect.Parameters=new AbilityParameter[parameters.arraySize];
        for(int i=0;i<parameters.arraySize;i++)
        {
            var parameter=parameters.GetArrayElementAtIndex(i);
            effect.Parameters[i]=new AbilityParameter
            {
                Key=parameter.FindPropertyRelative("Key").stringValue,
                Value=parameter.FindPropertyRelative("Value").floatValue
            };
        }
        return effect;
    }

    static void ClearForeignEnablers(SerializedProperty unit, string id)
    {
        if (id != "anuik") SetZero(unit, "RevivesPerCombat");
        if (id != "tauris") SetZero(unit, "LethalEveryHits");
        if (id != "kayon") { SetZero(unit, "SummonInterval"); SetZero(unit, "MaxLivingSummons"); }
    }

    static void SetZero(SerializedProperty parent, string name)
    {
        var p = parent.FindPropertyRelative(name);
        if (p == null) return;
        if (p.propertyType == SerializedPropertyType.Float) p.floatValue = 0;
        else p.intValue = 0;
    }

    static void Draw(SerializedProperty parent, string name, string label = null)
    {
        var p = parent.FindPropertyRelative(name);
        if (p != null) BalanceEditorLabels.Draw(p,label ?? BalanceText.Field(name));
    }

    static double Number(object value, string field)
    {
        object number = value?.GetType().GetField(field)?.GetValue(value);
        return number == null ? 0 : Convert.ToDouble(number);
    }

    static void CopyAbility(SerializedProperty property, TrickDefinition reference)
    {
        foreach (var field in typeof(TrickDefinition).GetFields(BindingFlags.Instance | BindingFlags.Public))
        {
            var p = property.FindPropertyRelative(field.Name); if (p == null) continue;
            object value = field.GetValue(reference);
            if (field.FieldType == typeof(string)) p.stringValue = value as string ?? "";
            else if (field.FieldType == typeof(int)) p.intValue = (int)value;
            else if (field.FieldType == typeof(float)) p.floatValue = (float)value;
            else if (field.FieldType.IsEnum) p.intValue = Convert.ToInt32(value);
        }
        property.serializedObject.ApplyModifiedProperties();
    }

    UnitDefinition Reference(string id, bool documented)
    {
        if (references == null || referenceMode != documented)
        {
            referenceMode = documented;
            references = new Dictionary<string, UnitDefinition>(StringComparer.Ordinal);
            // Optional until the parallel PDF integration lands; no dependency on its in-progress files.
            var documentedType = typeof(MatchConfig).Assembly.GetType("MonsterPouch.Gameplay.Match.DocumentedRoster");
            var create = documentedType?.GetMethod("CreateAll", BindingFlags.Public | BindingFlags.Static);
            if (documented && create != null)
            {
                foreach (var unit in (UnitDefinition[])create.Invoke(null, null)) references[unit.Id] = unit;
            }
            else
            {
                var defaults = MatchConfig.CreateDefault();
                foreach (var unit in defaults.Units) references[unit.Id] = unit;
                DestroyImmediate(defaults);
                foreach (var unit in ExpandedRoster.CreateAll()) references[unit.Id] = unit;
                var atori = MonsterPouchAtoriSetup.CreateDefinition(); references[atori.Id] = atori;
            }
        }
        references.TryGetValue(id, out var result); return result;
    }
}
