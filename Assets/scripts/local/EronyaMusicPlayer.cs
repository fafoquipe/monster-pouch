using System;
using System.Collections.Generic;
using System.IO;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.Networking;

namespace MonsterPouch.Local
{
    [DisallowMultipleComponent]
    public sealed class EronyaMusicPlayer : MonoBehaviour
    {
        [Serializable] sealed class Manifest { public Cue[] tracks; }
        [Serializable] sealed class Cue
        {
            public string map, role, file;
            public bool loop;
            public float gain, beatSeconds, fadeIn, fadeOut;
        }

        const string MusicKey = "monster-pouch.music-volume";
        const string AmbienceKey = "monster-pouch.ambience-volume";
        const float MusicMixGain = .35f;
        const float DuckedGain = .35f;
        const float SelectionGain = .90f;
        const float DuckAttackSeconds = .08f;
        const float DuckHoldSeconds = .35f;
        const float DuckReleaseSeconds = .9f;
        readonly Dictionary<string,Dictionary<string,Cue>> tracks = new Dictionary<string,Dictionary<string,Cue>>();
        MatchController match;
        Func<bool> finalResultVerified;
        Func<bool> effectsPlaying;
        Func<bool> lobbyVisible;
        AudioSource source, ambience;
        Cue current, wanted;
        string trainingMap;
        AudioClip incoming;
        UnityWebRequest request;
        float musicVolume, envelope, exitDelay;
        float duckGain = 1f;
        double holdUntil;
        double selectionUntil;
        bool appPaused, suspended;

        public float MusicVolume => musicVolume;
        public float AmbienceVolume => ambience.volume;
        public string CurrentFile => current?.file;

        public void Configure(MatchController owner, Func<bool> verified, Func<bool> audibleEffectsPlaying = null,
            Func<bool> visibleLobby = null)
        {
            if (source != null) return;
            match = owner;
            finalResultVerified = verified;
            effectsPlaying = audibleEffectsPlaying;
            lobbyVisible = visibleLobby;
            source = NewSource("Music", 32);
            ambience = NewSource("Ambience", 160);
            musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, .65f));
            ambience.volume = Mathf.Clamp01(PlayerPrefs.GetFloat(AmbienceKey, .65f));
            var manifest = Resources.Load<TextAsset>("MonsterPouch/Music/normal");
            if (manifest == null) { Debug.LogError("Missing Eronya music manifest."); return; }
            foreach (var cue in JsonUtility.FromJson<Manifest>(manifest.text).tracks)
            {
                if (!tracks.TryGetValue(cue.map, out var group))
                    tracks.Add(cue.map, group = new Dictionary<string,Cue>());
                group.Add(cue.role, cue);
            }
        }

        AudioSource NewSource(string channel, int priority)
        {
            var child = new GameObject(channel);
            child.transform.SetParent(transform, false);
            var voice = child.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 0;
            voice.priority = priority;
            return voice;
        }

        public void SetMusicVolume(float value)
        {
            musicVolume = Mathf.Clamp01(value);
            ApplyVolume();
            PlayerPrefs.SetFloat(MusicKey, musicVolume);
            PlayerPrefs.Save();
        }

        public void SetAmbienceVolume(float value)
        {
            ambience.volume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(AmbienceKey, ambience.volume);
            PlayerPrefs.Save();
        }

        Cue Select()
        {
            // The tutorial uses the selected board independently of the previous BO5 maps.
            if (match.IsTraining) trainingMap ??= CardTableTheme.MapId(CardTableTheme.Current);
            else trainingMap = null;
            string map = trainingMap ?? match.RoundMap, role = "base";
            if (match.Phase == MatchPhase.Menu) { map = "lobby"; role = "lobby"; }
            else if (match.Phase == MatchPhase.MatchResult && (!match.IsOnline || finalResultVerified?.Invoke() == true)
                && RoundResultAudioPlayer.FinalMusicReady(match))
                role = match.PlayerWins >= match.WinsToWin ? "win" : "loss";
            else if (!match.IsTraining && match.DecisiveMusicSide.HasValue)
            {
                map = match.MapForSide(match.DecisiveMusicSide.Value);
                role = "decisive";
            }
            return tracks.TryGetValue(map, out var group) && group.TryGetValue(role, out var cue) ? cue : null;
        }

        void Update()
        {
            if (match == null || source == null) return;
            // Never consume a song underneath startup artwork or onboarding. A new
            // request is made only when the destination is actually visible.
            if (LoadingArtworkScreen.IsBlocking || match.Phase == MatchPhase.Menu && lobbyVisible?.Invoke() == false)
            {
                StopPlayback();
                return;
            }
            SetSuspended(appPaused || match.Paused);
            if (suspended) return;
            var cue = Select();
            if (cue != wanted) Request(cue);
            if (request != null && request.isDone) FinishLoad();
            float dt = Time.unscaledDeltaTime;
            UpdateDucking(dt);
            if (incoming != null)
            {
                if (source.isPlaying && exitDelay > 0) { exitDelay -= dt; return; }
                float fade = wanted.loop ? current?.fadeOut ?? 0 : .12f;
                envelope = Mathf.MoveTowards(envelope, 0, dt / Mathf.Max(.01f, fade));
                ApplyVolume();
                if (source.isPlaying && envelope > 0) return;
                ReleasePlayingClip();
                current = wanted;
                source.clip = incoming;
                incoming = null;
                source.loop = current.loop;
                envelope = 0;
                ApplyVolume();
                source.Play();
            }
            if (current != null && envelope < 1f && source.isPlaying)
            {
                envelope = Mathf.MoveTowards(envelope, 1, dt / Mathf.Max(.01f, current.fadeIn));
                ApplyVolume();
            }
            ApplyVolume();
        }

        void Request(Cue target)
        {
            CancelLoad();
            wanted = target;
            if (target == null || target == current) return;
            var root = Application.streamingAssetsPath;
            var relative = "EronyaMusic/normal/" + target.map + "/" + target.file + ".ogg";
            string uri = root.Contains("://") ? root.TrimEnd('/') + "/" + relative : new Uri(Path.Combine(root, relative)).AbsoluteUri;
            request = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.OGGVORBIS);
            ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = target.loop;
            request.SendWebRequest();
        }

        void FinishLoad()
        {
            if (request.result == UnityWebRequest.Result.Success)
                incoming = DownloadHandlerAudioClip.GetContent(request);
            else Debug.LogWarning("Eronya music could not load " + wanted.file + " (" + request.error + ")");
            request.Dispose();
            request = null;
            // Fade to silence across a pulse boundary. Separate keys and arrangements never overlap.
            exitDelay = 0;
            if (incoming != null && source.isPlaying && wanted.loop && current.beatSeconds > 0)
            {
                float phase = Mathf.Repeat(source.time, current.beatSeconds);
                exitDelay = Mathf.Repeat(current.beatSeconds - phase - current.fadeOut, current.beatSeconds);
            }
        }

        internal void SelectionPlayed(float seconds)
        {
            if (match == null || match.Phase == MatchPhase.Menu) return;
            selectionUntil = Math.Max(selectionUntil, Time.unscaledTimeAsDouble + seconds + .05);
        }

        void UpdateDucking(float dt)
        {
            bool inMatch = match.Phase != MatchPhase.Menu;
            double now = Time.unscaledTimeAsDouble;
            if (!inMatch) holdUntil = selectionUntil = 0;
            else if (RoundResultAudioPlayer.DucksMusic(match) || effectsPlaying?.Invoke() == true)
                holdUntil = now + DuckHoldSeconds;

            float target = now < holdUntil ? DuckedGain : now < selectionUntil ? SelectionGain : 1f;
            float duration = target < duckGain ? DuckAttackSeconds : DuckReleaseSeconds;
            float next = Mathf.MoveTowards(duckGain, target, dt * (1f - DuckedGain) / duration);
            if (next == duckGain) return;
            duckGain = next;
            ApplyVolume();
        }

        void ApplyVolume()
        {
            if (source != null) source.volume = MusicMixGain * musicVolume * envelope * duckGain * (current?.gain ?? 1f);
        }

        void SetSuspended(bool value)
        {
            if (suspended == value || source == null) return;
            suspended = value;
            if (value) { source.Pause(); ambience.Pause(); }
            else { source.UnPause(); ambience.UnPause(); }
        }

        void OnApplicationPause(bool paused)
        {
            appPaused = paused;
            if (!isActiveAndEnabled) return;
            SetSuspended(paused || match != null && match.Paused);
        }

        void CancelLoad()
        {
            if (request != null)
            {
                if (request.isDone && request.result == UnityWebRequest.Result.Success)
                    Destroy(DownloadHandlerAudioClip.GetContent(request));
                else request.Abort();
                request.Dispose();
                request = null;
            }
            if (incoming != null) { Destroy(incoming); incoming = null; }
        }

        void ReleasePlayingClip()
        {
            if (source == null || source.clip == null) return;
            var old = source.clip;
            source.Stop();
            source.clip = null;
            Destroy(old);
        }

        void StopPlayback()
        {
            CancelLoad();
            ReleasePlayingClip();
            current = wanted = null;
            envelope = exitDelay = 0;
            duckGain = 1;
            holdUntil = selectionUntil = 0;
        }

        // A disabled UI/component must not leave its independent child source
        // running. Re-entry requests its cue afresh from sample zero.
        void OnDisable() { StopPlayback(); }
        void OnDestroy() { StopPlayback(); }
    }
}
