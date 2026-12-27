using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

// Synthetic in-memory sprites only. Does not accept final art or touch profiles/accounts.
// Unity PlayMode runner executes these fixtures serially; bundled NUnit omits NonParallelizable.
public sealed class SkinPresentationOptimizationPlayTests
{
    const BindingFlags PrivateStatic=BindingFlags.Static|BindingFlags.NonPublic;
    readonly List<Object> owned=new List<Object>();
    readonly List<IDisposable> running=new List<IDisposable>();
    string[] directions;
    Texture2D texture;
    GameObject layer;
    Dictionary<string,Dictionary<string,Sprite>> Atlases=>
        (Dictionary<string,Dictionary<string,Sprite>>)typeof(CharacterSkinArtwork).GetField("atlases",PrivateStatic).GetValue(null);
    Dictionary<string,Sprite> Singles=>
        (Dictionary<string,Sprite>)typeof(CharacterSkinArtwork).GetField("singleSprites",PrivateStatic).GetValue(null);

    [SetUp] public void Setup()
    {
        CharacterSkinArtwork.Clear();directions=(string[])CharacterSkinArtwork.Directions.Clone();
        texture=new Texture2D(4,4);owned.Add(texture);layer=new GameObject("synthetic skin optimization fixture");owned.Add(layer);
    }
    [TearDown] public void Cleanup()
    {
        foreach(var routine in running)routine.Dispose();running.Clear();
        if(directions!=null)Array.Copy(directions,CharacterSkinArtwork.Directions,8);
        CharacterSkinArtwork.Clear();
        for(int i=owned.Count-1;i>=0;i--)if(owned[i]!=null)Object.DestroyImmediate(owned[i]);owned.Clear();
    }
    Sprite Make(string name)
    {
        var sprite=Sprite.Create(texture,new Rect(0,0,4,4),new Vector2(.5f,0),4);sprite.name=name;owned.Add(sprite);return sprite;
    }
    Dictionary<string,Sprite> Sheet(string path,IEnumerable<string> names)
    {
        var sheet=new Dictionary<string,Sprite>(StringComparer.Ordinal);
        foreach(var name in names)sheet[name]=Make(name);Atlases[path]=sheet;return sheet;
    }
    void Seed(CharacterSkin skin)
    {
        var names=new List<string>();
        foreach(var direction in CharacterSkinArtwork.Directions)foreach(var pose in CharacterSkinArtwork.PoseNames)names.Add(direction+"-"+pose);
        Sheet(skin.ResourceRoot+"atlas",names);
        Singles[skin.ResourceRoot+"icon"]=Make("fixture-icon");Singles[skin.ResourceRoot+"preview"]=Make("fixture-preview");
    }
    static UnitArt Source(string id,int length=8)
    {
        var source=new UnitArt{Id=id,WorldWidth=1.23f,ReferencePixelWidth=17,FootPivot=new Vector2(.2f,.3f),
            VitalsHeadAnchor=new Vector2(.1f,.8f),TravelMotion=UnitTravelMotion.Flying,AbilityAnimationDuration=2.7f};
        source.DirectionalAnimations=length<0?null:new UnitDirectionalAnimation[length];
        if(length>0)for(int i=0;i<length;i++)
        {
            var clip=new UnitDirectionalAnimation();
            foreach(var field in typeof(UnitDirectionalAnimation).GetFields(BindingFlags.Public|BindingFlags.Instance))
            {
                if(field.FieldType==typeof(float))field.SetValue(clip,.123f+i*.11f);
                else if(field.FieldType==typeof(int))field.SetValue(clip,7+i);
                else if(field.FieldType==typeof(bool))field.SetValue(clip,true);
            }
            source.DirectionalAnimations[i]=clip;
        }
        return source;
    }
    static void Inherited(UnitDirectionalAnimation actual,UnitDirectionalAnimation original)
    {
        var expected=original??new UnitDirectionalAnimation();Assert.AreNotSame(actual,original);
        foreach(var field in typeof(UnitDirectionalAnimation).GetFields(BindingFlags.Public|BindingFlags.Instance))
        {
            if(field.FieldType.IsArray)continue;
            object value=field.Name=="AttackContactFrame"?(object)1:
                field.Name=="FlipX"||field.Name=="MoveFlipX"||field.Name=="SpecialFlipX"?false:field.GetValue(expected);
            Assert.AreEqual(value,field.GetValue(actual),field.Name);
        }
    }
    static void Vec(Vector3 expected,Vector3 actual)=>Assert.Less(Vector3.Distance(expected,actual),.00001f);

    [TestCase("pombu-dragon")] [TestCase("bugrum-santa-claus")] [TestCase("floru-christmas-tree")]
    [TestCase("brol-decorated")] [TestCase("wudo-nutcracker")]
    public void HeroCopiesPreserveScalarsPosesGeometryAndSourceIsolation(string id)
    {
        var skin=CharacterSkinCatalog.Find(id);Seed(skin);var source=Source(skin.CharacterId);source.Portrait=Make("base");
        string before=JsonUtility.ToJson(source);var actual=CharacterSkinArtwork.Resolve(source,skin);
        Assert.AreNotSame(source,actual);Assert.AreEqual(before,JsonUtility.ToJson(source));
        Assert.AreSame(actual,CharacterSkinArtwork.Resolve(source,skin));Assert.AreSame(skin,CharacterSkinArtwork.Variant(actual));
        var idle=Atlases[skin.ResourceRoot+"atlas"]["north-idle"];
        Atlases[skin.ResourceRoot+"atlas"].Remove("north-idle");
        Assert.AreSame(source,CharacterSkinArtwork.Resolve(source,skin),"Cached variants still revalidate completeness");
        Atlases[skin.ResourceRoot+"atlas"]["north-idle"]=idle;
        Assert.AreEqual(source.WorldWidth,actual.WorldWidth);Assert.AreEqual(source.TravelMotion,actual.TravelMotion);
        Assert.AreEqual(source.AbilityAnimationDuration,actual.AbilityAnimationDuration);
        Assert.AreEqual(Vector2.zero,actual.FootPivot);Assert.AreEqual(4,actual.ReferencePixelWidth);
        Assert.AreEqual(source.VitalsHeadAnchor,actual.VitalsHeadAnchor);
        for(int d=0;d<8;d++)
        {
            var f=(UnitFacing)d;var clip=actual.Animation(f);Inherited(clip,source.Animation(f));
            Sprite Pose(string pose)=>CharacterSkinArtwork.Pose(skin,f,pose);
            CollectionAssert.AreEqual(new[]{Pose("idle"),Pose("breath"),Pose("idle")},clip.Idle);
            CollectionAssert.AreEqual(new[]{Pose("idle"),Pose("hop"),Pose("idle")},clip.Move);
            Assert.AreSame(clip.Move,clip.HopLeft);Assert.AreSame(clip.Move,clip.HopRight);
            CollectionAssert.AreEqual(new[]{Pose("basic-windup"),Pose("basic-hit"),Pose("idle")},clip.Attack);
            CollectionAssert.AreEqual(new[]{Pose("main-windup"),Pose("main-hit"),Pose("idle")},clip.Special);
            CollectionAssert.AreEqual(new[]{Pose("down")},clip.Death);
            CollectionAssert.AreEqual(new[]{Pose("down"),Pose("idle")},clip.Revive);
            Assert.IsEmpty(clip.OpeningJump);Assert.IsEmpty(clip.Tunnel);
        }
        var other=Source(skin.CharacterId);var second=CharacterSkinArtwork.Resolve(other,skin);Assert.AreNotSame(actual,second);
        actual.Animation(UnitFacing.North).SpecialDuration=99;
        Assert.AreNotEqual(99,source.Animation(UnitFacing.North).SpecialDuration);
        Assert.AreNotEqual(99,second.Animation(UnitFacing.North).SpecialDuration);
        var wrong=CharacterSkinCatalog.Find(id=="pombu-dragon"?"bugrum-santa-claus":"pombu-dragon");
        Assert.AreSame(source,CharacterSkinArtwork.Resolve(source,wrong));
        source.Animation(UnitFacing.North).SpecialDuration=8.25f;CharacterSkinArtwork.Clear();Seed(skin);
        var rebuilt=CharacterSkinArtwork.Resolve(source,skin);Assert.AreNotSame(actual,rebuilt);
        Assert.AreEqual(8.25f,rebuilt.Animation(UnitFacing.North).SpecialDuration);
    }

    [TestCase(-1)] [TestCase(0)] [TestCase(3)] [TestCase(8)]
    public void NullShortAndNullEntryClipsKeepOriginalDefaults(int length)
    {
        var skin=CharacterSkinCatalog.Find("pombu-dragon");Seed(skin);var source=Source(skin.CharacterId,length);
        if(length>0)source.DirectionalAnimations[0]=null;
        var actual=CharacterSkinArtwork.Resolve(source,skin);
        for(int d=0;d<8;d++)Inherited(actual.Animation((UnitFacing)d),source.Animation((UnitFacing)d));
    }

    [Test] public void MissingPrivateClipsFallBackAndExistingPrivateCopiesAreReused()
    {
        var source=Source("fixture");source.DirectionalAnimations[0].Idle=new[]{Make("source-idle")};
        var original=source.Animation(UnitFacing.North);var method=typeof(CharacterSkinArtwork).GetMethod("CopiedAnimation",PrivateStatic);
        foreach(var copies in new[]{null,Array.Empty<UnitDirectionalAnimation>(),new[]{original}})
        {
            var result=(UnitDirectionalAnimation)method.Invoke(null,new object[]{source,copies,0});
            Assert.AreNotSame(original,result);Assert.AreEqual(JsonUtility.ToJson(original),JsonUtility.ToJson(result));
        }
        var privateCopy=JsonUtility.FromJson<UnitDirectionalAnimation>(JsonUtility.ToJson(original));
        Assert.AreSame(privateCopy,method.Invoke(null,new object[]{source,new[]{privateCopy},0}));
    }

    [TestCase("floru-christmas-tree","flower")] [TestCase("brol-decorated","brol-tree")]
    [TestCase("wudo-nutcracker","dummy")]
    public void SummonCopiesPreserveTimingAndOnlyReplaceAuthorizedOwnerArt(string id,string sourceId)
    {
        if(id=="brol-decorated")sourceId=MonsterPouch.Gameplay.Match.BrolReworkDefinition.Tree;
        var skin=CharacterSkinCatalog.Find(id);
        Sheet("MonsterPouch/CharacterSkins/effects",new[]{"floru-tree-idle","floru-tree-bloom"});
        Sheet("MonsterPouch/CharacterSkins/brol-decorated/effects",new[]{"brol-tree-idle","brol-tree-twinkle"});
        var names=new List<string>();foreach(var direction in directions)foreach(var pose in new[]{"idle","breath","attack","down"})names.Add(direction+"-"+pose);
        Sheet(skin.ResourceRoot+"summons",names);
        var source=Source(sourceId);string before=JsonUtility.ToJson(source);var actual=CharacterSkinArtwork.Summon(source,skin);
        Assert.AreNotSame(source,actual);Assert.AreEqual(before,JsonUtility.ToJson(source));
        Assert.AreSame(actual,CharacterSkinArtwork.Summon(source,skin));
        Assert.AreSame(source,CharacterSkinArtwork.Summon(source,CharacterSkinCatalog.Find("pombu-dragon")));
        for(int d=0;d<8;d++)
        {
            var f=(UnitFacing)d;var clip=actual.Animation(f);Inherited(clip,source.Animation(f));
            Sprite Pose(string pose,int phase)=>id=="wudo-nutcracker"?CharacterSkinArtwork.SummonPose(skin,f,pose):CharacterSkinEffects.Prop(skin,phase);
            var idle=Pose("idle",0);var breath=Pose("breath",1);var attack=Pose("attack",1);var down=Pose("down",0);
            CollectionAssert.AreEqual(new[]{idle,breath,idle},clip.Idle);CollectionAssert.AreEqual(new[]{idle,breath,idle},clip.Move);
            Assert.AreSame(clip.Move,clip.HopLeft);Assert.AreSame(clip.Move,clip.HopRight);
            CollectionAssert.AreEqual(new[]{idle,attack,idle},clip.Attack);CollectionAssert.AreEqual(new[]{down},clip.Death);
            CollectionAssert.AreEqual(new[]{down,idle},clip.Revive);
            Assert.IsEmpty(clip.Special);Assert.IsEmpty(clip.OpeningJump);Assert.IsEmpty(clip.Tunnel);
        }
    }

    [Test] public void ActionAnimationSetsRemainPrivateAndObserveLaterSourceEdits()
    {
        var skin=CharacterSkinCatalog.Find("pombu-dragon");Seed(skin);var source=new CharacterAnimationSet();
        source.Basic.PreparationSpeed=.43f;source.Main.ReleaseSpeed=2.31f;source.Passive.VisualDuration=3.7f;source.Tricks[1].ShakeOnAction=true;
        string before=JsonUtility.ToJson(source);var a=CharacterSkinArtwork.Animations(source,skin);var b=CharacterSkinArtwork.Animations(source,skin);
        Assert.AreEqual(before,JsonUtility.ToJson(source));Assert.AreNotSame(a,b);Assert.AreEqual(.43f,a.Basic.PreparationSpeed);
        Assert.AreEqual(2.31f,a.Main.ReleaseSpeed);Assert.AreEqual(3.7f,a.Passive.VisualDuration);Assert.IsTrue(a.Tricks[1].ShakeOnAction);
        Assert.AreNotSame(a.Basic,b.Basic);Assert.AreNotSame(a.Basic.DirectionalClips,b.Basic.DirectionalClips);
        Assert.AreNotSame(a.Basic.DirectionalClips[0].Frames,b.Basic.DirectionalClips[0].Frames);
        a.Basic.DirectionalClips[0].Frames[0]=null;Assert.NotNull(b.Basic.DirectionalClips[0].Frames[0]);
        source.Main.ReleaseSpeed=7.25f;var c=CharacterSkinArtwork.Animations(source,skin);
        Assert.AreEqual(7.25f,c.Main.ReleaseSpeed);Assert.AreEqual(2.31f,b.Main.ReleaseSpeed);
    }

    [Test] public void SingleSpriteCacheRetriesMissesDestroyedSpritesAndClear()
    {
        var skin=(CharacterSkin)Activator.CreateInstance(typeof(CharacterSkin),BindingFlags.Instance|BindingFlags.NonPublic,null,
            new object[]{"__skin-optimization-native-fixture__","popow","Fixture","Fixture",false},null);
        Assert.IsNull(CharacterSkinArtwork.Icon(skin));Assert.IsFalse(Singles.ContainsKey(skin.ResourceRoot+"icon"));
        var icon=Make("cached-icon");Singles[skin.ResourceRoot+"icon"]=icon;
        var preview=Make("cached-preview");Singles[skin.ResourceRoot+"preview"]=preview;
        Assert.AreSame(icon,CharacterSkinArtwork.Icon(skin));Assert.AreSame(preview,CharacterSkinArtwork.Preview(skin));
        Object.DestroyImmediate(icon);Assert.IsNull(CharacterSkinArtwork.Icon(skin));Assert.IsFalse(Singles.ContainsKey(skin.ResourceRoot+"icon"));
        CharacterSkinArtwork.Clear();Assert.IsEmpty(Singles);Assert.IsEmpty(Atlases);
        Assert.IsNull(CharacterSkinArtwork.Preview(skin));Assert.IsFalse(Singles.ContainsKey(skin.ResourceRoot+"preview"));
    }

    [Test] public void DashPreservesBoundariesMutableDirectionNamesAndAtlasInvalidation()
    {
        const string path="MonsterPouch/CharacterSkins/pombu-dragon/dash";
        var names=new List<string>();foreach(var direction in directions)for(int p=0;p<2;p++)names.Add(direction+"-dash-"+p);
        var sheet=Sheet(path,names);
        float[] samples={-.1f,0,.2499f,.25f,.4999f,.5f,.7499f,.75f,1,1.1f};int[] phases={0,0,0,1,1,0,0,1,1,1};
        for(int d=0;d<8;d++)for(int s=0;s<samples.Length;s++)
            Assert.AreSame(sheet[directions[d]+"-dash-"+phases[s]],CharacterSkinEffects.DragonDash((UnitFacing)d,samples[s]));
        CharacterSkinArtwork.Directions[0]="fixture-renamed";sheet["fixture-renamed-dash-0"]=Make("renamed");
        Assert.AreSame(sheet["fixture-renamed-dash-0"],CharacterSkinEffects.DragonDash(UnitFacing.North,0));
        CharacterSkinArtwork.Directions[0]=null;sheet["-dash-0"]=Make("null-direction");
        Assert.AreSame(sheet["-dash-0"],CharacterSkinEffects.DragonDash(UnitFacing.North,0));
        CharacterSkinArtwork.Clear();var replacement=Sheet(path,new[]{"-dash-0"});
        Assert.AreSame(replacement["-dash-0"],CharacterSkinEffects.DragonDash(UnitFacing.North,0));
        Assert.IsNull(CharacterSkinEffects.DragonDash((UnitFacing)(-1),0));Assert.IsNull(CharacterSkinEffects.DragonDash((UnitFacing)8,0));
    }

    [UnityTest] public IEnumerator GiftsMatchOriginalSamplesPauseReloadCancelAndComplete()
    {
        const string path="MonsterPouch/CharacterSkins/effects";
        string[] names={"gift-closed","gift-flight","gift-open","gift-confetti"};
        foreach(bool cancel in new[]{false,true})
        {
            var sheet=Sheet(path,names);float delta=0;bool live=true;
            var from=new Vector3(-2,.5f,0);var through=new Vector3(1,2,0);var to=new Vector3(4,-1,0);const float width=1.5f;
            float first=Vector3.Distance(from,through),total=first+Vector3.Distance(through,to),split=first/total;
            var routine=CharacterSkinEffects.GiftVolley(layer.transform,from,through,to,1,width,180,()=>delta,()=>live);
            running.Add((IDisposable)routine);float elapsed=0;
            for(int step=0;step<18;step++)
            {
                if(cancel&&step==10){live=false;break;}
                if(step==10){CharacterSkinArtwork.Clear();sheet=Sheet(path,names);}
                delta=step<2?0:.0625f;Assert.IsTrue(routine.MoveNext());
                Assert.AreEqual(3,layer.transform.childCount);
                for(int i=0;i<3;i++)
                {
                    var gift=layer.transform.Find("pombu-super-gift-"+i).GetComponent<SpriteRenderer>();
                    float start=i*.12f,t=Mathf.Clamp01((elapsed-start)/(1-start));int frame=t<.70f?1:t<.88f?2:3;
                    Assert.AreSame(sheet[names[frame]],gift.sprite);Assert.AreEqual(elapsed>=start,gift.enabled);Assert.AreEqual(180+i,gift.sortingOrder);
                    Vector3 point=t<=split?Vector3.Lerp(from,through,t/split):Vector3.Lerp(through,to,(t-split)/(1-split));
                    Vec(point+Vector3.up*(width*(.18f+.55f*Mathf.Sin(t*Mathf.PI))),gift.transform.position);
                    float scale=width*.28f*(t<.88f?1:Mathf.Lerp(1,1.35f,(t-.88f)/.12f));Vec(Vector3.one*scale,gift.transform.localScale);
                    var rotation=Quaternion.Euler(0,0,Mathf.Sin(t*Mathf.PI)*(i%2==0?20:-20));Assert.Less(Quaternion.Angle(rotation,gift.transform.localRotation),.001f);
                    Assert.That(gift.color.a,Is.EqualTo(t<.88f?1:1-(t-.88f)/.12f).Within(.00001f));
                }
                elapsed+=delta;
            }
            Assert.IsFalse(routine.MoveNext());yield return null;Assert.AreEqual(0,layer.transform.childCount);
        }
    }

    [UnityTest] public IEnumerator DeathAndDefeatRespectPauseAndCancellationCleanup()
    {
        var skin=CharacterSkinCatalog.Find("pombu-dragon");Sheet("MonsterPouch/CharacterSkins/effects",new[]{"dragon-death","dragon-defeat"});
        foreach(bool defeat in new[]{false,true})
        {
            bool live=true;float delta=0;
            var routine=defeat?CharacterSkinEffects.PlayDefeat(layer.transform,skin,Vector3.zero,1,182,()=>delta,()=>live):
                CharacterSkinEffects.PlayDeath(layer.transform,skin,Vector3.zero,1,181,()=>delta,()=>live);
            running.Add((IDisposable)routine);Assert.IsTrue(routine.MoveNext());var renderer=layer.GetComponentInChildren<SpriteRenderer>();
            var position=renderer.transform.position;var scale=renderer.transform.localScale;var color=renderer.color;
            Assert.IsTrue(routine.MoveNext());Vec(position,renderer.transform.position);Vec(scale,renderer.transform.localScale);Assert.AreEqual(color,renderer.color);
            delta=.125f;Assert.IsTrue(routine.MoveNext());Assert.IsTrue(routine.MoveNext());
            Assert.AreNotEqual(position,renderer.transform.position);live=false;Assert.IsFalse(routine.MoveNext());
            yield return null;Assert.AreEqual(0,layer.transform.childCount);
        }
    }
}
