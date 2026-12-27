using System.IO;
using System.Linq;
using System.Security.Cryptography;
using MonsterPouch.Local;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class LoadingArtworkImportTests
{
    const string AssetPath="Assets/resources/MonsterPouch/UI/Branding/Fafo/eronya-loading-immersive-v4.png";

    [Test] public void EronyaLogoUsesTheOriginalTransparentPngAndPreservesEveryVisibleEdge()
    {
        const string path="Assets/resources/MonsterPouch/UI/Branding/eronya-logo.png";
        using(var hash=SHA256.Create())
            Assert.AreEqual("72B855F77F68AAA40484F748F241D9EB1950B2475D7D036F5F1C3A069754718E",
                string.Concat(hash.ComputeHash(File.ReadAllBytes(path)).Select(b=>b.ToString("X2"))));
        var logo=SuppliedBranding.Logo;
        Assert.IsNotNull(logo);Assert.AreSame(logo,SuppliedBranding.Logo);
        Assert.AreEqual(1536,logo.texture.width);Assert.AreEqual(1024,logo.texture.height);
        Assert.AreSame(AssetDatabase.LoadAssetAtPath<Texture2D>(path),logo.texture);
        var pixels=logo.texture.GetPixels32();var rect=logo.rect;
        Assert.Less(rect.height,800,"Transparent padding must not shrink the readable logo.");
        Assert.Greater(rect.width,1400,"Retain the leaves and flames at both sides.");
        Assert.IsTrue(pixels.Any(p=>p.a==0),"The logo must keep real transparency.");
        for(int y=0;y<logo.texture.height;y++)for(int x=0;x<logo.texture.width;x++)
            if(pixels[y*logo.texture.width+x].a>=4 && !rect.Contains(new Vector2(x,y)))
                Assert.Fail("Visible logo pixel was cropped at "+x+","+y);
        Assert.AreEqual(4,logo.vertices.Length);
    }

    [Test] public void IllustratedBattleAndPeacockKeepSmoothFullResolutionImports()
    {
        var artwork=Resources.Load<Sprite>(LoadingArtworkScreen.ResourcePath);
        Assert.IsNotNull(artwork);Assert.AreSame(AssetDatabase.LoadAssetAtPath<Sprite>(AssetPath),artwork);
        Assert.AreEqual(new Rect(0,0,1024,1536),artwork.rect);
        foreach(string path in new[]{AssetPath,"Assets/resources/MonsterPouch/UI/Branding/Fafo/fafo-peacock-outlined-atlas-v5.png","Assets/resources/MonsterPouch/UI/Branding/Fafo/eronya-logo-smooth-v1.png"})
        {
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);Assert.IsNotNull(importer);
            Assert.AreEqual(FilterMode.Bilinear,importer.filterMode);Assert.IsFalse(importer.mipmapEnabled);
            Assert.AreEqual(TextureImporterNPOTScale.None,importer.npotScale);Assert.GreaterOrEqual(importer.maxTextureSize,2048);
            Assert.IsFalse(importer.isReadable);Assert.IsFalse(importer.crunchedCompression);
            Assert.AreEqual(TextureImporterCompression.Uncompressed,importer.textureCompression);
        }
        var atlas=Resources.Load<Texture2D>(FafoStudioIntro.AtlasPath);
        Assert.IsNotNull(atlas);Assert.AreEqual(1774,atlas.width);Assert.AreEqual(887,atlas.height);
        var logo=Resources.Load<Sprite>(LoadingArtworkScreen.LogoResourcePath);
        Assert.IsNotNull(logo);Assert.AreEqual(new Rect(0,0,1817,866),logo.rect);
        var shader=Resources.Load<Shader>(FafoStudioIntro.ShaderPath);Assert.IsNotNull(shader);
        Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
        var tail=Resources.Load<Texture2D>(FafoStudioIntro.TailPath);
        Assert.IsNotNull(tail);Assert.AreSame(atlas,tail);
        var tailShader=Resources.Load<Shader>(FafoStudioIntro.TailShaderPath);
        Assert.IsNotNull(tailShader);Assert.IsFalse(ShaderUtil.ShaderHasError(tailShader));
    }

    [TestCase(320,568)] [TestCase(393,852)] [TestCase(1080,2400)] [TestCase(768,1024)]
    [TestCase(1536,2048)] [TestCase(1024,768)] [TestCase(1920,1080)] [TestCase(5120,1440)]
    public void BattleArtworkHasUniformCenteredScaleAndKeepsActorsVisible(float width,float height)
    {
        var source=new Vector2(1024,1536);var fit=LoadingArtworkScreen.CoverArtwork(new Vector2(width,height),source);
        Assert.That(fit.width/fit.height,Is.EqualTo(source.x/source.y).Within(.00001f));
        Assert.That(fit.center.x,Is.EqualTo(width*.5f).Within(.001f));Assert.That(fit.center.y,Is.EqualTo(height*.5f).Within(.001f));
        if(width<=height){Assert.LessOrEqual(fit.xMin,.001f);Assert.GreaterOrEqual(fit.xMax,width-.001f);Assert.LessOrEqual(fit.yMin,.001f);Assert.GreaterOrEqual(fit.yMax,height-.001f);}
        else {Assert.GreaterOrEqual(fit.xMin,-.001f);Assert.LessOrEqual(fit.xMax,width+.001f);Assert.GreaterOrEqual(fit.yMin,-.001f);Assert.LessOrEqual(fit.yMax,height+.001f);}
        foreach(var point in new[]{new Vector2(212,1536-704),new Vector2(700,1536-445),new Vector2(500,1536-1000),new Vector2(840,1536-990)})
        {
            var pixel=fit.position+point*(fit.width/source.x);
            Assert.That(pixel.x,Is.InRange(0,width));Assert.That(pixel.y,Is.InRange(0,height));
        }
    }
}
