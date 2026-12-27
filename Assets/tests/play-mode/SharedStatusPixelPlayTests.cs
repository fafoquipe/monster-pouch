using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object=UnityEngine.Object;

public sealed class SharedStatusPixelPlayTests
{
    [UnityTest] public IEnumerator RealOrangeGreenAndContourTexelsRecolorWithoutChangingAlphaGeometryOrGrowingMaterials()
    {
        foreach(string id in new[]{"atori","arboreo","anuik"})
        {
            var root=new GameObject("shared-status-pixel-"+id);var texture=new RenderTexture(192,192,24,RenderTextureFormat.ARGB32);
            Texture2D read=null;var previous=RenderTexture.active;
            try
            {
                var board=root.AddComponent<BoardManager>();board.BuildBoard();
                var mapper=root.AddComponent<BoardWorldMapper>();mapper.Configure(board,null,Vector2.one,Vector2.zero);
                var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");Assert.NotNull(asset);
                var definition=asset.CreateRuntimeDefinition();var owned=new OwnedUnit(definition);
                var actor=new GameObject("pixel actor");actor.transform.SetParent(root.transform,false);
                var unit=actor.AddComponent<WhelpUnit>();unit.Initialize(id,BoardSide.Blue,UnitStats.FromDefinition(definition,owned));Assert.IsTrue(board.TryOccupyCell(unit,2,5));
                var view=actor.AddComponent<UnitPresentation>();view.Configure(unit,mapper,asset.Visuals);view.SnapToCell();view.enabled=false;
                typeof(UnitPresentation).GetMethod("AdvancePresentation",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(view,new object[]{0f});
                foreach(var renderer in actor.GetComponentsInChildren<Renderer>(true))renderer.gameObject.layer=31;
                var sourceMaterial=view.Renderer.sharedMaterial;var sprite=view.Renderer.sprite;var flip=view.Renderer.flipX;var bounds=view.Renderer.bounds;
                var cameraObject=new GameObject("pixel camera");cameraObject.transform.SetParent(root.transform,false);
                var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.orthographicSize=Mathf.Max(bounds.extents.x,bounds.extents.y)*1.1f;
                camera.cullingMask=1<<31;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
                camera.transform.position=bounds.center+new Vector3(0,0,-10);camera.targetTexture=texture;
                texture.Create();read=new Texture2D(192,192,TextureFormat.RGBA32,false);
                string folder=System.IO.Path.GetFullPath("Logs/local-validation/shared-status-pixels");System.IO.Directory.CreateDirectory(folder);
                Color[] Capture(string key)
                {
                    camera.Render();RenderTexture.active=texture;read.ReadPixels(new Rect(0,0,192,192),0,0);read.Apply();
                    System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder,id+"-"+key+".png"),read.EncodeToPNG());return read.GetPixels();
                }
                var before=Capture("base");
                var indices=Enumerable.Range(0,before.Length).Where(i=>before[i].a>.95f&&
                    (id=="atori"?before[i].r>before[i].g*1.15f&&before[i].r>before[i].b*1.8f&&before[i].g>.08f:
                    id=="arboreo"?before[i].g>before[i].r*1.15f&&before[i].g>before[i].b*1.25f:before[i].r+before[i].g+before[i].b>.4f)).ToArray();
                Assert.Greater(indices.Length,20,"The native capture must contain representative body texels: "+id);
                view.SetSharedEnrage(true);var violet=Capture("enrage");
                Assert.IsTrue(view.Renderer.sharedMaterial.shader.name.StartsWith("MonsterPouch/Shared status"));
                Assert.Greater(indices.Average(i=>violet[i].b),indices.Average(i=>violet[i].r),"Violet must add blue to the real texel, rather than multiply it away: "+id);
                view.SetSharedImmovable(true);var gold=Capture("immovable");
                Assert.Greater(indices.Average(i=>gold[i].r),indices.Average(i=>gold[i].b)*1.5f);
                Assert.Greater(indices.Average(i=>gold[i].g),indices.Average(i=>gold[i].b)*1.5f);
                float Luminance(Color c){if(QualitySettings.activeColorSpace==ColorSpace.Linear)c=c.linear;return c.r*.2126f+c.g*.7152f+c.b*.0722f;}
                Assert.Less(indices.Average(i=>Mathf.Abs(Luminance(violet[i])-Luminance(before[i]))),.04f);
                Assert.Less(indices.Average(i=>Mathf.Abs(Luminance(gold[i])-Luminance(before[i]))),.04f);
                for(int i=0;i<before.Length;i++){Assert.That(violet[i].a,Is.EqualTo(before[i].a).Within(.005));Assert.That(gold[i].a,Is.EqualTo(before[i].a).Within(.005));}
                int materials=UnitPresentation.SharedStatusMaterialCount;
                for(int i=0;i<20;i++){view.SetSharedEnrage(i%2==0);view.SetSharedImmovable(i%3==0);}
                Assert.AreEqual(materials,UnitPresentation.SharedStatusMaterialCount);
                view.SetSharedEnrage(false);view.SetSharedImmovable(false);view.SetSharedEscalation(0);
                Assert.AreSame(sourceMaterial,view.Renderer.sharedMaterial);Assert.AreSame(sprite,view.Renderer.sprite);Assert.AreEqual(flip,view.Renderer.flipX);Assert.AreEqual(bounds,view.Renderer.bounds);
                var restored=Capture("restored");
                Assert.Less(before.Zip(restored,(a,b)=>Mathf.Abs(a.r-b.r)+Mathf.Abs(a.g-b.g)+Mathf.Abs(a.b-b.b)+Mathf.Abs(a.a-b.a)).Max(),.02f);
            }
            finally{RenderTexture.active=previous;if(read!=null)Object.DestroyImmediate(read);texture.Release();Object.DestroyImmediate(texture);Object.DestroyImmediate(root);}
            yield return null;
        }
    }

    [UnityTest] public IEnumerator PoseMeshKeepsTransparentBordersBlackContourAndPaintedTexelsAcrossBothDrawings()
    {
        // Exercise the mesh path used between registered poses, not SpriteRenderer's path.
        Assert.AreNotEqual(UnityEngine.Rendering.GraphicsDeviceType.Null,SystemInfo.graphicsDeviceType,
            "This regression needs a GPU render; a no-graphics run is not visual acceptance.");
        var shader=Resources.Load<Shader>("MonsterPouch/SharedStatusPose");
        Assert.NotNull(shader);Assert.IsTrue(shader.isSupported);
        var root=new GameObject("shared-status-pose-pixels");
        var target=new RenderTexture(128,64,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        var previous=RenderTexture.active;
        Texture2D source=null,destination=null,read=null;Material material=null;Mesh mesh=null;
        try
        {
            // Distinguish transparent black/hidden ink, opaque contour, dark paint and partial alpha.
            var sourcePixels=new[]{new Color32(0,0,0,0),new Color32(255,0,255,0),
                new Color32(0,0,0,255),new Color32(1,1,1,255),new Color32(45,180,28,255),
                new Color32(220,92,18,255),new Color32(45,165,22,64),new Color32(0,0,0,64)};
            var destinationPixels=new[]{new Color32(0,255,255,0),new Color32(0,0,0,0),
                new Color32(0,0,0,255),new Color32(2,2,2,255),new Color32(230,110,20,255),
                new Color32(25,150,60,255),new Color32(32,110,220,128),new Color32(0,0,0,128)};
            Texture2D MakeTexture(string name,Color32[] pixels)
            {
                var texture=new Texture2D(8,1,TextureFormat.RGBA32,false,true)
                    {name=name,filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
                texture.SetPixels32(pixels);texture.Apply();return texture;
            }
            source=MakeTexture("pose source swatches",sourcePixels);
            destination=MakeTexture("pose destination swatches",destinationPixels);
            material=new Material(shader);
            mesh=new Mesh{name="registered pose transparency quad"};
            mesh.vertices=new[]{new Vector3(-1,-.5f,0),new Vector3(1,-.5f,0),new Vector3(1,.5f,0),new Vector3(-1,.5f,0)};
            mesh.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
            // UV2 is deliberately reversed: sampling _NextTex with UV instead must fail.
            mesh.uv2=new[]{new Vector2(1,0),new Vector2(0,0),new Vector2(0,1),new Vector2(1,1)};
            mesh.triangles=new[]{0,2,1,0,3,2};mesh.RecalculateBounds();
            var actor=new GameObject("pose mesh");actor.transform.SetParent(root.transform,false);actor.layer=31;
            actor.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=actor.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
            var properties=new MaterialPropertyBlock();
            properties.SetTexture("_MainTex",source);properties.SetTexture("_NextTex",destination);
            var cameraObject=new GameObject("pose pixel camera");cameraObject.transform.SetParent(root.transform,false);
            var camera=cameraObject.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;
            camera.orthographicSize=.5f;camera.aspect=2;camera.cullingMask=1<<31;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.transform.position=new Vector3(0,0,-10);
            camera.allowHDR=false;camera.allowMSAA=false;camera.targetTexture=target;
            Assert.IsTrue(target.Create());
            read=new Texture2D(128,64,TextureFormat.RGBA32,false,true);
            string folder=System.IO.Path.GetFullPath("Logs/local-validation/shared-status-pixels");
            System.IO.Directory.CreateDirectory(folder);
            Debug.Log("Shared status pose GPU: "+SystemInfo.graphicsDeviceType+" / "+SystemInfo.graphicsDeviceName+
                " / "+SystemInfo.graphicsDeviceVersion+" / "+QualitySettings.activeColorSpace);

            void Verify(string key,float phase,bool enrage,bool guard,float scale,float tintAlpha,Color background,float cutoff=0)
            {
                properties.SetFloat("_Blend",phase);properties.SetFloat("_AlphaCutoff",cutoff);
                properties.SetFloat("_SharedEnrage",enrage?.60f:0);properties.SetFloat("_SharedGuard",guard?.72f:0);
                properties.SetFloat("_SharedScale",scale*.60f);properties.SetColor("_Tint",new Color(1,1,1,tintAlpha));
                renderer.SetPropertyBlock(properties);camera.backgroundColor=background;camera.Render();
                RenderTexture.active=target;read.ReadPixels(new Rect(0,0,128,64),0,0);read.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(folder,"pose-mesh-"+key+".png"),read.EncodeToPNG());
                var pixels=read.GetPixels();
                for(int x=0;x<8;x++)
                {
                    Color ink=phase<.5f?sourcePixels[x]:destinationPixels[7-x];
                    Color palette=UnitPresentation.SharedStatusColor(ink,enrage,guard,escalation:scale);
                    float alpha=ink.a<cutoff?0:ink.a*tintAlpha;
                    var expected=new Color(palette.r*alpha+background.r*(1-alpha),
                        palette.g*alpha+background.g*(1-alpha),palette.b*alpha+background.b*(1-alpha),
                        alpha+background.a*(1-alpha));
                    // Read an interior area of each swatch, including all transparent/black ones.
                    for(int y=16;y<48;y+=8)for(int sx=x*16+4;sx<x*16+12;sx+=4)
                    {
                        var actual=pixels[y*128+sx];string context=key+" swatch "+x+" @ "+sx+","+y;
                        Assert.That(actual.r,Is.EqualTo(expected.r).Within(.025f),context+" red");
                        Assert.That(actual.g,Is.EqualTo(expected.g).Within(.025f),context+" green");
                        Assert.That(actual.b,Is.EqualTo(expected.b).Within(.025f),context+" blue");
                        Assert.That(actual.a,Is.EqualTo(expected.a).Within(.01f),context+" alpha/contour");
                    }
                }
            }
            var modes=new[]{(key:"base",enrage:false,guard:false,scale:0f),
                (key:"enrage",enrage:true,guard:false,scale:0f),(key:"guard",enrage:false,guard:true,scale:0f),
                (key:"scale",enrage:false,guard:false,scale:1f),(key:"guard-priority",enrage:true,guard:true,scale:1f)};
            foreach(var mode in modes)
            {
                foreach(float phase in new[]{.25f,.75f})foreach(float tintAlpha in new[]{1f,.4f})
                {
                    string key=mode.key+(phase<.5f?"-source":"-destination")+(tintAlpha==1?"-solid":"-faded");
                    Verify(key+"-clear",phase,mode.enrage,mode.guard,mode.scale,tintAlpha,Color.clear);
                    // Endpoint RGB channels avoid an unrelated camera clear-color conversion.
                    Verify(key+"-background",phase,mode.enrage,mode.guard,mode.scale,tintAlpha,new Color(0,1,1,1));
                }
                yield return null;
            }
            Verify("guard-before-boundary",.4999f,false,true,0,1,Color.clear);
            Verify("guard-at-boundary",.5f,false,true,0,1,Color.clear);
            Verify("guard-source-cutoff",.25f,false,true,0,1,Color.clear,.3f);
            Verify("guard-destination-cutoff",.75f,false,true,0,1,Color.clear,.6f);
        }
        finally
        {
            RenderTexture.active=previous;Object.DestroyImmediate(root);
            if(mesh!=null)Object.DestroyImmediate(mesh);if(material!=null)Object.DestroyImmediate(material);
            if(source!=null)Object.DestroyImmediate(source);if(destination!=null)Object.DestroyImmediate(destination);
            if(read!=null)Object.DestroyImmediate(read);target.Release();Object.DestroyImmediate(target);
        }
    }
}
