using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class ProtectoraStoneVisualPlayTests
{
    [UnityTest] public IEnumerator ShieldRimAndEarthBurstResourcesAreAvailable()
    {
        var root=new GameObject("protectora-stone-visual");var effects=root.AddComponent<CombatStatusEffects>();
        Texture2D readable=null;RenderTexture image=null;var previous=RenderTexture.active;
        try
        {
            var method=typeof(CombatStatusEffects).GetMethod("SpriteFor",BindingFlags.Instance|BindingFlags.NonPublic);
            var sprite=(Sprite)method.Invoke(effects,new object[]{"stone-dome"});Assert.NotNull(sprite);
            image=RenderTexture.GetTemporary(64,64,0,RenderTextureFormat.ARGB32);
            Graphics.Blit(sprite.texture,image);RenderTexture.active=image;
            readable=new Texture2D(64,64,TextureFormat.RGBA32,false);readable.ReadPixels(new Rect(0,0,64,64),0,0);readable.Apply();
            var pixels=readable.GetPixels32();Assert.AreEqual(0,pixels[32*64+32].a,"The protected character remains visible through the center.");
            Assert.IsTrue(pixels.Any(p=>p.a>0),"The stone rim must contain visible pixels.");
            for(int i=8;i<=11;i++)Assert.NotNull(Resources.Load<Sprite>("MonsterPouch/Eronya/Geothar/la-minera/vfx/frame-"+i.ToString("00")));
            yield return null;
        }
        finally
        {
            RenderTexture.active=previous;if(image!=null)RenderTexture.ReleaseTemporary(image);
            if(readable!=null)Object.DestroyImmediate(readable);Object.DestroyImmediate(root);
        }
    }
}
