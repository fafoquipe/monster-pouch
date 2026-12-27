using System;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Native acceptance for jefatura. This worker does not launch Unity or compile.
// No scene/account/service/profile is opened and LocalGameUI.Awake stays disabled.
public sealed class ContinuousUiOptimizationPlayTests
{
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic;
    const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic;
    GameObject driver,canvasObject;

    [TearDown] public void Cleanup()
    {
        if(canvasObject!=null)Object.DestroyImmediate(canvasObject);
        if(driver!=null)Object.DestroyImmediate(driver);
    }
    static bool OriginalFits(Font font,string text,float width,int size)
    {
        // Independent copy of the original policy. In particular, do not ask the
        // new single-use wrapper for the expected result (it shares the new helper).
        var settings=new TextGenerationSettings{font=font,fontSize=size,fontStyle=FontStyle.Normal,
            scaleFactor=1,lineSpacing=1,richText=false,horizontalOverflow=HorizontalWrapMode.Overflow,
            verticalOverflow=VerticalWrapMode.Overflow,generationExtents=new Vector2(10000,10000)};
        using(var generator=new TextGenerator())return generator.GetPreferredWidth(text,settings)<=width-2;
    }
    [Test] public void SharedMeasurerDoesNotReuseMetricsAcrossTextsFontsOrWidths()
    {
        var measured=typeof(LocalGameUI).GetMethod("LobbyMeasuredLineFits",Static);
        Assert.IsNotNull(measured);
        var fonts=new[]{Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold"),
            Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular")};
        string[] strings={"—","0","5","100","18140","999999999999",long.MaxValue.ToString(),
            LobbyAccountSummary.Number(long.MaxValue),"MÁQUINAS","MACHINES","ESTUCHES","CASES","RECURSOS","RESOURCES"};
        using(var generator=new TextGenerator())
        {
            // Alternate long/short text, font and geometry throughout one lifetime.
            for(int pass=0;pass<2;pass++)foreach(string text in strings)
            foreach(var font in fonts)foreach(int size in new[]{18,20,24})
            foreach(float width in new[]{55f,65f,86f,106f,113f})
            {
                Assert.IsNotNull(font);
                bool actual=(bool)measured.Invoke(null,new object[]{generator,font,text,width,size});
                Assert.AreEqual(OriginalFits(font,text,width,size),actual,text+" / "+font.name+" / "+width+" / "+size);
            }
        }
    }
    [Test] public void SharedShopMeasurerKeepsAllCardWidthDecisions()
    {
        driver=new GameObject("Optimization inactive driver");driver.SetActive(false);
        var ui=driver.AddComponent<LocalGameUI>();
        var font=Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold");Assert.IsNotNull(font);
        typeof(LocalGameUI).GetField("font",Hidden).SetValue(ui,font);
        var measured=typeof(LocalGameUI).GetMethod("ShopNeedsWideCardMeasured",Hidden);
        Assert.IsNotNull(measured);
        using(var generator=new TextGenerator())
        foreach(var kind in new[]{GuestShopOfferKind.FactionMachine,GuestShopOfferKind.FactionCase,GuestShopOfferKind.ResourcePack})
        foreach(long earth in new[]{0L,100L,long.MaxValue})
        foreach(long sun in new[]{0L,50L,long.MaxValue})
        foreach(long saturn in new[]{0L,5L,long.MaxValue})
        {
            var offer=new GuestShopOffer{Kind=kind,EarthCost=earth,SunCost=sun,SaturnCost=saturn};
            bool expected=kind!=GuestShopOfferKind.FactionMachine&&
                (!OriginalFits(font,saturn.ToString(System.Globalization.CultureInfo.InvariantCulture),113,18)||
                 kind==GuestShopOfferKind.FactionCase&&
                 (!OriginalFits(font,earth.ToString(System.Globalization.CultureInfo.InvariantCulture),65,18)||
                  !OriginalFits(font,sun.ToString(System.Globalization.CultureInfo.InvariantCulture),55,18)));
            Assert.AreEqual(expected,(bool)measured.Invoke(ui,new object[]{offer,generator}),kind+" / "+earth+" / "+sun+" / "+saturn);
        }
    }
    RectTransform CanvasParent()
    {
        canvasObject=new GameObject("Optimization native canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        canvasObject.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        canvasObject.GetComponent<CanvasScaler>().uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;
        var parent=new GameObject("Map backdrop parent",typeof(RectTransform)).GetComponent<RectTransform>();
        parent.SetParent(canvasObject.transform,false);LocalGameUI.SetRect(parent,new Rect(0,0,540,960));
        return parent;
    }
    static void CheckBackdrop(MapGalleryBackdrop backdrop)
    {
        var rect=(RectTransform)backdrop.transform;var parent=(RectTransform)rect.parent;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,Vector2.zero,null,out var lower);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,new Vector2(Screen.width,Screen.height),null,out var upper);
        var bounds=new Rect(lower.x-parent.rect.xMin,parent.rect.yMax-upper.y,upper.x-lower.x,upper.y-lower.y);
        typeof(MapGalleryBackdrop).GetMethod("LateUpdate",Hidden).Invoke(backdrop,null);
        Assert.AreEqual(new Vector2(0,1),rect.anchorMin);Assert.AreEqual(new Vector2(0,1),rect.anchorMax);
        Assert.AreEqual(new Vector2(0,1),rect.pivot);
        Assert.AreEqual(new Vector2(bounds.x,-bounds.y),rect.anchoredPosition);
        Assert.AreEqual(bounds.size,rect.sizeDelta);
    }
    [Test] public void BackdropMatchesOriginalAcrossSwipesScaleBoundsReparentAndReenable()
    {
        var parent=CanvasParent();
        var rect=new GameObject("Map gallery surface",typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent,false);var backdrop=rect.gameObject.AddComponent<MapGalleryBackdrop>();
        Canvas.ForceUpdateCanvases();CheckBackdrop(backdrop);
        // Stable frames must retain the same full-screen geometry.
        for(int frame=0;frame<12;frame++)CheckBackdrop(backdrop);
        foreach(float offset in new[]{-180f,-320f,0f,180f,320f,0f})
        {parent.anchoredPosition=new Vector2(offset,24);CheckBackdrop(backdrop);}
        parent.sizeDelta=new Vector2(620,980);CheckBackdrop(backdrop);
        parent.pivot=new Vector2(.5f,.5f);CheckBackdrop(backdrop);
        parent.localScale=new Vector3(.7f,1.2f,1);CheckBackdrop(backdrop);
        parent.localRotation=Quaternion.Euler(0,0,3);CheckBackdrop(backdrop);
        canvasObject.GetComponent<CanvasScaler>().scaleFactor=1.35f;
        canvasObject.GetComponent<Canvas>().scaleFactor=1.35f;
        Canvas.ForceUpdateCanvases();CheckBackdrop(backdrop);
        var replacement=new GameObject("Replacement parent",typeof(RectTransform)).GetComponent<RectTransform>();
        replacement.SetParent(canvasObject.transform,false);LocalGameUI.SetRect(replacement,new Rect(20,32,540,960));
        rect.SetParent(replacement,false);CheckBackdrop(backdrop);
        rect.gameObject.SetActive(false);LocalGameUI.SetRect(rect,new Rect(1,2,3,4));
        rect.gameObject.SetActive(true);CheckBackdrop(backdrop);
        // Other consumers own hasChanged too. The cache must never clear it.
        replacement.hasChanged=true;CheckBackdrop(backdrop);Assert.IsTrue(replacement.hasChanged);
    }
    [Test] public void DetachedBackdropRecoversAfterAttachingAgain()
    {
        var parent=CanvasParent();
        var rect=new GameObject("Detached map backdrop",typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent,false);var backdrop=rect.gameObject.AddComponent<MapGalleryBackdrop>();CheckBackdrop(backdrop);
        try
        {
            rect.SetParent(null,false);
            typeof(MapGalleryBackdrop).GetMethod("LateUpdate",Hidden).Invoke(backdrop,null);
            rect.SetParent(parent,false);CheckBackdrop(backdrop);
        }
        finally{Object.DestroyImmediate(rect.gameObject);}
    }
}
