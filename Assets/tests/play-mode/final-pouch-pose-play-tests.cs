using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// Isolated presentation acceptance: real Graphic + Controller; no account/scene bootstrap.
public sealed class FinalPouchPosePlayTests
{
    static readonly string[] Keys={"blue","naturalis","aquarion","geothar","volkanar","aireola","royal"};
    GameObject root; InteractionCaptureGameView view; float oldScale;
    [SetUp] public void Setup(){oldScale=Time.timeScale;}
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(root!=null)Object.Destroy(root);Time.timeScale=oldScale;
        view?.RestoreSelection();yield return null;
        if(view!=null)yield return view.WaitForRestoration();
    }
    void CanvasRoot()
    {
        root=new GameObject("Final pouch acceptance",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        root.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        root.GetComponent<Canvas>().sortingOrder=30000;
        var scaler=root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution=new Vector2(540,960);
        var bg=new GameObject("Backdrop",typeof(RectTransform),typeof(Image));bg.transform.SetParent(root.transform,false);
        var r=(RectTransform)bg.transform;r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.sizeDelta=Vector2.zero;
        bg.GetComponent<Image>().color=new Color32(13,29,39,255);
    }
    CasePouchGraphic Art(string key,Vector2 position,Vector2 size)
    {
        var sprite=Resources.Load<Sprite>("MonsterPouch/Cases/Artwork/"+key);Assert.IsNotNull(sprite,key+" artwork");
        var go=new GameObject(key,typeof(RectTransform));go.transform.SetParent(root.transform,false);
        var rect=(RectTransform)go.transform;rect.anchorMin=rect.anchorMax=new Vector2(0,1);
        rect.pivot=new Vector2(0,1);rect.anchoredPosition=position;rect.sizeDelta=size;
        var graphic=go.AddComponent<CasePouchGraphic>();graphic.Configure(sprite);Assert.IsTrue(graphic.HasAuthoredPoses,key);
        return graphic;
    }
    IEnumerator UntilPose(CasePouchGraphic art,int pose)
    {
        float deadline=Time.realtimeSinceStartup+2;
        while(art.PoseIndex!=pose&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.AreEqual(pose,art.PoseIndex,art.name+" pose timeout");
    }
    [UnityTest] public IEnumerator SevenIdentitiesKeepCanonicalPixelsAndFourIncreasingOpenings()
    {
        CanvasRoot();Time.timeScale=0;
        foreach(string key in Keys)
        {
            var art=Art(key,Vector2.zero,new Vector2(128,128));
            var sheet=Resources.Load<Texture2D>("MonsterPouch/PouchOpening/"+key);
            Assert.AreSame(sheet,art.mainTexture);Assert.IsNotNull(sheet);
            Assert.AreEqual(sheet.width,sheet.height,key+" 2x2 square atlas");
            Assert.IsFalse(sheet.isReadable,key+" animation needs no CPU pixel copy");
            Assert.AreEqual(key,art.Artwork.name,key+" retains its own identity");
            Vector2[] canonical=null;float previousGap=-1;
            for(int pose=0;pose<4;pose++)
            {
                art.Pose(pose/3f,1);yield return UntilPose(art,pose);Canvas.ForceUpdateCanvases();yield return null;
                var mesh=Object.Instantiate(art.canvasRenderer.GetMesh());
                try
                {
                    Assert.AreEqual(CasePouchMorphGuides.Columns*CasePouchMorphGuides.Rows,mesh.vertexCount,key+" same single surface at endpoints");
                    var v=mesh.vertices;int columns=CasePouchMorphGuides.Columns;
                    float gap=v[7*columns+10].y-v[9*columns+10].y;
                    Assert.Greater(gap,previousGap,key+" mouth grows at every opening milestone");previousGap=gap;
                    var source=mesh.uv;if(canonical==null)canonical=source;else CollectionAssert.AreEqual(canonical,source,key+" exact same pixels through all poses");
                    // Cell 2 supplies the approved open painting throughout.
                    // The other cells guide geometry; they no longer swap art.
                    float left=0,bottom=0;
                    foreach(var uv in mesh.uv)
                    {
                        Assert.That(uv.x,Is.GreaterThan(left).And.LessThan(left+.5f),key+" no neighbour column");
                        Assert.That(uv.y,Is.GreaterThan(bottom).And.LessThan(bottom+.5f),key+" no neighbour row");
                    }
                    Assert.That(mesh.uv[0].x,Is.EqualTo(left+.5f/sheet.width).Within(.000001f));
                    Assert.That(mesh.uv[0].y,Is.EqualTo(bottom+.5f-.5f/sheet.height).Within(.000001f));
                }
                finally{Object.Destroy(mesh);}
            }
            Object.Destroy(art.gameObject);yield return null;
        }
    }
    [UnityTest] public IEnumerator FastTapsShowAllPosesBeforeOneRewardEvenWhenTimeIsPaused()
    {
        CanvasRoot();Time.timeScale=0;
        foreach(int taps in new[]{1,3})
        {
            int commits=0,rewards=0;var observed=new List<int>{0};var art=Art("blue",Vector2.zero,new Vector2(420,450));
            var hit=new GameObject("Flow",typeof(RectTransform),typeof(Button));hit.transform.SetParent(root.transform,false);
            var flow=hit.AddComponent<CaseOpeningController>();
            flow.Configure(art,null,hit.GetComponent<Button>(),()=>{commits++;return true;},()=>{Assert.AreEqual(3,art.PoseIndex,"Reward cannot cover intermediate artwork");rewards++;},requiredTaps:taps);
            for(int i=0;i<taps;i++){flow.Tap();flow.Tap();yield return null;}
            float deadline=Time.realtimeSinceStartup+8;
            while(rewards==0&&Time.realtimeSinceStartup<deadline)
            {
                if(observed[observed.Count-1]!=art.PoseIndex)observed.Add(art.PoseIndex);
                flow.Tap();yield return null;
            }
            if(observed[observed.Count-1]!=art.PoseIndex)observed.Add(art.PoseIndex);
            CollectionAssert.AreEqual(new[]{0,1,2,3},observed,"Fast input must preserve readable order");
            Assert.AreEqual(1,commits);Assert.AreEqual(1,rewards);
            yield return new WaitForSecondsRealtime(.2f);flow.Tap();Assert.AreEqual(1,commits);Assert.AreEqual(1,rewards);
            Object.Destroy(hit);Object.Destroy(art.gameObject);yield return null;
        }
    }
    [UnityTest] public IEnumerator Native540x960GalleryAndControllerFlow(){yield return Native(540,960);}
    [UnityTest] public IEnumerator Native1080x2400GalleryAndControllerFlow(){yield return Native(1080,2400);}
    IEnumerator Native(int width,int height)
    {
        view=new InteractionCaptureGameView();yield return view.Open(width,height);CanvasRoot();
        var arts=new List<CasePouchGraphic>();
        for(int row=0;row<Keys.Length;row++)for(int pose=0;pose<4;pose++)
        {var art=Art(Keys[row],new Vector2(pose*135,-row*132),new Vector2(132,132));art.Pose(pose/3f,0);arts.Add(art);}
        yield return new WaitForSecondsRealtime(.7f);
        for(int i=0;i<arts.Count;i++)Assert.AreEqual(i%4,arts[i].PoseIndex);
        yield return Capture("gallery-rows-blue-naturalis-aquarion-geothar-volkanar-aireola-royal-cols-closed-ajar-wide-reward");
        foreach(var art in arts)Object.Destroy(art.gameObject);yield return null;
        var picture=Art("blue",new Vector2(60,-255),new Vector2(420,450));
        var button=root.AddComponent<Button>();var flow=root.AddComponent<CaseOpeningController>();int commits=0,rewards=0;
        flow.Configure(picture,null,button,()=>{commits++;return true;},()=>{Assert.AreEqual(3,picture.PoseIndex);rewards++;});
        yield return Capture("flow-0-closed");
        for(int pose=1;pose<=3;pose++)
        {button.onClick.Invoke();yield return UntilPose(picture,pose);yield return Capture("flow-"+pose);}
        float deadline=Time.realtimeSinceStartup+2;
        while(rewards==0&&Time.realtimeSinceStartup<deadline)yield return null;
        button.onClick.Invoke();Assert.AreEqual(1,commits);Assert.AreEqual(1,rewards);
    }
    IEnumerator Capture(string name)
    {
        string folder=Environment.GetEnvironmentVariable("MONSTER_POUCH_FINAL_POSE_CAPTURES");
        if(string.IsNullOrEmpty(folder))folder=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","final-pouch-poses");
        Directory.CreateDirectory(folder);string path=Path.Combine(folder,name+"-"+Screen.width+"x"+Screen.height+".png");
        if(File.Exists(path))File.Delete(path);Canvas.ForceUpdateCanvases();yield return null;
        int width=Screen.width,height=Screen.height;ScreenCapture.CaptureScreenshot(path);
        for(int f=0;f<180;f++){yield return null;if(f>1&&File.Exists(path)&&new FileInfo(path).Length>24)break;}
        Assert.IsTrue(File.Exists(path),path);var bytes=File.ReadAllBytes(path);Assert.Greater(bytes.Length,24);
        Assert.AreEqual(width,(bytes[16]<<24)|(bytes[17]<<16)|(bytes[18]<<8)|bytes[19]);
        Assert.AreEqual(height,(bytes[20]<<24)|(bytes[21]<<16)|(bytes[22]<<8)|bytes[23]);
    }
}
