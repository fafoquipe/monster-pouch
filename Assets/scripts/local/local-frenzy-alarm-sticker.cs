using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        const string FrenzyStickerPath = "MonsterPouch/UI/Lobby/eronya-frenzy-alarm-sticker";
        const float StickerSeconds = 1.8f, StickerPeak = .16f, StickerSettle = .30f, StickerFade = .38f;
        const float StickerWidth = .265f, BellFrequency = 7f, BellDegrees = 8f;
        const float SecondRing = .89f, SecondRingBoost = .75f;

        Image frenzySticker;
        string stickerSession;
        PouchState stickerTrainingPlayer;
        int stickerRound = -1;
        float stickerAge;

        void UpdateFrenzyAlarmSticker()
        {
            var simulation = Match.Simulation;
            var state = simulation != null ? simulation.Frenzy : default;
            if (Match.Phase != MatchPhase.Combat || !state.IsActive)
            {
                if (stickerSession == Match.SessionId && stickerRound == Match.Round)
                    stickerAge = StickerSeconds;
                HideFrenzySticker();
                return;
            }

            // Authority can rebuild the pouch and simulation within the same round.
            // Only training lacks a session ID. A rebuilt HUD just needs a new image.
            var trainingPlayer = Match.SessionId == null ? Match.Player : null;
            if (stickerSession != Match.SessionId || !ReferenceEquals(stickerTrainingPlayer, trainingPlayer))
            {
                stickerSession = Match.SessionId;
                stickerTrainingPlayer = trainingPlayer;
                stickerRound = -1;
            }
            if (Match.Round > stickerRound)
            {
                stickerRound = Match.Round;
                stickerAge = 0f;
            }

            // Use the same fractional clock as the corner meter. Frozen frames repeat
            // the pose, while a late join or rewind cannot restart a past warning.
            float age = state.ElapsedSeconds + (simulation.PresentationElapsed - simulation.Elapsed);
            if (Match.Round < stickerRound || stickerAge >= StickerSeconds || age + .001f < stickerAge || age >= StickerSeconds)
            {
                stickerAge = StickerSeconds;
                HideFrenzySticker();
                return;
            }
            stickerAge = Mathf.Max(stickerAge, age);
            if (battleSafeHud == null) return;
            if (frenzySticker == null || frenzySticker.transform.parent != battleSafeHud)
            {
                var sprite = Resources.Load<Sprite>(FrenzyStickerPath);
                if (sprite == null) { stickerAge = StickerSeconds; return; }
                var rect = Panel(battleSafeHud, "Frenzy alarm sticker", Rect.zero, Color.white, false);
                rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
                frenzySticker = rect.GetComponent<Image>();
                frenzySticker.sprite = sprite;
                frenzySticker.preserveAspect = true;
            }
            if (!frenzySticker.gameObject.activeSelf) frenzySticker.gameObject.SetActive(true);
            PoseFrenzySticker(stickerAge);
        }

        void HideFrenzySticker()
        {
            if (frenzySticker != null && frenzySticker.gameObject.activeSelf)
                frenzySticker.gameObject.SetActive(false);
        }

        void PoseFrenzySticker(float age)
        {
            float fade = Mathf.SmoothStep(0f, 1f, (age - (StickerSeconds - StickerFade)) / StickerFade);
            float pop = age < StickerPeak ? Mathf.SmoothStep(.48f, 1.12f, age / StickerPeak)
                : Mathf.SmoothStep(1.12f, 1f, (age - StickerPeak) / (StickerSettle - StickerPeak));
            float size = Mathf.Min(150f, battleSafeHud.rect.width * StickerWidth);
            float scale = pop * (1f - .16f * fade);

            // Two bursts with a brief lull. Keep the phase continuous when the
            // second burst accelerates, even across a pause or a HUD rebuild.
            float second = Mathf.Max(0f, age - SecondRing);
            float phase = 2f * Mathf.PI * (age * BellFrequency + second * SecondRingBoost);
            float wave = Mathf.Sin(phase);
            float intensity = 1f - .72f * Mathf.SmoothStep(0f, 1f, (age - .65f) / .22f)
                + .61f * Mathf.SmoothStep(0f, 1f, second / .15f);
            float ring = intensity * Mathf.SmoothStep(0f, 1f, age / StickerPeak) * (1f - fade);
            float angle = BellDegrees * wave * ring;
            var rect = frenzySticker.rectTransform;
            rect.sizeDelta = Vector2.one * size;
            rect.localScale = Vector3.one * scale;
            rect.localRotation = Quaternion.Euler(0f, 0f, angle);
            // A low pivot gives the bells the widest arcs. A small sideways
            // recoil leads the tilt and the feet lift at alternating impacts.
            float recoil = .007f * Mathf.Cos(phase) * ring;
            rect.anchoredPosition = new Vector2(recoil - .16f * Mathf.Sin(angle * Mathf.Deg2Rad),
                .014f * wave * wave * ring) * (size * scale);
            frenzySticker.color = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, age / .1f) * (1f - fade));
        }
    }
}
