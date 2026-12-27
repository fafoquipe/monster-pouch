using System;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        // Proposed MOE timing; not measured from the incomplete Clash Mini footage.
        [SerializeField, Min(0)] float arrivalLandingSeconds = .3f;
        [SerializeField, Min(0)] float arrivalBodyHeight = .30f;
        [SerializeField, Min(0)] float arrivalContactSeconds = .035f;
        [SerializeField] Vector2 arrivalSquash = new Vector2(1.08f,.90f);
        [SerializeField, Min(0)] float arrivalReboundHeight = .035f;
        Func<bool> arrivalAllowed, arrivalPaused;
        MonsterPouch.Gameplay.Units.BattleUnit arrivalUnit;
        int arrivalReset;
        float arrivalElapsed, arrivalDuration, arrivalHeight, arrivalDelay;
        float arrivalContact, arrivalRebound;
        Vector2 arrivalContactSquash;
        bool arrivalWithCombatActions;
        bool arrivalApplied;
        Vector3 arrivalBasePosition, arrivalBaseScale, arrivalPosePosition, arrivalPoseScale;
        public bool IsArrivalLanding => arrivalAllowed != null;
        public bool IsArrivalInProgress => IsArrivalLanding;
        public bool IsWaitingForArrival => IsArrivalInProgress && arrivalElapsed < arrivalDelay;

        public bool PlayArrivalLanding(Func<bool> authorized, Func<bool> paused, bool historical = false, float delay = 0, bool allowCombatActions = false)
        {
            CancelArrivalLanding();
            if(authorized == null || !authorized() || !isActiveAndEnabled || visualRoot == null || art == null ||
                arrivalLandingSeconds <= 0 || float.IsNaN(arrivalLandingSeconds) || float.IsInfinity(arrivalLandingSeconds))return false;
            arrivalAllowed=authorized;arrivalPaused=paused;arrivalUnit=unit;arrivalReset=unit?.CombatResetVersion??0;
            arrivalDelay=float.IsNaN(delay)||float.IsInfinity(delay)?0:Mathf.Max(0,delay);
            arrivalWithCombatActions=allowCombatActions;
            arrivalElapsed=0;arrivalDuration=historical ? .22f : arrivalLandingSeconds;arrivalHeight=historical ? .15f : arrivalBodyHeight;
            arrivalContact=arrivalContactSeconds;arrivalContactSquash=arrivalSquash;arrivalRebound=arrivalReboundHeight;
            ApplyRendererVisibility(explicitlyHidden || undergroundHidden);
            ApplyArrivalPose();
            return true;
        }

        // A server receipt replaces the speculative figure, not its visual clock.
        // Move the remaining pose without starting another drop or changing either unit.
        public bool ContinueArrivalLandingFrom(UnitPresentation source, Func<bool> authorized, Func<bool> paused)
        {
            if(source==null || source==this || !source.IsArrivalLanding || authorized==null || !authorized() ||
                !isActiveAndEnabled || visualRoot==null || art==null)return false;
            CancelArrivalLanding();
            arrivalAllowed=authorized;arrivalPaused=paused;arrivalUnit=unit;arrivalReset=unit?.CombatResetVersion??0;
            arrivalElapsed=source.arrivalElapsed;arrivalDuration=source.arrivalDuration;
            arrivalHeight=source.arrivalHeight;arrivalDelay=source.arrivalDelay;
            arrivalContact=source.arrivalContact;arrivalContactSquash=source.arrivalContactSquash;arrivalRebound=source.arrivalRebound;
            arrivalWithCombatActions=source.arrivalWithCombatActions;
            source.CancelArrivalLanding();
            ApplyRendererVisibility(explicitlyHidden || undergroundHidden);
            ApplyArrivalPose();
            return true;
        }

        public void CancelArrivalLanding()
        {
            RestoreArrivalPose();arrivalAllowed=arrivalPaused=null;arrivalUnit=null;arrivalDelay=0;arrivalWithCombatActions=false;
            ApplyRendererVisibility(explicitlyHidden || undergroundHidden);
        }

        // A hidden/recycled figure must never resume an old arrival on re-enable.
        void OnEnable()=>CancelArrivalLanding();
        void LateUpdate()=>AdvanceArrivalLanding(Time.unscaledDeltaTime);

        internal void AdvanceArrivalLanding(float dt)
        {
            RestoreArrivalPose();
            if(!IsArrivalLanding)return;
            if(!arrivalAllowed() || !isActiveAndEnabled || visualRoot==null || unit!=arrivalUnit || dead || frozen ||
                reviving || (!arrivalWithCombatActions && (moving || attacking || specialActive || explicitlyHidden)) ||
                unit!=null && (!unit.IsAlive || unit.CombatResetVersion!=arrivalReset || unit.IsUnderground))
            {CancelArrivalLanding();return;}
            bool wasWaiting=IsWaitingForArrival;
            if(arrivalPaused?.Invoke()!=true && !float.IsNaN(dt) && !float.IsInfinity(dt))arrivalElapsed+=Mathf.Max(0,dt);
            if(arrivalElapsed>=arrivalDelay+arrivalDuration){CancelArrivalLanding();return;}
            if(wasWaiting && !IsWaitingForArrival)ApplyRendererVisibility(explicitlyHidden || undergroundHidden);
            ApplyArrivalPose();
        }

        void ApplyArrivalPose()
        {
            if(IsWaitingForArrival)return;
            Vector3 pose=SampleArrivalLanding(Mathf.Max(0,arrivalElapsed-arrivalDelay),arrivalDuration,arrivalHeight,arrivalContact,arrivalContactSquash,arrivalRebound);
            float height=art.VitalsHeadAnchor.y>0 ? art.VitalsHeadAnchor.y*baseScale :
                art.Portrait!=null ? art.ReferencePixelWidth/art.Portrait.pixelsPerUnit*baseScale : baseScale*.65f;
            arrivalBasePosition=visualRoot.localPosition;arrivalBaseScale=visualRoot.localScale;
            arrivalPosePosition=arrivalBasePosition+Vector3.up*(height*pose.x);
            arrivalPoseScale=Vector3.Scale(arrivalBaseScale,new Vector3(pose.y,pose.z,1));
            visualRoot.localPosition=arrivalPosePosition;visualRoot.localScale=arrivalPoseScale;arrivalApplied=true;
            // The actor, occupied cell, depth root and separate contact shadow stay on the ground.
        }

        void RestoreArrivalPose()
        {
            // Update/death may already have supplied a new pose. Never overwrite it.
            if(arrivalApplied && visualRoot!=null && visualRoot.localPosition==arrivalPosePosition && visualRoot.localScale==arrivalPoseScale)
            {visualRoot.localPosition=arrivalBasePosition;visualRoot.localScale=arrivalBaseScale;}
            arrivalApplied=false;
        }

        internal static Vector3 SampleArrivalLanding(float elapsed,float duration,float height,float contact,Vector2 squash,float rebound)
        {
            if(duration<=0 || elapsed>=duration)return new Vector3(0,1,1);
            float drop=duration*.55f, touch=Mathf.Clamp(contact,0,duration*.2f);
            if(elapsed<drop){float t=Mathf.Clamp01(elapsed/drop);return new Vector3(height*(1-t*t),1,1);}
            if(touch>0 && elapsed<drop+touch)
            {float t=Mathf.Sin((elapsed-drop)/touch*Mathf.PI);return new Vector3(0,Mathf.Lerp(1,squash.x,t),Mathf.Lerp(1,squash.y,t));}
            float bounce=Mathf.InverseLerp(drop+touch,duration,elapsed);
            return new Vector3(Mathf.Sin(bounce*Mathf.PI)*rebound,1,1);
        }
    }
}
