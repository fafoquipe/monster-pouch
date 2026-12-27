using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // One canonical painting per identity, moved by the four opening guides.
    // Teeth, stitching and patterns never crossfade or switch drawings.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class CasePouchGraphic : MaskableGraphic
    {
        Sprite artwork;
        Texture2D poses;
        float opened;
        Vector2[] canonicalUV, registeredPositions;
        const int VertexCount=CasePouchMorphGuides.Columns*CasePouchMorphGuides.Rows;
        public Sprite Artwork => artwork;
        public float OpenAmount => opened;
        public int PoseIndex => Mathf.Clamp(Mathf.FloorToInt(opened*3+.0001f),0,3);
        public float PoseFraction => opened>=1?0:Mathf.Clamp01(opened*3-PoseIndex);
        public bool HasAuthoredPoses => poses != null;
        public bool HasContinuousMaterial => material!=null && material.shader!=null && material.shader.name=="MonsterPouch/Case Pouch Morph UI";
        public override Texture mainTexture => poses != null ? poses :
            artwork != null ? artwork.texture : Texture2D.whiteTexture;

        public void Configure(Sprite sprite)
        {
            artwork=sprite;poses=CasePouchPoseLibrary.Load(sprite);opened=0;
            // A Resources material is shared by every pouch and included in Android.
            // Progress lives in vertex data, so stencil material copies need no mutation.
            material=poses!=null?Resources.Load<Material>("MonsterPouch/PouchOpening/CasePouchMorph"):null;
            if(poses!=null)CacheGuides();
            EnableChannels();raycastTarget=false;SetAllDirty();
        }
        void CacheGuides()
        {
            // Allocated once per Graphic, reused on Configure; no per-frame
            // landmark searches, material clones or texture reads.
            if(canonicalUV==null){canonicalUV=new Vector2[VertexCount];registeredPositions=new Vector2[VertexCount*4];}
            var uv=CasePouchPoseLibrary.UV(CasePouchMorphGuides.CanonicalPose,poses);
            for(int pose=0;pose<4;pose++)
            {
                var offset=CasePouchPoseRegistration.Offset(artwork.name,pose);
                for(int row=0;row<CasePouchMorphGuides.Rows;row++)for(int column=0;column<CasePouchMorphGuides.Columns;column++)
                {
                    int index=row*CasePouchMorphGuides.Columns+column;
                    var point=CasePouchMorphGuides.Point(artwork.name,pose,column,row);
                    registeredPositions[pose*VertexCount+index]=new Vector2(point.x+offset.x,1-point.y+offset.y);
                    if(pose==CasePouchMorphGuides.CanonicalPose)canonicalUV[index]=UV(uv,point);
                }
            }
        }
        void EnableChannels()
        {
            if(canvas!=null)canvas.additionalShaderChannels|=AdditionalCanvasShaderChannels.TexCoord1;
        }
        protected override void OnCanvasHierarchyChanged(){base.OnCanvasHierarchyChanged();EnableChannels();}
        protected override void OnEnable(){base.OnEnable();EnableChannels();}
        public void Pose(float amount,float rebound)
        {
            float value=float.IsNaN(amount)?0:Mathf.Clamp01(amount);
            if(Mathf.Approximately(opened,value))return;
            opened=value;SetVerticesDirty();
        }
        static Vector2 UV(Rect bounds,Vector2 topLeft)=>new Vector2(
            Mathf.Lerp(bounds.xMin,bounds.xMax,topLeft.x),Mathf.Lerp(bounds.yMax,bounds.yMin,topLeft.y));
        void Vertex(VertexHelper mesh,Vector2 point,Vector2 source,Vector4 mouth)
        {
            var vertex=UIVertex.simpleVert;vertex.position=point;vertex.color=color;
            vertex.uv0=new Vector4(source.x,source.y,0,0);
            vertex.uv1=mouth;mesh.AddVert(vertex);
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();if(artwork==null)return;
            Rect bounds=rectTransform.rect;
            float aspect=poses!=null?1:artwork.rect.width/artwork.rect.height;
            float width=Mathf.Min(bounds.width,bounds.height*aspect),height=width/aspect;
            Vector2 origin=bounds.center-new Vector2(width,height)*.5f;
            if(poses==null)
            {
                var uv=artwork.textureRect;uv.x/=artwork.texture.width;uv.width/=artwork.texture.width;
                uv.y/=artwork.texture.height;uv.height/=artwork.texture.height;
                Vertex(mesh,origin,new Vector2(uv.xMin,uv.yMin),Vector4.zero);
                Vertex(mesh,origin+new Vector2(0,height),new Vector2(uv.xMin,uv.yMax),Vector4.zero);
                Vertex(mesh,origin+new Vector2(width,height),new Vector2(uv.xMax,uv.yMax),Vector4.zero);
                Vertex(mesh,origin+new Vector2(width,0),new Vector2(uv.xMax,uv.yMin),Vector4.zero);
                mesh.AddTriangle(0,1,2);mesh.AddTriangle(0,2,3);return;
            }
            int first=PoseIndex,last=Mathf.Min(first+1,3);float blend=PoseFraction;
            float light=Mathf.SmoothStep(0,1,Mathf.Clamp01(opened*3-2));
            const int columns=CasePouchMorphGuides.Columns,rows=CasePouchMorphGuides.Rows;
            // Identical topology and UVs at endpoints and intermediate frames:
            // no endpoint quad replacement, second painting or hard cut.
            for(int row=0;row<rows;row++)for(int column=0;column<columns;column++)
            {
                int index=row*columns+column;
                var point=Vector2.Lerp(registeredPositions[first*VertexCount+index],registeredPositions[last*VertexCount+index],blend);
                var uv=canonicalUV[index];
                Vertex(mesh,origin+new Vector2(point.x*width,point.y*height),uv,
                    new Vector4(uv.x*2,CasePouchMorphGuides.MouthCoordinate(row),light,0));
            }
            for(int row=0;row<rows-1;row++)for(int column=0;column<columns-1;column++)
            {
                int i=row*columns+column;
                mesh.AddTriangle(i,i+columns,i+1);mesh.AddTriangle(i+1,i+columns,i+columns+1);
            }
        }
    }
}
