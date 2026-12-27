using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // The parent is the aspect-fitted machine image and supplies its silhouette mask.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class ShopMachineChainGraphic : MaskableGraphic
    {
        int count,layout;
        float breakProgress,fallProgress;
        public int ChainCount=>count;
        public int Layout=>layout;
        public float BreakProgress=>breakProgress;
        public float FallProgress=>fallProgress;
        public void SetUnlockProgress(float broken,float fall)
        {
            breakProgress=Mathf.Clamp01(broken);fallProgress=Mathf.Clamp01(fall);
            SetVerticesDirty();
        }
        public static int Remaining(long reached,int unlockAt)
        {
            if(unlockAt<=0||reached>=unlockAt)return 0;
            long start=System.Math.Max(0,unlockAt-MonsterPouch.Gameplay.Profiles.GuestProgressionCatalogue.WorldLength);
            long span=unlockAt-start;
            long progress=System.Math.Max(0,reached-start);
            return Mathf.Clamp(4-(int)(progress*4/span),1,4);
        }
        public void Configure(string world,int chains)
        {
            unchecked{layout=17;foreach(char c in world??"")layout=layout*31+c;}
            count=Mathf.Clamp(chains,0,4);breakProgress=fallProgress=0;raycastTarget=false;SetVerticesDirty();
        }

        struct Link
        {
            public Vector2 center,along;
            public float depth,alpha;
            public bool face;
        }
        readonly List<Link> links=new List<Link>(160);
        readonly List<Vector2> samples=new List<Vector2>(97);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();links.Clear();
            Rect r=rectTransform.rect;
            if(count==0||r.width<=0||r.height<=0)return;
            float scale=Mathf.Min(r.width/160f,r.height/210f);
            uint key=unchecked((uint)layout);
            Vector2 clasp=Point(r,.5f,.55f);
            for(int chain=0;chain<count;chain++)
            {
                // Each loop returns behind the side wall. All of them thread the same shackle,
                // including the last remaining loop, rather than crossing the card background.
                float left,right;
                switch(chain)
                {
                    case 0:left=.45f;right=.66f;break;
                    case 1:left=.72f;right=.37f;break;
                    case 2:left=.33f;right=.46f;break;
                    default:left=.83f;right=.77f;break;
                }
                float variation=(((key>>(chain*4))&15)/15f-.5f)*.07f;
                bool reverse=(key&1)!=0;
                if(reverse){float swap=left;left=right;right=swap;}
                left=Mathf.Clamp(left+variation,.30f,.86f);
                right=Mathf.Clamp(right-variation,.30f,.86f);
                float bend=(((key>>8)&7)/7f-.5f)*.06f;
                samples.Clear();
                for(int i=0;i<=48;i++)
                {
                    float t=i/48f;
                    samples.Add(Bezier(Point(r,-.035f,left+.025f),Point(r,.10f,left-.025f),
                        Point(r,.34f,.55f+bend),clasp,t));
                }
                for(int i=1;i<=48;i++)
                {
                    float t=i/48f;
                    samples.Add(Bezier(clasp,Point(r,.66f,.55f-bend),
                        Point(r,.90f,right-.025f),Point(r,1.035f,right+.025f),t));
                }
                AddLinks(r,scale,chain);
            }
            // A small dark contact rim separates the metal from the dimmed machine.
            foreach(Link link in links)
                DrawLink(mesh,link,scale,true,0,Mathf.PI*2);
            // Flat links pass through the edge-on ones: rear halves first, front halves last.
            foreach(Link link in links)
                if(link.face)DrawLink(mesh,link,scale,false,0,Mathf.PI);
            foreach(Link link in links)
                if(!link.face)DrawLink(mesh,link,scale,false,0,Mathf.PI*2);
            foreach(Link link in links)
                if(link.face)DrawLink(mesh,link,scale,false,Mathf.PI,Mathf.PI*2);
            if(breakProgress<=.05f)DrawLock(mesh,Point(r,.5f,.592f),scale);
            else DrawBrokenLock(mesh,Point(r,.5f,.592f),scale,breakProgress,fallProgress);
        }

        void AddLinks(Rect r,float scale,int chain)
        {
            float length=0;
            for(int i=1;i<samples.Count;i++)length+=Vector2.Distance(samples[i-1],samples[i]);
            int steps=Mathf.Max(2,Mathf.RoundToInt(length/(6.6f*scale)));
            float spacing=length/steps,travel=0,next=spacing*.5f;
            int index=chain;
            for(int i=1;i<samples.Count;i++)
            {
                Vector2 delta=samples[i]-samples[i-1];float segment=delta.magnitude;
                if(segment<.0001f)continue;
                while(next<=travel+segment)
                {
                    Vector2 center=Vector2.Lerp(samples[i-1],samples[i],(next-travel)/segment);
                    float u=(center.x-r.xMin)/r.width;
                    float edge=Mathf.Min(u,1-u);
                    // The turn away from the viewer foreshortens and darkens at each side.
                    float depth=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.015f,.20f,edge));
                    float side=u<.5f?-1:1;
                    float open=Mathf.SmoothStep(0,1,breakProgress);
                    center+=new Vector2(side*(open*4f+fallProgress*18f)*scale,
                        -(open*2f+fallProgress*fallProgress*180f)*scale);
                    Vector2 along=delta/segment;
                    float angle=side*fallProgress*.6f;
                    along=new Vector2(along.x*Mathf.Cos(angle)-along.y*Mathf.Sin(angle),
                        along.x*Mathf.Sin(angle)+along.y*Mathf.Cos(angle));
                    links.Add(new Link{center=center,along=along,depth=depth,
                        alpha=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.015f,.12f,edge))*(1-Mathf.SmoothStep(0,1,fallProgress)),face=(index++&1)==0});
                    next+=spacing;
                }
                travel+=segment;
            }
        }

        static Vector2 Point(Rect r,float x,float fromTop)
        {return new Vector2(r.xMin+r.width*x,r.yMax-r.height*fromTop);}
        static Vector2 Bezier(Vector2 a,Vector2 b,Vector2 c,Vector2 d,float t)
        {float s=1-t;return s*s*s*a+3*s*s*t*b+3*s*t*t*c+t*t*t*d;}

        static void DrawLink(VertexHelper mesh,Link link,float scale,bool shadow,float from,float to)
        {
            if(link.alpha<=0)return;
            Vector2 across=new Vector2(-link.along.y,link.along.x);
            float turn=Mathf.Lerp(.68f,1,link.depth);
            float x=5.1f*scale*turn,y=(link.face?2.65f:1.05f)*scale;
            Vector2 center=link.center;
            if(shadow)
            {
                Ring(mesh,center+Vector2.down*.9f*scale,link.along,across,x+.8f*scale,y+.8f*scale,
                    1.6f*scale,Tint(new Color32(8,13,17,220),link.alpha),from,to);
                return;
            }
            Color metal=Color.Lerp(new Color32(59,72,79,255),
                link.face?new Color32(164,175,178,255):new Color32(100,120,129,255),link.depth);
            Ring(mesh,center,link.along,across,x,y,1.15f*scale,Tint(metal,link.alpha),from,to);
            // A narrow light bevel belongs to the metal rim, never a filled floating oval.
            Ring(mesh,center+Vector2.up*.24f*scale,link.along,across,x-.20f*scale,
                Mathf.Max(.45f*scale,y-.16f*scale),.34f*scale,
                Tint(new Color32(218,226,223,255),link.alpha*link.depth*.75f),from,to);
        }

        static Color Tint(Color color,float alpha){color.a*=alpha;return color;}
        static void Ring(VertexHelper mesh,Vector2 center,Vector2 along,Vector2 across,
            float x,float y,float thickness,Color color,float from,float to)
        {
            int steps=Mathf.Max(6,Mathf.CeilToInt((to-from)*4));int first=mesh.currentVertCount;
            for(int i=0;i<=steps;i++)
            {
                float a=Mathf.Lerp(from,to,i/(float)steps),cx=Mathf.Cos(a),sy=Mathf.Sin(a);
                mesh.AddVert(center+along*(cx*x)+across*(sy*y),color,Vector2.zero);
                mesh.AddVert(center+along*(cx*Mathf.Max(.15f,x-thickness))+
                    across*(sy*Mathf.Max(.12f,y-thickness)),color,Vector2.zero);
            }
            for(int i=0;i<steps;i++)
            {
                int a=first+i*2,b=a+2;
                mesh.AddTriangle(a,b,a+1);mesh.AddTriangle(b,b+1,a+1);
            }
        }

        static void DrawLock(VertexHelper mesh,Vector2 center,float s)
        {
            // The shared shackle covers the four meeting paths and visibly enters the brass body.
            Vector2 shackle=center+Vector2.up*7.5f*s;
            Ring(mesh,shackle+Vector2.down*s,Vector2.right,Vector2.up,7.8f*s,8.6f*s,
                3.9f*s,new Color32(8,14,18,240),0,Mathf.PI*2);
            Ring(mesh,shackle,Vector2.right,Vector2.up,6.5f*s,7.4f*s,
                2.4f*s,new Color32(168,181,183,255),0,Mathf.PI*2);
            Ring(mesh,shackle+Vector2.up*.35f*s,Vector2.right,Vector2.up,6.05f*s,6.95f*s,
                .65f*s,new Color32(231,235,222,255),0,Mathf.PI);
            RoundedBox(mesh,center+Vector2.down*1.2f*s,26*s,21*s,4*s,new Color32(7,13,17,235));
            RoundedBox(mesh,center,23*s,18*s,3*s,new Color32(132,91,41,255));
            RoundedBox(mesh,center+Vector2.up*.8f*s,21*s,15.5f*s,2.4f*s,new Color32(218,177,88,255));
            RoundedBox(mesh,center+Vector2.up*6.2f*s,17*s,1.3f*s,.5f*s,new Color32(250,222,148,255));
            RoundedBox(mesh,center+Vector2.up*.8f*s,3.2f*s,4*s,1.6f*s,new Color32(40,44,44,255));
            RoundedBox(mesh,center+Vector2.down*1.3f*s,1.8f*s,3.7f*s,.5f*s,new Color32(40,44,44,255));
        }
        static void DrawBrokenLock(VertexHelper mesh,Vector2 center,float s,float broken,float fall)
        {
            float gap=Mathf.SmoothStep(0,1,broken)*5f+fall*13f;
            float alpha=1-Mathf.SmoothStep(0,1,fall);
            for(int half=0;half<2;half++)
            {
                float side=half==0?-1:1;
                Vector2 body=center+new Vector2(side*(5.4f+gap),-fall*fall*160f+side*fall*6f)*s;
                RoundedBox(mesh,body+Vector2.down*s,12*s,21*s,2*s,Tint(new Color32(7,13,17,235),alpha));
                RoundedBox(mesh,body,10.5f*s,17*s,1.5f*s,Tint(new Color32(218,177,88,255),alpha));
                RoundedBox(mesh,body+Vector2.up*6.2f*s,8*s,1.3f*s,.5f*s,Tint(new Color32(250,222,148,255),alpha));
                // Two severed shackle arcs move apart with the two brass halves.
                Ring(mesh,body+new Vector2(-side*5.4f,7.5f+broken*2f)*s,Vector2.right,Vector2.up,
                    6.5f*s,7.4f*s,2.4f*s,Tint(new Color32(168,181,183,255),alpha),
                    half==0?Mathf.PI*.5f:-Mathf.PI*.5f,half==0?Mathf.PI*1.5f:Mathf.PI*.5f);
                RoundedBox(mesh,body+new Vector2(-side*3.5f,.5f)*s,1.6f*s,5*s,.5f*s,Tint(new Color32(40,44,44,255),alpha));
            }
        }
        static void RoundedBox(VertexHelper mesh,Vector2 center,float width,float height,float radius,Color color)
        {
            int first=mesh.currentVertCount;mesh.AddVert(center,color,Vector2.zero);
            for(int corner=0;corner<4;corner++)
            {
                float sx=corner==0||corner==3?1:-1,sy=corner<2?1:-1;
                Vector2 pivot=center+new Vector2(sx*(width*.5f-radius),sy*(height*.5f-radius));
                for(int i=0;i<=4;i++)
                {
                    float angle=(corner*90+i*22.5f)*Mathf.Deg2Rad;
                    mesh.AddVert(pivot+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius,color,Vector2.zero);
                }
            }
            for(int i=0;i<20;i++)mesh.AddTriangle(first,first+1+i,first+1+(i+1)%20);
        }
    }
}
