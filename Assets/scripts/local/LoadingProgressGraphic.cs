using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed class LoadingProgressGraphic : MaskableGraphic
    {
        float progress;
        public float Progress { get=>progress; set {float next=Mathf.Clamp01(value);if(next==progress)return;progress=next;SetVerticesDirty();} }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();var rect=GetPixelAdjustedRect();float unit=rect.height/30f;
            Rounded(mesh,new Rect(rect.xMin,rect.yMin-3*unit,rect.width,rect.height),10*unit,new Color32(2,8,15,150),new Color32(2,8,15,150));
            Rounded(mesh,rect,10*unit,new Color32(12,27,42,255),new Color32(12,27,42,255));
            Rounded(mesh,Inset(rect,2*unit),8*unit,new Color32(248,235,191,255),new Color32(195,162,95,255));
            Rect track=Inset(rect,4*unit);
            Rounded(mesh,track,6*unit,new Color32(24,51,70,255),new Color32(12,30,46,255));
            if(progress>0)
            {
                var filled=new Rect(track.xMin,track.yMin,track.width*progress,track.height);
                Rounded(mesh,filled,6*unit,new Color32(255,224,112,255),new Color32(245,160,42,255));
                var shine=new Rect(filled.xMin+2*unit,filled.yMax-5*unit,Mathf.Max(0,filled.width-4*unit),3*unit);
                if(shine.width>0)Rounded(mesh,shine,1.5f*unit,new Color32(255,250,203,120),new Color32(255,250,203,120));
            }
        }
        static Rect Inset(Rect r,float d)=>new Rect(r.xMin+d,r.yMin+d,Mathf.Max(0,r.width-2*d),Mathf.Max(0,r.height-2*d));
        static void Rounded(VertexHelper mesh,Rect rect,float radius,Color top,Color bottom)
        {
            if(rect.width<=0||rect.height<=0)return;
            radius=Mathf.Min(radius,Mathf.Min(rect.width,rect.height)*.5f);
            int start=mesh.currentVertCount;mesh.AddVert(rect.center,Color.Lerp(bottom,top,.5f),Vector2.zero);
            const int steps=8;int count=4*(steps+1);
            for(int corner=0;corner<4;corner++)
            {
                float cx=corner==0||corner==3?rect.xMin+radius:rect.xMax-radius;
                float cy=corner<2?rect.yMin+radius:rect.yMax-radius;
                for(int i=0;i<=steps;i++)
                {
                    float a=(180+corner*90+i*90f/steps)*Mathf.Deg2Rad;
                    var point=new Vector2(cx+Mathf.Cos(a)*radius,cy+Mathf.Sin(a)*radius);
                    mesh.AddVert(point,Color.Lerp(bottom,top,(point.y-rect.yMin)/rect.height),Vector2.zero);
                }
            }
            for(int i=0;i<count;i++)mesh.AddTriangle(start,start+1+i,start+1+(i+1)%count);
        }
    }
}
