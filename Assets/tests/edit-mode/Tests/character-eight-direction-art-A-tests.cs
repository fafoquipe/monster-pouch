using System.Linq;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace MonsterPouch.Tests
{
    public sealed class CharacterEightDirectionArtATests
    {
        static readonly string[] Ids = "aky alboguera alveyr antidota anuik arboreo atong atori blotan bugaloo bugui cael canonero-del-orvek dagata drayven flo gochan golem-tectonico guarda-veterano hymay jabalinero jazar".Split(' ');
        static CharacterDefinition Owner(string id) => Resources.Load<CharacterDefinition>("MonsterPouch/Characters/" + id + "/Character");

        [TestCase("antidota")]
        [TestCase("arboreo")]
        [TestCase("cael")]
        [TestCase("blotan")]
        [TestCase("guarda-veterano")]
        public void RestingHeadAnchorMatchesTheImportedVisibleSilhouette(string id)
        {
            var art = Owner(id).Visuals;
            float top = float.NegativeInfinity;
            for (int d = 0; d < art.DirectionalAnimations.Length; d++)
            {
                var direction = (UnitFacing)d;
                foreach (var frame in art.DirectionalAnimations[d].Idle)
                {
                    Assert.IsTrue(UnitVisibleGeometry.TryBounds(id, frame, direction, out var visible), frame.name);
                    top = Mathf.Max(top, visible.max.y);
                }
            }
            Assert.That(art.VitalsHeadAnchor.y, Is.EqualTo(top).Within(.04f),
                id + " health and energy should clear the visible crown of the resting figure.");
        }

        [Test]
        public void AllTwentyTwoHaveEightImportedDistinctIdleViewsAndResolvedClips()
        {
            foreach (var id in Ids)
            {
                var owner = Owner(id);
                Assert.That(owner, Is.Not.Null, id);
                var art = owner.Visuals;
                Assert.That(art.DirectionalAnimations, Has.Length.EqualTo(8), id);
                Assert.That(art.DirectionalAnimations.Select(c => c.Idle[0]).Distinct().Count(), Is.EqualTo(8), id);
                for (int d = 0; d < 8; d++)
                {
                    var clip = art.DirectionalAnimations[d];
                    foreach (var frames in new[] { clip.Idle, clip.Move, clip.Attack, clip.Special, clip.Death })
                        Assert.That(frames != null && frames.Length >= 2 && frames.All(f => f != null), Is.True, id + "/" + d);
                    Assert.That(clip.FlipX || clip.MoveFlipX || clip.SpecialFlipX, Is.False, id + "/" + d);
                    Assert.That(clip.Death.Any(f => f.name.Contains("main-windup")), Is.False, id + " death must not cast a spell");
                }
            }
        }

        [Test]
        public void AllTwentyTwoPreferAuthoredViewsOverTheLegacyFrontOverride()
        {
            foreach (var id in Ids)
            {
                var serialized = new SerializedObject(Owner(id));
                var preference = serialized.FindProperty("Visuals.PreferDirectionalClips");
                Assert.That(preference, Is.Not.Null, "Install the shared runtime field before this package.");
                Assert.That(preference.boolValue, Is.True, id);
            }
        }

        [Test]
        public void AnikuRetainsHisSixFrameDirectionalRevivalAndAuthoredHop()
        {
            var art = Owner("anuik").Visuals;
            Assert.That(art.WholeBodyHopUsesPoses, Is.True);
            foreach (var clip in art.DirectionalAnimations)
            {
                Assert.That(clip.Revive, Has.Length.EqualTo(6));
                Assert.That(clip.Revive.All(s => s != null), Is.True);
                Assert.That(clip.HopLeft.Length, Is.GreaterThanOrEqualTo(3));
                Assert.That(clip.HopRight.Length, Is.GreaterThanOrEqualTo(3));
            }
        }
    }
}
