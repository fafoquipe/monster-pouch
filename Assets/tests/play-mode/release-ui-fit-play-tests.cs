using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Isolated real Unity text/layout checks. No LocalGameUI.Awake, scene, account,
// receipt, service or purchase is started. Run by jefatura, not the staging worker.
public sealed class ReleaseUiFitPlayTests
{
    const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic;
    const BindingFlags Static=BindingFlags.Static|BindingFlags.NonPublic;
    GameObject driver,canvasObject;
    LocalGameUI ui;
    RectTransform page;
    Font font;

    [SetUp] public void Setup()
    {
        font=Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold");Assert.IsNotNull(font);
        driver=new GameObject("UI fit inactive driver");driver.SetActive(false);
        ui=driver.AddComponent<LocalGameUI>();
        typeof(LocalGameUI).GetField("font",Instance).SetValue(ui,font);
        typeof(LocalGameUI).GetField("headingFont",Instance).SetValue(ui,font);
        canvasObject=new GameObject("UI fit canvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler));
        canvasObject.GetComponent<Canvas>().renderMode=RenderMode.ScreenSpaceOverlay;
        page=new GameObject("UI fit page",typeof(RectTransform)).GetComponent<RectTransform>();
        page.SetParent(canvasObject.transform,false);LocalGameUI.SetRect(page,new Rect(0,0,540,960));
        typeof(LocalGameUI).GetField("page",Instance).SetValue(ui,page);
    }
    [TearDown] public void Cleanup(){Object.DestroyImmediate(canvasObject);Object.DestroyImmediate(driver);}
    object Call(string name,params object[] args)=>typeof(LocalGameUI).GetMethod(name,Instance).Invoke(ui,args);
    static object CallStatic(string name,params object[] args)=>typeof(LocalGameUI).GetMethod(name,Static).Invoke(null,args);
    void Clear(){for(int i=page.childCount-1;i>=0;i--)Object.DestroyImmediate(page.GetChild(i).gameObject);}

    [TestCase(320,568)] [TestCase(320,720)] [TestCase(393,852)] [TestCase(1080,2400)] [TestCase(1280,720)]
    public void ResourceValuesAreCompleteAndDoNotOverlapTheirIconOrPlus(int width,int height)
    {
        PortraitViewport.Fit(new Vector2(width,height),new Rect(0,24,width,height-48),out float scale);
        canvasObject.GetComponent<CanvasScaler>().uiScaleMode=CanvasScaler.ScaleMode.ConstantPixelSize;
        canvasObject.GetComponent<CanvasScaler>().scaleFactor=scale;
        foreach(long? value in new long?[]{null,0,18140,999999,999999999999,long.MaxValue})
        {
            Clear();Call("LobbyResource","Earthkens","earthken",value,new Rect(12,10,168,76));
            Canvas.ForceUpdateCanvases();
            var plate=(RectTransform)page.GetChild(0);
            var number=plate.GetComponentsInChildren<Text>().Single(t=>t.name=="Lobby amount Earthkens");
            Assert.AreEqual(value.HasValue?LobbyAccountSummary.Number(value):"—",number.text);
            AssertComplete(number,18);
            foreach(var graphic in plate.GetComponentsInChildren<Graphic>())AssertInside(plate,graphic.rectTransform);
            foreach(var other in plate.GetComponentsInChildren<Graphic>().Where(g=>g!=number&&g.name!="Slim button face"&&g.transform!=plate))
                Assert.IsFalse(Bounds(number.rectTransform).Overlaps(Bounds(other.rectTransform)),other.name+" must not overlap the amount");
            Assert.IsNotNull(plate.GetComponent<Button>());
        }
    }

    [Test] public void TrophyKeepsEveryDigitAtTheReadableMinimum()
    {
        var plate=new GameObject("Trophy plate",typeof(RectTransform)).GetComponent<RectTransform>();
        plate.SetParent(page,false);LocalGameUI.SetRect(plate,new Rect(100,94,210,88));
        CallStatic("DrawLobbyPlayerHeader",plate,font,"Alexandra Montenegro",long.MaxValue,null);
        Canvas.ForceUpdateCanvases();
        var number=plate.GetComponentsInChildren<Text>().Single(t=>t.name=="Lobby trophy amount");
        Assert.AreEqual(LobbyAccountSummary.Number(long.MaxValue),number.text);AssertComplete(number,16);
        foreach(var graphic in plate.GetComponentsInChildren<Graphic>())AssertInside(plate,graphic.rectTransform);
    }

    [Test] public void WideShopPricesAndCombinedConfirmationKeepFullInt64Values()
    {
        foreach(var currency in new[]{PermanentCurrency.Earthcoins,PermanentCurrency.Suncoins,PermanentCurrency.Saturncoins})
        {
            Clear();Call("ShopCurrencyAmount",page,currency,long.MaxValue,new Rect(12,272,468,32),Color.white);
            Canvas.ForceUpdateCanvases();
            var number=page.GetComponentsInChildren<Text>().Single();
            Assert.AreEqual(long.MaxValue.ToString(System.Globalization.CultureInfo.InvariantCulture),number.text);
            AssertComplete(number,18);
            foreach(var graphic in page.GetComponentsInChildren<Graphic>())AssertInside(page,graphic.rectTransform);
        }
        Clear();
        var offer=new GuestShopOffer{Kind=GuestShopOfferKind.FactionMachine,EarthCost=long.MaxValue,SunCost=long.MaxValue};
        Assert.IsTrue((bool)Call("ShopNeedsTallCombinedPrice",offer));
        var buy=new GameObject("Combined confirmation",typeof(RectTransform)).GetComponent<RectTransform>();
        buy.SetParent(page,false);LocalGameUI.SetRect(buy,new Rect(24,550,444,140));
        Call("ShopSoftPrice",buy,offer,new Rect(12,46,420,84),Color.white);Canvas.ForceUpdateCanvases();
        foreach(var number in buy.GetComponentsInChildren<Text>().Where(t=>t.text!="+"))AssertComplete(number,18);
        foreach(var graphic in buy.GetComponentsInChildren<Graphic>())AssertInside(buy,graphic.rectTransform);
        var amounts=buy.GetComponentsInChildren<Text>().Where(t=>t.text!="+").ToArray();
        Assert.AreEqual(2,amounts.Length);Assert.IsFalse(Bounds(amounts[0].rectTransform).Overlaps(Bounds(amounts[1].rectTransform)));
    }

    [Test] public void CaseCardsRequestOneColumnBeforeTheSmallPriceWouldClip()
    {
        var offer=new GuestShopOffer{Kind=GuestShopOfferKind.FactionCase,EarthCost=100,SunCost=50,SaturnCost=3};
        Assert.IsFalse((bool)Call("ShopNeedsWideCard",offer));
        offer.SunCost=long.MaxValue;Assert.IsTrue((bool)Call("ShopNeedsWideCard",offer));
        offer.Kind=GuestShopOfferKind.ResourcePack;offer.SaturnCost=long.MaxValue;
        Assert.IsTrue((bool)Call("ShopNeedsWideCard",offer));
    }

    [TestCase("MÁQUINAS")] [TestCase("ESTUCHES")] [TestCase("RECURSOS")]
    [TestCase("MACHINES")] [TestCase("CASES")] [TestCase("RESOURCES")]
    public void SpanishAndEnglishTabsRemainReadable(string caption)
    {
        var go=new GameObject("Tab caption",typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));
        go.transform.SetParent(page,false);var text=go.GetComponent<Text>();text.font=font;text.text=caption;text.raycastTarget=false;
        LocalGameUI.SetRect(text.rectTransform,new Rect(4,4,152,40));
        CallStatic("FitLobbyAmount",text,18,18);Canvas.ForceUpdateCanvases();AssertComplete(text,18);
    }

    [TestCase("classic")] [TestCase("royal")] [TestCase("casino-night")] [TestCase("unknown-access-rule")]
    public void EveryUnavailableMapGetsOnlyOneSilverLockAndAvailableMapsGetNone(string id)
    {
        foreach(bool available in new[]{false,true})
        {
            Clear();var card=new GameObject("Map card",typeof(RectTransform)).GetComponent<RectTransform>();
            card.SetParent(page,false);LocalGameUI.SetRect(card,new Rect(0,0,161.333f,227.333f));
            Call("DrawMapGalleryLock",card,id,available,card.rect.width);
            var locks=card.GetComponentsInChildren<MapGallerySilverLock>();
            Assert.AreEqual(available?0:1,locks.Length);
            Assert.IsEmpty(card.GetComponentsInChildren<Text>(),"A lock must not append LOCKED/BLOQUEADO in either language.");
            if(available)continue;
            Assert.IsFalse(locks[0].raycastTarget);Assert.IsNotNull(locks[0].GetComponent<CanvasRenderer>());AssertInside(card,locks[0].rectTransform);
            using(var mesh=new VertexHelper())
            {
                typeof(MapGallerySilverLock).GetMethod("OnPopulateMesh",Instance,null,new[]{typeof(VertexHelper)},null).Invoke(locks[0],new object[]{mesh});
                Assert.Greater(mesh.currentVertCount,0);
                var vertex=new UIVertex();bool foundSilver=false;
                for(int i=0;i<mesh.currentVertCount;i++)
                {
                    mesh.PopulateUIVertex(ref vertex,i);
                    Assert.LessOrEqual(Mathf.Abs(vertex.color.r-vertex.color.g),20,"No red/gold lock surface.");
                    Assert.LessOrEqual(Mathf.Abs(vertex.color.g-vertex.color.b),20,"Silver shackle and body.");
                    foundSilver|=vertex.color.Equals(new Color32(194,204,215,255));
                }
                Assert.IsTrue(foundSilver);
            }
        }
    }

    [TestCase("PARQUE DE JUEGOS")] [TestCase("PLAYGROUND")] [TestCase("CASINO")]
    [TestCase("CAMPO REAL")] [TestCase("ROYAL COURT")] [TestCase("NATURALIS")]
    [TestCase("AQUARION")] [TestCase("GEOTHAR")] [TestCase("VOLKANAR")]
    [TestCase("TEMPLO INFINITO")] [TestCase("INFINITE TEMPLE")] [TestCase("AIREOLA")]
    public void EveryMapNameFitsTwoLinesWithTheActualHeadingFont(string caption)
    {
        var go=new GameObject("Map name",typeof(RectTransform),typeof(CanvasRenderer),typeof(Text));
        go.transform.SetParent(page,false);var text=go.GetComponent<Text>();
        text.font=Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular");Assert.IsNotNull(text.font);
        text.text=caption;text.raycastTarget=false;
        LocalGameUI.SetRect(text.rectTransform,new Rect(8,165.333f,145.333f,56));
        CallStatic("FitLobbyAmount",text,22,18);Canvas.ForceUpdateCanvases();AssertComplete(text,18);
        Assert.LessOrEqual(text.cachedTextGenerator.lineCount,2,caption);
    }

    static void AssertComplete(Text text,int minimum)
    {
        var settings=text.GetGenerationSettings(text.rectTransform.rect.size);
        // Populate explicitly: these fixtures run without waiting for a scene frame.
        text.cachedTextGenerator.Populate(text.text,settings);
        Assert.GreaterOrEqual(text.cachedTextGenerator.characterCountVisible,text.text.Length,text.name+": "+text.text);
        Assert.GreaterOrEqual(text.cachedTextGenerator.fontSizeUsedForBestFit,Mathf.FloorToInt(minimum*text.pixelsPerUnit),text.name);
        Assert.IsFalse(text.raycastTarget);Assert.IsFalse(text.supportRichText);
        Assert.AreEqual(VerticalWrapMode.Truncate,text.verticalOverflow);
    }
    static Rect Bounds(RectTransform rect)
    {
        var corners=new Vector3[4];rect.GetWorldCorners(corners);
        return Rect.MinMaxRect(corners[0].x,corners[0].y,corners[2].x,corners[2].y);
    }
    static void AssertInside(RectTransform outer,RectTransform inner)
    {
        var a=Bounds(outer);var b=Bounds(inner);
        Assert.GreaterOrEqual(b.xMin,a.xMin-.1f,inner.name);Assert.LessOrEqual(b.xMax,a.xMax+.1f,inner.name);
        Assert.GreaterOrEqual(b.yMin,a.yMin-.1f,inner.name);Assert.LessOrEqual(b.yMax,a.yMax+.1f,inner.name);
    }
}
