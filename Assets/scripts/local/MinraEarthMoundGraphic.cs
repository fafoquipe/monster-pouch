using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // One CanvasRenderer; default UI material/white texture. No atlas or lighting pass.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed class MinraEarthMoundGraphic : MaskableGraphic
    {
        public MinraEarthMoundMesh Surface { get; } = new MinraEarthMoundMesh();
        Vector2 axisX, axisY;
        float pixels, width, size, drawnClock = float.NaN;
        int density;

        protected override void Awake() { base.Awake(); raycastTarget = false; }

        public void Present(Vector3 ground, float clock, float worldCell, Vector2 worldX, Vector2 worldY,
            float cellPixels, float visualWidth, float visualSize, int visualDensity, bool paused)
        {
            Surface.Advance(ground, clock, worldCell, paused);
            if (drawnClock == Surface.Clock && axisX == worldX && axisY == worldY &&
                pixels == cellPixels && width == visualWidth && size == visualSize && density == visualDensity) return;
            axisX = worldX; axisY = worldY; pixels = cellPixels;
            width = visualWidth; size = visualSize; density = visualDensity; drawnClock = Surface.Clock;
            SetVerticesDirty();
        }

        public void BeginExit() { Surface.BeginExit(); drawnClock = float.NaN; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear(); Surface.Build(axisX, axisY, pixels, width, size, density);
            for (int i = 0; i < Surface.VertexCount; i++) vh.AddVert(Surface.Vertices[i], Surface.Colors[i], Vector2.zero);
            for (int i = 0; i < Surface.IndexCount; i += 3) vh.AddTriangle(Surface.Indices[i], Surface.Indices[i + 1], Surface.Indices[i + 2]);
        }

        protected override void OnDisable()
        {
            Surface.Clear(); drawnClock = float.NaN;
            base.OnDisable();
        }
    }
}
