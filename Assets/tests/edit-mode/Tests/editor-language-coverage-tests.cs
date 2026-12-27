using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    // Run after root integrates all patches. No Play Mode, saves, imports or asset writes.
    public sealed class EditorLanguageCoverageTests
    {
        const string Preference="MonsterPouch.Balance.Spanish";
        bool hadPreference,previous;
        static Type EditorType(string name)=>Type.GetType(name+", Assembly-CSharp-Editor",true);
        static object Call(string type,string method,params object[] args)=>EditorType(type).GetMethod(method,BindingFlags.Public|BindingFlags.Static).Invoke(null,args);
        static string Parameter(string effect,string key)=>(string)Call("BalanceText","Parameter",effect,key);
        [SetUp] public void RememberLanguage(){hadPreference=EditorPrefs.HasKey(Preference);previous=EditorPrefs.GetBool(Preference,false);}
        [TearDown] public void RestoreLanguage(){if(hadPreference)EditorPrefs.SetBool(Preference,previous);else EditorPrefs.DeleteKey(Preference);}

        [Test] public void AllAuthoredParametersHaveSpanishAndEnglishLabels()
        {
            var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters");
            Assert.AreEqual(45,characters.Length,"Check the expected integration roster before running this fixture.");
            int checkedKeys=0;
            foreach(var character in characters)
            {
                string saved=EditorJsonUtility.ToJson(character);
                var owner=character.CreateRuntimeDefinition();
                var abilities=new[]{owner.BaseAbility,owner.PassiveAbility}.Concat(owner.Tricks??Array.Empty<TrickDefinition>());
                foreach(var ability in abilities.Where(a=>a!=null))
                foreach(var p in AbilityBalance.Resolve(ability))
                {
                    string effect=ability.EffectId??ability.Id;
                    if(EronyaAbilityParameters.IsRetiredParameter(effect,p.Key)||AbilityBalance.IsRetiredArmorParameter(effect,p.Key))continue;
                    EditorPrefs.SetBool(Preference,true);string es=Parameter(effect,p.Key);
                    EditorPrefs.SetBool(Preference,false);string en=Parameter(effect,p.Key);
                    Assert.IsFalse(string.IsNullOrWhiteSpace(en),effect+"/"+p.Key);
                    Assert.AreNotEqual(ObjectNames.NicifyVariableName(p.Key),es,"Missing Spanish: "+effect+"/"+p.Key);
                    Assert.AreNotEqual(p.Key,es,"Raw key: "+effect+"/"+p.Key);checkedKeys++;
                }
                Assert.AreEqual(saved,EditorJsonUtility.ToJson(character),"Reading translations must not write a character.");
            }
            Assert.Greater(checkedKeys,100);
        }
        [Test] public void EveryVisibleEnumOptionKeepsItsOriginalOrder()
        {
            foreach(var type in new[]{typeof(TargetPolicy),typeof(FormationPreference),typeof(AttackKind),typeof(AbilityTrigger),typeof(EffectTarget),typeof(EffectTrigger),typeof(EffectStacking),typeof(AbilityAreaShape),typeof(UnitFacing)})
            {
                var names=Enum.GetNames(type);var values=Enum.GetValues(type);
                var translated=names.Select(n=>(string)Call("BalanceEditorLabels","EnumName",n,true)).ToArray();
                Assert.AreEqual(names.Length,translated.Distinct().Count(),type.Name);
                for(int i=0;i<names.Length;i++)
                {
                    Assert.IsFalse(string.IsNullOrWhiteSpace(translated[i]));
                    if(names[i]!="Original")Assert.AreNotEqual(ObjectNames.NicifyVariableName(names[i]),translated[i],type.Name+"/"+names[i]);
                    Assert.AreEqual(values.GetValue(i),Enum.Parse(type,names[i]));
                }
            }
        }
        [Test] public void AnimationSummarySwitchesLanguageWithoutChangingDurations()
        {
            var ability=new TrickDefinition{EffectId="popow-dash",Parameters=new[]{new AbilityParameter{Key="travelDuration",Value=1.25f}}};
            var owner=new UnitDefinition{Id="popow",AttackWindup=.3f};
            string before=JsonUtility.ToJson(ability);
            EditorPrefs.SetBool(Preference,true);
            string es=(string)Call("MonsterPouchBalanceInspector","AnimationSummary",ability,owner,.65f);
            EditorPrefs.SetBool(Preference,false);
            string en=(string)Call("MonsterPouchBalanceInspector","AnimationSummary",ability,owner,.65f);
            StringAssert.Contains("Preparación",es);StringAssert.Contains("Preparation",en);
            // The logical movement duration rounds upward to the shared .1 s tick in either language.
            Assert.That(AbilityBalance.Value(ability,"travelDuration"),Is.EqualTo(1.3f).Within(.0001f));
            StringAssert.Contains("1,3 s",es);StringAssert.Contains("1.3 s",en);
            Assert.AreEqual(before,JsonUtility.ToJson(ability));
        }
        [Test] public void EffectCatalogUsesChosenLanguageAndPreservesIds()
        {
            foreach(var effect in EffectCatalog.All)
            {
                int id=(int)effect.Id;
                EditorPrefs.SetBool(Preference,true);
                string es=(string)Call("BalanceEditorLabels","EffectName",effect);
                string helpEs=(string)Call("BalanceEditorLabels","Consumer",effect);
                EditorPrefs.SetBool(Preference,false);
                string en=(string)Call("BalanceEditorLabels","EffectName",effect);
                string helpEn=(string)Call("BalanceEditorLabels","Consumer",effect);
                Assert.AreNotEqual(es,en,effect.Id.ToString());Assert.AreNotEqual(helpEs,helpEn,effect.Id.ToString());
                Assert.AreEqual(id,(int)effect.Id);
                if(effect.Id==RuleEffectId.Triumph)Assert.AreEqual("Triunfo",es);
            }
        }
        [Test] public void ChosenLanguageOverridesOperatingSystemCulture()
        {
            var previousCulture=CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("en-US");EditorPrefs.SetBool(Preference,true);
                Assert.AreEqual("Energía",Parameter("", "energy"));
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("es-BO");EditorPrefs.SetBool(Preference,false);
                Assert.AreEqual("Energy",Parameter("", "energy"));
            }
            finally{CultureInfo.CurrentCulture=previousCulture;}
        }
        [Test] public void QueuedMessagesResolveTheCurrentLanguageWhenDisplayed()
        {
            var field=EditorType("MonsterPouchAuthoredNameControls").GetField("Messages",BindingFlags.NonPublic|BindingFlags.Static);
            var messages=(Dictionary<int,Func<string>>)field.GetValue(null);
            const int key=int.MinValue;
            bool had=messages.TryGetValue(key,out var old);
            try
            {
                messages[key]=()=>(string)Call("BalanceEditorLabels","TranslationError","Local translation timed out; no translation was replaced.");
                EditorPrefs.SetBool(Preference,true);StringAssert.Contains("tiempo de espera",messages[key]());
                EditorPrefs.SetBool(Preference,false);StringAssert.Contains("timed out",messages[key]());
            }
            finally{if(had)messages[key]=old;else messages.Remove(key);}
        }
    }
}
