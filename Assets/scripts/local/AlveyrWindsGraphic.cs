using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // One untextured UI mesh. Motion uses the transform, so a stationary shield
    // needs no animation textures, material instances or per-frame mesh rebuilds.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class AlveyrWindsGraphic : MaskableGraphic
    {
        static readonly Color Gold = new Color(1, .76f, .12f);
        static readonly Color Pearl = new Color(1, .99f, .89f);
        static readonly Color Sky = new Color(.43f, .87f, 1);
        bool wave;

        internal void AsWave()
        {
            wave = true;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (wave)
            {
                // The larger of Alveyr's two golden halos leads along local +X.
                Halo(mesh, -.14f, .29f);
                Halo(mesh, .13f, .46f);
                return;
            }

            // Keep the middle and the top open for the face and the attack pose.
            for (int side = 0; side < 2; side++)
            {
                float axis = 180 * side;
                Band(mesh, 0, .48f, .46f, axis - 72, axis + 72, .70f,
                    new Color(.18f, .65f, 1, .53f), new Color(.46f, .9f, 1, 0));
                Band(mesh, 0, .49f, .47f, axis - 72, axis + 72, .94f, Sky, Pearl);
                Band(mesh, 0, .45f, .43f, axis - 47, axis + 47, .96f, Gold, Pearl);
            }
        }

        void Halo(VertexHelper mesh, float x, float radius)
        {
            Band(mesh, x, radius * .41f, radius, 0, 360, .60f,
                new Color(.46f, .22f, .04f, .92f), new Color(.23f, .53f, .96f, .8f));
            Band(mesh, x, radius * .39f, radius * .95f, 0, 360, .76f, Gold, Pearl);
            Band(mesh, x, radius * .31f, radius * .76f, 25, 155, .89f, Pearl, Sky);
        }

        void Band(VertexHelper mesh, float x, float rx, float ry, float start, float end,
            float inner, Color outside, Color inside)
        {
            Rect rect = rectTransform.rect;
            int steps = Mathf.CeilToInt((end - start) / 10);
            var center = rect.center + Vector2.right * (x * rect.width);
            for (int i = 0; i <= steps; i++)
            {
                float angle = Mathf.Lerp(start, end, (float)i / steps) * Mathf.Deg2Rad;
                var delta = new Vector2(Mathf.Cos(angle) * rx * rect.width, Mathf.Sin(angle) * ry * rect.height);
                int n = mesh.currentVertCount;
                mesh.AddVert(center + delta, outside, Vector2.zero);
                mesh.AddVert(center + delta * inner, inside, Vector2.zero);
                if (i == 0) continue;
                mesh.AddTriangle(n - 2, n - 1, n);
                mesh.AddTriangle(n, n - 1, n + 1);
            }
        }
    }
}
