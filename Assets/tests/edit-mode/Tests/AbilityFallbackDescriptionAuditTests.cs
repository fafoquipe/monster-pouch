using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class AbilityFallbackDescriptionAuditTests
    {
        static IEnumerable<KeyValuePair<string,TrickDefinition>> Slots(UnitDefinition unit)
        {
            yield return new KeyValuePair<string,TrickDefinition>("base",unit.BaseAbility);
            yield return new KeyValuePair<string,TrickDefinition>("passive",unit.PassiveAbility);
            for(int i=0;i<(unit.Tricks?.Length??0);i++)yield return new KeyValuePair<string,TrickDefinition>("trick-"+(i+1),unit.Tricks[i]);
            yield return new KeyValuePair<string,TrickDefinition>("monster-upgrade",unit.MonsterUpgrade);
        }
        static bool Exists(TrickDefinition ability)=>ability!=null&&!string.IsNullOrWhiteSpace(ability.EffectId??ability.Id);
        static string Cell(string text)=>(text??string.Empty).Replace("\t","\\t").Replace("\r","\\r").Replace("\n","\\n");
        [Test]public void ExportAllDocumentedSlotsThroughTheExactCommonRouteAndReportEveryFailureTogether()
        {
            var units=DocumentedRoster.CreateAll();Assert.AreEqual(45,units.Length);
            var failures=new List<string>();var report=new StringBuilder("unit\tslot\teffect\tsource\tresolved parameters\tresult\n");int count=0;
            foreach(var unit in units)
            {
                string before=JsonUtility.ToJson(unit);
                foreach(var slot in Slots(unit).Where(p=>Exists(p.Value)))
                {
                    count++;string text=null,error=null;var ability=slot.Value;string key=unit.Id+"/"+slot.Key+"/"+(ability.EffectId??ability.Id);
                    try{text=AbilityBalance.Description(ability,unit);}catch(Exception exception){error=exception.ToString();}
                    if(error!=null||string.IsNullOrWhiteSpace(text)||text.Contains("{")||text.Contains("}"))failures.Add(key+": "+(error??text??"empty"));
                    string parameters=string.Empty;try{parameters=string.Join(", ",AbilityBalance.Resolve(ability).Select(p=>p.Key+"="+p.Value));}catch(Exception exception){parameters=exception.Message;}
                    report.AppendLine(Cell(unit.Id)+"\t"+slot.Key+"\t"+Cell(ability.EffectId??ability.Id)+"\t"+Cell(ability.Description)+"\t"+Cell(parameters)+"\t"+Cell(error??text));
                }
                // The playable attack uses its actual shared local route, rather
                // than pretending a raw attack template is a TrickDefinition.
                string basic=LocalGameUI.BasicAttackDetailText(new OwnedUnit(unit));
                if(string.IsNullOrWhiteSpace(basic)||basic.Contains("{"))failures.Add(unit.Id+"/basic: "+basic);
                report.AppendLine(Cell(unit.Id)+"\tbasic\t\t"+Cell(unit.BasicAttackDescription)+"\t\t"+Cell(basic));
                Assert.AreEqual(before,JsonUtility.ToJson(unit),unit.Id+": audit must not modify source definitions");
            }
            string directory=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/description-fallback-audit");Directory.CreateDirectory(directory);
            string path=Path.Combine(directory,"documented-all-common-route.tsv");File.WriteAllText(path,report.ToString());
            TestContext.WriteLine("Exported "+count+" common-route ability/passive/Trick slots and "+units.Length+" playable attacks: "+path);
            Assert.IsEmpty(failures,string.Join("\n\n",failures));
        }
        [Test]public void CreateDocumentedUsesTheSameFactoryAndCommonDescriptionResults()
        {
            var config=MatchConfig.CreateDocumented();
            try
            {
                var direct=DocumentedRoster.CreateAll();CollectionAssert.AreEqual(direct.Select(u=>u.Id),config.Units.Select(u=>u.Id));
                for(int i=0;i<direct.Length;i++)
                {
                    var a=Slots(direct[i]).ToArray();var b=Slots(config.Units[i]).ToArray();Assert.AreEqual(a.Length,b.Length);
                    for(int j=0;j<a.Length;j++)Assert.AreEqual(AbilityBalance.Description(a[j].Value,direct[i]),AbilityBalance.Description(b[j].Value,config.Units[i]),direct[i].Id+"/"+a[j].Key);
                }
            }
            finally{Object.DestroyImmediate(config);}
        }
        [TestCase("protectora-del-mausoleo",-1,"mirrorPercent",37f)]
        [TestCase("protectora-del-mausoleo",0,"reduction",31f)]
        [TestCase("protectora-del-mausoleo",1,"mirrorPercent",41f)]
        [TestCase("protectora-del-mausoleo",2,"extraDuration",1.3f)]
        [TestCase("dagata",0,"duration",2.5f)]
        [TestCase("la-minera",1,"shield",23f)]
        [TestCase("la-minera",2,"damage",17f)]
        public void MigratedFallbacksUseEditedCurrentParameterValues(string id,int slot,string key,float value)
        {
            var unit=DocumentedRoster.CreateAll().Single(u=>u.Id==id);var ability=slot<0?unit.BaseAbility:unit.Tricks[slot];string source=ability.Description;
            ability.Parameters=AbilityBalance.Resolve(ability).Select(p=>new AbilityParameter{Key=p.Key,Value=p.Key==key?value:p.Value}).ToArray();
            string text=AbilityBalance.Description(ability,unit);
            Assert.That(text,Does.Contain(value.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture)).And.Not.Contain("{"));Assert.AreEqual(source,ability.Description);
        }
        [Test]public void CompositeFallbacksReadActualOwnerPayloadsWithoutResurrectingRetiredParameters()
        {
            var ignar=DocumentedRoster.CreateAll().Single(u=>u.Id=="legionario");
            var payload=ignar.Effects.Escalator.SelectMany(p=>p.Payloads).Single(p=>p.Effect==RuleEffectId.Enrage);
            payload.Amount=23;payload.MaxStacks=18;payload.AdditionalStacks=8;
            Assert.That(AbilityBalance.Description(ignar.PassiveAbility,ignar),Does.Contain("+23 %").And.Contain("18").And.Not.Contain("{"));
            Assert.That(AbilityBalance.Description(ignar.Tricks[0],ignar),Does.Contain("+8").And.Not.Contain("{"));
            var dagata=DocumentedRoster.CreateAll().Single(u=>u.Id=="dagata");
            dagata.Effects.Alarde.Single(p=>p.RequiredTrick==2).Payloads.Single(p=>p.Effect==RuleEffectId.Enrage).Amount=13;
            Assert.That(AbilityBalance.Description(dagata.Tricks[2],dagata),Does.Contain("+13 %").And.Not.Contain("{"));
        }
        [Test]public void UnknownLegitimatePlaceholdersRemainVisibleInsteadOfBecomingInventedNumbers()
        {
            var custom=new TrickDefinition{EffectId="custom-description-contract",Description="Escudo propio: {legitimateCustomShield}."};
            Assert.AreEqual(custom.Description,AbilityBalance.Description(custom));
            var unit=DocumentedRoster.CreateAll().Single(u=>u.Id=="protectora-del-mausoleo");var ability=unit.BaseAbility;
            foreach(string unknown in new[]{"legitimateCustomShield","legitimate_custom_shield","legitimate-custom-shield"})
            {
                ability.Description="Nueva mecánica {"+unknown+"}, conservando {shield}.";
                string text=AbilityBalance.Description(ability,unit);
                Assert.That(text,Does.Contain("{"+unknown+"}").And.Contain("{shield}"),"A mixed unknown/retired template must remain diagnosable.");
            }
            ability.Parameters=new[]{new AbilityParameter{Key="legitimateCustomShield",Value=99}};
            Assert.Throws<ArgumentException>(()=>AbilityBalance.Description(ability,unit),"The fallback migration cannot bypass canonical parameter validation.");
        }
    }
}
