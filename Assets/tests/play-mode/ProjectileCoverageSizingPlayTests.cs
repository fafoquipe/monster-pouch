using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

// Small contracts for registration/real sampler geometry. These are not screenshots or visual approval.
public sealed class ProjectileCoverageSizingPlayTests
{
    readonly List<Object> owned=new List<Object>();
    T Own<T>(T obj) where T:Object {owned.Add(obj);return obj;}
    CharacterDefinition Character(string id)
    {
        var c=Own(ScriptableObject.CreateInstance<CharacterDefinition>());c.InitializeIdentity(id);
        c.Attack=Own(ScriptableObject.CreateInstance<CharacterAttack>());
        c.Ability=Own(ScriptableObject.CreateInstance<CharacterAbility>());
        c.Upgrades=Enumerable.Range(0,3).Select(_=>Own(ScriptableObject.CreateInstance<CharacterAbility>())).ToArray();return c;
    }
    BattleUnit Unit(string id,BoardSide side)
    {
        var go=Own(new GameObject(id));var unit=go.AddComponent<WhelpUnit>();var stats=new UnitStats(100,1,range:3);
        typeof(UnitStats).GetField("definitionId",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(stats,id);
        unit.Initialize(id,side,stats);return unit;
    }
    [TearDown]public void Cleanup(){for(int i=owned.Count-1;i>=0;i--)if(owned[i]!=null)Object.DestroyImmediate(owned[i]);owned.Clear();}

    [Test]public void LargeNoteUsesItsOwnControlWithoutTurningBasicDamageIntoAnAbility()
    {
        var c=Character("alboguera");c.Ability.Definition.EffectId="alvora-resounding-note";
        var small=new ProjectileVisualSlot{SizePercent=20,OverrideSize=true};var large=new ProjectileVisualSlot{SizePercent=75,OverrideSize=true};
        c.Attack.ProjectileVisuals=new[]{small};c.Ability.ProjectileVisuals=new[]{large};
        var source=Unit(c.Id,BoardSide.Blue);var target=Unit("target",BoardSide.Red);
        var emission=(CombatAttackPresentationSnapshot)typeof(CombatAttackPresentationSnapshot)
            .GetConstructors(BindingFlags.Instance|BindingFlags.NonPublic).Single().Invoke(new object[]{source,target,c.Ability.Definition.EffectId,false,1L,.5f,null,new CombatSimulation.AlvoraNoteFlight()});
        Assert.AreSame(large,ProjectileVisualSizing.ResolveEmission(new ProjectileVisualRegistry(new[]{c}),emission,source,target));
        Assert.IsFalse(emission.IsAbility);Assert.AreEqual(100,target.CurrentHealth);
        Assert.AreSame(small,ProjectileVisualSizing.Resolve(c,ProjectileVisualSource.Basic,"flight"));
    }

    [Test]public void ConesUseThirdTrickAndKeepLegacyCalibrationUntilMigration()
    {
        var c=Character("tokoro");var old=new ProjectileVisualSlot{RendererId="cone",OverrideSize=true,SizePercent=30};
        c.Upgrades[1].ProjectileVisuals=new[]{old};
        Assert.AreSame(old,ProjectileVisualSizing.Resolve(c,ProjectileVisualSource.Upgrade3,"flight"));
        var current=new ProjectileVisualSlot{RendererId="cone",OverrideSize=true,SizePercent=60};c.Upgrades[2].ProjectileVisuals=new[]{current};
        Assert.AreSame(current,ProjectileVisualSizing.Resolve(c,ProjectileVisualSource.Upgrade3,"flight"));
        Assert.AreEqual(30,old.SizePercent,"Reading the new owner cannot mutate the old asset.");
    }

    [TestCase("drayven","drayven-water")]
    [TestCase("rosie","healing-rose")]
    [TestCase("antidota","healing-rose")]
    [TestCase("suki","fish")]
    [TestCase("flo","planting-flower")]
    [TestCase("alboguera","aireola-note")]
    public void RegisteredAbilityUsesExistingArtAndHonorsZeroAndMaximum(string id,string renderer)
    {
        var c=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(c);
        var saved=c.Ability.ProjectileVisuals.SingleOrDefault(s=>s?.VariantId=="flight");
        Assert.NotNull(saved,"Run the targeted ProjectileCoverageRegistration.RegisterMissing after integration.");
        Assert.AreEqual(renderer,saved.RendererId);
        var slot=JsonUtility.FromJson<ProjectileVisualSlot>(JsonUtility.ToJson(saved));slot.OverrideSize=true;
        using(var playback=new ProjectileVisualPlayback(c,c.Ability,slot))
        {
            foreach(float percent in new[]{0f,25f,50f,100f})foreach(float phase in new[]{.1f,.4f,.7f,.9f})
            {
                slot.SizePercent=percent;playback.Sample(slot,phase*.5f,phase,60);
                var image=playback.Layers[playback.Head];Assert.NotNull(image.sprite,id);
                Assert.IsTrue(ProjectileVisualSizing.TryVisibleRect(slot,image.sprite,out var bounds),id);
                var fit=ProjectileVisualGeometry.Fit(image.rectTransform.sizeDelta,image.sprite.rect.size,image.preserveAspect);
                var scale=image.rectTransform.localScale;
                float extent=Mathf.Max(fit.x*Mathf.Abs(scale.x)*bounds.width,fit.y*Mathf.Abs(scale.y)*bounds.height);
                Assert.That(extent,Is.EqualTo(120*percent/100).Within(.03f),id+" phase="+phase);
                Assert.IsFalse(image.raycastTarget);
            }
        }
        Assert.AreEqual(saved.SizePercent,c.Ability.ProjectileVisuals.Single(s=>s?.VariantId=="flight").SizePercent);
    }

    [Test]public void BasicGumPreviewKeepsTheActualTwentyFourPixelPoseBeforeOverride()
    {
        var c=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/tsu/Character");
        var slot=JsonUtility.FromJson<ProjectileVisualSlot>(JsonUtility.ToJson(c.Attack.ProjectileVisuals.Single(s=>s.VariantId=="flight")));
        slot.OverrideSize=false;
        using(var playback=new ProjectileVisualPlayback(c,c.Attack,slot))
        {playback.Sample(slot,.2f,.4f,60);Assert.AreEqual(Vector2.one*24,playback.Layers[playback.Head].rectTransform.sizeDelta);}
    }
}
