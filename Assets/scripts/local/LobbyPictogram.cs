using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    internal enum LobbyGlyph { News, Missions, Menu, Lock, Health, Damage, AttackSpeed }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LobbyPictogram : MaskableGraphic
    {
        internal LobbyGlyph Glyph;
        public Color? LockFill { get; set; }
        static readonly Color Ink = new Color32(31, 49, 68, 255);
        static readonly Color Cream = new Color32(255, 241, 208, 255);
        static readonly Color Honey = new Color32(255, 190, 69, 255);
        static readonly Color Aqua = new Color32(108, 222, 213, 255);
        static readonly Color Coral = new Color32(255, 139, 107, 255);

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            // All icons share a 64-unit square and rounded outlines at small screen sizes.
            void Plate(float x,float y,float w,float h,float radius,Color fill)
                => LobbyControlFace.Round(mesh,new Rect(x,y,w,h),radius,fill,Color.Lerp(fill,Color.white,.14f));
            void Poly(Color fill, params Vector2[] points)
            {
                int first=mesh.currentVertCount;
                foreach(var point in points) mesh.AddVert(point,fill,Vector2.zero);
                for(int i=1;i<points.Length-1;i++)mesh.AddTriangle(first,first+i,first+i+1);
            }
            void Bar(float x1,float y1,float x2,float y2,float width,Color fill)
            {
                var a=new Vector2(x1,y1);var b=new Vector2(x2,y2);
                var n=Vector2.Perpendicular((b-a).normalized)*(width*.5f);
                Poly(fill,a+n,b+n,b-n,a-n);
                Plate(x1-width*.5f,y1-width*.5f,width,width,width*.5f,fill);
                Plate(x2-width*.5f,y2-width*.5f,width,width,width*.5f,fill);
            }
            switch(Glyph)
            {
                case LobbyGlyph.Health:
                    int center=mesh.currentVertCount;
                    mesh.AddVert(new Vector2(32,32),Coral,Vector2.zero);
                    const int samples=48;
                    for(int i=0;i<samples;i++)
                    {
                        float t=i*(2*Mathf.PI/samples),sin=Mathf.Sin(t);
                        float y=13*Mathf.Cos(t)-5*Mathf.Cos(2*t)-2*Mathf.Cos(3*t)-Mathf.Cos(4*t);
                        var point=new Vector2(32+25*sin*sin*sin,33+1.55f*y);
                        mesh.AddVert(point,Color.Lerp(new Color32(227,75,93,255),Coral,point.y/54f),Vector2.zero);
                    }
                    for(int i=0;i<samples;i++)mesh.AddTriangle(center,center+1+i,center+1+(i+1)%samples);
                    Bar(17,42,22,45,3,Cream);
                    break;
                case LobbyGlyph.Damage:
                    Bar(13,12,26,25,7,Honey);
                    Poly(Aqua,new Vector2(20,28),new Vector2(45,53),new Vector2(56,55),new Vector2(54,44),new Vector2(29,19));
                    Poly(Cream,new Vector2(20,28),new Vector2(45,53),new Vector2(55,54),new Vector2(25,24));
                    Bar(17,32,32,17,6,Honey);Plate(8,6,9,9,4,Honey);
                    break;
                case LobbyGlyph.AttackSpeed:
                    Plate(28,43,8,13,3,Honey);Plate(21,54,22,6,3,Honey);
                    Bar(45,45,51,50,5,Aqua);
                    Plate(8,4,47,47,24,Honey);Plate(13,9,37,37,19,Ink);
                    Bar(31,27,39,37,4,Cream);Plate(28,24,7,7,3.5f,Aqua);
                    break;
                case LobbyGlyph.News:
                    Bar(25,27,30,12,8,Honey);Plate(9,24,19,16,6,Aqua);
                    Poly(Cream,new Vector2(22,39),new Vector2(43,50),new Vector2(43,15),new Vector2(22,25));
                    Bar(44,16,44,50,5,Coral);Bar(51,34,57,35,3,Honey);Bar(50,42,55,46,3,Honey);
                    break;
                case LobbyGlyph.Missions:
                    Plate(10,5,44,49,8,Ink);Plate(14,9,36,41,5,Cream);Plate(22,45,20,10,4,Aqua);
                    Bar(22,35,41,35,3,Ink);Bar(22,29,35,29,3,Ink);
                    Bar(22,20,27,16,4,new Color32(42,129,113,255));Bar(27,16,35,24,4,new Color32(42,129,113,255));
                    break;
                case LobbyGlyph.Menu:
                    for(int i=0;i<3;i++)Plate(10,13+i*16,44,7,3.5f,Cream);
                    break;
                case LobbyGlyph.Lock:
                    Plate(15,26,34,30,13,Ink);Plate(19,30,26,22,10,Cream);Plate(24,27,16,19,7,Ink);
                    Plate(8,6,48,29,8,Ink);Plate(12,10,40,22,5,LockFill??Honey);Plate(29,15,6,12,3,Ink);
                    break;
            }
            Rect r=rectTransform.rect;
            float scale=Mathf.Min(r.width,r.height)/64f;
            var vertex=new UIVertex();
            for(int i=0;i<mesh.currentVertCount;i++)
            {
                mesh.PopulateUIVertex(ref vertex,i);
                vertex.position=(Vector3)r.center+(vertex.position-new Vector3(32,32))*scale;
                mesh.SetUIVertex(vertex,i);
            }
        }
    }

    public sealed partial class LocalGameUI
    {
        void LobbyIcon(Transform parent,LobbyGlyph glyph,Rect rect)
        {
            var icon=Panel(parent,glyph.ToString(),rect,Color.clear,false).gameObject.AddComponent<LobbyPictogram>();
            icon.Glyph=glyph;icon.raycastTarget=false;
        }
    }
}
