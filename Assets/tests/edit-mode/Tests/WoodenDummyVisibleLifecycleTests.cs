using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Tests.EditMode
{
    // Requires the merged wooden rig + visible-movement payloads. No simulation or damage events originate in the rig.
    public sealed class WoodenDummyVisibleLifecycleTests
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        GameObject boardObject, actorObject;
        BoardManager board;
        BoardWorldMapper mapper;
        MonsterUnit actor;
        UnitPresentation view;
        BoardCell origin, destination;
        UnitArt source;
        Texture2D texture;
        Sprite sprite;
        float now;

        [SetUp] public void Setup()
        {
            boardObject = new GameObject("wooden-lifecycle-board");
            board = boardObject.AddComponent<BoardManager>(); board.BuildBoard();
            mapper = boardObject.AddComponent<BoardWorldMapper>();
            mapper.Configure(board, boardObject.transform, new Vector2(1.4f, -1.2f), Vector2.zero);
            mapper.UprightArtScale = new Vector2(1, .65f);
            actorObject = new GameObject("wooden-lifecycle-unit");
            actor = actorObject.AddComponent<MonsterUnit>();
            actor.Initialize("wooden-lifecycle", BoardSide.Blue, new UnitStats(100, 10), true);
            origin = board.GetCell(2, 5); destination = board.GetCell(3, 3);
            Assert.True(board.TryOccupyCell(actor, origin));
            texture = new Texture2D(2, 2);
            sprite = Sprite.Create(texture, new Rect(0, 0, 2, 2), new Vector2(.5f, 0), 2);
            source = new UnitArt { Id = "dummy", Portrait = sprite, ReferencePixelWidth = 2 };
            view = actorObject.AddComponent<UnitPresentation>(); view.enabled = false;
            view.Configure(actor, mapper, source); view.SnapToCell(); view.SetAlliedContact();
            Assert.True(WoodenDummyArt.IsWooden((UnitArt)typeof(UnitPresentation).GetField("art", Private).GetValue(view)),
                "Install the shared wooden atlas and conversion patch before this fixture.");
            now = 0; view.BindDisplacementClock(() => now, () => now);
        }

        [TearDown] public void Cleanup()
        {
            Object.DestroyImmediate(actorObject); Object.DestroyImmediate(boardObject);
            Object.DestroyImmediate(sprite); Object.DestroyImmediate(texture);
        }
        void Advance(float dt) { now += dt; view.AdvancePresentation(dt); }
        void Flag(string name, bool value) => typeof(BattleUnit).GetProperty(name).SetValue(actor, value);
        bool Entering => (bool)typeof(UnitPresentation).GetField("woodenArrivalActive", Private).GetValue(view);
        float DeathElapsed => (float)typeof(UnitPresentation).GetField("deathElapsed", Private).GetValue(view);
        void Near(Vector3 expected, Vector3 actual, string reason) =>
            Assert.That(Vector3.Distance(expected, actual), Is.LessThan(.0001f), reason);

        [TestCase(false)] [TestCase(true)]
        public void LethalPushKeepsVisibleFootAnchorsAndTeamShadowUntilLanding(bool deathFirst)
        {
            Assert.True(board.TryRepositionUnit(actor, destination)); actor.BeginPush(.6f);
            var motion = new CombatDisplacementSnapshot(actor, origin, destination,
                CombatDisplacementKind.ForcedPush, 1, 0, 6, false);
            if (!deathFirst) view.PresentDisplacement(motion);
            actor.ApplyDamage(1000); board.ReleaseUnit(actor); view.Die();
            if (deathFirst) view.PresentDisplacement(motion);
            Advance(.2f);
            Assert.True(view.IsFinishingLethalPush); Assert.False(view.DeathFinished);
            Assert.AreEqual(0, DeathElapsed, "The rig must not start a second death clock.");
            Assert.True(view.TryGetPresentationAnchors(out var anchors));
            Assert.IsNull(anchors.OccupiedCell); Assert.AreEqual(0, actor.CurrentHealth);
            Assert.That(Vector2.Distance(anchors.GroundWorldPosition, anchors.FootPivotWorldPosition),Is.LessThan(.0001f), "Rig must preserve the sampled planar push offset.");
            Assert.That(anchors.FootPivotWorldPosition.z-anchors.GroundWorldPosition.z,Is.EqualTo(anchors.GroundWorldPosition.y*.0001f).Within(.000001f),"Z belongs to sorting, not travel.");
            Assert.That(Vector2.Distance(view.VisibleGroundWorldPosition, view.VisualRoot.position),Is.LessThan(.0001f), "Foot must follow the intermediate ground, including anisotropic maps.");
            Assert.True(view.ContactShadowRenderer.enabled, "Team shadow remains during the authorized lethal push.");
            var paused = view.VisualRoot.position; view.AdvancePresentation(0);
            Near(paused, view.VisualRoot.position, "Pause cannot move the dead pushed body.");
            view.Freeze(); view.AdvancePresentation(.41f);
            Assert.False(view.IsFinishingLethalPush); Assert.False(view.DeathFinished);
            Near(mapper.GetWorldPosition(destination), view.VisibleGroundWorldPosition, "Land before falling.");
            Assert.That(DeathElapsed, Is.InRange(.009f, .011f), "Only the unused part of the frame enters the core death clock.");
            Assert.False(view.ContactShadowRenderer.enabled);
            view.AdvancePresentation(.62f); Assert.True(view.DeathFinished);
            foreach (var renderer in view.VisualRoot.GetComponentsInChildren<SpriteRenderer>())
                Assert.True(!renderer.enabled || renderer.color.a <= .001f, "No arm may survive the completed defeat.");
        }

        [TestCase("IsRooted")] [TestCase("IsStunned")]
        public void ControlCancelsEntranceAndRootStillAllowsAttack(string control)
        {
            Advance(.06f); Assert.True(Entering); Assert.That(view.Renderer.color.a, Is.InRange(.01f, .99f));
            Flag(control, true); view.AdvancePresentation(0);
            Assert.False(Entering); Assert.That(view.Renderer.color.a, Is.GreaterThan(.999f));
            if (control == "IsRooted")
            {
                view.Attack(view.VisibleGroundWorldPosition + Vector3.right, false, .2f); Advance(.2f);
                Assert.True(view.AttackContactReached); Assert.True(view.IsAttacking);
                var arm = view.VisualRoot.Find("body-rig");
                Assert.That(Quaternion.Angle(Quaternion.identity, arm.localRotation), Is.LessThan(.001f),
                    "Root may cancel entrance, but the near arm must still reach its eastward contact pose.");
            }
        }

        [Test] public void SameInstanceGenerationCancelsOldEntranceAndExplicitConfigureStartsFreshOne()
        {
            Advance(.06f); Assert.True(Entering);
            actor.ResetForCombat(); view.AdvancePresentation(0);
            Assert.False(Entering); Assert.That(view.Renderer.color.a, Is.GreaterThan(.999f));
            view.Configure(actor, mapper, source); Advance(.06f);
            Assert.True(Entering); Assert.That(view.Renderer.color.a, Is.InRange(.01f, .99f));
            view.Configure(actor, mapper, source); view.AdvancePresentation(0);
            Assert.False(Entering, "Reconfigure within the same generation must not replay entrance.");
        }

        [Test] public void DisableReenableDoesNotResumeOrRestartEntrance()
        {
            view.runInEditMode = true; view.enabled = true;
            Advance(.06f); Assert.True(Entering);
            actorObject.SetActive(false); actorObject.SetActive(true); view.AdvancePresentation(0);
            Assert.False(Entering); Assert.That(view.Renderer.color.a, Is.GreaterThan(.999f));
            view.Configure(actor, mapper, source); view.AdvancePresentation(0);
            Assert.False(Entering, "Disable cancellation must retain the identity of the already-presented generation.");
        }
    }
}
