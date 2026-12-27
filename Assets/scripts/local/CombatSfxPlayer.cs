using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    [Serializable] public sealed class CombatSfxEntry
    {
        public string characterId,basicLaunch,basicImpact,superCast,superImpact,barrelLand,barrelBurst,moonkenFlash;
        public string ClipFor(string cue)
        {
            switch(cue){case "basicLaunch":return basicLaunch;case "basicImpact":return basicImpact;
                case "superCast":return superCast;case "superImpact":return superImpact;
                case "barrelLand":return barrelLand;case "barrelBurst":return barrelBurst;
                case "moonkenFlash":return moonkenFlash;default:return null;}
        }
    }
    [Serializable] public sealed class CombatStatusSfxEntry {public string status,clip;}
    [Serializable] public sealed class CombatSfxCatalog
    {
        public CombatSfxEntry[] entries=Array.Empty<CombatSfxEntry>();
        public CombatStatusSfxEntry[] statusEntries=Array.Empty<CombatStatusSfxEntry>();
        public string statusApply;
    }
    // Bounded, non-spatial effects channel; the KO channel remains independent.
    public sealed class CombatSfxPlayer : MonoBehaviour
    {
        public const int VoiceLimit=10;
        const string ResourceRoot="MonsterPouch/Sfx/Combat/";
        readonly Dictionary<string,CombatSfxEntry> entries=new Dictionary<string,CombatSfxEntry>(StringComparer.Ordinal);
        readonly Dictionary<string,string> statusEntries=new Dictionary<string,string>(StringComparer.Ordinal);
        readonly Dictionary<string,AudioClip> clips=new Dictionary<string,AudioClip>(StringComparer.Ordinal);
        readonly Dictionary<string,float> nextClipTime=new Dictionary<string,float>(StringComparer.Ordinal);
        readonly Dictionary<(BattleUnit,string,long), (long Revision,int Reset)> statuses=new Dictionary<(BattleUnit,string,long),(long,int)>();
        readonly HashSet<(BattleUnit,string,long)> liveStatuses=new HashSet<(BattleUnit,string,long)>();
        readonly List<(BattleUnit,string,long)> removedStatuses=new List<(BattleUnit,string,long)>();
        readonly AudioSource[] voices=new AudioSource[VoiceLimit];
        readonly float[] gains=new float[VoiceLimit];
        MatchController match;CombatSimulation simulation;Func<float> volume;string fallbackStatus;bool paused;int statusTick=-1;
        public int PlayedCount {get;private set;}
        public int LoadedClipCount=>clips.Count;
        public bool IsPlaying
        {
            get
            {
                foreach (var voice in voices) if (voice != null && voice.isPlaying) return true;
                return false;
            }
        }
        public string LastClip {get;private set;}
        public void Configure(MatchController owner,Func<float> effectsVolume)
        {
            Unsubscribe();StopVoices();match=owner;volume=effectsVolume;
            entries.Clear();statusEntries.Clear();clips.Clear();
            var json=Resources.Load<TextAsset>(ResourceRoot+"catalog");
            var catalog=json==null?new CombatSfxCatalog():JsonUtility.FromJson<CombatSfxCatalog>(json.text);
            fallbackStatus=catalog?.statusApply;
            if(catalog?.entries!=null)foreach(var entry in catalog.entries)
                if(entry!=null&&!string.IsNullOrEmpty(entry.characterId))entries[entry.characterId]=entry;
            if(catalog?.statusEntries!=null)foreach(var entry in catalog.statusEntries)
                if(entry!=null&&!string.IsNullOrEmpty(entry.status))statusEntries[entry.status]=entry.clip;
            // Load each referenced resource once; missing resources stay silent without procedural substitutes.
            foreach(var entry in entries.Values)
                foreach(var cue in new[]{"basicLaunch","basicImpact","superCast","superImpact","barrelLand","barrelBurst","moonkenFlash"})Load(entry.ClipFor(cue));
            foreach(var clip in statusEntries.Values)Load(clip);Load(fallbackStatus);
            for(int i=0;i<voices.Length;i++)if(voices[i]==null)
            {
                var child=new GameObject("Combat SFX "+i);child.transform.SetParent(transform,false);
                var voice=voices[i]=child.AddComponent<AudioSource>();voice.playOnAwake=false;voice.loop=false;
                voice.spatialBlend=0;voice.priority=160;voice.ignoreListenerPause=false;
            }
            if(match!=null){match.CombatSound+=Cue;match.CombatStatusSound+=StatusCue;}
        }
        void Load(string id)
        {
            if(string.IsNullOrEmpty(id)||clips.ContainsKey(id))return;
            var clip=Resources.Load<AudioClip>(ResourceRoot+id);if(clip!=null)clips[id]=clip;
        }
        void BindSimulation()
        {
            if(match==null||match.Simulation==simulation)return;
            simulation=match.Simulation;statuses.Clear();statusTick=-1;nextClipTime.Clear();StopVoices();
        }
        void Cue(BattleUnit actor,string cue)
        {
            BindSimulation();if(actor==null||!entries.TryGetValue(actor.BaseStats.DefinitionId,out var entry))return;
            bool major=cue=="superCast"||cue=="superImpact"||cue=="barrelBurst"||cue=="barrelLand";
            Play(entry.ClipFor(cue),major?.50f:cue=="basicImpact"?.44f:.30f,major?5:cue=="basicImpact"?3:2,actor);
        }
        void StatusCue(BattleUnit actor,string status)
        {BindSimulation();Play(statusEntries.TryGetValue(status,out var clip)?clip:fallbackStatus,.18f,1,actor);}
        void Play(string id,float gain,int rank,BattleUnit origin)
        {
            if(!isActiveAndEnabled||match==null||match.Phase!=MatchPhase.Combat||match.Paused||
                string.IsNullOrEmpty(id)||volume==null||volume()<=0||!clips.TryGetValue(id,out var clip))return;
            float now=Time.unscaledTime;
            if(nextClipTime.TryGetValue(id,out var next)&&now<next)return;
            // Fill from the top of each tier. A burst of statuses cannot silence a hit
            // and a hit never cuts the tail of a voice that is already playing.
            int available=-1;
            int limit=rank>=5 ? VoiceLimit : rank>=3 ? VoiceLimit-2 : VoiceLimit-4;
            for(int i=limit-1;i>=0;i--)
                if(!voices[i].isPlaying){available=i;break;}
            if(available<0)return;
            var voice=voices[available];voice.clip=clip;voice.pitch=1;
            var cell=origin!=null ? origin.CurrentCell : null;
            float pan=cell==null ? 0f : Mathf.Lerp(-.30f,.30f,(float)cell.X/(BoardManager.Width-1));
            voice.panStereo=match.Mapper!=null && match.Mapper.Flipped ? -pan : pan;
            gains[available]=gain;
            voice.priority=192-rank*16;voice.volume=Mathf.Clamp01(volume())*gain;voice.Play();
            nextClipTime[id]=now+.065f;PlayedCount++;LastClip=id;
        }
        void Update()
        {
            if(match==null)return;
            BindSimulation();
            bool shouldPause=match.Paused;
            if(shouldPause!=paused)
            {foreach(var voice in voices)if(voice!=null){if(shouldPause)voice.Pause();else voice.UnPause();}paused=shouldPause;}
            for(int i=0;i<voices.Length;i++)if(voices[i]!=null)voices[i].volume=volume==null?0:Mathf.Clamp01(volume())*gains[i];
            if(match.Phase!=MatchPhase.Combat){StopVoices();statuses.Clear();return;}
            if(paused||simulation==null)return;
            int tick=Mathf.RoundToInt(simulation.Elapsed/CombatSimulation.TickDuration);
            if(statusTick==tick)return;statusTick=tick;liveStatuses.Clear();
            foreach(var pair in match.Actors)
            {
                var unit=pair.Value;if(unit==null)continue;
                var frame=simulation.CaptureStatusFrame(unit);if(!frame.IsActive)continue;
                foreach(var status in frame.Statuses)
                {
                    var key=(unit,status.Id,status.InstanceId);liveStatuses.Add(key);
                    bool changed=!statuses.TryGetValue(key,out var previous)||
                        previous.Revision!=status.ApplicationRevision||previous.Reset!=status.UnitResetVersion;
                    // Innate immunity glyphs are not repeated application sounds.
                    if(changed&&status.Id!="stun-immunity")StatusCue(unit,status.Id);
                    statuses[key]=(status.ApplicationRevision,status.UnitResetVersion);
                }
            }
            removedStatuses.Clear();foreach(var key in statuses.Keys)if(!liveStatuses.Contains(key))removedStatuses.Add(key);
            foreach(var key in removedStatuses)statuses.Remove(key);
        }
        void StopVoices(){foreach(var voice in voices)if(voice!=null)voice.Stop();}
        void Unsubscribe(){if(match!=null){match.CombatSound-=Cue;match.CombatStatusSound-=StatusCue;}}
        void OnDisable(){StopVoices();}
        void OnDestroy(){Unsubscribe();StopVoices();}
    }
}
