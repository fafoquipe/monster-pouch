using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class MinraEarthTrailPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    [Test] public void SharedBurstThrowsFacetedBrownRocksUpAndDownAndPreservesEditableWidth()
    {
        Assert.AreEqual(9,MinraEarthTrailRendering.ParticleCount(3));Assert.AreEqual(24,MinraEarthTrailRendering.ParticleCount(99));
        Assert.Zero(MinraEarthTrailRendering.ParticleCount(0));
        Assert.AreSame(MinraEarthTrailRendering.RockSprite(0).texture,MinraEarthTrailRendering.FractureSprite.texture);
        var low=MinraEarthTrailRendering.Sample(0,3,.01f,1,1);
        var high=MinraEarthTrailRendering.Sample(0,3,.31f,1,1);
        var end=MinraEarthTrailRendering.Sample(0,3,.61f,1,1);
        Assert.Greater(high.Offset.y,low.Offset.y);Assert.Greater(high.Offset.y,end.Offset.y);Assert.Less(end.Tint.a,.02f);
        var wide=MinraEarthTrailRendering.Sample(0,3,.31f,2,1);
        Assert.That(wide.Offset.x,Is.EqualTo(high.Offset.x*2).Within(.00001));Assert.AreEqual(high.Offset.y,wide.Offset.y);Assert.AreEqual(high.Size,wide.Size,"Width spreads the trail without flattening the stones");
        Assert.Greater(high.Tint.r,high.Tint.g);Assert.Greater(high.Tint.g,high.Tint.b);
        Assert.AreNotEqual(high.Rotation,end.Rotation);Assert.AreSame(MinraEarthTrailRendering.RockSprite(0),MinraEarthTrailRendering.RockSprite(0));
        Assert.Zero(MinraEarthTrailRendering.Sample(0,3,.31f,1,0).Tint.a);
        Assert.That(MinraEarthTrailRendering.Sample(0,3,.1f,1,1).Tint.a,Is.EqualTo(1).Within(.0001),"The solid fragment remains opaque before the fade starts");
        Assert.That(MinraEarthTrailRendering.Fracture(0,3,.5f,1,1).Tint.a,Is.EqualTo(0).Within(.0001),"The ground crack finishes fading at its configured edge");
        Assert.Greater(Vector2.Distance(high.Offset,MinraEarthTrailRendering.Sample(0,3,.33f,1,1).Offset),.001f);
    }

    [UnityTest] public IEnumerator NativeTunnelHidesBodyAndGroundTrailMovesSubTickPausesAndResumesWithoutDuplicates()
    {
        GameObject root=new GameObject("Minra native trail fixture");CombatSimulation sim=null;
        try
        {
            GameObject Make(string name,params Type[] types){var go=new GameObject(name,types);go.transform.SetParent(root.transform,false);return go;}
            var board=Make("board").AddComponent<BoardManager>();board.BuildBoard();
            var mapper=Make("mapper").AddComponent<BoardWorldMapper>();mapper.Configure(board,null,new Vector2(1.4f,-1.17f),Vector2.zero);
            var asset=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");Assert.NotNull(asset);
            var definition=asset.CreateRuntimeDefinition();definition.MaxHealth=1000;definition.MoveInterval=.4f;definition.AttackInterval=1000;
            definition.PassiveAbility.Parameters=new[]{new AbilityParameter{Key="distance",Value=2}};
            definition.Tricks[0].Parameters=new[]{new AbilityParameter{Key="entryDuration",Value=.2f},new AbilityParameter{Key="exitDuration",Value=.2f},new AbilityParameter{Key="burrowDepth",Value=.15f},new AbilityParameter{Key="dustSize",Value=1},new AbilityParameter{Key="dustCount",Value=3}};
            var owned=new OwnedUnit(definition);owned.Tricks[0]=true;
            var miner=Make("miner").AddComponent<WhelpUnit>();miner.Initialize("minra-native",BoardSide.Blue,UnitStats.FromDefinition(definition,owned));Assert.IsTrue(board.TryOccupyCell(miner,2,8));
            var enemy=Make("enemy").AddComponent<WhelpUnit>();enemy.Initialize("enemy",BoardSide.Red,new UnitStats(1000,0));Assert.IsTrue(board.TryOccupyCell(enemy,2,0));
            typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(enemy,true);
            var view=miner.gameObject.AddComponent<UnitPresentation>();view.Configure(miner,mapper,asset.Visuals);view.SnapToCell();view.enabled=false;
            var advance=typeof(UnitPresentation).GetMethod("AdvancePresentation",Hidden);
            sim=new CombatSimulation(board,17,0);
            var match=Make("match").AddComponent<MatchController>();match.enabled=false;
            foreach(var pair in new[]{("Board",(object)board),("Mapper",mapper),("Simulation",sim),("Phase",MatchPhase.Combat)})typeof(MatchController).GetProperty(pair.Item1).SetValue(match,pair.Item2);
            ((IDictionary)(object)match.Actors).Add(owned,miner);
            var canvas=(RectTransform)Make("trail canvas",typeof(RectTransform)).transform;canvas.sizeDelta=new Vector2(540,960);
            var camera=Make("projection camera").AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.transform.position=new Vector3(0,0,-10);
            var effects=Make("production battle effects").AddComponent<DocumentedBattleEffects>();effects.Configure(match,canvas,camera,new ProjectileVisualRegistry(new[]{asset}));
            sim.Displaced+=s=>{view.PresentDisplacement(s);typeof(DocumentedBattleEffects).GetMethod("GeotharDisplaced",Hidden).Invoke(effects,new object[]{s});};
            sim.Begin(new BattleUnit[]{miner,enemy});
            for(int step=0;step<10&&!miner.IsUnderground;step++){sim.Step(.1f);advance.Invoke(view,new object[]{0f});yield return null;}
            Assert.IsTrue(miner.IsUnderground);advance.Invoke(view,new object[]{0f});yield return null;
            RectTransform Trail()=>canvas.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="minera-tunnel-dust");
            var trail=Trail();var mound=trail.GetComponent<MinraEarthMoundGraphic>();Assert.NotNull(mound);
            Assert.Zero(trail.GetComponentsInChildren<Image>().Length,"The mound must not emit Image particles.");
            Assert.IsTrue(miner.GetComponentsInChildren<SpriteRenderer>().All(r=>r.forceRenderingOff),"Minra and her shadow remain hidden.");
            float visibleAfter=mound.Surface.Clock+.18f;
            for(int n=0;n<12&&mound.Surface.Clock<visibleAfter;n++){sim.Step(.05f);advance.Invoke(view,new object[]{0f});yield return null;}
            yield return AssertProductionCanvasDrawsBrownEarth(canvas,camera,trail,view);
            typeof(MatchController).GetProperty("Paused").SetValue(match,true);
            var frozenHead=mound.Surface.Head;float frozenClock=mound.Surface.Clock;
            yield return null;yield return null;
            Assert.AreEqual(frozenHead,mound.Surface.Head);Assert.AreEqual(frozenClock,mound.Surface.Clock);
            typeof(MatchController).GetProperty("Paused").SetValue(match,false);
            effects.enabled=false;Assert.IsFalse(trail.gameObject.activeInHierarchy);yield return null;
            effects.enabled=true;yield return null;yield return null;
            Assert.AreEqual(1,canvas.GetComponentsInChildren<MinraEarthMoundGraphic>().Length);
            miner.ResetForCombat();advance.Invoke(view,new object[]{0f});yield return null;yield return null;
            Assert.IsFalse(canvas.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="minera-tunnel-dust"));
            Assert.IsFalse(miner.IsUnderground);Assert.IsFalse(view.Renderer.forceRenderingOff);
        }
        finally{sim?.Stop();Object.DestroyImmediate(root);}
    }

    [Test] public void NativeUnlitRenderShowsBrownFacetsAndTransparentRockEdges()
    {
        var root=new GameObject("Minra stone render");var target=new RenderTexture(128,128,24,RenderTextureFormat.ARGB32);Texture2D read=null;var previous=RenderTexture.active;
        try
        {
            var camera=root.AddComponent<Camera>();camera.enabled=false;camera.orthographic=true;camera.orthographicSize=.65f;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;camera.cullingMask=1<<31;camera.transform.position=new Vector3(0,0,-10);camera.targetTexture=target;
            var renderer=UnitPresentation.CreateSpriteRenderer("real Minra rock",root.transform);renderer.transform.position=Vector3.zero;renderer.gameObject.layer=31;renderer.sprite=MinraEarthTrailRendering.RockSprite(1);renderer.color=new Color(.75f,.49f,.28f,1);
            camera.Render();RenderTexture.active=target;read=new Texture2D(128,128,TextureFormat.RGBA32,false);read.ReadPixels(new Rect(0,0,128,128),0,0);read.Apply();
            Assert.That(read.GetPixel(64,64).a,Is.GreaterThan(.95f),"Rock centre must be solid, not a translucent square");
            foreach(var corner in new[]{new Vector2Int(32,32),new Vector2Int(95,32),new Vector2Int(32,95),new Vector2Int(95,95)})
                Assert.That(read.GetPixel(corner.x,corner.y).a,Is.LessThan(.01f),"Transparent outside the faceted silhouette: "+corner);
            var pixels=read.GetPixels();var opaque=pixels.Where(p=>p.a>.8f).ToArray();Assert.Greater(opaque.Length,500);Assert.Greater(pixels.Count(p=>p.a<.01f),1000);
            Assert.Greater(opaque.Count(p=>p.r>p.g+.03f&&p.g>p.b+.03f),opaque.Length*.9f);Assert.Greater(opaque.Max(p=>p.r)-opaque.Min(p=>p.r),.15f,"The fragment has actual lit planes, not one flat rectangle");
        }
        finally{RenderTexture.active=previous;if(read!=null)Object.DestroyImmediate(read);target.Release();Object.DestroyImmediate(target);Object.DestroyImmediate(root);}
    }

    // Exercise the actual DocumentedBattleEffects Images while Minra is underground,
    // through the active render pipeline and UI shader, rather than only a SpriteRenderer.
    static IEnumerator AssertProductionCanvasDrawsBrownEarth(RectTransform canvas,Camera camera,RectTransform trail,UnitPresentation view)
    {
        var target=new RenderTexture(256,256,24,RenderTextureFormat.ARGB32);Texture2D read=null;
        var previous=RenderTexture.active;var oldTarget=camera.targetTexture;var oldPosition=camera.transform.position;
        float oldSize=camera.orthographicSize;int oldMask=camera.cullingMask;Color oldBackground=camera.backgroundColor;var oldClear=camera.clearFlags;
        Vector2 oldCanvasSize=canvas.sizeDelta,oldAnchorsMin=canvas.anchorMin,oldAnchorsMax=canvas.anchorMax,oldPivot=canvas.pivot;
        Vector3 oldCanvasPosition=canvas.localPosition,oldCanvasScale=canvas.localScale;Quaternion oldCanvasRotation=canvas.localRotation;
        var layers=canvas.GetComponentsInChildren<Transform>(true).ToDictionary(t=>t,t=>t.gameObject.layer);
        var renderedCanvas=canvas.gameObject.AddComponent<Canvas>();
        try
        {
            foreach(var child in layers.Keys)child.gameObject.layer=31;
            camera.cullingMask=1<<31;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=Color.clear;
            camera.orthographicSize=1.5f;camera.targetTexture=target;
            Assert.IsTrue(view.TryGetPresentationAnchors(out var anchors));
            camera.transform.position=anchors.GroundWorldPosition+new Vector3(0,0,-10);
            renderedCanvas.renderMode=RenderMode.ScreenSpaceCamera;renderedCanvas.worldCamera=camera;renderedCanvas.planeDistance=1;
            Canvas.ForceUpdateCanvases();yield return null;Canvas.ForceUpdateCanvases();
            var motes=trail.GetComponentsInChildren<MinraEarthMoundGraphic>();
            Assert.Greater(motes.Length,0);Assert.IsTrue(motes.All(i=>i.materialForRendering.shader.isSupported));
            Assert.IsTrue(view.GetComponentsInChildren<SpriteRenderer>().All(r=>r.forceRenderingOff));
            var expected=(Vector2)camera.WorldToScreenPoint(anchors.GroundWorldPosition);
            var actual=RectTransformUtility.WorldToScreenPoint(camera,trail.position);
            string evidence=System.IO.Path.GetFullPath("Logs/local-validation/minra-canvas");System.IO.Directory.CreateDirectory(evidence);
            System.IO.File.WriteAllLines(System.IO.Path.Combine(evidence,"projection.txt"),new[]{
                "pipeline="+(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline?.name??"Built-in"),
                "canvas="+renderedCanvas.renderMode+" size="+canvas.rect.size+" scale="+renderedCanvas.scaleFactor,
                "cameraPixelRect="+camera.pixelRect+" cullingMask="+camera.cullingMask+" aspect="+camera.aspect,
                "ground="+anchors.GroundWorldPosition+" expectedScreen="+expected+" trailScreen="+actual,
                "trailAnchored="+trail.anchoredPosition+" trailWorld="+trail.position,
                "surfaces="+string.Join(";",motes.Select(m=>m.name+" screen="+RectTransformUtility.WorldToScreenPoint(camera,m.transform.position)+" size="+m.rectTransform.rect.size+" alpha="+m.color.a+" shader="+m.materialForRendering.shader.name))});
            Assert.That(Vector2.Distance(actual,expected),Is.LessThan(2),"World-to-Canvas projection must round-trip through the rendering camera. See "+evidence);
            Assert.IsTrue(motes.Any(m=>m.color.a>.5f&&camera.pixelRect.Contains(RectTransformUtility.WorldToScreenPoint(camera,m.transform.position))),"A solid production mound must lie inside the capture, not outside the camera");
            target.Create();read=new Texture2D(256,256,TextureFormat.RGBA32,false);
            Color[] Capture(string name)
            {
                camera.Render();RenderTexture.active=target;read.ReadPixels(new Rect(0,0,256,256),0,0);read.Apply();
                System.IO.File.WriteAllBytes(System.IO.Path.Combine(evidence,name+".png"),read.EncodeToPNG());return read.GetPixels();
            }
            int Brown(Color[] pixels)=>pixels.Count(p=>p.a>.1f&&p.r>p.g+.025f&&p.g>p.b+.025f);
            trail.localScale=Vector3.zero;Canvas.ForceUpdateCanvases();int absent=Brown(Capture("without-trail"));
            trail.localScale=Vector3.one;Canvas.ForceUpdateCanvases();var visible=Capture("with-trail");int present=Brown(visible);
            System.IO.File.AppendAllText(System.IO.Path.Combine(evidence,"projection.txt"),"brownWithout="+absent+" brownWith="+present+System.Environment.NewLine);
            Assert.Greater(present-absent,40,"The native combat Canvas must draw the production trail, not merely advance its transforms");
            Assert.Greater(visible.Count(p=>p.a<.01f),10000,"Empty field must remain transparent around the mounds");
        }
        finally
        {
            if(trail!=null)trail.localScale=Vector3.one;
            camera.targetTexture=oldTarget;camera.transform.position=oldPosition;camera.orthographicSize=oldSize;camera.cullingMask=oldMask;camera.backgroundColor=oldBackground;camera.clearFlags=oldClear;
            foreach(var pair in layers)if(pair.Key!=null)pair.Key.gameObject.layer=pair.Value;
            Object.DestroyImmediate(renderedCanvas);canvas.anchorMin=oldAnchorsMin;canvas.anchorMax=oldAnchorsMax;canvas.pivot=oldPivot;canvas.sizeDelta=oldCanvasSize;
            canvas.localPosition=oldCanvasPosition;canvas.localRotation=oldCanvasRotation;canvas.localScale=oldCanvasScale;RenderTexture.active=previous;
            if(read!=null)Object.DestroyImmediate(read);target.Release();Object.DestroyImmediate(target);
        }
        yield return null; // Restore the production projection before the caller tests pause.
    }

#if UNITY_EDITOR
    [Test] public void RealEditorPreviewUsesTheSharedMoundAndHonorsZeroAndWideSettingsWithoutChangingAssets()
    {
        var type=AppDomain.CurrentDomain.GetAssemblies().Select(a=>a.GetType("CharacterMotionPreview")).FirstOrDefault(t=>t!=null);Assert.NotNull(type);
        var original=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");var before=JsonUtility.ToJson(original.Visuals);
        var character=Object.Instantiate(original);character.Visuals=(UnitArt)typeof(object).GetMethod("MemberwiseClone",Hidden).Invoke(original.Visuals,null);character.Upgrades=(CharacterAbility[])original.Upgrades.Clone();character.Upgrades[0]=Object.Instantiate(original.Upgrades[0]);
        character.Upgrades[0].Definition.Parameters=new[]{new AbilityParameter{Key="dustCount",Value=3},new AbilityParameter{Key="dustSize",Value=1}};
        var preview=(IDisposable)Activator.CreateInstance(type);
        try
        {
            Mesh previousMesh=null;float previousWidth=0;
            foreach(float width in new[]{1f,2f})
            {
                character.Visuals.EarthTrailWidth=width;
                var texture=(Texture)type.GetMethod("RenderSample").Invoke(preview,new object[]{character,UnitFacing.North,"la-minera-veta-expuesta",null,.5f,null,null});Assert.NotNull(texture);
                var mound=(MinraEarthMoundMesh)type.GetField("earth",Hidden).GetValue(preview);
                var mesh=(Mesh)type.GetField("earthMesh",Hidden).GetValue(preview);
                var renderer=(MeshRenderer)type.GetField("earthRenderer",Hidden).GetValue(preview);
                Assert.IsTrue(renderer.enabled);Assert.Greater(mesh.vertexCount,0);
                Assert.AreEqual(mound.VertexCount,mesh.vertexCount);
                CollectionAssert.AreEqual(mound.Colors.Take(mound.VertexCount),mesh.colors32);
                Assert.AreEqual(1,(int)type.GetProperty("VisibleVfxElements").GetValue(preview));
                if(previousMesh!=null){Assert.AreSame(previousMesh,mesh);Assert.That(mesh.bounds.size.x/previousWidth,Is.EqualTo(2).Within(.01f));}
                previousMesh=mesh;previousWidth=mesh.bounds.size.x;
                Assert.IsFalse((bool)type.GetProperty("CharacterVisible").GetValue(preview));
            }
            character.Upgrades[0].Definition.Parameters.Single(p=>p.Key=="dustSize").Value=0;
            type.GetMethod("RenderSample").Invoke(preview,new object[]{character,UnitFacing.North,"la-minera-veta-expuesta",null,.5f,null,null});
            Assert.Zero((int)type.GetProperty("VisibleVfxElements").GetValue(preview));
        }
        finally{preview.Dispose();Object.DestroyImmediate(character.Upgrades[0]);Object.DestroyImmediate(character);Assert.AreEqual(before,JsonUtility.ToJson(original.Visuals));}
    }
#endif
}
