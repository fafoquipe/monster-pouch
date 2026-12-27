#if UNITY_INCLUDE_TESTS
using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class AttackSpeedAuraPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    readonly List<GameObject> objects=new List<GameObject>();
    GameObject Make(string name,params Type[] types){var go=new GameObject(name,types);objects.Add(go);return go;}
    Image Image()
    {
        var parent=Make("aura-canvas",typeof(RectTransform),typeof(Canvas));
        var image=Make("projectile",typeof(RectTransform),typeof(UnityEngine.UI.Image)).GetComponent<Image>();
        image.transform.SetParent(parent.transform,false);image.rectTransform.sizeDelta=Vector2.one*24;return image;
    }
    BattleUnit Unit(BoardSide side,string id="bugaloo")
    {
        var stats=new UnitStats(100,1,range:5);
        typeof(UnitStats).GetField("definitionId",Hidden).SetValue(stats,id);
        var unit=Make("same-character").AddComponent<WhelpUnit>();unit.Initialize(id,side,stats);
        unit.gameObject.AddComponent<UnitPresentation>();return unit;
    }
    [TearDown]public void Cleanup()
    {for(int i=objects.Count-1;i>=0;i--)if(objects[i]!=null)Object.DestroyImmediate(objects[i]);objects.Clear();}

    [Test]public void SameCharacterUsesActualShadowProviderWithBothLocalSides()
    {
        var config=Resources.Load<MatchConfig>("MonsterPouch/MatchConfig");Assert.NotNull(config);
        var board=Make("board").AddComponent<BoardManager>();board.BuildBoard();
        var blue=Unit(BoardSide.Blue);var red=Unit(BoardSide.Red);
        blue.SetCurrentCell(board.GetCell(0,0));red.SetCurrentCell(board.GetCell(0,9));
        var match=Make("match").AddComponent<MatchController>();match.enabled=false;
        typeof(MatchController).GetProperty("Phase").SetValue(match,MatchPhase.Combat);
        var actors=(Dictionary<OwnedUnit,BattleUnit>)typeof(MatchController).GetField("actors",Hidden).GetValue(match);
        actors.Add(new OwnedUnit(config.Get("bugaloo")),blue);actors.Add(new OwnedUnit(config.Get("bugaloo")),red);
        var contacts=Make("contacts").AddComponent<OpponentEchoOwner>();
        var a=Image();var b=Image();
        foreach(var side in new[]{BoardSide.Blue,BoardSide.Red})
        {
            typeof(MatchController).GetProperty("Player").SetValue(match,new PouchState(config,19,"bugaloo",side));
            contacts.Configure(match);
            AttackSpeedAuraBinding.Clear(a);AttackSpeedAuraBinding.Clear(b);
            AttackSpeedAuraBinding.Sample(a,blue,Vector3.right,.2f,24);
            AttackSpeedAuraBinding.Sample(b,red,Vector3.right,.2f,24);
            var ally=side==BoardSide.Blue?a:b;var rival=side==BoardSide.Blue?b:a;
            Assert.AreEqual((Color)new Color32(18,57,120,255),ally.GetComponent<AttackSpeedAuraBinding>().Tint);
            Assert.AreEqual((Color)new Color32(115,18,72,255),rival.GetComponent<AttackSpeedAuraBinding>().Tint);
            Assert.AreEqual(blue.GetComponent<UnitPresentation>().ContactShadowTint,a.GetComponent<AttackSpeedAuraBinding>().Tint);
        }
    }
    [Test]public void CurvedMotionUsesPresentedTangentAndRepeatedProgressFreezesIt()
    {
        var image=Image();var tint=UnitPresentation.NeutralContactTint;
        AttackSpeedAuraBinding.Sample(image,null,Vector3.right,.1f,24,tint);
        image.rectTransform.localPosition=new Vector3(10,10);
        AttackSpeedAuraBinding.Sample(image,null,Vector3.right,.2f,24,tint);
        var binding=image.GetComponent<AttackSpeedAuraBinding>();
        Assert.That(Vector2.Dot(binding.Direction,new Vector2(1,1).normalized),Is.GreaterThan(.999f));
        var before=binding.Direction;var pos=binding.Graphic.rectTransform.position;
        for(int i=0;i<30;i++)AttackSpeedAuraBinding.Sample(image,null,Vector3.left,.2f,24,tint);
        Assert.AreEqual(before,binding.Direction);Assert.AreEqual(pos,binding.Graphic.rectTransform.position);
        Assert.AreEqual(1,image.transform.parent.GetComponentsInChildren<AttackSpeedAuraGraphic>(true).Length);
        Assert.AreEqual(1,image.transform.parent.GetComponentsInChildren<Image>(true).Length);
        Assert.AreEqual(image.transform.GetSiblingIndex()-1,binding.Graphic.transform.GetSiblingIndex());
    }
    [UnityTest]public IEnumerator PoolDisableAndImageHideClearWithoutDuplicatingOrOwningTheSprite()
    {
        var image=Image();var tint=UnitPresentation.NeutralContactTint;image.color=new Color(.4f,.7f,.2f,.6f);
        var size=image.rectTransform.sizeDelta;var rotation=image.transform.localRotation;
        AttackSpeedAuraBinding.Sample(image,null,Vector3.right,.2f,24,tint);
        var binding=image.GetComponent<AttackSpeedAuraBinding>();var graphic=binding.Graphic;
        image.gameObject.SetActive(false);Assert.IsFalse(graphic.enabled);
        image.gameObject.SetActive(true);AttackSpeedAuraBinding.Sample(image,null,Vector3.up,.2f,24,tint);
        Assert.AreSame(graphic,binding.Graphic);Assert.AreEqual(Vector2.up,binding.Direction);
        Assert.AreEqual(size,image.rectTransform.sizeDelta);Assert.AreEqual(rotation,image.transform.localRotation);
        Assert.AreEqual(new Color(.4f,.7f,.2f,.6f),image.color);
        image.enabled=false;yield return null;Assert.IsFalse(graphic.enabled);
        Object.Destroy(image.gameObject);yield return null;Assert.IsTrue(graphic==null,"Sibling graphic must not outlive its owner.");
    }
    [UnityTest]public IEnumerator ReleasedFlightRetainsTintAfterSourceDeathAndDestructionUntilItsOwnEnd()
    {
        var image=Image();var source=Unit(BoardSide.Red);source.GetComponent<UnitPresentation>().SetRivalContact(true);
        AttackSpeedAuraBinding.Sample(image,source,Vector3.right,.2f,24);
        var binding=image.GetComponent<AttackSpeedAuraBinding>();var tint=binding.Tint;
        source.SetState(UnitState.Dead);source.GetComponent<UnitPresentation>().SetRivalContact(false);
        AttackSpeedAuraBinding.Sample(image,source,Vector3.right,.3f,24);
        Assert.IsTrue(binding.Graphic.enabled);Assert.AreEqual(tint,binding.Tint);
        Object.Destroy(source.gameObject);yield return null;
        AttackSpeedAuraBinding.Sample(image,source,Vector3.right,.4f,24);
        Assert.IsTrue(binding.Graphic.enabled);Assert.AreEqual(tint,binding.Tint);
        AttackSpeedAuraBinding.Sample(image,source,Vector3.right,1,24);Assert.IsFalse(binding.Graphic.enabled);
    }
    [Test]public void ZeroExtentAndUnboundPreviewNeverCreateAnAura()
    {
        var image=Image();image.rectTransform.sizeDelta=Vector2.zero;
        AttackSpeedAuraBinding.Sample(image,null,Vector3.right,.2f,auraTint:UnitPresentation.NeutralContactTint);
        Assert.IsNull(image.GetComponent<AttackSpeedAuraBinding>());
        AttackSpeedAuraBinding.Sample(image,null,Vector3.right,.2f,24);
        Assert.IsNull(image.GetComponent<AttackSpeedAuraBinding>());
        AttackSpeedAuraBinding.Sample(image,null,Vector3.right,.2f,24,UnitPresentation.NeutralContactTint);
        Assert.AreEqual(UnitPresentation.NeutralContactTint,image.GetComponent<AttackSpeedAuraBinding>().Tint);
        AttackSpeedAuraBinding.Sample(image,null,Vector3.right,.3f,0,UnitPresentation.NeutralContactTint);
        Assert.IsFalse(image.GetComponent<AttackSpeedAuraBinding>().Graphic.enabled);
    }
    [Test]public void RepeatedSmoothBindingPreservesOpaqueSizePoseAndSingleAuraIncludingMoon()
    {
        var image=Image();image.sprite=SmoothAttackFxRuntime.Sprite("martio","moon");
        var tint=UnitPresentation.NeutralContactTint;
        OwnAttackFxRuntime.ApplyBound(image,"martio","attack","moon",Vector3.up,.3f,auraTint:tint);
        var size=image.rectTransform.sizeDelta;var scale=image.transform.localScale;var rotation=image.transform.localRotation;
        for(int i=0;i<50;i++)OwnAttackFxRuntime.ApplyBound(image,"martio","attack","moon",Vector3.up,.3f,auraTint:tint);
        Assert.AreEqual(size,image.rectTransform.sizeDelta);Assert.AreEqual(scale,image.transform.localScale);
        Assert.AreEqual(rotation,image.transform.localRotation);
        Assert.AreEqual(1,image.transform.parent.GetComponentsInChildren<AttackSpeedAuraGraphic>(true).Length);
        // An editable art speed may wrap/advance its pose clock ahead of the flight clock.
        OwnAttackFxRuntime.ApplyBound(image,"martio","attack","moon",Vector3.up,1.4f,auraTint:tint,auraProgress:.6f);
        Assert.IsTrue(image.GetComponent<AttackSpeedAuraBinding>().Graphic.enabled);
        OwnAttackFxRuntime.ApplyBound(image,"martio","attack","moon",Vector3.up,1,auraTint:tint);
        Assert.IsFalse(image.GetComponent<AttackSpeedAuraBinding>().Graphic.enabled);
    }
    [Test]public void MeshIsSoftBoundedColoredGeometryWithNoTextureOrOpaquePanel()
    {
        var image=Image();AttackSpeedAuraBinding.Sample(image,null,Vector3.right,.2f,24,UnitPresentation.NeutralContactTint);
        var graphic=image.GetComponent<AttackSpeedAuraBinding>().Graphic;
        using(var vh=new VertexHelper())
        {
            typeof(AttackSpeedAuraGraphic).GetMethod("OnPopulateMesh",Hidden,null,new[]{typeof(VertexHelper)},null).Invoke(graphic,new object[]{vh});
            Assert.That(vh.currentVertCount,Is.InRange(100,200));
            var v=UIVertex.simpleVert;int transparent=0;
            for(int i=0;i<vh.currentVertCount;i++)
            {
                vh.PopulateUIVertex(ref v,i);Assert.That(v.color.a,Is.LessThan(65));
                Assert.That(v.position.magnitude,Is.LessThan(40));if(v.color.a==0)transparent++;
            }
            Assert.That(transparent,Is.GreaterThan(25));Assert.IsFalse(graphic.raycastTarget);
        }
    }
    [Test]public void ReflectedMoonConesAndAnuikReboundKeepOriginalArtAndSourceWithoutAuraSizeDrift()
    {
        var texture=new Texture2D(40,20);var sprite=Sprite.Create(texture,new Rect(0,0,40,20),new Vector2(.5f,.5f));
        try
        {
            foreach(string id in new[]{"bugaloo","tokoro","anuik"})
            {
                var source=Unit(BoardSide.Red,id);source.GetComponent<UnitPresentation>().SetRivalContact(true);
                var withAura=Image();var plain=Image();
                foreach(var image in new[]{withAura,plain}){image.sprite=sprite;image.rectTransform.sizeDelta=new Vector2(40,20);}
                string action=id=="anuik"?"attack":"special";
                Assert.IsFalse(OwnAttackFxRuntime.ApplyBound(withAura,source.BaseStats.DefinitionId,action,"flight",Vector3.up,.3f,source:source));
                Assert.IsFalse(OwnAttackFxRuntime.ApplyBound(plain,id,action,"flight",Vector3.up,.3f));
                Assert.AreSame(sprite,withAura.sprite,id);Assert.AreSame(sprite,plain.sprite,id);
                Assert.AreEqual(plain.rectTransform.sizeDelta,withAura.rectTransform.sizeDelta,id);
                Assert.AreEqual(plain.transform.localScale,withAura.transform.localScale,id);
                Assert.AreEqual(plain.transform.localRotation,withAura.transform.localRotation,id);
                Assert.AreEqual(source.GetComponent<UnitPresentation>().ContactShadowTint,withAura.GetComponent<AttackSpeedAuraBinding>().Tint,id);
                Assert.IsNull(plain.GetComponent<AttackSpeedAuraBinding>());
            }
        }
        finally{Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);}
    }
}
#endif
