using System;
using System.Linq;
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
    public sealed class PlayerDescriptionSheetTests
    {
        // Personajes.md order, including stable asset IDs after editable renames.
        static readonly string[] Characters=("alveyr cael drayven korran serya anuik bugaloo kazuru popow sepora tauris alboguera antidota arboreo canonero-del-orvek dagata golem-tectonico guarda-veterano jabalinero la-minera legionario maestro-de-las-mareas palista protectora-del-mausoleo titanica zephalontropo aky atori atong bugui blotan flo gochan hymay jazar kayon martio pokrak rosie stein suki tokoro trimol tsu miko").Split(' ');
        static UnitDefinition Load(string id)=>Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character").CreateRuntimeDefinition();
        static void Ordered(string text,params string[] fields)
        {int cursor=-1;foreach(string field in fields){int found=text.IndexOf(field,cursor+1,StringComparison.Ordinal);Assert.Greater(found,cursor,field+" in "+text);cursor=found;}}
        [TestCase(true)] [TestCase(false)]
        public void All45SavedCharactersHavePlainLocalizedCopyWithoutNotesGeometryOrTokens(bool spanish)
        {
            Assert.AreEqual(45,Characters.Length);
            foreach(string id in Characters)
            {
                var unit=Load(id);string before=JsonUtility.ToJson(unit);
                string basic=SheetDescriptionCatalog.Basic(new OwnedUnit(unit),spanish);
                Assert.That(basic,Does.Not.Contain(spanish?"Alcance:":"Range:"));
                Assert.That(basic.Split('\n')[0],Does.Not.Match(@"\d"));
                Ordered(basic,spanish?"Daño":id=="martio"?"Mars damage:":"Damage:",spanish?"Intervalo de ataques:":"Attack interval:");
                foreach(var ability in new[]{unit.BaseAbility,unit.PassiveAbility}.Concat(unit.Tricks??Array.Empty<TrickDefinition>()).Where(a=>a!=null&&!string.IsNullOrWhiteSpace(a.EffectId??a.Id)))
                {
                    string text=GameText.AbilityDescription(ability,unit,spanish);
                    Assert.IsNotEmpty(text,id+"/"+ability.EffectId);
                    Assert.That(text,Does.Not.Contain("{").And.Not.Contain("(").And.Not.Contain("<color"),id+"/"+ability.EffectId);
                    Assert.IsFalse(Regex.IsMatch(text,@"\d+\s*[×x]\s*\d+|\b(?:rombo de radio|diamond radius)\b|(?im)^\s*(?:Área|Area):"),text);
                    Assert.IsFalse(Regex.IsMatch(text,@"(?im)^(?:Daño|Damage|Cura|HEALING|Escudo|Shield):\s*[+−-]?0(?:[.,]0+)?\s*[%.]?$"),text);
                }
                Assert.AreEqual(before,JsonUtility.ToJson(unit),id+": formatting must not write balance, geometry or names");
            }
        }
        [TestCase(true)] [TestCase(false)]
        public void HymalAndSourceOrderedExamplesKeepFieldOrder(bool es)
        {
            var h=Load("hymay");string text=GameText.AbilityDescription(h.BaseAbility,h,es);
            Ordered(text,es?"JALÓN":"PULL",es?"ATURDIMIENTO":"STUN",es?"Daño: 8":"Damage: 8",es?"ATURDIMIENTO: 1":"STUN: 1");
            var s=Load("stein");text=GameText.AbilityDescription(s.BaseAbility,s,es);
            Ordered(text,es?"Objetivos:":"Targets:",es?"ATURDIMIENTO:":"STUN:",es?"Daño:":"Damage:");
            Assert.That(text,Does.Not.Contain(es?"Alcance:":"Range:"));
            var t=Load("trimol");text=GameText.AbilityDescription(t.BaseAbility,t,es);
            Ordered(text,es?"Daño:":"Damage:",es?"ATURDIMIENTO:":"STUN:");
            Assert.That(text,Does.Not.Contain(es?"Alcance":"range:"));
            var w=Load("kayon");text=GameText.AbilityDescription(w.BaseAbility,w,es);
            Ordered(text,es?"Vida del muñeco:":"Doll health:",es?"Movimiento del muñeco:":"Doll movement:",es?"IQ del muñeco:":"Doll IQ:",es?"Daño del muñeco:":"Doll damage:",es?"Intervalo de ataques del muñeco:":"Doll attack interval:");
        }
        [TestCase(true)] [TestCase(false)]
        public void SuperGainsStunUsesEditableAbilityNameAndLiveNumber(bool es)
        {
            var d=Load("trimol");var t=d.Tricks.Single(a=>a.EffectId=="trimol-stunning-boulder");
            d.BaseAbility.NameEs="Roca elegida";d.BaseAbility.NameEn="Chosen Boulder";
            t.Parameters=new[]{new AbilityParameter{Key="extraDuration",Value=2.75f}};
            string text=GameText.AbilityDescription(t,d,es);
            StringAssert.StartsWith(es?"Roca elegida gana ATURDIMIENTO.":"Chosen Boulder gains STUN.",text);
            StringAssert.Contains("+2.75 s",text);Assert.That(text,Does.Not.Contain("SUPER").And.Not.Contain("SÚPER"));
            t.Parameters[0].Value=0;Assert.That(GameText.AbilityDescription(t,d,es),Does.Not.Contain("+0"));
            t.Parameters[0].Value=40;Assert.That(GameText.AbilityDescription(t,d,es),Does.Not.Contain("40 s"));
        }
        [TestCase(true)] [TestCase(false)]
        public void HymalGeometryEditsStayEditableAndNeverChangePlayerText(bool es)
        {
            var d=Load("hymay");var ability=d.Tricks[0];string text=GameText.AbilityDescription(ability,d,es);
            ability.Area.UpDepth=7;ability.Area.RightWidth=3;
            Assert.AreEqual(text,GameText.AbilityDescription(ability,d,es));
            ability.Area.Shape=AbilityAreaShape.Diamond;ability.Area.DiamondRadius=8;
            Assert.AreEqual(text,GameText.AbilityDescription(ability,d,es));
            ability.Parameters.Single(p=>p.Key=="duration").Value=3.5f;
            StringAssert.Contains("3.5 s",GameText.AbilityDescription(ability,d,es));
            Assert.AreEqual(8,ability.Area.DiamondRadius);
        }
        [TestCase(true)] [TestCase(false)]
        public void MinraShieldUsesCurrentParameterAndHidesRoundDuration(bool es)
        {
            var d=Load("la-minera");var a=d.Tricks.Single(t=>t.EffectId=="la-minera-recuperacion-de-veta");
            a.Parameters=new[]{new AbilityParameter{Key="shield",Value=17},new AbilityParameter{Key="duration",Value=40}};
            string text=GameText.AbilityDescription(a,d,es);Assert.That(text,Does.Contain("17").And.Not.Contain("{").And.Not.Contain("40"));
            Assert.That(AbilityBalance.Description(a,d),Does.Contain("17").And.Not.Contain("{"));
        }
        [Test]public void NotesZeroesAndRoundDurationsPreservePlayableSiblingsAndParagraphs()
        {
            string text=PlayerFacingDescription.Clean("Texto. (nota interna)\nDaño: 0.\n\nDuración: 40 s.\nIntervalo: 40 s.\nPreparación: 0.22 s.\nCura: 0,1.");
            Assert.AreEqual("Texto.\n\nIntervalo: 40 s.\nPreparación: 0.22 s.\nCura: 0,1.",text);
        }
        [Test]public void EveryEffectUsesItsIconHueAndContrastOnActualCardAndEditorBackgrounds()
        {
            foreach(var effect in EffectCatalog.All)
            foreach(var bg in new Color[]{new Color(.75f,.90f,1),new Color32(242,239,224,255),new Color(.08f,.11f,.15f),new Color(.16f,.17f,.19f),new Color(.88f,.89f,.91f)})
            {
                Color c=PlayerDescriptionFormatter.EffectColor(effect.Id,bg);
                Assert.GreaterOrEqual(PlayerDescriptionFormatter.Contrast(c,bg),4.5f,effect.Spanish);
                string text=PlayerDescriptionFormatter.Rich(effect.Spanish,bg);
                Assert.That(text,Does.Contain("<color=#").And.Contain(effect.Spanish.ToUpperInvariant()));
                Assert.AreEqual(effect.Spanish.ToUpperInvariant(),PlayerDescriptionFormatter.WithoutMarkup(text));
            }
        }
        [Test]public void UnityTextGeneratesColoredGlyphsAndConsumesTagsOnLightAndDarkCards()
        {
            var go=new GameObject("description-rich-glyph-test",typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));
            try
            {
                var label=go.GetComponent<Text>();label.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");label.fontSize=24;label.color=Color.black;
                foreach(var background in new[]{new Color(.75f,.90f,1),new Color(.08f,.11f,.15f)})
                {
                    PlayerDescriptionFormatter.Set(label,"STUN",background);
                    var settings=label.GetGenerationSettings(new Vector2(500,100));
                    Assert.IsTrue(label.cachedTextGenerator.Populate(label.text,settings));
                    Assert.IsTrue(label.supportRichText);Assert.IsTrue(settings.richText);
                    // Unity's character metric can include the source tag characters.
                    // Text.OnPopulateMesh consumes verts, so check drawable glyph quads.
                    var colored=DrawableQuads(label.cachedTextGenerator.verts);
                    using(var reference=new TextGenerator())
                    using(var literal=new TextGenerator())
                    {
                        var plainSettings=settings;plainSettings.richText=false;
                        Assert.IsTrue(reference.Populate("STUN",plainSettings));
                        Assert.IsTrue(literal.Populate(label.text,plainSettings));
                        var expectedGlyphs=DrawableQuads(reference.verts);var literalGlyphs=DrawableQuads(literal.verts);
                        Assert.AreEqual(4,expectedGlyphs.Length,"Control text must generate four drawable glyphs.");
                        Assert.Greater(literalGlyphs.Length,expectedGlyphs.Length,"The literal-tag control must detect tags printed as text.");
                        Assert.AreEqual(expectedGlyphs.Length,colored.Length,"Rich tags must produce no extra drawable glyphs.");
                        Color32 expected=PlayerDescriptionFormatter.EffectColor(RuleEffectId.Stun,background);
                        for(int glyph=0;glyph<colored.Length;glyph++)for(int vertex=0;vertex<4;vertex++)
                        {
                            Assert.Less(Vector3.Distance(expectedGlyphs[glyph][vertex].position,colored[glyph][vertex].position),.01f,"Rich text must preserve the STUN glyph geometry.");
                            var actual=colored[glyph][vertex].color;
                            Assert.That(Math.Abs(actual.r-expected.r),Is.LessThanOrEqualTo(1),label.text);
                            Assert.That(Math.Abs(actual.g-expected.g),Is.LessThanOrEqualTo(1),label.text);
                            Assert.That(Math.Abs(actual.b-expected.b),Is.LessThanOrEqualTo(1),label.text);
                            Assert.AreEqual(expected.a,actual.a,"Effect glyphs must remain opaque.");
                            Assert.GreaterOrEqual(PlayerDescriptionFormatter.Contrast(actual,background),4.5f,"Contrast must hold for actual generated vertex colors.");
                        }
                        TestContext.WriteLine("background="+ColorUtility.ToHtmlStringRGB(background)+", input="+label.text.Length+", characterMetric="+label.cachedTextGenerator.characterCountVisible+", drawnGlyphs="+colored.Length+", literalTagGlyphs="+literalGlyphs.Length);
                    }
                }
            }
            finally{Object.DestroyImmediate(go);}
        }
        static UIVertex[][] DrawableQuads(System.Collections.Generic.IList<UIVertex> vertices)
        {
            var quads=new System.Collections.Generic.List<UIVertex[]>();
            for(int i=0;i+3<vertices.Count;i+=4)
            {
                var quad=Enumerable.Range(i,4).Select(index=>vertices[index]).ToArray();
                float width=quad.Max(v=>v.position.x)-quad.Min(v=>v.position.x),height=quad.Max(v=>v.position.y)-quad.Min(v=>v.position.y);
                if(width>.001f&&height>.001f&&quad.Any(v=>v.color.a>0))quads.Add(quad);
            }
            return quads.ToArray();
        }
        [TestCase(true)] [TestCase(false)]public void MinraMineCopyUsesCurrentFieldsAndNeverResurrectsRetiredAttackCounters(bool es)
        {
            var d=Load("la-minera");var a=d.Tricks.Single(t=>t.EffectId=="la-minera-derrumbe");
            a.Description="Tras {attacksRequired} ataques, hace {bonusDamage} de daño adicional.";
            a.Parameters=AbilityBalance.Resolve(a).Select(p=>new AbilityParameter{Key=p.Key,Value=p.Key=="damage"?17:p.Key=="duration"?3.5f:p.Value}).ToArray();
            string core=AbilityBalance.Description(a,d),player=GameText.AbilityDescription(a,d,es);
            foreach(string text in new[]{core,player})Assert.That(text,Does.Contain("17").And.Contain("3.5").And.Not.Contain("{").And.Not.Contain("ataques"));
            a.Parameters.Single(p=>p.Key=="damage").Value=29;
            Assert.That(AbilityBalance.Description(a,d),Does.Contain("29").And.Not.Contain("17"));
        }
        [Test]public void EditorPreviewStyleSupportsRichTextWithoutLeakingTagsIntoPlainDescription()
        {
            var type=Type.GetType("MonsterPouchPlayerDescriptionPreview, Assembly-CSharp-Editor");Assert.NotNull(type);
            var style=(GUIStyle)type.GetMethod("Style").Invoke(null,null);Assert.IsTrue(style.richText);Assert.IsTrue(style.wordWrap);
            Assert.That(GameText.AbilityDescription(Load("hymay").BaseAbility,Load("hymay"),true),Does.Not.Contain("<color"));
        }
        [Test]public void PendingEditorEditsDrivePreviewWithoutSavingNamesOrBalance()
        {
            var config=ScriptableObject.CreateInstance<MatchConfig>();
            try
            {
                var unit=Load("hymay");config.Units=new[]{unit};string saved=JsonUtility.ToJson(unit);
                using(var serialized=new UnityEditor.SerializedObject(config))
                {
                    var owner=serialized.FindProperty("Units").GetArrayElementAtIndex(0);
                    var ability=owner.FindPropertyRelative("BaseAbility");
                    ability.FindPropertyRelative("NameEs").stringValue="Nombre sin guardar";
                    ability.FindPropertyRelative("NameEn").stringValue="Nombre sin guardar";
                    var trick=owner.FindPropertyRelative("Tricks").GetArrayElementAtIndex(0);
                    trick.FindPropertyRelative("Parameters").GetArrayElementAtIndex(0).FindPropertyRelative("Value").floatValue=3.75f;
                    var inspector=Type.GetType("MonsterPouchBalanceInspector, Assembly-CSharp-Editor");Assert.NotNull(inspector);
                    string text=(string)inspector.GetMethod("DescriptionPreview").Invoke(null,new object[]{trick,owner});
                    Assert.That(text,Does.Contain("3.75").And.Contain("Nombre sin guardar").And.Not.Contain("<color"));
                    Assert.AreEqual(saved,JsonUtility.ToJson(unit));
                }
            }
            finally{Object.DestroyImmediate(config);}
        }
    }
}
