using MonsterPouch.Gameplay.Match;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(BotPreparationConfig))]
public sealed class BotPreparationConfigInspector : Editor
{
    public override void OnInspectorGUI()
    {
        BalanceText.Language();serializedObject.Update();
        EditorGUILayout.PropertyField(serializedObject.FindProperty("Settings"),true);
        serializedObject.ApplyModifiedProperties();
    }
}

[CustomPropertyDrawer(typeof(BotPreparationSettings))]
public sealed class BotPreparationSettingsDrawer : PropertyDrawer
{
    public override float GetPropertyHeight(SerializedProperty property,GUIContent label)
        => (property.isExpanded?6:1)*(EditorGUIUtility.singleLineHeight+EditorGUIUtility.standardVerticalSpacing);
    public override void OnGUI(Rect position,SerializedProperty property,GUIContent label)
    {
        EditorGUI.BeginProperty(position,label,property);
        position.height=EditorGUIUtility.singleLineHeight;
        property.isExpanded=EditorGUI.Foldout(position,property.isExpanded,BalanceText.L("Local bots","Bots locales"),true);
        if(property.isExpanded)
        {
            int previousIndent=EditorGUI.indentLevel;EditorGUI.indentLevel++;
            Draw("EronyaHeroPercent","Eronya leaders (%)","Líderes de Eronya (%)",100);
            Draw("EronyaPiecePercent","Erony pieces (%)","Piezas Erony (%)",100);
            Draw("MaximumRerolls","Maximum rerolls per round","Rotaciones máximas por ronda",4);
            Draw("ReplacementPercent","Team replacement chance (%)","Probabilidad de sustituir pieza (%)",100);
            Draw("ExchangePercent","Lane exchange chance (%)","Probabilidad de intercambiar casillas (%)",100);
            EditorGUI.indentLevel=previousIndent;
        }
        EditorGUI.EndProperty();
        void Draw(string field,string english,string spanish,int maximum)
        {
            position.y+=EditorGUIUtility.singleLineHeight+EditorGUIUtility.standardVerticalSpacing;
            var value=property.FindPropertyRelative(field);
            value.intValue=EditorGUI.IntSlider(position,BalanceText.L(english,spanish),value.intValue,0,maximum);
        }
    }
}
