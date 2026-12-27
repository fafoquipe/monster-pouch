using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Animate the drawing, leaving the hit rectangle and layout anchors stationary.
    public sealed class RetroButtonMotion : MonoBehaviour, IPointerDownHandler, IPointerUpHandler,
        IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler, ISubmitHandler
    {
        public static readonly Color Cream = new Color(.96f,.91f,.78f);
        public static readonly Color Gold = new Color(.80f,.63f,.32f);
        public static readonly Color Red = new Color(.57f,.25f,.26f);
        Button button;
        RetroButtonFace face;
        Graphic surface;
        RetroButtonInk[] ink;
        bool pressed, hovered, selected, lastAvailable;
        float tapUntil, pressAmount;
        internal bool Smooth { get; private set; }
        internal float Press => pressAmount;
        float offset, velocity, punch;
        internal float Offset => offset;
        internal float Scale => Smooth ? 1f - .022f * Press : 1f + punch * .022f;
        internal bool Available => button != null && button.IsInteractable();
        internal RectTransform Bounds => (RectTransform)transform;

        internal static RetroButtonMotion Bind(RectTransform root, Button button, Graphic surface, bool smooth = true)
        {
            var motion = root.gameObject.AddComponent<RetroButtonMotion>();
            motion.button = button;
            motion.surface = surface;
            motion.Smooth = smooth;
            button.transition = Selectable.Transition.None;
            button.targetGraphic = surface;
            // OnEnable may already have tinted a newly added Button under the
            // map input gate. None stops later transitions but retains that tint.
            // The custom face owns disabled visuals and the hit gate stays intact.
            if (surface != null) surface.CrossFadeColor(Color.white, 0f, true, true);
            return motion;
        }

        public static void Attach(RectTransform root, Button button, Color fill, bool smooth = true)
        {
            var hit = root.GetComponent<Image>();
            if (hit != null) { hit.color = Color.clear; hit.canvasRenderer.cullTransparentMesh = false; }
            for (int i = root.childCount - 1; i >= 0; i--)
            {
                var child = root.GetChild(i);
                if (child.name == "Pixel edge" || child.name == "Pixel shade" || child.name == "Top shine")
                { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            }
            var go = new GameObject("Button face", typeof(RectTransform));
            var rt = (RectTransform)go.transform; rt.SetParent(root, false); rt.SetAsFirstSibling();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
            var face = go.AddComponent<RetroButtonFace>();
            var motion = Bind(root, button, face, smooth);
            motion.face = face;
            face.Owner = motion; face.color = fill; face.raycastTarget = false;
        }
        void Start()
        {
            // Labels and icons may be appended after the button factory returns.
            foreach (var graphic in GetComponentsInChildren<Graphic>(true))
            {
                if (graphic.transform == transform || graphic == surface || !graphic.gameObject.activeSelf) continue;
                if (graphic.GetComponentInParent<RetroButtonMotion>() != this) continue;
                var effect = graphic.GetComponent<RetroButtonInk>();
                if (effect == null) effect = graphic.gameObject.AddComponent<RetroButtonInk>();
                effect.Owner = this;
            }
            ink = GetComponentsInChildren<RetroButtonInk>(true);
        }
        void Update()
        {
            bool available = Available;
            if (!available) { pressed = hovered = selected = false; tapUntil = 0; }
            if (Smooth)
            {
                bool down = pressed || Time.unscaledTime < tapUntil;
                float step = Time.unscaledDeltaTime / (down ? .095f : .16f);
                float next = Mathf.MoveTowards(pressAmount, down ? 1f : 0f, step);
                float lift = (hovered || selected) && available ? .65f : 0f;
                float nextOffset = Mathf.Lerp(lift, -2.7f, Mathf.SmoothStep(0, 1, next));
                if (next == pressAmount && nextOffset == offset && available == lastAvailable) return;
                pressAmount = next; offset = nextOffset; lastAvailable = available;
                Refresh();
                return;
            }
            float target = pressed ? -4f : hovered || selected ? 1f : 0f;
            float dt = Mathf.Min(Time.unscaledDeltaTime, .033f);
            float previous = offset, previousPunch = punch;
            offset = Mathf.SmoothDamp(offset, target, ref velocity, .065f, 200, dt);
            punch = Mathf.MoveTowards(punch, 0, dt * 5);
            if (Mathf.Abs(offset-target)<.005f) offset=target;
            bool stateChanged = face != null && face.Disabled == Available;
            if (previous == offset && previousPunch == punch && !stateChanged) return;
            if (face != null) { face.Disabled = !Available; face.SetVerticesDirty(); }
            if (ink != null) foreach (var effect in ink) if (effect != null) effect.Refresh();
        }
        public void OnPointerDown(PointerEventData e)
        {
            if (!Available || e.button != PointerEventData.InputButton.Left) return;
            pressed = true;
            if (Smooth) tapUntil = Time.unscaledTime + .065f;
        }
        public void OnPointerUp(PointerEventData e) { if (e.button != PointerEventData.InputButton.Left) return; if (pressed && Available && e.eligibleForClick) punch = 1; pressed = false; }
        public void OnPointerEnter(PointerEventData e) { if (e.pointerId < 0) hovered = true; }
        public void OnPointerExit(PointerEventData e) { hovered = false; pressed = false; tapUntil = 0; }
        public void OnSelect(BaseEventData e) { selected = !Smooth || !(e is PointerEventData); }
        public void OnDeselect(BaseEventData e) { selected = false; }
        public void OnSubmit(BaseEventData e) { if (!Available) return; if (Smooth) tapUntil = Time.unscaledTime + .10f; else punch = 1; }
        void Refresh()
        {
            if (surface != null) surface.SetVerticesDirty();
            if (ink != null) foreach (var effect in ink) if (effect != null && effect.Owner == this) effect.Refresh();
        }
        void ResetMotion() { pressed = hovered = selected = false; offset = velocity = punch = pressAmount = tapUntil = 0; Refresh(); }
        void OnDisable() { ResetMotion(); }
        void OnApplicationFocus(bool focused) { if (!focused) ResetMotion(); }
        internal Vector3 TransformPoint(Vector3 point)
        {
            var center = Bounds.rect.center;
            return new Vector3(center.x + (point.x-center.x)*Scale, center.y + (point.y-center.y)*Scale + Offset, point.z);
        }
    }

    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class RetroButtonFace : MaskableGraphic
    {
        internal RetroButtonMotion Owner;
        internal bool Disabled;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); if (Owner == null) return;
            Rect r = rectTransform.rect;
            if (Owner.Smooth)
            {
                LobbyControlFace.Draw(vh, r, color, Color.Lerp(color, new Color32(15, 33, 48, 255), .78f),
                    Color.Lerp(color, Color.white, .47f), Owner);
                return;
            }
            Color fill = Disabled ? Color.Lerp(color, new Color(.25f,.27f,.29f), .7f) : color;
            Draw(vh, new Rect(r.x, r.y-4, r.width, r.height), new Color(.10f,.12f,.14f), false);
            Draw(vh, r, new Color(.17f,.18f,.19f), true);
            Draw(vh, new Rect(r.x+3,r.y+3,r.width-6,r.height-6), fill, true);
            Box(vh, new Rect(r.x+9,r.yMax-6,r.width-18,2), Color.Lerp(fill,RetroButtonMotion.Cream,.28f),true);
        }
        void Draw(VertexHelper vh, Rect r, Color c, bool move)
        {
            float step = Mathf.Min(5, r.height/4);
            Box(vh,new Rect(r.x+step,r.y,r.width-2*step,step),c,move);
            Box(vh,new Rect(r.x,r.y+step,r.width,r.height-2*step),c,move);
            Box(vh,new Rect(r.x+step,r.yMax-step,r.width-2*step,step),c,move);
        }
        void Box(VertexHelper vh,Rect r,Color c,bool move)
        {
            if(r.width<=0||r.height<=0)return;
            int n=vh.currentVertCount;
            Add(new Vector3(r.xMin,r.yMin)); Add(new Vector3(r.xMin,r.yMax));
            Add(new Vector3(r.xMax,r.yMax)); Add(new Vector3(r.xMax,r.yMin));
            vh.AddTriangle(n,n+1,n+2);vh.AddTriangle(n,n+2,n+3);
            void Add(Vector3 p)
            {
                if(move) p=rectTransform.InverseTransformPoint(Owner.transform.TransformPoint(Owner.TransformPoint(Owner.transform.InverseTransformPoint(rectTransform.TransformPoint(p)))));
                vh.AddVert(p,c,Vector2.zero);
            }
        }
    }
    public sealed class RetroButtonInk : BaseMeshEffect
    {
        internal RetroButtonMotion Owner;
        internal void Refresh() { if(graphic!=null)graphic.SetVerticesDirty(); }
        public override void ModifyMesh(VertexHelper vh)
        {
            if(!IsActive()||Owner==null)return;
            var toRoot=Owner.transform.worldToLocalMatrix*transform.localToWorldMatrix;
            var fromRoot=transform.worldToLocalMatrix*Owner.transform.localToWorldMatrix;
            var v=new UIVertex();
            for(int i=0;i<vh.currentVertCount;i++)
            { vh.PopulateUIVertex(ref v,i);v.position=fromRoot.MultiplyPoint3x4(Owner.TransformPoint(toRoot.MultiplyPoint3x4(v.position)));vh.SetUIVertex(v,i); }
        }
    }
}
