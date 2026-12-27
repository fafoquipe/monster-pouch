using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class ChallengeWoodenLivesPlayTests
{
    GameObject root;
    Canvas canvas;
    Camera camera;
    Font font;
    float oldTimeScale;
    Canvas[] existingCanvases;
    bool[] previousCanvasStates;
    static readonly string[] Names={"Quemado","Ahogado","Roto","Explotado","Aplastado","Electrocutado","Congelado","Ácido","Cortado","Viento"};
    static readonly float[] Phases={.2f,.5f,.8f,1};

    [SetUp] public void Setup()
    {
        oldTimeScale=Time.timeScale;
        existingCanvases=Object.FindObjectsByType<Canvas>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        previousCanvasStates=new bool[existingCanvases.Length];
        for(int i=0;i<existingCanvases.Length;i++)
        {previousCanvasStates[i]=existingCanvases[i].enabled;existingCanvases[i].enabled=false;}
        root=new GameObject("Wooden lives isolated QA");
        var cameraObject=new GameObject("Wooden lives native camera",typeof(Camera));
        cameraObject.transform.SetParent(root.transform,false);
        camera=cameraObject.GetComponent<Camera>(); camera.enabled=false;
        camera.orthographic=true;camera.orthographicSize=480;
        camera.transform.position=new Vector3(0,0,-10);camera.nearClipPlane=.1f;camera.farClipPlane=20;
        camera.cullingMask=1<<30;camera.clearFlags=CameraClearFlags.SolidColor;
        camera.backgroundColor=new Color32(13,23,33,255);
        var canvasObject=new GameObject("Wooden lives QA canvas",typeof(RectTransform),typeof(Canvas));
        canvasObject.layer=30;canvasObject.transform.SetParent(root.transform,false);
        canvas=canvasObject.GetComponent<Canvas>();canvas.renderMode=RenderMode.WorldSpace;
        canvas.worldCamera=camera;canvas.GetComponent<RectTransform>().sizeDelta=new Vector2(540,960);
        font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        Assert.IsNotNull(WoodenDummyArt.LobbySprite,"The real lobby art is a required dependency, no fallback drawing.");
    }

    [TearDown] public void Cleanup()
    {
        Time.timeScale=oldTimeScale;if(root!=null)Object.DestroyImmediate(root);
        if(existingCanvases!=null)for(int i=0;i<existingCanvases.Length;i++)
            if(existingCanvases[i]!=null)existingCanvases[i].enabled=previousCanvasStates[i];
    }

    ChallengeWoodenLife Life(string name,Vector2 position)
    {
        var go=new GameObject(name,typeof(RectTransform));go.layer=30;
        var r=(RectTransform)go.transform;r.SetParent(canvas.transform,false);r.sizeDelta=new Vector2(62,72);r.anchoredPosition=position;
        return go.AddComponent<ChallengeWoodenLife>();
    }
    static Transform Cross(ChallengeWoodenLife life)=>life.transform.Find("Empty slot X");
    static Graphic Body(ChallengeWoodenLife life)=>life.transform.Find("Wooden body").GetComponent<Graphic>();
    static Graphic Effects(ChallengeWoodenLife life)=>life.transform.Find("Wooden death effects").GetComponent<Graphic>();

    [Test] public void ThreeSlotsRepresentZeroOneTwoAndThreeLossesWithTheRealSharedWoodenArt()
    {
        var lives=new[]{Life("life0",new Vector2(-78,0)),Life("life1",Vector2.zero),Life("life2",new Vector2(78,0))};
        for(int losses=0;losses<=3;losses++)for(int i=0;i<3;i++)
        {
            lives[i].Configure(font,i<losses,false,ChallengeWoodenDeath.Burn);
            Assert.AreEqual(i<losses,Cross(lives[i]).gameObject.activeSelf);
            Assert.AreEqual(i>=losses,Body(lives[i]).enabled);
            Assert.IsFalse(Effects(lives[i]).enabled);
            Assert.AreSame(WoodenDummyArt.LobbySprite.texture,Body(lives[i]).mainTexture);
            Assert.IsTrue(lives[i].IsFinished);
            var cross=Cross(lives[i]).GetComponent<Text>();
            Assert.AreEqual("X",cross.text);Assert.Greater(cross.color.r,.98f);Assert.Less(cross.color.g,.25f);
            Assert.AreEqual(FontStyle.Bold,cross.fontStyle);
        }
    }

    [Test] public void EveryCauseClearsTheBodyBeforeTheBrightRedXAppears()
    {
        var life=Life("sample",Vector2.zero);
        foreach(ChallengeWoodenDeath death in Enum.GetValues(typeof(ChallengeWoodenDeath)))
        {
            life.Configure(font,true,true,death);
            Assert.IsFalse(life.IsFinished);
            Assert.AreEqual(death,life.Variant);
            foreach(float second in new[] { 0f, .2f, .5f, .8f, .899f })
            {
                life.SampleForPreview(second / 1.06f);
                Assert.IsFalse(Cross(life).gameObject.activeSelf,death+" early X at "+second);
                Assert.AreEqual(second == 0, Body(life).enabled);
                Assert.AreEqual(second > 0, Effects(life).enabled);
            }
            life.SampleForPreview(.9f / 1.06f);
            Assert.IsTrue(Cross(life).gameObject.activeSelf);
            Assert.IsFalse(Body(life).enabled);
            Assert.IsFalse(Effects(life).enabled);
            Assert.That(Cross(life).localScale.x, Is.InRange(.01f,.15f));
            life.SampleForPreview(.994f / 1.06f);
            Assert.Greater(Cross(life).localScale.x, 1f);
            Assert.IsFalse(life.IsFinished);
            life.SampleForPreview(1);
            Assert.IsTrue(life.IsFinished);
            Assert.AreEqual(Vector3.one,Cross(life).localScale);
            Assert.AreEqual(new Color32(255,48,48,255),(Color32)Cross(life).GetComponent<Text>().color);
            life.Configure(font,false,true,death);life.SampleForPreview(1);
            Assert.IsTrue(Body(life).enabled);Assert.IsFalse(Cross(life).gameObject.activeSelf);
        }
    }

    [Test] public void AllMotionSamplesUseTheExpectedPaddedTileInOneSharedTexture()
    {
        var life=Life("sample",Vector2.zero);
        var sheet=Resources.Load<Texture2D>("MonsterPouch/WoodenDummy/challenge-life-motion");
        Assert.IsNotNull(sheet);
        Assert.AreEqual(2024,sheet.width);
        Assert.AreEqual(2000,sheet.height);
        var seen=new HashSet<Rect>();
        foreach(ChallengeWoodenDeath death in Enum.GetValues(typeof(ChallengeWoodenDeath)))
        {
            life.Configure(font,true,true,death);
            var fx=(RawImage)Effects(life);
            for(int i=0;i<44;i++)
            {
                life.SampleForPreview((i+1)/53f);
                Assert.IsTrue(fx.enabled);
                Assert.AreSame(sheet,fx.mainTexture);
                Assert.IsFalse(fx.raycastTarget);
                Rect uv=fx.uvRect;
                Assert.IsTrue(seen.Add(uv));
                Assert.AreEqual((i%22)*92+4,Mathf.RoundToInt(uv.xMin*sheet.width));
                Assert.AreEqual(((int)death*2+i/22)*100+2,Mathf.RoundToInt((1-uv.yMax)*sheet.height));
                Assert.AreEqual(84,Mathf.RoundToInt(uv.width*sheet.width));
                Assert.AreEqual(96,Mathf.RoundToInt(uv.height*sheet.height));
            }
        }
        Assert.AreEqual(440,seen.Count);
    }

    [Test] public void RebuildingAtTheSameTimePreservesTheFrameAndTheFinalBounce()
    {
        var before=Life("original",Vector2.zero);
        var after=Life("rebuilt",Vector2.zero);
        foreach(float elapsed in new[]{.02f,.44f,.46f,.88f,.90f,.99f,1.06f,12f})
        {
            before.Configure(font,true,true,ChallengeWoodenDeath.Cut);
            before.SampleForPreview(elapsed/1.06f);
            after.Configure(font,true,true,ChallengeWoodenDeath.Cut,elapsed);
            Assert.AreEqual(before.IsFinished,after.IsFinished);
            Assert.AreEqual(before.Variant,after.Variant);
            Assert.AreEqual(Effects(before).enabled,Effects(after).enabled);
            if(Effects(before).enabled)
                Assert.AreEqual(((RawImage)Effects(before)).uvRect,((RawImage)Effects(after)).uvRect);
            Assert.AreEqual(Cross(before).gameObject.activeSelf,Cross(after).gameObject.activeSelf);
            Assert.AreEqual(Cross(before).localScale,Cross(after).localScale);
        }
    }

    [Test] public void TenCausesProduceDifferentRenderedFramesAndLeaveTheirNeighbourAlone()
    {
        var victim=Life("victim",Vector2.zero);var neighbour=Life("neighbour",new Vector2(70,0));
        neighbour.Configure(font,false,false,ChallengeWoodenDeath.Burn);
        string baseline=Fingerprint(Body(neighbour));
        var meshes=new HashSet<string>();
        var pictures=new HashSet<int>();
        foreach(ChallengeWoodenDeath death in Enum.GetValues(typeof(ChallengeWoodenDeath)))
        {
            victim.Configure(font,true,true,death);victim.SampleForPreview(.5f);
            Assert.IsTrue(meshes.Add(Fingerprint(Effects(victim))),death+" reused another frame");
            Assert.IsTrue(pictures.Add(Capture(null,270,480)),death+" looks identical to another cause");
            Assert.AreEqual(baseline,Fingerprint(Body(neighbour)));Assert.IsFalse(Cross(neighbour).gameObject.activeSelf);
            Assert.AreEqual(new Vector2(70,0),neighbour.GetComponent<RectTransform>().anchoredPosition);
            Assert.IsNotNull(victim.GetComponent<RectMask2D>(),"Each FX mesh must be clipped to its own cell.");
        }
    }

    [Test] public void ReconfigureReusesTheSameHierarchyAndAtlasAndDisableStopsTheOldEffect()
    {
        var life=Life("reused",Vector2.zero);life.Configure(font,true,true,ChallengeWoodenDeath.Burn);
        var body=Body(life);var effects=Effects(life);var cross=Cross(life);
        for(int i=0;i<100;i++)
        {
            life.Configure(font,i%2==0,true,(ChallengeWoodenDeath)(i%10));life.SampleForPreview(.5f);
            Assert.AreEqual(3,life.transform.childCount);Assert.AreSame(body,Body(life));
            Assert.AreSame(effects,Effects(life));Assert.AreSame(cross,Cross(life));
            Assert.AreSame(WoodenDummyArt.LobbySprite.texture,body.mainTexture);
        }
        life.Configure(font,true,true,ChallengeWoodenDeath.Acid);
        life.gameObject.SetActive(false);life.gameObject.SetActive(true);
        Assert.IsTrue(life.IsFinished);Assert.IsTrue(Cross(life).gameObject.activeSelf);
        Assert.IsFalse(body.enabled);Assert.IsFalse(effects.enabled);
        life.Configure(font,true,true,ChallengeWoodenDeath.Wind,10);
        Assert.IsTrue(life.IsFinished);Assert.IsTrue(Cross(life).gameObject.activeSelf);
    }

    [UnityTest] public IEnumerator UnscaledRealtimeDeathContinuesFromElapsedTimeAndFinishesWithAnEmptySlot()
    {
        var life=Life("real time electrocution",Vector2.zero);
        var neighbour=Life("intact neighbour",new Vector2(76,0));neighbour.Configure(font,false,false,ChallengeWoodenDeath.Burn);
        Time.timeScale=0;
        life.Configure(font,true,true,ChallengeWoodenDeath.Electric,.35f);
        int initialFrame=Capture("realtime-electric-start",540,960);
        string before=Fingerprint(Effects(life));
        yield return new WaitForSecondsRealtime(.28f);
        Assert.IsFalse(life.IsFinished);Assert.IsFalse(Cross(life).gameObject.activeSelf);
        Assert.AreNotEqual(before,Fingerprint(Effects(life)),"Update must advance the sampled UVs while game time is paused.");
        int middleFrame=Capture("realtime-electric-middle",540,960);
        Assert.AreNotEqual(initialFrame,middleFrame,"The rendered pixels must also change, without an unrelated canvas covering the motion.");
        yield return new WaitForSecondsRealtime(.6f);Capture("realtime-electric-tail",540,960);
        float deadline=Time.realtimeSinceStartup+2;
        while(!life.IsFinished&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(life.IsFinished);Assert.IsTrue(Cross(life).gameObject.activeSelf);
        Assert.IsFalse(Body(life).enabled);Assert.IsFalse(Effects(life).enabled);
        Assert.IsTrue(Body(neighbour).enabled);Assert.IsFalse(Cross(neighbour).gameObject.activeSelf);
        Assert.AreNotEqual(middleFrame,Capture("realtime-electric-finished",540,960));
    }

    [Test] public void NativeDarkCollagesContainAllTenCausesAtFourPhasesAtBothRequestedResolutions()
    {
        Label("10 MUERTES · MADERA DEL LOBBY",new Vector2(-235,438),new Vector2(480,28),18);
        for(int p=0;p<Phases.Length;p++)Label(Phases[p].ToString("0.0"),new Vector2(-114+p*78,404),new Vector2(62,24),14);
        for(int row=0;row<10;row++)
        {
            float y=350-row*76;
            Label(Names[row],new Vector2(-250,y-12),new Vector2(130,28),14);
            for(int p=0;p<Phases.Length;p++)
            {
                var life=Life(Names[row]+" "+Phases[p],new Vector2(-83+p*78,y));
                life.Configure(font,true,true,(ChallengeWoodenDeath)row);life.SampleForPreview(Phases[p]);
            }
        }
        Capture("diez-muertes-fases",540,960);Capture("diez-muertes-fases",1080,2400);
    }

    Text Label(string text,Vector2 lowerLeft,Vector2 size,int fontSize)
    {
        var go=new GameObject("QA label",typeof(RectTransform),typeof(Text));go.layer=30;
        var rect=(RectTransform)go.transform;rect.SetParent(canvas.transform,false);rect.pivot=Vector2.zero;
        rect.sizeDelta=size;rect.anchoredPosition=lowerLeft;
        var label=go.GetComponent<Text>();label.font=font;label.fontSize=fontSize;label.text=text;
        label.color=new Color32(234,241,248,255);label.raycastTarget=false;return label;
    }

    static string Fingerprint(Graphic graphic)
    {
        Canvas.ForceUpdateCanvases();graphic.Rebuild(CanvasUpdate.PreRender);
        var mesh=graphic.canvasRenderer.GetMesh();
        Assert.IsNotNull(mesh);Assert.Greater(mesh.vertexCount,0,"Expected actual generated UI geometry");
        unchecked
        {
            int hash=17;foreach(var p in mesh.vertices){hash=hash*31+Mathf.RoundToInt(p.x*100);hash=hash*31+Mathf.RoundToInt(p.y*100);}
            foreach(var uv in mesh.uv){hash=hash*31+Mathf.RoundToInt(uv.x*10000);hash=hash*31+Mathf.RoundToInt(uv.y*10000);}
            foreach(var c in mesh.colors32){hash=hash*31+c.r;hash=hash*31+c.g;hash=hash*31+c.b;hash=hash*31+c.a;}
            return mesh.vertexCount+":"+hash;
        }
    }

    int Capture(string name,int width,int height)
    {
        string folder=Path.Combine("Logs","local-validation","challenge-wooden-lives-20261126");Directory.CreateDirectory(folder);
        var target=new RenderTexture(width,height,24,RenderTextureFormat.ARGB32){antiAliasing=1};
        var previous=RenderTexture.active;var previousTarget=camera.targetTexture;
        var readback=new Texture2D(width,height,TextureFormat.RGB24,false);
        try
        {
            target.Create();camera.targetTexture=target;camera.aspect=width/(float)height;
            camera.orthographicSize=270f*height/width;
            Canvas.ForceUpdateCanvases();camera.Render();RenderTexture.active=target;
            readback.ReadPixels(new Rect(0,0,width,height),0,0);readback.Apply();
            Assert.AreEqual(width,readback.width);Assert.AreEqual(height,readback.height);
            int colored=0,hash=17;
            foreach(var pixel in readback.GetPixels32())
            {if(pixel.r>100||pixel.g>100||pixel.b>100)colored++;unchecked{hash=hash*31+pixel.r;hash=hash*31+pixel.g;hash=hash*31+pixel.b;}}
            Assert.Greater(colored,100,"Capture must contain real rendered art/text, not only a dark framebuffer.");
            if(name!=null)File.WriteAllBytes(Path.Combine(folder,name+"-"+width+"x"+height+".png"),readback.EncodeToPNG());
            return hash;
        }
        finally
        {camera.targetTexture=previousTarget;RenderTexture.active=previous;target.Release();Object.DestroyImmediate(target);Object.DestroyImmediate(readback);}
    }
}
