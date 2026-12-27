#if UNITY_INCLUDE_TESTS
using System.Collections;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class SmoothAttackFxPlaybackTests
{
    [UnityTest]
    public IEnumerator OriginalFlightsBypassBothReplacementLayersWithoutChangingTheProducer()
    {
        var go=new GameObject("original-flight-policy",typeof(RectTransform),typeof(Image));
        var image=go.GetComponent<Image>();
        var native=Resources.LoadAll<Sprite>("MonsterPouch/Suki/suki-fish")[0];
        foreach(string id in MonsterPouch.Gameplay.Presentation.SmoothAttackFxCatalog.UnitIds)
        foreach(string layer in new[]{"flight","mars","moon"})
        {
            if(id=="antidota")continue;
            image.sprite=native;image.preserveAspect=true;image.color=new Color(.8f,.6f,.4f,.7f);
            image.rectTransform.sizeDelta=new Vector2(39,23);
            image.rectTransform.localScale=new Vector3(-1,.83f,1);
            image.rectTransform.localRotation=Quaternion.Euler(0,0,31);
            foreach(string action in new[]{"attack","special","passive"})
            {
                Assert.That(OwnAttackFxRuntime.ApplyBound(image,id,action,layer,Vector3.left,.43f),Is.False,id+"/"+action+"/"+layer);
                Assert.That(image.sprite,Is.SameAs(native));Assert.That(image.preserveAspect,Is.True);
                Assert.That(image.color,Is.EqualTo(new Color(.8f,.6f,.4f,.7f)));
                Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(new Vector2(39,23)));
                Assert.That(image.rectTransform.localScale,Is.EqualTo(new Vector3(-1,.83f,1)));
                Assert.That(Quaternion.Angle(image.rectTransform.localRotation,Quaternion.Euler(0,0,31)),Is.LessThan(.001f));
            }
        }
        Assert.That(go.GetComponent<SmoothAttackFxBinding>(),Is.Null);
        Assert.That(go.GetComponent<OwnAttackFxBinding>(),Is.Null);
        Assert.That(OwnAttackFxRuntime.UsesOriginalProjectile("rosie","impact"),Is.False);
        Assert.That(OwnAttackFxRuntime.UsesOriginalProjectile("martio","moonImpact"),Is.False);
        foreach(string action in new[]{"attack","special"})
        {
            go.SetActive(false);go.SetActive(true);image.sprite=native;
            Assert.That(OwnAttackFxRuntime.ApplyBound(image,"antidota",action,"flight",Vector3.right,.4f),Is.True);
            Assert.That(image.sprite,Is.SameAs(SmoothAttackFxRuntime.Catalog("antidota").Resolve(action,"flight",out _)));
        }
        Object.Destroy(go);yield return null;
    }

    [UnityTest]
    public IEnumerator ReplacementIsStableAndPooledImageRestoresItsOwner()
    {
        var go=new GameObject("smooth-test",typeof(RectTransform),typeof(Image));
        var image=go.GetComponent<Image>();var native=SmoothAttackFxRuntime.Sprite("jazar");
        image.sprite=native;image.preserveAspect=true;image.color=new Color(.7f,.5f,.2f,.6f);
        image.rectTransform.sizeDelta=new Vector2(68,42);image.rectTransform.localScale=Vector3.one;
        image.rectTransform.localRotation=Quaternion.Euler(0,0,24);
        Assert.That(OwnAttackFxRuntime.ApplyBound(image,"antidota","attack","flight",Vector3.right,.22f),Is.True);
        var size=image.rectTransform.sizeDelta;var rotation=image.rectTransform.localRotation;var color=image.color;
        for(int i=0;i<12;i++)
        {
            OwnAttackFxRuntime.ApplyBound(image,"antidota","attack","flight",Vector3.right,.22f);
            Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(size));
            Assert.That(Quaternion.Angle(image.rectTransform.localRotation,rotation),Is.LessThan(.001f));
            Assert.That(image.color,Is.EqualTo(color));
        }
        OwnAttackFxRuntime.ApplyBound(image,"antidota","attack","flight",Vector3.right,.71f);
        Assert.That(Quaternion.Angle(image.rectTransform.localRotation,rotation),Is.LessThan(.001f));
        image.rectTransform.localRotation=Quaternion.Euler(0,0,73);
        OwnAttackFxRuntime.ApplyBound(image,"antidota","attack","flight",Vector3.up,.71f);
        Assert.That(Quaternion.Angle(image.rectTransform.localRotation,Quaternion.Euler(0,0,73)),Is.LessThan(.001f));
        go.SetActive(false);
        Assert.That(image.sprite,Is.EqualTo(native));Assert.That(image.preserveAspect,Is.True);
        Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(new Vector2(68,42)));
        Assert.That(image.color,Is.EqualTo(new Color(.7f,.5f,.2f,.6f)));
        Object.Destroy(go);yield return null;
    }
    [UnityTest]
    public IEnumerator UprightFlightsKeepTheirProducerPostureAndToxicSquash()
    {
        foreach(string id in MonsterPouch.Gameplay.Presentation.SmoothAttackFxCatalog.UnitIds)
        {
            var go=new GameObject("upright-"+id,typeof(RectTransform),typeof(Image));var image=go.GetComponent<Image>();
            image.sprite=SmoothAttackFxRuntime.Sprite(id);image.preserveAspect=false;
            image.rectTransform.sizeDelta=new Vector2(46,36);image.rectTransform.localScale=new Vector3(-1,.8f,1);
            foreach(float phase in new[]{0f,.17f,.5f,.93f})
            {
                OwnAttackFxRuntime.ApplyBound(image,id,"attack","flight",new Vector3(-1,2,0),phase);
                Assert.That(Quaternion.Angle(image.rectTransform.localRotation,Quaternion.identity),Is.LessThan(.001f),id);
                Assert.That(image.rectTransform.localScale,Is.EqualTo(new Vector3(-1,.8f,1)),id);
                Assert.That(image.rectTransform.sizeDelta.x/image.rectTransform.sizeDelta.y,Is.EqualTo(46f/36).Within(.0001f),id);
            }
            Object.Destroy(go);
        }
        yield return null;
    }

    [UnityTest]
    public IEnumerator ZeroVisualExtentStaysHiddenAndRepeatedSamplesDoNotCreateExtraImages()
    {
        var go=new GameObject("smooth-zero",typeof(RectTransform),typeof(Image));var image=go.GetComponent<Image>();
        image.sprite=SmoothAttackFxRuntime.Sprite("antidota");image.rectTransform.sizeDelta=Vector2.zero;
        for(int i=0;i<40;i++)Assert.That(OwnAttackFxRuntime.ApplyBound(image,"antidota","attack","flight",Vector3.right,i/40f),Is.True);
        Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(Vector2.zero));
        Assert.That(go.GetComponentsInChildren<Image>().Length,Is.EqualTo(1));
        Assert.That(go.GetComponents<SmoothAttackFxBinding>().Length,Is.EqualTo(1));
        Object.Destroy(go);yield return null;
    }

    [UnityTest]
    public IEnumerator CriticalContactArtworkFitsTheFormerOpaqueEnvelopeAtEveryPhase()
    {
        var go=new GameObject("smooth-contact-envelope",typeof(RectTransform),typeof(Image));var image=go.GetComponent<Image>();
        foreach(string id in new[]{"popow","hymay","atong"})
        {
            var art=SmoothAttackFxRuntime.Catalog(id);image.sprite=art.Impact;
            for(int i=0;i<=60;i++)
            {
                float p=i/60f,radius=id=="atong"?SmoothAttackFxRuntime.LegacyHammerRadius(p):17+5*p;
                image.rectTransform.sizeDelta=SmoothAttackFxRuntime.SizeWithinRadius(id,"impact",radius);
                image.rectTransform.localScale=Vector3.one;image.rectTransform.localRotation=Quaternion.identity;
                OwnAttackFxRuntime.ApplyBound(image,id,"attack","impact",Vector3.right,p);
                var size=image.rectTransform.sizeDelta;var scale=image.rectTransform.localScale;var r=art.ImpactVisible;
                float x=Mathf.Max(Mathf.Abs(r.x-.5f),Mathf.Abs(r.xMax-.5f))*size.x*scale.x;
                float y=Mathf.Max(Mathf.Abs(r.y-.5f),Mathf.Abs(r.yMax-.5f))*size.y*scale.y;
                Assert.That(Mathf.Sqrt(x*x+y*y),Is.LessThanOrEqualTo(radius+.001f));
            }
            go.SetActive(false);go.SetActive(true);
        }
        Object.Destroy(go);yield return null;
    }

    [UnityTest]
    public IEnumerator ProducerMayReplaceLegacyFrameAndSizeWithoutCompoundingTheAnimatedPose()
    {
        var go=new GameObject("geothar-producer-regression",typeof(RectTransform),typeof(Image));var image=go.GetComponent<Image>();
        var frames=new Sprite[4];for(int i=0;i<4;i++)
        {frames[i]=Resources.Load<Sprite>("MonsterPouch/Eronya/Geothar/golem-tectonico/vfx/frame-"+i.ToString("00"));Assert.That(frames[i],Is.Not.Null);}
        image.sprite=frames[0];image.rectTransform.sizeDelta=Vector2.one*64;
        OwnAttackFxRuntime.ApplyBound(image,"golem-tectonico","attack","impact",Vector3.up,.22f);
        var size=image.rectTransform.sizeDelta;var scale=image.rectTransform.localScale;var rotation=image.rectTransform.localRotation;var color=image.color;
        for(int i=0;i<80;i++)
        {
            // Exact Geothar producer contract: sprite and size only, leaving owned
            // scale, tint/alpha and rotation from the preceding visual sample.
            image.sprite=frames[i%4];image.rectTransform.sizeDelta=Vector2.one*64;
            OwnAttackFxRuntime.ApplyBound(image,"golem-tectonico","attack","impact",Vector3.up,.22f);
            Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(size));Assert.That(image.rectTransform.localScale,Is.EqualTo(scale));
            Assert.That(image.color,Is.EqualTo(color));Assert.That(Quaternion.Angle(image.rectTransform.localRotation,rotation),Is.LessThan(.001f));
        }
        go.SetActive(false);Assert.That(image.rectTransform.localScale,Is.EqualTo(Vector3.one));
        Assert.That(image.rectTransform.localRotation,Is.EqualTo(Quaternion.identity));Assert.That(image.color,Is.EqualTo(Color.white));
        Object.Destroy(go);yield return null;
    }

    [UnityTest]
    public IEnumerator SukaFishKeepsItsOriginalArtAndPoseAcrossSamples()
    {
        var go=new GameObject("suka-fish-calibration",typeof(RectTransform),typeof(Image));var image=go.GetComponent<Image>();
        var native=Resources.LoadAll<Sprite>("MonsterPouch/Suki/suki-fish")[0];image.sprite=native;image.preserveAspect=true;
        ProjectileFlightRendering.Fish(image.sprite,27).Apply(image);
        Assert.That(OwnAttackFxRuntime.ApplyBound(image,"suki","special","flight",Vector3.right,.31f),Is.False);
            Assert.That(image.sprite,Is.SameAs(native));
        var size=image.rectTransform.sizeDelta;var scale=image.rectTransform.localScale;var rotation=image.rectTransform.localRotation;
        for(int i=0;i<30;i++)
        {
            ProjectileFlightRendering.Fish(image.sprite,27).Apply(image);
            Assert.That(OwnAttackFxRuntime.ApplyBound(image,"suki","special","flight",Vector3.right,.31f),Is.False);
            Assert.That(image.sprite,Is.SameAs(native));
            Assert.That(image.rectTransform.sizeDelta,Is.EqualTo(size));Assert.That(image.rectTransform.localScale,Is.EqualTo(scale));
            Assert.That(Quaternion.Angle(image.rectTransform.localRotation,rotation),Is.LessThan(.001f));
        }
        go.SetActive(false);Assert.That(image.sprite,Is.EqualTo(native));
        Object.Destroy(go);yield return null;
    }
}
#endif
