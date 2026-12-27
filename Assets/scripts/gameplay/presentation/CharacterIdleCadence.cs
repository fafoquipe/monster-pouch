using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // Presentation-only, allocation-free sampling. Never consumes UnityEngine.Random or a simulation clock.
    public static class CharacterIdleCadence
    {
        public readonly struct Pose
        {
            public readonly float Progress, Envelope, Pause, Duration, Amount;
            public readonly bool IsGesturing;
            public Pose(float progress,float pause,float duration,float amount,bool active)
            {
                Progress=progress;Pause=pause;Duration=duration;Amount=amount;IsGesturing=active;
                float wave=active?Mathf.Sin(progress*Mathf.PI):0;
                Envelope=wave*wave; // Position and velocity settle at both ends of the gesture.
            }
            public float IllustrationClock=>IsGesturing&&Progress>=.15f&&Progress<.85f?1.7f:0;
            public int Frame(int count)
            {
                if(count<=1||!IsGesturing)return 0;
                int frame=Mathf.FloorToInt(Progress*(count+1));
                return frame>=count?0:Mathf.Max(0,frame);
            }
        }
        public static uint Seed(string id,int actor=0)
        {
            unchecked
            {
                uint h=2166136261;
                if(id!=null)foreach(char c in id)h=(h^c)*16777619;
                return (h^(uint)actor)*16777619;
            }
        }
        static float Noise(uint seed)
        {
            unchecked{seed^=seed>>16;seed*=0x7feb352d;seed^=seed>>15;seed*=0x846ca68b;seed^=seed>>16;}
            return (seed&0x00ffffff)/16777215f;
        }
        static float Value(float value,float fallback,float min,float max)
            =>float.IsNaN(value)||float.IsInfinity(value)?fallback:Mathf.Clamp(value,min,max);
        public static Pose Sample(UnitArt art,float elapsed,uint seed)
        {
            float min=Value(art?.IdlePauseMin??2.8f,2.8f,0,30);
            float max=Mathf.Max(min,Value(art?.IdlePauseMax??5.5f,5.5f,0,30));
            float variation=Value(art?.IdleVariation??.35f,.35f,0,1);
            float pause=Mathf.Lerp(min,max,Mathf.Lerp(.5f,Noise(seed),variation));
            float duration=Value(art?.IdleGestureDuration??1.6f,1.6f,.2f,8)/(art?.EffectiveIdleSpeed??UnitArt.DefaultIdlePlaybackSpeed);
            duration*=Mathf.Lerp(1,Mathf.Lerp(.85f,1.15f,Noise(seed^0x9e3779b9)),variation);
            float amount=Value(art?.IdleMotionAmount??.6f,.6f,0,1)*Mathf.Lerp(1,Mathf.Lerp(.8f,1.2f,Noise(seed^0x85ebca6b)),variation);
            if(float.IsNaN(elapsed)||float.IsInfinity(elapsed)||elapsed<0)elapsed=0;
            float phase=Mathf.Repeat(elapsed,pause+duration);
            bool active=phase>=pause;
            return new Pose(active?Mathf.Clamp01((phase-pause)/duration):0,pause,duration,amount,active);
        }
    }
}
