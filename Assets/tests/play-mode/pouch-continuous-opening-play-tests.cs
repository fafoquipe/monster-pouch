using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class PouchContinuousOpeningPlayTests
{
    static readonly string[] Keys={"blue","naturalis","aquarion","geothar","volkanar","aireola","royal"};
    GameObject root;InteractionCaptureGameView view;float oldScale;string folder;
    [SetUp] public void Setup(){oldScale=Time.timeScale;}
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(root!=null)Object.Destroy(root);Time.timeScale=oldScale;view?.RestoreSelection();yield return null;
        if(view!=null)yield return view.WaitForRestoration();
    }
    void CanvasRoot()
    {
        root=new GameObject("Continuous pouch QA",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;root.GetComponent<Canvas>().sortingOrder=30000;
        var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(540,960);
        var bg=new GameObject("Backdrop",typeof(RectTransform),typeof(Image));bg.transform.SetParent(root.transform,false);
        var r=(RectTransform)bg.transform;r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.sizeDelta=Vector2.zero;bg.GetComponent<Image>().color=new Color32(13,29,39,255);
    }
    CasePouchGraphic Art(string key,Vector2 position,Vector2 size)
    {
        var go=new GameObject(key,typeof(RectTransform));go.transform.SetParent(root.transform,false);
        var r=(RectTransform)go.transform;r.anchorMin=r.anchorMax=new Vector2(0,1);r.pivot=new Vector2(0,1);r.anchoredPosition=position;r.sizeDelta=size;
        var art=go.AddComponent<CasePouchGraphic>();art.Configure(Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/"+key));
        Assert.IsNotNull(art.Artwork);Assert.IsTrue(art.HasAuthoredPoses);Assert.IsTrue(art.HasContinuousMaterial,key);return art;
    }
    [UnityTest] public IEnumerator EveryQuarterUsesOneCanonicalPaintingAndTheSharedMaterial()
    {
        CanvasRoot();Time.timeScale=0;Material shared=null;
        foreach(string key in Keys)
        {
            var art=Art(key,Vector2.zero,new Vector2(420,450));
            if(shared==null)shared=art.material;else Assert.AreSame(shared,art.material,"No per-instance material allocation.");
            Assert.IsTrue(art.material.shader.isSupported,key+" shader is supported by this renderer");
            Vector2[] canonical=null;
            for(int step=0;step<3;step++)for(int quarter=0;quarter<=4;quarter++)
            {
                art.Pose((step+quarter*.25f)/3f,1);Canvas.ForceUpdateCanvases();yield return null;
                var mesh=art.canvasRenderer.GetMesh();Assert.AreEqual(CasePouchMorphGuides.Columns*CasePouchMorphGuides.Rows,mesh.vertexCount,key);
                var v=mesh.vertices;var indices=mesh.triangles;var lighting=new List<Vector4>();mesh.GetUVs(1,lighting);
                Assert.AreEqual(v.Length,lighting.Count);
                float glow=Mathf.SmoothStep(0,1,Mathf.Clamp01(step+quarter*.25f-2));
                foreach(var channel in lighting)Assert.AreEqual(glow,channel.z,.0001f,"Only final cavity light changes.");
                var uv=mesh.uv;
                if(canonical==null)canonical=uv;else CollectionAssert.AreEqual(canonical,uv,key+" never blends or switches source drawings.");
                foreach(var sample in uv)
                {
                    Assert.That(sample.x,Is.GreaterThan(0).And.LessThan(.5f));
                    Assert.That(sample.y,Is.GreaterThan(0).And.LessThan(.5f));
                }
                for(int i=0;i<indices.Length;i+=3)
                {
                    var a=v[indices[i+1]]-v[indices[i]];var b=v[indices[i+2]]-v[indices[i]];
                    Assert.Greater(Vector3.Cross(a,b).z,0,key+" no inverted or overlapping row triangle, step "+step+" q "+quarter);
                }
                Assert.AreEqual(Vector3.one,art.rectTransform.localScale,"The body never receives squash/rebound scale.");
            }
            Object.Destroy(art.gameObject);yield return null;
        }
    }
    [UnityTest] public IEnumerator AuthoredMilestonesKeepTheSameTopologyAndNoPositionJump()
    {
        CanvasRoot();
        foreach(string key in Keys)
        {
            var art=Art(key,Vector2.zero,new Vector2(420,450));
            foreach(float boundary in new[]{0f,1f/3,2f/3,1f})
            {
                art.Pose(Mathf.Max(0,boundary-.00001f),0);Canvas.ForceUpdateCanvases();yield return null;
                var before=art.canvasRenderer.GetMesh().vertices;var uv=art.canvasRenderer.GetMesh().uv;
                art.Pose(Mathf.Min(1,boundary+.00001f),0);Canvas.ForceUpdateCanvases();yield return null;
                var after=art.canvasRenderer.GetMesh().vertices;
                Assert.AreEqual(before.Length,after.Length);
                CollectionAssert.AreEqual(uv,art.canvasRenderer.GetMesh().uv,key+" endpoint source cannot flash.");
                for(int i=0;i<before.Length;i++)Assert.Less(Vector3.Distance(before[i],after[i]),.05f,key+" boundary "+boundary);
            }
            Object.Destroy(art.gameObject);yield return null;
        }
    }
    [UnityTest] public IEnumerator ThirdTapRetryKeepsTheVisualQueueAndAwardsOnlyOnce()
    {
        CanvasRoot();Time.timeScale=0;var art=Art("royal",Vector2.zero,new Vector2(420,450));
        int attempts=0,reveals=0;var button=root.AddComponent<Button>();var flow=root.AddComponent<CaseOpeningController>();
        flow.Configure(art,null,button,()=>++attempts>1,()=>reveals++);
        button.onClick.Invoke();yield return null;button.onClick.Invoke();yield return null;button.onClick.Invoke();
        Assert.AreEqual(2,flow.TapCount);Assert.IsFalse(flow.Committed);Assert.AreEqual(1,attempts);
        yield return new WaitForSecondsRealtime(1.5f);Assert.AreEqual(0,reveals);Assert.LessOrEqual(flow.OpenAmount,2f/3+.0001f);
        button.onClick.Invoke();Assert.IsTrue(flow.Committed);Assert.AreEqual(2,attempts);Assert.AreEqual(0,reveals);
        float previous=flow.OpenAmount;float deadline=Time.realtimeSinceStartup+8;
        while(!flow.PresentationComplete&&Time.realtimeSinceStartup<deadline)
        {
            flow.Tap();Assert.GreaterOrEqual(flow.OpenAmount,previous);Assert.LessOrEqual(flow.OpenAmount-previous,.08f);previous=flow.OpenAmount;yield return null;
        }
        Assert.IsTrue(flow.PresentationComplete);Assert.AreEqual(1,reveals);Assert.AreEqual(1,flow.OpenAmount);
    }
    [UnityTest] public IEnumerator DisableCancelsCallbacksAndReconfigureDoesNotDuplicateListeners()
    {
        CanvasRoot();var art=Art("blue",Vector2.zero,new Vector2(420,450));
        int commits=0,reveals=0;var button=root.AddComponent<Button>();var flow=root.AddComponent<CaseOpeningController>();
        Action configure=()=>flow.Configure(art,null,button,()=>{commits++;return true;},()=>reveals++,requiredTaps:1);
        configure();configure();button.onClick.Invoke();Assert.AreEqual(1,commits);
        flow.enabled=false;yield return new WaitForSecondsRealtime(2.3f);flow.enabled=true;yield return null;button.onClick.Invoke();
        Assert.AreEqual(1,commits);Assert.AreEqual(0,reveals);Assert.AreEqual(Quaternion.identity,art.rectTransform.localRotation);
    }
    [UnityTest,Timeout(300000)] public IEnumerator Native540x960QuarterPoses(){yield return Native(540,960);}
    [UnityTest,Timeout(300000)] public IEnumerator Native1080x2400QuarterPoses(){yield return Native(1080,2400);}
    IEnumerator Native(int width,int height)
    {
        view=new InteractionCaptureGameView();yield return view.Open(width,height);CanvasRoot();
        folder=Path.Combine(Environment.GetEnvironmentVariable("MONSTER_POUCH_MORPH_CAPTURES")??Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs/local-validation/pouch-continuous"),DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff")+"-"+width+"x"+height);
        Directory.CreateDirectory(folder);
        // Three sheets: rows are the seven identities; columns 0/25/50/75/100%.
        // Full-size midpoint shots below are the contour/teeth review, not the thumbnails.
        for(int step=0;step<3;step++)
        {
            var gallery=new List<CasePouchGraphic>();
            for(int row=0;row<Keys.Length;row++)for(int q=0;q<5;q++)
            {
                var art=Art(Keys[row],new Vector2(q*108,-30-row*128),new Vector2(106,126));
                art.Pose((step+q*.25f)/3f,0);gallery.Add(art);
            }
            yield return Capture("all-seven-step-"+step+"-cols-0-25-50-75-100");
            foreach(var art in gallery)Object.Destroy(art.gameObject);yield return null;
        }
        foreach(string key in Keys)
        {
            var art=Art(key,new Vector2(60,-255),new Vector2(420,450));
            if(key=="blue"||key=="aireola")
            {art.Pose(0,0);yield return Capture(key+"-endpoint-closed");}
            for(int step=0;step<3;step++)
            {
                art.Pose((step+.5f)/3f,0);yield return Capture(key+"-step-"+step+"-50percent");
            }
            if(key=="blue"||key=="aireola")
            {art.Pose(1,0);yield return Capture(key+"-endpoint-reward-light");}
            Object.Destroy(art.gameObject);yield return null;
        }
    }
    IEnumerator Capture(string name)
    {
        string path=Path.Combine(folder,name+".png");Canvas.ForceUpdateCanvases();yield return null;
        ScreenCapture.CaptureScreenshot(path);float deadline=Time.realtimeSinceStartup+20;
        do{yield return null;}while((!File.Exists(path)||new FileInfo(path).Length<24)&&Time.realtimeSinceStartup<deadline);
        Assert.IsTrue(File.Exists(path),path);var bytes=File.ReadAllBytes(path);Assert.Greater(bytes.Length,24);
        Assert.AreEqual(Screen.width,(bytes[16]<<24)|(bytes[17]<<16)|(bytes[18]<<8)|bytes[19]);
        Assert.AreEqual(Screen.height,(bytes[20]<<24)|(bytes[21]<<16)|(bytes[22]<<8)|bytes[23]);
    }
}
