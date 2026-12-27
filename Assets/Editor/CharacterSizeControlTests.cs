using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEngine;

public sealed class CharacterSizeControlTests
{
    [Test] public void SeloraRayHasWidthButNoProjectileTravelControlsInBasicOrSuper()
    {
        var c=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/sepora/Character");Assert.NotNull(c);
        var slots=CharacterAnimationPanel.Slots(c,true).Where(s=>s.Property=="Basic"||s.Property=="Main").ToArray();
        Assert.AreEqual(2,slots.Length);
        foreach(var slot in slots)
        {
            Assert.IsFalse(CharacterAnimationPanel.HasProjectileTravel(slot));
            Assert.That(CharacterAnimationPanel.VfxProperty(c.Id,slot.Kind),Is.EqualTo(slot.Property=="Basic"?"BasicRayWidth":"AbilityRayWidth"));
        }
    }
    [TestCase("arboreo",true)][TestCase("anuik",true)][TestCase("flo",true)][TestCase("kayon",true)][TestCase("jazar",true)]
    [TestCase("sepora",false)][TestCase("stein",false)][TestCase("cael",false)][TestCase("atong",false)]
    public void OnlyActualSummonersExposeSummonSize(string id,bool expected)
    {
        var c=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(c);
        Assert.AreEqual(expected,CharacterAnimationPanel.HasSummons(c));
    }
    [Test] public void BasicSuperAndTrickFlightsKeepTheirIndependentControls()
    {
        var c=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/tsu/Character");Assert.NotNull(c);
        var slots=CharacterAnimationPanel.Slots(c,true);
        foreach(string property in new[]{"Basic","Main","Tricks"})
            Assert.IsTrue(slots.Any(s=>s.Property==property&&CharacterAnimationPanel.HasProjectileTravel(s)),property);
        Assert.IsFalse(CharacterAnimationPanel.HasProjectileTravel(slots.First(s=>s.Property==null)));
        Assert.That(new CharacterAnimationSet{SummonSizePercent=0}.SummonScale,Is.EqualTo(1),"Older assets preserve their size.");
    }
}
