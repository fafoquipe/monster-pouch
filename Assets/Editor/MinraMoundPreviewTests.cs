#if UNITY_EDITOR && UNITY_INCLUDE_TESTS
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object=UnityEngine.Object;

public sealed class MinraMoundPreviewTests
{
    const string Tunnel="la-minera-tunel-subterraneo",Trick="la-minera-veta-expuesta";
    CharacterDefinition original,character;CharacterAbility trick;string originalJson;
    CharacterMotionPreview preview;

    [SetUp] public void SetUp()
    {
        original=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/la-minera/Character");
        Assert.NotNull(original);originalJson=EditorJsonUtility.ToJson(original);
        character=Object.Instantiate(original);
        character.Upgrades=(CharacterAbility[])character.Upgrades.Clone();
        trick=Object.Instantiate(character.Upgrades[0]);character.Upgrades[0]=trick;
        Parameters(1,3);character.Visuals.EarthTrailWidth=1;
        preview=new CharacterMotionPreview();
    }
    [TearDown] public void TearDown()
    {
        preview?.Dispose();
        if(trick!=null)Object.DestroyImmediate(trick);
        if(character!=null)Object.DestroyImmediate(character);
        if(original!=null)Assert.AreEqual(originalJson,EditorJsonUtility.ToJson(original),"The source asset must remain unchanged.");
    }
    void Parameters(float size,int count)
    {
        trick.Definition.Parameters=new[]{new AbilityParameter{Key="dustSize",Value=size},new AbilityParameter{Key="dustCount",Value=count}};
    }
    MeshRenderer Mound()
    {
        var renderers=preview.Presentation.transform.parent.GetComponentsInChildren<MeshRenderer>(true);
        Assert.AreEqual(1,renderers.Length,"A single surface must serve every Minra repaint.");
        return renderers[0];
    }
    static Mesh Surface(MeshRenderer renderer)=>renderer.GetComponent<MeshFilter>().sharedMesh;
    void Draw(string action,UnitFacing facing=UnitFacing.South,float delta=0,bool restart=false)
    {Assert.NotNull(preview.Render(character,facing,action,null,delta,restart));}
    void Sample(string action,UnitFacing facing=UnitFacing.South)
    {Assert.NotNull(preview.RenderSample(character,facing,action,null,.55f));}

    [TestCase(Tunnel)] [TestCase(Trick)]
    public void WidthSizeAndOffControlsRebuildWhilePausedWithoutDuplicatingResources(string action)
    {
        character.Visuals.EarthTrailWidth=.5f;Sample(action);
        var renderer=Mound();var mesh=Surface(renderer);var material=renderer.sharedMaterial;
        float width=mesh.bounds.size.x,progress=preview.Progress;var position=renderer.transform.position;
        Assert.Greater(width,0);Assert.IsFalse(preview.CharacterVisible);
        Assert.AreEqual(1,preview.VisibleVfxElements);
        Assert.IsFalse(preview.Presentation.transform.parent.GetComponentsInChildren<SpriteRenderer>(true)
            .Any(r=>r.name.Contains("Earth trail")||r.name.Contains("fracture")),"Old motes and cracks must not be created.");
        character.Visuals.EarthTrailWidth=2;Draw(action);
        Assert.That(mesh.bounds.size.x/width,Is.EqualTo(4).Within(.001f));
        Parameters(2,3);Draw(action);
        Assert.That(mesh.bounds.size.x/width,Is.EqualTo(8).Within(.001f));
        Parameters(0,3);Draw(action);
        Assert.IsFalse(renderer.enabled);Assert.AreEqual(0,mesh.vertexCount);Assert.AreEqual(0,preview.VisibleVfxElements);
        Parameters(1,0);Draw(action);
        Assert.IsFalse(renderer.enabled);Assert.AreEqual(0,mesh.vertexCount);
        Parameters(1,3);Draw(action);
        Assert.IsTrue(renderer.enabled);Assert.That(mesh.bounds.size.x/width,Is.EqualTo(4).Within(.001f));
        Assert.AreEqual(progress,preview.Progress);Assert.AreEqual(position,renderer.transform.position);
        Assert.AreSame(renderer,Mound());Assert.AreSame(mesh,Surface(renderer));Assert.AreSame(material,renderer.sharedMaterial);
        AssertFramed(renderer);
    }

    [TestCase(UnitFacing.North)] [TestCase(UnitFacing.East)]
    [TestCase(UnitFacing.South)] [TestCase(UnitFacing.West)]
    public void PausePreservesGeometryColorsAndAnchorAndRestartRestoresTheBody(UnitFacing facing)
    {
        Sample(Tunnel,facing);var renderer=Mound();var mesh=Surface(renderer);
        var vertices=mesh.vertices;var colors=mesh.colors32;var indices=mesh.triangles;
        var position=renderer.transform.position;float progress=preview.Progress;
        for(int i=0;i<4;i++)Draw(Tunnel,facing);
        CollectionAssert.AreEqual(vertices,mesh.vertices);CollectionAssert.AreEqual(colors,mesh.colors32);
        CollectionAssert.AreEqual(indices,mesh.triangles);Assert.AreEqual(position,renderer.transform.position);
        Assert.AreEqual(progress,preview.Progress);Assert.IsFalse(preview.CharacterVisible);AssertFramed(renderer);
        Draw(CharacterMotionPreview.Idle,facing,0,true);
        Assert.IsFalse(renderer.enabled);Assert.IsTrue(preview.CharacterVisible);
        Draw(Tunnel,facing,0,true);
        Assert.AreEqual(0,preview.Progress);Assert.IsFalse(renderer.enabled,"The shared core starts with zero entry alpha.");
        Assert.IsTrue(mesh.colors32.All(c=>c.a==0),"A new action cannot retain the old trail.");
        Sample(Tunnel,facing);Assert.IsTrue(renderer.enabled);Assert.AreSame(mesh,Surface(Mound()));
    }

    [Test] public void DisposalAndDeletedPreviewRootReleaseOwnedMeshAndMaterialBeforeRecreation()
    {
        Sample(Tunnel);var renderer=Mound();var mesh=Surface(renderer);var material=renderer.sharedMaterial;
        Object.DestroyImmediate(preview.Presentation.transform.parent.gameObject);
        Sample(Tunnel);
        Assert.IsTrue(mesh==null);Assert.IsTrue(material==null);Assert.IsTrue(renderer==null);
        renderer=Mound();mesh=Surface(renderer);material=renderer.sharedMaterial;
        preview.Dispose();preview.Dispose();
        Assert.IsTrue(mesh==null);Assert.IsTrue(material==null);Assert.IsTrue(renderer==null);
        character.Visuals.EarthTrailWidth=2;Sample(Trick);
        Assert.IsTrue(Mound().enabled);Assert.AreEqual(1,preview.VisibleVfxElements);AssertFramed(Mound());
    }

    [Test] public void NativePreviewMaterialRendersBrownVertexColorsAndHonorsVertexAlpha()
    {
        Sample(Tunnel);var renderer=Mound();var mesh=Surface(renderer);var camera=PreviewCamera();
        var colors=mesh.colors32;Assert.IsTrue(colors.Any(c=>c.a>0));Assert.IsTrue(colors.Any(c=>c.a==0));
        Assert.IsTrue(renderer.sharedMaterial.shader.isSupported);Assert.AreEqual(32000,renderer.sortingOrder);
        try
        {
            renderer.enabled=false;var background=Pixels(camera);
            renderer.enabled=true;var earth=Pixels(camera);
            Assert.Greater(earth.Where((c,i)=>!c.Equals(background[i])&&c.r>c.g*1.15f&&c.g>c.b*1.1f).Count(),10,
                "The native camera must show brown earth, not an invisible or white mesh.");
            var transparent=(Color32[])colors.Clone();for(int i=0;i<transparent.Length;i++)transparent[i].a=0;
            mesh.colors32=transparent;
            CollectionAssert.AreEqual(background,Pixels(camera),"Zero vertex alpha must expose the same board as a disabled surface.");
        }
        finally {mesh.colors32=colors;renderer.enabled=true;}
    }

    Camera PreviewCamera()=>(Camera)typeof(CharacterMotionPreview).GetField("camera",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(preview);
    void AssertFramed(MeshRenderer renderer)
    {
        var camera=PreviewCamera();var bounds=renderer.bounds;
        foreach(float x in new[]{bounds.min.x,bounds.max.x})foreach(float y in new[]{bounds.min.y,bounds.max.y})
        {
            var p=camera.WorldToViewportPoint(new Vector3(x,y,bounds.center.z));
            Assert.Greater(p.z,0);Assert.That(p.x,Is.InRange(.001f,.999f));Assert.That(p.y,Is.InRange(.001f,.999f));
        }
    }
    static Color32[] Pixels(Camera camera)
    {
        camera.Render();var target=camera.targetTexture;var previous=RenderTexture.active;
        var copy=new Texture2D(target.width,target.height,TextureFormat.RGBA32,false);
        try
        {
            RenderTexture.active=target;copy.ReadPixels(new Rect(0,0,target.width,target.height),0,0);copy.Apply();return copy.GetPixels32();
        }
        finally {RenderTexture.active=previous;Object.DestroyImmediate(copy);}
    }
}
#endif
