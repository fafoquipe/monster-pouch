using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class BuguiRetargetCadenceTests
    {
        sealed class Shot
        {
            public BattleUnit Source, Target;
            public float Started, Windup, Release;
        }

        readonly List<GameObject> objects = new List<GameObject>();
        readonly List<Shot> shots = new List<Shot>();
        readonly List<float> replacementImpacts = new List<float>();
        BoardManager board;
        CombatSimulation simulation;
        MatchConfig config;
        readonly List<UnitDefinition> definitions = new List<UnitDefinition>();

        [SetUp] public void Setup()
        {
            var go = new GameObject("bugui-cadence-board"); objects.Add(go);
            board = go.AddComponent<BoardManager>(); board.BuildBoard();
            shots.Clear(); replacementImpacts.Clear(); definitions.Clear();
        }

        [TearDown] public void Cleanup()
        {
            simulation?.Stop();
            if (config != null) Object.DestroyImmediate(config);
            for (int i = objects.Count - 1; i >= 0; i--)
                if (objects[i] != null) Object.DestroyImmediate(objects[i]);
            objects.Clear();
        }

        BattleUnit Unit(string name, UnitDefinition definition, int x, int y, BoardSide side, bool unlimited = false)
        {
            definitions.Add(definition);
            var go = new GameObject(name); objects.Add(go);
            var unit = go.AddComponent<WhelpUnit>();
            var owned = new OwnedUnit(definition); if (unlimited) owned.Tricks[1] = true;
            unit.Initialize(name, side, UnitStats.FromDefinition(definition, owned));
            Assert.IsTrue(board.TryOccupyCell(unit, x, y)); return unit;
        }

        BattleUnit Bugui(string name, int x, int y, int iq = 10, float windup = .4f, float interval = 1.1f)
        {
            var definition = DocumentedRoster.CreateBugui();
            definition.Damage = 1; definition.MaxHealth = 10000; definition.AttackRange = 3;
            definition.AttackWindup = windup; definition.AttackInterval = interval;
            definition.BaseAbility.Parameters.Single(p => p.Key == "initialInterval").Value = interval;
            definition.ProjectileSpeed = 10; definition.MoveInterval = .1f; definition.IQSpeed = iq;
            return Unit(name, definition, x, y, BoardSide.Blue, true);
        }

        BattleUnit Target(string name, int x, int y) => Unit(name, new UnitDefinition {
            Id = name, MaxHealth = 10000, Damage = 0, AttackRange = 9,
            AttackInterval = 100, AttackWindup = .1f, MoveInterval = 100
        }, x, y, BoardSide.Red);

        void Begin(params BattleUnit[] units)
        {
            config = ScriptableObject.CreateInstance<MatchConfig>(); config.Units = definitions.ToArray();
            simulation = new CombatSimulation(board); simulation.ConfigureRuleEffects(config);
            simulation.Attacked += (source, target, projectile) => {
                float windup = CombatSimulation.GetAttackWindup(source);
                shots.Add(new Shot { Source = source, Target = target, Started = simulation.PrecisionElapsed,
                    Windup = windup, Release = simulation.PrecisionElapsed + windup });
            };
            simulation.Begin(units);
        }

        List<Shot> Shots(BattleUnit source) => shots.FindAll(shot => shot.Source == source);
        void Until(float time) { while (simulation.PrecisionElapsed + .00001f < time) simulation.Step(.01f); }
        float Speed(BattleUnit unit)
        {
            const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
            var actor = typeof(CombatSimulation).GetMethod("Clock", hidden).Invoke(simulation, new object[] { unit });
            return (float)typeof(CombatSimulation).GetMethod("AttackSpeed", hidden).Invoke(simulation, new[] { actor, (object)true });
        }

#if !ERONYA_BOT_BETA
        [TestCase(false, .01f, 6)]
        [TestCase(false, .2f, 6)]
        [TestCase(true, .01f, 9)]
        [TestCase(true, .2f, 9)]
        public void PinnyRealRosterReleasesAndHitsOncePerBasic(bool solo, float step, int expected)
        {
            var source = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
            try
            {
                var original = source.Get("bugui");
                var pinny = solo ? original.ForSoloBalance() : original;
                float interval = solo ? 2.1f : 2.8f;
                var unit = Unit("pinny-probe", pinny, 2, 8, BoardSide.Blue);
                var target = Target("fixed-target", 2, 7);
                int launched = 0, hits = 0, damage = 0;
                Begin(unit, target);
                simulation.CombatSound += (actor, cue) => { if (actor == unit && cue == "basicLaunch") launched++; };
                simulation.Impacted += (actor, enemy, amount) => {
                    if (actor == unit && enemy == target && amount > 0) { hits++; damage += amount; }
                };
                int frames = Mathf.RoundToInt(10.4f / step);
                for (int i = 0; i < frames; i++) simulation.Step(step);
                var observed = Shots(unit);
                TestContext.WriteLine($"solo={solo} step={step} prepared={observed.Count} launches={launched} hits={hits} damage={damage}");
                Assert.AreEqual(expected, observed.Count);
                Assert.AreEqual(.3f, observed[0].Windup, .001f);
                Assert.AreEqual(interval, observed[1].Started - observed[0].Started, .001f);
                Assert.AreEqual(observed.Count, launched);
                Assert.AreEqual(launched, hits);
                Assert.AreEqual(3 * hits, damage);
                Assert.AreEqual(1 + .25f * hits, Speed(unit), .001f);
                Assert.AreEqual(25f, pinny.Effects.Escalator[0].Payloads[0].Amount);
                Assert.AreEqual(25f, original.Effects.Escalator[0].Payloads[0].Amount);
                if (solo) Assert.AreEqual(25f, AbilityBalance.Value(pinny.BaseAbility, "speedPercent"));
                Assert.AreEqual(2.8f, original.AttackInterval);
                Assert.AreEqual(2.8f, AbilityBalance.Value(original.BaseAbility, "initialInterval"));
            }
            finally { Object.DestroyImmediate(source); }
        }

        [TestCase(BoardSide.Blue)]
        [TestCase(BoardSide.Red)]
        public void SoloPinnyOfferAndStatSnapshotAreSeparateFromDuel(BoardSide side)
        {
            var source = Resources.Load<MatchConfig>("MonsterPouch/MatchConfig").CreateRuntimeConfig();
            try
            {
                string leader = source.Units.First(x => x.IsMonster).Id;
                var solo = new PouchState(source, 88, leader, side, new[]{"bugui"});
                var duel = new PouchState(source, 88, leader, side, new[]{"bugui"});
                solo.UseSoloBalance();
                Assert.AreSame(source.Get("bugui"), duel.MatchDefinition("bugui"));
                Assert.AreSame(source.Get(leader), solo.MatchDefinition(leader));
                Assert.IsTrue(solo.BeginPreparation(1));
                int slot = Enumerable.Range(0,solo.Offers.Count).First(i => solo.Offers[i]?.UnitId == "bugui");
                Assert.IsTrue(solo.TryBuy(slot, solo.Offers[slot].Token, out string reason), reason);
                var purchased = solo.Owned["bugui"];
                var stats = UnitStats.FromDefinition(purchased.Definition, purchased);
                Assert.AreEqual(2.1f, stats.AttackInterval, .001f);
                Assert.AreEqual(2.1f, stats.AbilityValue("pinny-landed-escalation", "initialInterval", 0), .001f);
                Assert.AreEqual(2.8f, duel.MatchDefinition("bugui").AttackInterval, .001f);
                Assert.AreEqual(25f, stats.AbilityValue("pinny-landed-escalation", "speedPercent", 0));
                Assert.AreEqual(60, CombatSimulation.PinnyIntervalSlots(2.1f, 3.5f));
                Assert.AreEqual(112, CombatSimulation.PinnyIntervalSlots(2.8f, 2.5f));
            }
            finally { Object.DestroyImmediate(source); }
        }

        [TestCase(1.9f, 2.8f, 1.9f)]
        [TestCase(2.8f, 2.35f, 2.35f)]
        [TestCase(2.8f, 2.8f, 2.1f)]
        public void CustomPinnyTimingSurvivesTheSoloRevision(float attack, float passive, float expected)
        {
            var original = DocumentedRoster.CreateBugui();
            original.AttackInterval = attack;
            original.BaseAbility.Parameters.Single(p => p.Key == "initialInterval").Value = passive;
            var tuned = original.ForSoloBalance();
            Assert.AreEqual(expected, tuned.AttackInterval);
            Assert.AreEqual(expected, AbilityBalance.Value(tuned.BaseAbility, "initialInterval"));
            Assert.AreEqual(attack, original.AttackInterval);
            Assert.AreEqual(passive, AbilityBalance.Value(original.BaseAbility, "initialInterval"));
            Assert.AreSame(tuned, tuned.ForSoloBalance());
        }
#endif

        [TestCase(1)] [TestCase(10)]
        public void DeathAfterElevenLandedBasicsKeepsThePlannedReleaseAndOnlyTheRequiredIQDelay(int iq)
        {
            var bugui = Bugui("bugui-test", 1, 8, iq, .2f, 1.2f);
            var control = Bugui("bugui-control", 4, 8, iq, .2f, 1.2f);
            var original = Target("original", 1, 7); var controlTarget = Target("control-target", 4, 7);
            var next = Target("next", 2, 0);
            Begin(bugui, control, original, controlTarget, next);
            while (Speed(bugui) < 2.65f-.001f && simulation.Elapsed < 25) simulation.Step(.01f);
            Assert.AreEqual(2.65f, Speed(bugui), .001f, "Eleven landed basics must load the real Escalador profile.");
            Assert.AreEqual(Speed(control), Speed(bugui), .001f);
            int before = Shots(bugui).Count;
            Assert.IsTrue(board.TryRepositionUnit(next, board.GetCell(2, 8)));
            simulation.Impacted += (source, target, damage) => {
                if (source == bugui && target == next && damage > 0) replacementImpacts.Add(simulation.PrecisionElapsed);
            };
            original.ApplyDamage(original.CurrentHealth);
            float reactionReady = (Mathf.FloorToInt(simulation.PrecisionElapsed * 10 + .0001f) + 1) * .1f + CombatSimulation.GetTargetReactionDelay(bugui);
            float speedBefore = Speed(bugui);
            while ((Shots(bugui).Count <= before || Shots(control).Count <= before) && simulation.Elapsed < 30) simulation.Step(.01f);
            var resumed = Shots(bugui)[before]; var uninterrupted = Shots(control)[before];
            Assert.AreSame(next, resumed.Target);
            Assert.AreEqual(Mathf.Max(uninterrupted.Release, reactionReady), resumed.Release, .0001f,
                "The subclock must preserve the pending release or next scheduled release, then honor IQ.");
            Assert.AreEqual(0, resumed.Windup, "A preserved release cannot charge another preparation.");
            Assert.AreEqual(speedBefore, Speed(bugui), .001f, "A resumed launch earns no Escalador stack.");
            Until(resumed.Release + .11f);
            Assert.AreEqual(1, replacementImpacts.Count);
            Assert.AreEqual(resumed.Release + .1f, replacementImpacts[0], .0001f);
            Assert.AreEqual(speedBefore + .15f, Speed(bugui), .001f, "Only the resumed contact awards one stack.");
        }

        [Test]
        public void InterruptedPreparationResumesTheSameCountedAttackWithoutAwardingAnExtraStack()
        {
            var bugui = Bugui("bugui", 2, 8); var original = Target("original", 2, 7);
            var next = Target("next", 5, 0);
            Begin(bugui, original, next); simulation.Step(.1f);
            Assert.AreSame(original, Shots(bugui)[0].Target);
            Assert.AreEqual(.5f, Shots(bugui)[0].Release, .0001f);
            Assert.IsTrue(board.TryRepositionUnit(next, board.GetCell(3, 8)));
            original.ApplyDamage(original.CurrentHealth); simulation.Step(.1f);
            Until(.4f); Assert.AreEqual(1, Shots(bugui).Count);
            Until(.5f);
            Assert.AreEqual(2, Shots(bugui).Count);
            Assert.AreEqual(0, Shots(bugui)[1].Windup);
            Assert.AreSame(next, Shots(bugui)[1].Target);
            Until(1.6f);
            Assert.GreaterOrEqual(Shots(bugui).Count, 3);
            Assert.AreEqual(1.55f, Shots(bugui)[2].Release, .0001f,
                "The next full preparation uses the one landed +15% stack, with 10 ms rounding.");
            Assert.AreEqual(1.15f, Speed(bugui), .001f, "The canceled preparation and resumed launch cannot add stacks.");
        }

        [Test]
        public void AReplacementOutsideRangeRequiresMovementAndANormalPreparation()
        {
            var bugui = Bugui("bugui", 2, 8); var original = Target("original", 2, 7);
            var next = Target("next", 2, 2);
            Begin(bugui, original, next); int moves = 0;
            simulation.Moved += (source, from, to) => { if (source == bugui) moves++; };
            simulation.Step(.1f); original.ApplyDamage(original.CurrentHealth); simulation.Step(.1f);
            while (Shots(bugui).Count < 2 && simulation.Elapsed < 3) simulation.Step(.1f);
            Assert.Greater(moves, 0); Assert.AreEqual(2, Shots(bugui).Count);
            Assert.AreSame(next, Shots(bugui)[1].Target);
            Assert.AreEqual(.4f, Shots(bugui)[1].Windup, .0001f);
            Assert.AreEqual(Shots(bugui)[1].Started + .4f, Shots(bugui)[1].Release, .0001f);
        }

        [Test]
        public void ASecondDeathDuringReactionDoesNotAddAnotherPreparationToThePlannedLaunch()
        {
            var bugui = Bugui("bugui", 2, 8, 1); var original = Target("original", 2, 7);
            var next = Target("next", 5, 0); var final = Target("final", 0, 0);
            Begin(bugui, original, next, final); simulation.Step(.1f);
            Assert.AreSame(original, Shots(bugui)[0].Target);
            Assert.IsTrue(board.TryRepositionUnit(next, board.GetCell(3, 8)));
            original.ApplyDamage(original.CurrentHealth); simulation.Step(.1f);
            Assert.IsTrue(board.TryRepositionUnit(final, board.GetCell(2, 9)));
            next.ApplyDamage(next.CurrentHealth); simulation.Step(.1f);
            Until(1.2f); Assert.AreEqual(1, Shots(bugui).Count);
            Until(1.3f); Assert.AreEqual(2, Shots(bugui).Count);
            Assert.AreSame(final, Shots(bugui)[1].Target);
            Assert.AreEqual(1.3f, Shots(bugui)[1].Release, .0001f);
            Assert.AreEqual(0, Shots(bugui)[1].Windup);
        }

        void IsolateTimingFromEscalation()
        {
            foreach (var definition in definitions)
                if (definition.Id == "bugui") definition.Effects.Escalator = new CompositeEffectProfile[0];
        }

        [TestCase(10, 1.22f)] [TestCase(1, 1.6f)]
        public void DeathDuringCooldownPreservesThePreciseNextReleaseAndFollowingCadence(int iq, float expectedRelease)
        {
            var bugui = Bugui("bugui", 2, 8, iq, .23f, .89f);
            var original = Target("original", 2, 7); var next = Target("next", 5, 0);
            IsolateTimingFromEscalation(); Begin(bugui, original, next);
            Until(.5f); Assert.AreEqual(1, Shots(bugui).Count);
            Assert.AreEqual(.33f, Shots(bugui)[0].Release, .0001f);
            Assert.IsTrue(board.TryRepositionUnit(next, board.GetCell(3, 8)));
            original.ApplyDamage(original.CurrentHealth);
            Until(expectedRelease-.01f); Assert.AreEqual(1, Shots(bugui).Count);
            Until(expectedRelease);
            Assert.AreEqual(2, Shots(bugui).Count);
            Assert.AreSame(next, Shots(bugui)[1].Target);
            Assert.AreEqual(0, Shots(bugui)[1].Windup);
            Assert.AreEqual(expectedRelease, Shots(bugui)[1].Release, .0001f);
            Until(expectedRelease+.89f);
            Assert.AreEqual(3, Shots(bugui).Count);
            Assert.AreEqual(expectedRelease+.89f, Shots(bugui)[2].Release, .0001f);
            Assert.Greater(Shots(bugui)[2].Windup, 0);
        }

        [Test]
        public void AOneSlotCycleAfterResumeDoesNotGainAHiddenPrecisionSlot()
        {
            var bugui = Bugui("bugui", 2, 8, 10, .01f, .01f);
            var original = Target("original", 2, 7); var next = Target("next", 5, 0);
            IsolateTimingFromEscalation(); Begin(bugui, original, next);
            Until(.19f); int before = Shots(bugui).Count;
            Assert.Greater(before, 1);
            Assert.IsTrue(board.TryRepositionUnit(next, board.GetCell(3, 8)));
            original.ApplyDamage(original.CurrentHealth);
            Until(.29f); Assert.AreEqual(before, Shots(bugui).Count);
            Until(.32f);
            var resumed = Shots(bugui);
            Assert.AreEqual(0, resumed[before].Windup);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreSame(next, resumed[before+i].Target);
                Assert.AreEqual(.3f+i*.01f, resumed[before+i].Release, .0001f);
            }
        }

        [Test]
        public void ResetBeforeTheResumedLaunchRemovesTheResumeAndRestartsFullPreparation()
        {
            var bugui = Bugui("bugui", 2, 8); var original = Target("original", 2, 7);
            var next = Target("next", 5, 0);
            Begin(bugui, original, next); simulation.Step(.1f);
            Assert.IsTrue(board.TryRepositionUnit(next, board.GetCell(3, 8)));
            original.ApplyDamage(original.CurrentHealth); simulation.Step(.1f);
            Assert.AreEqual(1, Shots(bugui).Count);
            bugui.ResetForCombat(); simulation.Step(.1f);
            Assert.AreEqual(2, Shots(bugui).Count);
            Assert.AreSame(next, Shots(bugui)[1].Target);
            Assert.AreEqual(.4f, Shots(bugui)[1].Windup, .0001f);
            Assert.AreEqual(.7f, Shots(bugui)[1].Release, .0001f);
        }
    }
}
