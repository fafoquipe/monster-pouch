using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
 public sealed class RosterSheetTextTests
 {
  [TestCase("anuik","anuik-second-revive,anuik-bounce,anuik-revive-impact")]
  [TestCase("gochan","gochan-burn,gochar-expanded-leaf,gochan-anti-heal")]
  [TestCase("jazar","jazzy-potent-slow,jazzy-wide-barrels,jazzy-extra-barrels")]
  [TestCase("kayon","wudo-extra-dolls,wudo-reinforced-dolls,wudo-doll-legacy")]
  public void TrickSheetOrderPreservesPurchasedSlotsArtworkAndAnimation(string id,string ordered)
  {
   string[] expected=ordered.Split(',');
   var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");
   var saved=asset.CreateRuntimeDefinition();
   foreach(var unit in new[]{DocumentedRoster.CreateAll().Single(d=>d.Id==id),saved})
   {
    var slots=unit.TrickDisplayOrder();
    var owned=new OwnedUnit(unit);
    owned.Tricks[1]=true;
    var displayed=LobbyCharacterSheet.Skills(unit).Where(skill=>skill.Index>=0).ToArray();
    CollectionAssert.AreEqual(expected,displayed.Select(skill=>skill.Ability.EffectId));
    CollectionAssert.AreEqual(slots,displayed.Select(skill=>skill.Index));
    Assert.AreSame(unit.Tricks[1],displayed.Single(skill=>owned.Tricks[skill.Index]).Ability);
    foreach(var skill in displayed)
    {
     var icon=SkillArtworkSlots.Enumerate(unit).Single(binding=>binding.EffectId==skill.Ability.EffectId);
     Assert.AreEqual("trick"+(skill.Index+1),icon.Slot);
     Assert.AreEqual(skill.Ability.Cost,owned.TrickPrice(skill.Index));
    }
   }
   var panel=Type.GetType("CharacterAnimationPanel, Assembly-CSharp-Editor");
   var animations=(Array)panel.GetMethod("Slots").Invoke(null,new object[]{asset,true});
   var tricks=animations.Cast<object>().Where(slot=>(int)slot.GetType().GetField("Index").GetValue(slot)>=0).ToArray();
   Assert.AreEqual(expected.Length,tricks.Length);
   for(int i=0;i<tricks.Length;i++)
   {
    var slot=tricks[i];var type=slot.GetType();
    Assert.AreEqual(expected[i],type.GetField("Kind").GetValue(slot));
    int index=(int)type.GetField("Index").GetValue(slot);
    Assert.AreSame(asset.Upgrades[index],type.GetField("Source").GetValue(slot));
    StringAssert.StartsWith("Trick "+(i+1)+" · ",(string)type.GetField("Title").GetValue(slot));
   }
  }

  [Test] public void TrickSheetKeepsCustomAndLegacySlotsSelectable()
  {
   var unit=new UnitDefinition{Id="anuik",Tricks=new[]{new TrickDefinition{Id="custom"},null,new TrickDefinition{Id="anuik-bounce"}}};
   CollectionAssert.AreEqual(new[]{2,0,1},unit.TrickDisplayOrder());
   unit.Tricks=null;
   Assert.IsEmpty(unit.TrickDisplayOrder());
  }

  [Test] public void DisplacementUnitsUseNaturalSingularAndPluralInBothLanguages()
  {
   var d=DocumentedRoster.CreateAll().Single(x=>x.Id=="cael");
   StringAssert.Contains("EMPUJE: 1 casilla.",GameText.AbilityDescription(d.BaseAbility,d,true));
   StringAssert.Contains("PUSH: 1 tile.",GameText.AbilityDescription(d.BaseAbility,d,false));
   d.BaseAbility.Parameters.Single(p=>p.Key=="pushCells").Value=2;
   StringAssert.Contains("EMPUJE: 2 casillas.",GameText.AbilityDescription(d.BaseAbility,d,true));
   StringAssert.Contains("PUSH: 2 tiles.",GameText.AbilityDescription(d.BaseAbility,d,false));
  }
  static void Valid(string s,string key){Assert.IsNotEmpty(s,key);Assert.False(Regex.IsMatch(s,@"[{}()]|\d\s*[×x]\s*\d|\b(?:alcance|range|anchura|width|preparación|preparation)\s*:",RegexOptions.IgnoreCase),key+"\n"+s);Assert.False(Regex.IsMatch(s.Split('\n')[0],@"\d"),key+"\n"+s);Assert.False(Regex.IsMatch(s,@"en el área|in the area",RegexOptions.IgnoreCase),key);}
  [Test] public void All44DefaultAndSavedSlotsUseBilingualSheetCopyThroughRealConsumers()
  {
   bool language=GameText.Spanish;bool editor=EditorPrefs.GetBool("MonsterPouch.Balance.Spanish",false);
   var preview=Type.GetType("MonsterPouchBalanceInspector, Assembly-CSharp-Editor").GetMethod("DescriptionPreview",BindingFlags.Public|BindingFlags.Static);
   var report=new StringBuilder();int tricks=0;
   try {foreach(bool saved in new[]{false,true})foreach(var fallback in DocumentedRoster.CreateAll())
   {
    var asset=saved?Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+fallback.Id+"/Character"):null;
    if(saved)Assert.IsNotNull(asset,fallback.Id);var d=saved?asset.CreateRuntimeDefinition():fallback;
    var config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=new[]{d};
    try {foreach(bool es in new[]{true,false})
    {
     GameText.SetLanguage(es);EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",es);
     var owned=new OwnedUnit(d);string basic=LocalGameUI.BasicAttackDetailText(owned);Valid(basic,d.Id+" basic");
     report.AppendLine((saved?"saved":"default")+"\t"+d.Id+"\tbasico\t"+(es?"es":"en")+"\t"+basic.Replace("\n","\\n"));
     var so=new SerializedObject(config);var owner=so.FindProperty("Units").GetArrayElementAtIndex(0);
     for(int slot=-2;slot<3;slot++)
     {
      var a=slot==-2?d.BaseAbility:slot==-1?d.PassiveAbility:d.Tricks[slot];if(a==null||string.IsNullOrWhiteSpace(a.EffectId??a.Id))continue;
      string text=GameText.AbilityDescription(a,d,es);Valid(text,d.Id+" "+slot);
      Assert.AreEqual(text,LocalGameUI.AbilityDetailText(owned,a),"battle/lobby");
      string property=slot==-2?"BaseAbility":slot==-1?"PassiveAbility":"Tricks";
      var p=owner.FindPropertyRelative(property);if(slot>=0)p=p.GetArrayElementAtIndex(slot);
      Assert.AreEqual(text,(string)preview.Invoke(null,new object[]{p,owner}),"serialized inspector "+d.Id+" "+slot);
      Valid(GameText.AbilityDescription(new TrickDefinition{Id=a.Id,EffectId=a.EffectId},null,es),d.Id+" ownerless "+slot);
      report.AppendLine((saved?"saved":"default")+"\t"+d.Id+"\t"+slot+"\t"+(es?"es":"en")+"\t"+text.Replace("\n","\\n"));
      if(es&&slot>=0)tricks++;
     }
    }} finally{Object.DestroyImmediate(config);}
   }
   Assert.AreEqual(264,tricks,"132 Tricks in each of the two real roster sources");
   string path=Path.Combine("Logs","local-validation","textos-44");Directory.CreateDirectory(path);File.WriteAllText(Path.Combine(path,"native-all-slots.tsv"),report.ToString());
   }finally{GameText.SetLanguage(language);EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",editor);}
  }
  [Test] public void SerializedInspectorKeepsPendingCompoundOrderTriggersTargetsAndScopes()
  {
   var d=DocumentedRoster.CreateAll().Single(x=>x.Id=="sepora");
   d.Effects.Alarde=new[]{new CompositeEffectProfile{Enabled=true,RequiredTrick=2,Trigger=EffectTrigger.Kills,Every=3,Charges=7,LifetimeSeconds=13,Payloads=new[]{new EffectPayload{Effect=RuleEffectId.DamageAdd,Amount=11,DamageScope=EffectDamageScope.Basic,Target=EffectTarget.AlliesInArea,DurationSeconds=2,Stacking=EffectStacking.Accumulate,MaxStacks=4},new EffectPayload{Effect=RuleEffectId.Regeneration,Amount=17,Target=EffectTarget.Self,DurationSeconds=5,IntervalSeconds=.5f}}}};
   var config=ScriptableObject.CreateInstance<MatchConfig>();config.Units=new[]{d};bool lang=GameText.Spanish;bool editor=EditorPrefs.GetBool("MonsterPouch.Balance.Spanish",false);
   try {
    var so=new SerializedObject(config);var owner=so.FindProperty("Units").GetArrayElementAtIndex(0);var a=owner.FindPropertyRelative("Tricks").GetArrayElementAtIndex(2);
    // Pending values have not been applied to the object; preview must use them immediately.
    owner.FindPropertyRelative("Effects").FindPropertyRelative("Alarde").GetArrayElementAtIndex(0).FindPropertyRelative("Charges").intValue=9;
    var method=Type.GetType("MonsterPouchBalanceInspector, Assembly-CSharp-Editor").GetMethod("DescriptionPreview");
    foreach(bool es in new[]{true,false}){
     GameText.SetLanguage(es);EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",es);string result=(string)method.Invoke(null,new object[]{a,owner});
     StringAssert.Contains(es?"a los aliados en un área":"to allies in an area",result);StringAssert.Contains(es?"Daño básico adicional: +11":"Additional basic damage: +11",result);
     StringAssert.Contains(es?"Activaciones máximas por ronda: 9":"Maximum activations per round: 9",result);StringAssert.Contains("0.5 s",result);
     Assert.Less(result.IndexOf(es?"DAÑO SUMADO":"ADDED DAMAGE"),result.IndexOf(es?"REGENERACIÓN":"REGENERATION"));
    }
   }finally{GameText.SetLanguage(lang);EditorPrefs.SetBool("MonsterPouch.Balance.Spanish",editor);Object.DestroyImmediate(config);}
  }
 }
}
