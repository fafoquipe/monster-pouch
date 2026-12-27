using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Pure presentation: one mesh, no particle GameObjects or combat callbacks.
    public sealed class TotemRevivalGraphic : MaskableGraphic
    {
        public const float RiseDuration=.12f,HoldDuration=.50f,FadeDuration=.18f;
        public const float EmissionStart=RiseDuration,EmissionEnd=RiseDuration+HoldDuration;
        public const float Duration=EmissionEnd+FadeDuration;
        public const int ParticleCount=32;
        public struct IdolPose { public float Rise,Scale,Tilt,Alpha; }
        public struct ParticlePose { public Vector2 Position;public float Radius;public Color Color; }
        float age,bodyPixels;
        public void Show(float seconds,float pixels)
        {age=Mathf.Max(0,seconds);bodyPixels=Mathf.Max(12,pixels);rectTransform.sizeDelta=Vector2.one*bodyPixels*4;SetVerticesDirty();}
        public static IdolPose Idol(float seconds)
        {
            float rise=Mathf.Clamp01(seconds/RiseDuration);
            float eased=1-Mathf.Pow(1-rise,3);
            return new IdolPose{
                Rise=.92f*eased,
                Scale=Mathf.Lerp(.38f,1.10f,eased),
                Tilt=Mathf.Sin(rise*Mathf.PI)*9*(1-rise),
                Alpha=Mathf.Clamp01(seconds/.015f)*(1-Mathf.SmoothStep(0,1,Mathf.Clamp01((seconds-EmissionEnd)/FadeDuration)))};
        }
        // Eight initial sparks, then the rest only during the half-second hold.
        public static float ParticleBirthTime(int index)=>EmissionStart+(index<8?0:(index-7)/25f*HoldDuration);
        public static float FlashOpacity(float seconds)
        {
            float age=seconds-EmissionStart;
            return Mathf.Clamp01(age/.015f)*(1-Mathf.Clamp01(age/.12f));
        }
        public static float FlashRadius(float seconds)=>.28f+Mathf.Max(0,seconds-EmissionStart)*2.8f;
        public static ParticlePose Particle(int index,float seconds)
        {
            float delay=ParticleBirthTime(index),life=Mathf.Min(.18f+(index%5)*.018f,Duration-delay);
            float t=(seconds-delay)/life;
            if(t<=0||t>=1)return default;
            float angle=(index*137.50776f+13)*Mathf.Deg2Rad;
            float radius=(.50f+(index%7)*.065f)*(1-Mathf.Pow(1-t,3));
            Color color=index%3==0?new Color(.49f,1,.23f):index%3==1?new Color(1,.73f,.13f):new Color(1,.96f,.57f);
            color.a=Mathf.Clamp01(t/.06f)*(1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.40f,1,t)));
            return new ParticlePose{Position=new Vector2(Mathf.Cos(angle)*radius,Mathf.Sin(angle)*radius+.17f*t-.25f*t*t),Radius=(.028f+(index%4)*.008f)*(1-.4f*t),Color=color};
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();if(bodyPixels<=0||age>=Duration)return;
            float flash=FlashOpacity(age);
            Disc(mesh,Vector2.zero,bodyPixels*FlashRadius(age),new Color(1,.89f,.35f,flash*.65f),32,.12f);
            for(int i=0;i<ParticleCount;i++)
            {
                var p=Particle(i,age);if(p.Color.a<=0)continue;
                Disc(mesh,p.Position*bodyPixels,p.Radius*bodyPixels,p.Color,8,.68f);
            }
        }
        static void Disc(VertexHelper mesh,Vector2 centre,float radius,Color tint,int sides,float solid)
        {
            if(radius<=0||tint.a<=0)return;
            int start=mesh.currentVertCount;mesh.AddVert(centre,tint,Vector2.zero);
            Color edge=tint;edge.a=0;
            for(int i=0;i<=sides;i++)
            {
                float a=i*Mathf.PI*2/sides;Vector2 d=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
                mesh.AddVert(centre+d*radius*solid,tint,Vector2.zero);
                mesh.AddVert(centre+d*radius,edge,Vector2.zero);
                if(i==0)continue;
                int current=start+1+i*2,previous=current-2;
                mesh.AddTriangle(start,previous,current);
                mesh.AddTriangle(previous,previous+1,current+1);mesh.AddTriangle(previous,current+1,current);
            }
        }
    }
}
