using System.Reflection;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class ArrivalLandingTests
    {
        GameObject root;
        MonsterUnit actor;
        UnitPresentation view;
        bool allowed,paused;
        [SetUp] public void Setup()
        {
            root=new GameObject("arrival-test");actor=root.AddComponent<MonsterUnit>();
            actor.Initialize("arrival",BoardSide.Blue,new UnitStats(100,10));
            view=root.AddComponent<UnitPresentation>();view.Configure(actor,null,new UnitArt{Id="popow"});
            allowed=true;paused=false;
        }
        [TearDown] public void Cleanup()=>Object.DestroyImmediate(root);
        void Frame(float dt){view.AdvancePresentation(paused?0:dt);view.AdvanceArrivalLanding(dt);}
        void Play(bool history=false)=>Assert.IsTrue(view.PlayArrivalLanding(()=>allowed,()=>paused,history));

        [Test] public void ArrivalLeavesGroundAndCombatStateUnchangedAndEndsNeutral()
        {
            int health=actor.CurrentHealth,reset=actor.CombatResetVersion;
            var shadow=view.ContactShadowRenderer.transform;Vector3 ground=shadow.position;
            Play();Frame(.05f);Assert.Greater(view.VisualRoot.localPosition.y,0);
            Assert.AreEqual(Vector3.zero,actor.transform.position);Assert.AreEqual(ground,shadow.position);
            Assert.AreEqual(health,actor.CurrentHealth);Assert.AreEqual(reset,actor.CombatResetVersion);
            Frame(.25f);Assert.IsFalse(view.IsArrivalLanding);Assert.AreEqual(0,view.VisualRoot.localPosition.y);
        }
        [Test] public void PauseHoldsArrivalClockAndInvalidContextCancelsWithoutReplay()
        {
            Play();Frame(.05f);float height=view.VisualRoot.localPosition.y;
            paused=true;Frame(10);Assert.That(view.VisualRoot.localPosition.y,Is.EqualTo(height).Within(.00001f));
            allowed=false;Frame(0);Assert.IsFalse(view.IsArrivalLanding);Assert.AreEqual(0,view.VisualRoot.localPosition.y);
            allowed=true;paused=false;Frame(.01f);Assert.IsFalse(view.IsArrivalLanding);
        }
        [TestCase("death")][TestCase("attack")][TestCase("reset")]
        public void NewActionInterruptsArrivalWithoutOverwritingItsPose(string interruption)
        {
            Play();Frame(.05f);
            if(interruption=="death")view.Die();
            if(interruption=="attack")view.Attack(Vector3.right,false,.2f);
            if(interruption=="reset")actor.ResetForCombat();
            view.AdvancePresentation(.01f);Vector3 next=view.VisualRoot.localPosition;
            view.AdvanceArrivalLanding(.01f);Assert.IsFalse(view.IsArrivalLanding);Assert.AreEqual(next,view.VisualRoot.localPosition);
        }
        [Test] public void CancelImmediatelyRestoresPoseAndZeroDurationDoesNotDelayControl()
        {
            Play();Frame(.05f);view.CancelArrivalLanding();Assert.AreEqual(0,view.VisualRoot.localPosition.y);
            typeof(UnitPresentation).GetField("arrivalLandingSeconds",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(view,0f);
            Assert.IsFalse(view.PlayArrivalLanding(()=>allowed,()=>paused));view.Attack(Vector3.right,false,.1f);Assert.IsTrue(view.IsAttacking);
        }
        [Test] public void HistoricalArrivalFinishesAt220Milliseconds()
        {Play(true);Frame(.219f);Assert.IsTrue(view.IsArrivalLanding);Frame(.0011f);Assert.IsFalse(view.IsArrivalLanding);}
        [Test] public void ContactSquashAndReboundMatchProposedEnvelope()
        {
            Vector3 contact=UnitPresentation.SampleArrivalLanding(.165f+.0175f,.3f,.30f,.035f,new Vector2(1.08f,.9f),.035f);
            Assert.That(contact.x,Is.EqualTo(0));Assert.That(contact.y,Is.EqualTo(1.08f).Within(.00001f));Assert.That(contact.z,Is.EqualTo(.9f).Within(.00001f));
            Vector3 bounce=UnitPresentation.SampleArrivalLanding(.25f,.3f,.30f,.035f,new Vector2(1.08f,.9f),.035f);
            Assert.That(bounce.x,Is.EqualTo(.035f).Within(.00001f));
        }
    }
}
