using MonsterPouch.Gameplay.Characters;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        static readonly UnitDirectionalAnimation emptyAnimationClip=new UnitDirectionalAnimation();
        CharacterAnimationSet animationProfiles;
        CharacterDefinition animationOwner;
        CharacterActionAnimation authoredMain,authoredReaction;
        float reactionElapsed,reactionDuration;
        bool reactionBasic,previewActionActive;
        public CharacterAnimationSet AnimationProfiles=>animationProfiles;
        public bool IsPreviewingAction=>previewActionActive;
        public void SetAnimationProfiles(CharacterAnimationSet profiles,CharacterDefinition owner=null)
        {animationProfiles=profiles;animationOwner=owner;authoredMain=null;authoredReaction=null;previewActionActive=false;}
        void ConfigureAnimationProfiles(CharacterAnimationSet profiles)
        {
            string id=unit?.BaseStats.DefinitionId??art?.Id;
            var owner=string.IsNullOrEmpty(id)?null:Resources.Load<CharacterDefinition>("MonsterPouch/Characters/"+id+"/Character");
            SetAnimationProfiles(profiles??owner?.Animations,owner);
        }
        public CharacterActionAnimation ResolveActionAnimation(string effectId,bool basic=false)
        {
            if(IsInventedSuperEffect(effectId))return null;
            var result=animationProfiles?.Resolve(animationOwner,effectId,basic);
            // Legacy data stores several actual passives in Main. Presentation gives them
            // their explicit passive slot without granting a new Super to that character.
            if(!basic&&!HasVaultSuper&&result!=null&&ReferenceEquals(result,animationProfiles?.Main))
                return animationProfiles.Passive;
            return result;
        }

        // Preview explicitly plays any slot, including a passive or unpurchased Trick.
        // It does not call the simulation, award energy, apply effects or modify its cadence.
        public void PreviewAction(CharacterActionAnimation profile,string effectId=null)
        {
            if(profile==null||IsInventedSuperEffect(effectId)||!HasVaultSuper&&ReferenceEquals(profile,animationProfiles?.Main))return;
            previewActionActive=true;authoredReaction=profile;
            reactionBasic=ReferenceEquals(profile,animationProfiles?.Basic)||effectId=="basic";
            reactionElapsed=0;
            float fallback=reactionBasic&&unit!=null?Mathf.Max(.1f,CombatSimulation.GetAttackWindup(unit)+BasicAttackTiming.Tail(unit).x+BasicAttackTiming.Tail(unit).y):AbilityAnimationDuration;
            reactionDuration=profile.Duration(fallback);
            if(art!=null&&visualRoot!=null){ResetPose();RenderAuthoredReaction();ApplyIllustratedMotion();ApplySmoothPose();}
        }
        public void AdvancePreview(float deltaSeconds)
        {
            if(art==null||visualRoot==null)return;
            if(!previewActionActive){AdvancePresentation(deltaSeconds);return;}
            reactionElapsed+=FiniteDelta(deltaSeconds);ResetPose();RenderAuthoredReaction();ApplyIllustratedMotion();UpdateSorting();ApplySmoothPose();
            if(reactionElapsed>=reactionDuration)StopPreviewAction();
        }
        public void StopPreviewAction()
        {previewActionActive=false;authoredReaction=null;reactionElapsed=0;if(art!=null&&visualRoot!=null){ResetPose();AnimateIdle();ApplyIllustratedMotion();ApplySmoothPose();}}
        static float FiniteDelta(float value)=>float.IsNaN(value)||float.IsInfinity(value)?0:Mathf.Max(0,value);

        bool ObserveAuthoredEffect(string effectId)
        {
            var profile=ResolveActionAnimation(effectId);
            if(profile==null)return false;
            if(ReferenceEquals(profile,animationProfiles.Main))
            {
                authoredMain=profile;
                if(profile.HasBodyEdits(facing)||art?.Animation(facing)?.Special==null||art.Animation(facing).Special.Length==0)
                {
                    authoredReaction=profile;reactionDuration=profile.Duration(AbilityAnimationDuration);
                    reactionElapsed=UsesActionPreparation?.45f*reactionDuration:0;reactionBasic=false;
                }
                return false;
            } // Existing preparation/release clocks remain authoritative.
            authoredReaction=profile;reactionElapsed=0;reactionDuration=profile.Duration(AbilityPulseDuration);reactionBasic=false;
            return true;
        }
        void ClearMainActionReaction()
        {
            // A main gesture shares the special lifecycle. Passive/Trick reactions remain independent.
            if (authoredReaction != null && (ReferenceEquals(authoredReaction, authoredMain) ||
                ReferenceEquals(authoredReaction, animationProfiles?.Main)))
            { authoredReaction = null; reactionElapsed = 0; }
        }
        void RenderAuthoredReaction()
        {
            if(authoredReaction==null||dead||reviving||nativeActionRendered&&!previewActionActive)return;
            float progress=Mathf.Clamp01(reactionElapsed/Mathf.Max(.01f,reactionDuration));
            float sampled=progress<.45f?.45f*authoredReaction.Phase(progress/.45f,authoredReaction.PreparationSpeed):
                progress<.55f?.45f+.1f*authoredReaction.Phase((progress-.45f)/.1f,authoredReaction.ReleaseSpeed):
                .55f+.45f*authoredReaction.Phase((progress-.55f)/.45f,authoredReaction.RecoverySpeed);
            var clip=art.Animation(facing)??emptyAnimationClip;
            var frames=authoredReaction.Frames(facing);
            bool isMain=ReferenceEquals(authoredReaction,animationProfiles?.Main);
            var native=(reactionBasic||isMain)?NativeActionFrames(clip,reactionBasic,authoredReaction):
                NativeEightFrameAnimation.Complete(frames)?frames:null;
            if(native!=null)
            {
                bool released=progress>=.45f;
                // reactionDuration already incorporates VisualDuration; do not apply it twice.
                float preparation=authoredReaction.Phase(progress/.45f,authoredReaction.PreparationSpeed);
                float adjustment=reactionBasic||isMain?AttackTimingAdjustment:0f;
                float returnPhase=reactionBasic||isMain?NativeEightFrameAnimation.FollowThrough(
                    reactionElapsed-.45f*reactionDuration,.10f*reactionDuration,.45f*reactionDuration,adjustment):Mathf.Clamp01((progress-.55f)/.45f);
                float recovery=authoredReaction.Phase(returnPhase,authoredReaction.RecoverySpeed);
                if(previewActionActive||!attacking&&!specialActive&&actionPreparation.Source==null&&!moving)
                {
                    int drawing=NativeEightFrameAnimation.ActionFrame(preparation,recovery,released,adjustment);
                    ShowFrame(native[drawing],clip);
                    if(reactionBasic)SampleAttackMotion(native,drawing,preparation,recovery,released);
                    if(reactionBasic||isMain)
                        AccentNativeAttack(reactionBasic,preparation,recovery,released,reactionElapsed-.45f*reactionDuration);
                    if(isMain&&ReferenceEquals(native,clip.Special))body.flipX=clip.SpecialFlipX;
                    nativeActionRendered=true;
                }
                return;
            }
            if(frames==null||frames.Length==0)frames=reactionBasic?clip?.Attack:HasVaultSuper?clip?.Special:null;
            if((frames==null||frames.Length==0)&&HasVaultSuper)frames=clip?.Attack;
            var sprite=CharacterActionAnimation.Sample(frames,sampled)??art.Idle(facing);
            if(previewActionActive||!attacking&&!specialActive&&actionPreparation.Source==null&&!moving)
                ShowFrame(sprite,clip);
            // An effect without distinct artwork still animates using the established subtle pulse.
            float pulse=Mathf.Sin(progress*Mathf.PI);
            visualRoot.localScale*=1+pulse*Mathf.Max(.015f,art.AbilityPulseScale);
        }
        void ApplyAuthoredAnimation(float dt)
        {
            if(previewActionActive){reactionElapsed+=FiniteDelta(dt);RenderAuthoredReaction();if(reactionElapsed>=reactionDuration)StopPreviewAction();return;}
            if(dead||reviving||frozen){authoredReaction=null;return;}
            CharacterActionAnimation profile=null;bool basic=false;float progress=0;
            if(actionPreparation.Source!=null)
            {
                basic=!actionPreparation.IsSuper;profile=basic?animationProfiles?.Basic:animationProfiles?.Main;
                if(profile!=null)progress=.45f*BodyPhase(profile,actionPreparation.Progress,profile.PreparationSpeed,basic);
            }
            else if(attacking&&!specialActive)
            {
                profile=animationProfiles?.Basic;basic=true;
                if(profile!=null)
                {
                    if(attackElapsed<attackContactDelay)progress=.45f*BodyPhase(profile,attackElapsed/Mathf.Max(.001f,attackContactDelay),profile.PreparationSpeed,true);
                    else if(attackElapsed<attackContactDelay+attackHoldDuration)progress=.45f+.1f*BodyPhase(profile,(attackElapsed-attackContactDelay)/Mathf.Max(.001f,attackHoldDuration),profile.ReleaseSpeed,true);
                    else progress=.55f+.45f*BodyPhase(profile,(attackElapsed-attackContactDelay-attackHoldDuration)/Mathf.Max(.001f,attackRecoveryDuration),profile.RecoverySpeed,true);
                }
            }
            else if(specialActive)
            {
                profile=authoredMain??animationProfiles?.Main;
                if(profile!=null)
                {
                    if(phasedSpecial&&specialElapsed<specialCast)progress=.45f*BodyPhase(profile,specialElapsed/Mathf.Max(.001f,specialCast),profile.PreparationSpeed,false);
                    else if(phasedSpecial&&specialElapsed<specialCast+specialHold)progress=.45f+.1f*BodyPhase(profile,(specialElapsed-specialCast)/Mathf.Max(.001f,specialHold),profile.ReleaseSpeed,false);
                    else if(phasedSpecial)progress=.55f+.45f*BodyPhase(profile,(specialElapsed-specialCast-specialHold)/Mathf.Max(.001f,specialReturn),profile.RecoverySpeed,false);
                    else progress=BodyPhase(profile,specialElapsed/Mathf.Max(.001f,specialDuration),profile.ReleaseSpeed,false);
                }
            }
            if(!nativeActionRendered&&profile!=null&&profile.HasBodyEdits(facing))
            {
                var clip=art.Animation(facing)??emptyAnimationClip;var frames=profile.Frames(facing);
                if(frames==null||frames.Length==0)frames=basic?clip?.Attack:clip?.Special;
                var sprite=CharacterActionAnimation.Sample(frames,progress);if(sprite!=null)ShowFrame(sprite,clip);
            }
            if(authoredReaction!=null)
            {reactionElapsed+=FiniteDelta(dt);if(reactionElapsed>=reactionDuration)authoredReaction=null;else RenderAuthoredReaction();}
        }
        float BodyPhase(CharacterActionAnimation profile,float progress,float rate,bool basic)
        {
            float baseline=basic?Mathf.Max(.01f,attackContactDelay+attackHoldDuration+attackRecoveryDuration):Mathf.Max(.01f,AbilityAnimationDuration);
            return profile.Phase(progress,rate*baseline/profile.Duration(baseline));
        }
    }
}
