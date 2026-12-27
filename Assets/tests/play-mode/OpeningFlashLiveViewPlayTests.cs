using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

// Exercises LocalGameUI.CreateVisual, not a manually bound presentation component.
public sealed class OpeningFlashLiveViewPlayTests
{
    const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    EronyaMapTestAccount account;
    LocalGameUI ui;
    BattleUnit observedActor;
    int releases;
    void ObserveFlash(BattleUnit actor, string effect)
    { if (actor == observedActor && effect == "tauris-mark") releases++; }

    [UnitySetUp] public IEnumerator Setup()
    {
        account = new EronyaMapTestAccount(0);
        yield return SceneManager.LoadSceneAsync("Assets/Scenes/main-scene.unity");
        yield return null;
        ui = Object.FindFirstObjectByType<LocalGameUI>();
        Assert.NotNull(ui);
        ui.Match.enabled = false;
        float deadline = Time.realtimeSinceStartup + 25;
        while ((LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive) && Time.realtimeSinceStartup < deadline)
            yield return null;
        Assert.IsFalse(LoadingArtworkScreen.IsBlocking || ui.MapTransitionActive);
    }

    [UnityTearDown] public IEnumerator Cleanup()
    {
        if (ui != null) { ui.Match.AbilityUsed -= ObserveFlash; ui.Match.Menu(); }
        account?.Dispose();
        yield return null;
    }

    [UnityTest] public IEnumerator ClassicFlashReachesRealViewAndReleaseDoesNotRestartASecondCast()
    {
        Assert.IsTrue(ui.Match.StartMatch("tauris", new[] { "atong", "suki", "aky" }, 261126, "classic", "classic"));
        var owned = ui.Match.Player.Monster;
        owned.Tricks[0] = true;
        var ability = owned.Definition.Tricks[0];
        var originalParameters = ability.Parameters;
        try
        {
            Assert.AreEqual("tauris-mark", ability.EffectId);
            ability.Parameters = (originalParameters ?? Array.Empty<AbilityParameter>())
                .Where(p => p.Key != OpeningFlashTiming.ActivationKey && p.Key != "castDuration" && p.Key != "holdDuration" && p.Key != "recoveryDuration")
                .Concat(new[] {
                    new AbilityParameter { Key = OpeningFlashTiming.ActivationKey, Value = .5f },
                    new AbilityParameter { Key = "castDuration", Value = .2f },
                    new AbilityParameter { Key = "holdDuration", Value = 0 },
                    new AbilityParameter { Key = "recoveryDuration", Value = 0 }
                }).ToArray();
            ui.CloseModal();
            ui.Match.Ready();
            Assert.AreEqual(MatchPhase.Combat, ui.Match.Phase);
            var actor = ui.Match.Actors[owned];
            observedActor = actor; releases = 0; ui.Match.AbilityUsed += ObserveFlash;
            Assert.IsFalse(actor.BaseStats.UsesEronyaRules, "This regression must exercise a classic-rule actor.");
            var view = actor.GetComponent<UnitPresentation>();
            Assert.NotNull(view);
            Assert.NotNull(typeof(UnitPresentation).GetField("actionPreparationSource", Hidden).GetValue(view),
                "The real LocalGameUI view must receive its Flash sampler.");
            ui.Match.Advance(.4f);
            typeof(UnitPresentation).GetMethod("ReadActionPreparation", Hidden).Invoke(view, null);
            var preparation = (CombatActionPreparation)typeof(UnitPresentation).GetField("actionPreparation", Hidden).GetValue(view);
            Assert.AreSame(actor, preparation.Source);
            Assert.IsTrue(preparation.IsOpeningFlash);
            actor.GetType().GetProperty("IsStunned").SetValue(actor, true);
            typeof(UnitPresentation).GetMethod("ReadActionPreparation", Hidden).Invoke(view, null);
            preparation = (CombatActionPreparation)typeof(UnitPresentation).GetField("actionPreparation", Hidden).GetValue(view);
            Assert.IsNull(preparation.Source, "A stunned body cannot keep the Flash anticipation pose sample.");
            actor.GetType().GetProperty("IsStunned").SetValue(actor, false);
            ui.Match.Advance(.1f);
            Assert.AreEqual(1, releases, "The real opening Flash must actually activate at its deadline.");
            Assert.IsFalse((bool)typeof(UnitPresentation).GetField("specialActive", Hidden).GetValue(view));
            Assert.IsNull(typeof(UnitPresentation).GetField("authoredReaction", Hidden).GetValue(view),
                "The release event must not start another authored windup when hold and recovery are zero.");
            yield return null;
            Assert.IsFalse((bool)typeof(UnitPresentation).GetField("specialActive", Hidden).GetValue(view));
            Assert.IsNull(typeof(UnitPresentation).GetField("authoredReaction", Hidden).GetValue(view));
        }
        finally { ability.Parameters = originalParameters; }
        yield return null;
    }
}
