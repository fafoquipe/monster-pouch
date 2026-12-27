using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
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

public sealed class MapMiniatureRoutePlayTests
{
    static readonly string[] MapPairs = { "lounge", "casino-night", "classic", "royal", "naturalis",
        "aquarion", "geothar", "volkanar", "aireola", "classic" };
    static readonly FieldInfo Version = typeof(MapIrisTransition).GetField("requestVersion", BindingFlags.Instance | BindingFlags.NonPublic);
    static readonly int[] Widths = { 540, 1440 };
    InteractionCaptureGameView view;
    EronyaMapTestAccount account;
    LocalGameUI ui;
    NationArenaScenery scenery;

    [UnitySetUp] public IEnumerator Open()
    {
        account = new EronyaMapTestAccount(50);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        Assert.IsNotNull(ui);
        float deadline = Time.realtimeSinceStartup + 40;
        while ((ui.Match == null || LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive) && Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsNotNull(ui.Match);
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking);
        ui.Match.enabled = false;
        scenery = ui.Match.Mapper.GetComponent<NationArenaScenery>();
        Assert.IsNotNull(scenery);
        var sprites = MapMiniatureArtwork.MapIds.Select(MapMiniatureArtwork.Get).ToArray();
        Assert.AreEqual(9, sprites.Length);
        Assert.IsTrue(sprites.All(sprite => sprite != null));
        Assert.AreEqual(9, sprites.Select(sprite => sprite.texture).Distinct().Count());
    }

    [UnityTearDown] public IEnumerator Close()
    {
        view?.RestoreSelection();
        account?.Dispose();
        if (view != null) yield return view.WaitForRestoration();
        yield return null;
    }

    IEnumerator Resize(int width)
    {
        view = new InteractionCaptureGameView();
        yield return view.Open(width, width == 540 ? 960 : 640);
    }

    [UnityTest] public IEnumerator UseButtonShowsEveryDestination([ValueSource(nameof(Widths))] int width)
    {
        yield return Resize(width);
        foreach (string id in MapPairs.Distinct())
        {
            ui.ShowMapSkins();
            yield return null;
            var style = CardTableTheme.FromMapId(id);
            var use = MapGalleryTestAccess.Inspect(ui, style);
            yield return null; // The player taps after the detail sheet has been presented.
            Assert.IsTrue(use != null && use.interactable, id);
            if (Casino(id)) yield return Capture("selector", id, "detail");
            Canvas.ForceUpdateCanvases();
            var rect = (RectTransform)use.transform;
            var pointer = new PointerEventData(EventSystem.current) {
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center))
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.IsNotEmpty(hits, id);
            Assert.AreSame(use, hits[0].gameObject.GetComponentInParent<Button>(), "Use tap in " + id + " hit " + hits[0].gameObject.name);
            ExecuteEvents.ExecuteHierarchy(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);
            yield return Observe("selector", id, true);
            Assert.AreEqual(style, CardTableTheme.Current);
        }
    }

    [UnityTest] public IEnumerator LocalRoundsShowEveryDestination([ValueSource(nameof(Widths))] int width) => RoundRoutes(false, BoardSide.Blue, width);
    [UnityTest] public IEnumerator HostRoundsShowEveryDestination([ValueSource(nameof(Widths))] int width) => RoundRoutes(true, BoardSide.Blue, width);
    [UnityTest] public IEnumerator GuestRoundsShowEveryDestination([ValueSource(nameof(Widths))] int width) => RoundRoutes(true, BoardSide.Red, width);

    IEnumerator RoundRoutes(bool online, BoardSide side, int width)
    {
        yield return Resize(width);
        var match = ui.Match;
        var preference = CardTableTheme.Current;
        string route = online ? (side == BoardSide.Blue ? "host" : "guest") : "local";
        for (int i = 0; i < MapPairs.Length; i += 2)
        {
            string host = MapPairs[i], guest = MapPairs[i + 1];
            bool started = online
                ? match.StartOnlineMatch(side, "bugaloo", new[] { "stein" }, "popow", new[] { "tsu" }, 1163,
                    side == BoardSide.Blue ? host : guest, side == BoardSide.Blue ? guest : host)
                : match.StartMatch("bugaloo", new[] { "stein" }, 1163, host, guest);
            Assert.IsTrue(started, match.Notice);
            Assert.AreEqual(side == BoardSide.Red, match.Mapper.Flipped);
            AssertRivalHistory(match);
            ui.RenderPage();
            if (ui.MapTransitionActive) yield return Observe(route, host, false);
            Assert.AreEqual(host, scenery.Artwork.NationId);
            foreach (var destination in new[] { guest, host })
            {
                FinishRound(match);
                AssertRivalHistory(match);
                Assert.AreEqual(destination, match.RoundMap);
                ui.RenderPage();
                yield return Observe(route, destination, i == 0);
                Assert.AreEqual(preference, CardTableTheme.Current);
            }
            match.Menu();
        }
    }

    static void AssertRivalHistory(MatchController match)
    {
        if (!match.IsOnline) return;
        var positions = new List<PreparationShadowPosition>();
        match.CollectPreparationShadows(match.RivalSide, positions);
        if (match.Round == 1) Assert.IsEmpty(positions, "The first online map must not expose a rival formation.");
        else
        {
            Assert.IsNotEmpty(positions, "A completed real round must provide a historical formation for map transitions.");
            CollectionAssert.AreEquivalent(match.PreviousOpponent.Select(e => e.Position), positions.Select(p => p.Cell));
            CollectionAssert.AreEquivalent(match.PreviousOpponent.Select(e => e.UnitId), positions.Select(p => p.FigureId));
        }
    }

    static void FinishRound(MatchController match)
    {
        if (match.IsOnline)
        {
            Assert.IsTrue(match.SetReady(true));
            match.SetOpponentReady();
            Assert.IsTrue(match.RevealOpponent(Array.Empty<PreparationCommand>(), match.Round));
            Assert.IsTrue(match.StartOnlineCombat(match.Round));
        }
        else match.Ready();
        for (int i = 0; i < 1000 && match.Phase == MatchPhase.Combat; i++) match.Advance(.1f);
        Assert.AreEqual(MatchPhase.RoundResult, match.Phase);
        if (match.IsOnline) Assert.IsTrue(match.NextOnlineRound(match.Round));
        else match.NextRound();
    }

    IEnumerator Observe(string route, string id, bool capture)
    {
        var transition = ui.GetComponentsInChildren<MapIrisTransition>(true).Single();
        Assert.IsTrue(transition.IsRunning, route + " " + id);
        var version = Version.GetValue(transition);
        var image = transition.GetComponentsInChildren<Image>().Single();
        Assert.AreSame(MapMiniatureArtwork.Get(id), image.sprite);
        Assert.IsTrue(image.preserveAspect);
        ui.RenderPage();
        var figures = route == "selector" ? Array.Empty<UnitPresentation>() : FiguresOnBoard();
        bool sawMiniature = false;
        var endOfFrame = new WaitForEndOfFrame();
        float deadline = Time.realtimeSinceStartup + 30;
        do
        {
            yield return Application.isBatchMode ? null : endOfFrame;
            foreach (var figure in figures) AssertFigureDrawn(figure);
            if (!sawMiniature && transition.IsCovered)
            {
                Assert.AreEqual(1f, image.color.a, .001f);
                AssertCenteredAndUncropped(image);
                if (capture && Casino(id) && !Application.isBatchMode) SaveFrame(route, id, "miniature");
                sawMiniature = true;
            }
        } while (transition.IsRunning && Time.realtimeSinceStartup < deadline);
        Assert.IsTrue(sawMiniature, id);
        Assert.IsFalse(transition.IsRunning);
        Assert.AreEqual(id, scenery.Artwork.NationId);
        ui.RenderPage();
        yield return null;
        Assert.AreEqual(version, Version.GetValue(transition), "A page redraw started a second transition.");
        Assert.IsFalse(ui.MapTransitionActive);
        if (capture && Casino(id) && route != "selector") yield return Capture(route, id, "field");
    }

    UnitPresentation[] FiguresOnBoard()
    {
        var allies = ui.Match.Actors.Values.Where(a => a.Side == ui.Match.LocalSide)
            .Select(a => a.GetComponent<UnitPresentation>()).ToArray();
        var echoes = ui.CanvasRoot.GetComponentsInChildren<OpponentEchoView>();
        var rivals = echoes.Select(v => v.Figure).ToArray();
        Assert.IsNotEmpty(allies);
        if (ui.Match.IsOnline && ui.Match.Round == 1)
            Assert.IsEmpty(rivals, "The initial online transition must keep the rival formation private.");
        else
        {
            Assert.IsNotEmpty(rivals);
            if (ui.Match.IsOnline)
            {
                CollectionAssert.AreEquivalent(ui.Match.PreviousOpponent.Select(e => e.Position), echoes.Select(v => v.SnapshotPosition));
                CollectionAssert.AreEquivalent(ui.Match.PreviousOpponent.Select(e => e.UnitId), echoes.Select(v => v.UnitId));
                Assert.IsTrue(rivals.All(f => f != null && f.GetComponent<MonsterPouch.Gameplay.Units.BattleUnit>() == null),
                    "Map transitions must retain detached historical figures, not reveal live rival actors.");
            }
        }
        return allies.Concat(rivals).Distinct().ToArray();
    }

    void AssertFigureDrawn(UnitPresentation figure)
    {
        Assert.IsTrue(figure != null && figure.gameObject.activeInHierarchy, "A field change removed a visible figure.");
        bool drawn = figure.GetComponentsInChildren<SpriteRenderer>().Any(r =>
            r != figure.ContactShadowRenderer && r.enabled && !r.forceRenderingOff && r.sprite != null && r.color.a > 0 &&
            r.sortingOrder > 18 && // The playable cells draw at order 18.
            ui.GameCamera.pixelRect.Contains(ui.GameCamera.WorldToScreenPoint(r.bounds.center)));
        Assert.IsTrue(drawn, figure.FigureId + " disappeared on frame " + Time.frameCount);
    }

    static void AssertCenteredAndUncropped(Image image)
    {
        var corners = new Vector3[4];
        image.rectTransform.GetWorldCorners(corners);
        Vector2 min = RectTransformUtility.WorldToScreenPoint(null, corners[0]);
        Vector2 max = RectTransformUtility.WorldToScreenPoint(null, corners[2]);
        Assert.That(min.x, Is.GreaterThanOrEqualTo(0));
        Assert.That(min.y, Is.GreaterThanOrEqualTo(0));
        Assert.That(max.x, Is.LessThanOrEqualTo((float)Screen.width));
        Assert.That(max.y, Is.LessThanOrEqualTo((float)Screen.height));
        Assert.AreEqual(Screen.width * .5f, (min.x + max.x) * .5f, 1f);
        Assert.AreEqual(Screen.height * .5f, (min.y + max.y) * .5f, 1f);
        Assert.AreEqual(max.x - min.x, max.y - min.y, 1f);
        Assert.AreEqual(Mathf.Min(Screen.width, Screen.height) * 260f / 540f, max.x - min.x, 2f);
    }

    static bool Casino(string id) => id == "lounge" || id == "casino-night";

    static IEnumerator Capture(string route, string id, string phase)
    {
        if (Application.isBatchMode) yield break;
        yield return new WaitForEndOfFrame();
        SaveFrame(route, id, phase);
    }

    static void SaveFrame(string route, string id, string phase)
    {
        var frame = ScreenCapture.CaptureScreenshotAsTexture();
        try
        {
            string directory = Path.GetFullPath("Logs/local-validation/miniature-routes/" + Screen.width + "x" + Screen.height);
            Directory.CreateDirectory(directory);
            File.WriteAllBytes(Path.Combine(directory, route + "-" + id + "-" + phase + ".png"), frame.EncodeToPNG());
        }
        finally { Object.Destroy(frame); }
    }
}
