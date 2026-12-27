using UnityEngine;

namespace MonsterPouch.Local
{
    // The MoE theme belongs to the loading artwork; Fafo keeps its separate signature.
    [DisallowMultipleComponent]
    public sealed class StartupMusicPlayer : MonoBehaviour
    {
        public const string ResourcePath="MonsterPouch/Music/Startup/moe-puertas-de-eronya-loop";
        const string VolumeKey="monster-pouch.music-volume";
        const float MixGain=.55f;
        AudioSource voice;
        bool started,paused;
        float entry;

        public bool HasStarted=>started;
        public AudioSource Voice=>voice;
        public void Configure()
        {
            if(voice!=null)return;
            voice=gameObject.AddComponent<AudioSource>();
            voice.playOnAwake=false;voice.loop=false;voice.spatialBlend=0;voice.priority=40;
            voice.volume=0;voice.clip=Resources.Load<AudioClip>(ResourcePath);
        }
        public void Present(float visibleAge,float opacity)
        {
            if(voice==null||voice.clip==null||paused)return;
            if(visibleAge<FafoStudioIntro.Duration)return;
            if(!started){started=true;entry=visibleAge;voice.Play();}
            float attack=Mathf.Clamp01((visibleAge-entry)/.06f);
            voice.volume=MixGain*Mathf.Clamp01(PlayerPrefs.GetFloat(VolumeKey,.65f))*Mathf.Clamp01(opacity)*attack;
        }
        void OnApplicationPause(bool value)
        {
            paused=value;
            if(voice==null)return;
            if(value)voice.Pause();else if(started)voice.UnPause();
        }
        void OnDisable(){if(voice!=null)voice.Stop();}
    }
}
