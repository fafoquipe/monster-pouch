using System;
using System.Linq;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class CharacterIdleCadenceTests
    {
        [Test]public void NeutralPauseIsRealAndIndependentOfGestureSpeed()
        {
            var art=new UnitArt{IdlePauseMin=3,IdlePauseMax=3,IdleVariation=0};
            foreach(float speed in new[]{.05f,.7f,4f})
            {
                art.IdlePlaybackSpeed=speed;
                var pose=CharacterIdleCadence.Sample(art,2.999f,7);
                Assert.False(pose.IsGesturing);Assert.Zero(pose.Envelope);Assert.Zero(pose.Frame(4));Assert.AreEqual(3,pose.Pause);
            }
        }
        [Test]public void GestureSettlesWithZeroEndpointVelocityAndReturnsToNeutralFrame()
        {
            var art=new UnitArt{IdlePauseMin=2,IdlePauseMax=2,IdleVariation=0,IdlePlaybackSpeed=1,IdleGestureDuration=2};
            Assert.Zero(CharacterIdleCadence.Sample(art,2,1).Envelope);
            Assert.That(CharacterIdleCadence.Sample(art,2.0001f,1).Envelope,Is.LessThan(.000001f));
            Assert.That(CharacterIdleCadence.Sample(art,3,1).Envelope,Is.EqualTo(1).Within(.000001f));
            Assert.That(CharacterIdleCadence.Sample(art,3.9999f,1).Envelope,Is.LessThan(.000001f));
            Assert.Zero(CharacterIdleCadence.Sample(art,3.999f,1).Frame(4));
            Assert.False(CharacterIdleCadence.Sample(art,4,1).IsGesturing);
        }
        [Test]public void SameCharacterActorsVaryWithoutConsumingCombatRandom()
        {
            var art=new UnitArt{IdleVariation=1};
            var seeds=Enumerable.Range(1,20).Select(i=>CharacterIdleCadence.Seed("anuik",i)).ToArray();
            Assert.AreEqual(20,seeds.Distinct().Count());
            Assert.Greater(seeds.Select(s=>CharacterIdleCadence.Sample(art,0,s).Pause).Max()-seeds.Select(s=>CharacterIdleCadence.Sample(art,0,s).Pause).Min(),1);
            Assert.AreEqual(CharacterIdleCadence.Seed("martio",9),CharacterIdleCadence.Seed("martio",9));
        }
        [TestCase(float.NaN)][TestCase(float.PositiveInfinity)][TestCase(-1f)]
        public void InvalidInputsRemainFiniteAndNeutral(float elapsed)
        {
            var art=new UnitArt{IdlePauseMin=float.NaN,IdlePauseMax=float.PositiveInfinity,IdleGestureDuration=float.NaN,IdleVariation=float.NaN,IdleMotionAmount=float.NaN};
            var pose=CharacterIdleCadence.Sample(art,elapsed,3);
            Assert.False(float.IsNaN(pose.Pause)||float.IsInfinity(pose.Duration));Assert.False(pose.IsGesturing);Assert.Zero(pose.Envelope);
        }
        [Test]public void EightViewsFollowTheSerializedClockwiseOrderWithoutInventingRearArt()
        {
            CollectionAssert.AreEqual(new[]{"North","NorthEast","East","SouthEast","South","SouthWest","West","NorthWest"},Enum.GetNames(typeof(UnitFacing)));
            foreach(UnitFacing facing in Enum.GetValues(typeof(UnitFacing)))Assert.True(CharacterMotionCatalog.Supports(facing));
            Assert.False(CharacterMotionCatalog.Supports((UnitFacing)8));
            Assert.False(CharacterMotionCatalog.SupportsLegacy(UnitFacing.North));Assert.False(CharacterMotionCatalog.SupportsLegacy(UnitFacing.South));
        }
        [Test]public void CadenceAndImpactPresentationLeaveCombatStateUntouchedAndPauseFreezesAllTransforms()
        {
            var root=new GameObject("idle-cadence-contract");var texture=new Texture2D(2,2);
            var sprite=Sprite.Create(texture,new Rect(0,0,2,2),new Vector2(.5f,0),2);
            try
            {
                var definition=new UnitDefinition{Id="idle-probe",MaxHealth=50,Damage=3,AttackInterval=1.2f,AttackWindup=.4f,MoveInterval=.9f,IQSpeed=5};
                var stats=UnitStats.FromDefinition(definition);var unit=root.AddComponent<WhelpUnit>();unit.Initialize("idle-probe",BoardSide.Blue,stats);
                var art=new UnitArt{Id="idle-probe",Portrait=sprite,IdlePauseMin=3,IdlePauseMax=3,IdleVariation=0};
                for(int d=0;d<8;d++)art.IdleDirections[d]=sprite;
                var view=root.AddComponent<UnitPresentation>();view.Configure(unit,null,art);
                view.AdvancePreview(.1f);var scale=view.VisualRoot.localScale;
                view.AdvancePreview(1);Assert.AreEqual(scale,view.VisualRoot.localScale);
                view.AdvancePreview(2.5f);var pos=view.VisualRoot.localPosition;scale=view.VisualRoot.localScale;
                view.AdvancePreview(0);Assert.AreEqual(scale,view.VisualRoot.localScale);Assert.AreEqual(pos,view.VisualRoot.localPosition);
                Assert.AreEqual(50,unit.CurrentHealth);Assert.AreEqual(1.2f,stats.AttackInterval);Assert.AreEqual(.4f,stats.AttackWindup);Assert.AreEqual(.9f,stats.MoveInterval,.00001f);Assert.AreEqual(5,stats.IQSpeed);
                Assert.IsNull(unit.CurrentCell);
            }
            finally{Object.DestroyImmediate(root);Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);}
        }
        [Test]public void ExistingHopAndCombatCurvesMeetContinuouslyAtTheirPhaseBoundaries()
        {
            foreach(string id in new[]{"anuik","atong","tokoro","flo","suki","kazuru","martio","aky"})
            {
                var hop=TileHopProfile.For(id);
                Assert.AreEqual(0,hop.Flight(hop.Prepare),.000001f);Assert.AreEqual(1,hop.Flight(hop.Prepare+hop.Air),.000001f);
                Assert.That(hop.Flight(hop.Prepare+.00001f),Is.LessThan(.0001f));
                if(!CharacterCombatMotion.Supports(id))continue;
                var clip=new UnitDirectionalAnimation();
                var before=CharacterCombatMotion.Evaluate(id,clip,Vector3.right,1,0,false);
                var contact=CharacterCombatMotion.Evaluate(id,clip,Vector3.right,1,0,true);
                Assert.That(Vector3.Distance(before.Offset,contact.Offset),Is.LessThan(.00001f),id);
                Assert.That(Vector3.Distance(before.Scale,contact.Scale),Is.LessThan(.00001f),id);
                var end=CharacterCombatMotion.Evaluate(id,clip,Vector3.right,1,1,true);
                Assert.That(end.Offset.magnitude,Is.LessThan(.00001f),id);Assert.That(Vector3.Distance(Vector3.one,end.Scale),Is.LessThan(.00001f),id);
            }
        }
        [Test]public void FallbackBasicAndSuperTransformsJoinAcrossTheActualContactBoundary()
        {
            var root=new GameObject("fallback-motion-contract");var texture=new Texture2D(2,2);
            var sprite=Sprite.Create(texture,new Rect(0,0,2,2),new Vector2(.5f,0),2);
            try
            {
                var art=new UnitArt{Id="fallback-contract",Portrait=sprite,PreferDirectionalClips=true};
                for(int i=0;i<8;i++)art.DirectionalAnimations[i]=new UnitDirectionalAnimation{Idle=new[]{sprite},Special=new[]{sprite,sprite,sprite},SpecialDuration=1,SpecialReleasePoint=.5f,SpecialLungeDistance=.15f,SpecialPunchScale=.1f};
                var view=root.AddComponent<UnitPresentation>();view.Configure(null,null,art);view.Face(1,0);
                view.Attack(Vector3.right,false,.4f);view.AdvancePreview(.39999f);
                var before=view.VisualRoot.localScale;var offset=view.VisualRoot.localPosition;
                view.AdvancePreview(.00002f);
                Assert.That(Vector3.Distance(before,view.VisualRoot.localScale),Is.LessThan(.0001f));Assert.That(Vector3.Distance(offset,view.VisualRoot.localPosition),Is.LessThan(.0001f));
                view.Configure(null,null,art);view.Face(1,0);view.UseAbility();view.AdvancePreview(.49999f);
                before=view.VisualRoot.localScale;offset=view.VisualRoot.localPosition;
                view.AdvancePreview(.00002f);
                Assert.That(Vector3.Distance(before,view.VisualRoot.localScale),Is.LessThan(.0001f));Assert.That(Vector3.Distance(offset,view.VisualRoot.localPosition),Is.LessThan(.0001f));
            }
            finally{Object.DestroyImmediate(root);Object.DestroyImmediate(sprite);Object.DestroyImmediate(texture);}
        }
    }
}
