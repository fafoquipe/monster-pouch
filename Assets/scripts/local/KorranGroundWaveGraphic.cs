using System;
using System.Collections;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // One world-space mesh shared by the shock front, broken stone and light.
    // Its lifetime belongs to the same effect owner as the other round visuals.
    public sealed class KorranGroundWaveGraphic : MonoBehaviour
    {
        struct Fracture
        {
            public Vector2 A, B, Normal;
            public float Starts, Travel, Width, Taper;
        }
        readonly List<Fracture> paths=new List<Fracture>(112);
        readonly VertexHelper vertices=new VertexHelper();
        Mesh floor;
        MeshRenderer draw;
        float radius, waveSeconds, lifetime, width;
        bool anticipation;
        public float Age { get; private set; }
        public int AffectedCellCount { get; private set; }
        public int GeneratedVertices { get; private set; }
        public bool Anticipating => anticipation;

        public void Configure(Vector3 center, Vector2 cellSize, BoardCell[] cells, BoardWorldMapper mapper,
            float waveDuration, float duration, float thickness, bool preparing = false)
        {
            waveSeconds=Mathf.Max(.12f,waveDuration);
            lifetime=Mathf.Max(waveSeconds,duration);width=Mathf.Clamp(thickness,.5f,2);
            anticipation=preparing;radius=.54f;AffectedCellCount=cells.Length;
            var cell=new Vector2(Mathf.Abs(cellSize.x),Mathf.Abs(cellSize.y));
            var plane=new GameObject("Korran ground plane",typeof(MeshFilter),typeof(MeshRenderer));
            plane.transform.position=center;plane.transform.localScale=new Vector3(cell.x,cell.y,1);
            draw=plane.GetComponent<MeshRenderer>();
            draw.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            draw.receiveShadows=false;draw.lightProbeUsage=UnityEngine.Rendering.LightProbeUsage.Off;
            draw.reflectionProbeUsage=UnityEngine.Rendering.ReflectionProbeUsage.Off;
            draw.sharedMaterial=Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial");
            draw.sortingOrder=21;draw.enabled=isActiveAndEnabled;
            floor=new Mesh{name="Korran ground impact"};floor.MarkDynamic();
            plane.GetComponent<MeshFilter>().sharedMesh=floor;
            var occupied=new HashSet<Vector2Int>();
            foreach(var tile in cells)
            {
                Vector3 d=mapper.GetWorldPosition(tile)-center;
                var offset=new Vector2Int(Mathf.RoundToInt(d.x/cell.x),Mathf.RoundToInt(d.y/cell.y));
                occupied.Add(offset);radius=Mathf.Max(radius,offset.magnitude+.42f);
            }
            foreach(var tile in occupied)Branch(tile,occupied);
            Present(0);
        }

        void OnEnable(){if(draw!=null)draw.enabled=true;}
        void OnDisable(){if(draw!=null)draw.enabled=false;}
        void OnDestroy()
        {
            if(draw!=null){draw.enabled=false;Destroy(draw.gameObject);}
            if(floor!=null)Destroy(floor);
            vertices.Dispose();
        }

        static float Noise(int n)
        {
            unchecked
            {
                uint v=(uint)n*747796405u+2891336453u;
                v=((v>>((int)(v>>28)+4))^v)*277803737u;
                return (((v>>22)^v)&65535u)/65535f;
            }
        }
        static int Seed(Vector2Int at)=>at.x*83+at.y*197+17;
        static Vector2 Junction(Vector2Int at)
        {
            if(at==Vector2Int.zero)return Vector2.zero;
            int n=Seed(at);
            return (Vector2)at+new Vector2(Noise(n)-.5f,Noise(n+1)-.5f)*.28f;
        }
        static Vector2 Perp(Vector2 d)=>new Vector2(-d.y,d.x);

        void Branch(Vector2Int tile,HashSet<Vector2Int> occupied)
        {
            if(tile==Vector2Int.zero)
            {
                // A single affected square still needs a readable impact.
                if(occupied.Count==1)for(int i=0;i<5;i++)
                {
                    Vector2 tip=new Vector2(Mathf.Cos(i*1.257f),Mathf.Sin(i*1.257f))*.4f;
                    Split(Vector2.zero,tip,i*41,.077f,.12f);
                }
                return;
            }
            int seed=Seed(tile);
            Vector2 direction=((Vector2)tile).normalized,side=Perp(direction);
            var parent=tile-new Vector2Int(Math.Sign(tile.x),Math.Sign(tile.y));
            bool connected=occupied.Contains(parent);
            Vector2 joint=Junction(tile);
            Vector2 start=connected?Junction(parent):(Vector2)tile-direction*.38f;
            // The branch runs from the centre to its own tile. Local kinks never
            // invent an impact in a missing square of an asymmetric override.
            Vector2 terminal=joint+direction*(.21f+.07f*Noise(seed+2))+side*((Noise(seed+3)-.5f)*.18f);
            Vector2 bend=Vector2.Lerp(start,joint,.59f)+side*((Noise(seed+4)-.5f)*.26f);
            float gauge=.061f+.035f*Noise(seed+5);
            Split(start,bend,seed+6,gauge,.85f);
            Split(bend,joint,seed+7,gauge*.84f,.68f);
            Split(joint,terminal,seed+8,gauge*.56f,.045f);
            float sign=Noise(seed+9)>.5f?1:-1;
            Vector2 fork=joint+side*sign*(.19f+.13f*Noise(seed+10))+direction*.10f;
            Split(joint,fork,seed+11,gauge*.49f,.04f);
            if(connected)
            {
                Vector2 twig=bend-side*sign*(.13f+Noise(seed+12)*.12f)+direction*.07f;
                Split(bend,twig,seed+13,gauge*.39f,.06f);
            }
        }
        void Split(Vector2 a,Vector2 b,int seed,float gauge,float taper)
        {
            Vector2 mid=Vector2.Lerp(a,b,.3f+.33f*Noise(seed))+Perp(b-a)*((Noise(seed+71)-.5f)*.51f);
            Cut(a,mid,gauge,Mathf.Lerp(1,taper,.36f));
            Cut(mid,b,gauge*Mathf.Lerp(1,taper,.36f),taper/Mathf.Lerp(1,taper,.36f));
        }
        void Cut(Vector2 a,Vector2 b,float gauge,float taper)
        {
            Vector2 delta=b-a;
            paths.Add(new Fracture{A=a,B=b,Normal=Perp(delta).normalized,
                Starts=a.magnitude,Travel=Mathf.Max(.03f,delta.magnitude),Width=width*gauge,Taper=taper});
        }

        public void Present(float age)
        {
            if(floor==null||!isActiveAndEnabled||age==Age&&GeneratedVertices>0)return;
            Age=age;vertices.Clear();
            if(anticipation)
            {
                float p=Mathf.Clamp01(Age);
                Ring(Mathf.Lerp(.61f,.28f,p),.043f*width,new Color(.17f,.86f,.45f,.15f+.38f*p),true);
                Ring(Mathf.Lerp(.61f,.28f,p),.014f*width,new Color(.78f,1,.58f,.38f+.58f*p),true);
            }
            else
            {
                float t=Mathf.Clamp01(Age/waveSeconds);
                float r=Mathf.Lerp(.075f,radius,1-(1-t)*(1-t));
                float settle=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.49f,1,Age/lifetime));
                float front=r+Mathf.Max(0,Age-waveSeconds)*3;
                // All rims first, then the open seam and its cooling core.
                // This avoids dark bars where two pieces meet.
                for(int pass=0;pass<4;pass++)
                {
                    Color c=pass==0?new Color(.02f,.26f,.17f,.32f):
                        pass==1?new Color(.025f,.047f,.075f,.98f):
                        pass==2?new Color(.045f,.45f,.29f,.96f):
                        new Color(.62f,1,.62f,.99f);
                    float breadth=pass==0?1.46f:pass==1?1:pass==2?.54f:.23f;
                    for(int i=0;i<paths.Count;i++)
                    {
                        var f=paths[i];float growth=Mathf.Clamp01((front-f.Starts)/f.Travel);
                        if(growth<=0)continue;
                        Vector2 tip=Vector2.Lerp(f.A,f.B,growth);
                        Vector2 pad=(f.B-f.A)*.035f;
                        Vector2 normal=f.Normal*(f.Width*breadth);
                        Vector2 head=normal*Mathf.Lerp(1,f.Taper,growth);
                        Color tint=c;tint.a*=settle;
                        if(pass>=2)tint.a*=Mathf.Lerp(.44f,1,Mathf.Clamp01(1.35f-(front-f.Starts)*.67f));
                        Quad(f.A-pad-normal,tip-head,tip+head,f.A-pad+normal,tint);
                    }
                }
                if(t<1)
                {
                    float alpha=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.19f,1,t));
                    Ring(r,.185f*width,new Color(.03f,.59f,.36f,alpha*.16f),false);
                    Ring(r,.092f*width,new Color(.018f,.15f,.12f,alpha*.77f),false);
                    Ring(r+.01f,.056f*width,new Color(.06f,.89f,.51f,alpha*.9f),false);
                    Ring(r+.043f,.022f*width,new Color(.82f,1,.65f,alpha),false);
                    Ring(r*.83f,.019f*width,new Color(.52f,1,.72f,alpha*.60f),true);
                    for(int i=0;i<16;i++)
                    {
                        float a=i*2.4f;Vector2 dir=new Vector2(Mathf.Cos(a),Mathf.Sin(a)),side=Perp(dir);
                        float scale=.048f+.042f*Noise(i*3);
                        Vector2 p=dir*(r+.10f+.16f*Noise(i*5));
                        Quad(p-dir*scale,p+side*scale*.52f,p+dir*scale,p-side*scale*.36f,new Color(.06f,.18f,.13f,.94f*alpha));
                        Quad(p-dir*scale,p+side*scale*.52f,p+dir*scale,p,new Color(.62f,1,.67f,.92f*alpha));
                    }
                }
            }
            GeneratedVertices=vertices.currentVertCount;
            vertices.FillMesh(floor);
        }
        void Ring(float r,float thickness,Color tint,bool broken)
        {
            const int segments=64;
            Vector2 u=Vector2.right;
            for(int i=0;i<segments;i++)
            {
                float a=(i+1)*Mathf.PI*2/segments;
                Vector2 v=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                if(!broken||i%16<=10)Quad(u*(r-thickness),u*(r+thickness),v*(r+thickness),v*(r-thickness),tint);
                u=v;
            }
        }
        void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color tint)
        {
            int start=vertices.currentVertCount;
            vertices.AddVert(a,tint,Vector2.zero);vertices.AddVert(b,tint,Vector2.zero);
            vertices.AddVert(c,tint,Vector2.zero);vertices.AddVert(d,tint,Vector2.zero);
            vertices.AddTriangle(start,start+1,start+2);vertices.AddTriangle(start,start+2,start+3);
        }
    }

    public sealed partial class DocumentedBattleEffects
    {
        [Header("Korran ground impact — visual only")]
        [SerializeField,Range(.15f,.8f)] float korranWaveSeconds=.42f;
        [SerializeField,Range(.5f,1.8f)] float korranFissureSeconds=1.05f;
        [SerializeField,Range(.5f,2)] float korranFissureWidth=1;
        readonly HashSet<BattleUnit> korranPreparing=new HashSet<BattleUnit>();
        readonly Dictionary<BattleUnit,float> korranObservedEnergy=new Dictionary<BattleUnit,float>();

        bool TryKorranGroundWave(BattleUnit source,string kind,BoardCell[] cells)
        {
            const string effect="korran-bastion-imperial";
            bool edited=kind=="edited-area:"+effect;
            if(source==null||source.BaseStats.DefinitionId!="korran"||(!edited&&kind!=effect))return false;
            if(!isActiveAndEnabled||layer==null||match?.Simulation==null||source.CurrentCell==null)return true;
            // Legacy notification contains the pushed target's cell, not the footprint.
            // Read the same Manhattan radius used by EronyaEnemies, from the caster.
            if(!edited)
            {
                var exact=new List<BoardCell>(13);
                int radius=Math.Max(0,(int)Math.Round(source.BaseStats.AbilityValue(effect,"radius",2),MidpointRounding.AwayFromZero));
                foreach(var candidate in match.Board.GetAllCells())
                    if(Math.Abs(candidate.X-source.CurrentCell.X)+Math.Abs(candidate.Y-source.CurrentCell.Y)<=radius)exact.Add(candidate);
                cells=exact.ToArray();
            }
            if(cells!=null&&cells.Length>0)StartCoroutine(KorranWave(source,cells));
            return true;
        }

        IEnumerator KorranWave(BattleUnit source,BoardCell[] cells)
        {
            var simulation=match.Simulation;int version=source.CombatResetVersion;
            float started=simulation.PresentationElapsed;
            var root=EffectRoot("korran-ground-wave");root.SetAsFirstSibling();
            var graphic=root.gameObject.AddComponent<KorranGroundWaveGraphic>();
            graphic.Configure(match.Mapper.GetWorldPosition(source.CurrentCell),match.Mapper.CellSize,cells,match.Mapper,
                korranWaveSeconds,korranFissureSeconds,korranFissureWidth);
            try
            {
                while(root!=null&&Current(simulation)&&!simulation.Finished&&source!=null&&source.IsAlive&&
                    source.CombatResetVersion==version)
                {
                    float age=simulation.PresentationElapsed-started;
                    if(age>=Mathf.Max(korranWaveSeconds,korranFissureSeconds))break;
                    graphic.Present(age);yield return null;
                }
            }
            finally {if(root!=null)root.gameObject.SetActive(false);ReleaseEffect(root);}
        }

        void ResumeKorranPreparation()
        {
            if(match.Phase!=MatchPhase.Combat||match.Simulation==null||match.Simulation.Finished)return;
            foreach(var pair in match.Actors)
            {
                var unit=pair.Value;
                if(unit==null||unit.BaseStats.DefinitionId!="korran")continue;
                bool observed=korranObservedEnergy.TryGetValue(unit,out float previous);
                float energy=unit.Energy;korranObservedEnergy[unit]=energy;
                // The ledger spends a full bar at preparation start. Sample the
                // read-only preparation only on that edge, avoiding the basic
                // preparation helper's LINQ allocation on every ordinary frame.
                bool spent=observed&&previous>=unit.BaseStats.EnergyMax-.001f&&energy<previous;
                if(korranPreparing.Contains(unit)||(!spent&&(observed||unit.State!=UnitState.Attacking)))continue;
                var preparation=match.Simulation.CaptureActionPreparation(unit);
                if(preparation.Source==unit&&preparation.IsSuper&&!preparation.IsOpeningFlash)
                {korranPreparing.Add(unit);StartCoroutine(KorranPreparation(unit,unit.CombatResetVersion));}
            }
        }
        IEnumerator KorranPreparation(BattleUnit source,int version)
        {
            var simulation=match.Simulation;var root=EffectRoot("korran-ground-anticipation");root.SetAsFirstSibling();
            var graphic=root.gameObject.AddComponent<KorranGroundWaveGraphic>();
            graphic.enabled=false;
            graphic.Configure(match.Mapper.GetWorldPosition(source.CurrentCell),match.Mapper.CellSize,
                Array.Empty<BoardCell>(),match.Mapper,korranWaveSeconds,korranFissureSeconds,korranFissureWidth,true);
            try
            {
                while(root!=null&&Current(simulation)&&!simulation.Finished&&source!=null&&source.IsAlive&&source.CombatResetVersion==version)
                {
                    var preparation=simulation.CaptureActionPreparation(source);
                    if(preparation.Source!=source||!preparation.IsSuper||preparation.IsOpeningFlash)break;
                    graphic.enabled=preparation.Progress>=.65f;
                    graphic.Present(Mathf.InverseLerp(.65f,1,preparation.Progress));yield return null;
                }
            }
            finally {korranPreparing.Remove(source);if(root!=null)root.gameObject.SetActive(false);ReleaseEffect(root);}
        }
    }
}
