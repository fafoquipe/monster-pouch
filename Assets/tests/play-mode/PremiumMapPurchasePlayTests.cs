using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// All receipts and balances in these tests belong to disposable QA accounts.
internal static class PremiumMapQaAccount
{
    internal static LocalGuestProfileStore Store()
    {
        string path=(string)typeof(LocalGameUI).GetProperty("GuestProfileDirectoryOverride",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        string root=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"EronyaMapUiQa"))+Path.DirectorySeparatorChar;
        Assert.IsNotNull(path);
        Assert.IsTrue(Path.GetFullPath(path).StartsWith(root,StringComparison.OrdinalIgnoreCase),"Never seed a real account.");
        return new LocalGuestProfileStore(path);
    }
    internal static void SeedFortySaturn()
    {
        var store=Store();var profile=store.Reload();
        var history=Enumerable.Range(1,8).Select(i=>new GuestLegacyDailySaturn{
            Day="2026-11-"+i.ToString("D2"),TableId="small-daily-gift-v2",Amount=5}).ToArray();
        var migrate=typeof(LocalGuestProfileStore).GetMethod("ImportLegacyDailySaturn",BindingFlags.Instance|BindingFlags.NonPublic);
        Assert.NotNull(migrate);
        var result=(GuestVendingResult)migrate.Invoke(store,new object[]{profile.ProfileId,history});
        Assert.AreEqual(GuestVendingStatus.Committed,result.Status);
        Assert.AreEqual(40,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }
    internal static void BuyBothForArtworkTests()
    {
        SeedFortySaturn();var store=Store();
        foreach(string id in new[]{"lounge","casino-night"})
            Assert.AreEqual(GuestMapPurchaseStatus.Purchased,store.PurchasePremiumMap("art-fixture-"+id,id,PermanentCurrency.Saturncoins).Status);
        Assert.AreEqual(0,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }
}

public sealed class PremiumMapPurchasePlayTests
{
    static readonly TableStyle[] Premium={TableStyle.GrandCasaHotel,TableStyle.CasinoNight};
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    LocalGameUI ui;
    bool previousSpanish;

    IEnumerator Begin(int width,int height,bool funded)
    {
        previousSpanish=GameText.Spanish;GameText.SetLanguage(true);
        account=new EronyaMapTestAccount(wins:50);view=new InteractionCaptureGameView();
        if(funded)PremiumMapQaAccount.SeedFortySaturn();
        yield return view.Open(width,height);
        yield return LoadScene();
    }
    IEnumerator LoadScene()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null)ui.CloseModal();account?.Dispose();GameText.SetLanguage(previousSpanish);
        if(view!=null){view.RestoreSelection();yield return view.WaitForRestoration();}
    }
    IEnumerator Tap(Component target)
    {
        var rect=(RectTransform)target.transform;Canvas.ForceUpdateCanvases();
        Vector2 point=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
        var data=new PointerEventData(EventSystem.current){position=point,button=PointerEventData.InputButton.Left};
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);Assert.IsNotEmpty(hits,target.name);
        var handler=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);
        Assert.AreSame(target.gameObject,handler,target.name+" must receive the actual touch");
        ExecuteEvents.Execute(handler,data,ExecuteEvents.pointerDownHandler);
        ExecuteEvents.Execute(handler,data,ExecuteEvents.pointerUpHandler);
        ExecuteEvents.Execute(handler,data,ExecuteEvents.pointerClickHandler);yield return null;
    }
    IEnumerator OpenDetail(TableStyle style)
    {
        ui.ShowMapSkins();yield return null;
        var scroll=ui.CanvasRoot.GetComponentsInChildren<ScrollRect>().Single(s=>s.name=="Map gallery viewport");
        var choice=MapGalleryTestAccess.Choice(ui,style);var rect=(RectTransform)choice.transform;
        scroll.StopMovement();scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(-rect.anchoredPosition.y,0,Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height)));
        yield return null;yield return Tap(choice);
    }
    Button Buy(string id)=>ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="buy-premium-map-"+id);
    Text Requirement(string id)=>ui.CanvasRoot.GetComponentsInChildren<Text>().Single(t=>t.name=="map-requirement-"+id);
    void AssertIconPrice(string id)
    {
        Assert.AreEqual("EXCLUSIVO",Requirement(id).text);
        var button=Buy(id);var text=button.GetComponentsInChildren<Text>().Where(t=>!string.IsNullOrEmpty(t.text)).ToArray();
        Assert.AreEqual(1,text.Length);Assert.AreEqual("20",text[0].text);
        var icon=Resources.Load<Sprite>("MonsterPouch/UI/Lobby/Header/saturnken");Assert.NotNull(icon);
        Assert.AreEqual(1,button.GetComponentsInChildren<Image>().Count(i=>i.sprite==icon));
    }
    void AssertSilverLock(string id,bool present)
    {
        var matches=ui.CanvasRoot.GetComponentsInChildren<MapGallerySilverLock>().Where(x=>x.name=="Map silver lock "+id).ToArray();
        Assert.AreEqual(present?1:0,matches.Length,id);
        if(present)Assert.IsFalse(matches[0].raycastTarget);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>t.text=="LOCKED"||t.text=="BLOQUEADO"));
    }
    IEnumerator Capture(string label)
    {
        // ScreenCapture queues the next rendered frame itself. An Editor-only
        // WaitForEndOfFrame can freeze when Game view is not the selected tab.
        Canvas.ForceUpdateCanvases();view.RepaintForCapture();yield return null;
        string directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrEmpty(directory))directory=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","premium-maps");
        Directory.CreateDirectory(directory);string path=Path.Combine(directory,label+"-"+Screen.width+"x"+Screen.height+".png");
        ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<90;i++){view.RepaintForCapture();yield return null;if(i>1&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path)&&new FileInfo(path).Length>64,path);TestContext.WriteLine("Premium map native capture: "+path);
    }
    [UnityTest] public IEnumerator LockedMapsShowSilverLocksAndExclusiveTwentyPriceWithoutFunds()
    {
        yield return Begin(540,960,false);
        ui.OpenHome();yield return new WaitForSecondsRealtime(.5f);yield return Capture("lobby-metal-coins");
        ui.ShowMapSkins();yield return null;
        foreach(var style in Premium){Assert.IsFalse(ui.CanSelectTrophyBoard(style));AssertSilverLock(CardTableTheme.MapId(style),true);}
        yield return Capture("gallery-locked");
        var before=CardTableTheme.Current;
        foreach(var style in Premium)
        {
            string id=CardTableTheme.MapId(style);yield return OpenDetail(style);
            Assert.AreEqual(before,CardTableTheme.Current,"Preview cannot equip a locked map.");
            AssertIconPrice(id);
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name=="use-style-"+style&&b.interactable));
            yield return Capture("detail-locked-"+id);
            // Either an inactive purchase control or its explicit insufficient-balance notice is valid UX.
            var buy=Buy(id);if(buy.interactable)yield return Tap(buy);
            var saved=PremiumMapQaAccount.Store().Reload();
            Assert.IsFalse(saved.OwnsPremiumMap(id));Assert.AreEqual(0,saved.FreeBalance(PermanentCurrency.Saturncoins));
        }
        Assert.AreEqual(0,PremiumMapQaAccount.Store().Reload().FreeBalance(PermanentCurrency.Saturncoins));
    }
    [UnityTest] public IEnumerator TwoIndependentTwentyPurchasesUnlockAndPersistOnTallScreen()
    {
        yield return Begin(1080,2400,true);
        var store=PremiumMapQaAccount.Store();long expected=40;
        ui.ShowMapSkins();yield return null;yield return Capture("gallery-funded-locked");
        foreach(var style in Premium)
        {
            string id=CardTableTheme.MapId(style);var before=CardTableTheme.Current;
            yield return OpenDetail(style);Assert.IsTrue(Buy(id).interactable);AssertIconPrice(id);
            yield return Capture("detail-price-"+id);yield return Tap(Buy(id));
            expected-=20;var saved=store.Reload();
            Assert.IsTrue(saved.OwnsPremiumMap(id));Assert.AreEqual(expected,saved.FreeBalance(PermanentCurrency.Saturncoins));
            Assert.AreEqual(before,CardTableTheme.Current,"Buying must not silently equip.");
            if(id=="lounge"){Assert.IsFalse(saved.OwnsPremiumMap("casino-night"));Assert.IsFalse(ui.CanSelectTrophyBoard(TableStyle.CasinoNight));}
            ui.ShowMapSkins();yield return null;AssertSilverLock(id,false);
            yield return OpenDetail(style);
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name=="buy-premium-map-"+id));
            var use=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="use-style-"+style);
            Assert.IsTrue(use.interactable);yield return Capture("detail-owned-"+id);yield return Tap(use);
            float deadline=Time.realtimeSinceStartup+MapIrisTransition.Duration+5;
            while(ui.MapTransitionActive&&Time.realtimeSinceStartup<deadline)yield return null;
            Assert.AreEqual(style,CardTableTheme.Current);Assert.AreEqual(style,CardTableTheme.Lobby);
            if(style==TableStyle.CasinoNight) {
                ui.CloseModal();ui.OpenDecks();yield return new WaitForSecondsRealtime(.5f);yield return Capture("temple-roof");
            }
        }
        yield return LoadScene();ui.ShowMapSkins();yield return null;
        foreach(var style in Premium){Assert.IsTrue(ui.CanSelectTrophyBoard(style));AssertSilverLock(CardTableTheme.MapId(style),false);}
        Assert.AreEqual(0,store.Reload().FreeBalance(PermanentCurrency.Saturncoins));
        Assert.AreEqual(TableStyle.CasinoNight,CardTableTheme.Current);yield return Capture("gallery-purchased-reloaded");
    }
}
