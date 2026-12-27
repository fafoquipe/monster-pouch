using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class SkillArtworkBindingTests
    {
        static void SameIllustration(Sprite expected,Sprite actual,string key)
        {
            Assert.NotNull(actual,key);
            Assert.IsTrue(SkillArtworkSlots.SameArtwork(expected,actual),key+": expected "+UnityEditor.AssetDatabase.GetAssetPath(expected)+" rect="+expected.rect+"; actual "+UnityEditor.AssetDatabase.GetAssetPath(actual)+" rect="+actual.rect);
            // Imported and Sprite.Create atlas views can be different instances.
            // Their texture and source rectangle must still identify the same art.
        }
        static void ResetReferences()=>typeof(UiSpriteReferences).GetMethod("ResetCache",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,null);
        [Test] public void RuntimeRosterBindsFortyFourBasicsAndThreeTricksPerCharacter()
        {
            var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters");Assert.AreEqual(45,characters.Length);
            var rows=SkillArtworkSlots.EnumerateRoster().ToArray();Assert.AreEqual(45,rows.Select(r=>r.CharacterId).Distinct().Count());
            foreach(var character in characters)
            {
                var runtime=character.CreateRuntimeDefinition();var slots=SkillArtworkSlots.Enumerate(runtime).ToArray();
                foreach(string slot in new[]{"basic","trick1","trick2","trick3"})Assert.AreEqual(1,slots.Count(r=>r.Slot==slot),character.Id+"/"+slot);
                Assert.AreEqual(slots.Length,slots.Select(r=>r.Slot).Distinct().Count());
                foreach(var row in slots)
                {
                    Assert.IsTrue(SkillArtworkSlots.TryBinding(row.Key,out var bySlot));Assert.AreEqual(row.EffectId,bySlot.EffectId);
                    Assert.IsTrue(SkillArtworkSlots.TryBinding(row.EffectId,out var byEffect));Assert.AreEqual(row.Key,byEffect.Key);
                    Assert.AreEqual("MonsterPouch/UI/SkillIcons/"+character.Id+"/"+row.Slot,row.ResourcePath);
                }
                bool main=slots.Any(r=>r.Slot=="main");
                if(character.Id=="jabalinero"||character.Id=="martio")Assert.IsFalse(main,character.Id);
                else Assert.IsTrue(main,character.Id);
                if(slots.Any(r=>r.Slot=="passive"))Assert.IsNotNull(runtime.BaseAbility,"A separate passive is additional to main.");
            }
            foreach(var row in rows)TestContext.WriteLine(row.CharacterId+","+row.Slot+","+row.EffectId+","+row.AbilityId+","+row.ResourcePath);
        }
        [Test] public void EveryRuntimeSlotLoadsItsOwnNewIllustrationAcrossAllUiApis()
        {
            var subjects=new HashSet<string>(StringComparer.Ordinal);
            foreach(var row in SkillArtworkSlots.EnumerateRoster())
            {
                var sprite=Resources.Load<Sprite>(row.ResourcePath);Assert.NotNull(sprite,row.ResourcePath);
                subjects.Add(row.CharacterId);
                Assert.GreaterOrEqual(sprite.rect.width,16,row.Key);Assert.GreaterOrEqual(sprite.rect.height,16,row.Key);
                Assert.IsFalse(sprite.name.IndexOf("placeholder",StringComparison.OrdinalIgnoreCase)>=0,row.Key);
                Assert.IsFalse(sprite.name.IndexOf("missing",StringComparison.OrdinalIgnoreCase)>=0,row.Key);
                string asset=UnityEditor.AssetDatabase.GetAssetPath(sprite).Replace('\\','/');
                Assert.That(asset,Does.Contain("/UI/SkillIcons/"+row.CharacterId+"/"),"Artwork must belong to its actual character and slot.");
                SameIllustration(sprite,SkillArtworkSlots.LoadIllustration(row),row.Key+" direct load");SameIllustration(sprite,SkillArtworkSlots.Get(row.Key),row.Key+" slot");
                SameIllustration(sprite,AbilityArtwork.Get(row.EffectId),row.EffectId+" ability");Assert.IsTrue(AbilityArtwork.HasIllustration(row.EffectId));
                SameIllustration(sprite,AbilityUiCatalog.Get(row.EffectId),row.EffectId+" catalog");SameIllustration(sprite,UiSpriteReferences.Get(row.EffectId),row.EffectId+" references");
                if(row.Slot=="basic")SameIllustration(sprite,AbilityUiCatalog.Get(row.CharacterId+"/basic"),row.Key+" basic");
            }
            Assert.AreEqual(45,subjects.Count);
        }
        [Test] public void ExplicitReferenceOverridesNewSlotAndForeignKeysKeepTheirFallback()
        {
            var catalog=Resources.Load<UiSpriteReferences>("MonsterPouch/UI/sprite-references");Assert.NotNull(catalog);var previous=catalog.Entries;
            var texture=new Texture2D(7,7);var sprite=Sprite.Create(texture,new Rect(0,0,7,7),Vector2.one*.5f);
            try
            {
                catalog.Entries=(previous??Array.Empty<UiSpriteReference>()).Concat(new[]{new UiSpriteReference{Key="anuik/basic",Sprite=sprite},new UiSpriteReference{Key="qa/foreign-key",Sprite=sprite}}).ToArray();ResetReferences();
                Assert.AreSame(sprite,AbilityUiCatalog.Get("anuik/basic"));Assert.AreSame(sprite,AbilityArtwork.Get("anuik/basic"));Assert.AreSame(sprite,UiSpriteReferences.Get("qa/foreign-key"));
                Assert.AreSame(sprite,AbilityArtwork.Get("qa/foreign-key"));Assert.IsNull(AbilityArtwork.Get("qa/absent-key"));
            }
            finally{catalog.Entries=previous;ResetReferences();Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);}
        }
        [Test] public void LegacyStableAbilityKeyOverrideIsHonoredByTheCurrentRuntimeEffect()
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/alboguera/Character");var binding=SkillArtworkSlots.Enumerate(character.CreateRuntimeDefinition()).Single(b=>b.Slot=="main");
            var catalog=Resources.Load<UiSpriteReferences>("MonsterPouch/UI/sprite-references");var previous=catalog.Entries;
            var texture=new Texture2D(11,11);var sprite=Sprite.Create(texture,new Rect(0,0,11,11),Vector2.one*.5f);
            try
            {
                catalog.Entries=previous.Concat(new[]{new UiSpriteReference{Key=binding.AbilityId,Sprite=sprite}}).ToArray();ResetReferences();
                Assert.AreSame(sprite,AbilityArtwork.Get(binding.EffectId));Assert.AreSame(sprite,AbilityUiCatalog.Get(binding.Key));
            }
            finally{catalog.Entries=previous;ResetReferences();Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);}
        }
        [Test] public void DistinctAtlasSpriteInstancesMatchTheDefaultButAnotherCellRemainsAnExplicitOverride()
        {
            var get=typeof(AbilityArtwork).GetMethod("GetCatalog",BindingFlags.Static|BindingFlags.NonPublic);
            var original=(Sprite)get.Invoke(null,new object[]{"anuik-revive"});Assert.NotNull(original);
            var duplicate=Sprite.Create(original.texture,original.rect,original.pivot/original.rect.size,original.pixelsPerUnit);
            var otherRect=original.rect;otherRect.x+=64;var other=Sprite.Create(original.texture,otherRect,Vector2.one*.5f,original.pixelsPerUnit);
            var catalog=Resources.Load<UiSpriteReferences>("MonsterPouch/UI/sprite-references");var previous=catalog.Entries;
            try
            {
                Assert.AreNotSame(original,duplicate);Assert.IsTrue(SkillArtworkSlots.SameArtwork(original,duplicate));Assert.IsFalse(SkillArtworkSlots.SameArtwork(original,other));
                catalog.Entries=previous.Concat(new[]{new UiSpriteReference{Key="anuik-revive",Sprite=duplicate,ImportedDefault=original}}).ToArray();ResetReferences();
                Assert.IsNull(UiSpriteReferences.GetExplicitOverride("anuik-revive"));SameIllustration(Resources.Load<Sprite>("MonsterPouch/UI/SkillIcons/anuik/main"),AbilityArtwork.Get("anuik-revive"),"atlas default");
                catalog.Entries=previous.Concat(new[]{new UiSpriteReference{Key="anuik-revive",Sprite=other,ImportedDefault=original}}).ToArray();ResetReferences();Assert.AreSame(other,AbilityArtwork.Get("anuik-revive"));
            }
            finally{catalog.Entries=previous;ResetReferences();Object.DestroyImmediate(duplicate);Object.DestroyImmediate(other);}
        }
        [Test] public void CustomAbilityIconChosenInEditorSurvivesNewSlotArt()
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/anuik/Character");var ability=character.Upgrades[0];var previous=ability.Icon;
            var texture=new Texture2D(9,9);var sprite=Sprite.Create(texture,new Rect(0,0,9,9),Vector2.one*.5f);
            try{ability.Icon=sprite;Assert.AreSame(sprite,AbilityArtwork.Get(character.CreateRuntimeDefinition().Tricks[0].EffectId));}
            finally{ability.Icon=previous;Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);}
        }
    }
}
