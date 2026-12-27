using System.Linq;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;

namespace MonsterPouch.Local
{
    // A presentation attachment: the combat clock owns the halo's immunity and expiry.
    [DefaultExecutionOrder(30)]
    public sealed class KazuruRingOrbit : MonoBehaviour
    {
        BattleUnit unit;
        MatchController match;
        CombatSimulation strikeSimulation;
        UnitPresentation view;
        ProjectileVisualTarget orbitFoot, strikeTarget;
        readonly SpriteRenderer[] rings = new SpriteRenderer[3];
        Sprite tilted, halo;
        float time, strikeTime = -1;
        int attackVersion, resetVersion;
        public void Configure(BattleUnit actor, MatchController owner)
        {
            unit=actor;match=owner;view=actor.GetComponent<UnitPresentation>();
            resetVersion=actor.CombatResetVersion;orbitFoot=new ProjectileVisualTarget(actor,Vector3.zero);
            CancelStrike();
            var sprites=Resources.LoadAll<Sprite>("MonsterPouch/Kazuru/kazuru-rings");
            tilted=sprites.FirstOrDefault(s=>s.name=="tilted");halo=sprites.FirstOrDefault(s=>s.name=="halo");
            for(int i=0;i<3;i++)if(rings[i]==null)
            {
                var go=new GameObject("kazuru-orbit-"+i);go.transform.SetParent(transform,false);
                rings[i]=go.AddComponent<SpriteRenderer>();
                rings[i].sharedMaterial=Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial");
                rings[i].sprite=tilted;
            }
        }
        public void Strike(BattleUnit victim)
        {
            if(unit==null||victim==null||!unit.IsAlive||!isActiveAndEnabled)return;
            SyncGeneration();
            var body=view!=null?view.Renderer:null;
            float height=body!=null?body.bounds.size.y*.78f:0;
            strikeTarget=ProjectileVisualTarget.Center(victim);
            strikeTime=0;attackVersion=unit.AttackResetVersion;strikeSimulation=match!=null?match.Simulation:null;
        }
        void CancelStrike(){strikeTime=-1;strikeTarget=null;strikeSimulation=null;}
        void LateUpdate()
        { AdvanceOrbit(Time.deltaTime); }
        void SyncGeneration()
        {
            if(unit!=null&&resetVersion!=unit.CombatResetVersion)
            {
                // Reused actors may keep their idle attachment, never a previous round's strike.
                resetVersion=unit.CombatResetVersion;orbitFoot=new ProjectileVisualTarget(unit,Vector3.zero);
                CancelStrike();
            }
        }
        void AdvanceOrbit(float delta)
        {
            SyncGeneration();
            var body=view!=null?view.Renderer:null;
            bool visible=body!=null&&body.enabled&&unit!=null&&unit.isActiveAndEnabled&&
                !view.DeathFinished&&!unit.IsReviving&&body.sprite!=null&&tilted!=null;
            if(!visible||!unit.IsAlive||unit.AttackResetVersion!=attackVersion||
                (strikeTarget!=null&&!strikeTarget.IsCurrent)||
                (strikeTime>=0&&match!=null&&match.Simulation!=strikeSimulation))CancelStrike();
            bool paused=match!=null&&match.Paused;
            if(!paused)time+=delta;
            if(strikeTime>=0&&!paused)strikeTime+=delta;
            float strikeProgress=strikeTime<0?-1:(strikeTime-(CombatSimulation.GetAttackWindup(unit)-.1f))/.2f;
            if(strikeProgress>=1)CancelStrike();
            bool protectedNow=visible&&unit.IsAlive&&halo!=null&&match!=null&&match.Simulation!=null&&match.Simulation.KazuruHaloActive(unit);
            for(int i=0;i<3;i++)
            {
                var ring=rings[i];if(ring==null)continue;ring.enabled=visible;if(!visible)continue;
                float width=body.bounds.size.x*.68f,height=body.bounds.size.y*.78f;
                var foot=orbitFoot.Sample();
                Vector3 center=new Vector3(body.bounds.center.x,foot.y+height*.48f,body.transform.position.z);
                float angle=time*2.6f+i*Mathf.PI*2/3;
                float depth=Mathf.Sin(angle);
                Vector3 position=center+new Vector3(Mathf.Cos(angle)*width*.65f,depth*height*.16f,0);
                float scale=width*.29f/Mathf.Max(.01f,tilted.bounds.size.x);
                ring.sprite=tilted;ring.sortingLayerID=body.sortingLayerID;
                ring.sortingOrder=body.sortingOrder+(depth<0?2:-1);
                ring.color=body.color;ring.transform.rotation=Quaternion.Euler(0,0,Mathf.Sin(angle)*22);
                if(protectedNow&&i==0)
                {
                    ring.sprite=halo;position=center+Vector3.up*(height*.59f+Mathf.Sin(time*4)*.015f);
                    scale=width*.62f/Mathf.Max(.01f,halo.bounds.size.x);
                    ring.transform.rotation=Quaternion.identity;ring.sortingOrder=body.sortingOrder+2;
                }
                else if(i==0&&strikeTime>=0&&strikeTarget!=null)
                {
                    float t=strikeProgress;
                    if(t>=0&&t<1)
                    {
                        var contact=strikeTarget.Sample();
                        position=Vector3.Lerp(position,contact,Mathf.Sin(t*Mathf.PI));
                        ring.sortingOrder=body.sortingOrder+3;ring.transform.rotation=Quaternion.Euler(0,0,t*300);
                    }
                }
                ring.transform.position=position;
                // World scale stays stable even if a parent sprite has breathing/stretching motion.
                ring.transform.localScale=Vector3.one*scale;
            }
        }
        void OnDisable(){CancelStrike();foreach(var ring in rings)if(ring!=null)ring.enabled=false;}
    }
}
