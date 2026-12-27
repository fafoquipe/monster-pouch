using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed class EronyaFrenzyAlarmStickerPlayTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    LobbyRedesignPlayTests fixture;
    LocalGameUI ui;
    MatchController Match => ui.Match;
    float previousScale;

    // Reuse the lobby suite's disposable account, native Game view and real scene.
    // Disable automatic stepping so that screenshots and frame rate cannot move the clock.
    [UnitySetUp] public IEnumerator Load()
    {
        previousScale = Time.timeScale;
        fixture = new LobbyRedesignPlayTests();
        fixture.Setup();
        var type = typeof(LobbyRedesignPlayTests);
        yield return (IEnumerator)type.GetMethod("Load", Hidden).Invoke(fixture, new object[] { true });
        ui = (LocalGameUI)type.GetField("ui", Hidden).GetValue(fixture);
        ui.CloseModal();
        Assert.IsFalse(Match.enabled);
        Assert.AreNotSame(Resources.Load<MatchConfig>("MonsterPouch/MatchConfig"), Match.Config);
        Match.Config.Frenzy.Enabled = true;
        Match.Config.Frenzy.DurationSeconds = 5;
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        try
        {
            if (ui != null && Match.Paused) Match.Pause(false);
            yield return fixture.Cleanup();
        }
        finally { Time.timeScale = previousScale; }
    }

    void ShortClock(int ticks = 80)
    {
        Assert.AreEqual(MatchPhase.Combat, Match.Phase);
        typeof(CombatSimulation).GetProperty("TimeoutTickLimit", Hidden).SetValue(Match.Simulation, ticks);
    }

    IEnumerator LocalCombat(bool decisive = false)
    {
        Assert.IsTrue(Match.StartMatch("alveyr", new[] { "palista" }, 10429, "naturalis", "naturalis"), Match.Notice);
        yield return null;
        yield return null;
        float until = Time.realtimeSinceStartup + 40f;
        while ((ui.MapTransitionActive || LoadingArtworkScreen.IsBlocking || Match.RoundIntroductionPending)
            && Time.realtimeSinceStartup < until) yield return null;
        Assert.AreEqual(MatchPhase.Preparation, Match.Phase);
        Assert.IsNull(Sticker);
        if (decisive)
        {
            typeof(MatchController).GetProperty("PlayerWins").SetValue(Match, Match.WinsToWin - 1);
            typeof(MatchController).GetProperty("BotWins").SetValue(Match, Match.WinsToWin - 1);
        }
        Match.Ready();
        ShortClock();
        yield return null;
    }

    Image Sticker => ui.CanvasRoot.GetComponentsInChildren<Image>()
        .SingleOrDefault(i => i.name == "Frenzy alarm sticker" && i.isActiveAndEnabled);

    static void CheckPlacementAndInput(Image image)
    {
        Assert.IsNotNull(image);
        Assert.AreSame(Resources.Load<Sprite>("MonsterPouch/UI/Lobby/eronya-frenzy-alarm-sticker"), image.sprite);
        Assert.IsNotNull(image.sprite);
        Assert.LessOrEqual(Mathf.Max(image.sprite.texture.width, image.sprite.texture.height), 512);
        Assert.IsTrue(image.preserveAspect);
        Assert.IsFalse(image.raycastTarget);
        Canvas.ForceUpdateCanvases();
        var rect = image.rectTransform;
        var hud = (RectTransform)rect.parent;
        Assert.AreEqual("Battle safe HUD", hud.name);
        Assert.That(rect.rect.width * rect.localScale.x / hud.rect.width, Is.InRange(.15f, .31f));
        Vector2 center = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center));
        Assert.Less(Vector2.Distance(center, Screen.safeArea.center), Screen.safeArea.width * .02f);
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        foreach (var point in corners)
            Assert.IsTrue(Screen.safeArea.Contains(RectTransformUtility.WorldToScreenPoint(null, point)));
        var hits = new List<RaycastResult>();
        var events = EventSystem.current;
        Assert.IsNotNull(events);
        events.RaycastAll(new PointerEventData(events) { position = center }, hits);
        Assert.IsFalse(hits.Any(h => h.gameObject.transform.IsChildOf(rect)));
    }

    static IEnumerator Capture(string pose)
    {
        string directory = Environment.GetEnvironmentVariable("MONSTER_POUCH_MAP_GALLERY_CAPTURES");
        if (string.IsNullOrWhiteSpace(directory)) yield break;
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "qa16-frenzy-" + pose + ".png");
        var previous = File.GetLastWriteTimeUtc(path);
        Canvas.ForceUpdateCanvases();
        ScreenCapture.CaptureScreenshot(path);
        for (int frame = 0; frame < 180; frame++)
        {
            yield return null;
            if (File.Exists(path) && File.GetLastWriteTimeUtc(path) > previous && new FileInfo(path).Length > 1024)
                yield break;
        }
        Assert.Fail("Missing frenzy capture " + path);
    }

    [UnityTest] public IEnumerator DecisiveSceneryWaitsForFrenzyThenRingsAndFadesAt1800ms()
    {
        yield return LocalCombat(true);
        Match.Advance(2.95f);
        yield return null;
        Assert.IsFalse(Match.Simulation.Frenzy.IsActive);
        Assert.IsNull(Sticker);

        Match.Advance(.10f);
        yield return null;
        Assert.IsTrue(Match.Simulation.Frenzy.IsActive);
        Assert.IsNotNull(Sticker);
        Assert.That(Sticker.color.a, Is.InRange(.40f, .60f));
        Assert.Less(Sticker.rectTransform.localScale.x, 1f);
        Match.Advance(.11f);
        yield return null;
        Assert.Greater(Sticker.rectTransform.localScale.x, 1.08f);
        CheckPlacementAndInput(Sticker);
        yield return Capture("pop");

        Match.Advance(.16f);
        yield return null;
        Assert.AreEqual(1f, Sticker.color.a, .001f);
        Assert.AreEqual(1f, Sticker.rectTransform.localScale.x, .001f);
        var right = Sticker.rectTransform.localRotation;
        var firstImpact = Sticker.rectTransform.anchoredPosition;
        yield return Capture("ring");
        Match.Advance(.07f);
        yield return null;
        Assert.Greater(Quaternion.Angle(right, Sticker.rectTransform.localRotation), 12f);
        Assert.Greater(Sticker.rectTransform.anchoredPosition.x - firstImpact.x, Sticker.rectTransform.rect.width * .035f);
        Assert.Greater(firstImpact.y, 0f);
        Match.Advance(.50f);
        yield return null;
        Assert.Less(Quaternion.Angle(Quaternion.identity, Sticker.rectTransform.localRotation), 3f);
        Match.Advance(.26f);
        yield return null;
        Assert.Greater(Quaternion.Angle(Quaternion.identity, Sticker.rectTransform.localRotation), 6f);
        Match.Advance(.46f);
        yield return null;
        Assert.That(Sticker.color.a, Is.InRange(.40f, .60f));
        yield return Capture("fade");
        Match.Advance(.18f);
        yield return null;
        Assert.IsNotNull(Sticker);
        Match.Advance(.01f);
        yield return null;
        Assert.AreEqual(1.8f, Match.Simulation.Frenzy.ElapsedSeconds, .001f);
        Assert.IsNull(Sticker);
        Assert.IsTrue(Match.Simulation.Frenzy.IsActive);
        Assert.AreEqual(0, ui.GetComponent<PhaseCountdownHud>().VisibleNumber);
        ui.RenderPage();
        yield return null;
        Assert.IsNull(Sticker);
        yield return Capture("clear");
    }

    [UnityTest] public IEnumerator PauseAndResizePreserveThePoseAndAnEarlyVictoryClearsIt()
    {
        yield return LocalCombat();
        Match.Advance(3.32f);
        yield return null;
        CheckPlacementAndInput(Sticker);
        var pose = Sticker.rectTransform.localRotation;
        Match.Pause(true);
        Match.Advance(2.5f);
        yield return null;
        yield return (IEnumerator)typeof(LobbyRedesignPlayTests).GetMethod("Resize", Hidden)
            .Invoke(fixture, new object[] { 540, 960 });
        CheckPlacementAndInput(Sticker);
        Assert.AreEqual(pose, Sticker.rectTransform.localRotation);
        Match.Pause(false);
        Match.Advance(.07f);
        yield return null;
        Assert.Greater(Quaternion.Angle(pose, Sticker.rectTransform.localRotation), 12f);
        foreach (var enemy in Match.Actors.Values.Where(a => a.Side == Match.RivalSide).ToArray())
            enemy.ApplyDamage(enemy.CurrentHealth);
        Match.Advance(.2f);
        yield return null;
        Assert.AreEqual(MatchPhase.RoundResult, Match.Phase);
        Assert.IsNull(Sticker);
    }

    [UnityTest] public IEnumerator AuthorityFreezeAndReinstallCannotReplayTheSameRound()
    {
        const string session = "baef1234567890abcdef1234567890ab";
        Bo5Loadout Team(string hero) => new Bo5Loadout
            { Monster = hero, Whelps = new[] { "tsu" }, Access = AbilityAccessSnapshot.Unrestricted };
        using (var replay = new Bo5MatchReplay(Match.Config, 417, Team("bugaloo"), Team("sepora"), session,
            EronyaMechanics.Version, EronyaAbilityParameters.Signature, new string('a', 64), "mp-test-v2", "fixture-epoch"))
        {
            var input = new Bo5RoundInput { InputId = "round-1", Round = 1, PreparationTicks = 0 };
            void Install(Bo5RoundInput round, int blue, int red)
            {
                Assert.IsTrue(Match.InstallAuthorityPreparation(replay.CreatePreparationView(round),
                    blue, red, 417, BoardSide.Blue, session, "classic", "classic"));
                Assert.IsTrue(Match.StartAuthorityCombat(round.Round));
                ShortClock(50);
                Match.Advance(.32f);
                Assert.IsTrue(Match.Simulation.Frenzy.IsActive);
                ui.RenderPage();
            }
            Install(input, 0, 0);
            yield return null;
            Assert.IsNotNull(Sticker);
            var pose = Sticker.rectTransform.localRotation;
            Match.SetAuthorityAvailability(true, false, 0);
            Match.Advance(.5f);
            yield return null;
            Assert.AreEqual(pose, Sticker.rectTransform.localRotation);
            Match.SetAuthorityAvailability(false, false, 0);
            Match.Advance(.7f);
            yield return null;
            Assert.IsNotNull(Sticker);
            Install(input, 0, 0);
            yield return null;
            Assert.IsNull(Sticker, "A replaced simulation rewound an already presented warning.");
            var result = replay.RunRound(input);
            Install(new Bo5RoundInput { InputId = "round-2", Round = 2, PreviousResultTicks = result.ResultTicks },
                result.BlueWins, result.RedWins);
            yield return null;
            Assert.IsNotNull(Sticker);
            Match.Menu();
            yield return null;
            yield return null;
            Assert.IsNull(Sticker);
        }
    }

    [UnityTest] public IEnumerator LateHudSkipsTheExpiredWindow()
    {
        yield return LocalCombat();
        Match.Advance(5.30f);
        Assert.IsTrue(Match.Simulation.Frenzy.IsActive);
        ui.RenderPage();
        yield return null;
        Assert.IsNull(Sticker);
        Match.Advance(.20f);
        yield return null;
        Assert.IsNull(Sticker);
    }
}
