using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class SharedProjectileAnimationTests
{
    [TestCase("canonero-del-orvek",0,"canonero-del-orvek-carga-fundida",1)]
    [TestCase("canonero-del-orvek",1,"canonero-del-orvek-ascuas-persistentes",1)]
    [TestCase("canonero-del-orvek",2,"canonero-del-orvek-horno-abierto",1)]
    [TestCase("zephalontropo",1,"zephalontropo-carga-expandida",1)]
    [TestCase("jabalinero",0,"zarek-twin-javelins",0)]
    [TestCase("martio",2,"martio-moons",0)]
    [TestCase("jazar",2,"jazzy-extra-barrels",1)]
    [TestCase("stein",0,"stenko-more-targets",1)]
    public void ModifiersUseTheOriginalProfileAndFlightRate(string id,int trick,string effect,int source)
    {
        var character=ScriptableObject.CreateInstance<CharacterDefinition>();
        try
        {
            character.InitializeIdentity(id);
            var set=character.Animations;
            var original=source==0?set.Basic:set.Main;
            original.PlaybackSpeed=2.25f;original.ProjectilePlaybackSpeed=3;
            set.Tricks[trick].PlaybackSpeed=.5f;set.Tricks[trick].ProjectilePlaybackSpeed=.25f;
            Assert.AreEqual(source,CharacterAnimationSet.ResolveSource(character,effect));
            Assert.AreEqual(source,CharacterAnimationSet.ResolveSource(character,"visual-trick-"+trick));
            Assert.AreSame(original,set.Resolve(character,effect));
            Assert.AreSame(original,set.Resolve(character,"visual-trick-"+trick));
            Assert.False(CharacterAnimationSet.TrickHasOwnBody(character,trick));
            var authored=new ProjectileVisualSlot{VariantId="actual-variant",OverrideSize=true,SizePercent=73};
            var visualSource=(ProjectileVisualSource)((int)ProjectileVisualSource.Upgrade1+trick);
            var first=ProjectileVisualSizing.CapturePlayback(character,visualSource,authored);
            Assert.AreEqual(3,first.PlaybackSpeed);
            Assert.AreEqual(73,first.SizePercent);
            Assert.AreEqual("actual-variant",first.VariantId);
            Assert.False(authored.OverridePlaybackSpeed,"Capturing an emission must not mutate the asset.");
            original.PlaybackSpeed=4;original.ProjectilePlaybackSpeed=2;
            Assert.AreEqual(4,set.Resolve(character,effect).PlaybackSpeed);
            Assert.AreEqual(2,ProjectileVisualSizing.CapturePlayback(character,visualSource,authored).PlaybackSpeed);
            Assert.AreEqual(3,first.PlaybackSpeed,"An already emitted visual keeps its captured rate.");
        }
        finally {Object.DestroyImmediate(character);}
    }

    [Test] public void DifferentActionsAndAuthoredVariantOverridesRemainIndependent()
    {
        var character=ScriptableObject.CreateInstance<CharacterDefinition>();
        try
        {
            character.InitializeIdentity("sepora");
            character.General.Tricks=new[]{new TrickDefinition{EffectId="sepora-stealth"},new TrickDefinition(),new TrickDefinition()};
            Assert.True(CharacterAnimationSet.TrickHasOwnBody(character,0));
            Assert.AreSame(character.Animations.Tricks[0],character.Animations.Resolve(character,"sepora-stealth"));
            Assert.IsNull(character.Animations.Resolve(character,"unknown-action"));
            Assert.AreEqual(-1,CharacterAnimationSet.ResolveSource(character,"visual-trick-3"));
            character.Animations.Tricks[0].ProjectilePlaybackSpeed=3;
            var variant=new ProjectileVisualSlot{OverridePlaybackSpeed=true,PlaybackSpeed=1.5f};
            Assert.AreSame(variant,ProjectileVisualSizing.CapturePlayback(character,ProjectileVisualSource.Upgrade1,variant));
            Assert.AreEqual(1.5f,variant.PlaybackSpeed);
        }
        finally {Object.DestroyImmediate(character);}
    }

    [Test] public void SplitNotesHaveNoSeparateBodyAndDoNotAliasOneOfTheirTwoActions()
    {
        var character=ScriptableObject.CreateInstance<CharacterDefinition>();
        try
        {
            character.InitializeIdentity("alboguera");
            Assert.False(CharacterAnimationSet.TrickHasOwnBody(character,0));
            Assert.True(CharacterAnimationSet.TrickHasOwnBody(character,2));
            Assert.AreSame(character.Animations.Tricks[0],character.Animations.Resolve(character,"visual-trick-0"));
            Assert.AreNotSame(character.Animations.Basic,character.Animations.Main);
        }
        finally {Object.DestroyImmediate(character);}
    }
}
