using MonsterPouch.Gameplay.Presentation;
using MonsterPouch.Gameplay.Units;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // One reusable graphic per emitted head. No simulation clock or combat event ownership.
    [DisallowMultipleComponent]
    public sealed class AttackSpeedAuraBinding : MonoBehaviour
    {
        [Range(0,2)] public float HaloRadius = .63f;
        [Range(0,3)] public float TailLength = 1.35f;
        [Range(0,1)] public float TailWidth = .32f;
        [Range(0,.5f)] public float Opacity = .23f;
        public AttackSpeedAuraGraphic Graphic { get; private set; }
        public Vector2 Direction { get; private set; } = Vector2.right;
        public Color Tint { get; private set; }
        Image owner;
        bool sampled;
        Vector3 previousWorld;
        float previousProgress;

        public static void Clear(Image image)
        {
            var binding=image!=null?image.GetComponent<AttackSpeedAuraBinding>():null;
            if(binding!=null)binding.ResetAura();
        }

        public static void Sample(Image image,BattleUnit source,Vector3 direction,float progress,
            float opaqueExtent=-1,Color? auraTint=null)
        {
            if(image==null)return;
            // A preview must explicitly supply neutral. Never search the board for a source.
            var existing=image.GetComponent<AttackSpeedAuraBinding>();
            bool released=existing!=null&&existing.sampled;
            // A destroyed emitter can remain referenced by an already released flight.
            if(source==null&&!auraTint.HasValue&&(!released||ReferenceEquals(source,null))){Clear(image);return;}
            var presentation=!released&&source!=null?source.GetComponent<UnitPresentation>():null;
            if(!released&&presentation!=null&&presentation.IsFullyHidden)
            {Clear(image);return;}
            if(!image.isActiveAndEnabled||progress>=1||float.IsNaN(progress)||float.IsInfinity(progress))
            {Clear(image);return;}
            if(opaqueExtent<0)
            {
                ProjectileVisualSizing.TryVisibleRect(null,image.sprite,out var visible);
                if(visible.width<=0||visible.height<=0)visible=new Rect(0,0,1,1);
                var size=image.rectTransform.rect.size;var scale=image.rectTransform.localScale;
                opaqueExtent=Mathf.Max(Mathf.Abs(size.x*scale.x)*visible.width,Mathf.Abs(size.y*scale.y)*visible.height);
            }
            if(opaqueExtent<=.0001f||float.IsNaN(opaqueExtent)||float.IsInfinity(opaqueExtent))
            {Clear(image);return;}
            var binding=existing;
            if(binding==null)binding=image.gameObject.AddComponent<AttackSpeedAuraBinding>();
            binding.Draw(image,auraTint??(released?binding.Tint:presentation!=null?presentation.ContactShadowTint:UnitPresentation.NeutralContactTint),
                direction,progress,opaqueExtent);
        }

        void Draw(Image image,Color tint,Vector3 direction,float progress,float extent)
        {
            owner=image;
            var parent=image.transform.parent;
            if(parent==null){ResetAura();return;}
            var world=image.rectTransform.position;
            // Repeated presentation samples (pause) never advance or recalculate the tangent.
            if(!sampled||progress!=previousProgress)
            {
                var delta=sampled?parent.InverseTransformVector(world-previousWorld):(Vector3)direction;
                if(delta.sqrMagnitude>.000001f)Direction=((Vector2)delta).normalized;
                previousWorld=world;previousProgress=progress;sampled=true;
            }
            if(Graphic==null)
            {
                var go=new GameObject("Attack speed aura",typeof(RectTransform),typeof(CanvasRenderer),typeof(AttackSpeedAuraGraphic));
                Graphic=go.GetComponent<AttackSpeedAuraGraphic>();Graphic.raycastTarget=false;
            }
            var rect=Graphic.rectTransform;
            if(rect.parent!=parent)rect.SetParent(parent,false);
            int ownerIndex=image.transform.GetSiblingIndex(),auraIndex=rect.GetSiblingIndex();
            if(auraIndex!=ownerIndex-1)rect.SetSiblingIndex(ownerIndex-(auraIndex<ownerIndex?1:0));
            rect.anchorMin=rect.anchorMax=new Vector2(.5f,.5f);rect.pivot=new Vector2(.5f,.5f);
            rect.position=world;rect.localRotation=Quaternion.identity;rect.localScale=Vector3.one;
            // Bounding box includes the entire soft tail for normal UI culling/masking.
            rect.sizeDelta=Vector2.one*extent*(2+Mathf.Max(0,TailLength)*2);
            Tint=tint;Graphic.enabled=true;
            Graphic.SetPose(Direction,extent,Mathf.Max(0,HaloRadius),Mathf.Max(0,TailLength),Mathf.Max(0,TailWidth),
                tint,Mathf.Clamp01(Opacity)*image.color.a);
        }
        void LateUpdate()
        {
            if(owner==null||!owner.isActiveAndEnabled)ResetAura();
        }
        void ResetAura(){sampled=false;if(Graphic!=null)Graphic.enabled=false;}
        void OnDisable()=>ResetAura();
        void OnDestroy()
        {
            if(Graphic==null)return;
            // Graphic is a sibling so it can draw behind the owner's Image. Own its lifetime.
            if(Application.isPlaying)Destroy(Graphic.gameObject);else DestroyImmediate(Graphic.gameObject);
        }
    }

    // Pure colored geometry: a feathered oval and short tapered tail, no rectangular panel/texture.
    public sealed class AttackSpeedAuraGraphic : MaskableGraphic
    {
        Vector2 axis=Vector2.right;
        float extent,radius,length,width,opacity;
        Color tint;
        public void SetPose(Vector2 direction,float size,float halo,float tail,float tailWidth,Color color,float alpha)
        {
            if(axis==direction&&extent==size&&radius==halo&&length==tail&&width==tailWidth&&tint==color&&opacity==alpha)return;
            axis=direction;extent=size;radius=halo;length=tail;width=tailWidth;tint=color;opacity=alpha;SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();if(extent<=0||opacity<=0)return;
            var normal=new Vector2(-axis.y,axis.x);
            // Low alpha at the core and zero alpha at the perimeter; soft without a shader.
            const int segments=32;
            var center=Color.Lerp(tint,new Color(.62f,.69f,.78f,1),.30f);center.a=opacity*.72f;
            Add(vh,Vector2.zero,center);
            for(int ring=1;ring<=3;ring++)
            {
                float r=radius*extent*ring/3;
                var c=tint;c.a=opacity*(ring==1?.78f:ring==2?.32f:0);
                for(int i=0;i<segments;i++)
                {
                    float angle=i*Mathf.PI*2/segments;
                    Add(vh,axis*Mathf.Cos(angle)*r+normal*Mathf.Sin(angle)*r*.83f,c);
                }
            }
            for(int i=0;i<segments;i++)vh.AddTriangle(0,1+i,1+(i+1)%segments);
            for(int ring=0;ring<2;ring++)for(int i=0;i<segments;i++)
            {
                int a=1+ring*segments+i,b=1+ring*segments+(i+1)%segments,c=a+segments,d=b+segments;
                vh.AddTriangle(a,c,b);vh.AddTriangle(b,c,d);
            }
            // Three strips cross-fade toward both sides and the far end. No full-alpha quad.
            for(int row=0;row<3;row++)for(int side=0;side<2;side++)
            {
                int start=vh.currentVertCount;float a=row/3f,b=(row+1)/3f;
                float sign=side==0?-1:1;
                TailVertex(vh,axis,normal,a,0,1-a);
                TailVertex(vh,axis,normal,b,0,1-b);
                TailVertex(vh,axis,normal,b,sign,0);
                TailVertex(vh,axis,normal,a,sign,0);
                vh.AddTriangle(start,start+1,start+2);vh.AddTriangle(start,start+2,start+3);
            }
        }
        void TailVertex(VertexHelper vh,Vector2 along,Vector2 normal,float t,float side,float alpha)
        {
            var c=tint;c.a=opacity*.62f*alpha;
            Add(vh,-along*extent*(.18f+t*length)+normal*extent*width*(1-t*.84f)*side,c);
        }
        static void Add(VertexHelper vh,Vector2 position,Color color)
        {var v=UIVertex.simpleVert;v.position=position;v.color=color;v.uv0=Vector2.zero;vh.AddVert(v);}
    }
}
