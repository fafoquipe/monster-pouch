using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class FactionCardContour:MaskableGraphic
    {
        static Sprite rounded;public Color FactionColor;public bool Selected;
        public static void Configure(RectTransform card,Color faction,bool selected)
        {
            var image=card.GetComponent<Image>();image.sprite=RoundedSprite();image.type=Image.Type.Sliced;
            var mask=card.GetComponent<Mask>()??card.gameObject.AddComponent<Mask>();mask.showMaskGraphic=true;
            var go=new GameObject("Faction rounded contour",typeof(RectTransform),typeof(CanvasRenderer));var rect=(RectTransform)go.transform;rect.SetParent(card,false);
            rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=rect.offsetMax=Vector2.zero;
            var line=go.AddComponent<FactionCardContour>();line.FactionColor=faction;line.Selected=selected;line.raycastTarget=false;
        }
        internal static Sprite RoundedSprite()
        {
            if(rounded!=null)return rounded;const int size=64;const float radius=12;
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false){name="Faction card rounded mask",hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Bilinear};var pixels=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float dx=x+.5f-Mathf.Clamp(x+.5f,radius,size-radius),dy=y+.5f-Mathf.Clamp(y+.5f,radius,size-radius);
                float alpha=Mathf.Clamp01(radius+.5f-Mathf.Sqrt(dx*dx+dy*dy));pixels[y*size+x]=new Color32(255,255,255,(byte)Mathf.RoundToInt(alpha*255));
            }
            texture.SetPixels32(pixels);texture.Apply(false,true);
            rounded=Sprite.Create(texture,new Rect(0,0,size,size),Vector2.one*.5f,100,0,SpriteMeshType.FullRect,new Vector4(radius,radius,radius,radius));
            rounded.name="Faction card rounded nine-slice";rounded.hideFlags=HideFlags.HideAndDontSave;return rounded;
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();Ring(mesh,rectTransform.rect,0,12,3,FactionColor);
            if(Selected)Ring(mesh,rectTransform.rect,4,8,1,new Color32(240,192,80,255));
        }
        static void Ring(VertexHelper mesh,Rect bounds,float inset,float radius,float thickness,Color tint)
        {
            var r=Rect.MinMaxRect(bounds.xMin+inset,bounds.yMin+inset,bounds.xMax-inset,bounds.yMax-inset);
            radius=Mathf.Min(radius,Mathf.Min(r.width,r.height)*.5f);float inner=Mathf.Max(0,radius-thickness);int start=mesh.currentVertCount;
            var centers=new[]{new Vector2(r.xMin+radius,r.yMin+radius),new Vector2(r.xMax-radius,r.yMin+radius),new Vector2(r.xMax-radius,r.yMax-radius),new Vector2(r.xMin+radius,r.yMax-radius)};
            const int steps=8;int count=4*(steps+1);
            for(int corner=0;corner<4;corner++)for(int i=0;i<=steps;i++)
            {
                float angle=(180+corner*90+i*90f/steps)*Mathf.Deg2Rad;var direction=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle));
                mesh.AddVert(centers[corner]+direction*radius,tint,Vector2.zero);mesh.AddVert(centers[corner]+direction*inner,tint,Vector2.zero);
            }
            for(int i=0;i<count;i++){int a=start+i*2,b=start+(i+1)%count*2;mesh.AddTriangle(a,b,b+1);mesh.AddTriangle(a,b+1,a+1);}
        }
    }
}
