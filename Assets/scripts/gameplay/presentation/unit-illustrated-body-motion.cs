using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        CharacterMotionSet illustratedMotion;
        public bool UsesIllustratedMotion{get;private set;}
        public string IllustratedMotionPose{get;private set;}
        void ConfigureIllustratedMotion()
        {illustratedMotion=art?.PreferDirectionalClips==true?null:CharacterMotionCatalog.Load(unit?.BaseStats.DefinitionId??art?.Id);UsesIllustratedMotion=false;IllustratedMotionPose=null;}
        void ApplyIllustratedMotion()
        {
            UsesIllustratedMotion=false;IllustratedMotionPose=null;
            if(illustratedMotion==null||body==null||art==null||art.PreferDirectionalClips||!CharacterMotionCatalog.Supports(facing))return;
            // Retain authored displacement rigs and their existing orientation/landing states.
            if(displacementActive||backflipMotion||pullMotion||dashMotion||flightMotion||unit!=null&&unit.IsUnderground)return;
            CharacterMotionAction action=CharacterMotionAction.Idle;float progress=0;CharacterActionAnimation profile=null;
            if(dead||reviving){action=CharacterMotionAction.Down;}
            else if(previewActionActive||authoredReaction!=null&&!attacking&&!specialActive&&!moving&&actionPreparation.Source==null)
            {action=reactionBasic?CharacterMotionAction.Basic:CharacterMotionAction.Main;progress=reactionElapsed/Mathf.Max(.01f,reactionDuration);profile=authoredReaction;}
            else if(actionPreparation.Source!=null)
            {action=actionPreparation.IsSuper?CharacterMotionAction.Main:CharacterMotionAction.Basic;progress=.45f*actionPreparation.Progress;profile=actionPreparation.IsSuper?animationProfiles?.Main:animationProfiles?.Basic;}
            else if(specialActive)
            {
                action=CharacterMotionAction.Main;profile=authoredMain??animationProfiles?.Main;
                progress=phasedSpecial?(specialElapsed<specialCast?.45f*specialElapsed/Mathf.Max(.001f,specialCast):
                    specialElapsed<specialCast+specialHold?.45f+.1f*(specialElapsed-specialCast)/Mathf.Max(.001f,specialHold):
                    .55f+.45f*(specialElapsed-specialCast-specialHold)/Mathf.Max(.001f,specialReturn)):
                    specialElapsed/Mathf.Max(.01f,specialDuration);
            }
            else if(attacking)
            {
                action=CharacterMotionAction.Basic;profile=animationProfiles?.Basic;
                progress=attackElapsed<attackContactDelay?.45f*attackElapsed/Mathf.Max(.001f,attackContactDelay):
                    attackElapsed<attackContactDelay+attackHoldDuration?.45f+.1f*(attackElapsed-attackContactDelay)/Mathf.Max(.001f,attackHoldDuration):
                    .55f+.45f*(attackElapsed-attackContactDelay-attackHoldDuration)/Mathf.Max(.001f,attackRecoveryDuration);
            }
            else if(moving)
            {
                // Aniku and his clones share the authored two-leg directional hop.
                // Keep its launch/air/landing drawings; other actions and characters
                // continue using the common illustrated poses.
                var hop=art.Animation(facing)?.HopLeft;
                if(art.Id=="anuik"&&art.TravelMotion==UnitTravelMotion.WholeBodyHop&&art.WholeBodyHopUsesPoses&&
                    hop!=null&&hop.Length>=3&&hop[0]!=null&&hop[1]!=null&&hop[2]!=null)return;
                action=CharacterMotionAction.Hop;progress=moveElapsed/Mathf.Max(.01f,moveDuration);
            }
            // Explicit per-action frames chosen in the designer always win.
            if(profile?.Frames(facing)?.Length>0)return;
            if(!illustratedMotion.Sample(facing,action,progress,action==CharacterMotionAction.Idle?CharacterIdleCadence.Sample(art,idlePoseElapsed,idleSeed).IllustrationClock:idleElapsed,profile,out var sprite,out bool mirror,out string pose))return;
            var idle=illustratedMotion.Sprite("idle",facing);var reference=art.Idle(facing);if(idle==null||reference==null)return;
            float scale=reference.bounds.size.y/Mathf.Max(.001f,idle.bounds.size.y);float footOffset=0;
            if(VisibleReference(out var target)&&UnitVisibleGeometry.TryBounds(art.Id,idle,facing,out var visibleIdle))
            {scale=target.size.y/Mathf.Max(.001f,visibleIdle.size.y);footOffset=target.min.y-visibleIdle.min.y*scale;}
            body.enabled=true;body.sprite=sprite;body.flipX=mirror;
            body.transform.localPosition=Vector3.up*footOffset;body.transform.localRotation=Quaternion.identity;body.transform.localScale=Vector3.one*scale;
            torso.enabled=leftFoot.enabled=rightFoot.enabled=false;if(hammerJaw!=null)hammerJaw.enabled=false;if(hammerNeck!=null)hammerNeck.enabled=false;
            // The illustration owns its silhouette. Preserve the existing travel/lunge offset,
            // foot anchor and overall designer size, without distorting or projecting the new face.
            if(!dead&&!reviving){visualRoot.localRotation=Quaternion.identity;visualRoot.localScale=Vector3.one*baseScale;}
            UsesIllustratedMotion=true;IllustratedMotionPose=pose;
        }
    }
}
