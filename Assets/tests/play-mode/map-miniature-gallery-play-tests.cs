using System;
using System.Collections;
using MonsterPouch.Gameplay.Profiles;
using Object = UnityEngine.Object;
using System.Linq;
using System.Reflection;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class MapMiniatureResourcePlayTests
{
    [UnityTest] public IEnumerator AllNineDestinationsUseTheirSuppliedMiniatureAndPreserveAspect()
    {
        var host=new GameObject("Miniature transition fixture");
        var transition=MapIrisTransition.Create(host.transform);
        try
        {
            foreach(var id in new[]{"classic","lounge","royal","naturalis","aquarion","geothar","volkanar","casino-night","aireola"})
            {
                var style=CardTableTheme.FromMapId(id);
                var art=CardTableTheme.NationArtwork(style);var sprite=CardTableTheme.MiniWorld(style);
                var updated=id=="naturalis"?MonsterPouch.Local.Updates.ContentUpdateClient.Naturalis:null;
                Assert.IsNotNull(sprite,id);Assert.AreSame(updated??art.Miniature,sprite);
                if(updated==null)Assert.AreEqual(id+"-miniature",sprite.name);
                Assert.AreNotSame(art.CombatPanorama.texture,sprite.texture);
                transition.Play(style,()=>{});
                var preview=transition.GetComponentsInChildren<Image>(true).Single(x=>x.name=="Destination mini-world");
                Assert.AreSame(sprite,preview.sprite,id);Assert.IsTrue(preview.preserveAspect);
                Assert.AreEqual(preview.rectTransform.localScale.x,preview.rectTransform.localScale.y);
                transition.Cancel();
            }
        }
        finally {Object.Destroy(host);}
        yield return null;
    }

    [Test] public void ExactMapIdentityAndDedicatedNaturalisUpdateNeverSubstituteAnotherMap()
    {
        var ids=System.Enum.GetValues(typeof(TableStyle)).Cast<TableStyle>().Select(CardTableTheme.MapId).ToArray();
        CollectionAssert.AreEquivalent(ids,MapMiniatureArtwork.MapIds);
        foreach(var invalid in new[]{"","Naturalis","unknown","all",null})Assert.IsNull(MapMiniatureArtwork.Get(invalid));
        var property=typeof(MonsterPouch.Local.Updates.ContentUpdateClient).GetProperty("Naturalis");var previous=property.GetValue(null);
        var texture=new Texture2D(2,2);var sprite=Sprite.Create(texture,new Rect(0,0,2,2),Vector2.one*.5f);
        var originals=ids.ToDictionary(id=>id,MapMiniatureArtwork.Get);
        try
        {
            property.SetValue(null,sprite);
            foreach(var id in ids)Assert.AreSame(id=="naturalis"?sprite:originals[id],MapMiniatureArtwork.Get(id),id);
        }
        finally{property.SetValue(null,previous);Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);}
    }
}

public sealed class MapMiniatureGalleryPlayTests
{
    EronyaMapTestAccount account;LocalGameUI ui;
    [UnitySetUp] public IEnumerator Load()
    {
        account=new EronyaMapTestAccount(0);yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+15;while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.AreEqual(0L,ui.AccountTrophies);
    }
    [UnityTearDown] public IEnumerator Restore(){if(ui!=null)ui.CloseModal();account?.Dispose();yield return null;}
    [UnityTest] public IEnumerator NineDioramasOpenDetailsWithoutEquippingAndLockedUseRemainsGuarded()
    {
        var initial=CardTableTheme.Current;ui.ShowMapSkins();yield return null;
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Button>().Any(b=>b.name=="styles-map-tab"||b.name=="styles-lobby-tab"||b.name.StartsWith("use-style-")));
        var content=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Map gallery content");
        Assert.AreEqual(9,content.GetComponentsInChildren<Image>().Count(i=>i.name.StartsWith("map-miniature-")));
        foreach(var id in MapMiniatureArtwork.MapIds)
        {
            var style=CardTableTheme.FromMapId(id);MapGalleryTestAccess.Choice(ui,style).onClick.Invoke();
            var detail=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Map detail "+id);
            var use=detail.GetComponentsInChildren<Button>().SingleOrDefault(b=>b.name=="use-style-"+style);
            Assert.AreEqual(initial,CardTableTheme.Current);Assert.AreEqual(initial,CardTableTheme.Lobby);
            var art=detail.GetComponentsInChildren<Image>().Single(i=>i.name=="Map detail miniature");Assert.AreSame(CardTableTheme.MiniWorld(style),art.sprite);
            if(GuestPremiumMaps.Known(id)&&!ui.CanSelectTrophyBoard(style))
            {
                Assert.IsNull(use,"An unowned paid map must not expose Use.");
                Assert.AreEqual(1,detail.GetComponentsInChildren<Button>().Count(b=>b.name=="buy-premium-map-"+id));
                Assert.AreEqual(initial,CardTableTheme.Current);Assert.AreEqual(initial,CardTableTheme.Lobby);
            }
            else
            {
                Assert.IsNotNull(use,id);Assert.AreEqual(ui.CanSelectTrophyBoard(style),use.interactable);
                if(!use.interactable){use.onClick.Invoke();yield return null;Assert.AreEqual(initial,CardTableTheme.Current);Assert.AreEqual(initial,CardTableTheme.Lobby);}
            }
            ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="Map detail shade").onClick.Invoke();yield return null;
            Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Any(r=>r.name=="Map detail shade"));
        }
        var columns=typeof(LocalGameUI).GetMethod("MapGalleryColumns",BindingFlags.NonPublic|BindingFlags.Static);
        Assert.AreEqual(3,columns.Invoke(null,new object[]{508f,320f/540f}));
    }
    [UnityTest] public IEnumerator ConfirmedChoicePersistsForBothMapAndLobbyAfterSceneReload()
    {
        // Own Classic through its real first-week receipt in the isolated QA account.
        var store=PremiumMapQaAccount.Store();var profile=store.Reload();
        for(int day=1;day<=7;day++)
            Assert.AreEqual(GuestFirstWeekStatus.Claimed,store.ClaimFirstWeek(profile.ProfileId,day,DateTime.UtcNow.Date.AddDays(day-8)).Status);
        Assert.IsTrue(store.Reload().OwnsFirstWeekPlayground);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();ui.Match.enabled=false;
        float until=Time.realtimeSinceStartup+15;while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsTrue(ui.CanSelectTrophyBoard(TableStyle.Default));
        ui.ShowMapSkins();yield return null;var before=CardTableTheme.Current;
        var use=MapGalleryTestAccess.Inspect(ui,TableStyle.Default);Assert.AreEqual(before,CardTableTheme.Current);use.onClick.Invoke();
        yield return new WaitForSecondsRealtime(MapIrisTransition.Duration+.2f);
        Assert.AreEqual(TableStyle.Default,CardTableTheme.Current);Assert.AreEqual(TableStyle.Default,CardTableTheme.Lobby);
        Assert.AreEqual("classic",PlayerPrefs.GetString(LocalAccountPreferences.Key(CardTableTheme.PreferenceKey)));
        Assert.AreEqual("classic",PlayerPrefs.GetString(LocalAccountPreferences.Key(CardTableTheme.LobbyPreferenceKey)));
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        Assert.AreEqual(TableStyle.Default,CardTableTheme.Current);Assert.AreEqual(TableStyle.Default,CardTableTheme.Lobby);
    }
    [Test] public void MigrationPrioritizesOldMapThenOldLobbyAndNormalizesBothCompatibleKeys()
    {
        var map=LocalAccountPreferences.Key(CardTableTheme.PreferenceKey);var lobby=LocalAccountPreferences.Key(CardTableTheme.LobbyPreferenceKey);
        PlayerPrefs.SetString(map,"classic");PlayerPrefs.SetString(lobby,"royal");CardTableTheme.MigrateSelection();
        Assert.AreEqual("classic",LobbyThemeSelection.Id);Assert.AreEqual("classic",PlayerPrefs.GetString(lobby));
        PlayerPrefs.DeleteKey(map);PlayerPrefs.SetString(lobby,"casino-night");CardTableTheme.MigrateSelection();
        Assert.AreEqual("casino-night",PlayerPrefs.GetString(map));Assert.AreEqual(TableStyle.CasinoNight,CardTableTheme.Current);
        PlayerPrefs.SetString(map,"unknown");PlayerPrefs.SetString(lobby,"unknown");CardTableTheme.MigrateSelection();Assert.AreEqual(TableStyle.Naturalis,CardTableTheme.Current);
    }
}