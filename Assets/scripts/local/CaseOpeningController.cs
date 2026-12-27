using System;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Store ownership stays with the existing callback. The presentation drains
    // all requested steps in order, even when the three taps arrive immediately.
    public sealed class CaseOpeningController:MonoBehaviour
    {
        [SerializeField,Range(.45f,1.2f)] float secondsPerPose=.62f;
        [SerializeField,Range(.12f,.6f)] float finalPoseHold=.24f;
        public const float DefaultSecondsPerPose=.62f,DefaultFinalPoseHold=.24f;
        CasePouchGraphic picture;Text counter;Button hit;Func<bool> commit;Action reveal;Action<string> sound;
        CaseCelebrationGraphic glow;
        int lastFrame=-1,requiredTaps=3,settledPose;
        float stepAge,finalAge,presentationAge;
        Vector2 rest;
        float motionUnit;
        void RestorePose()
        {
            if(picture==null)return;
            picture.rectTransform.anchoredPosition=rest;
            picture.rectTransform.localRotation=Quaternion.identity;
        }
        bool completed,cancelled,configured;
        public int TapCount {get;private set;}
        public bool Committed {get;private set;}
        public bool PresentationComplete=>completed;
        public float OpenAmount=>picture!=null?picture.OpenAmount:0;
        public float SecondsPerPose=>Mathf.Clamp(secondsPerPose,.45f,1.2f);
        public float FinalPoseHold=>Mathf.Clamp(finalPoseHold,.12f,.6f);
        public void Configure(CasePouchGraphic art,Text progress,Button button,Func<bool> onCommit,Action onReveal,Action<string> onSound=null,int requiredTaps=3,CaseCelebrationGraphic glow=null)
        {
            if(hit!=null)hit.onClick.RemoveListener(Tap);
            if(configured)RestorePose();
            picture=art;counter=progress;hit=button;commit=onCommit;reveal=onReveal;sound=onSound;
            this.requiredTaps=Mathf.Clamp(requiredTaps,1,3);this.glow=glow;
            TapCount=settledPose=0;lastFrame=-1;stepAge=finalAge=presentationAge=0;
            Committed=completed=cancelled=false;configured=true;
            if(picture!=null)
            {
                rest=picture.rectTransform.anchoredPosition;
                motionUnit=Mathf.Min(picture.rectTransform.rect.width,picture.rectTransform.rect.height);
                picture.Pose(0,0);RestorePose();
            }
            if(glow!=null)glow.Opening(0,0,0);
            if(counter!=null)counter.text=this.requiredTaps==1?(GameText.Spanish?"TOCA PARA ABRIR":"TAP TO OPEN"):"0/3";
            if(hit!=null){hit.interactable=true;hit.onClick.AddListener(Tap);}
        }
        public void Tap()
        {
            if(!configured||cancelled||Committed||completed||lastFrame==Time.frameCount||!isActiveAndEnabled)return;
            lastFrame=Time.frameCount;
            if(TapCount==requiredTaps-1)
            {
                if(commit==null||!commit())
                {
                    sound?.Invoke("UI_error");
                    if(counter!=null)counter.text=(GameText.Spanish?"REINTENTAR":"RETRY")+(requiredTaps>1?" · "+TapCount+"/"+requiredTaps:"");
                    return;
                }
                Committed=true;if(hit!=null)hit.interactable=false;
            }
            TapCount++;sound?.Invoke(Committed?"UI_cofre_abrir":"UI_tap_suave");
            if(counter!=null)counter.text=requiredTaps==1?"":TapCount+"/3";
        }
        void Update()
        {
            if(!configured||cancelled||completed||picture==null)return;
            // A frame stall can slow the presentation, never jump over an entire
            // mouth pose or expose a reward while the opening is still in flight.
            float delta=Mathf.Min(.05f,Mathf.Max(0,Time.unscaledDeltaTime));
            presentationAge+=delta;
            int requested=requiredTaps==1?(TapCount>0?3:0):TapCount;
            bool moving=settledPose<requested;
            if(moving)
            {
                stepAge=Mathf.Min(SecondsPerPose,stepAge+delta);
                float eased=Mathf.SmoothStep(0,1,stepAge/SecondsPerPose);
                picture.Pose((settledPose+eased)/3f,0);
                if(stepAge>=SecondsPerPose){settledPose++;stepAge=0;picture.Pose(settledPose/3f,0);}
            }
            // Pull down against the latch, release, then land. Keep the
            // authored mouth and silhouette intact, even for queued taps.
            float u=stepAge/SecondsPerPose;
            float wind=Mathf.Sin(Mathf.PI*Mathf.Clamp01(u/.21f));
            float air=Mathf.Clamp01((u-.21f)/.68f);
            float lift=4*air*(1-air);
            float land=Mathf.Sin(Mathf.PI*Mathf.Clamp01((u-.89f)/.11f));
            float power=1+Mathf.Min(settledPose,2)*.36f;
            float sign=settledPose==1?-1:1;
            float tilt=sign*(wind*-2.6f+lift*Mathf.Cos(air*Mathf.PI)*5.3f)*power;
            float y=power*(.053f*lift-.011f*wind-.006f*land);
            if(!moving&&!Committed)
            {
                float pulse=Mathf.Clamp01(Mathf.Repeat(presentationAge,1.95f)/.51f);
                float sway=Mathf.Sin(Mathf.PI*pulse);
                tilt=sway*Mathf.Sin(pulse*4*Mathf.PI)*2.8f;
                y=sway*sway*.009f;
            }
            // Panels use the upper-left corner as their pivot. Rotate around
            // the painted centre without moving the hit area or changing layout.
            var turn=Quaternion.Euler(0,0,tilt);
            Vector3 center=Vector3.Scale(picture.rectTransform.rect.center,picture.rectTransform.localScale);
            picture.rectTransform.anchoredPosition=rest+Vector2.up*(y*motionUnit)+(Vector2)(center-turn*center);
            picture.rectTransform.localRotation=turn;
            if(glow!=null)
            {
                float flash=settledPose==3?1-Mathf.Clamp01(finalAge/FinalPoseHold):lift;
                glow.Opening(presentationAge,picture.OpenAmount,flash);
            }
            if(Committed&&settledPose==3)
            {
                // Begin the hold on the next frame, after the exact final pose
                // has been submitted to the canvas at least once.
                if(moving)return;
                finalAge+=delta;
                if(finalAge>=FinalPoseHold)
                {
                    RestorePose();completed=true;var callback=reveal;reveal=null;callback?.Invoke();
                }
            }
        }
        void OnDisable()
        {
            if(!configured)return;
            cancelled=true;if(hit!=null)hit.onClick.RemoveListener(Tap);
            RestorePose();
            commit=null;reveal=null;sound=null;
        }
        void OnDestroy(){if(hit!=null)hit.onClick.RemoveListener(Tap);commit=null;reveal=null;sound=null;}
    }
}
