using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // One unlit UI mesh per effect. No per-particle objects, textures or random state.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class BattleAccentGraphic : MaskableGraphic
    {
        public enum Style { Fish, Daisy, Barrel, Banana }
        public const float BurstSeconds=.49f;
        public Style Motif { get; private set; }
        public float Age { get; private set; }
        float impact;
        public float Impact => impact;
        protected override void Awake() { base.Awake();raycastTarget=false; }

        public void Sample(Style motif,float age,float hit=0)
        {
            if(motif==Motif && age==Age && hit==impact)return;
            Motif=motif;Age=age;impact=hit;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            Vector2 size=rectTransform.rect.size;
            if(size.x<=0 || size.y<=0)return;
            switch(Motif)
            {
                case Style.Fish: Fish(vh,size);break;
                case Style.Banana: Banana(vh,size);break;
                case Style.Daisy: Aegis(vh,size);break;
                case Style.Barrel: Blast(vh,size.x);break;
            }
        }

        static Vector2 Polar(float angle)=>new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
        static Color Opacity(Color color,float alpha){color.a=Mathf.Clamp01(alpha);return color;}

        static void Tri(VertexHelper h,Vector2 a,Vector2 b,Vector2 c,Color color)
        {
            int i=h.currentVertCount;
            h.AddVert(a,color,Vector2.zero);h.AddVert(b,color,Vector2.zero);h.AddVert(c,color,Vector2.zero);
            h.AddTriangle(i,i+1,i+2);
        }
        static void Stroke(VertexHelper h,Vector2 a,Vector2 b,float width,Color color)
        {
            var d=(b-a).normalized;
            var normal=new Vector2(-d.y,d.x)*(width*.5f);
            int i=h.currentVertCount;
            h.AddVert(a-normal,color,Vector2.zero);h.AddVert(a+normal,color,Vector2.zero);
            h.AddVert(b+normal,color,Vector2.zero);h.AddVert(b-normal,color,Vector2.zero);
            h.AddTriangle(i,i+1,i+2);h.AddTriangle(i,i+2,i+3);
        }
        static void Oval(VertexHelper h,Vector2 center,Vector2 radii,Color inner,Color outer,int count=14)
        {
            int i=h.currentVertCount;
            h.AddVert(center,inner,Vector2.zero);
            for(int j=0;j<count;j++)
            {
                h.AddVert(center+Vector2.Scale(Polar(j*(Mathf.PI*2/count)),radii),outer,Vector2.zero);
                h.AddTriangle(i,i+1+j,i+1+(j+1)%count);
            }
        }
        static void Arc(VertexHelper h,Vector2 radii,float start,float sweep,float thickness,Color color,int count)
        {
            int i=h.currentVertCount;
            for(int j=0;j<=count;j++)
            {
                var n=Polar(start+sweep*j/count);
                Vector2 p=Vector2.Scale(n,radii);
                h.AddVert(p,color,Vector2.zero);
                h.AddVert(p-n*thickness,color,Vector2.zero);
                if(j>0){h.AddTriangle(i,i+1,i+2);h.AddTriangle(i+1,i+3,i+2);i+=2;}
            }
        }
        static void Glint(VertexHelper h,Vector2 p,float r,Color color)
        {
            Vector2 u=Vector2.up*r,v=Vector2.right*r*.78f;
            Tri(h,p+u,p-v*.25f,p+v*.25f,color);Tri(h,p-u,p-v*.25f,p+v*.25f,color);
            Tri(h,p+v,p-u*.22f,p+u*.22f,color);Tri(h,p-v,p-u*.22f,p+u*.22f,color);
        }

        // The back of the cage is hidden by the fighter. Each rib curls around the
        // flank, then tapers as it passes in front, leaving a V-shaped opening.
        void Fish(VertexHelper h,Vector2 size)
        {
            float span=Mathf.Min(size.x,size.y);
            float enter=Mathf.SmoothStep(0,1,Age/.15f);
            float flash=impact*impact;
            for(int side=-1;side<=1;side+=2)
            {
                var scale=new Vector2(side*size.x,size.y);
                // A short, continuous dorsal ridge joins the three roots. The
                // aqua falloff gives depth without tinting the centre of the face.
                int start=h.currentVertCount;
                for(int i=0;i<=12;i++)
                {
                    float q=i/12f;
                    float s=4*q*(1-q);
                    float a=(.34f+.66f*enter)*s;
                    float y=Mathf.Lerp(-.398f,.338f,q);
                    float x=.195f+.186f*s+.052f*q;
                    h.AddVert(Vector2.Scale(new Vector2(x-.24f*s,y),scale),new Color(.02f,.86f,.93f,0),Vector2.zero);
                    h.AddVert(Vector2.Scale(new Vector2(x,y),scale),new Color(.02f,.78f,.94f,a*(.49f+.33f*flash)),Vector2.zero);
                    h.AddVert(Vector2.Scale(new Vector2(x+.12f*s,y),scale),new Color(.03f,.95f,1,0),Vector2.zero);
                    if(i>0){JoinSlices(h,start,3);start+=3;}
                }
                Rib(h,scale,span*.024f,new Vector2(.277f,-.333f),new Vector2(.447f,-.12f),
                    new Vector2(.416f,.205f),new Vector2(.267f,.351f),0,true);
                Rib(h,scale,span*.027f,new Vector2(.348f,-.161f),new Vector2(.387f,-.27f),
                    new Vector2(.275f,-.385f),new Vector2(.076f,-.385f),0);
                Rib(h,scale,span*.033f,new Vector2(.379f,.027f),new Vector2(.488f,-.121f),
                    new Vector2(.317f,-.253f),new Vector2(.098f,-.239f),.046f);
                Rib(h,scale,span*.037f,new Vector2(.324f,.238f),new Vector2(.536f,.131f),
                    new Vector2(.402f,-.114f),new Vector2(.161f,-.091f),.092f);
            }
        }

        static void JoinSlices(VertexHelper h,int i,int stride)
        {
            int end=i+stride-1;
            for(;i<end;i++)
            {
                h.AddTriangle(i,i+stride,i+1);
                h.AddTriangle(i+1,i+stride,i+stride+1);
            }
        }

        // Continuous bent strips share their edges. The fin spine grows first;
        // the tips follow in a travelling wave, then flex only on contact.
        void Rib(VertexHelper h,Vector2 scale,float radius,Vector2 a,Vector2 b,Vector2 c,Vector2 d,float lag,bool spine=false)
        {
            float time=Age-lag;
            if(time<0)return;
            float u=Mathf.Clamp01(time/(spine?.18f:.25f));
            float reach=.08f+.92f*(1-(1-u)*(1-u)*(1-u));
            float light=.4f+.6f*Mathf.SmoothStep(0,1,time/.105f);
            float flex=impact*Mathf.Sin((1-impact)*Mathf.PI*1.5f);
            if(!spine)
            {
                // Carry the curved end inward, then let it settle a little.
                d.x+=.034f*(1-u)-.095f*flex;
                d.y+=.029f*Mathf.Sin(u*Mathf.PI)+.024f*flex;
                b.x+=.046f*impact;c.x+=.036f*impact;
            }
            float shine=Mathf.Repeat((Age-lag)*.81f,1.65f)-.27f;
            int steps=spine?8:12;
            int first=h.currentVertCount;
            for(int j=0;j<=steps;j++)
            {
                float f=j/(float)steps;
                float t=reach*f,v=1-t;
                var p=Vector2.Scale(a*(v*v*v)+b*(3*v*v*t)+c*(3*v*t*t)+d*(t*t*t),scale);
                var tangent=Vector2.Scale((b-a)*(v*v)+(c-b)*(2*v*t)+(d-c)*(t*t),scale).normalized;
                float taper=Mathf.Sqrt(1-f*f)*(.56f+.61f*Mathf.Clamp01(f*5f))*(1-.19f*f);
                float spec=Mathf.Clamp01(1-Mathf.Abs(shine-t)*5f);
                float glare=Mathf.Clamp01(spec*spec*.62f+impact);
                float alpha=light*(spine?.68f:.92f+.08f*glare);
                var n=new Vector2(-tangent.y,tangent.x)*(Mathf.Sign(scale.x)*radius*taper*(1+.19f*impact));
                var aura=new Color(.06f,.95f,1,0);
                var edge=new Color(.015f,.216f+.25f*glare,.354f+.29f*glare,alpha*.96f);
                var bone=new Color(.80f+.20f*glare,1,.91f+.09f*glare,alpha*(.89f+.11f*glare));
                h.AddVert(p-n*1.94f,aura,Vector2.zero);
                h.AddVert(p-n*1.18f,edge,Vector2.zero);
                h.AddVert(p-n*.74f,bone,Vector2.zero);
                h.AddVert(p-n*.08f,new Color(.98f,1,.92f,alpha),Vector2.zero);
                h.AddVert(p+n*.62f,new Color(.08f+glare*.6f,.83f+.17f*glare,.89f+.11f*glare,alpha*.92f),Vector2.zero);
                h.AddVert(p+n*1.08f,edge,Vector2.zero);
                h.AddVert(p+n*2.08f,aura,Vector2.zero);
                if(j>0){JoinSlices(h,first,7);first+=7;}
            }
        }

        static readonly Vector2[] Crest={
            new Vector2(0,.5f),new Vector2(.22f,.42f),new Vector2(.46f,.385f),
            new Vector2(.455f,.08f),new Vector2(.423f,-.10f),new Vector2(.35f,-.24f),
            new Vector2(.21f,-.37f),new Vector2(0,-.49f),new Vector2(-.21f,-.37f),
            new Vector2(-.35f,-.24f),new Vector2(-.423f,-.10f),new Vector2(-.455f,.08f),
            new Vector2(-.46f,.385f),new Vector2(-.22f,.42f)
        };
        // A single golden crescent wraps around the feet. The inner curve stays
        // below the eyes and the two tips are different: dark nub and green stem.
        void Banana(VertexHelper h,Vector2 size)
        {
            const int slices=28, bands=7;
            float appear=Mathf.SmoothStep(0,1,Mathf.Clamp01(Age/.16f));
            if(appear<=0)return;
            float width=size.x*(.78f+.22f*appear+.045f*impact);
            float height=Mathf.Min(size.y,width)*(.84f+.16f*appear);
            float baseY=-size.y*.45f-height*(1-appear)*.12f;
            Color edge=Opacity(new Color(.31f,.15f,.035f),appear);
            Color amber=Opacity(new Color(1,.53f,.045f),appear);
            Color gold=Opacity(new Color(1,.84f,.08f),appear);
            Color light=Opacity(Color.Lerp(new Color(1,.97f,.51f),Color.white,impact),appear);
            Color shine=Opacity(Color.white,appear*(.56f+.4f*impact));
            Vector2 Point(float t)
            {
                float u=t*2-1;
                return new Vector2(.473f*width*Mathf.Sin(u*1.34f),baseY+height*(.39f*u*u+.067f*u+.023f));
            }
            Vector2 first=Point(0),last=Point(1);
            Oval(h,new Vector2(0,baseY+.12f*height),new Vector2(width*.55f,height*.28f),
                Opacity(gold,(.16f+.25f*impact)*appear),Opacity(gold,0),20);
            for(int j=0;j<=slices;j++)
            {
                float t=j/(float)slices;
                Vector2 p=Point(t),delta=Point(t+.005f)-Point(t-.005f);
                Vector2 n=new Vector2(-delta.y,delta.x).normalized;
                float r=width*(.031f+.067f*Mathf.Sin(Mathf.PI*t));
                int i=h.currentVertCount;
                h.AddVert(p-n*r,edge,Vector2.zero);
                h.AddVert(p-n*(r-width*.019f),edge,Vector2.zero);
                h.AddVert(p-n*(r-width*.019f),amber,Vector2.zero);
                h.AddVert(p+n*r*.02f,gold,Vector2.zero);
                h.AddVert(p+n*(r-width*.018f),light,Vector2.zero);
                h.AddVert(p+n*(r-width*.018f),edge,Vector2.zero);
                h.AddVert(p+n*r,edge,Vector2.zero);
                if(j>0)JoinSlices(h,i-bands,bands);
                if(j>9&&j<20)Stroke(h,Point(t-1f/slices)+Vector2.up*width*.034f,
                    p+Vector2.up*width*.034f,width*.015f,shine);
            }
            Oval(h,first,new Vector2(width*.038f,width*.038f),edge,edge,10);
            var stem=last+new Vector2(-.021f,.085f)*width;
            Stroke(h,last,stem,width*.066f,edge);
            Stroke(h,last,stem,width*.038f,Opacity(new Color(.69f,.86f,.12f),appear));
            Stroke(h,stem+Vector2.left*width*.03f,stem+Vector2.right*width*.03f,width*.028f,edge);
            float glint=(1-Mathf.Clamp01(Age/.4f)+impact)*width*.082f;
            if(glint>.01f)Glint(h,Point(.77f),glint,Opacity(Color.white,appear));
        }

        void Aegis(VertexHelper h,Vector2 size)
        {
            size*=.86f+.14f*Mathf.SmoothStep(0,1,Age/.13f);
            float pulse=.5f+.5f*Mathf.Sin(Age*5);
            // Contiguous bands with a transparent centre keep both the daisy and the tree legible.
            int start=h.currentVertCount;
            h.AddVert(Vector2.zero,new Color(.65f,1,.83f,.035f),Vector2.zero);
            for(int j=0;j<Crest.Length;j++)
            {
                var p=Vector2.Scale(size,Crest[j]);
                h.AddVert(p*.76f,new Color(.39f,1,.76f,.22f),Vector2.zero);
                h.AddVert(p*.86f,new Color(.11f,.87f,.68f,.76f),Vector2.zero);
                h.AddVert(p*.94f,new Color(1,1,.73f,1),Vector2.zero);
                h.AddVert(p,new Color(.09f,.35f,.33f,.94f),Vector2.zero);
                int a=start+1+j*4,b=start+1+((j+1)%Crest.Length)*4;
                h.AddTriangle(start,a,b);
                for(int k=0;k<3;k++){h.AddTriangle(a+k,b+k,a+k+1);h.AddTriangle(a+k+1,b+k,b+k+1);}
            }
            Glint(h,Vector2.Scale(size,new Vector2(-.345f,.375f)),size.x*(.085f+pulse*.064f),Color.white);
            Glint(h,Vector2.Scale(size,new Vector2(.39f,-.12f)),size.x*(.09f-pulse*.042f),Color.white);
        }

        void Blast(VertexHelper h,float diameter)
        {
            float t=Mathf.Clamp01(Age/BurstSeconds);
            float outwards=1-(1-t)*(1-t)*(1-t);
            float fade=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.32f,1,t));
            float flash=1-Mathf.SmoothStep(0,1,t/.52f);
            Color lime=new Color(.67f,1,.08f),cream=new Color(1,1,.76f),edge=new Color(.09f,.24f,.17f);
            var wave=new Vector2(1,.63f)*diameter*(.13f+.32f*outwards);
            Arc(h,wave,0,Mathf.PI*2,diameter*.055f*(1-t),Opacity(edge,.66f*fade),36);
            Arc(h,wave*.97f,0,Mathf.PI*2,diameter*.033f*(1-t),Opacity(lime,fade),36);
            Oval(h,Vector2.zero,wave,Opacity(cream,.89f*flash),Opacity(lime,0),28);
            for(int j=0;j<11;j++)
            {
                Vector2 n=Polar(j*2*Mathf.PI/11+.09f);
                float length=diameter*(.16f+.21f*outwards)*(j%2==0?1:.73f);
                Vector2 tangent=new Vector2(-n.y,n.x)*diameter*.05f*(1-t);
                Tri(h,n*length,tangent,-tangent,Opacity(lime,flash));
                Tri(h,n*length*.81f,tangent*.5f,-tangent*.5f,Opacity(cream,flash));
                // Ballistic drops fall back after the compressed flash.
                float spread=diameter*(.10f+outwards*(.23f+.043f*(j%4)));
                Vector2 p=Vector2.Scale(n,new Vector2(1,.69f))*spread+Vector2.up*diameter*t*(.58f-.85f*t);
                float r=diameter*(.029f+.011f*(j%3))*(1-.55f*t);
                if(j%3==1)
                {
                    var dir=Polar(9*t+j)*r;
                    Stroke(h,p-dir,p+dir,r*1.24f,Opacity(edge,fade));
                    Stroke(h,p-dir*.8f,p+dir*.8f,r*.75f,Opacity(new Color(.98f,.61f,.2f),fade));
                }
                else
                {
                    Oval(h,p,Vector2.one*r,Opacity(lime,fade),Opacity(edge,fade),10);
                    Oval(h,p,Vector2.one*(r*.77f),Opacity(cream,fade),Opacity(lime,fade),10);
                    Glint(h,p+new Vector2(-.24f,.31f)*r,r*.5f,Opacity(Color.white,fade));
                }
            }
        }
    }
}
