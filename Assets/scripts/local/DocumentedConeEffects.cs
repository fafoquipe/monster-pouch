using System.Collections;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class DocumentedBattleEffects
    {
        void ConesLaunched(BattleUnit source,BoardCell origin,BoardCell[] cells,float duration)
        {
            if(!isActiveAndEnabled||layer==null||source==null)return;
            StartCoroutine(ThrowCones(source,origin,cells,duration));
        }
        IEnumerator ThrowCones(BattleUnit source,BoardCell origin,BoardCell[] cells,float duration)
        {
            var simulation=match.Simulation;
            var root=EffectRoot("tokoro-flying-cones");
            Vector3 from=match.Mapper.GetWorldPosition(origin);
            var cones=new Image[cells.Length];var ends=new Vector3[cells.Length];
            for(int i=0;i<cells.Length;i++)
            {
                cones[i]=Box("flying-cone",root,new Vector2(24,24),Color.white);
                cones[i].sprite=PixelSprite("cone");cones[i].rectTransform.anchoredPosition=Point(from)+Vector2.up*24;
                ends[i]=match.Mapper.GetWorldPosition(cells[i]);
            }
            float started=simulation.Elapsed;float elapsed=0;
            var headings=new ProjectileFlightHeading[cones.Length];
            Vector2 FlightPoint(float phase,Vector3 end)=>Point(Vector3.Lerp(from,end,phase))+Vector2.up*(Mathf.Lerp(24,9,phase)+Mathf.Sin(phase*Mathf.PI)*22);
            while(root!=null&&Current(simulation)&&simulation.Elapsed-started<duration-.00001f)
            {
                // Follow the combat clock: pause, fast simulation and low FPS agree
                // with the exact tick on which the cone becomes collectible.
                elapsed+=EffectDelta;float t=Mathf.Clamp01(elapsed/duration);
                for(int i=0;i<cones.Length;i++)
                {
                    Vector3 position = Vector3.Lerp(from, ends[i], t);
                    float height = Mathf.Lerp(24, 9, t) + Mathf.Sin(t * Mathf.PI) * 22;
                    var projected=Point(position) + Vector2.up * height;
                    cones[i].rectTransform.anchoredPosition = Round(projected);
                    var pose=ProjectileFlightRendering.Cone(cones[i].sprite,ProjectileAnimationTime(source,t,ProjectileVisualSource.Upgrade3),i);
                    pose.Rotation=headings[i].Sample(projected,headings[i].HasSample ? Vector2.zero : FlightPoint(Mathf.Min(1,t+.001f),ends[i])-FlightPoint(Mathf.Max(0,t-.001f),ends[i]),90);pose.Apply(cones[i]);
                    SizeProjectile(cones[i], source, pose.Size, position, ProjectileVisualSource.Upgrade3);
                    OwnAttackFxRuntime.ApplyBound(cones[i],source.BaseStats.DefinitionId,"special","flight",headings[i].Direction,t,
                        ProjectileVisualSizing.Resolve(projectileVisuals,source,ProjectileVisualSource.Upgrade3),source:source);
                }
                yield return null;
            }
            ReleaseEffect(root);
        }
    }
}
