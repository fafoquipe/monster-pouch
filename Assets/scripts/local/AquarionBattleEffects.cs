using System.Collections;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Presentation only. Core emits these callbacks at authoritative contact/release.
    public sealed partial class DocumentedBattleEffects
    {
        readonly Dictionary<string, Sprite> aquarionSprites = new Dictionary<string, Sprite>();

        Sprite AquarionSprite(string id)
        {
            if (!aquarionSprites.TryGetValue(id, out var sprite))
            {
                sprite = Resources.Load<Sprite>("MonsterPouch/Eronya/Aquarion/VFX/" + id);
                aquarionSprites[id] = sprite;
            }
            return sprite;
        }

        bool TryAquarionBasicFlight(BattleUnit actor, BattleUnit target)
        {
            string id = actor.BaseStats.DefinitionId;
            if (id != "jabalinero" && id != "maestro-de-las-mareas" && id != "drayven") return false;
            // Capture ownership synchronously, before the coroutine yields. No recent-cast inference.
            var emission = match.CurrentAttackPresentation;
            if(emission==null||emission.Source!=actor||emission.Target!=target)return false;
            bool net=emission.IsAbility&&emission.EffectId=="jabalinero-red-de-cienaga";
            bool northTide=id=="drayven"&&emission.IsAbility&&emission.EffectId=="drayven-marea-del-norte";
            if(id=="drayven"&&!northTide)return false; // Its basic remains a melee strike.
            if(emission.IsAbility&&!net&&!northTide)return false;
            var timing=CaptureFactionFlight(emission);
            var slot = ProjectileVisualSizing.ResolveEmission(projectileVisuals, emission, actor, target, net?"binding-javelin":"flight");
            string spriteId = net ? "binding-javelin" : id == "jabalinero" ? "javelin" : "water-bolt";
            var sprite = AquarionSprite(spriteId);
            if (sprite == null) return false;
            string renderer=net?"aquarion-binding-javelin":id=="jabalinero"?"aquarion-javelin":"aquarion-water-bolt";
            StartCoroutine(AquarionFlight(actor, target, net ? .35f : .45f,
                sprite, slot, northTide ? .6f : AquarionFlightRendering.Width(renderer), timing));
            return true;
        }

        static bool IsAquarionAbility(string kind)
            => kind == "drayven-marea-del-norte" || kind == "titanica-ancla-glacial"
                || kind == "jabalinero-red-de-cienaga" || kind == "maestro-de-las-mareas-oleaje";

        bool TryAquarionAreaEffect(BattleUnit source, string kind, BoardCell[] cells)
        {
            if (!IsAquarionAbility(kind) || source == null) return false;
            if (kind == "drayven-marea-del-norte") return true; // Each captured orb owns its body-following terminal.
            if (kind == "maestro-de-las-mareas-oleaje") return true; // The single release flight owns this effect.
            if (kind == "jabalinero-red-de-cienaga")
            {
                var sprite = AquarionSprite("binding-javelin");
                if (sprite == null) return false;
                // AreaEffect is actual arrival. Display contact now, never launch a second flight.
                foreach(var cell in cells)
                    if(cell!=null)StartCoroutine(AquarionArea(source,cell,sprite,ContactCells(source,true)));
                return true;
            }
            string spriteId = kind == "drayven-marea-del-norte" ? "north-tide"
                : kind == "titanica-ancla-glacial" ? "glacial-impact" : "tidal-wave";
            var areaSprite = AquarionSprite(spriteId);
            if (areaSprite == null) return false;
            // Cells come from the combat module. No local target selection or range calculation.
            foreach (var cell in cells)
                if (cell != null) StartCoroutine(AquarionArea(source, cell, areaSprite,ContactCells(source,true)));
            return true;
        }

        // Artwork points east. Use the projected arc tangent for every camera/facing.
        internal static float AquarionFlightRotation(string unit,float trajectoryAngle)
            =>trajectoryAngle;

        float AquarionCellPixels(Vector3 origin)
            => Vector2.Distance(Point(origin), Point(origin + Vector3.right * match.Mapper.CellSize.x));

        IEnumerator AquarionFlight(BattleUnit source, BattleUnit target, float targetHeight,
            Sprite sprite, ProjectileVisualSlot slot, float defaultCellWidth, FactionFlightTiming timing)
        {
            while(timing.Waiting&&Current(timing.Simulation)&&timing.CanLaunch)yield return null;
            if(!Current(timing.Simulation)||!timing.CanLaunch)yield break;
            var simulation = timing.Simulation;
            int sourceVersion = source.CombatResetVersion;
            int targetVersion = target != null ? target.CombatResetVersion : 0;
            Vector3 origin = new ProjectileVisualTarget(source,Vector3.up*.5f).Sample();
            var endpoint=ProjectileVisualTarget.Center(target);
            var heading=new ProjectileFlightHeading();
            var root = EffectRoot("aquarion-flight-root");
            var image = Box("aquarion-flight", root, Vector2.one, Color.white);
            bool northTide=source.BaseStats.DefinitionId=="drayven"&&timing.IsAbility;
            bool crispWater=northTide&&DrayvenWaterVisuals.Available;

            try
            {
                while (timing.Elapsed < timing.Duration && image != null && Current(simulation) && source != null
                    && source.CombatResetVersion == sourceVersion
                    && endpoint.IsCurrent)
                {
                    float visualElapsed=timing.VisualElapsed;
                    Vector3 end = endpoint.Sample();
                    float progress = Mathf.Clamp01(visualElapsed / timing.Duration);
                    Vector3 position = Vector3.Lerp(origin, end, progress);
                    Vector2 from = Point(origin), to = Point(end);
                    float tile = ContactCellPixels(position);
                    float height = ProjectileFlightRendering.LobHeight(from, to, (slot?.ArcHeight ?? 0) * AquarionCellPixels(origin));
                    var projected = Point(position) + Vector2.up * (Mathf.Sin(progress * Mathf.PI) * height);
                    float angle=heading.Sample(projected,to-from+Vector2.up*(Mathf.PI*height*Mathf.Cos(progress*Mathf.PI)));
                    var pose = crispWater?DrayvenWaterVisuals.Sample(false,slot?.AnimationTime(visualElapsed)??visualElapsed,tile,defaultCellWidth,angle):
                        AquarionFlightRendering.Sample(sprite, slot, tile, defaultCellWidth,angle);
                    pose.Rotation=AquarionFlightRotation(source.BaseStats.DefinitionId,pose.Rotation);
                    pose.Apply(image);
                    image.rectTransform.localScale=Vector3.one*(1+.025f*Mathf.Sin((slot?.AnimationTime(visualElapsed)??visualElapsed)*16));
                    ProjectileVisualSizing.Apply(image, slot, tile, pose.Size);
                    var centerOffset=ProjectileVisualSizing.CenterOffset(image,slot);
                    if(crispWater&&ProjectileVisualSizing.TryVisibleRect(slot,image.sprite,out var bounds))
                    {
                        var drawn=ProjectileVisualGeometry.Fit(image.rectTransform.sizeDelta,image.sprite.rect.size,image.preserveAspect);
                        drawn=Vector2.Scale(drawn,new Vector2(image.rectTransform.localScale.x,image.rectTransform.localScale.y));
                        centerOffset=ProjectileFlightRendering.CenterOffset(bounds,drawn,image.rectTransform.localEulerAngles.z);
                    }
                    image.rectTransform.anchoredPosition = projected + centerOffset;
                    OwnAttackFxRuntime.ApplyBound(image,source.BaseStats.DefinitionId,timing.IsAbility?"special":"attack","flight",heading.Direction,progress,slot,source:source);
                    yield return null;

                }
            }
            finally { ReleaseEffect(root); }
            if(northTide&&Current(simulation)&&source!=null&&source.CombatResetVersion==sourceVersion&&
                endpoint.IsCurrent&&timing.Elapsed>=timing.Duration)
                yield return AquarionArea(source,null,AquarionSprite("north-tide"),ContactCells(source,true),endpoint);
        }

        IEnumerator AquarionArea(BattleUnit source, BoardCell cell, Sprite sprite, float cellWidth=.38f, ProjectileVisualTarget follow=null)
        {
            var simulation = match.Simulation;
            int sourceVersion = source.CombatResetVersion;
            Vector3 origin = follow!=null?follow.Sample():match.Mapper.GetWorldPosition(cell) + Vector3.up * .2f;
            var root = EffectRoot("aquarion-area-root");
            var image = Box("aquarion-area", root, Vector2.one * AquarionCellPixels(origin) * cellWidth, Color.white);
            image.sprite = sprite;
            image.preserveAspect = true;
            image.rectTransform.anchoredPosition = Round(Point(origin));
            float elapsed = 0;
            const float duration = .38f;
            try
            {
                while (elapsed < duration && image != null && Current(simulation) && source != null && source.CombatResetVersion == sourceVersion)
                {
                    if(follow!=null)origin=follow.Sample();
                    if(source.BaseStats.DefinitionId=="drayven"&&DrayvenWaterVisuals.Available)
                    {
                        var pose=DrayvenWaterVisuals.Sample(true,elapsed,AquarionCellPixels(origin),cellWidth);
                        pose.Apply(image);image.rectTransform.anchoredPosition=Point(origin)+pose.Offset;
                    }
                    else
                    {
                        image.color = new Color(1, 1, 1, 1 - Mathf.Clamp01(elapsed / duration));
                        image.sprite=sprite;image.rectTransform.sizeDelta=Vector2.one*AquarionCellPixels(origin)*cellWidth;
                        OwnAttackFxRuntime.ApplyBound(image,source.BaseStats.DefinitionId,"special","impact",origin-source.transform.position,elapsed/duration);
                    }
                    elapsed += EffectDelta;
                    yield return null;
                }
            }
            finally { ReleaseEffect(root); }
        }
    }
}
