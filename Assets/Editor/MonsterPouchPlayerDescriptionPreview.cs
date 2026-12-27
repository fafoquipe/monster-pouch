using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;

public static class MonsterPouchPlayerDescriptionPreview
{
    public static Color Background=>EditorGUIUtility.isProSkin?new Color(.16f,.17f,.19f):new Color(.88f,.89f,.91f);
    public static GUIStyle Style()
    {
        // Headless previews have no active IMGUI skin. Keep the same typography
        // there without accessing the EditorStyles singleton before OnGUI.
        var style = Application.isBatchMode || Event.current == null
            ? new GUIStyle() : new GUIStyle(EditorStyles.label);
        style.richText = true;
        style.wordWrap = true;
        style.fontSize = 16;
        style.padding = new RectOffset(10, 10, 8, 8);
        style.normal.textColor = EditorGUIUtility.isProSkin ? Color.white : Color.black;
        return style;
    }
    public static void Draw(string source)=>Draw(PlayerDescriptionFormatter.Content(source));
    public static void Draw(PlayerDescriptionContent plain)
    {
        var style=Style();var content=new GUIContent(PlayerDescriptionFormatter.Rich(plain,Background));
        var rect=GUILayoutUtility.GetRect(content,style,GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(rect,Background);GUI.Label(rect,content,style);
    }
}
