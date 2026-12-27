using System;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using MonsterPouch.Gameplay.Characters;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class BasicEffectDescriptionTests
    {
        static BasicEffectAssignment Entry(RuleEffectId id,float amount=1,float duration=2)=>new BasicEffectAssignment{Payload=new EffectPayload{Effect=id,Amount=amount,DurationSeconds=duration}};
        static UnitDefinition Unit()=>DocumentedRoster.CreateJazar();
        static string Basic(UnitDefinition d,bool es)=>PlayerDescriptionFormatter.Plain(PlayerFacingDescription.Clean(SheetDescriptionCatalog.Basic(new OwnedUnit(d),es)),d,es);
        [TestCase(true)] [TestCase(false)]public void AuthoredOrderAndDeletingTheLastEffectAreAuthoritative(bool es)
        {
            var d=Unit();d.BasicSlowPercent=91;d.BasicSlowDuration=3;d.BasicBurnDamage=87;d.BasicBurnDuration=4;
            d.BasicEffectsAuthored=true;d.BasicEffects=new[]{Entry(RuleEffectId.Stun,1,2.5f),Entry(RuleEffectId.Poison,7,3)};
            string text=Basic(d,es),stun=es?"ATURDIMIENTO":"STUN",poison=es?"ENVENENAMIENTO":"POISON";
            Assert.Less(text.IndexOf(stun,StringComparison.Ordinal),text.IndexOf(poison,StringComparison.Ordinal));
            Array.Reverse(d.BasicEffects);text=Basic(d,es);Assert.Less(text.IndexOf(poison,StringComparison.Ordinal),text.IndexOf(stun,StringComparison.Ordinal));
            d.BasicEffects=new[]{d.BasicEffects[1]};Assert.That(Basic(d,es),Does.Not.Contain(poison));
            d.BasicEffects=Array.Empty<BasicEffectAssignment>();text=Basic(d,es);
            Assert.That(text,Does.Not.Contain(stun).And.Not.Contain(poison).And.Not.Contain("91").And.Not.Contain("87"));
            Assert.That(text,Does.Contain(es?"Daño:":"Damage:"));
        }
        [TestCase(true)] [TestCase(false)]public void DestinationsChangePlayerCopyWithoutPrintingGeometry(bool es)
        {
            var entry=Entry(RuleEffectId.Stun);entry.Area.Shape=AbilityAreaShape.Cross;entry.Area.UpDepth=19;entry.Orientation=BasicEffectOrientation.QuarterTurn;
            string one=BasicEffectDescriptions.Describe(new[]{entry},es);entry.Destination=BasicEffectDestination.Area;
            string area=BasicEffectDescriptions.Describe(new[]{entry},es);entry.Destination=BasicEffectDestination.Ground;entry.GroundDuration=40;entry.GroundInterval=.5f;
            string ground=BasicEffectDescriptions.Describe(new[]{entry},es);
            Assert.AreNotEqual(one,area);Assert.AreNotEqual(area,ground);
            Assert.That(area,Does.Contain(es?"en un área":"in an area"));Assert.That(ground,Does.Contain(es?"suelo":"ground").And.Contain("0.5 s"));
            Assert.That(one+area+ground,Does.Not.Contain("19").And.Not.Contain("40 s").And.Not.Contain("×").And.Not.Contain("Cross").And.Not.Contain("cruz"));
        }
        [TestCase(true)] [TestCase(false)]public void PayloadNamesColorsAndZeroRoundDurationsUseCommonRules(bool es)
        {
            var entries=new[]{Entry(RuleEffectId.Slow,0,40),Entry(RuleEffectId.Enrage,0,40),Entry(RuleEffectId.Antidote,0,40)};
            entries[1].Payload.SecondaryAmount=23;
            string plain=BasicEffectDescriptions.Describe(entries,es),rich=PlayerDescriptionFormatter.Rich(plain,new Color(.75f,.90f,1));
            Assert.That(plain,Does.Not.Contain(": 0").And.Not.Contain("+0").And.Not.Contain("40").And.Contain("23 %"));
            Assert.That(plain,Does.Not.Contain(es?"RALENTIZACIÓN":"SLOW").And.Contain(es?"ENFADO":"ENRAGE").And.Contain(es?"ANTÍDOTO":"ANTIDOTE"));
            Assert.That(rich,Does.Contain("<color=#"));Assert.AreEqual(plain,PlayerDescriptionFormatter.WithoutMarkup(rich));
        }
        [TestCase(true)] [TestCase(false)]public void UneditedLegacyRetainsSheetOrderAndNames(bool es)
        {
            var d=DocumentedRoster.CreateAll().Single(u=>u.Id=="alboguera");d.BasicEffectsAuthored=false;d.BasicEffects=new[]{Entry(RuleEffectId.Stun)};
            string text=Basic(d,es);Assert.Less(text.IndexOf(es?"PERFORACIÓN":"PIERCING",StringComparison.Ordinal),text.IndexOf(es?"CURACIÓN":"HEALING",StringComparison.Ordinal));
            Assert.That(text,Does.Not.Contain(es?"ATURDIMIENTO":"STUN"));
        }
        [Test]public void EditorMoveAndRemoveIncludingLastEntryReachTheRealPlayerFormatter()
        {
            var source=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/hymay/Character");string saved=JsonUtility.ToJson(source.Attack);
            var copy=Object.Instantiate(source.Attack);
            try
            {
                copy.EffectsAuthored=true;copy.BasicEffects=Array.Empty<BasicEffectAssignment>();
                var editor=Type.GetType("MonsterPouchBasicEffectsEditor, Assembly-CSharp-Editor");Assert.NotNull(editor);
                editor.GetMethod("Add").Invoke(null,new object[]{copy,RuleEffectId.Stun,BasicEffectDestination.OneTarget});
                editor.GetMethod("Add").Invoke(null,new object[]{copy,RuleEffectId.Slow,BasicEffectDestination.Area});
                copy.BasicEffects[1].Payload.Amount=35;
                editor.GetMethod("Move").Invoke(null,new object[]{copy,1,0});
                var unit=source.CreateRuntimeDefinition();copy.Apply(unit);string text=Basic(unit,true);
                Assert.Less(text.IndexOf("RALENTIZACIÓN",StringComparison.Ordinal),text.IndexOf("ATURDIMIENTO",StringComparison.Ordinal));
                Assert.That(text,Does.Contain("35").And.Contain("en un área"));
                editor.GetMethod("Remove").Invoke(null,new object[]{copy,1});editor.GetMethod("Remove").Invoke(null,new object[]{copy,0});
                copy.Apply(unit);Assert.IsTrue(unit.BasicEffectsAuthored);Assert.IsEmpty(unit.BasicEffects);
                Assert.That(Basic(unit,true),Does.Not.Contain("ATURDIMIENTO").And.Not.Contain("RALENTIZACIÓN"));
                Assert.AreEqual(saved,JsonUtility.ToJson(source.Attack));
            }
            finally{Object.DestroyImmediate(copy);}
        }
    }
}
