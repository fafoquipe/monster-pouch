using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
public sealed class LobbyThemeSelectionPlayTests
{
    [UnityTest] public IEnumerator AllNineCleanScenesAreSharedAcrossMenusAndPedestalsRequireCharacters()
    {
        using(var account=new EronyaMapTestAccount(wins:50))
        {
            PrepareAllMapEntitlements();
            CardTableTheme.Select(TableStyle.GrandCasaHotel);
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();yield return WaitForLobbyReady(ui);
            foreach(string id in LobbyThemeIdentity.Ids)
            {
                ui.SelectLobbyStyle(id);
                float transitionDeadline=Time.realtimeSinceStartup+MapIrisTransition.Duration+3;
                while(ui.MapTransitionActive&&Time.realtimeSinceStartup<transitionDeadline)yield return null;
                Assert.IsFalse(ui.MapTransitionActive,id+" selection transition must finish");
                Assert.AreEqual(id,LobbyThemeSelection.Id);
                ui.CloseModal();ui.OpenHome();ui.RenderPage();
                yield return new WaitForSecondsRealtime(.4f);
                var background=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Painted lobby artwork");
                var expectedSize=background.rectTransform.sizeDelta;
                var expectedPosition=background.rectTransform.anchoredPosition;
                foreach(int tab in new[]{2,1,0,4,3})
                {
                    string previousPage=ui.MenuPage;
                    ui.CloseModal();ui.NavigateMenu(tab);yield return new WaitForSecondsRealtime(.4f);
                    AssertMenuRoute(ui,tab,previousPage);
                    if(ui.MenuPage=="shop")AssertShadedShopBackground(ui,id);
                    else
                    {
                        AssertSharedLobbyBackground(ui,id);
                        background=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Painted lobby artwork");
                        Assert.AreEqual(expectedSize,background.rectTransform.sizeDelta,id+" tab "+tab+" shared scenery size");
                        Assert.AreEqual(expectedPosition,background.rectTransform.anchoredPosition,id+" tab "+tab+" shared scenery position");
                    }
                    var images=ui.CanvasRoot.GetComponentsInChildren<Image>();
                    var pick=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().SingleOrDefault(r=>r.name=="Choose featured Monster");
                    var pedestal=images.SingleOrDefault(i=>i.name=="Home character pedestal");
                    bool hasHero=pick!=null&&pick.GetComponentInChildren<LobbyPersonality>()!=null;
                    Assert.AreEqual(hasHero,pedestal!=null,id+" tab "+tab);
                    if(pedestal!=null)
                    {
                        var art=LobbyArtwork.Find(id);Assert.AreSame(art.Pedestal,pedestal.sprite);
                        Assert.IsTrue(pedestal.preserveAspect);Assert.IsFalse(pedestal.raycastTarget);
                        var corners=new Vector3[4];pedestal.rectTransform.GetWorldCorners(corners);
                        var foot=Vector3.Lerp(corners[1],corners[2],art.PedestalFootAnchor.x);
                        foot.y=Mathf.Lerp(corners[1].y,corners[0].y,art.PedestalFootAnchor.y);
                        pick.GetWorldCorners(corners);
                        Assert.Less(Vector2.Distance(foot,(corners[0]+corners[3])*.5f),1f,id);
                    }
                    if(tab==1)
                    {
                        const BindingFlags fields=BindingFlags.Instance|BindingFlags.NonPublic;
                        string chosen=(string)typeof(LocalGameUI).GetField("chosen",fields).GetValue(ui);
                        var decks=(DeckLibrary)typeof(LocalGameUI).GetField("decks",fields).GetValue(ui);
                        foreach(var slot in ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Where(r=>r.name=="deck-monster"||r.name.StartsWith("deck-slot-")))
                        {
                            string name=slot.name=="deck-monster"?"Monster wooden pedestal":"Whelp wooden pedestal "+slot.name.Substring(10);
                            string expectedId=slot.name=="deck-monster"?chosen:decks.Current.Whelps[int.Parse(slot.name.Substring(10))];
                            bool occupied=!string.IsNullOrEmpty(expectedId);
                            var figure=slot.GetComponentInChildren<LobbyFrameGraphic>();
                            Assert.AreEqual(occupied,figure!=null,id+" "+slot.name+" current figure");
                            if(occupied){Assert.AreEqual(expectedId,figure.UnitId);Assert.IsNotNull(figure.CurrentSprite,expectedId);}
                            Assert.AreEqual(occupied,images.Any(i=>i.name==name),id+" "+name);
                        }
                    }
                    Assert.AreEqual(CardTableTheme.FromMapId(LobbyThemeSelection.Id),CardTableTheme.Current);
                }
            }
        }
    }

    [UnityTest] public IEnumerator AllNineConfirmedMapChoicesShowTheirMiniaturesDuringTheIrisAndKeepNormalLobbyBackgrounds()
    {
        using(var account=new EronyaMapTestAccount(wins:50))
        {
            PrepareAllMapEntitlements();
            CardTableTheme.Select(TableStyle.GrandCasaHotel);CardTableTheme.SelectLobby(TableStyle.Default);
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();
            yield return WaitForLobbyReady(ui);
            // Exercise the actual LOBBY buttons, starting with the route in the user's screenshot.
            foreach(var choice in new[]{TableStyle.CasinoNight,TableStyle.Default,TableStyle.GrandCasaHotel,
                TableStyle.CampoReal,TableStyle.Naturalis,TableStyle.Aquarion,TableStyle.Geothar,TableStyle.Volkanar,TableStyle.Aireola})
            {
                string id=CardTableTheme.MapId(choice);
                ui.ShowLobbySkins();yield return null;
                var use=MapGalleryTestAccess.Inspect(ui,choice);
                var thumbnail=use.transform.parent.GetComponentsInChildren<Image>().Single(i=>i.name=="Map detail miniature");
                Assert.AreSame(CardTableTheme.MiniWorld(choice),thumbnail.sprite);Assert.IsTrue(thumbnail.preserveAspect);
                Assert.IsNotNull(use,id);Assert.IsTrue(use.IsInteractable(),id);
                var expected=CardTableTheme.MiniWorld(choice);
                var background=LobbyArtwork.Find(id).Background;
                Assert.IsNotNull(expected,id);Assert.IsNotNull(background,id);
                if(id!="naturalis"||MonsterPouch.Local.Updates.ContentUpdateClient.Naturalis==null)Assert.AreEqual(id+"-miniature",expected.name);
                Assert.AreNotSame(background.texture,expected.texture,"The supplied map and normal lobby are distinct assets.");
                use.onClick.Invoke();
                Assert.IsTrue(ui.MapTransitionActive,"The real lobby callback must start the iris for "+id);
                var transition=ui.GetComponentsInChildren<MapIrisTransition>(true).Single();
                var preview=transition.GetComponentsInChildren<Image>(true).Single(i=>i.name=="Destination mini-world");
                Assert.AreEqual(choice,transition.TargetStyle);
                Assert.AreSame(expected,preview.sprite,"Lobby selection must use its map miniature, not its normal background: "+id);
                Assert.IsTrue(preview.preserveAspect);Assert.IsFalse(preview.raycastTarget);
                Assert.AreEqual(new Vector2(260,260),preview.rectTransform.sizeDelta);
                Assert.AreEqual(Vector2.one*.5f,preview.rectTransform.pivot);
                Assert.AreEqual(Vector2.zero,preview.rectTransform.anchoredPosition);
                float deadline=Time.realtimeSinceStartup+MapIrisTransition.Duration+2;
                while(transition.IsRunning&&!transition.IsCovered&&Time.realtimeSinceStartup<deadline)yield return null;
                Assert.IsTrue(transition.IsCovered,"Observe the actual covered interval for "+id);
                Assert.AreSame(expected,preview.sprite);Assert.That(preview.color.a,Is.EqualTo(1).Within(.001f));
                Assert.AreEqual(preview.rectTransform.localScale.x,preview.rectTransform.localScale.y);
                Assert.AreEqual(0,transition.GetComponentInChildren<IrisCurtain>().Radius);
                while(transition.IsRunning&&Time.realtimeSinceStartup<deadline)yield return null;
                Assert.IsFalse(transition.IsRunning,"The iris must complete normally for "+id);
                Assert.AreEqual(choice,CardTableTheme.Lobby);
                Assert.AreEqual(id,PlayerPrefs.GetString(LocalAccountPreferences.Key(CardTableTheme.LobbyPreferenceKey)));
                Assert.AreEqual(id,PlayerPrefs.GetString(LocalAccountPreferences.Key(CardTableTheme.PreferenceKey)),"Confirmed selection applies to map and lobby together.");
                ui.CloseModal();ui.OpenDecks();yield return new WaitForSecondsRealtime(.4f);
                var normal=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Painted lobby artwork");
                Assert.AreSame(background,normal.sprite,"The normal brief/lobby must retain its background after the transition.");
                Assert.IsTrue(normal.preserveAspect);
            }
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            ui=Object.FindFirstObjectByType<LocalGameUI>();yield return WaitForLobbyReady(ui);
            Assert.AreEqual(TableStyle.Aireola,CardTableTheme.Lobby);
            Assert.AreEqual("aireola",PlayerPrefs.GetString(LocalAccountPreferences.Key(CardTableTheme.PreferenceKey)));
        }
    }

    [UnityTest] public IEnumerator MapConfirmationChangesBackgroundPaletteAndMatchMapTogether()
    {
        // Use the disposable account that reaches Royal under the current trophy policy.
        using(var account=new EronyaMapTestAccount(wins:50))
        {
            PrepareAllMapEntitlements();
            CardTableTheme.Select(TableStyle.GrandCasaHotel);CardTableTheme.SelectLobby(TableStyle.Default);
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            var ui=Object.FindFirstObjectByType<LocalGameUI>();
            yield return WaitForLobbyReady(ui);
            foreach(var choice in new[]{TableStyle.CampoReal,TableStyle.GrandCasaHotel,TableStyle.Default})
            {
                ui.ShowLobbySkins();yield return null;
                Assert.IsTrue(ui.CanSelectTrophyBoard(choice),"The isolated account must unlock "+choice+" before selection.");
                var use=MapGalleryTestAccess.Inspect(ui,choice);
                Assert.IsTrue(use.IsInteractable(),"An unavailable style must not be invoked programmatically.");
                use.onClick.Invoke();
                Assert.IsTrue(ui.MapTransitionActive,"Lobby style should retain the iris transition.");
                yield return new WaitForSecondsRealtime(MapIrisTransition.Duration+.25f);
                Assert.AreEqual(choice,CardTableTheme.Lobby);
                Assert.AreEqual(CardTableTheme.FromMapId(LobbyThemeSelection.Id),CardTableTheme.Current);
                ui.CloseModal();ui.OpenDecks();yield return new WaitForSecondsRealtime(.4f);
                var style=EnvironmentStyle.Find(CardTableTheme.MapId(choice));
                AssertSharedLobbyBackground(ui,CardTableTheme.MapId(choice));
                // The cabinet uses LobbyControlFace; inspect the actual themed Use control.
                ui.ShowLobbySkins();yield return null;
                var paletteUse=MapGalleryTestAccess.Inspect(ui,choice);
                Assert.IsTrue(paletteUse.IsInteractable());
                var paletteFace=paletteUse.GetComponentInChildren<RetroButtonFace>();
                Assert.IsNotNull(paletteFace);
                Assert.AreEqual(style.Button,paletteFace.color,"The real map control follows the selected environment palette.");
                Assert.AreEqual(choice,CardTableTheme.Current,"Inspecting the palette must not change the selected map.");
                ui.CloseModal();
                var post=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Cabinet left post");
                var furniture=Resources.Load<LobbyFurnitureDefinition>("MonsterPouch/Styles/Furniture/"+style.Id);
                Assert.IsNotNull(furniture,"Each lobby theme must provide its cabinet pieces and palette.");
                Assert.AreSame(furniture.Post,post.sprite);
                Assert.AreEqual(Color.white,post.color);
                Assert.AreEqual(furniture.Tint,post.material.GetColor("_Color"));
                Assert.AreEqual(furniture.Saturation,post.material.GetFloat("_Saturation"),.001f);
                Assert.IsNull(post.GetComponent<Shadow>(),"Structural artwork already includes its shadow; an extra UI shadow creates dark seams.");
                ui.OpenHome();yield return new WaitForSecondsRealtime(.4f);
                var painted=LobbyArtwork.Find(CardTableTheme.MapId(choice));
                if(painted!=null&&painted.Background!=null)
                {
                    Assert.AreSame(painted.Background,ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Painted lobby artwork").sprite);
                    Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Image>().Any(i=>i.name=="Home wooden pedestal"||i.name=="Figure platform"));
                }
                else
                {
                    Assert.AreSame(CardTableTheme.NationArtwork(choice)?.LobbyBackground??style.LobbyBackground,ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Square scenery").sprite);
                    var pedestal=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Home wooden pedestal");
                    Assert.AreSame(furniture.Pedestal,pedestal.sprite);
                    Assert.AreEqual(furniture.Tint,pedestal.material.GetColor("_Color"));
                }
            }
            // The selection survives every enabled route; shop shades the shared
            // backdrop while Plaza preserves the selected lobby scenery.
            foreach(int tab in new[]{0,1,2,3,4})
            {
                string previousPage=ui.MenuPage;
                ui.NavigateMenu(tab);yield return new WaitForSecondsRealtime(.4f);
                AssertMenuRoute(ui,tab,previousPage);
                if(ui.MenuPage=="shop")AssertShadedShopBackground(ui,"classic");
                else AssertSharedLobbyBackground(ui,"classic");
                Assert.AreEqual(CardTableTheme.FromMapId(LobbyThemeSelection.Id),CardTableTheme.Current);
            }
            ui.CloseModal();ui.OpenHome();yield return new WaitForSecondsRealtime(.4f);
            ui.SelectLobbyStyle(TableStyle.CampoReal);yield return new WaitForSecondsRealtime(MapIrisTransition.Duration+.25f);
            yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
            Assert.AreEqual(TableStyle.CampoReal,CardTableTheme.Lobby);Assert.AreEqual(CardTableTheme.FromMapId(LobbyThemeSelection.Id),CardTableTheme.Current);
            ui=Object.FindFirstObjectByType<LocalGameUI>();
            yield return WaitForLobbyReady(ui);
            var restored=LobbyArtwork.Find("royal");
            var expected=restored?.Background??CardTableTheme.NationArtwork(TableStyle.CampoReal)?.LobbyBackground??EnvironmentStyle.Find("royal").LobbyBackground;
            Assert.AreSame(expected,ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name==(restored?.Background!=null?"Painted lobby artwork":"Square scenery")).sprite);
        }
    }

    static void AssertMenuRoute(LocalGameUI ui,int tab,string previousPage)
    {
        string expected=tab==0?"shop":tab==1?"decks":tab==2?"home":tab==3?"plaza":"challenges";
        Assert.AreEqual(expected,ui.MenuPage,"Every private QA tab reaches its own page.");Assert.AreEqual(tab,ui.MenuTab);
        var plaza=ui.CanvasRoot.GetComponentsInChildren<Button>().Single(b=>b.name=="nav-PLAZA");
        Assert.IsTrue(plaza.IsInteractable(),"Plaza is available in private QA and Editor.");
        Assert.IsFalse(plaza.GetComponentsInChildren<LobbyPictogram>().Any(p=>p.LockFill.HasValue));
    }

    static void AssertShadedShopBackground(LocalGameUI ui,string id)
    {
        AssertSharedLobbyBackground(ui,id);
        var shade=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Brief scenery shade");
        Assert.AreEqual((Color)new Color32(11,20,31,94),shade.color,id+" shop keeps artwork visible behind the controls");
        Assert.IsNull(shade.sprite);
        Assert.IsFalse(shade.raycastTarget);
        Assert.AreEqual("Menu background",shade.transform.parent.name);
        Assert.AreEqual(id,LobbyThemeSelection.Id,"Entering the shop preserves the selected environment.");
    }

    static void AssertSharedLobbyBackground(LocalGameUI ui,string id)
    {
        var image=ui.CanvasRoot.GetComponentsInChildren<Image>().Single(i=>i.name=="Painted lobby artwork");
        Assert.AreSame(LobbyArtwork.Find(id).Background,image.sprite);
        Assert.IsTrue(image.preserveAspect);
        Assert.IsFalse(image.raycastTarget);
        Assert.AreEqual(image.sprite.rect.width/image.sprite.rect.height,image.rectTransform.rect.width/image.rectTransform.rect.height,.00001f);
        Assert.AreEqual(Color.black,image.transform.parent.GetComponent<Image>().color);
        Assert.IsFalse(ui.CanvasRoot.GetComponentsInChildren<Image>().Any(i=>i.name=="Square scenery"));
    }

    static void PrepareAllMapEntitlements()
    {
        // Store() rejects any directory outside the disposable EronyaMapUiQa root.
        // Exercise real receipts; never bypass CanSelectTrophyBoard or grant preview access.
        PremiumMapQaAccount.BuyBothForArtworkTests();
        var store=PremiumMapQaAccount.Store();var profile=store.Reload();
        for(int day=1;day<=7;day++)
            Assert.AreEqual(MonsterPouch.Gameplay.Profiles.GuestFirstWeekStatus.Claimed,
                store.ClaimFirstWeek(profile.ProfileId,day,System.DateTime.UtcNow.Date.AddDays(day-8)).Status);
        var owned=store.Reload();
        Assert.IsTrue(owned.OwnsFirstWeekPlayground);
        Assert.IsTrue(owned.OwnsPremiumMap("lounge"));
        Assert.IsTrue(owned.OwnsPremiumMap("casino-night"));
    }

    static IEnumerator WaitForLobbyReady(LocalGameUI ui)
    {
        Assert.IsNotNull(ui);
        ui.Match.enabled=false;
        float deadline=Time.realtimeSinceStartup+15;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking,"Finish the shipped loading screen before selecting a lobby.");
        Assert.IsFalse(ui.MapTransitionActive,"The previous transition must be finished before selecting a lobby.");
        Assert.AreEqual(MonsterPouch.Gameplay.Match.MatchPhase.Menu,ui.Match.Phase);
        Assert.AreEqual((long)MonsterPouch.Gameplay.Profiles.GuestProgressionCatalogue.RoyalEntrance,ui.AccountTrophies,"Load the isolated map account at the current Royal threshold.");
        Assert.IsTrue(ui.CanSelectTrophyBoard(TableStyle.CampoReal),"The isolated account must genuinely unlock Royal before testing its selection.");
    }
}
