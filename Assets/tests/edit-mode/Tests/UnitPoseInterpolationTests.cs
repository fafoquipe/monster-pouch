using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Characters;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Tests.EditMode
{
    public sealed class UnitPoseInterpolationTests
    {
        readonly List<Object> owned=new List<Object>();
        [TearDown]public void Cleanup(){foreach(var item in owned)if(item!=null)Object.DestroyImmediate(item);owned.Clear();}
        Sprite Sprite(string name)
        {
            var texture=new Texture2D(4,4);owned.Add(texture);
            var sprite=UnityEngine.Sprite.Create(texture,new Rect(0,0,4,4),Vector2.zero,4);sprite.name=name;owned.Add(sprite);return sprite;
        }
        [Test]public void ContactHasNoLagAndRecoveryFinishesWithinItsOriginalWindow()
        {
            var a=Sprite("windup");var b=Sprite("contact");var c=Sprite("return");var idle=Sprite("idle");var frames=new[]{a,b,c};
            var before=UnitPoseInterpolation.Attack(frames,1,.9f,0,false,idle);
            Assert.AreSame(idle,before.From);Assert.AreSame(a,before.To);Assert.That(before.Blend,Is.GreaterThan(0).And.LessThan(1));
            var pendingContact=UnitPoseInterpolation.Attack(frames,1,1,0,false,idle);
            Assert.AreSame(a,UnitPoseInterpolation.NativeEndpoint(pendingContact));
            Assert.AreNotSame(b,pendingContact.From);Assert.AreNotSame(b,pendingContact.To);
            var contact=UnitPoseInterpolation.Attack(frames,1,1,0,true,idle);
            Assert.AreSame(b,contact.From);Assert.AreEqual(0,contact.Blend);
            var hold=UnitPoseInterpolation.Attack(frames,1,1,0,true,idle);Assert.AreSame(b,hold.From);
            var end=UnitPoseInterpolation.Attack(frames,1,1,1,true,idle);Assert.AreSame(idle,end.To);Assert.AreEqual(1,end.Blend);
        }
        [Test]public void EndpointsUseTheExactNativeSpriteAndOnlyTheInteriorUsesAMesh()
        {
            var a=Sprite("from");var b=Sprite("to");
            Assert.AreSame(a,UnitPoseInterpolation.NativeEndpoint(new UnitPoseInterpolation.Sample(a,b,0)));
            Assert.AreSame(b,UnitPoseInterpolation.NativeEndpoint(new UnitPoseInterpolation.Sample(a,b,1)));
            Assert.IsNull(UnitPoseInterpolation.NativeEndpoint(new UnitPoseInterpolation.Sample(a,b,.5f)));
            Assert.AreSame(b,UnitPoseInterpolation.NativeEndpoint(new UnitPoseInterpolation.Sample(b,b,.5f)));
        }
        [Test]public void FacialPatchAcceptsTranslationAndRejectsStretchRotationAndSingleVertexDrift()
        {
            int grid=UnitPoseInterpolation.Grid;var a=new Vector3[grid*grid];var b=new Vector3[a.Length];
            for(int y=0;y<grid;y++)for(int x=0;x<grid;x++)
            {int i=y*grid+x;a[i]=new Vector3(x*.01f,y*.01f);b[i]=a[i]+new Vector3(.03f,-.07f);}
            Assert.True(UnitPoseInterpolation.RigidFaces(a,b));
            int face=UnitPoseInterpolation.FaceHigh*grid+UnitPoseInterpolation.FaceHigh;
            var original=b[face];b[face]+=Vector3.right*.002f;Assert.False(UnitPoseInterpolation.RigidFaces(a,b));b[face]=original;
            for(int i=0;i<a.Length;i++)b[i]=a[i]*1.05f;Assert.False(UnitPoseInterpolation.RigidFaces(a,b));
            for(int i=0;i<a.Length;i++)b[i]=Quaternion.Euler(0,0,5)*a[i];Assert.False(UnitPoseInterpolation.RigidFaces(a,b));
        }
        [Test]public void MissingFramesStayOnNativePathAndBadProgressDoesNotPoisonVertices()
        {
            Assert.IsNull(UnitPoseInterpolation.Sequence(null,.5f).From);
            Assert.IsNull(UnitPoseInterpolation.Hop(new Sprite[1],null,.4f,.3f,.4f).From);
            var sprite=Sprite("one");var single=UnitPoseInterpolation.Sequence(new[]{sprite},float.NaN);
            Assert.AreSame(sprite,single.From);Assert.AreSame(sprite,single.To);Assert.AreEqual(0,single.Blend);
            Assert.AreEqual(0,new UnitPoseInterpolation.Sample(sprite,sprite,float.PositiveInfinity).Blend);
        }
        [Test]public void MissingBakeKeepsBodyVisibleAndPreservesPauseHiddenDeathAndReuse()
        {
            var sprite=Sprite("unregistered");var go=new GameObject("fallback pose");owned.Add(go);
            var art=new UnitArt{Id="not-baked",PreferDirectionalClips=true,IdlePauseMin=0,IdlePauseMax=0,IdleGestureDuration=1};
            for(int i=0;i<8;i++){art.IdleDirections[i]=sprite;art.DirectionalAnimations[i]=new UnitDirectionalAnimation{Idle=new[]{sprite,sprite}};}
            var view=go.AddComponent<UnitPresentation>();view.Configure(null,null,art);view.AdvancePreview(.2f);
            Assert.True(view.Renderer.enabled);Assert.False(view.Renderer.forceRenderingOff);Assert.False(view.IsInterpolatingPose);
            var transform=view.VisualRoot.localToWorldMatrix;view.AdvancePreview(0);Assert.AreEqual(transform,view.VisualRoot.localToWorldMatrix);
            view.SetFullyHidden(true);view.AdvancePreview(.1f);Assert.True(view.Renderer.forceRenderingOff);
            view.SetFullyHidden(false);Assert.False(view.Renderer.forceRenderingOff);
            view.Die();view.AdvancePreview(.8f);Assert.True(view.DeathFinished);Assert.False(view.Renderer.enabled);
            view.Configure(null,null,art);Assert.True(view.Renderer.enabled);Assert.False(view.Renderer.forceRenderingOff);Assert.False(view.IsDying);
        }
        [Test]public void CatalogCovers45CharactersWithNativeDrawingsOrValidLegacyMeshes()
        {
            var catalog=Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").ForCharacters(Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters"));owned.Add(catalog);
            int covered=0;
            foreach(var art in catalog.Units)
            {
                if(art==null||!art.PreferDirectionalClips)continue;
                bool any=false;
                float ppu=0;
                var alphaCache=new Dictionary<string,(int width,Color32[] pixels)>();
                bool nativeCharacter=art.DirectionalAnimations.Any(clip=>clip?.Idle?.Any(sprite=>sprite!=null&&AssetDatabase.GetAssetPath(sprite).StartsWith("Assets/art/CombateIlustrado/",System.StringComparison.Ordinal))==true);
                Assert.AreEqual(8,art.DirectionalAnimations.Length,art.Id+" directions");
                foreach(var clip in art.DirectionalAnimations)
                {
                    Assert.NotNull(clip,art.Id+" direction");
                    if(nativeCharacter)
                    {
                        foreach(var required in new[]{clip.Idle,clip.Attack,clip.HopLeft,clip.HopRight,clip.Death})
                            Assert.True(NativeEightFrameAnimation.Complete(required),art.Id+" missing required native clip");
                        if(TileHopProfile.For(art.Id).Walk||art.TravelMotion==UnitTravelMotion.Flying)
                            Assert.True(NativeEightFrameAnimation.Complete(clip.Move),art.Id+" walking or flying motion");
                        if(NativeEightFrameAnimation.HasSuper(art.Id))Assert.True(NativeEightFrameAnimation.Complete(clip.Special),art.Id+" super");
                        else Assert.That(clip.Special,Is.Null.Or.Empty,art.Id+" has no own super");
                    }
                    foreach(var frames in new[]{clip.Idle,clip.Move,clip.Attack,clip.Special,clip.HopLeft,clip.HopRight,clip.OpeningJump,clip.Tunnel,clip.Death,clip.Revive})
                    {
                        if(frames==null||frames.Length==0)continue;
                        // Identify by atlas path, so seven native frames cannot pass as legacy.
                        bool native=frames.Any(sprite=>sprite!=null&&AssetDatabase.GetAssetPath(sprite).StartsWith("Assets/art/CombateIlustrado/",System.StringComparison.Ordinal));
                        if(native)
                        {
                            Assert.True(NativeEightFrameAnimation.Complete(frames),art.Id+" requires eight drawings");
                            Assert.AreEqual(8,frames.Distinct().Count(),art.Id+" repeated drawing references");
                            ValidateNativeFrames(art.Id,frames,ref ppu,alphaCache);
                            any=true;continue;
                        }
                        Vector2[] previous=null;
                        foreach(var sprite in frames)
                        {
                            if(sprite==null)continue;
                            Assert.True(UnitPoseInterpolation.TryCoordinates(art.Id,sprite,out var points),art.Id+"/"+sprite.name);
                            any=true;
                            for(int i=0;i<points.Length;i++)
                            {
                                if(i%UnitPoseInterpolation.Grid>0)Assert.Greater(points[i].x,points[i-1].x);
                                if(i>=UnitPoseInterpolation.Grid)Assert.Greater(points[i].y,points[i-UnitPoseInterpolation.Grid].y);
                                if(previous!=null)
                                {
                                    var mid=Vector2.Lerp(previous[i],points[i],.5f);
                                    if(i%UnitPoseInterpolation.Grid>0)Assert.Greater(mid.x,Vector2.Lerp(previous[i-1],points[i-1],.5f).x);
                                }
                            }
                            previous=points;
                        }
                    }
                }
                if(any)covered++;
            }
            Assert.AreEqual(45,covered);
        }
        static void ValidateNativeFrames(string id,Sprite[] frames,ref float ppu,Dictionary<string,(int width,Color32[] pixels)> cache)
        {
                foreach(var sprite in frames)
                {
                    string path=AssetDatabase.GetAssetPath(sprite),label=id+"/"+sprite.name;
                    Assert.True(path.StartsWith("Assets/art/CombateIlustrado/",System.StringComparison.Ordinal),label);
                    Assert.Greater(sprite.pixelsPerUnit,0,label+" PPU");
                    if(ppu==0)ppu=sprite.pixelsPerUnit;
                    Assert.AreEqual(ppu,sprite.pixelsPerUnit,.001f,label+" consistent character PPU");
                    var rect=sprite.rect;var pivot=sprite.pivot;
                    Assert.That(pivot.x,Is.InRange(0f,rect.width),label+" pivot x");
                    Assert.That(pivot.y,Is.InRange(0f,rect.height),label+" pivot y");
                    Assert.AreEqual(Mathf.Round(pivot.x),pivot.x,.001f,label+" pixel-aligned foot x");
                    Assert.AreEqual(Mathf.Round(pivot.y),pivot.y,.001f,label+" pixel-aligned foot y");
                    var importer=AssetImporter.GetAtPath(path) as TextureImporter;
                    Assert.NotNull(importer,label+" importer");
                    Assert.AreEqual(importer.spritePixelsPerUnit,sprite.pixelsPerUnit,.001f,label+" source PPU");
#pragma warning disable 618
                    var metadata=importer.spritesheet.Single(item=>item.name==sprite.name);
#pragma warning restore 618
                    Assert.AreEqual(metadata.pivot.x*rect.width,pivot.x,.001f,label+" imported pivot x");
                    Assert.AreEqual(metadata.pivot.y*rect.height,pivot.y,.001f,label+" imported pivot y");
                    // One source decode per path/character, shared by all eight directions.
                    // Cache managed pixels only; never mutate isReadable or reimport.
                    if(!cache.TryGetValue(path,out var source))
                    {
                        var pixels=new Texture2D(2,2,TextureFormat.RGBA32,false);
                        try
                        {
                            Assert.True(ImageConversion.LoadImage(pixels,File.ReadAllBytes(path)),label+" PNG");
                            source=(pixels.width,pixels.GetPixels32());cache.Add(path,source);
                        }
                        finally{Object.DestroyImmediate(pixels);}
                    }
                    bool visible=false;
                    for(int y=(int)rect.y;y<(int)rect.yMax&&!visible;y++)
                    for(int x=(int)rect.x;x<(int)rect.xMax;x++)
                        if(source.pixels[y*source.width+x].a>2){visible=true;break;}
                    Assert.True(visible,label+" empty alpha area");
                }
        }
    }
}
