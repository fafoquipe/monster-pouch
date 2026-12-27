using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MonsterPouch.Local;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class UnifiedMapGalleryInteractionPlayTests
{
    EronyaMapTestAccount account;LocalGameUI ui;InteractionCaptureGameView view;
    [UnitySetUp] public IEnumerator Setup()
    {
        view=new InteractionCaptureGameView();account=new EronyaMapTestAccount(wins:50);PremiumMapQaAccount.BuyBothForArtworkTests();
        // All-nine selection tests require Classic's real day-seven receipt too.
        // Store() proves this is the disposable QA directory, never the player's account.
        var store=PremiumMapQaAccount.Store();var profile=store.Reload();
        for(int day=1;day<=7;day++)
            Assert.AreEqual(MonsterPouch.Gameplay.Profiles.GuestFirstWeekStatus.Claimed,
                store.ClaimFirstWeek(profile.ProfileId,day,DateTime.UtcNow.Date.AddDays(day-8)).Status);
        Assert.IsTrue(store.Reload().OwnsFirstWeekPlayground);yield return view.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.NotNull(ui);ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+20;while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.AreEqual(1500,ui.AccountTrophies);
    }
    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null)ui.CloseModal();account?.Dispose();view.RestoreSelection();yield return view.WaitForRestoration();
    }
    IEnumerator Tap(Component target)
    {
        var rect=(RectTransform)target.transform;Vector2 point=RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
        var data=new PointerEventData(EventSystem.current){position=point,button=PointerEventData.InputButton.Left};
        var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);Assert.IsNotEmpty(hits,target.name);
        var handler=ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject);Assert.AreSame(target.gameObject,handler,target.name);
        ExecuteEvents.Execute(handler,data,ExecuteEvents.pointerDownHandler);ExecuteEvents.Execute(handler,data,ExecuteEvents.pointerUpHandler);ExecuteEvents.Execute(handler,data,ExecuteEvents.pointerClickHandler);yield return null;
    }
    IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();view.RepaintForCapture();yield return null;string directory=Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if(string.IsNullOrEmpty(directory))directory=Path.Combine(Path.GetDirectoryName(Application.dataPath),"Logs","local-validation","map-gallery");
        Directory.CreateDirectory(directory);string path=Path.Combine(directory,name+".png");ScreenCapture.CaptureScreenshot(path);
        for(int i=0;i<45;i++){view.RepaintForCapture();yield return null;if(i>1&&File.Exists(path)&&new FileInfo(path).Length>64)break;}
        Assert.IsTrue(File.Exists(path)&&new FileInfo(path).Length>64,path);TestContext.WriteLine("Native unified map gallery capture: "+path);
    }
    [UnityTest] public IEnumerator AllNineRealDioramasRequireDetailsAndConfirmationAndPersistOneSelection()
    {
        foreach(string id in MapMiniatureArtwork.MapIds)
        {
            var style=CardTableTheme.FromMapId(id);var before=CardTableTheme.Current;ui.ShowMapSkins();yield return null;
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name.StartsWith("use-style-")||b.name=="styles-lobby-tab"||b.name=="styles-map-tab"));
            Assert.IsTrue(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>t.text==(GameText.Spanish?"MAPAS":"MAPS")));
            var scroll=ui.CanvasRoot.GetComponentsInChildren<ScrollRect>().Single(s=>s.name=="Map gallery viewport");
            var choice=MapGalleryTestAccess.Choice(ui,style);var rect=(RectTransform)choice.transform;
            scroll.StopMovement();scroll.content.anchoredPosition=new Vector2(0,Mathf.Clamp(-rect.anchoredPosition.y,0,Mathf.Max(0,scroll.content.rect.height-scroll.viewport.rect.height)));
            yield return null;Canvas.ForceUpdateCanvases();
            yield return Tap(choice);Assert.AreEqual(before,CardTableTheme.Current);Assert.AreEqual(before,CardTableTheme.Lobby);
            var detail=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Map detail "+id);
            var image=detail.GetComponentsInChildren<Image>().Single(i=>i.name=="Map detail miniature");Assert.AreSame(MapMiniatureArtwork.Get(id),image.sprite);Assert.IsTrue(image.preserveAspect);
            var use=detail.GetComponentsInChildren<Button>().Single(b=>b.name=="use-style-"+style);Assert.IsTrue(use.interactable);
            Assert.AreEqual(1,ui.CanvasRoot.GetComponentsInChildren<Button>().Count(b=>b.name.StartsWith("use-style-")));
            yield return Capture("detail-"+id+"-"+Screen.width+"x"+Screen.height);
            // The full-screen shade is the real outside-close target, away from the sheet.
            var shade=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Map detail shade");
            var shadeRect=(RectTransform)shade.transform;Vector2 outside=RectTransformUtility.WorldToScreenPoint(null,shadeRect.TransformPoint(new Vector2(shadeRect.rect.xMin+12,shadeRect.rect.yMax-12)));
            var data=new PointerEventData(EventSystem.current){position=outside};var hits=new List<RaycastResult>();EventSystem.current.RaycastAll(data,hits);Assert.IsNotEmpty(hits);
            var outsideTarget=hits[0].gameObject;
            // The outside dismissal surface consumes pointer-down until release.
            ExecuteEvents.ExecuteHierarchy(outsideTarget,data,ExecuteEvents.pointerDownHandler);
            yield return null;
            ExecuteEvents.ExecuteHierarchy(outsideTarget,data,ExecuteEvents.pointerUpHandler);
            ExecuteEvents.ExecuteHierarchy(outsideTarget,data,ExecuteEvents.pointerClickHandler);yield return null;
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(t=>t.name=="Map detail "+id));Assert.AreEqual(before,CardTableTheme.Current);
            yield return Tap(choice);use=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="use-style-"+style);yield return Tap(use);
            float until=Time.realtimeSinceStartup+MapIrisTransition.Duration+3;while(ui.MapTransitionActive&&Time.realtimeSinceStartup<until)yield return null;
            Assert.IsFalse(ui.MapTransitionActive);Assert.AreEqual(style,CardTableTheme.Current);Assert.AreEqual(style,CardTableTheme.Lobby);
            Assert.AreEqual(id,LobbyThemeSelection.Id);
            Assert.AreEqual(id,PlayerPrefs.GetString(LocalAccountPreferences.Key(CardTableTheme.PreferenceKey)));
            Assert.AreEqual(id,PlayerPrefs.GetString(LocalAccountPreferences.Key(CardTableTheme.LobbyPreferenceKey)));
        }
        ui.ShowMapSkins();yield return null;yield return Capture("gallery-nine-"+Screen.width+"x"+Screen.height);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        Assert.AreEqual(TableStyle.Aireola,CardTableTheme.Current);Assert.AreEqual(TableStyle.Aireola,CardTableTheme.Lobby);
    }
    [UnityTest] public IEnumerator CasinoVariantsShareCabinetAndSupportsWhileKeepingTheirOwnAmbientArtwork()
    {
        Dictionary<string,Sprite> day=null;Sprite dayBackground=null;
        foreach(var style in new[]{TableStyle.GrandCasaHotel,TableStyle.CasinoNight})
        {
            ui.SelectTableSkin(style);float until=Time.realtimeSinceStartup+MapIrisTransition.Duration+3;
            while(ui.MapTransitionActive&&Time.realtimeSinceStartup<until)yield return null;
            ui.CloseModal();ui.OpenDecks();yield return new WaitForSecondsRealtime(.4f);
            var parts=ui.CanvasRoot.GetComponentsInChildren<Image>().Where(i=>i.name.StartsWith("Cabinet ")||i.name.Contains("wooden pedestal")).ToDictionary(i=>i.name,i=>i.sprite);
            Assert.IsNotEmpty(parts);Assert.IsTrue(parts.ContainsKey("Cabinet left post"));
            var background=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Painted lobby artwork").sprite;
            Assert.AreSame(LobbyArtwork.Find(CardTableTheme.MapId(style)).Background,background);
            Assert.AreEqual(style==TableStyle.GrandCasaHotel?1:0,ui.CanvasRoot.GetComponentsInChildren<LobbyCabinetCrest>().Length,
                "Infinite Temple removes only the hotel sign; Casino keeps its sign.");
            var roofs=ui.CanvasRoot.GetComponentsInChildren<Image>().Where(i=>i.name=="Infinite Temple roof header").ToArray();
            Assert.AreEqual(style==TableStyle.CasinoNight?1:0,roofs.Length);
            if(style==TableStyle.CasinoNight) {
                Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Text>().Any(t=>t.name=="Hotel name"||t.name=="Hotel caption"));
                Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/Lobby/infinite-temple-roof-v1"),roofs[0].sprite);
                Assert.IsTrue(roofs[0].preserveAspect);Assert.IsFalse(roofs[0].raycastTarget);
            }
            if(day==null){day=parts;dayBackground=background;}
            else
            {
                CollectionAssert.AreEquivalent(day.Keys,parts.Keys);
                foreach(var part in day)Assert.AreSame(part.Value,parts[part.Key],part.Key+" must keep the same casino cabinet/support artwork");
                Assert.AreNotSame(dayBackground,background,"Day/night ambience remains independent of shared furniture");
            }
            yield return Capture("casino-shared-cabinet-"+CardTableTheme.MapId(style));
        }
    }
    [UnityTest] public IEnumerator RealSceneStartupMigratesOldSelectionsWithPriorityForTheMap()
    {
        foreach(var legacy in new[]{("classic","royal","classic"),("unknown","lounge","lounge")})
        {
            PlayerPrefs.SetString(LocalAccountPreferences.Key(CardTableTheme.PreferenceKey),legacy.Item1);
            PlayerPrefs.SetString(LocalAccountPreferences.Key(CardTableTheme.LobbyPreferenceKey),legacy.Item2);PlayerPrefs.Save();
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
            float until=Time.realtimeSinceStartup+20;while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
            Assert.AreEqual(legacy.Item3,CardTableTheme.MapId(CardTableTheme.Current));Assert.AreEqual(legacy.Item3,LobbyThemeSelection.Id);
            Assert.AreEqual(legacy.Item3,PlayerPrefs.GetString(LocalAccountPreferences.Key(CardTableTheme.PreferenceKey)));
            Assert.AreEqual(legacy.Item3,PlayerPrefs.GetString(LocalAccountPreferences.Key(CardTableTheme.LobbyPreferenceKey)));
            ui.OpenHome();yield return null;
            Assert.AreSame(LobbyArtwork.Find(legacy.Item3).Background,ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Painted lobby artwork").sprite);
        }
    }
}
