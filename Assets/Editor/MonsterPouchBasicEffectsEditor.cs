using System;
using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using UnityEditor;
using UnityEngine;

public static class MonsterPouchBasicEffectsEditor
{
    static string L(string en,string es)=>BalanceText.L(en,es);
    static string Name(EffectCatalogEntry effect)=>BalanceEditorLabels.EffectName(effect);
    static string[] Destinations()=>new[]{L("One target","Un objetivo"),L("Area","Área"),L("Ground","Suelo")};
    public static string CountLabel(int count)=>L("Effects: ","Efectos: ")+count;
    public static string EmptyLabel=>L("No effect has been selected","Ningún efecto ha sido seleccionado");
    public static BasicEffectAssignment[] Effective(CharacterAttack attack)
    {
        if(attack.EffectsAuthored)return attack.EffectiveEffects();
        string path=AssetDatabase.GetAssetPath(attack);
        var owner=string.IsNullOrEmpty(path)?null:AssetDatabase.LoadAssetAtPath<CharacterDefinition>(System.IO.Path.GetDirectoryName(path)+"/Character.asset");
        var runtime=owner!=null&&owner.Attack==attack?owner.CreateRuntimeDefinition():null;
        return runtime==null?attack.EffectiveEffects():BasicEffectAssignment.Legacy(runtime.BasicSlowPercent,runtime.BasicSlowDuration,
            runtime.BasicBurnDamage,runtime.BasicBurnDuration,runtime.BasicStunDuration,runtime.BasicEnergyDrain,runtime.BasicDisarmDuration,runtime.BasicAllyHeal);
    }
    public static void Materialize(CharacterAttack attack)
    {
        if(attack.EffectsAuthored)return;
        Undo.RecordObject(attack,L("Select basic effects","Seleccionar efectos del básico"));
        attack.BasicEffects=Effective(attack);attack.EffectsAuthored=true;EditorUtility.SetDirty(attack);
    }
    public static void Add(CharacterAttack attack,RuleEffectId effect,BasicEffectDestination destination)
    {
        if(!EffectCatalog.CanPayload(effect))throw new ArgumentException("Effect has no combat consumer.");
        Undo.RecordObject(attack,L("Add basic effect","Añadir efecto al básico"));
        var existing=Effective(attack);
        attack.EffectsAuthored=true;
        attack.BasicEffects=existing.Concat(new[]{new BasicEffectAssignment {Destination=destination,Payload=new EffectPayload {Effect=effect,DurationSeconds=effect==RuleEffectId.Push?.3f:1f}}}).ToArray();
        EditorUtility.SetDirty(attack);
    }
    public static void Remove(CharacterAttack attack,int index)
    {
        Undo.RecordObject(attack,L("Remove basic effect","Quitar efecto del básico"));
        attack.BasicEffects=Effective(attack).Where((value,i)=>i!=index).ToArray();
        attack.EffectsAuthored=true;EditorUtility.SetDirty(attack);
    }
    public static void Move(CharacterAttack attack,int from,int to)
    {
        Undo.RecordObject(attack,L("Reorder basic effects","Reordenar efectos del básico"));
        var list=Effective(attack).ToList();var value=list[from];list.RemoveAt(from);list.Insert(to,value);
        attack.BasicEffects=list.ToArray();attack.EffectsAuthored=true;EditorUtility.SetDirty(attack);
    }
    public static void Draw(SerializedObject serialized)
    {
        var attack=(CharacterAttack)serialized.targetObject;
        if(attack.EffectsAuthored){DrawRows(serialized,attack);return;}
        // A projection is read-only until an actual edit: opening an old asset does not change combat.
        serialized.ApplyModifiedProperties();
        var projection=ScriptableObject.CreateInstance<CharacterAttack>();
        try {
            JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(attack),projection);
            projection.EffectsAuthored=true;projection.BasicEffects=Effective(attack);
            var view=new SerializedObject(projection);view.Update();DrawRows(view,attack);
            if(view.ApplyModifiedProperties()) {
                Undo.RecordObject(attack,L("Configure basic effects","Configurar efectos del básico"));
                attack.BasicEffects=BasicEffectAssignment.Copy(projection.BasicEffects);attack.EffectsAuthored=true;EditorUtility.SetDirty(attack);
            }
        } finally {UnityEngine.Object.DestroyImmediate(projection);serialized.Update();}
    }
    static void DrawRows(SerializedObject serialized,CharacterAttack attack)
    {
        var list=serialized.FindProperty("BasicEffects");
        int count=list.arraySize;
        EditorGUILayout.Space(6);EditorGUILayout.LabelField(CountLabel(count),EditorStyles.boldLabel);
        if(count==0)EditorGUILayout.HelpBox(EmptyLabel,MessageType.None);
        var choices=EffectCatalog.All.Where(e=>EffectCatalog.CanPayload(e.Id)).ToArray();
        for(int i=0;i<count;i++) {
            var p=list.GetArrayElementAtIndex(i);var payload=p.FindPropertyRelative("Payload");
            var id=payload.FindPropertyRelative("Effect");var effect=(RuleEffectId)id.intValue;
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) {
                using(new EditorGUILayout.HorizontalScope()) {
                    int selected=Array.FindIndex(choices,e=>e.Id==effect);
                    if(selected<0)EditorGUILayout.LabelField(Name(EffectCatalog.Get(effect)));
                    else {
                        int next=EditorGUILayout.Popup(L("Effect","Efecto"),selected,choices.Select(Name).ToArray());
                        if(next!=selected){id.intValue=(int)choices[next].Id;effect=choices[next].Id;if(!EffectCatalog.CanAccumulate(effect))payload.FindPropertyRelative("Stacking").intValue=0;}
                    }
                    using(new EditorGUI.DisabledScope(i==0))if(GUILayout.Button(new GUIContent("↑",L("Move up","Subir")),GUILayout.Width(26)))
                    {serialized.ApplyModifiedProperties();Move(attack,i,i-1);serialized.Update();return;}
                    using(new EditorGUI.DisabledScope(i==count-1))if(GUILayout.Button(new GUIContent("↓",L("Move down","Bajar")),GUILayout.Width(26)))
                    {serialized.ApplyModifiedProperties();Move(attack,i,i+1);serialized.Update();return;}
                    if(GUILayout.Button(L("Remove","Quitar"),GUILayout.Width(65)))
                    {serialized.ApplyModifiedProperties();Remove(attack,i);serialized.Update();return;}
                }
                if(!EffectCatalog.CanPayload(effect)) {
                    EditorGUILayout.HelpBox(L("Saved data is preserved. This effect has no common combat consumer.",
                        "Se conservan los datos guardados. Este efecto carece de consumidor común de combate."),MessageType.Warning);continue;
                }
                var destination=p.FindPropertyRelative("Destination");
                destination.intValue=EditorGUILayout.Popup(L("Destination","Destino"),destination.intValue,Destinations());
                EditorGUILayout.LabelField(L("Recipients","Receptores"),BasicEffectAssignment.Friendly(effect)?L("Allies","Aliados"):L("Enemies","Enemigos"));
                if(BasicEffectAssignment.HasAmount(effect))Float(payload,"Amount",AmountLabel(effect));
                if(effect==RuleEffectId.DamageAdd||effect==RuleEffectId.DamageMultiply){var scope=payload.FindPropertyRelative("DamageScope");scope.intValue=EditorGUILayout.Popup(L("Damage scope","Tipo de daño"),scope.intValue,new[]{L("All","Todos"),L("Basic","Básico"),L("Super","Súper")});}else payload.FindPropertyRelative("DamageScope").intValue=0;
                if(effect==RuleEffectId.Enrage)Float(payload,"SecondaryAmount",L("Movement speed bonus (%)","Velocidad de movimiento adicional (%)"));
                if(effect==RuleEffectId.Totem)Float(payload,"SecondaryAmount",L("Revival delay (s)","Demora de resurrección (s)"));
                if(effect==RuleEffectId.MaxHealthAdd)Float(payload,"SecondaryAmount",L("Healing on gain","Curación al ganar vida máxima"));
                if(effect==RuleEffectId.Push) {
                    Float(payload,"DurationSeconds",L("Push flight time (s)","Tiempo de vuelo del empuje (s)"));
                    EditorGUILayout.HelpBox(L("Total time from impact to landing, in 0.1 s steps; 0 = instant.","Tiempo total desde el impacto hasta la llegada, en pasos de 0,1 s; 0 = instantáneo."),MessageType.None);
                }
                if(BasicEffectAssignment.HasDuration(effect)) {
                    Float(payload,"DurationSeconds",L("Effect duration (s; 0 = round)","Duración del efecto (s; 0 = ronda)"));
                    EditorGUILayout.HelpBox(effect==RuleEffectId.Antidote?L("Antidote with duration 0 cleanses once. 40 s or more lasts until the round ends.",
                        "Antídoto con duración 0 limpia una vez. Desde 40 s dura hasta el final de la ronda."):
                        L("40 s or more lasts until the round ends.","Desde 40 s dura hasta el final de la ronda."),MessageType.None);
                }
                if(BasicEffectAssignment.HasInterval(effect))Float(payload,"IntervalSeconds",L("Effect pulse interval (s)","Intervalo de pulsos del efecto (s)"),.1f);
                if(EffectCatalog.CanAccumulate(effect)) {
                    var stacking=payload.FindPropertyRelative("Stacking");
                    stacking.intValue=EditorGUILayout.Popup(L("Stacking","Acumulación"),stacking.intValue,new[]{L("Refresh strongest","Renovar el más fuerte"),L("Accumulate","Acumular")});
                    if(stacking.intValue==(int)EffectStacking.Accumulate) {
                        var cap=payload.FindPropertyRelative("MaxStacks");cap.intValue=Math.Max(1,EditorGUILayout.IntField(L("Maximum stacks","Acumulaciones máximas"),cap.intValue));
                    }
                }
                if(destination.intValue!=(int)BasicEffectDestination.OneTarget) {
                    var origin=p.FindPropertyRelative("AtCaster");
                    origin.boolValue=EditorGUILayout.Popup(L("Origin","Origen"),origin.boolValue?1:0,new[]{L("Impact tile","Casilla de impacto"),L("Caster tile","Casilla del personaje")})==1;
                    var orientation=p.FindPropertyRelative("Orientation");
                    orientation.intValue=EditorGUILayout.Popup(L("Orientation","Orientación"),orientation.intValue,new[]{L("Fixed board","Tablero fijo"),L("Toward impact","Hacia el impacto"),L("90° clockwise","90° horario"),L("180°","180°"),L("270° clockwise","270° horario")});
                    MonsterPouchAbilityAreaEditor.DrawGeometryFields(p.FindPropertyRelative("Area"));
                    EditorGUILayout.LabelField(L("Shape preview before rotation","Vista de forma antes del giro"),EditorStyles.miniLabel);
                    MonsterPouchAbilityAreaEditor.DrawBasicRange(p.FindPropertyRelative("Area"),0,false,origin.boolValue?"P":"O");
                    EditorGUILayout.HelpBox(L("Up is +Y before rotation. Toward impact uses the dominant caster-to-impact direction; ties use vertical. Original shape is empty for a new effect.",
                        "Arriba es +Y antes del giro. Hacia el impacto usa la dirección dominante desde el personaje; los empates usan la vertical. La forma Original está vacía para un efecto nuevo."),MessageType.None);
                } else EditorGUILayout.HelpBox(L("Applied at impact. Offensive effects use the hit target. Support effects use the nearest ally to the impact, including the caster.",
                    "Se aplica al impactar. Los efectos ofensivos usan el objetivo golpeado. Los de apoyo usan el aliado más cercano al impacto, incluido el personaje."),MessageType.None);
                if(destination.intValue==(int)BasicEffectDestination.Ground) {
                    Float(p,"GroundDuration",L("Ground duration (s; 0 = round)","Duración del suelo (s; 0 = ronda)"));
                    var activation=p.FindPropertyRelative("Activation");
                    activation.intValue=EditorGUILayout.Popup(L("Activation","Activación"),activation.intValue,new[]{L("Pulses","Pulsos"),L("On entry","Al entrar"),L("Entry and pulses","Entrada y pulsos")});
                    if(activation.intValue!=(int)BasicGroundActivation.OnEntry)Float(p,"GroundInterval",L("Ground pulse interval (s)","Intervalo de pulsos del suelo (s)"),.1f);
                    EditorGUILayout.HelpBox(L("A pulse also occurs when created. Entry triggers once per visit, including units already inside. Flying and protected jumps do not touch the ground. Antidote does not remove the ground; direct damage keeps pulsing. Ground effects have no personal badge.",
                        "Hay un pulso al crearlo. La entrada se activa una vez por visita, también para unidades ya dentro. Volar y los saltos protegidos evitan tocar el suelo. Antídoto no borra el suelo; el daño directo sigue pulsando. Los efectos del suelo no llevan icono personal."),MessageType.None);
                }
            }
        }
        if(GUILayout.Button(L("Add effect","Añadir efecto"))) {
            serialized.ApplyModifiedProperties();var menu=new GenericMenu();
            foreach(var entry in choices)for(int j=0;j<3;j++) {
                var chosen=entry.Id;var destination=(BasicEffectDestination)j;
                menu.AddItem(new GUIContent(Name(entry)+"/"+Destinations()[j]),false,()=>Add(attack,chosen,destination));
            }
            menu.ShowAsContext();
        }
    }
    static string AmountLabel(RuleEffectId effect)=>effect==RuleEffectId.Totem?L("Revival health (%)","Vida al resucitar (%)"):
        effect==RuleEffectId.Slow?L("Speed reduction (%)","Reducción de velocidad (%)"):
        effect==RuleEffectId.Enrage?L("Attack speed bonus (%)","Velocidad de ataque adicional (%)"):
        effect==RuleEffectId.Heal||effect==RuleEffectId.Regeneration?L("Healing (HP)","Curación (PV)"):
        effect==RuleEffectId.EnergyDrain||effect==RuleEffectId.Recharge?L("Energy","Energía"):
        effect==RuleEffectId.ReductionShield||effect==RuleEffectId.WeaknessPercent||effect==RuleEffectId.AntiHeal||effect==RuleEffectId.DamageMultiply?L("Amount (%)","Cantidad (%)"):
        effect==RuleEffectId.Push?L("Distance (tiles)","Distancia (casillas)"):
        effect==RuleEffectId.AbsorptionShield?L("Shield health","Vida del escudo"):
        effect==RuleEffectId.MaxHealthAdd?L("Added maximum health (HP)","Vida máxima adicional (PV)"):L("Damage (HP)","Daño (PV)");
    static void Float(SerializedProperty p,string key,string label,float min=0)
    {var value=p.FindPropertyRelative(key);EditorGUI.BeginChangeCheck();float next=EditorGUILayout.FloatField(label,value.floatValue);if(EditorGUI.EndChangeCheck())value.floatValue=Mathf.Max(min,next);}
}
