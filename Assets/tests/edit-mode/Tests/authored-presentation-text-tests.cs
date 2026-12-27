using System;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class AuthoredPresentationTextTests
{
    [Test] public void EditorFieldsSurviveSaveCopyAndReachBothUiLanguagesWithoutRenamingIds()
    {
        string prefix="Assets/__authored-name-test-"+Guid.NewGuid().ToString("N");
        string attackPath=prefix+"-attack.asset",abilityPath=prefix+"-ability.asset",characterPath=prefix+"-character.asset";
        try
        {
            var attack=ScriptableObject.CreateInstance<CharacterAttack>();attack.DisplayName="Legacy attack retained";attack.Damage=3;attack.Range=1;attack.Interval=1;attack.Windup=.1f;
            var ability=ScriptableObject.CreateInstance<CharacterAbility>();
            ability.Definition=new TrickDefinition{Id="opaque-test",EffectId="opaque-test",Name="Legacy ability retained",Trigger=AbilityTrigger.Energy};
            var character=ScriptableObject.CreateInstance<CharacterDefinition>();character.InitializeIdentity("authored-name-test");
            character.General.DisplayName="Nombre propio";character.Attack=attack;character.Ability=ability;character.Upgrades=new[]{ability,ability,ability};
            AssetDatabase.CreateAsset(attack,attackPath);AssetDatabase.CreateAsset(ability,abilityPath);AssetDatabase.CreateAsset(character,characterPath);
            string guid=AssetDatabase.AssetPathToGUID(characterPath);
            var a=new SerializedObject(attack);a.FindProperty("DisplayNameEs").stringValue="Golpe elegido";a.FindProperty("DisplayNameEn").stringValue="Chosen strike";a.ApplyModifiedPropertiesWithoutUndo();
            var d=new SerializedObject(ability);d.FindProperty("Definition.NameEs").stringValue="Eco elegido";d.FindProperty("Definition.NameEn").stringValue="Chosen echo";d.ApplyModifiedPropertiesWithoutUndo();
            AssetDatabase.SaveAssetIfDirty(attack);AssetDatabase.SaveAssetIfDirty(ability);AssetDatabase.SaveAssetIfDirty(character);
            AssetDatabase.ImportAsset(characterPath,ImportAssetOptions.ForceSynchronousImport|ImportAssetOptions.ForceUpdate);
            var loaded=AssetDatabase.LoadAssetAtPath<CharacterDefinition>(characterPath);var runtime=loaded.CreateRuntimeDefinition();
            Assert.AreEqual("Golpe elegido",GameText.BasicAttackName(runtime,true));Assert.AreEqual("Chosen strike",GameText.BasicAttackName(runtime,false));
            Assert.AreEqual("Eco elegido",GameText.AbilityName(runtime.BaseAbility,true));Assert.AreEqual("Chosen echo",GameText.AbilityName(runtime.BaseAbility,false));
            Assert.AreEqual("opaque-test",runtime.BaseAbility.Id);Assert.AreEqual("opaque-test",runtime.BaseAbility.EffectId);Assert.AreEqual(AbilityTrigger.Energy,runtime.BaseAbility.Trigger);
            Assert.AreEqual("Legacy attack retained",runtime.BasicAttackName);Assert.AreEqual("Legacy ability retained",runtime.BaseAbility.Name);
            Assert.AreEqual(guid,AssetDatabase.AssetPathToGUID(characterPath));Assert.AreEqual("Nombre propio",runtime.DisplayName);Assert.AreEqual(3,runtime.Damage);
            runtime.BaseAbility.NameEs="Otro nombre";Assert.AreEqual("Eco elegido",loaded.Ability.Definition.NameEs,"Runtime edits cannot rewrite authored data.");
        }
        finally{AssetDatabase.DeleteAsset(characterPath);AssetDatabase.DeleteAsset(abilityPath);AssetDatabase.DeleteAsset(attackPath);}
    }
    [Test] public void NewEmptyNameUsesASlotPlaceholderAndNeverLeaksATechnicalId()
    {
        var ability=new TrickDefinition{Id="private-technical-id",EffectId="private-technical-id"};
        foreach(bool es in new[]{true,false})Assert.That(GameText.AbilityName(ability,es),Does.Not.Contain("private-technical-id"));
        ability.NameEs="Nombre autoral";ability.NameEn="Authored name";
        Assert.AreEqual("Nombre autoral",GameText.AbilityName(ability,true));Assert.AreEqual("Authored name",GameText.AbilityName(ability,false));
        ability.NameEn="Moonkens · 0,1";Assert.AreEqual("Moonkens · 0,1",GameText.AbilityName(ability,false),"Author-selected names bypass currency/text rewrites.");
    }
    [Test] public void TranslationPolicyUpdatesOnlyEmptyOrUnchangedPreviousAutomaticTargets()
    {
        Assert.IsTrue(AuthoredNameTranslationPolicy.CanApply("nuevo","nuevo","","",""));
        Assert.IsTrue(AuthoredNameTranslationPolicy.CanApply("nuevo","nuevo","old auto","old auto","old auto"));
        Assert.IsFalse(AuthoredNameTranslationPolicy.CanApply("nuevo","nuevo","manual","manual","old auto"));
        Assert.IsFalse(AuthoredNameTranslationPolicy.CanApply("nuevo","edited again","","",""));
        Assert.IsFalse(AuthoredNameTranslationPolicy.CanApply("nuevo","nuevo","old auto","manual during translation","old auto"));
    }
    [TestCase("Daño: 0. Alcance: 3.","Alcance: 3.")]
    [TestCase("Escudo: 0, Duración: 0,1 s.","Duración: 0,1 s.")]
    [TestCase("Damage: 0; Duration: 0.1s.","Duration: 0.1s.")]
    [TestCase("Cura: 10.\nQuemadura: 0.\nDuración: 0,1 s.","Cura: 10.\nDuración: 0,1 s.")]
    public void ZeroStatisticsDoNotEraseSiblingEffectsOrDecimals(string input,string expected)=>Assert.AreEqual(expected,PlayerFacingDescription.Clean(input));
    [TestCase("Duración: 39,9 s. Daño: 5.","Duración: 39,9 s. Daño: 5.")]
    [TestCase("Duración: 40 s. Daño: 5.","Daño: 5.")]
    [TestCase("Escudo: 10 · Duration: 400 s · Interval: 40 s","Escudo: 10 Interval: 40 s")]
    [TestCase("For 40 seconds, shield: 10.","shield: 10.")]
    [TestCase("Preparation duration: 40 s. Recovery: 45 s.","Preparation duration: 40 s. Recovery: 45 s.")]
    [TestCase("Recarga: 40 s. Preparación: 40 s. Duración: 45 s.","Recarga: 40 s. Preparación: 40 s.")]
    [TestCase("Invulnerabilidad: 40 s. Daño: 7.","Invulnerabilidad Daño: 7.")]
    [TestCase("Stun for 40 seconds once per enemy.","Stun once per enemy.")]
    [TestCase("Intervalo: 0,5 s. Duración: 40 s.","Intervalo: 0,5 s.")]
    [TestCase("Duración: 40 s. Intervalo: 0,5 s.","Intervalo: 0,5 s.")]
    [TestCase("cada 40 s durante 50 s","cada 40 s")]
    [TestCase("cada 40 s durante 0 s","cada 40 s")]
    public void RoundLongEffectDurationIsHiddenWithoutHidingOtherTimers(string input,string expected)=>Assert.AreEqual(expected,PlayerFacingDescription.Clean(input));
    [Test] public void DisplayDurationPolicyUsesTheSharedRuntimeClassifier()
    {
        Assert.IsTrue(PlayerFacingDescription.ShouldShowDuration("duration",39.9f));
        Assert.IsFalse(PlayerFacingDescription.ShouldShowDuration("duration",40));Assert.IsFalse(PlayerFacingDescription.ShouldShowDuration("boostDuration",400));
        foreach(string key in new[]{"castDuration","holdDuration","recoveryDuration","travelDuration","stationarySeconds","entryDuration","interval"})
            Assert.IsTrue(PlayerFacingDescription.ShouldShowDuration(key,400),key);
        var ability=new TrickDefinition{Parameters=new[]{new AbilityParameter{Key="interval",Value=40},new AbilityParameter{Key="duration",Value=50},new AbilityParameter{Key="castDuration",Value=45}}};
        string prepared=PlayerFacingDescription.PrepareTemplate(ability,"Cada {interval} s durante {duration} s. Preparación: {castDuration} s.");
        Assert.That(prepared,Does.Contain("{interval}").And.Contain("{castDuration}").And.Not.Contain("{duration}"));
    }
    [TestCase(true)] [TestCase(false)] public void WaveSummaryKeepsItsRangeWidthDamageAndStunWithoutFlightImplementation(bool spanish)
    {
        var ability=new TrickDefinition{Id="maestro-de-las-mareas-oleaje",EffectId="maestro-de-las-mareas-oleaje",Parameters=new[]{
            new AbilityParameter{Key="width",Value=3},new AbilityParameter{Key="length",Value=8},new AbilityParameter{Key="waveSpeed",Value=17},
            new AbilityParameter{Key="damage",Value=5},new AbilityParameter{Key="stunDuration",Value=2}}};
        string text=GameText.AbilityDescription(ability,null,spanish);
        Assert.That(text,Does.Contain("3").And.Contain("8").And.Contain("5").And.Contain("2").And.Not.Contain("17"));
        Assert.That(text.ToLowerInvariant(),Does.Not.Contain("casillas/s").And.Not.Contain("tiles/s").And.Not.Contain("projectile speed").And.Not.Contain("velocidad de vuelo"));
    }
    [Test] public void ParentheticalDesignNotesStayInTheSourceButNeverReachTheVisibleDescription()
    {
        const string source="Daño: 5. (NOTA INTERNA: aceleración 99)\nDuración: 0,1 s. (nota (anidada))";
        string visible=PlayerFacingDescription.Clean(source);
        Assert.That(visible,Does.Contain("Daño: 5").And.Contain("0,1").And.Not.Contain("NOTA").And.Not.Contain("99").And.Not.Contain("anidada"));
        Assert.That(source,Does.Contain("NOTA INTERNA"),"Only the presentation copy is filtered.");
    }
}
