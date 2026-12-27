using System;
using System.Collections;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UI;

public sealed partial class AbilitySummaryCardsPlayTests
{
    [UnityTest]
    public IEnumerator BrolGroveClockAndEmergenceFollowRealPlantingTicks()
    {
        var match = ui.Match;
        Assert.IsTrue(match.StartMatch("alveyr", new[] { "arboreo" }, 22671, "naturalis", "naturalis"), match.Notice);
        match.Player.AddCombatCoins(100);
        int slot = Enumerable.Range(0, match.Player.Offers.Count).First(i => match.Player.Offers[i]?.UnitId == "arboreo");
        Assert.IsTrue(match.BuyAndPlace(slot, match.Player.Offers[slot].Token, match.Board.GetCell(1, 7)), match.Notice);
        var owner = match.Player.Owned["arboreo"];
        owner.Tricks[2] = true;
        var limit = owner.Definition.Tricks[2].Parameters.Single(p => p.Key == "maxTrees");
        float originalLimit = limit.Value;
        try
        {
            limit.Value = 2; // Reach the cap and reopen a vacancy during an ordinary round.
            match.Ready();
            Assert.AreEqual(MatchPhase.Combat, match.Phase);
            var sim = match.Simulation;
            var brol = match.Actors[owner];
            var origin = brol.CurrentCell;
            foreach (var actor in match.Actors.Values)
                typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor, true);
            yield return null;
            float deadline = Time.realtimeSinceStartup + 15;
            while ((ui.AreRoundArrivalsInProgress || ui.MapTransitionActive || LoadingArtworkScreen.IsBlocking) &&
                Time.realtimeSinceStartup < deadline) yield return null;
            Assert.IsFalse(ui.AreRoundArrivalsInProgress || ui.MapTransitionActive || LoadingArtworkScreen.IsBlocking);
            match.Advance(1.1f);
            Assert.IsNull(ActiveGroveClock());
            brol.ApplyDamage(10000);
            match.Advance(CombatSimulation.TickDuration);
            Assert.IsTrue(sim.TryGetBrolGrowthCountdown(brol, out float remaining, out float interval));
            Assert.AreEqual(interval, remaining, .001f);
            var first = sim.CombatOnlyUnits.Single(u => u.BaseStats.DefinitionId == BrolReworkDefinition.Tree);
            Assert.AreSame(origin, first.CurrentCell);
            string directory = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Logs/local-validation/brol-grove");
            Directory.CreateDirectory(directory);
            yield return null;
            AssertGroveClock("Player round HUD", Mathf.CeilToInt(interval).ToString());
            // Page rebuilds can replace the side HUD, while another host may retain
            // it across rounds. Exercise the retained-parent path on the actual plate.
            var retained = ActiveGroveClock();
            var readout = typeof(LocalGameUI).GetField("localGrove",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(ui);
            for (int cycle = 0; cycle < 3; cycle++)
            {
                readout.GetType().GetMethod("Clear").Invoke(readout, null);
                yield return null;
                Assert.AreSame(retained, ActiveGroveClock());
                AssertSingleGrovePlate(retained.parent);
            }
            yield return SaveGroveCapture(directory, "01-brol-defeated-clock");

            ui.ShowInspection(owner, false);
            yield return null;
            AssertGroveClock("ability-2", Mathf.CeilToInt(interval).ToString());
            yield return SaveGroveCapture(directory, "02-fourth-ability");
            ui.CloseModal();
            match.Advance(remaining - CombatSimulation.TickDuration);
            yield return null;
            AssertGroveClock("Player round HUD", "1");
            Assert.AreEqual(1, sim.CombatOnlyUnits.Count(u => u.BaseStats.DefinitionId == BrolReworkDefinition.Tree));
            yield return SaveGroveCapture(directory, "03-last-tick");

            match.Pause(true);
            try
            {
                float before = sim.Elapsed;
                match.Advance(.7f);
                yield return null;
                Assert.AreEqual(before, sim.Elapsed);
                AssertGroveClock("Player round HUD", "1");
            }
            finally { match.Pause(false); }

            match.Advance(CombatSimulation.TickDuration);
            Assert.IsTrue(sim.DidBrolGroveGrowThisTick(brol));
            var second = sim.CombatOnlyUnits.Single(u => u.BaseStats.DefinitionId == BrolReworkDefinition.Tree && u != first);
            var cell = second.CurrentCell;
            var point = second.transform.position;
            var hp = second.PreciseHealth;
            var view = second.GetComponent<UnitPresentation>();
            Assert.NotNull(view);
            yield return null;
            AssertGroveClock("Player round HUD", "0");
            Assert.IsFalse(view.Renderer.enabled, "At planting the crown is still below the surface.");
            yield return SaveGroveCapture(directory, "04-zero-planting");

            match.Advance(.2f);
            yield return null;
            Assert.IsNull(ActiveGroveClock(), "There is no pending planting at capacity.");
            Assert.AreSame(cell, second.CurrentCell);
            Assert.AreSame(second, cell.OccupiedBy);
            Assert.AreEqual(point, second.transform.position);
            Assert.AreEqual(hp, second.PreciseHealth);
            Assert.IsTrue(view.Renderer.enabled);
            var full = BrolTreeArtwork.Art.Portrait;
            var half = view.Renderer.sprite;
            Assert.AreSame(full.texture, half.texture);
            Assert.Less(half.rect.height, full.rect.height);
            Assert.AreEqual(full.rect.yMax, half.rect.yMax, .01f);
            yield return SaveGroveCapture(directory, "05-crown-emerging");
            yield return new WaitForSecondsRealtime(.15f);
            Assert.AreSame(half, view.Renderer.sprite, "The disabled controller leaves the presentation clock held.");
            match.Advance(.4f);
            yield return null;
            Assert.AreSame(full, view.Renderer.sprite);
            Assert.AreEqual(point, second.transform.position);
            Assert.AreSame(second, cell.OccupiedBy);
            yield return SaveGroveCapture(directory, "06-planted");

            first.ApplyDamage(10000);
            match.Advance(CombatSimulation.TickDuration);
            yield return null;
            Assert.IsTrue(sim.TryGetBrolGrowthCountdown(brol, out remaining, out interval));
            AssertGroveClock("Player round HUD", Mathf.CeilToInt(remaining).ToString());
            match.Advance(remaining);
            Assert.IsTrue(sim.DidBrolGroveGrowThisTick(brol));
            var third = sim.CombatOnlyUnits.Last(u => u.BaseStats.DefinitionId == BrolReworkDefinition.Tree);
            var dyingView = third.GetComponent<UnitPresentation>();
            match.Advance(.1f);
            third.ApplyDamage(10000);
            match.Advance(.1f);
            yield return null;
            Assert.IsTrue(dyingView.IsDying);
            Assert.AreSame(full, dyingView.Renderer.sprite, "A lethal interruption returns control to the death pose.");

            for (int n = 0; n < 405 && match.Phase == MatchPhase.Combat; n++) match.Advance(.1f);
            yield return null;
            Assert.AreEqual(MatchPhase.RoundResult, match.Phase);
            Assert.IsNull(ActiveGroveClock());
            Assert.IsFalse(sim.TryGetBrolGrowthCountdown(brol, out _, out _));
            yield return SaveGroveCapture(directory, "07-round-ended");

            match.NextRound();
            match.Ready();
            Assert.AreEqual(MatchPhase.Combat, match.Phase);
            foreach (var actor in match.Actors.Values)
                typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget").SetValue(actor, true);
            match.Advance(1.1f);
            match.Actors[owner].ApplyDamage(10000);
            match.Advance(CombatSimulation.TickDuration);
            yield return null;
            yield return null;
            AssertGroveClock("Player round HUD", Mathf.CeilToInt(interval).ToString());
            AssertSingleGrovePlate(ActiveGroveClock().parent);
        }
        finally { limit.Value = originalLimit; }
    }

    RectTransform ActiveGroveClock()
    {
        var visible = ui.CanvasRoot.GetComponentsInChildren<RectTransform>()
            .Where(rt => rt.name == "Brol grove ability clock").ToArray();
        Assert.LessOrEqual(visible.Length, 1, "One Brol has one active ability indicator, including while inspecting it.");
        return visible.SingleOrDefault();
    }

    static void AssertSingleGrovePlate(Transform sideHud)
    {
        Assert.AreEqual(1, sideHud.GetComponentsInChildren<RectTransform>(true)
            .Count(rt => rt.name == "Brol grove ability clock"), "Include hidden plates in the lifecycle count.");
    }

    void AssertGroveClock(string parent, string expected)
    {
        var clock = ActiveGroveClock();
        Assert.NotNull(clock);
        Assert.AreEqual(parent, clock.parent.name);
        Assert.AreEqual(expected, clock.Find("Seconds").GetComponent<Text>().text);
        Assert.NotNull(clock.Find("Clock face/Minute hand"));
        if (parent == "Player round HUD")
        {
            var artwork = clock.Find("art-" + BrolReworkDefinition.Grove)?.GetComponentInChildren<Image>();
            Assert.NotNull(artwork);
            Assert.AreSame(AbilityArtwork.Get(BrolReworkDefinition.Grove), artwork.sprite);
        }
    }

    static IEnumerator SaveGroveCapture(string directory, string step)
    {
        Canvas.ForceUpdateCanvases();
        yield return new WaitForEndOfFrame();
        var shot = ScreenCapture.CaptureScreenshotAsTexture();
        try { File.WriteAllBytes(Path.Combine(directory, step + ".png"), shot.EncodeToPNG()); }
        finally { UnityEngine.Object.DestroyImmediate(shot); }
    }
}
