using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CaseVideoGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r=rectTransform.rect;
            var ink=new Color32(25,46,74,255);
            var rim=new Color32(84,144,181,255);
            LobbyControlFace.Round(mesh,r,9,ink,rim);
            r.xMin+=2;r.xMax-=2;r.yMin+=3;r.yMax-=2;
            LobbyControlFace.Round(mesh,r,7,new Color32(32,72,112,255),new Color32(53,126,167,255));
            var center=r.center;
            var i=mesh.currentVertCount;
            var paper=new Color32(255,245,202,255);
            mesh.AddVert(center+new Vector2(-6,-9),paper,Vector2.zero);
            mesh.AddVert(center+new Vector2(-6,9),paper,Vector2.zero);
            mesh.AddVert(center+new Vector2(9,0),paper,Vector2.zero);
            mesh.AddTriangle(i,i+1,i+2);
        }
    }

    // Moves with the printed cross via RetroButtonInk, with no extra hit target.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CaseCloseStitchGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var r=rectTransform.rect;
            Color thread=new Color32(255,213,167,235);
            void Dash(float x,float y,float w,float h)
            {
                int i=mesh.currentVertCount;
                x+=r.xMin;y+=r.yMin;
                mesh.AddVert(new Vector3(x,y),thread,Vector2.zero);
                mesh.AddVert(new Vector3(x,y+h),thread,Vector2.zero);
                mesh.AddVert(new Vector3(x+w,y+h),thread,Vector2.zero);
                mesh.AddVert(new Vector3(x+w,y),thread,Vector2.zero);
                mesh.AddTriangle(i,i+1,i+2);mesh.AddTriangle(i,i+2,i+3);
            }
            for(int i=0;i<5;i++)
            {
                Dash(11+10*i,8,6,1.5f);
                Dash(11+10*i,46,6,1.5f);
            }
            for(int i=0;i<3;i++)
            {
                Dash(7,14.5f+10*i,1.5f,6);
                Dash(59.5f,14.5f+10*i,1.5f,6);
            }
        }
    }

    // One static mesh for the enamel tray, its handle and brass fittings.
    // Decorative only. The tap targets and modal remain separate.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CaseTrayGraphic : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Rect r=rectTransform.rect;
            float w=r.width,h=r.height;
            if(w<460 || h<640)return;
            void Pad(float x,float y,float width,float height,float radius,Color low,Color high)
                => LobbyControlFace.Round(mesh,new Rect(r.xMin+x,r.yMax-y-height,width,height),radius,low,high);
            Color outline=new Color32(10,25,48,255);
            Color metal=new Color32(161,81,22,255),honey=new Color32(253,170,46,255),glint=new Color32(255,237,157,255);
            Color shade=new Color32(20,45,83,255),lining=new Color32(44,104,141,255);
            // Luggage handle above the lid.
            Pad(w*.5f-71,-25,142,51,21,outline,outline);
            Pad(w*.5f-67,-21,134,47,18,metal,honey);
            Pad(w*.5f-52,-10,104,30,9,shade,outline);
            Pad(w*.5f-43,-19,86,3,1.5f,honey,glint);
            Pad(0,0,w,h,20,outline,outline);
            Pad(2,2,w-4,h-7,18,new Color32(32,84,119,255),new Color32(137,213,227,255));
            Pad(5,5,w-10,h-14,16,new Color32(17,39,66,255),new Color32(35,81,121,255));
            Pad(6,5,w-12,74,15,new Color32(26,80,126,255),new Color32(63,152,189,255));
            Pad(14,76,w-28,4,2,outline,shade);
            // A fine stitched seam, behind controls.
            for(int i=0;i<30;i++)
                Pad(21+i*15,69,8,2,1,lining,new Color32(116,189,213,255));
            for(int n=0;n<2;n++)
            {
                float x=n==0?86:w-114;
                Pad(x,62,28,23,6,outline,outline);
                Pad(x+2,63,24,20,5,metal,glint);
                Pad(x+5,65,18,12,3,honey,glint);
                Pad(x+10,68,8,6,3,metal,metal);
                float side=n==0?13:w-21;
                Pad(side,h-27,8,8,4,metal,glint);
            }
            Pad(w*.5f-59,h-25,118,8,4,outline,shade);
            Pad(w*.5f-53,h-23,106,3,1.5f,metal,honey);
        }
    }

    // Small deterministic UI mesh. No textures, particle objects or reward mutations.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CaseCelebrationGraphic : MaskableGraphic
    {
        float age, strength, spark, opening;
        public void Opening(float seconds,float progress,float pulse)
        {
            age=seconds;opening=Mathf.Clamp01(progress);spark=Mathf.Clamp01(pulse);
            strength=Mathf.Clamp01(.24f+opening*.5f+spark*.4f);
            SetVerticesDirty();
        }
        public void Present(float seconds,float intensity)
        {age=seconds;strength=Mathf.Clamp01(intensity);spark=opening=0;SetVerticesDirty();}
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();var r=rectTransform.rect;var center=r.center;
            float unit=Mathf.Min(r.width,r.height);
            Ellipse(mesh,center,new Vector2(unit*.48f,unit*.43f),new Color(.12f,.75f,.66f,.21f*strength));
            Ellipse(mesh,center,new Vector2(unit*.31f,unit*.30f),new Color(.77f,1f,.71f,.24f*strength));
            for(int i=0;i<12;i++)
            {
                float angle=(i*30+age*9)*Mathf.Deg2Rad;
                Vector2 direction=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                Vector2 side=new Vector2(-direction.y,direction.x);
                int n=mesh.currentVertCount;
                mesh.AddVert(center+direction*unit*.10f,new Color(.85f,1,.73f,.16f*strength),Vector2.zero);
                mesh.AddVert(center+direction*unit*.46f+side*unit*.032f,Color.clear,Vector2.zero);
                mesh.AddVert(center+direction*unit*.46f-side*unit*.032f,Color.clear,Vector2.zero);
                mesh.AddTriangle(n,n+1,n+2);
            }
            // Sparks travel out from behind the pouch with each latch.
            // One mesh, no particle instantiation and no full-screen flash.
            if(spark>.001f)
            {
                float radius=unit*(.31f+.135f*spark);
                for(int i=0;i<14;i++)
                {
                    float angle=(i*25.714f+opening*88f)*Mathf.Deg2Rad;
                    var ray=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                    var point=center+ray*radius*(i%2==0?1:.92f);
                    Star(mesh,point,unit*(i%3==0?.034f:.019f)*spark,
                        i%2==0?new Color(1,.78f,.22f,spark):new Color(.82f,1,.93f,spark));
                }
                Ellipse(mesh,center,new Vector2(unit*.43f,unit*.42f),new Color(1,.79f,.27f,.54f*spark));
            }
            float burst=Mathf.Sin(Mathf.Clamp01(age/.85f)*Mathf.PI);
            for(int i=0;i<10;i++)
            {
                float angle=(i*137.5f+17)*Mathf.Deg2Rad;
                float distance=unit*(.18f+.21f*Mathf.Clamp01(age/.8f));
                Vector2 p=center+new Vector2(Mathf.Cos(angle)*distance,Mathf.Sin(angle)*distance*.86f);
                Star(mesh,p,unit*(i%3==0?.021f:.012f),new Color(1,.94f,.64f,burst*strength*.88f));
            }
        }
        static void Ellipse(VertexHelper mesh,Vector2 center,Vector2 size,Color tint)
        {
            const int steps=64;int n=mesh.currentVertCount;mesh.AddVert(center,tint,Vector2.zero);
            Color edge=tint;edge.a=0;
            for(int i=0;i<=steps;i++)
            {float a=i*(Mathf.PI*2/steps);mesh.AddVert(center+new Vector2(Mathf.Cos(a)*size.x,Mathf.Sin(a)*size.y),edge,Vector2.zero);}
            for(int i=0;i<steps;i++)mesh.AddTriangle(n,n+i+1,n+i+2);
        }
        static void Star(VertexHelper mesh,Vector2 center,float radius,Color tint)
        {
            int n=mesh.currentVertCount;mesh.AddVert(center,tint,Vector2.zero);
            for(int i=0;i<=8;i++)
            {float a=i*Mathf.PI/4;float d=i%2==0?radius:radius*.27f;mesh.AddVert(center+new Vector2(Mathf.Cos(a),Mathf.Sin(a))*d,tint,Vector2.zero);}
            for(int i=0;i<8;i++)mesh.AddTriangle(n,n+i+1,n+i+2);
        }
    }
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CaseRewardBackdrop : MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();var r=rectTransform.rect;
            mesh.AddVert(new Vector2(r.xMin,r.yMin),new Color32(13,29,39,255),Vector2.zero);
            mesh.AddVert(new Vector2(r.xMin,r.yMax),new Color32(24,56,65,255),Vector2.zero);
            mesh.AddVert(new Vector2(r.xMax,r.yMax),new Color32(24,56,65,255),Vector2.zero);
            mesh.AddVert(new Vector2(r.xMax,r.yMin),new Color32(13,29,39,255),Vector2.zero);
            mesh.AddTriangle(0,1,2);mesh.AddTriangle(0,2,3);
        }
    }
}
