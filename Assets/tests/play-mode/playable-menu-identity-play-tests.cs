using System.Collections;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;
using Object=UnityEngine.Object;

public sealed class PlayableMenuIdentityPlayTests
{
    LocalGameUI ui;EronyaMapTestAccount account;InteractionCaptureGameView view;
    [UnitySetUp]public IEnumerator Load()
    {
        account=new EronyaMapTestAccount(50);view=new InteractionCaptureGameView();yield return view.Open(1080,1920);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");yield return null;yield return null;
        ui=Object.FindFirstObjectByType<LocalGameUI>();Assert.IsNotNull(ui);ui.Match.enabled=false;yield return Settled();
    }
    [UnityTearDown]public IEnumerator Restore()
    {
        try{if(ui!=null){ui.CloseModal();ui.Match.Menu();}account?.Dispose();}finally{view?.RestoreSelection();}
        if(view!=null)yield return view.WaitForRestoration();yield return null;
    }
    IEnumerator Settled()
    {
        yield return null;yield return null;float end=Time.realtimeSinceStartup+30;
        while((LoadingArtworkScreen.IsBlocking||ui.MapTransitionActive)&&Time.realtimeSinceStartup<end)yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);Assert.IsFalse(ui.MapTransitionActive);yield return null;
    }
    void Check(Transform parent)
    {
        var drawings=parent.GetComponentsInChildren<LobbyFrameGraphic>();Assert.IsNotEmpty(drawings);
        foreach(var drawing in drawings)
        {
            Assert.IsTrue(drawing.UsesIllustratedIdle,drawing.UnitId);
            Assert.AreSame(PlayableMenuIdle.Illustration(drawing.UnitId),drawing.CurrentSprite,drawing.UnitId);
            Assert.IsNotNull(drawing.CurrentSprite);var r=drawing.rectTransform.rect;var b=drawing.VisibleDrawingBounds;
            Assert.That(b.yMin,Is.EqualTo(drawing.FootAnchor.y).Within(.001f));
            var sprite=drawing.CurrentSprite;var sourceFeet=MenuFigureRegistration.SourceFeet(drawing.UnitId,sprite.bounds);
                    float feetFraction=(sourceFeet.x-sprite.bounds.min.x)/sprite.bounds.size.x;
                    Assert.That(b.xMin+b.width*feetFraction,Is.EqualTo(drawing.FootAnchor.x).Within(.001f),"Equipment may overhang; the feet remain centred.");Assert.LessOrEqual(b.yMax,r.yMax+.01f);
            var shadow=drawing.transform.parent.GetComponentInChildren<LobbyContactShadow>();
            Assert.IsNotNull(shadow);Assert.Less(Vector3.Distance(drawing.transform.TransformPoint(drawing.FootAnchor),shadow.transform.TransformPoint(shadow.FootAnchor)),.01f);
        }
    }
    IEnumerator Capture(string name)
    {
        Canvas.ForceUpdateCanvases();yield return new WaitForEndOfFrame();var shot=ScreenCapture.CaptureScreenshotAsTexture();
        string folder=Path.Combine("Logs","local-validation","brief-identidad-20261116");Directory.CreateDirectory(folder);
        try{File.WriteAllBytes(Path.Combine(folder,name+".png"),shot.EncodeToPNG());}finally{Object.Destroy(shot);}
    }
    IEnumerator RecordBrolIdle(string surface,Transform parent)
    {
        var shelf=parent.GetComponentsInChildren<Transform>().FirstOrDefault(t=>t.name=="deck-slot-0");
        var drawing=(shelf!=null?shelf:parent).GetComponentsInChildren<LobbyFrameGraphic>().First(g=>g.UnitId=="arboreo");
        var art=CharacterUiArtwork.GetCharacter("arboreo").Visuals;
        var cadence=CharacterIdleCadence.Sample(art,0,CharacterIdleCadence.Seed("arboreo"));
        float start=Time.realtimeSinceStartup,until=start+Mathf.Min(12,cadence.Pause+cadence.Duration+.25f);
        var log=new StringBuilder("seconds,sprite,texture,pivotX,pivotY,footScreenX,footScreenY,visibleWidth,visibleHeight\n");
        var foot=RectTransformUtility.WorldToScreenPoint(null,drawing.transform.TransformPoint(drawing.FootAnchor));
        int frames=0;
        while(Time.realtimeSinceStartup<until&&frames++<1000)
        {
            var current=drawing.CurrentSprite;var at=RectTransformUtility.WorldToScreenPoint(null,drawing.transform.TransformPoint(drawing.FootAnchor));
            Assert.Less(Vector2.Distance(foot,at),.1f,"Brol foot must not jump during menu idle");
            var b=drawing.VisibleDrawingBounds;
            log.AppendLine(System.FormattableString.Invariant($"{Time.realtimeSinceStartup-start:F4},{current.name},{current.texture.name},{current.pivot.x:F3},{current.pivot.y:F3},{at.x:F3},{at.y:F3},{b.width:F3},{b.height:F3}"));
            yield return null;
        }
        string folder=Path.Combine("Logs","local-validation","brief-identidad-20261116");Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder,surface+"-brol-idle.csv"),log.ToString());
    }
    void CheckSceneryShade()
    {
        var activeShades=ui.CanvasRoot.GetComponentsInChildren<Image>().Where(i=>i.name=="Brief scenery shade").ToArray();
        string backgrounds=string.Join("; ",ui.CanvasRoot.GetComponentsInChildren<RectTransform>(true)
            .Where(r=>r.name=="Menu background").Select(r=>r.name+" activeSelf="+r.gameObject.activeSelf+" activeHierarchy="+r.gameObject.activeInHierarchy));
        Assert.AreEqual(1,activeShades.Length,"Expected one active scenery shade outside the cabinet. "+backgrounds);
        var shade=activeShades[0];
        var cabinet=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r=>r.name=="Brief cabinet");
        Assert.AreEqual("Menu background",shade.transform.parent.name);Assert.IsFalse(shade.raycastTarget);
        Assert.AreEqual(new Color32(11,20,31,94),(Color32)shade.color);
        Assert.IsFalse(shade.transform.IsChildOf(cabinet));
        var scenery=shade.transform.parent;
        if(scenery.parent==cabinet.parent)Assert.Less(scenery.GetSiblingIndex(),cabinet.GetSiblingIndex());
        Assert.AreEqual(Vector2.zero,shade.rectTransform.anchorMin);Assert.AreEqual(Vector2.one,shade.rectTransform.anchorMax);
    }
    [UnityTest]public IEnumerator CharacterCaseRewardShowsTheFullFrontIllustration()
    {
        var show=typeof(LocalGameUI).GetMethod("ShowPouchRoomReward",BindingFlags.Instance|BindingFlags.NonPublic);
        var receipt=new GuestPouchOpenReceipt{RewardKind=GuestPouchRewardKind.Character,CharacterId="stein"};
        show.Invoke(ui,new object[]{receipt});
        yield return new WaitForSecondsRealtime(.5f);
        var art=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Pouch room reward artwork");
        var drawing=art.GetComponentInChildren<LobbyFrameGraphic>();
        Assert.IsTrue(drawing.isActiveAndEnabled);
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/FrontIllustrations/stein"),drawing.CurrentSprite);
        yield return Capture("case-stenko-front");
    }
    [UnityTest]public IEnumerator FeaturedBugrumDisplaysItsIllustrationOnTheLobbyPedestal()
    {
        var chosen=typeof(LocalGameUI).GetField("chosen",BindingFlags.Instance|BindingFlags.NonPublic);
        chosen.SetValue(ui,"bugaloo");
        ui.CloseModal();ui.OpenHome();ui.RenderPage();
        yield return Settled();
        var featured=ui.CanvasRoot.GetComponentsInChildren<LobbyPersonality>().Single(g=>g.UnitId=="bugaloo");
        var drawing=featured.GestureGraphic;
        Assert.IsTrue(drawing.isActiveAndEnabled);
        Assert.IsTrue(drawing.UsesIllustratedIdle);
        Assert.AreSame(PlayableMenuIdle.Illustration("bugaloo"),drawing.CurrentSprite);
        Assert.That(drawing.VisibleDrawingBounds.yMin,Is.EqualTo(drawing.FootAnchor.y).Within(.001f));
        yield return Capture("bugrum-ilustrado");
    }
    [UnityTest]public IEnumerator LobbyExpandedCompactAndInMatchBriefUseTheFrontIllustration()
    {
        Check(ui.CanvasRoot);yield return Capture("lobby");
        ui.OpenDecks();yield return null;yield return null;
        var decks=(DeckLibrary)typeof(LocalGameUI).GetField("decks",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(ui);
        System.Array.Clear(decks.Current.Whelps,0,decks.Current.Whelps.Length);decks.Current.Whelps[0]="arboreo";
        ui.SelectDeck(0);yield return null;yield return null;
        Check(ui.CanvasRoot);yield return Capture("shelf-expanded");CheckSceneryShade();yield return RecordBrolIdle("shelf-expanded",ui.CanvasRoot);
        ui.OpenCharacterPicker(0);yield return new WaitForSecondsRealtime(.5f);Check(ui.CanvasRoot);yield return Capture("shelf-compact");CheckSceneryShade();yield return RecordBrolIdle("shelf-compact",ui.CanvasRoot);
        ui.CloseModal();yield return new WaitForSecondsRealtime(.5f);
        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"arboreo"},961116));yield return Settled();
        Assert.AreEqual(MatchPhase.Preparation,ui.Match.Phase);
        var contents=ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(t=>t.name=="Brief contents");
        Check(contents);Assert.IsTrue(contents.GetComponentsInChildren<LobbyFrameGraphic>().Any(g=>g.UnitId=="arboreo"),"Brol must be verified in the real in-match Brief.");
        yield return RecordBrolIdle("battle-brief",contents);yield return Capture("battle-brief-brol");
        int slot=Enumerable.Range(0,ui.Match.Player.Offers.Count).First(i=>ui.Match.Player.Offers[i]?.UnitId=="arboreo");
        var offer=ui.Match.Player.Offers[slot];int price=ui.Match.Player.GetOfferCost(slot);
        ui.Match.Player.AddCombatCoins(Mathf.Max(0,price-ui.Match.Player.Coins));
        Assert.IsTrue(ui.Match.BuyAndPlace(slot,offer.Token,ui.Match.Board.GetCell(2,6)));
        yield return null;yield return null;
        var owned=ui.Match.Player.Owned["arboreo"];var actor=ui.Match.Actors[owned];var presentation=actor.GetComponent<UnitPresentation>();
        Assert.IsNotNull(presentation);Assert.IsTrue(presentation.Renderer.enabled);Assert.IsNotNull(presentation.Renderer.sprite);
        Assert.AreNotSame(PlayableMenuIdle.Illustration("arboreo"),presentation.Renderer.sprite);
        var shadow=actor.GetComponentsInChildren<SpriteRenderer>().Single(r=>r.name=="ground-shadow");
        Assert.IsTrue(shadow.enabled);Assert.IsTrue(shadow.gameObject.activeInHierarchy);Assert.Greater(shadow.color.a,0);
        yield return Capture("board-brol-natural");
        // Comparison pose changes presentation only, not the actor/cell/combat state.
        presentation.Face(0,1);presentation.RestartIdleCadence();yield return null;
        Assert.AreEqual(UnitFacing.South,presentation.Facing);yield return Capture("board-brol-comparison-south");
        string folder=Path.Combine("Logs","local-validation","brief-identidad-20261116");
        File.WriteAllText(Path.Combine(folder,"BROL-COMPARISON.txt"),"All Brol views use stable ID arboreo. The board actor was bought from the exact Brief offer token and placed in cell2,6. board-brol-natural preserves the native facing; board-brol-comparison-south shows the combat actor facing south. Both retain the actual physical gameplay scale and ground shadow. Per-frame CSVs record a full idle cycle in the expanded shelf, compact shelf and actual in-match Brief.\n");
    }
}
