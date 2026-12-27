using System.Collections;
using System.IO;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

// Presentation fixture only: never changes a profile, terrain rules, seed count or balance.
public sealed class VeldorRootsVisualPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    GameObject owner,matchObject;
    DocumentedBattleEffects effects;
    MatchController match;
    object visual;
    IDictionary Ground => (IDictionary)typeof(DocumentedBattleEffects).GetField("persistentGround",Hidden).GetValue(effects);
    object Call(string name,params object[] args)=>typeof(DocumentedBattleEffects).GetMethod(name,Hidden).Invoke(effects,args);
    GameObject Root => (GameObject)visual.GetType().GetField("Root").GetValue(visual);
    void Age(float age)
    {
        visual.GetType().GetField("Age").SetValue(visual,age);
        typeof(DocumentedBattleEffects).GetMethod("SizeGroundRoots",BindingFlags.Static|BindingFlags.NonPublic).Invoke(null,new[]{visual});
    }
    [SetUp] public void Setup()
    {
        matchObject=new GameObject("roots-match");match=matchObject.AddComponent<MatchController>();match.enabled=false;
        owner=new GameObject("roots-presenter");effects=owner.AddComponent<DocumentedBattleEffects>();effects.enabled=false;
        typeof(DocumentedBattleEffects).GetField("match",Hidden).SetValue(effects,match);
    }
    [TearDown] public void Cleanup()
    {
        Object.DestroyImmediate(owner);Object.DestroyImmediate(matchObject);
    }
    void Create(Vector2 size)
    {
        visual=Call("CreatePersistentGroundVisual","veldor-roots",new Vector3(1,2,0),size);
        Ground.Add("fixture",visual);
    }
    [Test] public void AuthoredSpriteReplacesCracksAndStaysInsideBothTileAxes()
    {
        foreach(var cellSize in new[]{new Vector2(.26f,.18f),new Vector2(1.4f,-1.17f)})
        {
            Create(cellSize);Age(.22f);
            var sprite=Root.GetComponent<SpriteRenderer>();
            Assert.IsNotNull(sprite.sprite,"Missing roots-toy-v1 sprite/import contract.");
            Assert.AreEqual("roots-toy-v1",sprite.sprite.name);
            Assert.AreEqual(Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial"),sprite.sharedMaterial);
            Assert.AreEqual(23,sprite.sortingOrder);
            Assert.IsEmpty(Root.GetComponentsInChildren<LineRenderer>());
            Assert.That(sprite.bounds.size.x,Is.EqualTo(Mathf.Abs(cellSize.x)*.88f).Within(.0001f));
            Assert.That(sprite.bounds.size.y,Is.EqualTo(Mathf.Abs(cellSize.y)*.84f).Within(.0001f));
            Assert.AreEqual(new Vector3(1,2,0),Root.transform.position);
            Object.DestroyImmediate(Root);Ground.Clear();
        }
    }
    [Test] public void GrowsOnceForPointTwoTwoSecondsThenStaysStill()
    {
        Create(Vector2.one);
        float previous=0;
        foreach(float age in new[]{0,.055f,.11f,.165f,.22f})
        {
            Age(age);float width=Root.GetComponent<SpriteRenderer>().bounds.size.x;
            Assert.Greater(width,previous);Assert.LessOrEqual(width,.8801f);previous=width;
        }
        var settled=Root.transform.localScale;Age(10);
        Assert.AreEqual(settled,Root.transform.localScale);
        Assert.AreEqual(Color.white,Root.GetComponent<SpriteRenderer>().color);
    }
    [UnityTest] public IEnumerator PauseFreezesGrowthAndPruneUsesExistingLifecycle()
    {
        Create(Vector2.one);Age(.08f);
        typeof(MatchController).GetProperty("Paused").SetValue(match,true);
        var before=Root.transform.localScale;var alpha=Root.GetComponent<SpriteRenderer>().color;
        yield return null;Call("AnimatePersistentGround");
        Assert.AreEqual(before,Root.transform.localScale);Assert.AreEqual(alpha,Root.GetComponent<SpriteRenderer>().color);
        typeof(MatchController).GetProperty("Paused").SetValue(match,false);
        yield return null;Call("AnimatePersistentGround");
        Assert.Greater(Root.transform.localScale.x,before.x);
        var doomed=Root;Call("PrunePersistentGround");
        Assert.Zero(Ground.Count);yield return null;Assert.IsTrue(doomed==null);
        Create(Vector2.one);doomed=Root;Call("ClearPersistentGround");
        Assert.Zero(Ground.Count);yield return null;Assert.IsTrue(doomed==null);
    }
}
