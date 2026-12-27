using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class RivalArrivalDelayTests
    {
        GameObject root;MonsterUnit actor;UnitPresentation view;bool allowed,paused;
        [SetUp] public void Setup()
        {
            root=new GameObject("rival-arrival-delay");actor=root.AddComponent<MonsterUnit>();
            actor.Initialize("arrival",BoardSide.Red,new UnitStats(100,10));
            view=root.AddComponent<UnitPresentation>();view.Configure(actor,null,new UnitArt{Id="popow"});
            allowed=true;paused=false;
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(root);
        void Play(float delay=.05f)=>Assert.IsTrue(view.PlayArrivalLanding(()=>allowed,()=>paused,delay:delay,allowCombatActions:true));
        [Test] public void DelayConcealsBodyAndContactUntilTheFullStaggerThenSettles()
        {
            int health=actor.CurrentHealth,reset=actor.CombatResetVersion;var ground=actor.transform.position;
            Play();Assert.IsTrue(view.IsArrivalInProgress);Assert.IsTrue(view.IsWaitingForArrival);
            Assert.IsTrue(view.Renderer.forceRenderingOff);Assert.IsTrue(view.ContactShadowRenderer.forceRenderingOff);
            view.SetFullyHidden(false);Assert.IsTrue(view.Renderer.forceRenderingOff,"Other visibility owners cannot expose a queued figure.");
            view.AdvanceArrivalLanding(.049f);Assert.IsTrue(view.IsWaitingForArrival);
            view.AdvanceArrivalLanding(.0011f);Assert.IsFalse(view.IsWaitingForArrival);Assert.IsFalse(view.Renderer.forceRenderingOff);
            Assert.Greater(view.VisualRoot.localPosition.y,0);Assert.AreEqual(ground,actor.transform.position);
            view.AdvanceArrivalLanding(.30f);Assert.IsFalse(view.IsArrivalInProgress);Assert.AreEqual(0,view.VisualRoot.localPosition.y);
            Assert.AreEqual(health,actor.CurrentHealth);Assert.AreEqual(reset,actor.CombatResetVersion);
        }
        [Test] public void PausePreservesWaitingAndInvalidationReleasesItWithoutReplay()
        {
            Play();paused=true;view.AdvanceArrivalLanding(20);Assert.IsTrue(view.IsWaitingForArrival);
            allowed=false;view.AdvanceArrivalLanding(0);Assert.IsFalse(view.IsArrivalInProgress);Assert.IsFalse(view.Renderer.forceRenderingOff);
            allowed=true;paused=false;view.AdvanceArrivalLanding(.5f);Assert.IsFalse(view.IsArrivalInProgress);
        }
        [Test] public void CombatActionDoesNotCancelLandingButDeathStillDoes()
        {
            Play(0);view.Attack(Vector3.left,false,.2f);view.AdvancePresentation(.01f);view.AdvanceArrivalLanding(.01f);
            Assert.IsTrue(view.IsArrivalInProgress);Assert.IsTrue(view.IsAttacking);
            view.Die();view.AdvanceArrivalLanding(.01f);Assert.IsFalse(view.IsArrivalInProgress);
        }
        [Test] public void ReenableDiscardsQueuedArrivalAndVisibilityWithoutChangingGround()
        {
            Play(.1f);root.SetActive(false);root.SetActive(true);
            // Non-ExecuteAlways behaviours do not receive Unity lifecycle callbacks in EditMode.
            typeof(UnitPresentation).GetMethod("OnEnable",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).Invoke(view,null);
            Assert.IsFalse(view.IsArrivalInProgress);Assert.IsFalse(view.Renderer.forceRenderingOff);
            Assert.AreEqual(Vector3.zero,actor.transform.position);
        }
    }
}
