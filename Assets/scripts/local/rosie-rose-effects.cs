using System.Collections;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class DocumentedBattleEffects
    {
        void HealingRoseLaunched(CombatSimulation.HealingRoseFlight flight)
        {
            flight.Source?.GetComponent<UnitPresentation>()?.FaceBoard(flight.Destination.X - flight.Origin.X, flight.Destination.Y - flight.Origin.Y);
            StartCoroutine(HealingRoseVisual(flight));
        }

        IEnumerator HealingRoseVisual(CombatSimulation.HealingRoseFlight flight)
        {
            var simulation = match.Simulation;
            string visualUnit=flight.Source?.BaseStats.DefinitionId??"rosie";
            var root = EffectRoot("Rosie rose flight");
            var aura = Box("Rosie healing aura", root, Vector2.zero, new Color(.86f, .48f, .64f, .7f));
            aura.sprite = SmoothAttackFxRuntime.Sprite(visualUnit,"impact");
            var rose = Box("Rosie healing rose", root, Vector2.one * 64, Color.white);
            bool daisy=visualUnit=="antidota";
            var art = daisy?null:projectiles?.Get("rosie");
            var flower=daisy?ProjectileProceduralArt.HealingDaisy(pixels):
                art?.Flight != null && art.Flight.Length > 0 ? art.Flight[0] : null;
            rose.sprite=flower;
            if(daisy)aura.color=new Color(.96f,.81f,.26f,.45f);
            rose.preserveAspect = true;
            Vector3 from = match.Mapper.GetWorldPosition(flight.Origin);
            Vector2 delta = flight.End - new Vector2(flight.Origin.X, flight.Origin.Y);
            float flip = match.Mapper.Flipped ? -1 : 1;
            Vector3 to = from + new Vector3(delta.x * match.Mapper.CellSize.x * flip, delta.y * match.Mapper.CellSize.y * flip);
            var heading=new ProjectileFlightHeading();
            while (Current(simulation) && flight.Active && root != null)
            {
                float shownTime = Mathf.Clamp(simulation.PresentationElapsed - flight.StartedAt, 0, flight.Duration);
                float t = Mathf.Clamp01(shownTime / flight.Duration);
                Vector2 a = Point(from + Vector3.up * .45f), b = Point(to + Vector3.up * .45f), direction = (b - a).normalized;
                Vector2 normal = new Vector2(-direction.y, direction.x);
                float wave = Mathf.Sin(ProjectileAnimationTime(flight.Source,shownTime,ProjectileVisualSource.Ability)*Mathf.PI*3);
                // The footprint remains straight; only the sprite sways, rolls, and breathes.
                Vector3 position = Vector3.Lerp(from, to, t);
                rose.rectTransform.anchoredPosition = Point(position + Vector3.up * .45f) + normal * wave * 5;
                float cellPixels = ContactCellPixels(position);
                float cellHeight = Vector2.Distance(Point(position), Point(position + Vector3.up * match.Mapper.CellSize.y));
                // Ground footprint stays on the true straight path; only the flower sways.
                aura.rectTransform.anchoredPosition = Point(position);
                aura.rectTransform.sizeDelta = new Vector2(cellPixels, cellHeight) * flight.Width;
                aura.color = daisy?new Color(.96f,.81f,.26f,.38f+wave*.05f):new Color(.86f, .48f, .64f, .7f + wave * .06f);
                rose.sprite=flower;
                var pose=ProjectileFlightRendering.HealingRose(rose.sprite,cellPixels,flight.Width,wave,Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg);
                Vector2 RosePoint(float seconds)
                {
                    float phase=Mathf.Clamp01(seconds/flight.Duration);
                    return Point(Vector3.Lerp(from,to,phase)+Vector3.up*.45f)+normal*Mathf.Sin(ProjectileAnimationTime(flight.Source,seconds,ProjectileVisualSource.Ability)*Mathf.PI*3)*5;
                }
                pose.Rotation=heading.Sample(rose.rectTransform.anchoredPosition,heading.HasSample ? Vector2.zero : RosePoint(Mathf.Min(flight.Duration,shownTime+.001f))-RosePoint(Mathf.Max(0,shownTime-.001f)));
                if(daisy)pose.Size=Vector2.one*(cellPixels*1.72f);
                pose.Apply(rose);SizeProjectile(rose, flight.Source, pose.Size, position, ProjectileVisualSource.Ability);
                    OwnAttackFxRuntime.ApplyBound(rose,visualUnit,"special","flight",heading.Direction,t,ProjectileVisualSizing.Resolve(projectileVisuals,flight.Source,ProjectileVisualSource.Ability),source:flight.Source);
                yield return null;
            }
            ReleaseEffect(root);
        }
    }
}
