using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;
namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class AnikuHopPlaybackTests
    {
        [TestCase(false)] [TestCase(true)]
        public void NativeBasicsAndExplicitOtherActionsRemainAvailableBesideTheDirectionalHop(bool clone)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/anuik/Character");
            var catalog=Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt").ForCharacters(new[]{character});var art=catalog.Get("anuik");var go=new GameObject("aniku-action-priorities");
            try
            {
                var actor=go.AddComponent<WhelpUnit>();actor.Initialize(clone?"owner/clone-1":"owner",BoardSide.Blue,UnitStats.FromDefinition(character.CreateRuntimeDefinition()),clone);
                var view=go.AddComponent<UnitPresentation>();view.Configure(actor,null,art,character.Animations);view.Face(1,0);
                var action=new CharacterActionAnimation{VisualDuration=1};view.PreviewAction(action,"basic");view.AdvancePreview(.25f);
                Assert.IsFalse(view.UsesIllustratedMotion);CollectionAssert.Contains(art.Animation(UnitFacing.East).Attack,view.Renderer.sprite);
                var explicitSprite=art.Idle(UnitFacing.East);action.DirectionalClips[(int)UnitFacing.East]=new CharacterActionClip{Frames=new[]{explicitSprite}};
                // Complete native basic clips own that slot, even beside an old single-frame override.
                view.PreviewAction(action,"basic");view.AdvancePreview(.25f);
                Assert.IsTrue(NativeEightFrameAnimation.Complete(art.Animation(UnitFacing.East).Attack));
                CollectionAssert.Contains(art.Animation(UnitFacing.East).Attack,view.Renderer.sprite);
                Assert.AreNotSame(explicitSprite,view.Renderer.sprite);Assert.IsFalse(view.UsesIllustratedMotion);
                // Explicit frames still own other action previews without replacing the native basic.
                view.PreviewAction(action,"visual-passive");view.AdvancePreview(.25f);
                Assert.AreSame(explicitSprite,view.Renderer.sprite);Assert.IsFalse(view.UsesIllustratedMotion);
                view.StopPreviewAction();art.WholeBodyHopUsesPoses=true;float duration=actor.BaseStats.MoveInterval;
                view.Move(Vector3.zero,Vector3.right,duration);var hop=TileHopProfile.For("anuik");view.AdvancePresentation(duration*(hop.Prepare+hop.Air*.5f));
                Assert.IsFalse(view.UsesIllustratedMotion);Assert.IsTrue(NativeEightFrameAnimation.Complete(art.Animation(UnitFacing.East).HopLeft));Assert.AreSame(art.Animation(UnitFacing.East).HopLeft[4],view.Renderer.sprite);
            }
            finally{Object.DestroyImmediate(go);Object.DestroyImmediate(catalog);}
        }
        [TestCase(false)] [TestCase(true)]
        public void RuntimeOwnerAndCloneUseAuthoredTwoLegHopInAllEightDirections(bool clone)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/anuik/Character");Assert.NotNull(character);
            var source=Resources.Load<UnitArtCatalog>("MonsterPouch/UnitArt");Assert.NotNull(source);var runtime=source.ForCharacters(new[]{character});
            try
            {
                var art=runtime.Get("anuik");Assert.AreEqual(UnitTravelMotion.WholeBodyHop,art.TravelMotion);Assert.IsTrue(art.WholeBodyHopUsesPoses);
                var profile=TileHopProfile.For("anuik");Assert.IsFalse(profile.Walk);Assert.Greater(profile.Height,0);
                for(int direction=0;direction<8;direction++)
                {
                    var go=new GameObject(clone?"clone-hop-playback":"owner-hop-playback");
                    try
                    {
                        var definition=character.CreateRuntimeDefinition();var actor=go.AddComponent<WhelpUnit>();actor.Initialize(clone?"owner/clone-1":"owner",BoardSide.Blue,UnitStats.FromDefinition(definition),clone);
                        var view=go.AddComponent<UnitPresentation>();view.Configure(actor,null,art,character.Animations);
                        float angle=direction*Mathf.PI/4;var to=new Vector3(Mathf.Sin(angle),Mathf.Cos(angle),0);float duration=actor.BaseStats.MoveInterval;
                        view.Move(Vector3.zero,to,duration);var clip=art.Animation(view.Facing);Assert.IsTrue(NativeEightFrameAnimation.Complete(clip.HopLeft));Assert.IsTrue(clip.HopLeft.All(s=>s!=null));
                        view.AdvancePresentation(duration*profile.Prepare*.9f);Assert.That(go.transform.position.magnitude,Is.LessThan(.001f));Assert.AreSame(clip.HopLeft[2],view.Renderer.sprite,"Eight-frame launch advances while the feet remain planted.");
                        view.AdvancePresentation(duration*(profile.Prepare*.1f+profile.Air*.5f));var lift=go.transform.position-to*.5f;
                        Assert.That(lift.y,Is.EqualTo(profile.Height).Within(.001f));Assert.AreSame(clip.HopLeft[4],view.Renderer.sprite,"The middle drawing accompanies the apex of the single hop.");
                        view.AdvancePresentation(duration*(1-profile.Prepare-profile.Air*.5f-.05f));Assert.AreSame(clip.HopLeft[7],view.Renderer.sprite,"The final drawing settles during the landing phase.");
                        view.AdvancePresentation(duration*.05f+.001f);Assert.That(Vector3.Distance(go.transform.position,to),Is.LessThan(.001f));
                        Assert.IsFalse(actor.IsFlying,"A visual hop does not grant combat flight or invulnerability.");Assert.IsFalse(actor.IsProtectedDuringJump);
                    }
                    finally{Object.DestroyImmediate(go);}
                }
            }
            finally{Object.DestroyImmediate(runtime);}
        }
    }
}
