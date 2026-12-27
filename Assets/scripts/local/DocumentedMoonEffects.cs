using System.Collections;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class DocumentedBattleEffects
    {
        void ReflectedMoonLaunched(BattleUnit actor, BattleUnit target, float duration)
        {
            ContactEffects?.TrackReleasedContactFlight(actor,target,duration);
            if (actor != null && target != null && layer != null)
                StartCoroutine(ReflectedMoonFlight(actor, target, duration));
        }

        IEnumerator ReflectedMoonFlight(BattleUnit actor, BattleUnit target, float duration)
        {
            var simulation = match.Simulation;
            float launched = simulation.Elapsed, elapsed = 0;
            Vector3 from = new ProjectileVisualTarget(actor,Vector3.up*.6f).Sample();
            var endpoint=ProjectileVisualTarget.Center(target);
            var gift=CharacterSkinEffects.ReflectedProjectile(actor.GetComponent<CharacterSkinBinding>()?.Skin);
            var root = EffectRoot(gift!=null?"Bugrum reflected present":"Bugaloo reflected moon");
            var trail = new Image[4];
            for (int i = 0; i < trail.Length; i++)
                trail[i] = Box("Lunar trail", root, Vector2.one * (7 - i), new Color(.7f,.65f,1, .65f - i*.12f));
            var moon = Box("Reflected moon projectile", root, Vector2.one * 31, Color.white);
            moon.sprite = gift??PixelSprite("reflected-moon");
            moon.preserveAspect = true;
            root.anchoredPosition = Round(Point(from));
            var heading=new ProjectileFlightHeading();
            Vector2 FlightPoint(float phase,Vector3 to)=>Point(Vector3.Lerp(from,to,phase))+Vector2.up*Mathf.Sin(phase*Mathf.PI)*20;
            while (Current(simulation) && endpoint.IsCurrent)
            {
                elapsed += EffectDelta;
                bool arrived = simulation.Elapsed + .001f >= launched + duration;
                float t = arrived ? 1 : Mathf.Min(.94f, elapsed / Mathf.Max(.1f, duration));
                Vector3 to = endpoint.Sample();
                Vector3 position = Vector3.Lerp(from, to, t);
                Vector2 arc = Vector2.up * Mathf.Sin(t * Mathf.PI) * 20;
                Vector2 point = Point(position) + arc;
                root.anchoredPosition = Round(point);
                var pose=ProjectileFlightRendering.ReflectedMoon(moon.sprite,ProjectileAnimationTime(actor,t,ProjectileVisualSource.Ability));
                pose.Rotation=heading.Sample(point,heading.HasSample ? Vector2.zero : FlightPoint(Mathf.Min(1,t+.001f),to)-FlightPoint(Mathf.Max(0,t-.001f),to));pose.Apply(moon);
                float sizeRatio = SizeProjectile(moon, actor, pose.Size, position, ProjectileVisualSource.Ability);
                OwnAttackFxRuntime.ApplyBound(moon,actor.BaseStats.DefinitionId,"special","flight",heading.Direction,t,
                    ProjectileVisualSizing.Resolve(projectileVisuals,actor,ProjectileVisualSource.Ability),source:actor);
                for (int i = 0; i < trail.Length; i++)
                {
                    var tail=ProjectileFlightRendering.MoonTrail(i,sizeRatio);
                    if(gift!=null)tail.Color=new Color(1,.76f,.19f,tail.Color.a);
                    tail.Apply(trail[i]);
                    float previous = Mathf.Max(0, t - .055f * (i + 1));
                    trail[i].rectTransform.anchoredPosition = Round(Point(Vector3.Lerp(from, to, previous)) +
                        Vector2.up * Mathf.Sin(previous * Mathf.PI) * 20 - point);
                }
                if (arrived)
                {
                    // Settled Impacted owns the flash; the shared terminal tracker handles a missed moon.
                    break;
                }
                yield return null;
            }
            ReleaseEffect(root);
        }
    }
}
