using System.Collections;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    /// <summary>Volkanar visuals consume authoritative events and never mutate combat state.</summary>
    public sealed partial class DocumentedBattleEffects
    {
        private VolkanarEffectsCatalog volkanarEffects;
        private VolkanarEffectsCatalog VolkanarArt => volkanarEffects != null ? volkanarEffects :
            (volkanarEffects = Resources.Load<VolkanarEffectsCatalog>("MonsterPouch/Eronya/Volkanar/EffectsCatalog"));

        private bool TryVolkanarAttack(BattleUnit actor, BattleUnit target)
        {
            if (actor == null || target == null || actor.BaseStats.DefinitionId != "canonero-del-orvek" ||
                layer == null || !isActiveAndEnabled || VolkanarArt == null) return false;
            // Capture and resolve inside Attacked, before StartCoroutine can reach its first yield.
            var emission = match.CurrentAttackPresentation;
            if (emission == null || emission.Source != actor || emission.Target != target) return false;
            bool bomb = emission.IsAbility && emission.EffectId == "canonero-del-orvek-bomba-de-crater";
            if (emission.IsAbility && !bomb) return false;
            string variant = bomb ? "crater-bomb-flight" : "slag-flight";
            var slot = ProjectileVisualSizing.ResolveEmission(projectileVisuals, emission, actor, target, variant);
            var frames = bomb ? VolkanarArt.CraterBombFlight : VolkanarArt.SlagFlight;
            if (frames == null || frames.Length == 0) return false;
            var timing=CaptureFactionFlight(emission);
            StartCoroutine(VolkanarFlight(actor, target, emission, slot, frames, bomb, timing));
            return true;
        }

        private IEnumerator VolkanarFlight(BattleUnit actor, BattleUnit target,
            CombatAttackPresentationSnapshot emission,
            MonsterPouch.Gameplay.Presentation.ProjectileVisualSlot slot, Sprite[] frames, bool bomb, FactionFlightTiming timing)
        {
            while(timing.Waiting&&Current(timing.Simulation)&&timing.CanLaunch)yield return null;
            if(!Current(timing.Simulation)||!timing.CanLaunch||timing.Elapsed>=timing.Duration)yield break;
            var simulation = timing.Simulation;
            Vector3 start = new ProjectileVisualTarget(actor,Vector3.up*.5f).Sample();
            var endpoint=ProjectileVisualTarget.Center(target);
            var heading=new ProjectileFlightHeading();
            Vector3 end = endpoint.Sample();
            var shot = Box("volkanar-" + (bomb ? "crater-bomb" : "slag-shot"), layer, Vector2.one, Color.white);
            shot.preserveAspect = true;
            StartCoroutine(VolkanarBurst(VolkanarArt.OrvekMuzzle, start, .42f, .12f, simulation,"canonero-del-orvek",bomb?"special":"attack","activation",end-start));

            // Core owns arrival and damage. This view reads its captured release/travel schedule.
            try
            {
                while (timing.Elapsed < timing.Duration && Current(simulation) && actor != null && endpoint.IsCurrent &&
                    actor.CombatResetVersion == emission.SourceResetVersion)
                {
                    float visualElapsed=timing.VisualElapsed;
                    float t = Mathf.Clamp01(visualElapsed / timing.Duration);
                    end = endpoint.Sample();
                    Vector3 position = Vector3.Lerp(start, end, t);
                    Vector2 from = Point(start), to = Point(end);
                    float tile = ContactCellPixels(position);
                    float height = ProjectileFlightRendering.LobHeight(from, to, (slot?.ArcHeight ?? 0) * VolkanarTilePixels(start));
                    var projected = Point(position) + Vector2.up * (Mathf.Sin(t * Mathf.PI) * height);
                    var pose = VolkanarFlightRendering.Sample(frames, slot, t, tile, bomb, heading.Sample(projected,to-from+Vector2.up*(Mathf.PI*height*Mathf.Cos(t*Mathf.PI))));
                    pose.Apply(shot);
                    shot.rectTransform.anchoredPosition = projected;
                    ProjectileVisualSizing.Apply(shot, slot, tile, pose.Size); // Same sampled frame as the real-art preview.
                    shot.rectTransform.anchoredPosition+=ProjectileVisualSizing.CenterOffset(shot,slot);
                    OwnAttackFxRuntime.ApplyBound(shot,actor.BaseStats.DefinitionId,bomb?"special":"attack","flight",heading.Direction,t,slot,source:actor);
                    yield return null;

                }
            }
            finally { if (shot != null) Destroy(shot.gameObject); }
        }

        private static bool IsVolkanarEffect(string kind) =>
            kind == "serya-avance-de-la-llama" || kind == "serya-conquista" ||
            kind == "legionario-tajo-de-forja" || kind == "dagata-doble-ascua" ||
            kind == "dagata-entrada-entre-humo" || kind == "canonero-del-orvek-bomba-de-crater";

        CombatSimulation volkanarContactSimulation;
        float volkanarContactAt=-1;
        readonly HashSet<(BattleUnit,BoardCell)> volkanarBombContacts=new HashSet<(BattleUnit,BoardCell)>();

        private bool TryVolkanarArea(BattleUnit source, string kind, BoardCell[] cells)
        {
            if (!IsVolkanarEffect(kind) || VolkanarArt == null || source == null) return false;
            Sprite[] frames;
            float size = ContactCells(source,true), duration = .24f;
            switch (kind)
            {
                case "serya-avance-de-la-llama": case "serya-conquista": frames = VolkanarArt.SeryaSlash; break;
                case "legionario-tajo-de-forja": frames = VolkanarArt.LegionSlash; break;
                case "dagata-doble-ascua": frames = VolkanarArt.DagataSlash; break;
                case "dagata-entrada-entre-humo": frames = VolkanarArt.DagataSmoke; size = .38f; duration = .3f; break;
                default: frames = VolkanarArt.OrvekImpact; duration = .27f; break;
            }
            bool bomb=kind=="canonero-del-orvek-bomba-de-crater";
            if(bomb&&(volkanarContactSimulation!=match.Simulation||volkanarContactAt!=match.Simulation.Elapsed))
            {
                volkanarContactSimulation=match.Simulation;volkanarContactAt=match.Simulation.Elapsed;volkanarBombContacts.Clear();
            }
            var seen = new HashSet<BoardCell>();
            foreach (var cell in cells) if (cell != null && seen.Add(cell)&&(!bomb||volkanarBombContacts.Add((source,cell))))
                StartCoroutine(VolkanarBurst(frames, match.Mapper.GetWorldPosition(cell) + Vector3.up * .35f, size, duration, match.Simulation,source.BaseStats.DefinitionId,kind=="dagata-entrada-entre-humo"?"passive":source.BaseStats.DefinitionId=="dagata"||source.BaseStats.DefinitionId=="legionario"?"attack":"special",kind=="dagata-entrada-entre-humo"?"activation":"impact",match.Mapper.GetWorldPosition(cell)-source.transform.position));
            return true;
        }

        private float VolkanarTilePixels(Vector3 origin) =>
            Vector2.Distance(Point(origin), Point(origin + Vector3.right * match.Mapper.CellSize.x));

        private IEnumerator VolkanarBurst(Sprite[] frames, Vector3 world, float tiles, float duration, CombatSimulation simulation,string ownUnit=null,string ownAction=null,string ownLayer=null,Vector3 ownDirection=default)
        {
            if (frames == null || frames.Length == 0) yield break;
            var image = Box("volkanar-impact", layer, Vector2.one * VolkanarTilePixels(world) * tiles, Color.white);
            image.preserveAspect = true; image.rectTransform.anchoredPosition = Round(Point(world));
            float elapsed = 0;
            try
            {
                while (elapsed < duration && Current(simulation))
                {
                    image.sprite = frames[Mathf.Min(frames.Length - 1, Mathf.FloorToInt(elapsed / duration * frames.Length))];
                    image.rectTransform.sizeDelta=Vector2.one*VolkanarTilePixels(world)*tiles;
                    // Orvek's authored slag/bomb rupture keeps its actual material.
                    if(ownUnit!=null&&!(ownUnit=="canonero-del-orvek"&&ownLayer=="impact"))OwnAttackFxRuntime.ApplyBound(image,ownUnit,ownAction,ownLayer,ownDirection,elapsed/duration);
                    elapsed += EffectDelta; yield return null;
                }
            }
            finally { if (image != null) Destroy(image.gameObject); }
        }
    }
}
