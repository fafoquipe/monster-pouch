using System;
using System.Text.RegularExpressions;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class DescriptionNameBoundaryTests
    {
        [TestCase(true)] [TestCase(false)]public void EditableNamesKeepCaseAndEffectWordsStayOutsideTheirColorSpans(bool es)
        {
            var d=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/hymay/Character").CreateRuntimeDefinition();
            var pairs=new[]{new[]{"Tirón aturdidor","Stunning Pull"},new[]{"ATURDIMIENTO","STUN"},new[]{"Cura y ENFADO","HEAL and PULL"},new[]{"SUPER ATURDIMIENTO","SUPER STUN"}};
            var go=new GameObject("name-effect-boundary",typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));
            try
            {
                foreach(var pair in pairs)
                {
                    d.BaseAbility.NameEs=pair[0];d.BaseAbility.NameEn=pair[1];string name=pair[es?0:1],verb=es?" gana ":" gains ",effect=es?"MOLESTIA":"FOCUS";
                    var content=GameText.AbilityDescriptionContent(d.Tricks[0],d,es);string plain=GameText.AbilityDescription(d.Tricks[0],d,es);
                    Assert.AreEqual(plain,content.Plain);StringAssert.StartsWith(name+verb+effect+".",plain);
                    foreach(var background in new[]{new Color(.75f,.90f,1),new Color(.08f,.11f,.15f)})
                    {
                        string rich=PlayerDescriptionFormatter.Rich(content,background);
                        StringAssert.StartsWith(name+verb+"<color=#",rich);
                        Assert.AreEqual(1,Regex.Matches(rich,"<color=").Count,"Only the semantic FOCUS effect has a color span.");
                        Assert.AreEqual(plain,PlayerDescriptionFormatter.WithoutMarkup(rich));
                        var label=go.GetComponent<Text>();PlayerDescriptionFormatter.Set(label,content,background);
                        Assert.IsTrue(label.supportRichText);Assert.AreEqual(rich,label.text);
                    }
                }
            }
            finally{Object.DestroyImmediate(go);}
        }
        [TestCase(true)] [TestCase(false)]public void IdenticalNameAndEffectWordsHaveDifferentSemanticRoles(bool es)
        {
            var owner=new UnitDefinition{BaseAbility=new TrickDefinition{NameEs="ATURDIMIENTO",NameEn="STUN"}};
            string word=es?"ATURDIMIENTO":"STUN",verb=es?" gana ":" gains ";
            var content=PlayerDescriptionFormatter.Content("SUPER"+verb+word+".",owner,es);
            string rich=PlayerDescriptionFormatter.Rich(content,Color.white);
            Assert.AreEqual(word+verb+word+".",content.Plain);
            StringAssert.StartsWith(word+verb+"<color=#",rich);Assert.AreEqual(1,Regex.Matches(rich,"<color=").Count);
        }
        [TestCase(true)] [TestCase(false)]public void PassiveReferenceDoesNotReclassifyItsCustomName(bool es)
        {
            var passive=new TrickDefinition{Id="passive-name-test",NameEs="ENFADO CURA",NameEn="STUN HEAL"};
            var owner=new UnitDefinition{PassiveAbility=passive};
            var content=PlayerDescriptionFormatter.Content(es?"PASIVA gana ATURDIMIENTO.":"PASSIVE gains STUN.",owner,es);
            string name=GameText.AbilityName(passive,es),rich=PlayerDescriptionFormatter.Rich(content,Color.white);
            StringAssert.StartsWith(name+(es?" gana ":" gains ")+"<color=#",rich);
            Assert.AreEqual(content.Plain,PlayerDescriptionFormatter.WithoutMarkup(rich));
        }
        [TestCase(true)] [TestCase(false)]public void CustomCharacterNameIsNotAnEffectEvenWhenItsWordsMatchEffects(bool es)
        {
            var d=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/hymay/Character").CreateRuntimeDefinition();
            d.DisplayName=es?"CURA ATURDIMIENTO":"HEAL STUN";
            var content=GameText.AbilityDescriptionContent(d.BaseAbility,d,es);string rich=PlayerDescriptionFormatter.Rich(content,Color.white);
            StringAssert.StartsWith(d.DisplayName+(es?" atrae":" draws"),rich);
            Assert.AreEqual(content.Plain,PlayerDescriptionFormatter.WithoutMarkup(rich));
            Assert.AreEqual(3,Regex.Matches(rich,"<color=").Count,"Only PULL and the two semantic STUN occurrences receive color.");
            Assert.IsFalse(content.Plain.Contains("\ue001"));
        }
    }
}
