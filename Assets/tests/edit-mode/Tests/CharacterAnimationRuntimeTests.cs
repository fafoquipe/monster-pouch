using System;
using System.Linq;
using System.Reflection;
using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Local;
using NUnit.Framework;
using UnityEngine;
using Object=UnityEngine.Object;

namespace MonsterPouch.Gameplay.Tests.EditMode
{
    public sealed class CharacterAnimationRuntimeTests
    {
        GameObject root;Texture2D texture;Sprite idle,action;
        [SetUp]public void Setup()
        {
            root=new GameObject("animation-runtime-contract");texture=new Texture2D(4,4);texture.SetPixels(Enumerable.Repeat(Color.white,16).ToArray());texture.Apply();
            idle=Sprite.Create(texture,new Rect(0,0,2,4),new Vector2(.5f,0),4);action=Sprite.Create(texture,new Rect(2,0,2,4),new Vector2(.5f,0),4);
        }
        [TearDown]public void Cleanup(){Object.DestroyImmediate(root);Object.DestroyImmediate(idle);Object.DestroyImmediate(action);Object.DestroyImmediate(texture);}
        CharacterActionAnimation Profile(Sprite sprite)
        {
            var p=new CharacterActionAnimation{VisualDuration=.6f};for(int i=0;i<8;i++)p.DirectionalClips[i]=new CharacterActionClip{Frames=new[]{sprite}};return p;
        }
        UnitPresentation View(out BattleUnit unit,out UnitStats stats,out UnitArt art)
        {
            var d=new UnitDefinition{Id="visual-test",MaxHealth=100,Damage=3,AttackInterval=1.4f,AttackWindup=.8f,MoveInterval=1.2f,IQSpeed=6};
            stats=UnitStats.FromDefinition(d);unit=root.AddComponent<WhelpUnit>();unit.Initialize("visual-test",MonsterPouch.Gameplay.Board.BoardSide.Blue,stats);
            art=new UnitArt{Id="visual-test",Portrait=idle};for(int i=0;i<8;i++)art.IdleDirections[i]=idle;
            var view=root.AddComponent<UnitPresentation>();view.Configure(unit,null,art);return view;
        }
        [Test]public void IdleSpeedControlsDirectionalFramesWithoutChangingAttackCadence()
        {
            var view=View(out _,out var stats,out var art);
            float cadence=stats.AttackInterval;
            for(int i=0;i<8;i++)
                art.DirectionalAnimations[i]=new UnitDirectionalAnimation{Idle=new[]{idle,action},IdleFramesPerSecond=4};
            art.IdlePauseMin=art.IdlePauseMax=.2f;art.IdleGestureDuration=1;art.IdleVariation=0;
            art.IdlePlaybackSpeed=.25f;
            view.AdvancePreview(.5f);
            Assert.AreSame(idle,view.Renderer.sprite);
            art.IdlePlaybackSpeed=2;
            view.AdvancePreview(.01f);
            Assert.AreSame(action,view.Renderer.sprite);
            Assert.AreEqual(cadence,stats.AttackInterval);
            art.IdlePlaybackSpeed=0;
            Assert.AreEqual(UnitArt.DefaultIdlePlaybackSpeed,art.EffectiveIdleSpeed);
        }
        [Test]public void DagataTravelsBetweenTwoSimulationTicks()
        {
            var timing=new DagataJumpTiming(0,2,4,1,1);
            Assert.AreEqual(.125f,timing.TravelProgress(2.5f),.0001f);
            Assert.AreEqual(1f,timing.TravelProgress(8.5f));
        }
        [Test]public void SixActionSlotsAreDistinctSerializableAndDoNotEnterCombatStats()
        {
            var set=new CharacterAnimationSet();set.Basic.PlaybackSpeed=2;set.Main.PlaybackSpeed=3;set.Passive.PlaybackSpeed=4;
            for(int i=0;i<3;i++)set.Tricks[i].PlaybackSpeed=5+i;
            var clone=JsonUtility.FromJson<CharacterAnimationSet>(JsonUtility.ToJson(set));
            Assert.AreEqual(2,clone.Basic.PlaybackSpeed);Assert.AreEqual(3,clone.Main.PlaybackSpeed);Assert.AreEqual(4,clone.Passive.PlaybackSpeed);
            CollectionAssert.AreEqual(new[]{5f,6f,7f},clone.Tricks.Select(t=>t.PlaybackSpeed));
            Assert.False(typeof(UnitStats).GetMembers(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic).Any(m=>m.Name.Contains("PlaybackSpeed")));
        }
        [Test]public void PassiveAndEachTrickPreviewTheirActualOwnClipWithoutChangingCadenceOrIQ()
        {
            var view=View(out var unit,out var stats,out var art);var set=new CharacterAnimationSet{Basic=Profile(idle),Main=Profile(idle),Passive=Profile(action)};
            for(int i=0;i<3;i++)set.Tricks[i]=Profile(action);view.SetAnimationProfiles(set);
            float cadence=stats.AttackInterval,preparation=stats.AttackWindup;int hp=unit.CurrentHealth,iq=stats.IQSpeed;
            foreach(var profile in new[]{set.Passive}.Concat(set.Tricks))
            {
                profile.PlaybackSpeed=2;profile.PreparationSpeed=3;profile.ReleaseSpeed=4;profile.RecoverySpeed=5;
                view.PreviewAction(profile,"passive-or-trick");view.AdvancePreview(.2f);Assert.AreSame(action,view.Renderer.sprite);
                Assert.AreEqual(cadence,stats.AttackInterval);Assert.AreEqual(preparation,stats.AttackWindup);Assert.AreEqual(hp,unit.CurrentHealth);Assert.AreEqual(iq,stats.IQSpeed);
                view.StopPreviewAction();Assert.AreSame(idle,view.Renderer.sprite);
            }
        }
        [Test]public void EmptyPerActionClipsUseExistingAuthoredArtAndStillAnimate()
        {
            var view=View(out var unit,out var stats,out var art);var set=new CharacterAnimationSet();view.SetAnimationProfiles(set);
            view.PreviewAction(set.Tricks[0]);view.AdvancePreview(.15f);
            Assert.NotNull(view.Renderer.sprite);Assert.Greater(view.VisualRoot.localScale.x,0);Assert.True(view.IsPreviewingAction);
        }
        [Test]public void ExactNewEffectIdsLegacyAliasesAndPassivePrincipalResolveToCorrectSlots()
        {
            var character=ScriptableObject.CreateInstance<CharacterDefinition>();var ability=ScriptableObject.CreateInstance<CharacterAbility>();var upgrade=ScriptableObject.CreateInstance<CharacterAbility>();
            character.Ability=ability;ability.Definition.EffectId="serya-avance-de-la-llama";character.General.PassiveAbility=new TrickDefinition{EffectId="extra-passive"};
            upgrade.Definition.EffectId="new-trick-id";character.Upgrades[2]=upgrade;var set=character.Animations;
            Assert.AreSame(set.Main,set.Resolve(character,"serya-avance-de-la-llama"));Assert.AreSame(set.Passive,set.Resolve(character,"extra-passive"));
            Assert.AreSame(set.Tricks[2],set.Resolve(character,"new-trick-id"));Assert.AreSame(set.Tricks[2],set.Resolve(character,"visual-trick-2"));
            ability.Definition.EffectId="pokrak-bubbles";Assert.AreSame(set.Main,set.Resolve(character,"pokrak-super"));
            character.Ability=null;character.General.BaseAbility=null;Assert.AreSame(set.Main,set.Resolve(character,"extra-passive"));
            Object.DestroyImmediate(character);Object.DestroyImmediate(ability);Object.DestroyImmediate(upgrade);
        }
        [Test]public void ProjectilePlaybackChangesArtTimeButLeavesPathAndArrivalClockUnchanged()
        {
            var character=ScriptableObject.CreateInstance<CharacterDefinition>();var attack=ScriptableObject.CreateInstance<CharacterAttack>();character.Attack=attack;
            var slot=new ProjectileVisualSlot{VariantId="flight",OverrideSize=false};attack.ProjectileVisuals=new[]{slot};character.Animations.Basic.ProjectilePlaybackSpeed=3;
            var resolved=ProjectileVisualSizing.Resolve(character,ProjectileVisualSource.Basic,"flight");Assert.AreEqual(.6f,resolved.AnimationTime(.2f),.0001f);
            Assert.AreEqual(1,slot.PlaybackSpeed);Assert.False(slot.OverridePlaybackSpeed,"The shared asset must not be mutated.");
            float first=ProjectileFlightRendering.VisualElapsed(.1f,.1f,.02f,.5f,.1f);
            slot.OverridePlaybackSpeed=true;slot.PlaybackSpeed=7;Assert.AreEqual(first,ProjectileFlightRendering.VisualElapsed(.1f,.1f,.02f,.5f,.1f));
            Object.DestroyImmediate(character);Object.DestroyImmediate(attack);
        }
        [Test]public void SelectionAndBriefSizesAreIndependentForHeroesAndPieces()
        {
            foreach(bool hero in new[]{true,false})
            {
                var d=new UnitDefinition{IsMonster=hero};var art=new UnitArt{BriefSizePercent=75,SelectionSizePercent=180,LobbySizePercent=120,ShelfSizePercent=90};
                Assert.AreEqual(.75f,art.GetBriefScale(),.0001f);Assert.AreEqual(1.8f,art.GetSelectionScale(),.0001f);
                art.BriefSizePercent=40;Assert.AreEqual(1.8f,art.GetSelectionScale(),.0001f);Assert.AreEqual(1.2f,art.GetLobbyScale(),.0001f);Assert.AreEqual(.9f,art.GetShelfScale(),.0001f);
                art.SelectionSizePercent=55;Assert.AreEqual(.4f,art.GetBriefScale(),.0001f);Assert.AreEqual(.55f,art.GetSelectionScale(),.0001f);
            }
        }
        [TestCase("atong","robtron-alternating-critical",true,true)]
        [TestCase("canonero-del-orvek","canonero-del-orvek-bomba-de-crater",false,true)]
        [TestCase("titanica","tina-frost-charge",false,false)]
        public void AuthoredImpactSuggestionsUseTheMainSlotAndRespectDisabledMotion(string id,string effect,bool critical,bool crack)
        {
            var character=Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");
            Assert.NotNull(character);Assert.AreEqual(id,character.Id);
            var profile=character.Animations.Resolve(character,effect);
            Assert.NotNull(profile);Assert.AreSame(character.Animations.Main,profile);
            Assert.False(profile.ShakeOnAction);Assert.Greater(profile.ShakeAmplitude,0);
            Assert.True(profile.ImpactShake(StrongImpactDefaults.SuggestedShake(id,effect,critical)));
            Assert.AreEqual(crack,profile.ImpactCrack(StrongImpactDefaults.Suggested(id,effect,critical)));
            var disabled=new CharacterActionAnimation{OverrideImpactDefaults=true};
            Assert.False(disabled.ImpactShake(StrongImpactDefaults.SuggestedShake(id,effect,critical)));
            Assert.False(StrongImpactDefaults.SuggestedShake(id,"basic",false));
        }
        [Test]public void OptionalCameraFeedbackIsBoundedAndRestoresCameraWhenDisabled()
        {
            var cameraObject=new GameObject("animation-camera");cameraObject.transform.SetParent(root.transform);var camera=cameraObject.AddComponent<Camera>();camera.transform.localPosition=new Vector3(1,2,-10);
            var feedback=root.AddComponent<CombatCharacterAnimationFeedback>();feedback.Configure(null,camera);
            feedback.StartShake(new CharacterActionAnimation{ShakeAmplitude=99,ShakeDuration=.1f,ShakeFrequency=24});
            typeof(CombatCharacterAnimationFeedback).GetMethod("LateUpdate",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(feedback,null);
            Assert.LessOrEqual(Vector3.Distance(new Vector3(1,2,-10),camera.transform.localPosition),.06001f);
            typeof(CombatCharacterAnimationFeedback).GetMethod("OnDisable",BindingFlags.Instance|BindingFlags.NonPublic).Invoke(feedback,null);
            Assert.AreEqual(new Vector3(1,2,-10),camera.transform.localPosition);
        }
    }
}
