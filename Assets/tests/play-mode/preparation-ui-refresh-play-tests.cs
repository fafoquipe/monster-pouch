using System.Collections;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

// Local scene and isolated fixture only; no authentication or transport.
public sealed class PreparationUiRefreshPlayTests
{
    LocalGameUI ui;
    MatchConfig original,config;
    EronyaMapTestAccount account;

    [UnitySetUp] public IEnumerator Setup()
    {
        account=new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);ui.Match.enabled=false;
        original=ui.Match.Config;config=Object.Instantiate(original);config.RoundIncome=new[]{100};
        ui.Match.Configure(config,ui.Match.Board,ui.Match.Mapper);
        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"atori","flo"},712));
        float until=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive||ui.Match.RoundIntroductionPending||!ui.BriefReady)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(ui.MapTransitionActive);Assert.IsTrue(ui.BriefReady);
        ui.RenderPage();yield return null;
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if(ui!=null)
        {
            ui.CloseModal();ui.Match.Menu();
            ui.Match.Configure(original,ui.Match.Board,ui.Match.Mapper);
        }
        if(config!=null)Object.Destroy(config);
        account?.Dispose();account=null;
        yield return null;
    }

    RectTransform Find(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>()
        .FirstOrDefault(x=>x.name==name);
    UnitVitalsUI[] Vitals()=>ui.CanvasRoot.GetComponentsInChildren<UnitVitalsUI>();

    [UnityTest] public IEnumerator RepeatedPreparationSelectionsKeepHudAndUnitGaugesAlive()
    {
        var hud=Find("Battle safe HUD");var initial=Vitals();
        Assert.IsNotNull(hud);Assert.IsNotEmpty(initial);
        for(int i=0;i<6;i++)
        {
            ui.Select(ui.Match.Player.Monster);ui.RenderPage();
            Assert.AreSame(hud,Find("Battle safe HUD"));
            CollectionAssert.AreEquivalent(initial,Vitals(),"Selecting must not recreate unchanged gauges.");
            Assert.IsTrue(hud.gameObject.activeInHierarchy);
            yield return null;
        }
        Assert.AreEqual(1,ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Count(x=>x.name=="Battle safe HUD"));
        Assert.AreEqual(1,ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Count(x=>x.name=="Brief tray"));
    }

    [UnityTest] public IEnumerator PlacementAndSaleKeepUnchangedGaugesAndRemoveOnlyRetiredUnit()
    {
        var hud=Find("Battle safe HUD");var initial=Vitals();
        int slot=Enumerable.Range(0,3).First(i=>ui.Match.Player.Offers[i]!=null&&
            !ui.Match.Config.Get(ui.Match.Player.Offers[i].UnitId).IsMonster);
        var offer=ui.Match.Player.Offers[slot];string id=offer.UnitId;
        Assert.IsTrue(ui.Match.Buy(slot,offer.Token));
        var unit=ui.Match.Player.Owned[id];
        Assert.IsTrue(ui.Match.Place(unit,ui.Match.Board.GetCell(0,8)));
        ui.RenderPage();yield return null;
        Assert.AreSame(hud,Find("Battle safe HUD"));
        foreach(var gauge in initial)CollectionAssert.Contains(Vitals(),gauge);
        Assert.AreEqual(initial.Length+1,Vitals().Length);
        Assert.IsTrue(ui.Match.Sell(unit));
        ui.RenderPage();
        Assert.AreSame(hud,Find("Battle safe HUD"));
        CollectionAssert.AreEquivalent(initial,Vitals(),"A sold unit must leave no active stale gauge.");
        var resources=Find("Battle resources");
        Assert.IsNotNull(resources);
        Assert.AreEqual(ui.Match.Player.Coins.ToString(),resources.GetComponentInChildren<Text>().text);
        yield return null;
        CollectionAssert.AreEquivalent(initial,Vitals());
    }

    [UnityTest] public IEnumerator Qa17OfferArtworkAndControlBindingsFollowTheCurrentReroll()
    {
        var hud=Find("Battle safe HUD");
        var originalTray=Find("Brief tray");
        var player=ui.Match.Player;
        int version=player.OfferVersion,rolls=player.Rerolls;
        Assert.Greater(rolls,0);
        void CheckTray()
        {
            Assert.AreSame(hud,Find("Battle safe HUD"));
            Assert.AreSame(ui.MoonIcon,Find("Moonkens icon").GetComponent<Image>().sprite);
            Assert.AreSame(ui.RerollIcon,Find("Reroll arrow").GetComponent<Image>().sprite);
            Assert.AreEqual(player.Rerolls.ToString(),Find("Reroll count").GetComponent<Text>().text);
            var contents=Find("Brief contents");
            int seen=0;
            for(int slot=0;slot<player.Offers.Count;slot++)
            {
                var offer=player.Offers[slot];if(offer==null)continue;
                var card=contents.Find("offer-"+slot);Assert.NotNull(card);seen++;
                Assert.AreEqual(offer.UnitId,card.GetComponent<BriefOfferGesture>().UnitId);
                var fallback=card.Find("Art").GetComponent<Image>();
                var drawing=fallback.GetComponentInChildren<LobbyFrameGraphic>();
                Assert.IsTrue(drawing.UsesIllustratedIdle);Assert.IsFalse(fallback.enabled);
                var expected=new PlayableMenuIdle(CharacterUiArtwork.GetCharacter(offer.UnitId).Visuals);
                Assert.AreEqual(offer.UnitId,drawing.UnitId);
                Assert.AreSame(expected.Reference,drawing.CurrentSprite);
                Assert.AreSame(drawing.CurrentSprite,fallback.sprite);
                Assert.AreEqual(player.GetOfferCost(slot).ToString(),card.Find("Offer price").GetComponentInChildren<Text>().text);
            }
            Assert.Greater(seen,0);Assert.AreEqual(seen,contents.GetComponentsInChildren<BriefOfferGesture>().Length);
        }
        CheckTray();
        ui.RequestReroll(version);
        float deadline=Time.realtimeSinceStartup+10;
        while((!ui.BriefReady||player.OfferVersion==version)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(ui.BriefReady);Assert.AreNotEqual(version,player.OfferVersion);
        Assert.AreEqual(rolls-1,player.Rerolls);Assert.AreNotSame(originalTray,Find("Brief tray"));
        CheckTray();
    }

    [UnityTest] public IEnumerator Qa17HudAndTrayResamplePageCoordinatesWithinOneFrame()
    {
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var layout=typeof(LocalGameUI).GetMethod("LayoutBattleSafeHud",flags);
        var readSafe=typeof(LocalGameUI).GetMethod("BattleSafePageRect",flags);
        var hud=Find("Battle safe HUD");var tray=Find("Brief tray");
        var page=(RectTransform)hud.parent;
        Vector2 originalPosition=page.anchoredPosition;
        Rect CheckLayout()
        {
            layout.Invoke(ui,null);
            var safe=(Rect)readSafe.Invoke(ui,null);
            Assert.AreEqual(safe.x+12,hud.anchoredPosition.x,.01f);
            Assert.AreEqual(-safe.y-12,hud.anchoredPosition.y,.01f);
            Assert.AreEqual(safe.center.x-tray.rect.width*.5f,tray.anchoredPosition.x,.01f);
            Assert.AreEqual(-safe.yMax+2+tray.rect.height,tray.anchoredPosition.y,.01f);
            Assert.AreEqual(76*(safe.height<1080?.72f:.8f),Find("LISTO").rect.height,.01f);
            return safe;
        }
        try
        {
            Rect before=CheckLayout();
            page.anchoredPosition=originalPosition+new Vector2(7,-11);
            Rect moved=CheckLayout();
            Assert.Greater(Vector2.Distance(before.center,moved.center),1);
        }
        finally{page.anchoredPosition=originalPosition;layout.Invoke(ui,null);}
        yield return null;
        CheckLayout();
    }

    [UnityTest] public IEnumerator NewMatchAndCombatReplaceThePreparationPage()
    {
        var firstHud=Find("Battle safe HUD");
        ui.Match.Rematch();ui.RenderPage();
        Assert.AreNotSame(firstHud,Find("Battle safe HUD"));
        Assert.IsFalse(firstHud.gameObject.activeSelf);
        float until=Time.realtimeSinceStartup+30;
        while((ui.MapTransitionActive||ui.Match.RoundIntroductionPending)&&Time.realtimeSinceStartup<until)yield return null;
        Assert.IsFalse(ui.MapTransitionActive);Assert.IsFalse(ui.Match.RoundIntroductionPending);
        var preparationHud=Find("Battle safe HUD");
        ui.Match.Ready();
        Assert.AreEqual(MatchPhase.Combat,ui.Match.Phase);
        ui.RenderPage();
        Assert.AreNotSame(preparationHud,Find("Battle safe HUD"));
        Assert.IsFalse(preparationHud.gameObject.activeSelf);
        yield return null;
        Assert.AreEqual(1,ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Count(x=>x.name=="Battle safe HUD"));
    }
}

// Same character, distinct art objects. A second binding may refer to another costume.
public sealed class BattleTrayIdleReusePlayTests
{
    [Test] public void Qa17MeasuredIllustrationBelongsOnlyToTheMeasuredSource()
    {
        const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var configure=typeof(LobbyFrameGraphic).GetMethod("ConfigureFigure",flags);
        var current=typeof(LobbyFrameGraphic).GetField("playable",flags);
        var source=new MonsterPouch.Gameplay.Presentation.UnitArt{Id="atori"};
        var other=new MonsterPouch.Gameplay.Presentation.UnitArt{Id=source.Id};
        var measured=new PlayableMenuIdle(source);
        Assert.IsTrue(measured.IsIllustrated);
        var root=new GameObject("Tray illustration fixture",typeof(RectTransform),typeof(LobbyFrameGraphic));
        try
        {
            var drawing=root.GetComponent<LobbyFrameGraphic>();
            var args=new object[]{source.Id,false,LobbyArtworkContext.Standard,false,source,measured};
            Assert.IsTrue((bool)configure.Invoke(drawing,args));
            Assert.AreSame(measured,current.GetValue(drawing));
            Assert.AreSame(measured.Reference,drawing.CurrentSprite);
            args[4]=other;
            Assert.IsTrue((bool)configure.Invoke(drawing,args));
            Assert.AreNotSame(measured,current.GetValue(drawing));
            Assert.AreSame(PlayableMenuIdle.Illustration(other.Id),drawing.CurrentSprite);
        }
        finally{Object.DestroyImmediate(root);}
    }
}
