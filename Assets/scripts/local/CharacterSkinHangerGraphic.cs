using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Decorative only. The original gallery button owns the entire touch area.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CharacterSkinHangerGraphic:Image
    {
        protected override void Awake()
        {
            base.Awake();
            raycastTarget=false;
            preserveAspect=true;
            sprite=Resources.Load<Sprite>("MonsterPouch/UI/Lobby/character-skin-hanger-gold-v1");
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            if(sprite!=null){base.OnPopulateMesh(mesh);return;}

            // Keep the original outline as a fallback if the artwork is unavailable.
            mesh.Clear();var rect=rectTransform.rect;
            float scale=Mathf.Min(rect.width/64f,rect.height/48f),stroke=3.6f*scale;
            Vector2 Point(Vector2 p)=>rect.center+new Vector2(p.x-32,24-p.y)*scale;
            void Dot(Vector2 p)
            {
                p=Point(p);int start=mesh.currentVertCount;
                mesh.AddVert(p,color,Vector2.zero);
                const int sides=12;
                for(int i=0;i<=sides;i++)
                {
                    float angle=i*Mathf.PI*2/sides;
                    mesh.AddVert(p+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*stroke*.5f,color,Vector2.zero);
                    if(i>0)mesh.AddTriangle(start,start+i,start+i+1);
                }
            }
            void Line(Vector2 a,Vector2 b)
            {
                a=Point(a);b=Point(b);var direction=(b-a).normalized;
                var normal=new Vector2(-direction.y,direction.x)*stroke*.5f;int start=mesh.currentVertCount;
                mesh.AddVert(a-normal,color,Vector2.zero);mesh.AddVert(a+normal,color,Vector2.zero);
                mesh.AddVert(b+normal,color,Vector2.zero);mesh.AddVert(b-normal,color,Vector2.zero);
                mesh.AddTriangle(start,start+1,start+2);mesh.AddTriangle(start,start+2,start+3);
            }
            void Curve(Vector2 a,Vector2 b,Vector2 c,Vector2 d)
            {
                var previous=a;const int steps=12;
                for(int i=1;i<=steps;i++)
                {
                    float t=i/(float)steps,u=1-t;
                    var next=u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d;
                    Line(previous,next);Dot(next);previous=next;
                }
            }
            Dot(new Vector2(26,10));
            Curve(new Vector2(26,10),new Vector2(26,1),new Vector2(39,1),new Vector2(39,9));
            Curve(new Vector2(39,9),new Vector2(39,15),new Vector2(32,13),new Vector2(32,21));
            var outline=new[]{new Vector2(32,21),new Vector2(6,37),new Vector2(5,41),
                new Vector2(8,43),new Vector2(56,43),new Vector2(59,41),new Vector2(58,37),new Vector2(32,21)};
            for(int i=1;i<outline.Length;i++){Line(outline[i-1],outline[i]);Dot(outline[i]);}
        }
    }
}
