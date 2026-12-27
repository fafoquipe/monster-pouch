using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // One transparent board mesh for the entire wake. Local +Y is the direction
    // of travel. The crest and three scallops unfold behind the moving actor.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class PombuDragonWakeGraphic : MaskableGraphic
    {
        static readonly Color Ink = new Color32(9, 27, 96, 255);
        static readonly Color Blue = new Color32(37, 68, 232, 255);
        static readonly Color Sea = new Color32(0, 166, 222, 255);
        static readonly Color Ice = new Color32(67, 250, 255, 255);
        static readonly Color Pearl = new Color32(219, 255, 255, 255);
        Vector2 origin, elbow, head, body, travel;
        float cell, radius, alpha, phase, travelDistance, beat, scale;
        bool second;
        Matrix4x4 overlayToBoard;
        public Vector2 Head => head;
        public float Progress => phase;
        public float Opacity => alpha;

        protected override void Awake()
        {
            base.Awake();
            raycastTarget = false;
            maskable = false;
        }

        internal void Sample(RectTransform layer, Vector2 start, Vector2 bend, Vector2 tip, Vector2 torso, Vector2 direction,
            float size, float width, float progress, bool pastBend, float opacity)
        {
            // Keep the authored screen-space width and wing span even on the tapered
            // board. Invert the camera mapping on the local z=0 plane once per sample.
            var camera = canvas.worldCamera;
            var viewport = camera.pixelRect;
            var pixels = Matrix4x4.TRS(viewport.center, Quaternion.identity,
                new Vector3(viewport.width * .5f, viewport.height * .5f, 1));
            var toOverlay = layer.worldToLocalMatrix * pixels * camera.projectionMatrix *
                camera.worldToCameraMatrix * rectTransform.localToWorldMatrix;
            toOverlay.SetRow(2, new Vector4(0, 0, 1, 0));
            var inverse = toOverlay.inverse;
            if (overlayToBoard == inverse && cell > 0 && origin == start && elbow == bend && head == tip && body == torso && second == pastBend &&
                phase == progress && alpha == opacity && size == cell && radius == width * .5f) return;
            overlayToBoard = inverse;
            origin = start; elbow = bend; head = tip; body = torso; phase = progress;
            cell = size; radius = width * .5f; alpha = opacity; second = pastBend;
            travel = direction.sqrMagnitude > .001f ? direction.normalized : (head - origin).normalized;
            travelDistance = second ? (elbow - origin).magnitude + (head - elbow).magnitude : (head - origin).magnitude;
            beat = Mathf.Sin(Mathf.PI * (phase * 2.2f - .32f));
            scale = cell * Mathf.SmoothStep(0, 1, Mathf.Min(phase * 5.8f, travelDistance / cell)) *
                Mathf.SmoothStep(0, 1, opacity * 1.6f) * (1 + .065f * beat);
            SetVerticesDirty();
        }

        int V(VertexHelper m, Vector2 p, Color c, float a)
        {
            int i = m.currentVertCount;
            c.a *= a;
            m.AddVert(overlayToBoard.MultiplyPoint(p), (Color32)c, Vector2.zero);
            return i;
        }
        static void Strip(VertexHelper m, int a, int b, int c, int d)
        {
            m.AddTriangle(a, b, c); m.AddTriangle(c, b, d);
        }
        void Band(VertexHelper m, Vector2 a, Vector2 b, float r0, float r1, Color tint, float start, float end)
        {
            Vector2 delta = b - a;
            if (delta.sqrMagnitude < .0001f) return;
            Vector2 side = new Vector2(delta.y, -delta.x).normalized;
            int innerA = V(m, a - side * r0, tint, 0), innerB = V(m, b - side * r1, tint, 0);
            for (int i = 1; i <= 3; i++)
            {
                float x = i == 1 ? -.57f : i == 2 ? .57f : 1;
                int nextA = V(m, a + side * (r0 * x), tint, i == 3 ? 0 : start);
                int nextB = V(m, b + side * (r1 * x), tint, i == 3 ? 0 : end);
                Strip(m, innerA, innerB, nextA, nextB);
                innerA = nextA; innerB = nextB;
            }
        }
        void Beam(VertexHelper m, Vector2 a, Vector2 b, float u, float v)
        {
            float start = alpha * (.15f + .85f * u), end = alpha * (.15f + .85f * v);
            Band(m, a, b, radius, radius, Blue, start * .38f, end * .38f);
            Band(m, a, b, radius * (.025f + .46f*u), radius * (.025f + .46f*v), Sea, start * .82f, end * .82f);
            Band(m, a, b, radius * (.01f + .22f*u), radius * (.01f + .22f*v), Ice, start * .85f, end * .85f);
            Band(m, a, b, radius * .075f * u, radius * .075f * v, Pearl, start, end);
            Vector2 side = new Vector2(b.y-a.y, a.x-b.x).normalized * radius * .98f;
            for (int i=-1;i<=1;i+=2)
                Band(m,a+side*i,b+side*i,cell*.009f,cell*.016f,Ice,start*.36f,end*.72f);
        }
        Vector2 Wing(Vector2 side, float u, float v)
        {
            // Three curved web panels between the forearm and the swept tips.
            float leading = .3f * Mathf.Sin(u * 3.9f) + u * (.10f + .12f * beat);
            float scallop = Mathf.Sin(Mathf.Repeat(u * 3,1) * Mathf.PI);
            float depth = (1 - u*u*u*u) * (.56f + .25f*u - .19f*scallop);
            // Tuck the roots into the silhouette without shortening the outer tips.
            float span = .055f + 1.065f*u + .15f*v*(1-u);
            return body - travel*(cell*.075f) + scale*(side*span + travel*(leading-v*depth));
        }
        void Rib(VertexHelper m, Vector2 side, float u, float v, float thickness, Color tint)
        {
            Vector2 a = Wing(side,u,0), b = Wing(side,u,v);
            Band(m,a,b,scale*thickness,scale*thickness*.24f,tint,alpha,alpha*.85f);
        }
        void DrawWing(VertexHelper m, int sign)
        {
            Vector2 side = new Vector2(travel.y,-travel.x)*sign;
            int top=-1, inner=-1, mid=-1, low=-1, rim=-1;
            const int steps=30;
            for (int i=0;i<=steps;i++)
            {
                float u=i/(float)steps;
                Vector2 a=Wing(side,u,0), b=Wing(side,u,1);
                float panel=Mathf.Sin(Mathf.PI*Mathf.Repeat(u*3,1));
                int t=V(m,a+travel*(scale*.027f),Ink,alpha);
                int h=V(m,a,Ice,alpha);
                int c=V(m,Vector2.Lerp(a,b,.38f),Color.Lerp(Sea,Ice,.16f+.46f*panel),alpha*.93f);
                int l=V(m,b,Color.Lerp(Blue,Sea,panel*.75f),alpha*.86f);
                int r=V(m,b-travel*(scale*.022f*(1-u)),Ink,alpha*.94f);
                if(i>0)
                {
                    Strip(m,top,t,inner,h); Strip(m,inner,h,mid,c);
                    Strip(m,mid,c,low,l); Strip(m,low,l,rim,r);
                }
                top=t; inner=h; mid=c; low=l; rim=r;
            }
            for(int i=1;i<=2;i++)
            {
                float u=i/3f;
                Rib(m,side,u,1,.039f,Ink);
                Rib(m,side,u,.97f,.022f,Ice);
            }
            for(int i=0;i<12;i++)
            {
                float u=i/12f, v=(i+1)/12f;
                Band(m,Wing(side,u,.07f),Wing(side,v,.07f),scale*(.027f-u*.018f),
                    scale*(.027f-v*.018f),Pearl,alpha*.91f,alpha*.91f);
            }
            Vector2 tip=Wing(side,.88f,.22f);
            Band(m,tip,tip+travel*scale*.16f,scale*.04f,0,Pearl,alpha,alpha);
            Band(m,tip,tip-travel*scale*.16f,scale*.04f,0,Pearl,alpha,alpha);
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if(alpha <= 0 || cell <= 0 || travelDistance < .01f)return;
            if(second)
            {
                float split=(elbow-origin).magnitude/travelDistance;
                Beam(mesh,origin,elbow,0,split); Beam(mesh,elbow,head,split,1);
            }
            else Beam(mesh,origin,head,0,1);
            if(scale>.01f){DrawWing(mesh,-1);DrawWing(mesh,1);}
        }
    }
}
