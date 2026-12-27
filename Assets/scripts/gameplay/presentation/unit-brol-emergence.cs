using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    public sealed partial class UnitPresentation
    {
        const int BrolRiseFrames = 32;
        // Base and decorated trees may emerge in the same render. Each source owns its slices.
        static readonly Dictionary<Sprite,Sprite[]> BrolRiseSprites = new Dictionary<Sprite,Sprite[]>();
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ClearBrolRiseSprites()
        {
            foreach(var frames in BrolRiseSprites.Values)foreach(var sprite in frames)
                if(sprite!=null){if(Application.isPlaying)Destroy(sprite);else DestroyImmediate(sprite);}
            BrolRiseSprites.Clear();
        }
        CombatSimulation brolRiseSimulation;
        float brolRiseStart, brolRiseDuration;
        int brolRiseVersion = -1;

        // The caller receives the actual actor creation event, after the view exists.
        public void StartBrolEmergence(CombatSimulation simulation, float duration)
        {
            if (simulation == null || simulation.Finished || body == null || art?.Id != BrolReworkDefinition.Tree ||
                unit == null || !unit.IsAlive || !unit.IsCombatSummon ||
                unit.UnitId.EndsWith("/brol-tree-decoy", System.StringComparison.Ordinal)) return;
            if (brolRiseVersion == unit.CombatResetVersion) return;
            brolRiseSimulation = simulation;
            brolRiseStart = simulation.Elapsed;
            brolRiseDuration = Mathf.Max(.01f, duration);
            brolRiseVersion = unit.CombatResetVersion;
            ApplyBrolEmergence();
        }

        void ApplyBrolEmergence()
        {
            if (brolRiseSimulation == null) return;
            float phase = (brolRiseSimulation.PresentationElapsed - brolRiseStart) / brolRiseDuration;
            if (brolRiseSimulation.Finished || unit == null || unit.CombatResetVersion != brolRiseVersion ||
                !unit.IsAlive || frozen || dead || phase >= 1 || phase < 0)
            {
                brolRiseSimulation = null;
                return; // The normal pose pipeline already restored the full sprite.
            }

            var source = art.Portrait;
            if (source == null) return;
            int frame = Mathf.RoundToInt(Mathf.SmoothStep(0, 1, phase) * BrolRiseFrames);
            if (frame <= 0)
            {
                body.enabled = false;
                return;
            }
            if (frame >= BrolRiseFrames) return;
            // A cropped region shares the original texture. The crown rises first and
            // the trunk follows from the same ground line without moving the actor.
            Sprite reveal = BrolRevealSprite(source, frame);
            body.sprite = reveal;
            float fraction = reveal.rect.height / source.rect.height;
            body.transform.localPosition += Vector3.down * (source.pivot.y * (1 - fraction) / source.pixelsPerUnit);
        }

        static Sprite BrolRevealSprite(Sprite source, int frame)
        {
            if (!BrolRiseSprites.TryGetValue(source,out var frames))
            { frames = new Sprite[BrolRiseFrames]; BrolRiseSprites.Add(source,frames); }
            if (frames[frame] != null) return frames[frame];
            Rect full = source.rect;
            float height = Mathf.Max(1, Mathf.Round(full.height * frame / BrolRiseFrames));
            var top = new Rect(full.x, full.yMax - height, full.width, height);
            var pivot = new Vector2(source.pivot.x / full.width, source.pivot.y / full.height);
            var slice = Sprite.Create(source.texture, top, pivot, source.pixelsPerUnit, 0, SpriteMeshType.FullRect);
            slice.name = "Brol emerging " + frame;
            slice.hideFlags = HideFlags.DontSave;
            return frames[frame] = slice;
        }
    }
}
