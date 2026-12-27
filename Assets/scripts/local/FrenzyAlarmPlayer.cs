using System;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    // The simulation owns entry; the decisive-round scenery can precede actual Frenzy.
    [DisallowMultipleComponent]
    public sealed class FrenzyAlarmPlayer : MonoBehaviour
    {
        public const string ResourcePath = "MonsterPouch/Sfx/Frenzy/frenzy-alarm";
        public const float Gain = .72f;
        MatchController match;
        CombatSimulation simulation;
        Func<float> effectsVolume;
        AudioSource source;
        bool entryConsumed, paused, appPaused;

        public int PlayedCount { get; private set; }
        public bool IsPlaying => source != null && source.volume > 0f && source.isPlaying;

        public void Configure(MatchController owner, Func<float> volume)
        {
            Stop();
            match = owner;
            effectsVolume = volume;
            simulation = null;
            entryConsumed = false;
            if (source == null)
            {
                var child = new GameObject("Frenzy alarm");
                child.transform.SetParent(transform, false);
                source = child.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.loop = false;
                source.spatialBlend = 0f;
                source.priority = 64;
                source.ignoreListenerPause = false;
            }
            source.clip = Resources.Load<AudioClip>(ResourcePath);
        }

        void Update()
        {
            if (source == null) return;
            var current = match != null ? match.Simulation : null;
            if (!ReferenceEquals(simulation, current))
            {
                Stop();
                simulation = current;
                entryConsumed = false;
            }
            source.volume = effectsVolume == null ? 0f : Mathf.Clamp01(effectsVolume()) * Gain;
            if (match == null || match.Phase != MatchPhase.Combat || simulation == null || !simulation.Frenzy.IsActive)
            {
                Stop();
                return;
            }

            bool shouldPause = match.Paused || appPaused;
            if (!entryConsumed)
            {
                // Consume even a muted entry: enabling effects later must not replay an old warning.
                if (source.volume <= 0f) entryConsumed = true;
                else if (!shouldPause)
                {
                    entryConsumed = true;
                    if (source.clip != null)
                    {
                        source.Play();
                        PlayedCount++;
                    }
                }
            }
            if (source.volume <= 0f) { Stop(); return; }
            if (shouldPause == paused) return;
            if (shouldPause) source.Pause();
            else source.UnPause();
            paused = shouldPause;
        }

        void Stop()
        {
            if (source != null) source.Stop();
            paused = false;
        }

        void OnApplicationPause(bool value)
        {
            appPaused = value;
            if (value && source != null) { source.Pause(); paused = true; }
        }
        void OnDisable() { Stop(); }
        void OnDestroy() { Stop(); }
    }
}
