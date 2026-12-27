using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Reuses the real scene, isolated profile/deck stores and cleanup of this fixture.
public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest] public IEnumerator DeliveredPortraitsKeepNativeHeaderAndMiniSelectorColorAndAspectWithArtContactSheet()
    {
        var characters=Resources.LoadAll<CharacterDefinition>("MonsterPouch/Characters").OrderBy(c=>c.Id).ToArray();
        Assert.AreEqual(45,characters.Length);
        var show=typeof(LocalGameUI).GetMethod("ShowAbilityCard",BindingFlags.Instance|BindingFlags.NonPublic);
        var draw=typeof(LocalGameUI).GetMethod("DrawDeckPortrait",BindingFlags.Instance|BindingFlags.NonPublic);
        var library=(DeckLibrary)typeof(LocalGameUI).GetField("decks",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
        var original=library.Decks[0].Monster;
        var tray=new GameObject("Art check native deck portraits",typeof(RectTransform));
        tray.transform.SetParent(ui.CanvasRoot,false);
        LocalGameUI.SetRect((RectTransform)tray.transform,new Rect(83,459,374,67));
        var sheet=new Texture2D(768,784,TextureFormat.RGBA32,false);
        var rows=new List<string>{"kind,id,x,y,width,height (origin bottom-left); effect pair: library left, HUD right"};
        try
        {
            // A neutral opaque background makes alpha/white-contour mistakes visible.
            sheet.SetPixels32(Enumerable.Repeat(new Color32(224,226,229,255),sheet.width*sheet.height).ToArray());
            for(int i=0;i<characters.Length;i++)
            {
                string id=characters[i].Id,path="MonsterPouch/UI/CombatPortraits/"+id;
                var sprite=Resources.Load<Sprite>(path);Assert.NotNull(sprite,path);
                Assert.AreSame(sprite,CharacterCombatPortraits.Get(id),id+" stable portrait resolver");
                Assert.Greater(sprite.rect.width,16);Assert.Greater(sprite.rect.height,16);
                // This is the actual existing inspection header, not a recreated Image.
                show.Invoke(ui,new object[]{new OwnedUnit(ui.Match.Config.Get(id)),true,false,-2,null});
                Canvas.ForceUpdateCanvases();
                var header=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Base ability");
                var image=header.GetComponentsInChildren<Image>().Single(v=>v.sprite==sprite);
                ArtCheckImage(image,sprite,new Vector2(60,60),id+" header");
                Assert.AreEqual(new Vector2(34,-34),image.rectTransform.anchoredPosition,id+" header center");
                int x=i%8*96,y=784-(i/8+1)*64;
                ArtCheckBlit(sheet,sprite,x,y,64,64,true);rows.Add("portrait,"+id+","+x+","+y+",64,64");
                ui.CloseModal();
                // Each hero exercises the native mini selector with a populated deck.
                if(characters[i].General!=null&&characters[i].General.IsMonster)
                {
                    library.Decks[0].Monster=id;
                    draw.Invoke(ui,new object[]{(RectTransform)tray.transform,0,-1});
                    var mini=tray.GetComponentsInChildren<Image>().Single(v=>v.name=="Hero portrait");
                    ArtCheckImage(mini,sprite,new Vector2(63,60),id+" mini selector");
                    Assert.AreEqual(new Vector2(0,0),mini.rectTransform.anchoredPosition);
                    Assert.NotNull(mini.transform.parent.GetComponent<RectMask2D>());
                    Object.DestroyImmediate(tray.transform.GetChild(0).gameObject);
                }
            }
            // Resolution/identity of these 56 pairs is asserted by RuleEffectArtworkTests;
            // this test only places both real versions side-by-side for visual acceptance.
            var effects=Enum.GetValues(typeof(RuleEffectId)).Cast<RuleEffectId>().ToArray();
            for(int i=0;i<effects.Length;i++)
            {
                int x=i%8*96,y=392-(i/8+1)*56;
                ArtCheckBlit(sheet,RuleEffectHudIcons.Get(effects[i]),x,y,48,48);
                ArtCheckBlit(sheet,RuleEffectHudIcons.Small(effects[i]),x+52,y+12,24,24);
                rows.Add("effect,"+effects[i]+","+x+","+y+",48/24,48/24");
            }
            sheet.Apply();
            string output=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","artcheck");
            Directory.CreateDirectory(output);
            File.WriteAllBytes(Path.Combine(output,"portraits-library-hud.png"),sheet.EncodeToPNG());
            File.WriteAllLines(Path.Combine(output,"portraits-library-hud.csv"),rows);
            TestContext.WriteLine("Art contact sheet: "+Path.Combine(output,"portraits-library-hud.png"));
        }
        finally
        {
            library.Decks[0].Monster=original;
            Object.DestroyImmediate(tray);Object.DestroyImmediate(sheet);
            ui.CloseModal();
        }
        yield return null;
    }

    static void ArtCheckImage(Image image,Sprite sprite,Vector2 size,string context)
    {
        Assert.AreSame(sprite,image.sprite,context);
        Assert.AreEqual(Color.white,image.color,context+" preserves authored colors");
        Assert.IsTrue(image.enabled,context);Assert.IsTrue(image.preserveAspect,context);
        Assert.IsFalse(image.raycastTarget,context+" must not intercept the button");
        Assert.AreEqual(size,image.rectTransform.rect.size,context+" control bounds");
        Assert.AreEqual(Vector3.one,image.rectTransform.localScale,context+" no anisotropic scaling");
    }

    // GPU readback works with non-readable imported textures, without touching importers.
    // Fit each sprite rectangle uniformly; do not expand the HUD crop or tint its colors.
    static void ArtCheckBlit(Texture2D target,Sprite sprite,int x,int y,int width,int height,bool requireColor=false)
    {
        Assert.NotNull(sprite,"Contact sheet source");
        var source=sprite.texture;
        var temporary=RenderTexture.GetTemporary(source.width,source.height,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
        var previous=RenderTexture.active;
        var read=new Texture2D(source.width,source.height,TextureFormat.RGBA32,false);
        try
        {
            Graphics.Blit(source,temporary);RenderTexture.active=temporary;
            read.ReadPixels(new Rect(0,0,source.width,source.height),0,0);read.Apply();
            var r=sprite.rect;float scale=Mathf.Min(width/r.width,height/r.height);
            int w=Mathf.Max(1,Mathf.RoundToInt(r.width*scale)),h=Mathf.Max(1,Mathf.RoundToInt(r.height*scale));
            int left=x+(width-w)/2,bottom=y+(height-h)/2,visible=0,colored=0;
            for(int py=0;py<h;py++)for(int px=0;px<w;px++)
            {
                var color=read.GetPixelBilinear((r.x+(px+.5f)*r.width/w)/source.width,(r.y+(py+.5f)*r.height/h)/source.height);
                if(color.a>.1f){visible++;if(Mathf.Max(color.r,color.g,color.b)-Mathf.Min(color.r,color.g,color.b)>.08f)colored++;}
                var background=target.GetPixel(left+px,bottom+py);
                target.SetPixel(left+px,bottom+py,Color.Lerp(background,new Color(color.r,color.g,color.b,1),color.a));
            }
            Assert.Greater(visible,4,sprite.name+" empty imported image");
            // Some effects are intentionally monochrome. Portraits must retain their colors.
            if(requireColor)Assert.Greater(colored,4,sprite.name+" lost portrait colors");
        }
        finally
        {
            RenderTexture.active=previous;RenderTexture.ReleaseTemporary(temporary);Object.DestroyImmediate(read);
        }
    }
}
