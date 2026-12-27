using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

// Proposed native PlayMode checks; no screenshots or Android results claimed by staging.
public sealed class CharacterSkinKillPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    readonly List<Object> owned=new List<Object>();
    GameObject layer;
    BattleUnit victim;
    UnitPresentation view;
    Material originalMaterial;
    Color originalColor;
    Texture2D texture;
    Sprite sprite;
    [SetUp] public void Setup()
    {
        CharacterSkinArtwork.Clear();layer=Make("kill effects fixture");
        texture=new Texture2D(4,4);owned.Add(texture);
        sprite=Sprite.Create(texture,new Rect(0,0,4,4),new Vector2(.5f,0),4);owned.Add(sprite);
        var atlases=(Dictionary<string,Dictionary<string,Sprite>>)typeof(CharacterSkinArtwork)
            .GetField("atlases",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        atlases["MonsterPouch/CharacterSkins/KillEffects/blue-soul"]=new Dictionary<string,Sprite>{{"blue-soul",sprite}};
        atlases["MonsterPouch/CharacterSkins/wudo-nutcracker/effects"]=new Dictionary<string,Sprite>{{"wudo-death",sprite}};
        victim=Make("victim").AddComponent<WhelpUnit>();victim.Initialize("victim",BoardSide.Red,new UnitStats(20,0));
        view=victim.gameObject.AddComponent<UnitPresentation>();view.enabled=false;
        view.Configure(victim,null,new UnitArt{Id="fixture",Portrait=sprite,WorldWidth=1,ReferencePixelWidth=4});
        typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden).Invoke(view,new object[]{0f});
        originalMaterial=view.Renderer.sharedMaterial;originalColor=view.Renderer.color;
        victim.ApplyDamage(10000);view.Die();
    }
    GameObject Make(string name){var go=new GameObject(name);owned.Add(go);return go;}
    [TearDown] public void Cleanup()
    {
        CharacterSkinArtwork.Clear();
        for(int i=owned.Count-1;i>=0;i--)if(owned[i]!=null)Object.DestroyImmediate(owned[i]);owned.Clear();
    }
    // Each test samples synchronously before yielding; automatic LateUpdate has no elapsed
    // body time to advance because the UnitPresentation itself is disabled in this fixture.
    CharacterSkinKillPlayer ActivePlay(CharacterSkinKillKind kind,Func<bool> current=null)
    {
        var effect=CharacterSkinKillPlayer.Play(layer.transform,kind,victim,view,1,current??(()=>true));
        Assert.NotNull(effect);return effect;
    }
    void Sample(CharacterSkinKillPlayer effect,float delta)
    {
        typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden).Invoke(view,new object[]{delta});
        typeof(CharacterSkinKillPlayer).GetMethod("LateUpdate",Hidden).Invoke(effect,null);
    }
    void SamplePair(CharacterSkinKillPlayer first,CharacterSkinKillPlayer second,float delta)
    {Sample(first,delta);Sample(second,0);}
    static SpriteRenderer Prop(CharacterSkinKillPlayer effect)=>effect.GetComponentsInChildren<SpriteRenderer>(true).Single();
    [UnityTest] public IEnumerator VictimClearlyFallsBeforeOneEffectCrossfadesWithoutCopyingBody()
    {
        var soul=ActivePlay(CharacterSkinKillKind.BlueSoul);var hats=ActivePlay(CharacterSkinKillKind.NutcrackerHats);
        Assert.AreSame(soul,hats); // Two event systems still own only one visual.
        SamplePair(soul,hats,.45f);
        Assert.IsFalse(view.DeathFinished);Assert.IsFalse(Prop(soul).enabled);Assert.IsFalse(Prop(hats).enabled);
        Assert.IsTrue(view.Renderer.enabled);Assert.IsFalse(view.Renderer.forceRenderingOff);
        SamplePair(soul,hats,.05f);
        Assert.IsFalse(view.DeathFinished);Assert.GreaterOrEqual(view.CosmeticDeathProgress,.8f);
        Assert.IsTrue(view.Renderer.enabled);Assert.Less(Prop(soul).color.a,1-view.Renderer.color.a+.00001f);
        SamplePair(soul,hats,.13f);
        Assert.IsTrue(view.DeathFinished);Assert.IsFalse(view.Renderer.enabled);
        Assert.IsTrue(Prop(soul).enabled);Assert.IsTrue(Prop(hats).enabled);
        Assert.IsEmpty(layer.GetComponentsInChildren<Transform>(true).Where(t=>t.name.Contains("copy")));
        Assert.AreSame(originalMaterial,view.Renderer.sharedMaterial);yield return null;
    }
    [UnityTest] public IEnumerator FallEffectsPauseAndEndAfterSevenTenths()
    {
        Assert.AreEqual(.7f,CharacterSkinKillPlayer.PostDefeatDuration);
        var soul=ActivePlay(CharacterSkinKillKind.BlueSoul);var hats=ActivePlay(CharacterSkinKillKind.NutcrackerHats);
        SamplePair(soul,hats,.846f);
        var prop=Prop(soul);var position=prop.transform.position;var color=prop.color;
        Assert.That(view.CosmeticFallEffectElapsed,Is.EqualTo(.35f).Within(.00001f));
        SamplePair(soul,hats,0);Assert.AreEqual(position,prop.transform.position);Assert.AreEqual(color,prop.color);
        SamplePair(soul,hats,.349f);Assert.IsTrue(prop.enabled);Assert.IsTrue(Prop(hats).enabled);
        SamplePair(soul,hats,.002f);Assert.IsFalse(prop.enabled);Assert.IsFalse(Prop(hats).enabled);
        yield return null;Assert.AreEqual(0,layer.transform.childCount);
    }
    [UnityTest] public IEnumerator Qa20HatSettlesHoldsAndFadesWithoutReplayingTheFall()
    {
        var hat=ActivePlay(CharacterSkinKillKind.NutcrackerHats);
        Sample(hat,.846f);
        var prop=Prop(hat);
        Assert.IsTrue(view.DeathFinished);
        var rest=prop.transform.position;
        Sample(hat,1.09f);
        Assert.AreEqual(1f,prop.color.a,.001f);
        Assert.Less(Vector3.Distance(rest,prop.transform.position),.00001f);
        Sample(hat,.16f);Assert.AreEqual(.5f,prop.color.a,.002f);
        Sample(hat,.151f);Assert.IsFalse(prop.enabled);
        yield return null;Assert.AreEqual(0,layer.transform.childCount);
    }
    [UnityTest] public IEnumerator RevivalAndParentDisposalCancelWaitingAndPlayingEffects()
    {
        var waiting=ActivePlay(CharacterSkinKillKind.BlueSoul);Sample(waiting,.1f);
        victim.ResetForCombat();view.Revive();Sample(waiting,0);
        Assert.IsFalse(Prop(waiting).enabled);yield return null;Assert.AreEqual(0,layer.transform.childCount);
        victim.ApplyDamage(10000);view.Die();var playing=ActivePlay(CharacterSkinKillKind.BlueSoul);Sample(playing,.846f);
        Assert.IsTrue(Prop(playing).enabled);layer.SetActive(false);Assert.IsFalse(Prop(playing).enabled);
        Assert.IsFalse(view.Renderer.forceRenderingOff);Assert.AreSame(originalMaterial,view.Renderer.sharedMaterial);
        Object.Destroy(layer);yield return null;
    }
    [UnityTest] public IEnumerator StaleContextCancelsWithoutChangingHealthOrCell()
    {
        bool current=true;var effect=ActivePlay(CharacterSkinKillKind.BlueSoul,()=>current);Sample(effect,.846f);
        int health=victim.CurrentHealth;var cell=victim.CurrentCell;current=false;Sample(effect,0);
        Assert.IsFalse(Prop(effect).enabled);Assert.IsFalse(view.Renderer.forceRenderingOff);
        Assert.AreEqual(health,victim.CurrentHealth);Assert.AreSame(cell,victim.CurrentCell);
        yield return null;Assert.AreEqual(0,layer.transform.childCount);
    }
    [UnityTest] public IEnumerator OwnNutcrackerDeathWaitsForFallAndAttributedRemateReplacesIt()
    {
        var skin=CharacterSkinCatalog.Find("wudo-nutcracker");Assert.NotNull(skin);
        var own=CharacterSkinKillPlayer.PlayOwnDeath(layer.transform,skin,victim,view,.65f,()=>true);
        Assert.NotNull(own);Sample(own,.45f);Assert.IsFalse(Prop(own).enabled);
        Sample(own,.05f);Assert.IsTrue(Prop(own).enabled);Assert.IsFalse(view.DeathFinished);
        Assert.AreSame(own,CharacterSkinKillPlayer.PlayOwnDeath(layer.transform,skin,victim,view,.65f,()=>true));
        var remate=ActivePlay(CharacterSkinKillKind.NutcrackerHats);Assert.AreNotSame(own,remate);
        Assert.IsFalse(Prop(own).enabled);Sample(remate,0);Assert.IsTrue(Prop(remate).enabled);
        Assert.AreSame(remate,CharacterSkinKillPlayer.PlayOwnDeath(layer.transform,skin,victim,view,.65f,()=>true));
        Assert.AreEqual(1,layer.GetComponentsInChildren<SpriteRenderer>(true).Count(p=>p.enabled));
        yield return null;Assert.AreEqual(1,layer.transform.childCount);
    }
    [UnityTest] public IEnumerator AuthoredNutcrackerSummonDecoratesOnlyDuringLateFallAndKeepsNativeClock()
    {
        victim.Initialize("nutcracker summon",BoardSide.Red,new UnitStats(20,0),true);
        var clips=Enumerable.Range(0,8).Select(_=>new UnitDirectionalAnimation{Death=new[]{sprite}}).ToArray();
        view.Configure(victim,null,new UnitArt{Id="dummy",Portrait=sprite,WorldWidth=1,ReferencePixelWidth=4,
            DirectionalAnimations=clips,AuthoredBodyMotion=true,PreferDirectionalClips=true});
        typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden).Invoke(view,new object[]{0f});
        victim.ApplyDamage(10000);view.Die();Assert.IsTrue(victim.IsCombatSummon);
        var effect=CharacterSkinKillPlayer.PlayOwnDeath(layer.transform,CharacterSkinCatalog.Find("wudo-nutcracker"),victim,view,.65f,()=>true);
        Assert.NotNull(effect);Sample(effect,.45f);Assert.IsFalse(Prop(effect).enabled);
        Sample(effect,.05f);Assert.IsTrue(Prop(effect).enabled);Assert.IsFalse(view.DeathFinished);
        Assert.LessOrEqual(Prop(effect).color.a+view.Renderer.color.a,1.00001f);
        Sample(effect,.346f);var position=Prop(effect).transform.position;var color=Prop(effect).color;
        Sample(effect,0);Assert.AreEqual(position,Prop(effect).transform.position);Assert.AreEqual(color,Prop(effect).color);
        Sample(effect,.01f);
        var landed=Prop(effect).transform.position;var scale=Prop(effect).transform.localScale;
        Sample(effect,1.08f);
        Assert.AreEqual(landed,Prop(effect).transform.position);
        Assert.AreEqual(scale,Prop(effect).transform.localScale);
        Assert.IsTrue(Prop(effect).enabled);Assert.AreEqual(1f,Prop(effect).color.a,.001f);
        Sample(effect,.16f);Assert.That(Prop(effect).color.a,Is.InRange(.47f,.59f));
        var paused=Prop(effect).color;Sample(effect,0f);Assert.AreEqual(paused,Prop(effect).color);
        Sample(effect,.17f);Assert.IsFalse(Prop(effect).enabled);
        yield return null;Assert.AreEqual(0,layer.transform.childCount);
    }
    [UnityTest] public IEnumerator CloneUsesItsNormalDefeatWithoutAnExtraGhost()
    {
        view.BindCloneAppearance(()=>true);var effect=ActivePlay(CharacterSkinKillKind.BlueSoul);Sample(effect,.1f);
        Assert.LessOrEqual(view.Renderer.color.a,UnitPresentation.CloneBodyOpacity);Assert.IsFalse(Prop(effect).enabled);
        Assert.IsEmpty(effect.GetComponentsInChildren<Transform>(true).Where(t=>t.name.Contains("copy")));
        Sample(effect,.55f);Assert.IsTrue(view.DeathFinished);Assert.IsFalse(view.Renderer.enabled);Assert.IsTrue(Prop(effect).enabled);
        Assert.IsFalse(view.Renderer.forceRenderingOff);Assert.AreSame(originalMaterial,view.Renderer.sharedMaterial);
        effect.Cancel();yield return null;Assert.AreEqual(0,layer.transform.childCount);
    }
}
