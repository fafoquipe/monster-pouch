using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using UnityEditor;
using UnityEngine;

// Coordinator-only native visual QA. Uses a disposable asset in memory, never a roster character.
public sealed class MonsterPouchBasicEffectsQa:EditorWindow
{
    CharacterAttack attack;Editor inspector;Vector2 scroll;
    [MenuItem("Monster Pouch/QA/Basic effects/Empty Spanish")]
    public static void EmptySpanish()=>Open(false);
    [MenuItem("Monster Pouch/QA/Basic effects/One Spanish")]
    public static void OneSpanish()=>Open(true);
    static void Open(bool one)
    {
        EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",true);
        var window=GetWindow<MonsterPouchBasicEffectsQa>();window.Clear();
        window.titleContent=new GUIContent("QA · Efectos del básico");window.minSize=new Vector2(520,700);
        window.attack=CreateInstance<CharacterAttack>();window.attack.hideFlags=HideFlags.HideAndDontSave;
        window.attack.name="QA · Ataque básico";window.attack.DisplayNameEs="Ataque de prueba";window.attack.DisplayNameEn="Test attack";
        window.attack.Damage=3;window.attack.Range=6;window.attack.Interval=1.4f;window.attack.Windup=1;window.attack.EffectsAuthored=true;
        if(one)window.attack.BasicEffects=new[]{new BasicEffectAssignment{Payload=new EffectPayload{Effect=RuleEffectId.Slow,Amount=35,DurationSeconds=2}}};
        window.inspector=Editor.CreateEditor(window.attack,typeof(MonsterPouchAttackEditor));window.Show();window.Focus();window.Repaint();
    }
    void OnGUI()
    {
        BalanceText.Language();scroll=EditorGUILayout.BeginScrollView(scroll);
        if(inspector!=null)inspector.OnInspectorGUI();EditorGUILayout.EndScrollView();
    }
    void Clear(){if(inspector!=null)DestroyImmediate(inspector);if(attack!=null)DestroyImmediate(attack);}
    void OnDisable()=>Clear();
}
