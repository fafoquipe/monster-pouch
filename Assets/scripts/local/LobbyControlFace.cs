using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class LobbyControlFace : MaskableGraphic
    {
        public Color Fill = new Color32(42, 73, 90, 255);
        public Color Edge = new Color32(21, 37, 53, 255);
        public Color Shine = new Color32(118, 172, 177, 255);
        internal RetroButtonMotion Motion;

        // A fixed foot and a shallow, softly lit top like the match's Ready button.
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            Draw(mesh, rectTransform.rect, Fill * color, Edge * color, Shine * color, Motion);
        }

        internal static void Draw(VertexHelper mesh, Rect rect, Color fill, Color edge, Color shine,
            RetroButtonMotion motion, float radius = 14f)
        {
            if (rect.width < 4f || rect.height < 4f) return;
            float depth = Mathf.Min(4f, rect.height * .06f);
            Round(mesh, rect, radius, edge, edge);
            Rect top = Rect.MinMaxRect(rect.xMin + 1, rect.yMin + depth, rect.xMax - 1, rect.yMax - 1);
            if (motion != null)
            {
                Vector2 center = top.center;
                top.size *= motion.Scale;
                top.center = center + Vector2.up * motion.Offset;
                fill = Color.Lerp(fill, new Color32(33, 115, 125, 255), motion.Press * .24f);
                if (!motion.Available) fill = Color.Lerp(fill, new Color32(83, 93, 100, 255), .66f);
            }
            Color rim = Color.Lerp(fill, shine, .56f);
            Round(mesh, top, radius - 1, Color.Lerp(fill, edge, .22f), rim);
            Rect enamel = Rect.MinMaxRect(top.xMin + 1.3f, top.yMin + 1.3f, top.xMax - 1.3f, top.yMax - 1.8f);
            Round(mesh, enamel, radius - 2.5f, Color.Lerp(fill, edge, .18f), Color.Lerp(fill, shine, .18f));
        }

        // Reuse the same curved profile for plates, skill medallions and pictograms.
        // Each perimeter vertex samples the vertical gradient. The outer fringe softens the silhouette.
        static readonly Vector2[] Arc = QuarterCircle();
        static Vector2[] QuarterCircle()
        {
            var directions = new Vector2[36];
            for (int corner = 0; corner < 4; corner++)
                for (int i = 0; i <= 8; i++)
                {
                    float angle = (180 + corner * 90 + i * 90f / 8) * Mathf.Deg2Rad;
                    directions[corner * 9 + i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                }
            return directions;
        }

        internal static void Round(VertexHelper mesh, Rect r, float radius, Color lower, Color upper)
        {
            if (r.width <= 0 || r.height <= 0) return;
            radius = Mathf.Clamp(radius, 0, Mathf.Min(r.width, r.height) * .5f);
            int center = mesh.currentVertCount;
            mesh.AddVert(r.center, Color.Lerp(lower, upper, .5f), Vector2.zero);
            int stride = radius <= 4f ? 4 : radius <= 9f ? 2 : 1;
            int samples = 8 / stride + 1, perimeter = samples * 4;
            for (int i = 0; i < perimeter; i++)
            {
                int corner = i / samples;
                Vector2 direction = Arc[corner * 9 + (i % samples) * stride];
                var origin = new Vector2(corner == 0 || corner == 3 ? r.xMin + radius : r.xMax - radius,
                    corner < 2 ? r.yMin + radius : r.yMax - radius);
                Vector2 point = origin + direction * radius;
                Color tint = Color.Lerp(lower, upper, (point.y - r.yMin) / r.height);
                mesh.AddVert(point, tint, Vector2.zero);
                tint.a = 0;
                mesh.AddVert(point + direction * .6f, tint, Vector2.zero);
            }
            for (int i = 0; i < perimeter; i++)
            {
                int a = center + 1 + i * 2, b = center + 1 + ((i + 1) % perimeter) * 2;
                mesh.AddTriangle(center, b, a);
                mesh.AddTriangle(a, b, b + 1);
                mesh.AddTriangle(a, b + 1, a + 1);
            }
        }
    }
}
