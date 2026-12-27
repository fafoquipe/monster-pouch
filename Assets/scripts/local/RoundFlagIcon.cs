using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    /// <summary>Result-card pennant. The existing stamp animation owns the slot and the contact time.</summary>
    [AddComponentMenu("Monster Pouch/UI/Round Flag")]
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RoundFlagIcon : Image
    {
        // Layout units used by RenderRoundCard, independent of the sprite resolution.
        public const int PixelWidth = 14;
        public const int PixelHeight = 18;
        [SerializeField] bool won;
        static Sprite pendingFlag, wonFlag;

        public bool Won
        {
            get => won;
            set => SetWon(value);
        }

        public void SetWon(bool value)
        {
            if (won == value) return;
            won = value;
            ApplyFlag();
        }

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
            preserveAspect = true;
            // Load both variants when building the cards, before the stamp hits.
            if (pendingFlag == null) pendingFlag = Resources.Load<Sprite>("MonsterPouch/UI/Lobby/RoundFlagPending");
            if (wonFlag == null) wonFlag = Resources.Load<Sprite>("MonsterPouch/UI/Lobby/RoundFlagWon");
            ApplyFlag();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            base.OnPopulateMesh(mesh);
            if(sprite==null || mesh.currentVertCount!=4 || type!=Type.Simple)return;
            // The two source sprites share an unadorned vertical shaft between
            // 12% and 45% from the foot. Compress only this segment. Keep the
            // original texels and aspect of both the cloth and the round finial.
            UIVertex bl=default,tl=default,tr=default,br=default;
            mesh.PopulateUIVertex(ref bl,0);mesh.PopulateUIVertex(ref tl,1);
            mesh.PopulateUIVertex(ref tr,2);mesh.PopulateUIVertex(ref br,3);
            float height=tl.position.y-bl.position.y;
            if(height<=0)return;
            mesh.Clear();
            AppendRow(mesh,bl,tl,br,tr,0,.10f);
            AppendRow(mesh,bl,tl,br,tr,.12f,.22f);
            AppendRow(mesh,bl,tl,br,tr,.45f,.35f);
            AppendRow(mesh,bl,tl,br,tr,1,.90f);
        }

        static void AppendRow(VertexHelper mesh,UIVertex left,UIVertex topLeft,UIVertex right,UIVertex topRight,
            float source,float target)
        {
            left.position=Vector3.Lerp(left.position,topLeft.position,target);
            right.position=Vector3.Lerp(right.position,topRight.position,target);
            left.uv0=Vector4.Lerp(left.uv0,topLeft.uv0,source);
            right.uv0=Vector4.Lerp(right.uv0,topRight.uv0,source);
            int i=mesh.currentVertCount;
            mesh.AddVert(left);mesh.AddVert(right);
            if(i==0)return;
            mesh.AddTriangle(i-2,i,i+1);mesh.AddTriangle(i+1,i-1,i-2);
        }

        void ApplyFlag()
        {
            sprite = won ? wonFlag : pendingFlag;
            enabled = sprite != null;
        }
    }
}
