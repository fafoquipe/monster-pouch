using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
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
    const string WindsEffect = "alveyr-escudo-de-los-vientos";
    const string WindsShield = "aireola-winds";
    const string WindsWave = "alveyr-reflected-wave";

    AlveyrWindsGraphic WindsGraphic(string id) =>
        ui.CanvasRoot.GetComponentsInChildren<AlveyrWindsGraphic>().SingleOrDefault(g => g.name == id);

    UnitStatusBadges WindsHud(BattleUnit unit) =>
        ui.CanvasRoot.GetComponentsInChildren<UnitStatusBadges>(true).Single(h => h.name == "health-" + unit.UnitId);

    CombatBadgeRing WindsTimer(BattleUnit unit) =>
        WindsHud(unit).GetComponentsInChildren<CombatBadgeRing>().SingleOrDefault(r =>
            r.name == "status-" + RuleEffectSymbolCatalog.StatusId(RuleEffectId.ReflectConcentrated));

    static void AssertWindsVisible(AlveyrWindsGraphic graphic)
    {
        Assert.IsNotNull(graphic);
        Assert.IsTrue(graphic.isActiveAndEnabled);
        Assert.IsFalse(graphic.raycastTarget);
        Assert.Greater(graphic.rectTransform.rect.width, 5);
        Canvas.ForceUpdateCanvases();
        Assert.Greater(graphic.canvasRenderer.GetAlpha(), .5f);
        var mesh = graphic.canvasRenderer.GetMesh();
        try { Assert.Greater(mesh.vertexCount, 40, graphic.name); }
        finally { UnityEngine.Object.Destroy(mesh); }
    }

    IEnumerator StartAlveyrWinds(bool incoming = false)
    {
        var m = ui.Match;
        Assert.IsTrue(m.StartMatch("alveyr", new[] { "palista" }, 10429), m.Notice);
        // Fix both enemies without relying on the random bot. Cael attacks from the
        // right. Passive Palista is closer, on the left, and must receive the pulse.
        var bot = new PouchState(m.Config, 3129, "cael", BoardSide.Red, new[] { "palista" });
        Assert.IsTrue(bot.BeginPreparation(1));
        bot.AddCombatCoins(100);
        int slot = Enumerable.Range(0, bot.Offers.Count).First(i => bot.Offers[i]?.UnitId == "palista");
        var free = m.Config.RedDeployment.First(cell => cell != bot.Monster.Deployment);
        Assert.IsTrue(bot.TryBuyAndPlace(slot, bot.Offers[slot].Token, UnitLocation.Field, free, out var reason), reason);
        typeof(MatchController).GetProperty("Bot").SetValue(m, bot);
        m.Ready();
        Assert.AreEqual(MatchPhase.Combat, m.Phase);
        float deadline = Time.realtimeSinceStartup + 15;
        while ((ui.AreRoundArrivalsInProgress || ui.MapTransitionActive || LoadingArtworkScreen.IsBlocking) &&
            Time.realtimeSinceStartup < deadline) yield return null;
        Assert.IsFalse(ui.AreRoundArrivalsInProgress || ui.MapTransitionActive || LoadingArtworkScreen.IsBlocking);
        var source = m.Actors[m.Player.Monster];
        var target = m.Actors[bot.Owned["palista"]];
        var shooter = m.Actors[bot.Monster];
        var passive = typeof(BattleUnit).GetProperty("IsPassiveTrainingTarget");
        passive.SetValue(target, true);
        passive.SetValue(shooter, true);
        foreach (var unit in new[] { source, target, shooter }) Assert.IsTrue(m.Board.ReleaseUnit(unit));
        foreach (var entry in new[] { (actor: source, x: 2), (actor: target, x: 1), (actor: shooter, x: 4) })
        {
            Assert.IsTrue(m.Board.TryOccupyCell(entry.actor, entry.x, 5));
            entry.actor.GetComponent<UnitPresentation>().SnapToCell();
        }

        // Only mutate this actor's private copy of the balance. The edited area
        // replaces the old AreaEffect notification that used to start the shield.
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var areas = (Dictionary<string, AbilityAreaDefinition>)typeof(UnitStats).GetField("abilityAreas", hidden).GetValue(source.BaseStats);
        areas[WindsEffect] = new AbilityAreaDefinition { Shape = AbilityAreaShape.Square, SquareSize = 5, IncludeCenter = true };
        if (!incoming)
        {
            var values = (Dictionary<string, float>)typeof(UnitStats).GetField("abilityValues", hidden).GetValue(source.BaseStats);
            values[WindsEffect + ":duration"] = 4.2f;
        }
        Assert.IsNull(WindsGraphic(WindsShield));
        Assert.IsNull(WindsTimer(source));
        source.AddEnergy(source.BaseStats.EnergyMax);
        for (int i = 0; i < 300 && !m.Simulation.TryCaptureAireolaWinds(source, out _); i++)
        {
            m.Advance(.02f);
            yield return null;
        }
        Assert.IsTrue(m.Simulation.TryCaptureAireolaWinds(source, out _), "Use an actual scheduled Super.");
        if (incoming) passive.SetValue(shooter, false);
        yield return null;
    }

    [UnityTest] public IEnumerator AlveyrWindsShieldAndHudFollowTheSuperThroughBasics()
    {
        yield return StartAlveyrWinds();
        var m = ui.Match;
        var source = m.Actors[m.Player.Monster];
        var shield = WindsGraphic(WindsShield);
        AssertWindsVisible(shield);
        var crest = shield.GetComponentInChildren<Image>();
        Assert.IsNotNull(crest.sprite);
        Assert.AreSame(AbilityArtwork.Get("alveyr", "main"), crest.sprite);
        Assert.IsTrue(crest.isActiveAndEnabled);
        var ring = WindsTimer(source);
        Assert.IsNotNull(ring);
        Assert.AreSame(RuleEffectHudIcons.Small(RuleEffectId.ReflectConcentrated), ring.GetComponentInChildren<Image>().sprite);
        Assert.IsTrue(m.Simulation.TryCaptureAireolaWinds(source, out var initial));
        Assert.AreEqual(42, initial.ExpiresTick - initial.AppliedTick);
        Assert.That(ring.RemainingFraction, Is.EqualTo(1).Within(.001f));
        int basics = 0;
        System.Action<BattleUnit, BattleUnit, int> track = (unit, victim, amount) =>
        {
            var hit = m.Simulation.CurrentImpactPresentation;
            if (unit == source && hit != null && hit.IsBasic && hit.Applied &&
                m.Simulation.TryCaptureAireolaWinds(source, out _)) basics++;
        };
        m.Impacted += track;
        try
        {
            for (int i = 1; i <= 41; i++)
            {
                m.Advance(.1f);
                yield return null;
                Assert.AreSame(shield, WindsGraphic(WindsShield), "The basic never replaces the guard.");
                Assert.IsNull(WindsGraphic(WindsWave), "A basic is not a reflection.");
                if (i == 21)
                {
                    var hud = WindsHud(source);
                    hud.enabled = false;
                    hud.enabled = true;
                    hud.Refresh(m.Simulation, source);
                    var guard = hud.GetComponentsInChildren<CombatBadgeRing>().Single(b => b.name == "status-damage-reduction");
                    Assert.That(guard.RemainingFraction, Is.EqualTo(.5f).Within(.001f));
                    yield return CaptureSuperView("alveyr-shield");
                }
                Assert.That(WindsTimer(source).RemainingFraction, Is.EqualTo((42 - i) / 42f).Within(.001f), "Tick " + i);
            }
            Assert.GreaterOrEqual(basics, 1, "Alveyr has to land a real basic under the shield.");
            m.Advance(.1f);
            yield return null;
            yield return null;
            Assert.IsFalse(m.Simulation.TryCaptureAireolaWinds(source, out _));
            Assert.IsNull(WindsGraphic(WindsShield));
            Assert.IsNull(WindsTimer(source));
        }
        finally { m.Impacted -= track; m.Menu(); }
    }

    [UnityTest] public IEnumerator AlveyrWindsWaveFollowsNearestRecipientAndFreezesOnPause()
    {
        yield return StartAlveyrWinds(true);
        var m = ui.Match;
        var source = m.Actors[m.Player.Monster];
        var target = m.Actors[m.Bot.Owned["palista"]];
        var shooter = m.Actors[m.Bot.Monster];
        int reflected = 0;
        BattleUnit recipient = null;
        System.Action<BattleUnit, BattleUnit, int> track = (unit, victim, amount) =>
        {
            var hit = m.Simulation.CurrentImpactPresentation;
            if (unit == source && hit != null && hit.Applied && hit.EffectId == WindsEffect)
            {
                reflected++;
                recipient = victim;
            }
        };
        m.Impacted += track;
        try
        {
            for (int i = 0; i < 240 && reflected == 0; i++) { m.Advance(.02f); yield return null; }
            Assert.AreEqual(1, reflected);
            Assert.AreSame(target, recipient);
            var wave = WindsGraphic(WindsWave);
            AssertWindsVisible(wave);
            var start = wave.rectTransform.anchoredPosition;
            m.Advance(.08f);
            yield return null;
            yield return null;
            Assert.AreSame(wave, WindsGraphic(WindsWave));
            Vector2 ToActor(BattleUnit actor)
            {
                var screen = ui.GameCamera.WorldToScreenPoint(ProjectileVisualTarget.Center(actor).Sample());
                RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)wave.transform.parent, screen, null, out var point);
                return point;
            }
            var current = wave.rectTransform.anchoredPosition;
            Assert.Greater(Vector2.Distance(start, current), 1);
            Assert.Less(Vector2.Distance(current, ToActor(target)), Vector2.Distance(start, ToActor(target)));
            Assert.Greater(Vector2.Distance(current, ToActor(shooter)), Vector2.Distance(start, ToActor(shooter)));
            Assert.Greater(Vector2.Dot(wave.rectTransform.right, (ToActor(target) - current).normalized), .97f);
            m.Pause(true);
            var time = WindsTimer(source).RemainingFraction;
            var hp = target.PreciseHealth;
            m.Advance(.8f);
            yield return null;
            yield return null;
            Assert.AreEqual(current, wave.rectTransform.anchoredPosition);
            Assert.AreEqual(time, WindsTimer(source).RemainingFraction);
            Assert.AreEqual(hp, target.PreciseHealth);
            m.Pause(false);
            yield return CaptureSuperView("alveyr-wave");
            m.Advance(.34f);
            yield return null;
            yield return null;
            Assert.IsNull(WindsGraphic(WindsWave));
            AssertWindsVisible(WindsGraphic(WindsShield));
            Assert.AreEqual(1, reflected, "The visual must never publish another hit.");
        }
        finally { m.Impacted -= track; m.Pause(false); m.Menu(); }
        yield return null;
        yield return null;
        Assert.IsNull(WindsGraphic(WindsShield));
        Assert.IsNull(WindsGraphic(WindsWave));
    }

    [UnityTest] public IEnumerator AlveyrWindsResetAndExitRemoveBothEffects()
    {
        yield return StartAlveyrWinds(true);
        var m = ui.Match;
        try
        {
            var source = m.Actors[m.Player.Monster];
            for (int i = 0; i < 240 && WindsGraphic(WindsWave) == null; i++) { m.Advance(.02f); yield return null; }
            AssertWindsVisible(WindsGraphic(WindsWave));
            AssertWindsVisible(WindsGraphic(WindsShield));
            m.Actors[m.Bot.Owned["palista"]].ResetForCombat();
            yield return null;
            yield return null;
            Assert.IsNull(WindsGraphic(WindsWave));
            AssertWindsVisible(WindsGraphic(WindsShield));
            source.ApplyDamage(10000);
            Assert.IsFalse(source.IsAlive);
            yield return null;
            yield return null;
            Assert.IsNull(WindsGraphic(WindsShield));
            Assert.IsNull(WindsTimer(source));
        }
        finally { m.Menu(); }
        yield return null;
        yield return null;
        Assert.IsNull(WindsGraphic(WindsShield));
        Assert.IsNull(WindsGraphic(WindsWave));
    }
}
