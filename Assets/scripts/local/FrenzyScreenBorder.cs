using UnityEngine;
using UnityEngine.UI;
namespace MonsterPouch.Local
{
    // A small vertex-only overlay. No fire, texture, animation event or combat mutation.
    public sealed class FrenzyScreenBorder : MaskableGraphic
    {
        [SerializeField,Range(.1f,1)] float edgeMillimetres=.3f;
        [SerializeField,Range(1,12)] float fadeMillimetres=5;
        [SerializeField,Range(.2f,3)] float pulseSeconds=1.8f;
        float clock;bool visible;
        public static FrenzyScreenBorder Create(Transform owner)
        {
            var go=new GameObject("Frenzy screen border",typeof(RectTransform),typeof(Canvas),typeof(FrenzyScreenBorder));
            go.transform.SetParent(owner,false);
            var c=go.GetComponent<Canvas>();c.renderMode=RenderMode.ScreenSpaceOverlay;c.sortingOrder=90;
            var result=go.GetComponent<FrenzyScreenBorder>();result.raycastTarget=false;return result;
        }
        public void Present(bool active,float seconds)
        {
            visible=active;clock=seconds;
            if(gameObject.activeSelf!=active)gameObject.SetActive(active);
            if(active){rectTransform.anchorMin=Vector2.zero;rectTransform.anchorMax=Vector2.one;rectTransform.offsetMin=rectTransform.offsetMax=Vector2.zero;SetVerticesDirty();}
        }
        public static float MillimetresToPixels(float mm,float dpi)=>mm*(dpi>=72&&dpi<=1000?dpi:160)/25.4f;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();if(!visible)return;
            Rect r=rectTransform.rect;if(r.width<=0||r.height<=0)return;
            float scale=Mathf.Max(.01f,canvas!=null?canvas.scaleFactor:1);
            float edge=MillimetresToPixels(edgeMillimetres,Screen.dpi)/scale;
            float fade=Mathf.Min(Mathf.Min(r.width,r.height)*.12f,MillimetresToPixels(fadeMillimetres,Screen.dpi)/scale);
            float pulse=.76f+.16f*Mathf.Sin(clock*Mathf.PI*2/Mathf.Max(.2f,pulseSeconds));
            Ring(vh,r,0,edge,pulse,pulse);
            Ring(vh,r,edge,edge+fade,pulse,0);
        }
        static void Ring(VertexHelper vh,Rect r,float outer,float inner,float a,float b)
        {
            int start=vh.currentVertCount;
            for(int layer=0;layer<2;layer++)
            {
                float inset=layer==0?outer:inner;var tint=new Color(1,.015f,.025f,layer==0?a:b);
                vh.AddVert(new Vector3(r.xMin+inset,r.yMin+inset),tint,Vector2.zero);
                vh.AddVert(new Vector3(r.xMin+inset,r.yMax-inset),tint,Vector2.zero);
                vh.AddVert(new Vector3(r.xMax-inset,r.yMax-inset),tint,Vector2.zero);
                vh.AddVert(new Vector3(r.xMax-inset,r.yMin+inset),tint,Vector2.zero);
            }
            for(int i=0;i<4;i++){int n=(i+1)%4;vh.AddTriangle(start+i,start+n,start+4+n);vh.AddTriangle(start+i,start+4+n,start+4+i);}
        }
    }
}
