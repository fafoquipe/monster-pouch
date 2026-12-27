#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

// Place in the existing Editor test assembly; does not run or alter combat simulation.
public sealed class OwnAttackFxRegressionTests
{
    [Test]
    public void ConsecutiveApplyKeepsNativeSizeAndRotationStable()
    {
        var go=new GameObject("own-fx-test",typeof(RectTransform),typeof(Image));
        var texture=new Texture2D(32,32);var native=Sprite.Create(texture,new Rect(0,0,32,32),Vector2.one*.5f);
        var authored=Sprite.Create(texture,new Rect(0,0,32,32),Vector2.one*.5f);
        var library=ScriptableObject.CreateInstance<EightDirectionAttackFxLibrary>();
        library.Clips=new[]{new EightDirectionAttackFxClip{UnitId="test",Action="attack",Layer="flight",Directional=true,
            Frames=Enumerable.Repeat(authored,64).ToArray(),VisibleRects=Enumerable.Repeat(new Rect(.25f,.25f,.5f,.5f),64).ToArray()}};
        var lease=new OwnAttackFxRuntime.Lease{Unit="test",Action="attack"};
        typeof(OwnAttackFxRuntime.Lease).GetField("Library",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(lease,library);
        var image=go.GetComponent<Image>();image.sprite=native;image.preserveAspect=false;
        image.rectTransform.sizeDelta=new Vector2(80,60);image.rectTransform.localRotation=Quaternion.Euler(0,0,31);
        Assert.That(OwnAttackFxRuntime.Apply(image,lease,"flight",Vector3.up,.3f),Is.True);
        var size=image.rectTransform.sizeDelta;var rotation=image.rectTransform.localRotation;
        for(int i=0;i<12;i++){
            Assert.That(OwnAttackFxRuntime.Apply(image,lease,"flight",Vector3.up,.3f),Is.True);
            Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(size));
            Assert.That(Quaternion.Angle(image.rectTransform.localRotation,rotation),Is.LessThan(.001f));
        }
        // EditMode does not dispatch MonoBehaviour callbacks for this non-ExecuteAlways
        // binding. Unit-test the cleanup method explicitly; PlayMode owns the
        // engine-driven pool lifecycle checks.
        var binding=image.GetComponent<OwnAttackFxBinding>();
        typeof(OwnAttackFxBinding).GetMethod("OnDisable",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(binding,null);
        Assert.That(image.sprite,Is.EqualTo(native));
        Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(new Vector2(80,60)));
        Assert.That(Quaternion.Angle(image.rectTransform.localRotation,Quaternion.Euler(0,0,31)),Is.LessThan(.001f));
        Assert.That(image.preserveAspect,Is.False);
        Object.DestroyImmediate(go);Object.DestroyImmediate(library);Object.DestroyImmediate(authored);Object.DestroyImmediate(native);Object.DestroyImmediate(texture);
    }
    [Test]
    public void AllRosterOriginalFlightsPreserveOrCorrectBothSidesWithoutAccumulation()
    {
        var go=new GameObject("all-roster-flight-calibration",typeof(RectTransform),typeof(Image));
        var texture=new Texture2D(8,8);var sprite=Sprite.Create(texture,new Rect(0,0,8,8),Vector2.one*.5f);
        var image=go.GetComponent<Image>();
        try
        {
            foreach(string unit in SmoothAttackFxCatalog.UnitIds)
            foreach(float angle in new[]{0f,45f,90f,135f,180f,225f,270f,315f})
            {
                // A fresh native pose, as supplied by every real flight producer.
                go.SetActive(false);go.SetActive(true);
                image.sprite=sprite;image.preserveAspect=true;
                image.rectTransform.sizeDelta=new Vector2(80,60);image.rectTransform.localScale=Vector3.one;
                image.rectTransform.localRotation=Quaternion.Euler(0,0,angle);
                var direction=new Vector3(Mathf.Cos(angle*Mathf.Deg2Rad),Mathf.Sin(angle*Mathf.Deg2Rad));
                float expectedAngle=angle+(unit=="anuik"||unit=="kayon"?180:0);
                float expectedScale=unit=="anuik"?1.30f:1;
                for(int repeat=0;repeat<12;repeat++)
                {
                    OwnAttackFxRuntime.CorrectOriginalFlight(image,unit,direction);
                    Assert.That(Quaternion.Angle(image.rectTransform.localRotation,Quaternion.Euler(0,0,expectedAngle)),Is.LessThan(.002f),unit+"/"+angle);
                    Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(new Vector2(80,60)*expectedScale),unit);
                    Assert.AreSame(sprite,image.sprite);Assert.IsTrue(image.preserveAspect);
                    Assert.AreEqual(Vector3.one,image.rectTransform.localScale);
                }
            }
        }
        finally{Object.DestroyImmediate(go);Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);}
    }
    [TestCase("anuik")][TestCase("kayon")]
    public void OriginalFlightCorrectionsFollowCurvesReboundsAndNativeFrameResets(string unit)
    {
        var go=new GameObject("curve-rebound-calibration",typeof(RectTransform),typeof(Image));
        var texture=new Texture2D(8,8);var sprite=Sprite.Create(texture,new Rect(0,0,8,8),Vector2.one*.5f);
        var image=go.GetComponent<Image>();image.sprite=sprite;
        var heading=new ProjectileFlightHeading();var point=Vector2.zero;
        try
        {
            foreach(var delta in new[]{Vector2.up,Vector2.right,Vector2.down,Vector2.left,Vector2.up,Vector2.zero})
            {
                point+=delta;float angle=heading.Sample(point,Vector2.up);
                image.rectTransform.sizeDelta=new Vector2(80,60);
                image.rectTransform.localRotation=Quaternion.Euler(0,0,angle);
                for(int repeat=0;repeat<3;repeat++)
                {
                    Assert.IsFalse(OwnAttackFxRuntime.ApplyBound(image,unit,"attack","flight",heading.Direction,0));
                    Assert.That(Quaternion.Angle(image.rectTransform.localRotation,Quaternion.Euler(0,0,angle+180)),Is.LessThan(.002f));
                    Assert.AreEqual(new Vector2(80,60)*(unit=="anuik"?1.30f:1),image.rectTransform.sizeDelta);
                    Assert.AreSame(sprite,image.sprite,"Original-flight gate must run before Smooth replacement.");
                }
            }
        }
        finally{Object.DestroyImmediate(go);Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);}
    }
    [TestCase("anuik")][TestCase("kayon")]
    public void ImpactsNeverEnterOriginalFlightCorrection(string unit)
    {
        Assert.IsFalse(OwnAttackFxRuntime.UsesOriginalProjectile(unit,"impact"));
        Assert.IsFalse(OwnAttackFxRuntime.UsesOriginalProjectile(unit,"activation"));
        Assert.IsTrue(OwnAttackFxRuntime.UsesOriginalProjectile(unit,"flight"));
        Assert.That(SmoothAttackFxCatalog.UnitIds,Does.Contain(unit));
    }
    [Test]
    public void WudoNutcrackerUsesTheSameKayonProjectileWithoutScaleChange()
    {
        var skin=CharacterSkinCatalog.All.Single(x=>x.Id=="wudo-nutcracker");
        Assert.AreEqual("kayon",skin.CharacterId);
        Assert.AreEqual(1,OwnAttackFxRuntime.OriginalFlightScale(skin.CharacterId));
    }
    [Test]
    public void MissingAtlasDoesNotEraseNativeImageWhenDisabled()
    {
        var go=new GameObject("own-fx-missing-test",typeof(RectTransform),typeof(Image));
        var texture=new Texture2D(8,8);var sprite=Sprite.Create(texture,new Rect(0,0,8,8),Vector2.one*.5f);
        var image=go.GetComponent<Image>();image.sprite=sprite;image.rectTransform.sizeDelta=new Vector2(41,29);
        Assert.That(OwnAttackFxRuntime.ApplyBound(image,"__missing_atlas_test__","attack","flight",Vector3.right,.3f),Is.False);
        go.SetActive(false);Assert.That(image.sprite,Is.EqualTo(sprite));
        Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(new Vector2(41,29)));
        Object.DestroyImmediate(go);Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);
    }
}
#endif
