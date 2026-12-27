using System;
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
using Object = UnityEngine.Object;

public sealed class PreparationFigureContinuityPlayTests
{
    readonly InteractionCaptureGameView gameView = new InteractionCaptureGameView();
    readonly WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
    const string Output = "Logs/local-validation/preparation-figure-continuity";
    LocalGameUI ui;

    [UnityTest]
    public IEnumerator ReadySelectionAndUpgradeKeepBothSidesOnScreen()
    {
        yield return gameView.Open();
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        float deadline = Time.realtimeSinceStartup + 45;
        do
        {
            yield return null;
            ui = Object.FindFirstObjectByType<LocalGameUI>();
        } while ((ui == null || ui.Match == null || ui.CanvasRoot == null || LoadingArtworkScreen.IsBlocking)
            && Time.realtimeSinceStartup < deadline);

        var match = ui.Match;
        match.enabled = false;
        ui.CloseModal();
        match.SetLocalAbilityAccess(AbilityAccessSnapshot.Unrestricted);
        Assert.IsTrue(match.StartMatch("bugaloo", new[] { "la-minera" }, 417), match.Notice);
        match.Player.AddCombatCoins(100);
        var firstOffer = match.Player.Offers[0];
        Assert.IsTrue(match.BuyAndPlace(0, firstOffer.Token, match.Board.GetCell(2, 7)), match.Notice);
        var miner = match.Player.Owned[firstOffer.UnitId];
        deadline = Time.realtimeSinceStartup + 15;
        while ((!ui.BriefReady || ui.MapTransitionActive || GameObject.Find("LISTO") == null)
            && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsTrue(ui.BriefReady);
        yield return new WaitForSecondsRealtime(.4f);

        Directory.CreateDirectory(Output);
        File.WriteAllText(Path.Combine(Output, "figures.csv"), "action,offset,frame,side,id,figure,body,sprite,x,y,w,h,drawn\n");
        yield return Observe("seleccion", () =>
        {
            Vector2 point = ui.GameCamera.WorldToScreenPoint(match.Mapper.GetWorldPosition(match.Actors[miner].CurrentCell));
            Assert.IsTrue(ui.BeginBoardPointer(point));
            ui.EndBoardPointer(point);
            Assert.AreEqual(firstOffer.UnitId, ui.SelectedId);
        });
        yield return Observe("mejora", () =>
        {
            var slot = GameObject.Find("offer-1");
            Assert.IsNotNull(slot);
            var pointer = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null, slot.transform.position),
                button = PointerEventData.InputButton.Left
            };
            var gesture = slot.GetComponent<BriefOfferGesture>();
            gesture.OnPointerDown(pointer);
            gesture.OnPointerUp(pointer);
            Assert.AreEqual(1, miner.TrickCount, match.Notice);
        });
        yield return Observe("listo", () =>
        {
            GameObject.Find("LISTO").GetComponent<Button>().onClick.Invoke();
            Assert.IsTrue(match.OnlineReady);
        });
    }

    IEnumerator Observe(string action, Action perform)
    {
        int previous = -1;
        for (int offset = -1; offset <= 3; ++offset)
        {
            yield return endOfFrame;
            int frame = Time.frameCount;
            if (previous >= 0) Assert.AreEqual(previous + 1, frame, "Capture every rendered frame.");
            previous = frame;
            var capture = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(Path.Combine(Output, $"{action}_{offset}.png"), capture.EncodeToPNG());
            Object.Destroy(capture);
            var actors = ui.Match.Actors;
            var allied = actors.Where(pair => pair.Value.Side == ui.Match.LocalSide)
                .Select(pair => pair.Value.GetComponent<UnitPresentation>()).ToArray();
            var rivals = Object.FindObjectsByType<OpponentEchoView>(FindObjectsSortMode.None);
            Assert.IsNotEmpty(allied);
            Assert.IsNotEmpty(rivals);
            foreach (var view in allied) Record(action, offset, frame, "aliado", view);
            foreach (var view in rivals) Record(action, offset, frame, "rival", view.Figure);
            if (offset == -1) perform();
        }
    }

    void Record(string action, int offset, int frame, string side, UnitPresentation figure)
    {
        var body = figure.Renderer;
        var bounds = body.bounds;
        var lo = Vector2Int.RoundToInt(ui.GameCamera.WorldToScreenPoint(bounds.min));
        var hi = Vector2Int.RoundToInt(ui.GameCamera.WorldToScreenPoint(bounds.max));
        bool drawn = figure.GetComponentsInChildren<SpriteRenderer>().Any(r =>
            r != figure.ContactShadowRenderer && r.enabled && !r.forceRenderingOff && r.sprite != null && r.color.a > 0);
        string line = $"{action},{offset},{frame},{side},{figure.FigureId},{figure.GetInstanceID()},{body.GetInstanceID()},{body.sprite?.name},{lo.x},{Screen.height-hi.y},{hi.x-lo.x},{hi.y-lo.y},{drawn}\n";
        File.AppendAllText(Path.Combine(Output, "figures.csv"), line);
    }

    [UnityTearDown]
    public IEnumerator Restore()
    {
        if (ui != null && ui.Match != null) { ui.Match.Menu(); ui.Match.enabled = true; }
        gameView.RestoreSelection();
        yield return gameView.WaitForRestoration();
    }
}
