using System;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using UnityEditor;
using UnityEngine;

public static class MonsterPouchRuleProfileMigration
{
    // Narrow, idempotent migration of the user's explicit Ignar decision. Stable ID remains legionario.
    // Existing custom profiles are preserved; no balance/identity fields outside Effects are modified.
    [MenuItem("Monster Pouch/Balance/Configure Ignar base Escalator")]
    public static void ConfigureIgnar()
    {
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");
        foreach(var character in MonsterPouchBalanceEditor.FindEditableCharacters(config)) {
            if(character.Id!="legionario")continue;
            if(character.General.Effects==null)character.General.Effects=new CharacterEffectProfiles();
            if(character.General.Effects.Escalator!=null&&character.General.Effects.Escalator.Length>0)return;
            Undo.RecordObject(character,"Configure Ignar base Escalator");
            character.General.Effects.Escalator=new[]{new CompositeEffectProfile {
                Enabled=true,RequiredTrick=-1,Trigger=EffectTrigger.BasicHits,Every=1,Charges=0,
                Payloads=new[]{new EffectPayload {Effect=RuleEffectId.Enrage,Amount=15,Target=EffectTarget.Self,
                    DurationSeconds=40,Stacking=EffectStacking.Accumulate,MaxStacks=10,StackLimitTrick=0,AdditionalStacks=10}}
            }};
            EditorUtility.SetDirty(character);AssetDatabase.SaveAssetIfDirty(character);Debug.Log("Ignar: base Escalator 15%, cap 10; Trick 0 adds 10 slots. Other fields preserved.");return;
        }
        throw new InvalidOperationException("Saved Ignar/legionario character asset not found.");
    }
}
