using System.Collections;
using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class DocumentedBattleEffects
    {
        Sprite fishSprite;
        void FishShieldLaunched(CombatSimulation.FishShieldFlight flight)
        {
            if (flight.Target?.CurrentCell == null) return;
            var destination = flight.Target.CurrentCell;
            flight.Source?.GetComponent<UnitPresentation>()?.FaceBoard(destination.X - flight.Origin.X, destination.Y - flight.Origin.Y);
            StartCoroutine(FishShieldVisual(flight));
        }

        IEnumerator FishShieldVisual(CombatSimulation.FishShieldFlight flight)
        {
            var simulation = match.Simulation;
            if (fishSprite == null) fishSprite = Resources.LoadAll<Sprite>("MonsterPouch/Suki/suki-fish").FirstOrDefault();
            var fish = Box("Suki shield fish", layer, Vector2.one * 42, Color.white);
            fish.sprite = fishSprite; fish.preserveAspect = true;
            Vector3 from = new ProjectileVisualTarget(flight.Source,Vector3.up*.65f).Sample();
            var endpoint=ProjectileVisualTarget.Center(flight.Target);
            var heading=new ProjectileFlightHeading();
            while (Current(simulation) && simulation.PresentationElapsed-flight.StartedAt<flight.Duration && endpoint.IsCurrent)
            {
                float shownTime = Mathf.Clamp(simulation.PresentationElapsed - flight.StartedAt, 0, flight.Duration);
                float t = Mathf.Clamp01(shownTime / flight.Duration);
                Vector3 to = endpoint.Sample();
                Vector2 a = Point(from), b = Point(to);
                float arc = Mathf.Clamp(Vector2.Distance(a, b) * .28f, 38, 95);
                Vector3 position = Vector3.Lerp(from, to, t);
                fish.rectTransform.anchoredPosition = Point(position) + Vector2.up * (4 * arc * t * (1 - t));
                Vector2 tangent = b - a + Vector2.up * (4 * arc * (1 - 2 * t));
                var pose=ProjectileFlightRendering.Fish(fish.sprite,heading.Sample(fish.rectTransform.anchoredPosition,tangent));pose.Apply(fish);
                SizeProjectile(fish, flight.Source, pose.Size, position, ProjectileVisualSource.Ability);
                OwnAttackFxRuntime.ApplyBound(fish,"suki","special","flight",heading.Direction,t,ProjectileVisualSizing.Resolve(projectileVisuals,flight.Source,ProjectileVisualSource.Ability),source:flight.Source);
                fish.color=new Color(1,1,1,1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.8f,1,t)));
                yield return null;
            }
            if (fish != null) Destroy(fish.gameObject);
        }
    }
}
