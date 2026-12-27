using System;
using System.Runtime.CompilerServices;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    // The match clock owns the sequence. UI rebuilds and mute never restart it.
    [DisallowMultipleComponent]
    public sealed class RoundResultAudioPlayer : MonoBehaviour
    {
        const string Root = "MonsterPouch/Sfx/Round/";
        const string RollId = "desempate_redoble_loop";
        const string WinId = "desempate_platillo";
        const string LossId = "desempate_derrota_trompetas";
        const float RollReleaseSeconds = .025f;
        // A float clock stored on the match can round one ULP below a computed
        // deadline on Mono. Treat that sub-frame rounding as the same instant.
        const float ClockTolerance = .00001f;
        static bool Reached(float clock,float deadline) => clock + ClockTolerance >= deadline;
        sealed class Receipt
        {
            public string Session;
            public int Round = -1;
            public bool ResultConsumed;
            public RoundResultAudioPlayer Owner;
        }
        static readonly ConditionalWeakTable<MatchController, Receipt> receipts = new ConditionalWeakTable<MatchController, Receipt>();
        static AudioClip cachedWinClip, cachedLossClip;
        MatchController match;
        Receipt receipt;
        Func<float> volume;
        AudioSource roll, result;
        AudioClip rollClip, winClip, lossClip;
        bool appPaused, suspended;
        float rollGain;

        public int ResultCueCount { get; private set; }
        public string LastResultClip { get; private set; }
        public bool IsPlaying => roll != null && roll.isPlaying || result != null && result.isPlaying;

        public void Configure(MatchController owner, Func<float> effectsVolume)
        {
            StopAll();
            match = owner;
            volume = effectsVolume;
            if (match == null) return;
            receipt = receipts.GetValue(match, _ => new Receipt());
            if (receipt.Owner != null && receipt.Owner != this) receipt.Owner.StopAll();
            receipt.Owner = this;
            rollClip = Resources.Load<AudioClip>(Root + RollId);
            winClip = Resources.Load<AudioClip>(Root + WinId);
            lossClip = Resources.Load<AudioClip>(Root + LossId);
            if (roll == null) roll = NewSource("Tiebreak roll", true);
            if (result == null) result = NewSource("Tiebreak local result", false);
        }

        AudioSource NewSource(string channel, bool loop)
        {
            var child = new GameObject(channel);
            child.transform.SetParent(transform, false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 0;
            source.priority = 48;
            source.ignoreListenerPause = false;
            return source;
        }

        static bool Presenting(MatchController owner) => owner != null && owner.UsesHealthTiebreaker &&
            (owner.Phase == MatchPhase.RoundResult || owner.Phase == MatchPhase.MatchResult);

        public static bool InHealthWindow(MatchController owner) => Presenting(owner) &&
            Reached(owner.RoundResultElapsed,owner.RoundHealthStartTime) &&
            !Reached(owner.RoundResultElapsed,owner.RoundHealthStartTime + owner.RoundHealthDuration);

        static string ResultId(MatchController owner) => !owner.LastRoundWinner.HasValue ? null :
            owner.LastRoundWinner == owner.LocalSide ? WinId : LossId;

        // Resource duration also governs muted FX and late online verification.
        // A missing clip preserves the expected beat without blocking progression.
        public static float LocalResultDuration(MatchController owner)
        {
            if (owner == null) return 0;
            string id = ResultId(owner);
            if (id == null) return 0;
            var clip = id == WinId
                ? cachedWinClip != null ? cachedWinClip : cachedWinClip = Resources.Load<AudioClip>(Root + id)
                : cachedLossClip != null ? cachedLossClip : cachedLossClip = Resources.Load<AudioClip>(Root + id);
            return clip != null ? clip.length : id == WinId ? .85f : 1.1f;
        }

        public static bool FinalMusicReady(MatchController owner) => !Presenting(owner) ||
            Reached(owner.RoundResultElapsed,owner.RoundCardsStartTime + LocalResultDuration(owner));

        public static bool DucksMusic(MatchController owner) => InHealthWindow(owner) ||
            Presenting(owner) && Reached(owner.RoundResultElapsed,owner.RoundCardsStartTime) && !FinalMusicReady(owner);

        void LateUpdate()
        {
            if (match == null || receipt == null || receipt.Owner != this) { StopAll(); return; }
            if (receipt.Session != match.SessionId || receipt.Round != match.Round)
            {
                StopAll();
                receipt.Session = match.SessionId;
                receipt.Round = match.Round;
                receipt.ResultConsumed = false;
            }
            if (!Presenting(match)) { StopAll(); return; }
            SetSuspended(appPaused || match.Paused);
            if (suspended) return;
            float gain = Mathf.Clamp01(volume?.Invoke() ?? 0);
            bool inBars = InHealthWindow(match);
            if (inBars && rollClip != null)
            {
                rollGain = 1;
                if (!roll.isPlaying)
                {
                    roll.clip = rollClip;
                    roll.time = Mathf.Repeat(match.RoundResultElapsed - match.RoundHealthStartTime, rollClip.length);
                    roll.Play();
                }
            }
            else
            {
                rollGain = Mathf.MoveTowards(rollGain, 0, Time.unscaledDeltaTime / RollReleaseSeconds);
                if (rollGain <= 0) roll.Stop();
            }
            roll.volume = gain * rollGain * (match.Config?.RoundUI?.TiebreakRollGain ?? Mathf.Pow(10, -3.5f / 20f));
            result.volume = gain;
            if (!receipt.ResultConsumed && Reached(match.RoundResultElapsed,match.RoundCardsStartTime))
            {
                // Commit before touching audio: silence, rebuilds or missing assets
                // cannot produce a second result cue for this session and round.
                receipt.ResultConsumed = true;
                string id = ResultId(match);
                var clip = id == WinId ? winClip : id == LossId ? lossClip : null;
                float age = match.RoundResultElapsed - match.RoundCardsStartTime;
                if (clip != null && age < clip.length)
                {
                    result.clip = clip;
                    result.time = Mathf.Max(0, age);
                    result.Play();
                    ResultCueCount++;
                    LastResultClip = id;
                }
            }
            if (FinalMusicReady(match)) result.Stop();
        }

        void SetSuspended(bool value)
        {
            if (suspended == value) return;
            suspended = value;
            foreach (var source in new[] { roll, result })
                if (source != null) { if (value) source.Pause(); else source.UnPause(); }
        }

        void StopAll()
        {
            if (roll != null) roll.Stop();
            if (result != null) result.Stop();
            rollGain = 0;
            suspended = false;
        }

        void OnApplicationPause(bool paused)
        {
            appPaused = paused;
            SetSuspended(paused || match != null && match.Paused);
        }
        void OnDisable() { StopAll(); }
        void OnDestroy()
        {
            StopAll();
            if (receipt != null && receipt.Owner == this) receipt.Owner = null;
            if (roll != null) Destroy(roll.gameObject);
            if (result != null) Destroy(result.gameObject);
        }
    }
}
