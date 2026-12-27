using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class BriefTapInspectionPlayTests
{
    LocalGameUI ui;
    EronyaMapTestAccount account;
    InteractionCaptureGameView view;
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    RectTransform Modal => (RectTransform)typeof(LocalGameUI).GetField("activeModal", Private).GetValue(ui);
    OwnedUnit Inspected => (OwnedUnit)typeof(LocalGameUI).GetField("inspected", Private).GetValue(ui);
    RectTransform Part(string name) => ui.CanvasRoot.GetComponentsInChildren<RectTransform>().Single(r => r.name == name);
    static Vector2 Center(RectTransform rect) => RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));

    [UnitySetUp] public IEnumerator Load()
    {
        account = new EronyaMapTestAccount(0);
        view = new InteractionCaptureGameView();
        yield return view.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null; yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        ui.Match.enabled = false;
        ui.CloseModal();
        Assert.IsTrue(ui.Match.StartMatch("bugaloo", new[] { "atori" }, 741));
        ui.Match.Player.AddCombatCoins(100);
        ui.RenderPage();
        yield return Ready();
    }

    IEnumerator Ready()
    {
        float until = Time.realtimeSinceStartup + 12;
        while ((!ui.BriefReady || ui.MapTransitionActive || LoadingArtworkScreen.IsBlocking) && Time.realtimeSinceStartup < until)
            yield return null;
        Assert.IsTrue(ui.BriefReady); Assert.IsFalse(ui.MapTransitionActive); Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        yield return null; yield return null;
        Canvas.ForceUpdateCanvases();
    }

    [UnityTearDown] public IEnumerator Restore()
    {
        if (ui != null) { ui.CancelPendingBriefTap(); ui.CloseModal(); ui.Match.Pause(false); ui.Match.Menu(); }
        account?.Dispose();
        view?.RestoreSelection();
        yield return null;
        if (view != null) yield return view.WaitForRestoration();
    }

    PointerEventData Press(RectTransform card)
    {
        Vector2 point = Center(card);
        var pointer = new PointerEventData(EventSystem.current)
        { pointerId = 73, position = point, pressPosition = point, button = PointerEventData.InputButton.Left };
        var hits = new List<RaycastResult>(); EventSystem.current.RaycastAll(pointer, hits);
        Assert.IsNotEmpty(hits);
        Assert.AreSame(card.gameObject, ExecuteEvents.GetEventHandler<IPointerDownHandler>(hits[0].gameObject), "The real raycast must reach the offer.");
        ExecuteEvents.Execute(card.gameObject, pointer, ExecuteEvents.pointerDownHandler);
        return pointer;
    }
    void Tap(RectTransform card)
    {
        var pointer = Press(card);
        ExecuteEvents.Execute(card.gameObject, pointer, ExecuteEvents.pointerUpHandler);
    }
    OwnedUnit DeployFirst()
    {
        var offer = ui.Match.Player.Offers[0];
        Assert.IsTrue(ui.Match.BuyAndPlace(0, offer.Token, ui.Match.Board.GetCell(1, 7)));
        ui.RenderPage(); Canvas.ForceUpdateCanvases();
        return ui.Match.Player.Owned[offer.UnitId];
    }

    [UnityTest] public IEnumerator OneTapOnAnUnownedOfferOpensAbilitiesWithoutBuying()
    {
        var offer = ui.Match.Player.Offers[0]; int coins = ui.Match.Player.Coins;
        Tap(Part("offer-0"));
        Assert.AreEqual(coins, ui.Match.Player.Coins);
        yield return new WaitForSecondsRealtime(.4f);
        Assert.IsNotNull(Modal); Assert.AreEqual(offer.UnitId, Inspected.Definition.Id);
        Assert.AreSame(offer, ui.Match.Player.Offers[0]); Assert.AreEqual(coins, ui.Match.Player.Coins);
        Assert.IsFalse(ui.Match.Player.Owned.ContainsKey(offer.UnitId));
    }

    [UnityTest] public IEnumerator OneTapOnAFieldDuplicateOnlyOpensItsAbilities()
    {
        var unit = DeployFirst(); yield return Ready();
        var offer = ui.Match.Player.Offers[1]; int coins = ui.Match.Player.Coins, copies = unit.Copies;
        var cell = unit.Deployment; var actor = ui.Match.Actors[unit];
        Tap(Part("offer-1"));
        yield return new WaitForSecondsRealtime(.4f);
        Assert.IsNotNull(Modal); Assert.AreSame(unit, Inspected);
        Assert.AreSame(offer, ui.Match.Player.Offers[1]); Assert.AreEqual(coins, ui.Match.Player.Coins);
        Assert.AreEqual(copies, unit.Copies); Assert.AreEqual(cell, unit.Deployment); Assert.AreSame(actor, ui.Match.Actors[unit]);
    }

    [UnityTest] public IEnumerator DoubleTapUpgradesExactlyOnceWithoutMovingTheFieldUnit()
    {
        var unit = DeployFirst(); yield return Ready();
        int coins = ui.Match.Player.Coins, copies = unit.Copies, price = ui.Match.Player.GetOfferCost(1);
        var cell = unit.Deployment; var actor = ui.Match.Actors[unit]; var card = Part("offer-1");
        Tap(card); Assert.AreEqual(coins, ui.Match.Player.Coins);
        Tap(card);
        Assert.AreEqual(coins - price, ui.Match.Player.Coins); Assert.AreEqual(copies + 1, unit.Copies);
        yield return new WaitForSecondsRealtime(.4f);
        Assert.IsNull(Modal); Assert.IsNull(ui.Match.Player.Offers[1]);
        Assert.AreEqual(coins - price, ui.Match.Player.Coins); Assert.AreEqual(copies + 1, unit.Copies);
        Assert.AreEqual(cell, unit.Deployment); Assert.AreSame(actor, ui.Match.Actors[unit]);
    }

    [UnityTest] public IEnumerator ADragAfterTheFirstTapCancelsInspectionAndDoesNotUpgrade()
    {
        var unit = DeployFirst(); yield return Ready();
        int coins = ui.Match.Player.Coins, copies = unit.Copies;
        var card = Part("offer-1"); Tap(card);
        var pointer = Press(card); pointer.position += Vector2.right * 28;
        ExecuteEvents.Execute(card.gameObject, pointer, ExecuteEvents.dragHandler);
        ExecuteEvents.Execute(card.gameObject, pointer, ExecuteEvents.pointerUpHandler);
        yield return new WaitForSecondsRealtime(.4f);
        Assert.IsNull(Modal); Assert.AreEqual(coins, ui.Match.Player.Coins); Assert.AreEqual(copies, unit.Copies);
    }

    [UnityTest] public IEnumerator ANewPhaseCancelsThePendingInspection()
    {
        int coins = ui.Match.Player.Coins;
        Tap(Part("offer-0")); ui.Match.Ready(); ui.RenderPage();
        Assert.AreEqual(MatchPhase.Combat, ui.Match.Phase);
        yield return new WaitForSecondsRealtime(.4f);
        Assert.IsNull(Modal); Assert.AreEqual(coins, ui.Match.Player.Coins);
    }

    [UnityTest] public IEnumerator FieldMiniAndHeroOpenAbilitiesOnTapAndHoldDoesNotInspect()
    {
        var mini = DeployFirst(); yield return Ready();
        foreach (var unit in new[] { mini, ui.Match.Player.Monster })
        {
            Vector2 point = ui.GameCamera.WorldToScreenPoint(ui.Match.Mapper.GetWorldPosition(ui.Match.Actors[unit].CurrentCell));
            Assert.IsTrue(ui.BeginBoardPointer(point)); ui.EndBoardPointer(point);
            Assert.IsNotNull(Modal); Assert.AreSame(unit, Inspected);
            ui.CloseModal(); yield return null;
            Assert.IsTrue(ui.BeginBoardPointer(point));
            yield return new WaitForSecondsRealtime(PointerGesture.HoldDuration + .1f);
            ui.MoveBoardPointer(point); ui.EndBoardPointer(point);
            Assert.IsNull(Modal,"A field hold grabs instead of opening abilities.");
            ui.CancelBoardPointer(); yield return null;
        }
    }
}
