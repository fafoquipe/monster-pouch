using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEngine;
namespace MonsterPouch.Local.Tests
{
    public sealed class CurrentSkinArtworkScaleTests
    {
        [SetUp] public void Begin(){CharacterSkinRuntime.Clear();CharacterSkinArtwork.Clear();UnitVisibleGeometry.Clear();}
        [TearDown] public void End(){CharacterSkinRuntime.Clear();CharacterSkinArtwork.Clear();}
        sealed class MenuOwner:ICharacterSkinOwnership
        {public string ProfileId=>"menu-no-atlas-fixture";public bool OwnsCharacter(string id)=>CharacterSkinSelection.KnownCharacter(id);public bool OwnsEntitlement(string id)=>CharacterSkinCatalog.All.Any(s=>s.Entitlement==id);}
        sealed class MenuPreferences:ICharacterSkinPreferences
        {readonly Dictionary<string,string> values=new Dictionary<string,string>();public string Read(string key)=>values.TryGetValue(key,out var value)?value:"";public void Write(string key,string value)=>values[key]=value;}
        [Test] public void FiveMenuCostumesDoNotLoadTheirCombatAtlases()
        {
            CharacterSkinRuntime.Bind(new MenuOwner(),new MenuPreferences());
            var atlases=(IDictionary)typeof(CharacterSkinArtwork).GetField("atlases",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
            Assert.AreEqual(0,atlases.Count);
            foreach(var skin in CharacterSkinCatalog.All)
            {
                Assert.IsTrue(CharacterSkinRuntime.Select(skin.CharacterId,skin.Id));
                var source=CharacterUiArtwork.GetCharacter(skin.CharacterId).Visuals;
                var art=CharacterSkinArtwork.ResolveMenuSelected(source);var figure=new PlayableMenuIdle(art);
                Assert.IsTrue(figure.UsesBodyRegistration);Assert.AreSame(CharacterSkinArtwork.Preview(skin),figure.Reference);
            }
            Assert.AreEqual(0,atlases.Count,"Menu cards/figures must not warm any combat atlas.");
        }
        [Test] public void EveryBaseRackCardUsesTheExactModernLobbyIllustration()
        {
            var roster=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").Where(c=>CharacterSkinSelection.KnownCharacter(c.Id)).ToArray();
            Assert.AreEqual(45,roster.Length);
            foreach(var character in roster)
            {
                var current=PlayableMenuIdle.Illustration(character.Id);Assert.NotNull(current,character.Id);
                Assert.AreSame(current,CharacterSkinArtwork.BaseIllustration(character.Id),character.Id);
            }
        }
        [TestCase("pombu-dragon")][TestCase("bugrum-santa-claus")][TestCase("floru-christmas-tree")]
        [TestCase("brol-decorated")][TestCase("wudo-nutcracker")]
        public void CostumeMenusUseHighResolutionArtworkAtTheSameBodyHeight(string id)
        {
            var skin=CharacterSkinCatalog.Find(id);var source=CharacterUiArtwork.GetCharacter(skin.CharacterId).Visuals;
            var variant=CharacterSkinArtwork.Resolve(source,skin);Assert.AreNotSame(source,variant);
            var original=new PlayableMenuIdle(source);var costume=new PlayableMenuIdle(variant);
            Assert.IsTrue(original.IsIllustrated);Assert.IsTrue(costume.IsIllustrated);
            Assert.AreSame(CharacterSkinArtwork.Preview(skin),costume.Reference);
            Assert.IsTrue(costume.UsesBodyRegistration);
            Assert.IsTrue(CharacterSkinBodyRegistration.TryMenu(skin,out var canonical,out var baseBody,out var skinBody,out var feet));
            Assert.AreSame(PlayableMenuIdle.Illustration(skin.CharacterId),canonical);
            foreach(var box in new[]{new Rect(0,0,120,140),new Rect(0,0,300,320),new Rect(0,0,420,600)})
                Assert.That(costume.Fit(box,variant.GetLobbyScale())*skinBody.size.y,
                    Is.EqualTo(original.Fit(box,source.GetLobbyScale())*baseBody.size.y).Within(.01f));
            Assert.AreSame(variant,CharacterSkinArtwork.Resolve(variant,skin));
        }
        [TestCase("pombu-dragon")][TestCase("bugrum-santa-claus")][TestCase("floru-christmas-tree")]
        [TestCase("brol-decorated")][TestCase("wudo-nutcracker")]
        public void CombatCostumeInheritsCanonicalHeightFeetAndEditableSizes(string id)
        {
            var skin=CharacterSkinCatalog.Find(id);var source=CharacterUiArtwork.GetCharacter(skin.CharacterId).Visuals;
            var before=JsonUtility.ToJson(source);var variant=CharacterSkinArtwork.Resolve(source,skin);
            Assert.AreSame(source,variant.CosmeticSizeReference);
            // The real combat idle is different from the legacy Portrait. Resolve its
            // measured body explicitly without turning on new geometry/sizing for base art.
            Assert.IsTrue(CharacterSkinBodyRegistration.TryCombatBaseBounds(source,out var baseBody),source.Id);
            Assert.IsTrue(variant.HasCosmeticBodyReference);
            Assert.IsTrue(UnitVisibleGeometry.TryBounds(variant.Id,variant.Idle(UnitFacing.South),out var costumeBody));
            float baseScale=UnitPresentation.BoardFigureScale(source,null,out _),costumeScale=UnitPresentation.BoardFigureScale(variant,null,out float baseline);
            Assert.That(costumeBody.size.y*costumeScale,Is.EqualTo(baseBody.size.y*baseScale).Within(.0001f));
            Assert.That(costumeBody.min.y*costumeScale+baseline,Is.EqualTo(baseBody.min.y*baseScale).Within(.0001f));
            Assert.AreEqual(source.InGameSizePercent,variant.InGameSizePercent);Assert.AreEqual(source.LobbySizePercent,variant.LobbySizePercent);
            Assert.AreEqual(source.BriefSizePercent,variant.BriefSizePercent);Assert.AreEqual(source.ShelfSizePercent,variant.ShelfSizePercent);
            Assert.AreEqual(source.SelectionSizePercent,variant.SelectionSizePercent);Assert.AreEqual(before,JsonUtility.ToJson(source));
            float fit=CharacterSkinArtwork.MenuActionFit(variant,new Rect(0,0,200,250),1);
            variant.Animation(UnitFacing.South).Attack=new[]{Sprite.Create(Texture2D.whiteTexture,new Rect(0,0,2,2),Vector2.zero,.01f)};
            Assert.AreEqual(fit,CharacterSkinArtwork.MenuActionFit(variant,new Rect(0,0,200,250),1));
            Object.DestroyImmediate(variant.Animation(UnitFacing.South).Attack[0]);
        }
    }
}
