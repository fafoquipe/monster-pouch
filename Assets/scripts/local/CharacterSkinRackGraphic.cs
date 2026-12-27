using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CharacterSkinRackGraphic:MaskableGraphic
    {
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();var r=rectTransform.rect;var ink=new Color32(115,146,155,255);var shine=new Color32(204,214,192,255);
            Vector2 Point(float x,float y)=>new Vector2(r.x+x*r.width,r.y+(1-y)*r.height);
            void Line(Vector2 a,Vector2 b,float width,Color32 tint)
            {
                var n=(b-a).normalized;var p=new Vector2(-n.y,n.x)*width*.5f;int start=vh.currentVertCount;
                vh.AddVert(a-p,tint,Vector2.zero);vh.AddVert(a+p,tint,Vector2.zero);vh.AddVert(b+p,tint,Vector2.zero);vh.AddVert(b-p,tint,Vector2.zero);
                vh.AddTriangle(start,start+1,start+2);vh.AddTriangle(start+2,start+3,start);
            }
            // A quiet half-round rail behind the compact costume cards.
            Vector2 Arc(float t)=>Point(.5f-.46f*Mathf.Cos(t),.75f-.65f*Mathf.Sin(t));
            for(int i=0;i<40;i++){float a=i*Mathf.PI/40,b=(i+1)*Mathf.PI/40;Line(Arc(a),Arc(b),4,ink);Line(Arc(a),Arc(b),1.5f,shine);}
            Line(Point(.04f,.75f),Point(.04f,.95f),4,ink);Line(Point(.96f,.75f),Point(.96f,.95f),4,ink);
            Line(Point(.01f,.95f),Point(.09f,.95f),4,ink);Line(Point(.91f,.95f),Point(.99f,.95f),4,ink);
        }
    }
}
