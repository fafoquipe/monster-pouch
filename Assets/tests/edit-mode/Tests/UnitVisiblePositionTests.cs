using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Tests.EditMode
{
    public sealed class UnitVisiblePositionTests
    {
        GameObject root, actorObject;
        BoardManager board;
        BoardWorldMapper mapper;
        MonsterUnit actor;
        UnitPresentation view;
        BoardCell origin, destination;
        Sprite sprite;
        Texture2D texture;
        float now;

        [SetUp] public void Setup()
        {
            root=new GameObject("visible-position-board");
            board=root.AddComponent<BoardManager>();board.BuildBoard();
            mapper=root.AddComponent<BoardWorldMapper>();
            mapper.Configure(board,root.transform,new Vector2(1.4f,-1.2f),Vector2.zero);
            actorObject=new GameObject("visible-position-unit");
            actor=actorObject.AddComponent<MonsterUnit>();actor.Initialize("visible",BoardSide.Blue,new UnitStats(100,10));
            origin=board.GetCell(2,5);destination=board.GetCell(3,5);
            Assert.True(board.TryOccupyCell(actor,origin));
            texture=new Texture2D(2,2);
            sprite=Sprite.Create(texture,new Rect(0,0,2,2),new Vector2(.5f,0),2);
            var art=new UnitArt{Id="visible-test",Portrait=sprite,ReferencePixelWidth=2,VitalsHeadAnchor=Vector2.up,
                TravelMotion=UnitTravelMotion.WholeBodyHop,WholeBodyHopUsesPoses=true};
            for(int i=0;i<8;i++)art.DirectionalAnimations[i]=new UnitDirectionalAnimation{
                Idle=new[]{sprite},HopLeft=new[]{sprite,sprite,sprite},OpeningJump=new[]{sprite,sprite,sprite}};
            view=actorObject.AddComponent<UnitPresentation>();view.Configure(actor,mapper,art);view.SnapToCell();
            now=0;view.BindDisplacementClock(()=>now,()=>now);
        }
        [TearDown] public void Cleanup()
        {
            Object.DestroyImmediate(actorObject);Object.DestroyImmediate(root);
            Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);
        }
        void Flag(string name,bool value)=>typeof(BattleUnit).GetProperty(name).SetValue(actor,value);
        void Advance(float seconds){now+=seconds;view.AdvancePresentation(seconds);}
        void Near(Vector3 expected,Vector3 actual,string reason="")=>Assert.That(Vector3.Distance(expected,actual),Is.LessThan(.0001f),reason);
        void Walk(float progress)
        {
            Assert.True(board.TryReserveCell(actor,destination));
            view.Move(mapper.GetWorldPosition(origin),mapper.GetWorldPosition(destination),1);
            // Sample 30/70 percent of the airborne route, after the authored takeoff anticipation.
            var profile=TileHopProfile.For("visible-test");Advance(profile.Prepare+profile.Air*progress);
        }
        CombatDisplacementSnapshot Push(int start=0)
        {
            Assert.True(board.TryRepositionUnit(actor,destination));actor.BeginPush(.6f);
            return new CombatDisplacementSnapshot(actor,origin,destination,CombatDisplacementKind.ForcedPush,1,start,start+6,false);
        }

        [TestCase(.3f,"IsStunned")][TestCase(.7f,"IsStunned")]
        [TestCase(.3f,"IsRooted")][TestCase(.7f,"IsRooted")]
        public void ControlHoldsIntermediateGroundLandsAndResumesNewAuthorizedRoute(float progress,string status)
        {
            Walk(progress);var ground=view.VisibleGroundWorldPosition;var foot=view.VisualRoot.position;
            string stats=JsonUtility.ToJson(actor.BaseStats);
            Assert.Greater(Vector3.Distance(ground,mapper.GetWorldPosition(origin)),.001f);
            Flag(status,true);board.CancelReservation(actor);view.AdvancePresentation(0);
            Assert.True(view.IsHoldingVisiblePosition);Assert.False(view.IsMoving);
            Near(ground,view.VisibleGroundWorldPosition);Near(foot,view.VisualRoot.position);
            var paused=view.VisualRoot.position;view.AdvancePresentation(100);
            Near(paused,view.VisualRoot.position,"render time cannot advance a paused Core clock");
            Advance(.2f);Near(ground,view.VisibleGroundWorldPosition);
            Assert.That(view.VisualRoot.position.y-ground.y,Is.LessThan(.001f),"settle the jump, not the horizontal position");
            Assert.AreSame(origin,actor.CurrentCell);Assert.AreSame(actor,origin.OccupiedBy);Assert.IsNull(actor.ReservedCell);
            if(status=="IsRooted")
            {view.Attack(ground+Vector3.right,false,.1f);Advance(.1f);Assert.True(view.AttackContactReached);Near(ground,view.VisibleGroundWorldPosition);}
            Flag(status,false);Assert.True(board.TryReserveCell(actor,destination));
            view.Move(mapper.GetWorldPosition(origin),mapper.GetWorldPosition(destination),.5f);
            Near(ground,view.VisibleGroundWorldPosition,"new event must start from the held visible point");
            Advance(.25f);Assert.True(view.IsMoving);Advance(.25f);
            Near(mapper.GetWorldPosition(destination),view.VisibleGroundWorldPosition);
            Assert.AreSame(origin,actor.CurrentCell,"presentation does not commit the reservation");
            Assert.AreEqual(stats,JsonUtility.ToJson(actor.BaseStats));
        }

        [Test] public void AttackAtLogicalArrivalDoesNotSnapAnUnfinishedVisibleStep()
        {
            Walk(.7f);Assert.True(board.ConfirmMove(actor));var ground=view.VisibleGroundWorldPosition;
            view.Attack(ground+Vector3.right,false,.2f);Near(ground,view.VisibleGroundWorldPosition);
            Advance(.3f);Near(mapper.GetWorldPosition(destination),view.VisibleGroundWorldPosition);
        }

        [Test] public void MidStepDeathKeepsContactAfterCoreReleasesCellAndBlocksNewPresentationActions()
        {
            Walk(.3f);var ground=view.VisibleGroundWorldPosition;var target=view.VisibleTargetWorldPosition;
            actor.ApplyDamage(1000);board.ReleaseUnit(actor);view.Die();
            Near(ground,view.VisibleGroundWorldPosition);Near(target,view.VisibleTargetWorldPosition);
            Assert.False(actor.IsAlive);Assert.IsNull(actor.CurrentCell);
            Assert.True(view.TryGetPresentationAnchors(out var anchors));Assert.IsNull(anchors.OccupiedCell);
            Near(ground,anchors.GroundWorldPosition);
            view.Move(Vector3.zero,Vector3.one,1);view.Attack(Vector3.one,false,.1f);
            Assert.False(view.IsMoving);Assert.False(view.IsAttacking);
            Advance(.15f);Near(ground,view.VisibleGroundWorldPosition);Advance(.6f);Assert.True(view.DeathFinished);
        }

        [TestCase(false)][TestCase(true)]
        public void LethalPushFinishesBeforeDeathWithRoundAndTrainingFreeze(bool uiFreeze)
        {
            var push=Push();view.PresentDisplacement(push);now=.2f;view.AdvancePresentation(0);
            var ground=view.VisibleGroundWorldPosition;
            actor.ApplyDamage(1000);board.ReleaseUnit(actor);view.Die();
            Flag("IsRoundFrozen",true);if(uiFreeze)view.Freeze();
            Assert.True(view.IsFinishingLethalPush);Near(ground,view.VisibleGroundWorldPosition);
            view.AdvancePresentation(0);Near(ground,view.VisibleGroundWorldPosition,"pause during result");
            view.AdvancePresentation(.2f);Assert.True(view.IsFinishingLethalPush);Assert.False(view.DeathFinished);
            Assert.AreEqual(0,(float)typeof(UnitPresentation).GetField("deathElapsed",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(view));
            view.AdvancePresentation(.2f);Assert.False(view.IsFinishingLethalPush);
            Near(mapper.GetWorldPosition(destination),view.VisibleGroundWorldPosition);Assert.False(view.DeathFinished);
            view.AdvancePresentation(.62f);Assert.True(view.DeathFinished);Assert.AreEqual(0,actor.CurrentHealth);
        }

        [Test] public void SameTickDeathBeforeDeliveryAcceptsOnlyTheAuthorizedPushAndRejectsDuplicate()
        {
            now=.3f;var push=Push(3);actor.ApplyDamage(1000);board.ReleaseUnit(actor);view.Die();
            var ground=view.VisibleGroundWorldPosition;view.PresentDisplacement(push);
            Assert.True(view.IsFinishingLethalPush);Near(ground,view.VisibleGroundWorldPosition);
            now=.5f;view.AdvancePresentation(0);ground=view.VisibleGroundWorldPosition;
            view.PresentDisplacement(push);Near(ground,view.VisibleGroundWorldPosition);
            var later=new CombatDisplacementSnapshot(actor,origin,destination,CombatDisplacementKind.ForcedPush,2,5,11,false);
            view.PresentDisplacement(later);Near(ground,view.VisibleGroundWorldPosition);
        }

        [Test] public void NewRoundEventBeforeFirstFrameIsNotDiscardedByGenerationObserver()
        {
            actor.ResetForCombat();var push=Push();view.PresentDisplacement(push);
            now=.3f;view.AdvancePresentation(0);Assert.True(view.IsPresentingDisplacement);
            Near(Vector3.Lerp(mapper.GetWorldPosition(origin),mapper.GetWorldPosition(destination),.5f),view.VisibleGroundWorldPosition);
        }

        [Test] public void AnisotropicMapDoesNotScaleWorldTravelOrMoveTheDeathContact()
        {
            mapper.UprightArtScale=new Vector2(1,.65f);destination=board.GetCell(3,3);
            view.PresentDisplacement(Push());now=.3f;view.AdvancePresentation(0);
            Assert.That(Vector2.Distance(view.VisibleGroundWorldPosition,view.VisualRoot.position),Is.LessThan(.0001f),"The planar foot follows ground; Z is the separate sorting offset.");
            Assert.That(view.VisualRoot.position.z-view.VisibleGroundWorldPosition.z,Is.EqualTo(view.VisibleGroundWorldPosition.y*.0001f).Within(.000001f));
            var contact=view.VisualRoot.position;actor.ApplyDamage(1000);board.ReleaseUnit(actor);view.Die();
            Near(contact,view.VisualRoot.position);Assert.True(view.TryGetPresentationAnchors(out _));
        }

        [Test] public void ResetAndDisableDiscardAllOldVisualTails()
        {
            view.PresentDisplacement(Push());actor.ApplyDamage(1000);view.Die();
            actor.ResetForCombat();view.AdvancePresentation(0);
            Assert.False(view.IsDying);Assert.False(view.IsPresentingDisplacement);
            Assert.True(board.TryRepositionUnit(actor,origin));view.SnapToCell();
            Walk(.3f);Flag("IsStunned",true);board.CancelReservation(actor);view.AdvancePresentation(0);
            view.runInEditMode=true;actorObject.SetActive(false);actorObject.SetActive(true);
            Assert.False(view.IsHoldingVisiblePosition);Assert.False(view.IsMoving);Assert.False(view.IsPresentingDisplacement);
        }

        [TestCase(false)][TestCase(true)]
        public void RoundFreezeDuringRevivalFallsAtCurrentCellNotDefaultOrPreviousDeath(bool previousDeath)
        {
            if(previousDeath)
            {
                actor.ApplyDamage(1000);view.Die();Advance(.2f);
                Assert.True(board.TryRepositionUnit(actor,destination));
            }
            else actor.ApplyDamage(1000);
            view.BeginRevive(1);
            var ground=view.VisibleGroundWorldPosition;
            Assert.Greater(ground.sqrMagnitude,.01f,"test the non-origin world position");
            Assert.AreSame(previousDeath?destination:origin,actor.CurrentCell);
            view.Freeze();view.AdvancePresentation(0);
            Assert.True(view.IsDying);Assert.False(view.IsReviving);
            Near(ground,view.VisibleGroundWorldPosition,"freeze snapshots this revival, never a previous death");
            view.AdvancePresentation(.2f);Near(ground,view.VisibleGroundWorldPosition);
            Assert.AreEqual(0,actor.CurrentHealth,"presentation must not revive gameplay health");
        }

        [TestCase(true)][TestCase(false)]
        public void ControlledRecoveryStartsAtRenderSampleWithoutConsumingPreviousTickOrFrame(bool clockBound)
        {
            now=.79f;
            if(clockBound)view.BindDisplacementClock(()=>now,()=>.7f);
            else view.BindDisplacementClock(null);
            var logical=mapper.GetWorldPosition(origin);
            var held=logical+Vector3.right*.14f; // .03s by distance, clamped to the .08s recovery.
            Assert.True(board.TryReserveCell(actor,destination));
            view.Move(held,mapper.GetWorldPosition(destination),1);
            Flag("IsRooted",true);board.CancelReservation(actor);view.AdvancePresentation(0);
            Assert.True(view.IsHoldingVisiblePosition);Near(held,view.VisibleGroundWorldPosition);
            Flag("IsRooted",false);view.AdvancePresentation(.09f);
            Assert.True(view.IsMoving,"the creation sample must not finish an .08s recovery");
            Near(held,view.VisibleGroundWorldPosition);
            Assert.AreSame(origin,actor.CurrentCell);Assert.IsNull(actor.ReservedCell);
            Advance(.08f);Near(logical,view.VisibleGroundWorldPosition);Assert.False(view.IsMoving);
        }

        [Test] public void NewMoveEventStillUsesAuthoritativeTickClock()
        {
            now=.79f;view.BindDisplacementClock(()=>now,()=>.7f);
            Assert.True(board.TryReserveCell(actor,destination));
            view.Move(mapper.GetWorldPosition(origin),mapper.GetWorldPosition(destination),1);
            view.AdvancePresentation(0);
            float elapsed=(float)typeof(UnitPresentation).GetField("moveElapsed",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(view);
            Assert.That(elapsed,Is.EqualTo(.09f).Within(.00001f),"real events retain their authoritative start time");
        }

        [TestCase(78f,false)][TestCase(180f,true)]
        public void VisibleContactRotatesWithBodyWhileHudAndReferenceCalibrationStayStable(float degrees,bool backflip)
        {
            var art=(UnitArt)typeof(UnitPresentation).GetField("art",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(view);
            art.AuthoredBodyMotion=true;
            typeof(UnitPresentation).GetField("backflipMotion",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(view,backflip);
            // Non-uniform scale catches accidentally scaling the world-sized offset twice.
            view.VisualRoot.localScale=new Vector3(.8f,1.3f,1);
            var foot=view.VisualRoot.position;var hud=view.VitalsHeadWorldPosition;
            Assert.True(view.TryGetPresentationAnchors(out var before));
            var rotation=Quaternion.Euler(0,0,degrees);view.VisualRoot.rotation=rotation;
            Assert.True(view.TryGetPresentationAnchors(out var after));
            var head=foot+rotation*(hud-foot);
            Near(hud,view.VitalsHeadWorldPosition,"HUD remains upright during falling and backflip");
            Near(head,after.HeadWorldPosition);Near(head,view.VisibleHeadWorldPosition);
            Near(Vector3.Lerp(foot,head,.5f),view.VisibleTargetWorldPosition);
            Near(foot,after.FootPivotWorldPosition);Near(before.GroundWorldPosition,after.GroundWorldPosition);
            Assert.AreEqual(before.ReferenceBodyWorldSize,after.ReferenceBodyWorldSize);
            Assert.AreEqual(before.HasCalibratedBodyReference,after.HasCalibratedBodyReference);
            Assert.AreSame(before.OccupiedCell,after.OccupiedCell);
            Assert.True(UnitVisibleMotionTiming.Finite(head.x)&&UnitVisibleMotionTiming.Finite(head.y)&&UnitVisibleMotionTiming.Finite(head.z));
        }
    }
}
