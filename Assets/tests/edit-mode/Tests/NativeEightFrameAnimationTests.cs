using System.Collections.Generic;
using System.Reflection;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Characters;
using UnityEditor;
using NUnit.Framework;
using UnityEngine;

namespace MonsterPouch.Tests.EditMode
{
    public sealed class NativeEightFrameAnimationTests
    {
        readonly List<Object> owned=new List<Object>();
        [TearDown] public void Cleanup(){foreach(var item in owned)if(item!=null)Object.DestroyImmediate(item);owned.Clear();}
        Sprite[] Frames()
        {
            var texture=new Texture2D(8,1);owned.Add(texture);var frames=new Sprite[8];
            for(int i=0;i<8;i++){frames[i]=Sprite.Create(texture,new Rect(i,0,1,1),Vector2.zero,1);owned.Add(frames[i]);}
            return frames;
        }
        UnitPresentation View(string id,out UnitArt art,out CharacterAnimationSet profiles)
        {
            art=new UnitArt{Id=id,PreferDirectionalClips=true,AuthoredBodyMotion=true,IdleMotionAmount=0};
            for(int i=0;i<8;i++)art.DirectionalAnimations[i]=new UnitDirectionalAnimation{Idle=Frames(),Attack=Frames(),Special=Frames(),FlipX=true,SpecialFlipX=false};
            profiles=new CharacterAnimationSet();var go=new GameObject("native action test");owned.Add(go);
            var view=go.AddComponent<UnitPresentation>();view.Configure(null,null,art,profiles);return view;
        }
        static void Set(UnitPresentation view,string name,object value)
            =>typeof(UnitPresentation).GetField(name,BindingFlags.NonPublic|BindingFlags.Instance).SetValue(view,value);

        [Test] public void EveryPlayableBasicMovesBetweenDrawingsAndKeepsItsContactPose()
        {
            int directions = 0;
            var ids = AssetDatabase.FindAssets("t:CharacterDefinition",
                new[] {"Assets/resources/MonsterPouch/Characters"});
            foreach (var guid in ids)
            {
                var character = AssetDatabase.LoadAssetAtPath<CharacterDefinition>(AssetDatabase.GUIDToAssetPath(guid));
                var art = new UnitArt { Id = character.Id, PreferDirectionalClips = true,
                    AuthoredBodyMotion = true, DirectionalAnimations = character.Visuals.DirectionalAnimations };
                var obj = new GameObject(character.Id);
                try
                {
                    var view = obj.AddComponent<UnitPresentation>();
                    view.Configure(null, null, art);
                    for (int d = 0; d < 8; d++)
                    {
                        var frames = art.DirectionalAnimations[d].Attack;
                        string label = character.Id + " " + (UnitFacing)d;
                        Assert.True(NativeEightFrameAnimation.Complete(frames), label);
                        view.Attack(Vector3.up, false, 1);
                        Set(view, "facing", (UnitFacing)d);
                        view.AdvancePresentation(.28f);
                        Assert.True(view.IsInterpolatingPose, label);
                        var mesh = view.VisualRoot.Find("continuous-pose").GetComponent<MeshFilter>().sharedMesh;
                        var before = mesh.vertices;
                        view.AdvancePresentation(.03f);
                        Assert.AreSame(frames[1], view.Renderer.sprite, label);
                        CollectionAssert.AreNotEqual(before, mesh.vertices, label);
                        view.AdvancePresentation(.691f);
                        Assert.AreSame(frames[4], view.Renderer.sprite, label);
                        Assert.False(view.IsInterpolatingPose, label + " contact");
                        Assert.False(view.Renderer.forceRenderingOff, label);
                        view.AdvancePresentation(2f);
                        directions++;
                    }
                }
                finally { Object.DestroyImmediate(obj); }
            }
            Assert.GreaterOrEqual(directions, 45 * 8);
        }
        [Test] public void PreparationCannotShowContactAndRecoveryVisitsEveryRemainingDrawing()
        {
            for(int i=0;i<4;i++)Assert.AreEqual(i,NativeEightFrameAnimation.ActionFrame((i+.1f)/4,0,false));
            Assert.AreEqual(3,NativeEightFrameAnimation.ActionFrame(1,0,false));
            Assert.AreEqual(4,NativeEightFrameAnimation.ActionFrame(0,0,true));
            for(int i=0;i<4;i++)Assert.AreEqual(4+i,NativeEightFrameAnimation.ActionFrame(1,(i+.1f)/4,true));
            Assert.AreEqual(7,NativeEightFrameAnimation.ActionFrame(1,1,true));
            Assert.AreEqual(0,NativeEightFrameAnimation.ActionFrame(float.NaN,0,false));
        }
        [TestCase("dagata")][TestCase("atong")][TestCase("suki")]
        public void RetimingKeepsReleaseAndSpendsTheAvailableTailOnTheReturn(string id)
        {
            float amount=NativeEightFrameAnimation.TimingAdjustment(id);
            const float hold=.08f, back=.16f;
            float Return(float seconds)=>NativeEightFrameAnimation.FollowThrough(seconds,hold,back,amount);
            Assert.AreEqual(4,NativeEightFrameAnimation.ActionFrame(1,Return(0),true,amount));
            Assert.AreEqual(1f,Return(hold+back+.00001f));
            var seen=new HashSet<int>();
            for(int tick=0;tick<=1000;tick++)
            {
                float phase=tick/1000f;
                seen.Add(NativeEightFrameAnimation.ActionFrame(phase,0,false,amount));
                seen.Add(NativeEightFrameAnimation.ActionFrame(1,Return(phase*(hold+back)),true,amount));
            }
            Assert.AreEqual(8,seen.Count);
            float oldMid=NativeEightFrameAnimation.FollowThrough(.20f,hold,back);
            if(id=="atong")Assert.AreEqual(oldMid,Return(.20f));
            else Assert.Less(Return(.20f),oldMid,"The body should still be returning later in the same cycle.");
            if(id=="dagata")
            {
                Assert.AreEqual(2,NativeEightFrameAnimation.ActionFrame(.77f,0,false,amount));
                Assert.AreEqual(5,NativeEightFrameAnimation.ActionFrame(1,Return(.08f),true,amount));
                Assert.AreEqual(4,NativeEightFrameAnimation.ActionFrame(1,NativeEightFrameAnimation.FollowThrough(.08f,hold,back),true));
            }
        }
        [TestCase("dagata")][TestCase("atong")][TestCase("suki")]
        public void NativeAttackUsesItsEightDrawingsInsteadOfOldProfilesOrJawSlicing(string id)
        {
            var view=View(id,out var art,out var profiles);
            for(int direction=0;direction<8;direction++)
            {
                var clip=art.DirectionalAnimations[direction];
                profiles.Basic.DirectionalClips[direction]=new CharacterActionClip{Frames=new[]{clip.Special[0],clip.Special[1],clip.Special[2]}};
                view.Attack(Vector3.down,false,1);Set(view,"facing",(UnitFacing)direction);
                view.AdvancePresentation(.8f);Assert.AreSame(clip.Attack[3],view.Renderer.sprite);
                view.AdvancePresentation(.2f);Assert.AreSame(clip.Attack[4],view.Renderer.sprite);
                Assert.True(view.Renderer.enabled);Assert.True(view.Renderer.flipX);Assert.False(view.IsInterpolatingPose);
                Assert.AreEqual(Quaternion.identity,view.VisualRoot.localRotation);
            }
        }
        [TestCase("dagata",false,1)]
        [TestCase("jabalinero",true,1)]
        [TestCase("canonero-del-orvek",true,-1)]
        [TestCase("sepora",true,-1)]
        public void BasicPlantsTheStepAndAccentsTheCharacterAtRelease(string id,bool projectile,int sign)
        {
            var view=View(id,out var art,out _);
            var destination=Vector3.up;
            view.Move(Vector3.zero,destination,1);
            view.AdvancePresentation(.2f);
            Assert.True(view.IsMoving);
            Vector3 previous=view.transform.position;
            view.Attack(view.transform.position+Vector3.right,projectile,1);
            Assert.True(view.IsMoving);
            Assert.AreEqual(previous,view.transform.position,"No teleport during a step");
            Assert.True(view.IsAttacking);
            var frames=art.Animation(UnitFacing.East).Attack;
            view.AdvancePresentation(.65f);
            Assert.AreSame(frames[2],view.Renderer.sprite);
            float windup=view.VisualRoot.localPosition.x;
            view.Face(-1,0);
            Assert.AreEqual(UnitFacing.East,view.Facing,"A targeting hint must not reverse an active strike.");
            view.AdvancePresentation(.35f);
            view.AdvancePresentation(.04f);
            Assert.AreSame(frames[4],view.Renderer.sprite);
            Assert.Greater(view.VisualRoot.localPosition.x*sign,.035f);
            Assert.Greater((view.VisualRoot.localPosition.x-windup)*sign,.035f);
            Assert.AreEqual(destination,view.transform.position);
            view.AdvancePresentation(.22f);
            Assert.That(view.VisualRoot.localPosition.x,Is.EqualTo(0f).Within(.001f));
        }

        [TestCase("atori",true)]
        [TestCase("suki",false)]
        [TestCase("popow",false)]
        public void SpecialPreviewAccentsAHeadbuttAndLeavesGuardAndRealDashPlanted(string id,bool leans)
        {
            var view=View(id,out _,out var profiles);
            view.PreviewAction(profiles.Main);
            view.AdvancePreview(.3f);
            Assert.AreEqual(leans,view.VisualRoot.localPosition.sqrMagnitude>.0001f);
            Assert.AreEqual(Vector3.zero,view.transform.position);
        }

        [Test] public void MainPreviewUsesAbsoluteSpecialFlipAndCannotInventASuperForVaultCharacters()
        {
            var view=View("suki",out var art,out var profiles);
            view.PreviewAction(profiles.Main);view.AdvancePreview(.3f);
            Assert.AreSame(art.Animation(UnitFacing.South).Special[4],view.Renderer.sprite);
            Assert.False(view.Renderer.flipX);Assert.False(view.IsInterpolatingPose);
            foreach(var id in new[]{"alboguera","dagata","jabalinero","la-minera","legionario","aky","atong","bugui","blotan","martio","trimol","tsu"})
            {
                view.StopPreviewAction();art.Id=id;view.PreviewAction(profiles.Main);Assert.False(view.IsPreviewingAction,id);
                profiles.Passive.DirectionalClips[4]=new CharacterActionClip{Frames=Frames()};
                view.PreviewAction(profiles.Passive,"visual-passive");Assert.True(view.IsPreviewingAction,id);Assert.True(view.Renderer.flipX);
                view.StopPreviewAction();view.PreviewAction(profiles.Basic,"basic");Assert.True(view.IsPreviewingAction,id);
            }
        }
        [Test] public void IncompleteOldSheetsRetainTheirLegacyPath()
        {
            Assert.False(NativeEightFrameAnimation.Complete(new Sprite[8]));
            var view=View("legacy",out var art,out var profiles);var clip=art.Animation(UnitFacing.South);
            clip.Attack=new[]{clip.Attack[0],clip.Attack[4],clip.Attack[7]};
            view.Attack(Vector3.down,false,1);view.AdvancePresentation(1);
            Assert.AreSame(clip.Attack[1],view.Renderer.sprite);
        }
    }
}
