using System.Collections;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class DocumentedBattleEffects
    {
        const string AireolaSphereEffect = "zephalontropo-esfera-comprimida";
        const string AireolaWindsEffect = "alveyr-escudo-de-los-vientos";
        AireolaVisualCatalog aireolaVisuals;
        AireolaVisualClip windsProfile;

        AireolaVisualClip AireolaClip(string id)
        {
            if (aireolaVisuals == null)
                aireolaVisuals = Resources.Load<AireolaVisualCatalog>("MonsterPouch/Aireola/AireolaVisuals");
            return aireolaVisuals?.Get(id);
        }

        static bool AireolaOwns(BattleUnit actor)
        {
            string id = actor?.BaseStats.DefinitionId;
            return id == "alveyr" || id == "zephalontropo" || id == "alboguera" || id == "palista";
        }

        static bool IsAireolaAbility(string kind)
            => kind == AireolaSphereEffect || kind == AireolaWindsEffect || kind == "alveyr-anillo-al-cielo"
                || kind == "alboguera-afinacion" || kind == "alboguera-compas-ascendente" || kind == "palista-golpe-de-vendaval";

        // Called inside Attacked while the immutable combat emission is in scope.
        // Basics arrive at QueueImpact; ability emissions already represent their own release.
        bool TryAireolaFlight(BattleUnit source, BattleUnit target)
        {
            if (!AireolaOwns(source) || target == null) return false;
            var emission = match.CurrentAttackPresentation;
            if (emission == null || emission.Source != source || emission.Target != target ||
                emission.SourceResetVersion != source.CombatResetVersion || emission.TargetResetVersion != target.CombatResetVersion)
                return false;
            bool sphere = emission.IsAbility && emission.EffectId == AireolaSphereEffect;
            if (emission.IsAbility && !sphere) return false;
            string id = source.BaseStats.DefinitionId;
            if (!sphere && id != "zephalontropo" && id != "alboguera") return false;
            string renderer = sphere ? AireolaFlightRendering.Sphere
                : id == "zephalontropo" ? AireolaFlightRendering.Bolt : AireolaFlightRendering.Note;
            var art = AireolaFlightRendering.Resolve(renderer);
            if (art?.Flight == null || art.Flight.Length == 0) return false;
            var slot = ProjectileVisualSizing.ResolveEmission(projectileVisuals, emission, source, target);
            var simulation = match.Simulation;
            var timing = CaptureFactionFlight(emission);
            int sourceReset = source.CombatResetVersion, targetReset = target.CombatResetVersion;
            // Zephalontropo travels on the line through the unit/cell centers; the other clip retains its authored height.
            float flightHeight=id=="zephalontropo"?0:.5f;
            StartCoroutine(AireolaFlight(simulation, source, target, sourceReset, targetReset, flightHeight, art, slot, timing));
            return true;
        }

        bool AireolaCurrent(CombatSimulation simulation, BattleUnit source, int reset)
            => Current(simulation) && source != null && source.CombatResetVersion == reset;

        IEnumerator AireolaFlight(CombatSimulation simulation, BattleUnit source, BattleUnit target,
            int sourceReset, int targetReset, float flightHeight,
            ProjectileArt art, ProjectileVisualSlot slot, FactionFlightTiming timing)
        {
            while(timing.Waiting&&Current(timing.Simulation)&&timing.CanLaunch)yield return null;
            if(!Current(timing.Simulation)||!timing.CanLaunch||timing.Elapsed>=timing.Duration)yield break;
            var root = EffectRoot("aireola-flight");
            var image = Box("flight", root, Vector2.one, Color.white);
            Vector3 origin = new ProjectileVisualTarget(source,Vector3.up*flightHeight).Sample();
            var endpoint=ProjectileVisualTarget.Center(target);
            var heading=new ProjectileFlightHeading();

            try
            {
                while (timing.Elapsed < timing.Duration && root != null && image != null &&
                    AireolaCurrent(simulation, source, sourceReset) && endpoint.IsCurrent)
                {
                    float elapsed = timing.VisualElapsed;
                    Vector3 end = endpoint.Sample();
                    Vector3 position = Vector3.Lerp(origin, end, elapsed / timing.Duration);
                    float cellPixels = ContactCellPixels(position);
                    var projected=Point(position);
                    float angle = heading.Sample(projected,heading.HasSample ? Vector2.zero : Point(end)-Point(origin));
                    var pose = AireolaFlightRendering.Sample(art, slot?.AnimationTime(elapsed)??elapsed, cellPixels, angle);
                    pose.Apply(image);
                    ProjectileVisualSizing.Apply(image, slot, cellPixels, pose.Size);
                    image.rectTransform.anchoredPosition = projected + ProjectileVisualSizing.CenterOffset(image,slot);
                    OwnAttackFxRuntime.ApplyBound(image,source.BaseStats.DefinitionId,timing.IsAbility?"special":"attack","flight",heading.Direction,elapsed/timing.Duration,slot,source:source);
                    yield return null;

                }
            }
            finally { ReleaseEffect(root); }
        }

        // The module emits exact affected cells at release/settled contact. Never select or recalculate targets here.
        bool TryAireolaAreaEffect(BattleUnit source, string kind, BoardCell[] cells)
        {
            if (!AireolaOwns(source)) return false;
            var contact=match.Simulation?.CurrentImpactPresentation;
            if(kind=="aireola-basic-contact"&&contact!=null&&!contact.Applied)return true;
            string clipId;
            switch (kind)
            {
                case "aireola-basic-contact":
                    clipId = source.BaseStats.DefinitionId + "/" + (source.BaseStats.DefinitionId == "alveyr" ? "basic-palm"
                        : source.BaseStats.DefinitionId == "palista" ? "basic-slash" : "basic-impact");
                    break;
                case "alveyr-anillo-al-cielo": clipId = "alveyr/opening-halo"; break;
                case AireolaWindsEffect: return true; // Reconciled from the Super window in LateUpdate.
                case "alboguera-afinacion": case "alboguera-compas-ascendente": clipId = "alboguera/resonance-onset"; break;
                case AireolaSphereEffect: clipId = "zephalontropo/sphere-impact"; break;
                case "palista-golpe-de-vendaval": clipId = "palista/gale-impact"; break;
                default: return false;
            }
            var clip = AireolaClip(clipId);
            if (clip?.Frames == null || clip.Frames.Length == 0) return false;
            var simulation = match.Simulation;
            int reset = source.CombatResetVersion;
            foreach (var cell in cells)
            {
                if (cell == null) continue;
                bool basic=kind=="aireola-basic-contact";
                Vector3 point = basic&&contact?.Target!=null?ProjectileVisualTarget.Center(contact.Target).Sample():match.Mapper.GetWorldPosition(cell) + Vector3.up * (kind == "alveyr-anillo-al-cielo" ? .8f : .35f);
                bool useContactSize = basic || kind == AireolaSphereEffect || kind == "palista-golpe-de-vendaval";
                float scale = useContactSize ? ContactCells(source, !basic) / Mathf.Max(.01f, clip.WidthCells) : 1f;
                StartCoroutine(AireolaOnset(simulation, source, reset, clip, scale, point,basic&&contact?.Target!=null?ProjectileVisualTarget.Center(contact.Target):null));
            }
            return true;
        }

        static void DrawAireolaClip(UnityEngine.UI.Image image, AireolaVisualClip clip, int index, float cellPixels)
        {
            var sprite = clip.Frames[Mathf.Clamp(index, 0, clip.Frames.Length - 1)];
            image.sprite = sprite;
            image.preserveAspect = false;
            image.rectTransform.sizeDelta = sprite.rect.size * (cellPixels * clip.WidthCells / Mathf.Max(1, clip.VisibleEnvelopePixels));
        }

        IEnumerator AireolaOnset(CombatSimulation simulation, BattleUnit source, int reset,
            AireolaVisualClip clip, float scale, Vector3 point,ProjectileVisualTarget follow=null)
        {
            var root = EffectRoot("aireola-" + clip.Id);
            var image = Box("contact", root, Vector2.one, Color.white);
            float elapsed = 0, duration = clip.Frames.Length / Mathf.Max(1, clip.FramesPerSecond);
            try
            {
                while (elapsed < duration && root != null && image != null && AireolaCurrent(simulation, source, reset))
                {
                    if(follow!=null)point=follow.Sample();
                    image.rectTransform.anchoredPosition = Round(Point(point));
                    DrawAireolaClip(image, clip, Mathf.FloorToInt(elapsed * clip.FramesPerSecond), ContactCellPixels(point) * scale);
                    bool ownBasic=clip.Id.Contains("/basic-");
                    if(ownBasic||clip.Id=="zephalontropo/sphere-impact"||clip.Id=="palista/gale-impact")OwnAttackFxRuntime.ApplyBound(image,source.BaseStats.DefinitionId,ownBasic?"attack":"special","impact",point-source.transform.position,elapsed/duration);
                    elapsed += EffectDelta;
                    yield return null;
                }
            }
            finally { ReleaseEffect(root); }
        }

        // The original area event can be replaced by an edited footprint. The Super's
        // authoritative window is available in both cases, even after a HUD rebind.
        void RefreshAlveyrWinds(BattleUnit actor, Badge badge)
        {
            var simulation = match.Simulation;
            if (actor == null || !actor.isActiveAndEnabled || actor.IsUnderground ||
                simulation == null || !Current(simulation) ||
                !simulation.TryCaptureAireolaWinds(actor, out var winds) ||
                winds.UnitResetVersion != actor.CombatResetVersion)
            {
                if (badge.Winds != null)
                {
                    badge.Winds.gameObject.SetActive(false);
                    ReleaseEffect(badge.Winds.rectTransform);
                    badge.Winds = null;
                }
                badge.WindsCenter = null;
                return;
            }

            if (badge.Winds == null)
            {
                windsProfile ??= AireolaClip("alveyr/winds-loop");
                var root = EffectRoot("aireola-winds");
                badge.Winds = root.gameObject.AddComponent<AlveyrWindsGraphic>();
                badge.Winds.raycastTarget = false;
                var crest = Box("winds-crest", root, Vector2.one, Color.white);
                crest.sprite = AbilityArtwork.Get("alveyr", "main");
                crest.enabled = crest.sprite != null;
                crest.preserveAspect = true;
                var rect = crest.rectTransform;
                rect.anchorMin = new Vector2(.36f, .01f);
                rect.anchorMax = new Vector2(.64f, .29f);
                rect.sizeDelta = Vector2.zero;
                rect.anchoredPosition = Vector2.zero;
            }
            if (badge.WindsCenter == null || !badge.WindsCenter.IsCurrent)
                badge.WindsCenter = ProjectileVisualTarget.Center(actor);
            var center = badge.WindsCenter.Sample();
            var shield = badge.Winds.rectTransform;
            shield.anchoredPosition = Point(center);
            // Reuse the authored envelope and two-frame opening cadence, minus the old sprite's glow padding.
            float extent = (windsProfile?.WidthCells ?? 1.25f) * .84f;
            float opening = 2f / Mathf.Max(1, windsProfile?.FramesPerSecond ?? 12);
            shield.sizeDelta = Vector2.one * (ContactCellPixels(center) * extent);
            float age = simulation.PresentationElapsed - winds.AppliedTick * CombatSimulation.TickDuration;
            shield.localScale = Vector3.one * Mathf.SmoothStep(.84f, 1, Mathf.Clamp01(age / opening));
        }

        // The receipt already applied the damage. Animate just the reflected pulse
        // towards that recipient, independently of Alveyr's current basic or facing.
        IEnumerator AlveyrReflection(CombatSimulation simulation, CombatImpactPresentationSnapshot hit)
        {
            if (simulation == null || !Current(simulation)) yield break;
            var end = ProjectileVisualTarget.Center(hit.Target);
            var origin = ProjectileVisualTarget.Center(hit.Source).Sample();
            var view = hit.Source.GetComponent<UnitPresentation>();
            if (view != null && view.TryGetPresentationAnchors(out var anchors))
                origin = Vector3.Lerp(origin, anchors.HeadWorldPosition, .7f);
            float launch = simulation.PresentationElapsed;
            float distance = Vector3.Distance(origin, end.Sample()) / Mathf.Max(.01f, Mathf.Abs(match.Mapper.CellSize.x));
            float travel = Mathf.Clamp(.13f + distance * .035f, .16f, .30f);
            float diameter = ContactCells(hit.Source, true) * .75f;
            const float fade = .08f;
            var root = EffectRoot("alveyr-reflected-wave");
            var wave = root.gameObject.AddComponent<AlveyrWindsGraphic>();
            wave.raycastTarget = false;
            wave.AsWave();
            try
            {
                while (root != null && AireolaCurrent(simulation, hit.Source, hit.SourceResetVersion) &&
                    end.IsCurrent && !simulation.Finished)
                {
                    if (match.Paused) { yield return null; continue; }
                    float age = Mathf.Max(0, simulation.PresentationElapsed - launch);
                    if (age >= travel + fade) break;
                    float t = Mathf.Clamp01(age / travel);
                    float disperse = Mathf.Clamp01((age - travel) / fade);
                    Vector2 from = Point(origin), to = Point(end.Sample()), direction = to - from;
                    root.anchoredPosition = Vector2.Lerp(from, to, t);
                    root.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
                    root.sizeDelta = Vector2.one * (ContactCellPixels(origin) * diameter);
                    root.localScale = Vector3.one * (.8f + .2f * t + .35f * disperse);
                    wave.canvasRenderer.SetAlpha(1 - disperse);
                    yield return null;
                }
            }
            finally { ReleaseEffect(root); }
        }
    }
}
