using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using UnityEditor;
using UnityEngine;

// Shared balance-window hooks are delivered separately for reconciliation with UI-02.
public sealed class MonsterPouchRuleEffectsPanel
{
    Vector2 listScroll,detailScroll;string search="";RuleEffectId selected;
    static string L(string en,string es)=>BalanceText.L(en,es);
    static string Name(EffectCatalogEntry e)=>BalanceEditorLabels.EffectName(e);
    public void Draw(MatchConfig config)
    {
        if(config==null){EditorGUILayout.HelpBox(L("MatchConfig asset required.","Se requiere MatchConfig."),MessageType.Warning);return;}
        var serialized=new SerializedObject(config);serialized.Update();
        using(new EditorGUILayout.HorizontalScope()) {
            using(new EditorGUILayout.VerticalScope(GUILayout.Width(240))) {
                search=EditorGUILayout.TextField(search,GUI.skin.FindStyle("ToolbarSearchTextField")??EditorStyles.textField);
                listScroll=EditorGUILayout.BeginScrollView(listScroll);
                foreach(var entry in EffectCatalog.All) {
                    if(search.Length>0&&Name(entry).IndexOf(search,StringComparison.OrdinalIgnoreCase)<0&&entry.Id.ToString().IndexOf(search,StringComparison.OrdinalIgnoreCase)<0)continue;
                    if(GUILayout.Toggle(selected==entry.Id,Name(entry),GUI.skin.button,GUILayout.Height(28)))selected=entry.Id;
                }
                EditorGUILayout.EndScrollView();EditorGUILayout.LabelField(EffectCatalog.All.Length+L(" effects"," efectos"));
            }
            using(new EditorGUILayout.VerticalScope()) {
                detailScroll=EditorGUILayout.BeginScrollView(detailScroll);
                var entry=EffectCatalog.Get(selected);EditorGUILayout.LabelField(Name(entry),EditorStyles.largeLabel);
                EditorGUILayout.LabelField("ID: "+entry.Id,EditorStyles.miniLabel);
                EditorGUILayout.HelpBox(BalanceEditorLabels.Consumer(entry),MessageType.None);
                if(!entry.PayloadImplemented)EditorGUILayout.HelpBox(L("Inventoried. Generic composition is unavailable until a combat consumer is implemented.","Inventariado. No está disponible en composiciones hasta implementar su consumidor común de combate."),MessageType.Warning);
                var globals=serialized.FindProperty("GlobalEffects");
                if(selected==RuleEffectId.Antidote) {
                    EditorGUILayout.HelpBox(L("One shared list for every character. Removes unit statuses; never removes ground or blocks its direct damage.","Una lista común para todos los personajes. Quita estados de la unidad; no limpia el suelo ni bloquea su daño directo."),MessageType.Info);
                    Membership(globals.FindPropertyRelative("AntidoteCures"),EffectCatalog.CanCleanse);
                } else if(selected==RuleEffectId.Immovable) {
                    EditorGUILayout.HelpBox(L("One shared list for every source of Immovable. Flying and post-stun protection remain separate rules.","Una lista común para todas las fuentes de Inamovible. Volar y la protección posterior al aturdimiento siguen siendo reglas distintas."),MessageType.Info);
                    Membership(globals.FindPropertyRelative("ImmovableBlocks"),EffectCatalog.CanBlock);
                } else if(selected==RuleEffectId.Shrink) {
                    var scale=globals.FindPropertyRelative("ShrinkScale");scale.floatValue=EditorGUILayout.Slider(L("Visual scale","Escala visual"),scale.floatValue,.1f,2f);
                    EditorGUILayout.HelpBox(L("0.8 means 20% smaller. Scale is restored on expiry, death, reset and combat end. These payloads are shared by all characters.","0,8 significa 20% menor. La escala se restaura al caducar, morir, reiniciar o terminar el combate. Esta lista de efectos es común a todos los personajes."),MessageType.Info);
                    Payloads(globals.FindPropertyRelative("ShrinkEffects"),true);
                } else if(selected==RuleEffectId.Triumph||selected==RuleEffectId.Escalator) {
                    EditorGUILayout.HelpBox(L("Configure independent entries in each character's Effects section. Each entry has its own trick unlock, charges, target and area.","Configura entradas independientes en Efectos de cada ficha. Cada entrada tiene su propio desbloqueo de Truco, cargas, objetivos y área."),MessageType.Info);
                }
                if(GUILayout.Button(L("Save effects","Guardar efectos"))){serialized.ApplyModifiedProperties();EditorUtility.SetDirty(config);AssetDatabase.SaveAssetIfDirty(config);}
                EditorGUILayout.EndScrollView();
            }
        }
        serialized.ApplyModifiedProperties();
    }
    static void Membership(SerializedProperty list,Func<RuleEffectId,bool> valid)
    {
        foreach(var effect in EffectCatalog.All.Where(e=>valid(e.Id))) {
            int index=-1;for(int i=0;i<list.arraySize;i++)if(list.GetArrayElementAtIndex(i).intValue==(int)effect.Id){index=i;break;}
            bool before=index>=0,after=EditorGUILayout.ToggleLeft(Name(effect),before);
            if(after&&!before){int i=list.arraySize++;list.GetArrayElementAtIndex(i).intValue=(int)effect.Id;}
            else if(!after&&before)list.DeleteArrayElementAtIndex(index);
        }
    }
    public static void DrawCharacter(SerializedObject character,UnitDefinition owner)
    {
        bool open=SessionState.GetBool("MonsterPouch.Effects.CharacterFoldout",false);
        open=EditorGUILayout.Foldout(open,L("Effects · Triumph / Escalator","Efectos · Triunfo / Escalador"),true);
        SessionState.SetBool("MonsterPouch.Effects.CharacterFoldout",open);if(!open)return;
        var profiles=character.FindProperty("General")?.FindPropertyRelative("Effects");
        if(profiles==null){EditorGUILayout.HelpBox(L("Effect data hook required.","Falta el contrato de datos de efectos."),MessageType.Warning);return;}
        EditorGUILayout.HelpBox(L("Local to this character. Global Antidote, Immovable and Shrink are edited in the Effects catalog.","Local a este personaje. Antídoto, Inamovible y Encogimiento globales se editan en el catálogo Efectos."),MessageType.None);
        var slots=owner.TrickDisplayOrder().ToArray();
        Profiles(profiles.FindPropertyRelative("Alarde"),true,slots);Profiles(profiles.FindPropertyRelative("Escalator"),false,slots);
        EditorGUILayout.Space(8);
    }
    static void TrickChoice(SerializedProperty field,string title,string empty,int[] slots)
    {
        var values=new[]{-1}.Concat(slots).ToArray();
        var labels=new[]{empty}.Concat(slots.Select((slot,position)=>L("Trick ","Truco ")+(position+1))).ToArray();
        EditorGUI.BeginChangeCheck();
        int choice=EditorGUILayout.IntPopup(title,field.intValue,labels,values);
        if(EditorGUI.EndChangeCheck())field.intValue=choice;
    }
    static void Profiles(SerializedProperty list,bool alarde,int[] slots)
    {
        EditorGUILayout.LabelField(alarde?L("Triumph entries","Entradas de Triunfo"):L("Escalator entries","Entradas de Escalador"),EditorStyles.boldLabel);
        for(int i=0;i<list.arraySize;i++) {
            var p=list.GetArrayElementAtIndex(i);
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) {
                using(new EditorGUILayout.HorizontalScope()) {
                    EditorGUILayout.PropertyField(p.FindPropertyRelative("Enabled"),new GUIContent(L("Enabled","Activo")));
                    if(GUILayout.Button(L("Remove","Quitar"),GUILayout.Width(75))){list.DeleteArrayElementAtIndex(i);break;}
                }
                TrickChoice(p.FindPropertyRelative("RequiredTrick"),L("Required Trick","Truco requerido"),L("Passive","Pasiva"),slots);
                if(alarde)p.FindPropertyRelative("Trigger").intValue=(int)EffectTrigger.Kills;
                else BalanceEditorLabels.Draw(p.FindPropertyRelative("Trigger"));
                var every=p.FindPropertyRelative("Every");every.floatValue=Mathf.Max(.1f,EditorGUILayout.FloatField(L("Every (seconds / events)","Cada (segundos / eventos)"),every.floatValue));
                var charges=p.FindPropertyRelative("Charges");charges.intValue=Mathf.Max(0,EditorGUILayout.IntField(L("Charges (0 = unlimited)","Cargas (0 = ilimitadas)"),charges.intValue));
                var life=p.FindPropertyRelative("LifetimeSeconds");life.floatValue=Mathf.Max(0,EditorGUILayout.FloatField(L("Active window (0 = combat)","Ventana activa (0 = combate)"),life.floatValue));
                Payloads(p.FindPropertyRelative("Payloads"),false,slots);
            }
        }
        if(GUILayout.Button(alarde?L("Add Triumph","Añadir Triunfo"):L("Add Escalator","Añadir Escalador"))) {
            int index=list.arraySize++;var p=list.GetArrayElementAtIndex(index);p.FindPropertyRelative("Enabled").boolValue=true;p.FindPropertyRelative("RequiredTrick").intValue=-1;p.FindPropertyRelative("Trigger").intValue=alarde?(int)EffectTrigger.Kills:(int)EffectTrigger.Time;p.FindPropertyRelative("Every").floatValue=1;p.FindPropertyRelative("Charges").intValue=0;p.FindPropertyRelative("LifetimeSeconds").floatValue=0;p.FindPropertyRelative("Payloads").arraySize=0;
        }
    }
    static void Payloads(SerializedProperty list,bool shrink,int[] slots=null)
    {
        var choices=EffectCatalog.All.Where(e=>EffectCatalog.CanPayload(e.Id)&&(!shrink||e.Id!=RuleEffectId.Shrink)).ToArray();
        for(int i=0;i<list.arraySize;i++) {
            var p=list.GetArrayElementAtIndex(i);var id=p.FindPropertyRelative("Effect");
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox)) {
                using(new EditorGUILayout.HorizontalScope()) {
                    int selected=Array.FindIndex(choices,e=>(int)e.Id==id.intValue),next=EditorGUILayout.Popup(L("Effect","Efecto"),selected,choices.Select(Name).ToArray());
                    if(next>=0&&next<choices.Length&&next!=selected){id.intValue=(int)choices[next].Id;if(!EffectCatalog.CanAccumulate(choices[next].Id)){p.FindPropertyRelative("Stacking").intValue=0;p.FindPropertyRelative("MaxStacks").intValue=1;}}
                    if(GUILayout.Button("−",GUILayout.Width(25))){list.DeleteArrayElementAtIndex(i);break;}
                }
                if((RuleEffectId)id.intValue==RuleEffectId.DamageAdd||(RuleEffectId)id.intValue==RuleEffectId.DamageMultiply){var scope=p.FindPropertyRelative("DamageScope");scope.intValue=EditorGUILayout.Popup(L("Damage scope","Tipo de daño"),scope.intValue,new[]{L("All","Todos"),L("Basic","Básico"),L("Super","Súper")});}else p.FindPropertyRelative("DamageScope").intValue=0;
                foreach(var field in new[]{new[]{"Amount",L("Amount / percent","Cantidad / porcentaje")},new[]{"SecondaryAmount",((RuleEffectId)id.intValue==RuleEffectId.MaxHealthAdd?L("Healing on gain","Curación al ganar vida máxima"):L("Movement percent (Enrage)","Porcentaje de movimiento (Enfado)"))},new[]{"DurationSeconds",L("Duration (0 = combat; Antidote: instant)","Duración (0 = combate; Antídoto: instantáneo)")},new[]{"IntervalSeconds",L("Pulse interval","Intervalo de pulsos")}})EditorGUILayout.PropertyField(p.FindPropertyRelative(field[0]),new GUIContent(field[0]=="DurationSeconds"&&(RuleEffectId)id.intValue==RuleEffectId.Push?L("Push flight time (s; 0 = instant)","Tiempo de vuelo del empuje (s; 0 = instantáneo)"):field[1]));
                using(new EditorGUI.DisabledScope(!EffectCatalog.CanAccumulate((RuleEffectId)id.intValue))) {
                    BalanceEditorLabels.Draw(p.FindPropertyRelative("Stacking"));
                    EditorGUILayout.PropertyField(p.FindPropertyRelative("MaxStacks"),new GUIContent(L("Maximum stacks","Acumulaciones máximas")));
                    TrickChoice(p.FindPropertyRelative("StackLimitTrick"),L("Trick that raises the stack limit","Truco que amplía el límite"),L("None","Ninguno"),slots??new[]{0,1,2});
                    EditorGUILayout.PropertyField(p.FindPropertyRelative("AdditionalStacks"),new GUIContent(L("Additional stacks","Acumulaciones adicionales")));
                }
                EditorGUILayout.PropertyField(p.FindPropertyRelative("PersistBetweenRounds"),new GUIContent(L("Persist between rounds (self modifiers)","Persiste entre rondas (modificadores propios)")));
                if(!shrink) {
                    BalanceEditorLabels.Draw(p.FindPropertyRelative("Target"));
                    EditorGUILayout.PropertyField(p.FindPropertyRelative("TargetLimit"),new GUIContent(L("Maximum targets","Objetivos máximos")));
                    BalanceEditorLabels.Draw(p.FindPropertyRelative("Area"));
                    Preview(p.FindPropertyRelative("Area"));
                }
            }
        }
        if(GUILayout.Button(L("Add effect","Añadir efecto"))) {
            int index=list.arraySize++;var p=list.GetArrayElementAtIndex(index);p.FindPropertyRelative("Effect").intValue=(int)RuleEffectId.Heal;p.FindPropertyRelative("DamageScope").intValue=0;p.FindPropertyRelative("Amount").floatValue=1;p.FindPropertyRelative("SecondaryAmount").floatValue=0;p.FindPropertyRelative("DurationSeconds").floatValue=1;p.FindPropertyRelative("IntervalSeconds").floatValue=1;p.FindPropertyRelative("MaxStacks").intValue=1;p.FindPropertyRelative("TargetLimit").intValue=1;p.FindPropertyRelative("Target").intValue=(int)EffectTarget.Self;p.FindPropertyRelative("Stacking").intValue=0;
            p.FindPropertyRelative("StackLimitTrick").intValue=-1;p.FindPropertyRelative("AdditionalStacks").intValue=0;p.FindPropertyRelative("PersistBetweenRounds").boolValue=false;
            var a=p.FindPropertyRelative("Area");a.FindPropertyRelative("Shape").intValue=(int)AbilityAreaShape.Diamond;a.FindPropertyRelative("DiamondRadius").intValue=0;a.FindPropertyRelative("IncludeCenter").boolValue=true;
        }
    }
    static void Preview(SerializedProperty p)
    {
        var area=new AbilityAreaDefinition {Shape=(AbilityAreaShape)p.FindPropertyRelative("Shape").intValue,SquareSize=p.FindPropertyRelative("SquareSize").intValue,DiamondRadius=p.FindPropertyRelative("DiamondRadius").intValue,IncludeCenter=p.FindPropertyRelative("IncludeCenter").boolValue,UpWidth=p.FindPropertyRelative("UpWidth").intValue,UpDepth=p.FindPropertyRelative("UpDepth").intValue,DownWidth=p.FindPropertyRelative("DownWidth").intValue,DownDepth=p.FindPropertyRelative("DownDepth").intValue,LeftWidth=p.FindPropertyRelative("LeftWidth").intValue,LeftDepth=p.FindPropertyRelative("LeftDepth").intValue,RightWidth=p.FindPropertyRelative("RightWidth").intValue,RightDepth=p.FindPropertyRelative("RightDepth").intValue};
        Rect rect=GUILayoutUtility.GetRect(144,144,GUILayout.Width(144));for(int y=-4;y<=4;y++)for(int x=-4;x<=4;x++)EditorGUI.DrawRect(new Rect(rect.x+(x+4)*16,rect.y+(4-y)*16,14,14),x==0&&y==0?Color.yellow:AbilityAreaResolver.Contains(area,x,y)?new Color(.2f,.7f,.8f):new Color(.22f,.22f,.22f));
    }
}
