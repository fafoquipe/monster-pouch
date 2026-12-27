using System.Collections;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // This leg is already released by an impact. It has no new attack windup
        // and survives an attack reset on Anuik, like any other released projectile.
        private IEnumerator ReboundProjectile(BattleUnit actor, BattleUnit origin, BattleUnit target, float duration)
        {
            var style=actor!=null?projectileArt?.Get(actor.BaseStats.DefinitionId):null;
            if(style?.Flight==null||style.Flight.Length==0||origin==null||target==null)yield break;
            var simulation=Match.Simulation;
            Vector3 from=new ProjectileVisualTarget(origin,Vector3.up*.5f).Sample();
            var endpoint=ProjectileVisualTarget.Center(target);
            var image=NewEffect("projectile-anuik-bounce");
            float elapsed=0,travel=Mathf.Max(.1f,duration),released=simulation.Elapsed;
            var heading=new ProjectileFlightHeading();
            var projectedOrigin=ProjectileCanvasPoint(from);
            var initialEnd=endpoint.Sample();
            DrawEffect(image,style,style.Flight[0],from,1);
            SizeProjectile(image, actor, "flight", from);
            var initial=ProjectileCanvasPoint(Vector3.Lerp(from,initialEnd,.001f)+Vector3.up*(Mathf.Sin(.001f*Mathf.PI)*.18f))-projectedOrigin;
            image.rectTransform.localRotation=Quaternion.Euler(0,0,heading.Sample(projectedOrigin,initial));
            // The released leg is already visible before the coroutine's first yield.
            OwnAttackFxRuntime.ApplyBound(image,actor.BaseStats.DefinitionId,"attack","flight",heading.Direction,0,
                ProjectileVisualSizing.Resolve(projectileVisuals,actor),source:actor);
            while(simulation.Elapsed-released<travel&&Match.Phase==MatchPhase.Combat&&Match.Simulation==simulation&&endpoint.IsCurrent)
            {
                yield return null;
                if(Match.Phase!=MatchPhase.Combat||Match.Simulation!=simulation||!endpoint.IsCurrent)break;
                elapsed=ProjectileFlightRendering.TimelineElapsed(simulation,released,travel);
                float progress=Mathf.Clamp01(elapsed/travel);
                Vector3 end=endpoint.Sample();
                Vector3 position=Vector3.Lerp(from,end,progress)+Vector3.up*(Mathf.Sin(progress*Mathf.PI)*.18f);
                DrawEffect(image,style,style.Flight[Mathf.FloorToInt(elapsed*16)%style.Flight.Length],position,1);
                SizeProjectile(image, actor, "flight", position);
                image.rectTransform.localRotation=Quaternion.Euler(0,0,heading.Sample(ProjectileCanvasPoint(position),Vector2.zero));
                OwnAttackFxRuntime.ApplyBound(image,actor.BaseStats.DefinitionId,"attack","flight",heading.Direction,progress,
                    ProjectileVisualSizing.Resolve(projectileVisuals,actor),source:actor);
            }
            if(image!=null)Destroy(image.gameObject);
        }
    }
}
