using System.Collections;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class BankExpandableBriefPlayTests
{
    LocalGameUI ui;
    OwnedUnit reserved;
    Vector2 offeredSize;

    [UnitySetUp]
    public IEnumerator Load()
    {
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        float deadline=Time.realtimeSinceStartup+45;
        do { yield return null;ui=Object.FindFirstObjectByType<LocalGameUI>(); }
        while((ui==null||ui.Match==null||ui.CanvasRoot==null||LoadingArtworkScreen.IsBlocking)&&Time.realtimeSinceStartup<deadline);
        Assert.IsNotNull(ui);Assert.IsNotNull(ui.Match);
        ui.Match.enabled=false;ui.CloseModal();
        ui.Match.SetLocalAbilityAccess(AbilityAccessSnapshot.Unrestricted);
        Assert.IsTrue(ui.Match.StartMatch("bugaloo",new[]{"tsu"},452),ui.Match.Notice);
        ui.Match.Player.AddCombatCoins(100);ui.RenderPage();
        deadline=Time.realtimeSinceStartup+15;
        while((!ui.BriefReady||ui.MapTransitionActive)&&Time.realtimeSinceStartup<deadline)yield return null;
        Assert.IsTrue(ui.BriefReady);yield return new WaitForSecondsRealtime(.4f);
        var offered=Part("offer-0").GetComponentInChildren<LobbyFrameGraphic>();
#if !ERONYA_BOT_BETA
        Assert.IsNull(Part("offer-0").Find("Character role emblem"));
#endif
        offeredSize=new Vector2(offered.BodyWidth,offered.BodyHeight);
        var offer=ui.Match.Player.Offers[0];int balance=ui.Match.Player.Coins;
        ui.DropOffer(0,offer.Token,Center(Part("Bench drop")));
        yield return null;yield return null;
        reserved=ui.Match.Player.BankedUnits.Single();
        Assert.AreEqual(balance,ui.Match.Player.Coins,"Reserving remains free.");
    }

    [UnityTearDown]
    public IEnumerator Restore()
    {
        if(ui!=null&&ui.Match!=null){ui.CloseModal();ui.Match.Menu();ui.RenderPage();ui.Match.enabled=true;}
        yield return null;
    }

    [UnityTest]
    public IEnumerator OpeningKeepsBriefFigureSizeBoardAndCountersAndSurvivesRebuild()
    {
        Vector3 cameraPosition=ui.GameCamera.transform.position;
        float cameraSize=ui.GameCamera.orthographicSize;
        Vector2 coins=Center(Part("Moonkens icon")),reroll=Center(Part("Reroll"));
        int balance=ui.Match.Player.Coins;
        var source=Part("bank-unit-"+reserved.Definition.Id);
#if !ERONYA_BOT_BETA
        Assert.IsNull(source.Find("Character role emblem"));
#endif
        var pointer=Pointer(Center(source));var gesture=source.GetComponent<UnitCardGesture>();
        gesture.OnPointerDown(pointer);gesture.OnPointerUp(pointer);
        yield return new WaitForSecondsRealtime(.3f);
        Assert.IsTrue(ui.BankExpanded);
        var figure=Part("bank-unit-"+reserved.Definition.Id).GetComponentInChildren<LobbyFrameGraphic>();
#if !ERONYA_BOT_BETA
        Assert.IsNull(Part("bank-unit-"+reserved.Definition.Id).Find("Character role emblem"));
#endif
        Assert.That(figure.BodyWidth,Is.EqualTo(offeredSize.x).Within(.01f));
        Assert.That(figure.BodyHeight,Is.EqualTo(offeredSize.y).Within(.01f));
        Assert.AreEqual(0,Part("Brief contents").GetComponent<CanvasGroup>().alpha);
        Assert.IsFalse(Part("Brief contents").GetComponent<CanvasGroup>().blocksRaycasts);
        Assert.That(ui.GameCamera.orthographicSize,Is.EqualTo(cameraSize).Within(.001f));
        Assert.That(Vector3.Distance(cameraPosition,ui.GameCamera.transform.position),Is.LessThan(.001f));
        Assert.That(Vector2.Distance(coins,Center(Part("Moonkens icon"))),Is.LessThan(.1f));
        Assert.That(Vector2.Distance(reroll,Center(Part("Reroll"))),Is.LessThan(.1f));
        ui.RenderPage();yield return null;yield return null;
        Assert.IsTrue(ui.BankExpanded);Assert.AreEqual(balance,ui.Match.Player.Coins);
        Assert.That(Part("Bank contents").GetComponent<CanvasGroup>().alpha,Is.EqualTo(1).Within(.001f));
        Directory.CreateDirectory("Logs/local-validation/screenshots");
        ScreenCapture.CaptureScreenshot("Logs/local-validation/screenshots/bank-expanded-native.png");
        yield return new WaitForEndOfFrame();yield return null;
        Part("Bank return to Brief").GetComponent<Button>().onClick.Invoke();
        yield return null;yield return null;
        Assert.IsFalse(ui.BankExpanded);
        Assert.That(Part("Brief contents").GetComponent<CanvasGroup>().alpha,Is.EqualTo(1).Within(.001f));
        Assert.AreSame(reserved,ui.Match.Player.BankedUnits.Single());Assert.AreEqual(balance,ui.Match.Player.Coins);
    }

    [UnityTest]
    public IEnumerator ExpandedAreaStoresInsteadOfSellingAndDraggingToFieldPaysOnce()
    {
        ui.ToggleBankContents();yield return new WaitForSecondsRealtime(.3f);
        int balance=ui.Match.Player.Coins;
        ui.Drop(reserved,Center(Part("Bench drop")));yield return null;
        Assert.IsTrue(ui.Match.Player.Owns(reserved),"The expanded bank shares the Brief area but must not sell its occupant.");
        Assert.AreEqual(UnitLocation.Bench,reserved.Location);Assert.AreEqual(balance,ui.Match.Player.Coins);
        int price=ui.Match.Player.GetDeploymentCost(reserved);
        var card=Part("bank-unit-"+reserved.Definition.Id);var gesture=card.GetComponent<UnitCardGesture>();
        var pointer=Pointer(Center(card));gesture.OnPointerDown(pointer);
        pointer.position=ui.GameCamera.WorldToScreenPoint(ui.Match.Mapper.GetWorldPosition(ui.Match.Board.GetCell(1,7)));
        gesture.OnDrag(pointer);gesture.OnPointerUp(pointer);
        yield return null;yield return null;
        Assert.AreEqual(UnitLocation.Field,reserved.Location,ui.Match.Notice);
        Assert.AreEqual(balance-price,ui.Match.Player.Coins);Assert.IsFalse(ui.BankExpanded);
        Assert.IsTrue(ui.Match.Actors.ContainsKey(reserved));
        // The compact header is a distinct sale destination while the bank occupies the case.
        ui.Drop(reserved,Center(Part("Bench drop")));yield return null;yield return null;
        Assert.AreEqual(UnitLocation.Bench,reserved.Location);
        ui.ToggleBankContents();yield return new WaitForSecondsRealtime(.3f);
        int beforeSale=ui.Match.Player.Coins;
        card=Part("bank-unit-"+reserved.Definition.Id);gesture=card.GetComponent<UnitCardGesture>();
        pointer=Pointer(Center(card));gesture.OnPointerDown(pointer);
        pointer.position=Center(Part("Bank return to Brief"));gesture.OnDrag(pointer);gesture.OnPointerUp(pointer);
        yield return null;yield return null;
        Assert.IsFalse(ui.Match.Player.Owns(reserved));
        Assert.AreEqual(beforeSale,ui.Match.Player.Coins,"Selling a banked unit cannot refund twice.");
        Assert.IsFalse(ui.BankExpanded);
    }

    RectTransform Part(string name)=>ui.CanvasRoot.GetComponentsInChildren<RectTransform>(true).Single(x=>x.name==name&&x.gameObject.activeInHierarchy);
    static Vector2 Center(RectTransform rect)=>RectTransformUtility.WorldToScreenPoint(null,rect.TransformPoint(rect.rect.center));
    static PointerEventData Pointer(Vector2 position)=>new PointerEventData(EventSystem.current){position=position,pressPosition=position,button=PointerEventData.InputButton.Left,pointerId=-1};
}
