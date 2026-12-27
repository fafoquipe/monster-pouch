using System;

namespace MonsterPouch.Local
{
    // Presentation checkpoints, not a claim about downloaded byte counts.
    public sealed class StartupLoadingProgress
    {
        public const float ToHalfSeconds=.9f, HalfPauseSeconds=.2f, ToCompleteSeconds=.45f;
        public const float CompleteHoldSeconds=1f, FadeSeconds=.65f;
        public const float MinimumVisibleSeconds=ToHalfSeconds+HalfPauseSeconds+ToCompleteSeconds+CompleteHoldSeconds;
        public float Progress { get; private set; }
        public float Fade { get; private set; }
        public bool IsFading { get; private set; }
        public bool Finished=>Fade>=1;
        public int Percentage=>Progress>=1?100:Math.Min(99,(int)Math.Floor(Progress*100+.0001f));
        float age, target=.5f, segmentStart=.5f, segmentAge, holdAge;

        public void Tick(float seconds,bool destinationReady,bool connectionIssue)
        {
            if(Finished)return;
            float step=Math.Max(0,Math.Min(.1f,seconds));
            if(IsFading){Fade=Math.Min(1,Fade+step/FadeSeconds);return;}
            if(Progress>=1)
            {
                holdAge+=step;
                if(holdAge+0.00001f>=CompleteHoldSeconds)IsFading=true;
                return;
            }
            age+=step;
            if(age<ToHalfSeconds+HalfPauseSeconds)
            {Progress=.5f*Smooth(age/ToHalfSeconds);return;}
            Progress=Math.Max(.5f,Progress);
            // A real ready destination also resolves an accepted offline/local fallback.
            // Loss of connectivity never creates a new requirement after readiness was committed.
            float next=destinationReady?1:connectionIssue?.67f:target;
            next=Math.Max(target,next);
            if(next!=target){target=next;segmentStart=Progress;segmentAge=0;}
            if(target<=Progress)return;
            segmentAge+=Math.Min(step,Math.Max(0,age-ToHalfSeconds-HalfPauseSeconds));
            float duration=target>=1?ToCompleteSeconds:.35f;
            Progress=segmentStart+(target-segmentStart)*Smooth(segmentAge/duration);
            if(segmentAge+0.00001f>=duration)Progress=target;
        }
        static float Smooth(float value){float t=Math.Max(0,Math.Min(1,value));return t*t*(3-2*t);}
    }
}
