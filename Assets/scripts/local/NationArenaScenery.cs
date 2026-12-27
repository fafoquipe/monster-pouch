using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Presentation;
using UnityEngine;

namespace MonsterPouch.Local
{
    // Cosmetic only. All cells use the active arena's existing mapper and camera framing.
    public sealed class NationArenaScenery : MonoBehaviour
    {
        CardTableArena arena;
        Camera view;
        NationBoardArtwork artwork;
        GameObject drawingRoot, floorObject;
        Mesh floorMesh, cellMesh;
        Material piecesMaterial;
        readonly List<Sprite> pieceSprites = new List<Sprite>();
        readonly List<Mesh> paintedCanvasMeshes = new List<Mesh>();
        Color[] coolCellColors, hotCellColors, workingCellColors;
        float lastCellHeat;
        Sprite solid;
        readonly Dictionary<Texture, Material> materials = new Dictionary<Texture, Material>();
        float lastAspect, lastDisplayAspect;
        Rect lastViewport;
        public bool IsVisible => drawingRoot != null && drawingRoot.activeSelf;
        public Rect TilePortraitBounds { get; private set; }
        public Rect FramePortraitBounds { get; private set; }
        public NationBoardArtwork Artwork => artwork;
        public SpriteRenderer EnvironmentRenderer { get; private set; }
        public Renderer RegisteredFrameRenderer { get; private set; }
        public int TileCount { get; private set; }
        public bool UsesContinuousArtwork => artwork != null && artwork.CombatPanorama != null;
        public Sprite ActiveCombatArtwork { get; private set; }
        public bool UsesPortraitArtwork => artwork != null && artwork.CombatPortrait != null && lastDisplayAspect < 1 && ActiveCombatArtwork == artwork.CombatPortrait;
        public bool UsesPaintedGrid => artwork != null && (artwork.RegisterPaintedCanvas || artwork.PaintedGrid != null && artwork.PaintedGrid.Length > 0);
        bool HasSeparateEnvironment => UsesPaintedGrid && artwork.EnvironmentPlate != null &&
            artwork.RegisteredFrame != null && (artwork.RegisterPaintedCanvas || artwork.FrameSourceRect.width > 0 && artwork.FrameSourceRect.height > 0);

        public void Configure(CardTableArena owner, Camera camera, NationBoardArtwork data)
        {
            if (owner == null || camera == null || data == null) throw new ArgumentNullException("Nation scenery requires an existing arena, camera and artwork.");
            var grid = owner.BoardPortraitBounds;
            var frame = owner.FramePortraitBounds;
            if (!owner.IsApplied || grid.width <= 0 || grid.height <= 0 ||
                frame.xMin >= grid.xMin || frame.yMin >= grid.yMin || frame.xMax <= grid.xMax || frame.yMax <= grid.yMax)
                throw new InvalidOperationException("Apply the shared arena layout before configuring nation scenery.");
            if (data.CombatPanorama == null && (data.FloorTexture == null || data.TileTexture == null || data.HorizontalFrame == null || data.VerticalFrame == null))
                throw new InvalidOperationException("Nation combat artwork is incomplete: " + data.NationId);
            if (data.CombatPanorama != null && (data.PlayableArea.width <= 0 || data.PlayableArea.height <= 0 ||
                data.PlayableArea.xMin < 0 || data.PlayableArea.yMin < 0 || data.PlayableArea.xMax > 1 || data.PlayableArea.yMax > 1))
                throw new InvalidOperationException("Nation panorama courtyard is outside its image: " + data.NationId);
            if (data.CombatPortrait != null && (data.PortraitPlayableArea.width <= 0 || data.PortraitPlayableArea.height <= 0 ||
                data.PortraitPlayableArea.xMin < 0 || data.PortraitPlayableArea.yMin < 0 || data.PortraitPlayableArea.xMax > 1 || data.PortraitPlayableArea.yMax > 1))
                throw new InvalidOperationException("Nation portrait courtyard is outside its image: " + data.NationId);
            ValidatePaintedCanvas(data);
            ValidatePaintedGrid(data);
            ValidateArtworkPieces(data);
            if (arena == owner && view == camera && artwork == data && drawingRoot != null &&
                TilePortraitBounds == grid && FramePortraitBounds == frame) return;
            bool visible = IsVisible;
            Clear();
            arena = owner; view = camera; artwork = data;
            TilePortraitBounds = grid; FramePortraitBounds = frame;
            drawingRoot = new GameObject(data.DisplayName + " combat scenery");
            drawingRoot.transform.SetParent(transform, false);
            drawingRoot.SetActive(false);
            solid = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), new Vector2(.5f, .5f), 100);
            BuildFloor();
            BuildAmbientSeams();
            if (data.CombatPanorama != null)
            {
                // Panoramic monitors beyond the authored 16:9 reveal this quiet atmosphere;
                // never enlarge the scene or move the board to fill an arbitrary display.
                Draw("Nation outer atmosphere", solid, new Rect(-4500, -2200, 9540, 5360), data.FloorTint, 15).gameObject.layer = BoardVisualProjection.EnvironmentLayer;
                if (HasSeparateEnvironment) BuildEnvironmentPlate();
                BuildArtworkPieces();
                BuildCellOverlays();
                drawingRoot.SetActive(visible);
                return;
            }
            ShadowOutsideBoard(new Rect(frame.x + 5, frame.y + 7, frame.width, frame.height), .23f, 8);
            Draw("Nation top rail", data.HorizontalFrame, Rect.MinMaxRect(frame.xMin, frame.yMin, frame.xMax, grid.yMin), data.FrameTint, 12);
            Draw("Nation bottom rail", data.HorizontalFrame, Rect.MinMaxRect(frame.xMin, grid.yMax, frame.xMax, frame.yMax), data.FrameTint, 12);
            Draw("Nation left rail", data.VerticalFrame, Rect.MinMaxRect(frame.xMin, grid.yMin, grid.xMin, grid.yMax), data.FrameTint, 12);
            Draw("Nation right rail", data.VerticalFrame, Rect.MinMaxRect(grid.xMax, grid.yMin, frame.xMax, grid.yMax), data.FrameTint, 12);
            Draw("Nation board backing", solid, grid, data.Dark, 17);
            for (int row = 0; row < BoardManager.Height; row++)
                for (int column = 0; column < BoardManager.Width; column++)
                {
                    Rect cell = new Rect(grid.x + column * grid.width / BoardManager.Width, grid.y + row * grid.height / BoardManager.Height,
                        grid.width / BoardManager.Width, grid.height / BoardManager.Height);
                    Draw("Nation tile " + column + " " + row, data.TileTexture, cell, (row + column) % 2 == 0 ? data.Light : data.Dark, 18);
                    TileCount++;
                }
            if (data.Backdrop != null)
            {
                float width = Mathf.Max(16, data.BackdropWidth);
                float height = width * data.Backdrop.rect.height / data.Backdrop.rect.width;
                Rect rect = new Rect(frame.center.x - width * .5f, frame.yMin - height, width, height);
                ShadowOutsideBoard(new Rect(rect.x + 4, rect.yMax - 5, rect.width, 12), .20f, 3);
                Draw("Nation backdrop", data.Backdrop, rect, Color.white, 5);
            }
            if (data.FlowerCluster != null)
            {
                float width = Mathf.Max(8, data.FlowerWidth), height = width * data.FlowerCluster.rect.height / data.FlowerCluster.rect.width;
                var a = new Rect(frame.xMin - width - 8, frame.yMin - height * .3f, width, height);
                var b = new Rect(frame.xMax + 8, frame.yMax - height, width, height);
                ShadowOutsideBoard(new Rect(a.x + 3, a.yMax - 3, width, 8), .18f, 3);
                ShadowOutsideBoard(new Rect(b.x + 3, b.yMax - 3, width, 8), .18f, 3);
                Draw("Nation left decoration", data.FlowerCluster, a, Color.white, 5);
                Draw("Nation right decoration", data.FlowerCluster, b, Color.white, 5);
            }
            BuildArtworkPieces();
            drawingRoot.SetActive(visible);
        }

        public void SetVisible(bool visible)
        {
            if (!visible) SetFrenzyHeat(0);
            if (drawingRoot != null) drawingRoot.SetActive(visible);
        }

        // Only the opaque playable-cell mesh changes colour. Sprites, the frame and HUD
        // keep their own materials. Cache arrays so this does not allocate every frame.
        public void SetFrenzyHeat(float intensity)
        {
            if (cellMesh == null || coolCellColors == null || hotCellColors == null) return;
            intensity = IsVisible && artwork != null && artwork.NationId == "volkanar" ? Mathf.Clamp01(intensity) : 0;
            if (lastCellHeat == intensity) return;
            lastCellHeat = intensity;
            if (intensity <= 0) { cellMesh.colors = coolCellColors; return; }
            for (int i = 0; i < workingCellColors.Length; i++)
                workingCellColors[i] = Color.Lerp(coolCellColors[i], hotCellColors[i], intensity);
            cellMesh.colors = workingCellColors;
        }

        void BuildAmbientSeams()
        {
            if (artwork.NationId != "volkanar") return;
            var item = new GameObject("Volkanar dormant seams", typeof(RectTransform), typeof(Canvas), typeof(FrenzyFieldGraphic));
            item.transform.SetParent(drawingRoot.transform, false);
            var canvas = item.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = view;
            canvas.sortingOrder = 20;
            var seams = item.GetComponent<FrenzyFieldGraphic>();
            seams.raycastTarget = false;
            seams.PresentAmbient(arena.BoardWorldBounds);
        }

        static void ValidateArtworkPieces(NationBoardArtwork data)
        {
            if (data.ArtworkPieces == null) return;
            foreach (var piece in data.ArtworkPieces)
            {
                if (piece == null || piece.Texture == null) continue;
                Rect r = piece.BoardRect;
                if (!Finite(r.x) || !Finite(r.y) || !Finite(r.width) || !Finite(r.height) || r.width <= 0 || r.height <= 0)
                    throw new InvalidOperationException("Artwork piece requires a finite positive board rectangle: " + data.NationId + "/" + piece.Name);
            }
        }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        void BuildArtworkPieces()
        {
            if (artwork.ArtworkPieces == null || artwork.ArtworkPieces.Length == 0) return;
            var shader = Resources.Load<Shader>("MonsterPouch/BoardArtworkPiece");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("The independent artwork piece shader is missing or unsupported.");
            EnsurePiecesMaterial();
            Transform behindFrame = CreatePieceGroup("Nation artwork pieces", 17);
            Transform aboveFrame = null;
            Rect board = arena.BoardWorldBounds;
            for (int index = 0; index < artwork.ArtworkPieces.Length; index++)
            {
                var piece = artwork.ArtworkPieces[index];
                if (piece == null || piece.Texture == null) continue;
                if (piece.AboveFrame && aboveFrame == null)
                    aboveFrame = CreatePieceGroup("Nation artwork above frame", 20);
                Transform parent = piece.AboveFrame ? aboveFrame : behindFrame;
                var texture = piece.Texture;
                if (artwork.RegisterPaintedCanvas && piece.UsePaintedCanvas)
                {
                    DrawPaintedCanvas(piece.Name, texture, piece.CanvasSourceRect, piece.BoardRect, parent, index);
                    continue;
                }
                var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect);
                sprite.name = piece.Name;
                pieceSprites.Add(sprite);
                var item = new GameObject(string.IsNullOrEmpty(piece.Name) ? "Artwork piece " + index : piece.Name, typeof(SpriteRenderer));
                item.layer = BoardVisualProjection.EnvironmentLayer;
                item.transform.SetParent(parent, false);
                Rect r = piece.BoardRect;
                item.transform.position = new Vector3(board.xMin + r.center.x * board.width, board.yMin + r.center.y * board.height, 0);
                item.transform.localScale = new Vector3(r.width * board.width / sprite.bounds.size.x / parent.lossyScale.x,
                    r.height * board.height / sprite.bounds.size.y / parent.lossyScale.y, 1);
                var renderer = item.GetComponent<SpriteRenderer>();
                renderer.sprite = sprite;
                renderer.sharedMaterial = piecesMaterial;
                renderer.sortingOrder = index;
                // GPU projection can reveal a cutout beyond the CPU's unwarped frustum.
                // Expand only culling bounds; its visible geometry/scale stays exact.
                renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * 100000);
            }
        }

        void EnsurePiecesMaterial()
        {
            if (piecesMaterial != null) return;
            var shader = Resources.Load<Shader>("MonsterPouch/BoardArtworkPiece");
            if (shader == null || !shader.isSupported)
                throw new InvalidOperationException("The independent artwork piece shader is missing or unsupported.");
            piecesMaterial = new Material(shader) { name = "Nation independent artwork pieces", hideFlags = HideFlags.DontSave };
            piecesMaterial.SetMatrix("_SceneryGroundWarp", Matrix4x4.identity);
        }

        void DrawPaintedCanvas(string name, Texture texture, Rect source, Rect placement, Transform parent, int order)
        {
            EnsurePiecesMaterial();
            var item = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            item.layer = BoardVisualProjection.EnvironmentLayer;
            item.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name + " registered canvas", hideFlags = HideFlags.DontSave };
            FillPaintedCanvasMesh(mesh, item.transform, source, placement);
            paintedCanvasMeshes.Add(mesh);
            item.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = item.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = piecesMaterial;
            var properties = new MaterialPropertyBlock();
            properties.SetTexture("_MainTex", texture);
            renderer.SetPropertyBlock(properties);
            renderer.sortingOrder = order;
            renderer.localBounds = new Bounds(Vector3.zero, Vector3.one * 100000);
        }

        void FillPaintedCanvasMesh(Mesh mesh, Transform owner, Rect source, Rect placement, Vector2[] sourceQuad = null)
        {
            // A homography requires projective UVs. The existing shader accepts float2 UVs;
            // sample its inverse on a small regular source lattice instead of adding a shader
            // or baking/re-encoding the PNG. All layers use the exact same shared mapping.
            const int columns = 32, rows = 64;
            int stride = columns + 1;
            var vertices = new Vector3[stride * (rows + 1)];
            var uv = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            var indices = new int[columns * rows * 6];
            Matrix4x4 inverse = PaintedCanvasToBoard(sourceQuad ?? artwork.PaintedBoardQuad);
            Rect board = arena.BoardWorldBounds;
            // Geometry is built synchronously: this transform cannot change in
            // the vertex loop. Cross into Transform once for the whole layer.
            Matrix4x4 worldToLocal = owner.worldToLocalMatrix;
            for (int row = 0; row <= rows; row++)
                for (int column = 0; column <= columns; column++)
                {
                    float u = column / (float)columns, v = row / (float)rows;
                    var pixel = new Vector3(source.x + u * source.width, source.y + v * source.height, 0);
                    var mapped = inverse.MultiplyPoint(pixel);
                    float x = placement.x + mapped.x * placement.width;
                    float topDownY = 1 - placement.y - (1 - mapped.y) * placement.height;
                    int i = row * stride + column;
                    vertices[i] = worldToLocal.MultiplyPoint3x4(new Vector3(board.xMin + x * board.width,
                        board.yMax - topDownY * board.height, 0));
                    uv[i] = new Vector2(u, 1 - v); colors[i] = Color.white;
                }
            int next = 0;
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    int a = row * stride + column, b = a + 1, c = a + stride, d = c + 1;
                    indices[next++] = a; indices[next++] = c; indices[next++] = d;
                    indices[next++] = a; indices[next++] = d; indices[next++] = b;
                }
            mesh.Clear(); mesh.vertices = vertices; mesh.uv = uv; mesh.colors = colors;
            mesh.triangles = indices; mesh.RecalculateBounds();
        }

        // Pure registration contract: source TOP LEFT coordinates -> normalized board TOP LEFT.
        // The live camera's existing forward warp applies exactly once after this mapping.
        public static Matrix4x4 PaintedCanvasToBoard(Vector2[] quad)
        {
            if (quad == null || quad.Length != 4) throw new ArgumentException("Require TL, TR, BR, BL source anchors.");
            Vector2 a = quad[0], b = quad[1], c = quad[2], d = quad[3];
            float dx1 = b.x - c.x, dx2 = d.x - c.x, dx3 = a.x - b.x + c.x - d.x;
            float dy1 = b.y - c.y, dy2 = d.y - c.y, dy3 = a.y - b.y + c.y - d.y;
            float denominator = dx1 * dy2 - dx2 * dy1;
            if (Mathf.Abs(denominator) < .000001f) throw new ArgumentException("Degenerate painted canvas anchors.");
            float g = (dx3 * dy2 - dx2 * dy3) / denominator;
            float h = (dx1 * dy3 - dx3 * dy1) / denominator;
            var matrix = Matrix4x4.identity;
            matrix.m00 = b.x - a.x + g * b.x; matrix.m01 = d.x - a.x + h * d.x; matrix.m03 = a.x;
            matrix.m10 = b.y - a.y + g * b.y; matrix.m11 = d.y - a.y + h * d.y; matrix.m13 = a.y;
            matrix.m30 = g; matrix.m31 = h;
            if (Mathf.Abs(matrix.determinant) < .000001f) throw new ArgumentException("Singular painted canvas anchors.");
            return matrix.inverse;
        }

        static void ValidatePaintedCanvas(NationBoardArtwork data)
        {
            if (!data.RegisterPaintedCanvas) return;
            if (data.PaintedCanvasGround == null || data.EnvironmentPlate == null || data.RegisteredFrame == null ||
                data.CombatPanorama == null || data.CombatPortrait != null && data.CombatPortrait != data.CombatPanorama ||
                !data.FrameMasksPlayablePath || data.GroundPattern != null || data.GroundDecorations != null || data.GroundFissures != null)
                throw new InvalidOperationException("Painted canvas requires one ground, transparent full-canvas frame, one panorama token, and no legacy ground decorations.");
            ValidateCanvasQuad(data.PaintedBoardQuad);
            if (data.FramePaintedBoardQuad != null && data.FramePaintedBoardQuad.Length == 4)
                ValidateCanvasQuad(data.FramePaintedBoardQuad);
            if (data.ArtworkPieces == null) return;
            foreach (var piece in data.ArtworkPieces)
            {
                if (piece == null || piece.Texture == null) continue;
                if (!piece.UsePaintedCanvas) throw new InvalidOperationException("Every new canvas layer must opt into its shared source registration.");
                Rect r = piece.CanvasSourceRect;
                if (!Finite(r.x) || !Finite(r.y) || !Finite(r.width) || !Finite(r.height) || r.width <= 0 || r.height <= 0 ||
                    r.xMin < 0 || r.yMin < 0 || r.xMax > 1 || r.yMax > 1)
                    throw new InvalidOperationException("Invalid original canvas crop for " + piece.Name);
            }
        }

        static void ValidateCanvasQuad(Vector2[] quad)
        {
            var inverse = PaintedCanvasToBoard(quad);
            for (int i = 0; i < 4; i++)
            {
                var point = quad[i];
                if (!Finite(point.x) || !Finite(point.y) || point.x <= 0 || point.x >= 1 || point.y <= 0 || point.y >= 1)
                    throw new InvalidOperationException("Painted canvas anchor outside source.");
                Vector2 ab = quad[(i + 1) % 4] - point, bc = quad[(i + 2) % 4] - quad[(i + 1) % 4];
                if (ab.x * bc.y - ab.y * bc.x <= .000001f) throw new InvalidOperationException("Painted canvas anchors must be convex TL, TR, BR, BL.");
            }
            // Reject a projective pole anywhere in the full source canvas.
            float sign = 0;
            foreach (var point in new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up })
            {
                float w = inverse.m30 * point.x + inverse.m31 * point.y + inverse.m33;
                if (!Finite(w) || Mathf.Abs(w) < .0001f || sign != 0 && Mathf.Sign(w) != sign)
                    throw new InvalidOperationException("Painted canvas mapping crosses a projective pole.");
                sign = Mathf.Sign(w);
            }
        }

        Transform CreatePieceGroup(string name, int order)
        {
            var group = new GameObject(name, typeof(UnityEngine.Rendering.SortingGroup));
            group.layer = BoardVisualProjection.EnvironmentLayer;
            group.transform.SetParent(drawingRoot.transform, false);
            group.GetComponent<UnityEngine.Rendering.SortingGroup>().sortingOrder = order;
            return group.transform;
        }

        void BuildEnvironmentPlate()
        {
            var sprite = artwork.EnvironmentPlate;
            var layer = new GameObject("Painted arena panorama", typeof(SpriteRenderer));
            layer.layer = BoardVisualProjection.EnvironmentLayer;
            layer.transform.SetParent(drawingRoot.transform, false);
            var renderer = layer.GetComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            EnvironmentRenderer = renderer;
            renderer.sharedMaterial = Resources.Load<Material>("MonsterPouch/UnitSpriteMaterial");
            renderer.sortingOrder = 16;
            if (artwork.RegisterPaintedCanvas)
            {
                // Keep this sprite as the existing portrait/camera registration token only.
                // All visible ground pixels follow the same board-anchored geometry as the pieces.
                renderer.forceRenderingOff = true;
                DrawPaintedCanvas("Nation registered painted ground", artwork.PaintedCanvasGround,
                    new Rect(0, 0, 1, 1), new Rect(-.025f, 0, 1.05f, 1), drawingRoot.transform, 16);
            }
            if (!artwork.RegisterPaintedCanvas && artwork.GroundPattern != null && artwork.GroundDecorations != null)
            {
                // Both floor and decoration use one board-anchored ground-plane projection.
                var bounds = arena.BoardWorldBounds;
                var pattern = artwork.GroundPattern;
                float boardWidths = artwork.GroundPatternBoardWidths;
                if (float.IsNaN(boardWidths) || float.IsInfinity(boardWidths) || boardWidths <= 0) boardWidths = .75f;
                boardWidths = Mathf.Clamp(boardWidths, .125f, 8);
                Vector2 phase = artwork.GroundPatternPhase;
                if (float.IsNaN(phase.x) || float.IsInfinity(phase.x)) phase.x = .15f;
                if (float.IsNaN(phase.y) || float.IsInfinity(phase.y)) phase.y = .46f;
                phase.x = Mathf.Repeat(phase.x, 1); phase.y = Mathf.Repeat(phase.y, 1);
                float frequencyX = 1f / (Mathf.Max(.001f, bounds.width) * boardWidths);
                float frequencyY = frequencyX * pattern.width / pattern.height;
                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                properties.SetTexture("_BoardGroundTex", pattern);
                properties.SetTexture("_BoardDecorTex", artwork.GroundDecorations);
                if (artwork.GroundFissures != null) properties.SetTexture("_BoardFissureTex", artwork.GroundFissures);
                properties.SetVector("_BoardGroundUV", new Vector4(frequencyX, frequencyY,
                    phase.x - bounds.center.x * frequencyX, phase.y - bounds.center.y * frequencyY));
                renderer.SetPropertyBlock(properties);
            }
            // A portrait plate shows the complete painting in the safe gameplay area.
            // Legacy panoramas retain the original crop of their middle 55 percent.
            float pictureAspect = sprite.rect.width / sprite.rect.height;
            float heightScale = pictureAspect < 1 ? Mathf.Min(1, (9f / 16f) / pictureAspect) : 1f / .55f;
            float worldHeight = Unit * CardTableArena.PortraitHeight * heightScale;
            float scale = worldHeight / sprite.bounds.size.y;
            layer.transform.localScale = new Vector3(scale / drawingRoot.transform.lossyScale.x,
                scale / drawingRoot.transform.lossyScale.y, 1);
            layer.transform.position = Point(new Vector2(CardTableArena.PortraitWidth, CardTableArena.PortraitHeight) * .5f)
                - layer.transform.TransformVector(sprite.bounds.center);
        }
        void LateUpdate()
        {
            if (piecesMaterial != null && view != null)
            {
                var projection = view.GetComponent<BoardVisualProjection>();
                piecesMaterial.SetMatrix("_SceneryGroundWarp", projection != null
                    ? projection.SceneryGroundWarp : Matrix4x4.identity);
            }
            if (drawingRoot != null && view != null &&
                (!Mathf.Approximately(lastAspect, view.aspect) || !Mathf.Approximately(lastDisplayAspect, DisplayAspect) || lastViewport != view.rect)) BuildFloor();
        }

        void BuildFloor()
        {
            lastViewport = view.rect;
            if (artwork.CombatPanorama != null) { BuildPanorama(); return; }
            if (floorObject == null)
            {
                floorObject = new GameObject("Nation repeating floor", typeof(MeshFilter), typeof(MeshRenderer));
                floorObject.transform.SetParent(drawingRoot.transform, false);
                floorMesh = new Mesh { name = "Nation atlas-safe repeating floor" };
                floorObject.GetComponent<MeshFilter>().sharedMesh = floorMesh;
                var renderer = floorObject.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = MaterialFor(artwork.FloorTexture.texture); renderer.sortingOrder = 2;
            }
            lastAspect = view.aspect;
            lastDisplayAspect = DisplayAspect;
            float width = Mathf.Max(16, artwork.FloorTileWidth);
            float height = width * artwork.FloorTexture.rect.height / artwork.FloorTexture.rect.width;
            float visibleWidth = Mathf.Max(CardTableArena.PortraitWidth, CardTableArena.PortraitHeight * Mathf.Max(.1f, view.aspect));
            float minX = Mathf.Floor((270 - visibleWidth * .5f - width) / width) * width;
            float maxX = 270 + visibleWidth * .5f + width;
            const float minY = -160, maxY = CardTableArena.PortraitHeight + 160;
            var vertices = new List<Vector3>(); var uv = new List<Vector2>(); var indices = new List<int>(); var colors = new List<Color>();
            Rect source = artwork.FloorTexture.textureRect;
            float tw = artwork.FloorTexture.texture.width, th = artwork.FloorTexture.texture.height;
            Vector2 lower = new Vector2((source.xMin + .5f) / tw, (source.yMin + .5f) / th);
            Vector2 upper = new Vector2((source.xMax - .5f) / tw, (source.yMax - .5f) / th);
            for (float y = minY; y < maxY; y += height)
                for (float x = minX; x < maxX; x += width)
                {
                    int start = vertices.Count;
                    vertices.Add(floorObject.transform.InverseTransformPoint(Point(new Vector2(x, y + height))));
                    vertices.Add(floorObject.transform.InverseTransformPoint(Point(new Vector2(x + width, y + height))));
                    vertices.Add(floorObject.transform.InverseTransformPoint(Point(new Vector2(x + width, y))));
                    vertices.Add(floorObject.transform.InverseTransformPoint(Point(new Vector2(x, y))));
                    uv.Add(lower); uv.Add(new Vector2(upper.x, lower.y)); uv.Add(upper); uv.Add(new Vector2(lower.x, upper.y));
                    for (int i = 0; i < 4; i++) colors.Add(QualitySettings.activeColorSpace == ColorSpace.Linear ? artwork.FloorTint.linear : artwork.FloorTint);
                    indices.Add(start); indices.Add(start + 1); indices.Add(start + 2); indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
                }
            floorMesh.Clear(); floorMesh.indexFormat = vertices.Count > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            floorMesh.SetVertices(vertices); floorMesh.SetUVs(0, uv); floorMesh.SetColors(colors); floorMesh.SetTriangles(indices, 0); floorMesh.RecalculateBounds();
        }

        void BuildCellOverlays()
        {
            if (UsesPaintedGrid) { BuildOpaquePaintedCells(); return; }
            Rect grid = TilePortraitBounds;
            float width = grid.width / BoardManager.Width, height = grid.height / BoardManager.Height;
            for (int row = 0; row < BoardManager.Height; row++)
                for (int column = 0; column < BoardManager.Width; column++)
                {
                    var cell = new Rect(grid.x + column * width, grid.y + row * height, width, height);
                    Draw("Nation tile " + column + " " + row, solid, cell,
                        (row + column) % 2 == 0 ? artwork.Light : artwork.Dark, 18);
                    TileCount++;
                }
            float line = artwork.GridLineWidth;
            if (artwork.GridLine.a <= 0) return; // The supplied originals already contain their cell boundaries.
            for (int column = 0; column <= BoardManager.Width; column++)
                Draw("Nation grid column " + column, solid,
                    new Rect(grid.x + column * width - line * .5f, grid.y, line, grid.height), artwork.GridLine, 19);
            for (int row = 0; row <= BoardManager.Height; row++)
                Draw("Nation grid row " + row, solid,
                    new Rect(grid.x, grid.y + row * height - line * .5f, grid.width, line), artwork.GridLine, 19);
        }

        void BuildOpaquePaintedCells()
        {
            // World bounds come from the real mapper's first/last centers plus half cells.
            // Stay in world space so camera pan/zoom/aspect fit cannot slide this pad.
            // Reversing both axes of the even 6x10 grid preserves checker parity.
            Rect grid = arena.BoardWorldBounds;
            int columns = BoardManager.Width, rows = BoardManager.Height;
            float width = grid.width / columns, height = grid.height / rows;
            float inset = Mathf.Min(width, height) * .008f;
            var item = new GameObject("Nation uniform playable cells", typeof(MeshFilter), typeof(MeshRenderer));
            item.transform.SetParent(drawingRoot.transform, false);
            cellMesh = new Mesh { name = "Opaque mapper-aligned playable cells" };
            item.GetComponent<MeshFilter>().sharedMesh = cellMesh;
            var renderer = item.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = CellMaterial();
            renderer.sortingOrder = 18; // Above the painting (17), below gameplay.
            var vertices = new Vector3[columns * rows * 16];
            var uv = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            var emberColors = new Color[vertices.Length];
            var triangles = new int[columns * rows * 54];
            int next = 0;
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    int start = (row * columns + column) * 16;
                    // Evaluate shared edges identically; never accumulate widths or leave gaps.
                    float left = grid.xMin + column * width;
                    float right = column == columns - 1 ? grid.xMax : grid.xMin + (column + 1) * width;
                    float top = grid.yMax - row * height;
                    float bottom = row == rows - 1 ? grid.yMin : grid.yMax - (row + 1) * height;
                    Color tint = (row + column) % 2 == 0 ? artwork.Light : artwork.Dark;
                    for (int y = 0; y < 4; y++)
                        for (int x = 0; x < 4; x++)
                        {
                            int index = start + y * 4 + x;
                            float px = x == 0 ? left : x == 1 ? left + inset : x == 2 ? right - inset : right;
                            float py = y == 0 ? top : y == 1 ? top - inset : y == 2 ? bottom + inset : bottom;
                            vertices[index] = item.transform.InverseTransformPoint(new Vector3(px, py, 0));
                            // Repeat once per cell, including its existing narrow bevel.
                            // Clamp to texel centres so adjacent cells never bleed/wrap.
                            var grain = artwork.BoardCellGrain;
                            uv[index] = grain == null ? new Vector2(.5f, .5f) : new Vector2(
                                Mathf.Lerp(.5f / grain.width, 1 - .5f / grain.width, (px - left) / width),
                                Mathf.Lerp(.5f / grain.height, 1 - .5f / grain.height, (py - bottom) / height));
                            // Restrained relief, baked into vertex colors: one mesh, no tile objects.
                            float shade = x == 0 || x == 3 || y == 0 || y == 3 ? .88f : y == 1 ? 1.012f : .988f;
                            Color color = new Color(tint.r * shade, tint.g * shade, tint.b * shade, 1);
                            colors[index] = QualitySettings.activeColorSpace == ColorSpace.Linear ? color.linear : color;
                            var ember = FrenzyFieldGraphic.EmberCellTint(color, 1);
                            emberColors[index] = QualitySettings.activeColorSpace == ColorSpace.Linear ? ember.linear : ember;
                        }
                    for (int y = 0; y < 3; y++)
                        for (int x = 0; x < 3; x++)
                        {
                            int a = start + y * 4 + x;
                            triangles[next++] = a; triangles[next++] = a + 4; triangles[next++] = a + 5;
                            triangles[next++] = a; triangles[next++] = a + 5; triangles[next++] = a + 1;
                        }
                }
            cellMesh.vertices = vertices; cellMesh.uv = uv; cellMesh.colors = colors;
            cellMesh.triangles = triangles; cellMesh.RecalculateBounds();
            coolCellColors = colors; hotCellColors = emberColors;
            workingCellColors = new Color[colors.Length]; lastCellHeat = 0;
            TileCount = columns * rows;
        }

        void BuildPanorama()
        {
            if (floorObject == null)
            {
                floorObject = new GameObject("Nation continuous environment", typeof(MeshFilter), typeof(MeshRenderer));
                floorObject.transform.SetParent(drawingRoot.transform, false);
                floorMesh = new Mesh { name = "Board anchored undistorted panorama" };
                floorObject.GetComponent<MeshFilter>().sharedMesh = floorMesh;
                floorObject.GetComponent<MeshRenderer>().sortingOrder = 17;
            }
            lastAspect = view.aspect;
            lastDisplayAspect = DisplayAspect;
            // The game camera remains portrait on desktop too. Select by the physical display,
            // not by that camera viewport; a resize changes only the painted environment.
            bool portrait = lastDisplayAspect < 1 && artwork.CombatPortrait != null;
            var sprite = portrait ? artwork.CombatPortrait : artwork.CombatPanorama;
            ActiveCombatArtwork = sprite;
            var source = sprite.textureRect;
            var material = MaterialFor(HasSeparateEnvironment ? artwork.RegisteredFrame : sprite.texture);
            var frameRenderer = floorObject.GetComponent<MeshRenderer>();
            frameRenderer.sharedMaterial = material;
            // An open frame caps the path at 18. Legacy paintings have opaque centres.
            frameRenderer.sortingOrder = HasSeparateEnvironment && artwork.FrameMasksPlayablePath ? 19 : 17;
            if (artwork.RegisterPaintedCanvas)
            {
                material.SetVector("_CropRect", new Vector4(0, 0, 1, 1));
                FillPaintedCanvasMesh(floorMesh, floorObject.transform, new Rect(0, 0, 1, 1), new Rect(0, 0, 1, 1),
                    artwork.FramePaintedBoardQuad != null && artwork.FramePaintedBoardQuad.Length == 4
                    ? artwork.FramePaintedBoardQuad : artwork.PaintedBoardQuad);
                RegisteredFrameRenderer = frameRenderer;
                return;
            }
            if (HasSeparateEnvironment && artwork.FrameMasksPlayablePath && artwork.RegisteredOpening.width > 0 &&
                artwork.RegisteredOpening.height > 0)
            {
                material.SetVector("_CropRect", new Vector4(0, 0, 1, 1));
                BuildOpenFrame(artwork.RegisteredOpening, artwork.RegisteredFrame);
                RegisteredFrameRenderer = frameRenderer;
                return;
            }
            if (HasSeparateEnvironment)
            {
                // Retain every registered grid UV. Convert just the material sampling
                // window from the original sprite into the compact transparent cutout.
                Rect crop = artwork.FrameSourceRect;
                var size = Vector2.Scale(source.size, crop.size);
                var origin = source.min + Vector2.Scale(crop.min, source.size);
                material.SetVector("_CropRect", new Vector4(-origin.x / size.x, -origin.y / size.y,
                    sprite.texture.width / size.x, sprite.texture.height / size.y));
            }
            if (UsesPaintedGrid) { BuildRegisteredArtwork(sprite, source); return; }
            Rect board = TilePortraitBounds, authored = portrait ? artwork.PortraitPlayableArea : artwork.PlayableArea;
            // Both compositions register their courtyard to the existing board. A uniform
            // scale preserves the artwork and never changes cells, actors or the camera.
            float scale = Mathf.Max(board.width / (authored.width * source.width), board.height / (authored.height * source.height));
            float left = board.center.x - authored.center.x * source.width * scale;
            float top = board.center.y - authored.center.y * source.height * scale;
            float right = left + source.width * scale, bottom = top + source.height * scale;
            var vertices = new[] {
                floorObject.transform.InverseTransformPoint(Point(new Vector2(left, bottom))),
                floorObject.transform.InverseTransformPoint(Point(new Vector2(right, bottom))),
                floorObject.transform.InverseTransformPoint(Point(new Vector2(right, top))),
                floorObject.transform.InverseTransformPoint(Point(new Vector2(left, top))) };
            float u0 = (source.xMin + .5f) / sprite.texture.width, u1 = (source.xMax - .5f) / sprite.texture.width;
            float v0 = (source.yMin + .5f) / sprite.texture.height, v1 = (source.yMax - .5f) / sprite.texture.height;
            floorMesh.Clear(); floorMesh.vertices = vertices;
            floorMesh.uv = new[] { new Vector2(u0, v0), new Vector2(u1, v0), new Vector2(u1, v1), new Vector2(u0, v1) };
            floorMesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            floorMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 }; floorMesh.RecalculateBounds();
        }

        static void ValidatePaintedGrid(NationBoardArtwork data)
        {
            if (data.RegisterPaintedCanvas) return; // Its four source anchors replace the legacy 77 painted UVs.
            var grid = data.PaintedGrid;
            if (grid == null || grid.Length == 0) return;
            int columns = BoardManager.Width + 1, rows = BoardManager.Height + 1;
            if (grid.Length != columns * rows || data.CombatPanorama == null ||
                data.CombatPortrait != null && data.CombatPortrait != data.CombatPanorama)
                throw new InvalidOperationException("Painted grid needs one original image and every cell intersection: " + data.NationId);
            for (int row = 0; row < rows; row++)
                for (int column = 0; column < columns; column++)
                {
                    var point = grid[row * columns + column];
                    if (!(point.x > 0 && point.x < 1 && point.y > 0 && point.y < 1) ||
                        column > 0 && point.x <= grid[row * columns + column - 1].x ||
                        row > 0 && point.y <= grid[(row - 1) * columns + column].y)
                        throw new InvalidOperationException("Painted grid is folded or outside its original: " + data.NationId);
                }
        }

        void BuildRegisteredArtwork(Sprite sprite, Rect source)
        {
            // Shared mesh vertices join the whole painting, frame and all four corners.
            // Each painted intersection maps to the corresponding EXISTING cell corner.
            // Only texture coordinates/composition change; actors, input and HUD are untouched.
            int columns = BoardManager.Width + 1, rows = BoardManager.Height + 1;
            int stride = columns + 4, totalRows = rows + 4;
            var grid = artwork.PaintedGrid;
            Rect board = TilePortraitBounds, authored = artwork.PlayableArea;
            float scaleX = board.width / authored.width, scaleY = board.height / authored.height;
            float left = board.xMin - authored.xMin * scaleX, right = board.xMax + (1 - authored.xMax) * scaleX;
            float top = board.yMin - authored.yMin * scaleY, bottom = board.yMax + (1 - authored.yMax) * scaleY;
            // Keep the entire registered painting independent of viewport dimensions.
            // Spare space uses the outer atmosphere instead of stretching distant scenery.
            // Local registration to the existing 77 board anchors is still necessary.
            const float apron = .08f;
            var vertices = new Vector3[stride * totalRows];
            var uv = new Vector2[vertices.Length]; var colors = new Color[vertices.Length];
            for (int row = 0; row < totalRows; row++)
                for (int column = 0; column < stride; column++)
                {
                    int r = Mathf.Clamp(row - 2, 0, rows - 1), c = Mathf.Clamp(column - 2, 0, columns - 1);
                    Vector2 sample = grid[r * columns + c];
                    float x = board.xMin + c * board.width / BoardManager.Width;
                    float y = board.yMin + r * board.height / BoardManager.Height;
                    if (column == 0) { sample.x = 0; x = left; }
                    else if (column == 1) { sample.x = authored.xMin - apron; x = board.xMin - apron * scaleX; }
                    else if (column == stride - 2) { sample.x = authored.xMax + apron; x = board.xMax + apron * scaleX; }
                    else if (column == stride - 1) { sample.x = 1; x = right; }
                    if (row == 0) { sample.y = 0; y = top; }
                    else if (row == 1) { sample.y = authored.yMin - apron; y = board.yMin - apron * scaleY; }
                    else if (row == totalRows - 2) { sample.y = authored.yMax + apron; y = board.yMax + apron * scaleY; }
                    else if (row == totalRows - 1) { sample.y = 1; y = bottom; }
                    int index = row * stride + column;
                    vertices[index] = floorObject.transform.InverseTransformPoint(Point(new Vector2(x, y)));
                    // Pixel-edge coordinates: do not inset each cell separately and create seams.
                    uv[index] = new Vector2((source.x + sample.x * source.width) / sprite.texture.width,
                        (source.yMax - sample.y * source.height) / sprite.texture.height);
                    colors[index] = Color.white;
                }
            FinishRegisteredMesh(stride, totalRows, vertices, uv, colors);
        }

        void FinishRegisteredMesh(int stride, int totalRows, Vector3[] vertices, Vector2[] uv, Color[] colors)
        {
            var triangles = new int[(stride - 1) * (totalRows - 1) * 6]; int next = 0;
            for (int row = 0; row < totalRows - 1; row++)
                for (int column = 0; column < stride - 1; column++)
                {
                    int a = row * stride + column, b = a + 1, c = a + stride, d = c + 1;
                    triangles[next++] = a; triangles[next++] = c; triangles[next++] = d;
                    triangles[next++] = a; triangles[next++] = d; triangles[next++] = b;
                }
            floorMesh.Clear(); floorMesh.vertices = vertices; floorMesh.uv = uv; floorMesh.colors = colors;
            floorMesh.triangles = triangles; floorMesh.RecalculateBounds();
        }

        void BuildOpenFrame(Rect opening, Texture frame)
        {
            // Keep the source painting rigid in X. Use that same world scale in Y for
            // the entire top and bottom, including every corner, crown and finial.
            // Only the uninterrupted middle portions of the side rails change length.
            Rect bounds = arena.BoardWorldBounds;
            const int extra = 5;
            int cols = BoardManager.Width, rows = BoardManager.Height;
            int stride = cols + extra, totalRows = rows + extra;
            float pixel = bounds.width / (opening.width * frame.width);
            float verticalPixel = pixel / BoardVisualProjection.GroundDepth(artwork.NationId, view.aspect);
            float top = opening.yMin * frame.height, bottom = opening.yMax * frame.height;
            float rowHeight = bounds.height / rows, protectedHeight = 2 * rowHeight;
            var vertices = new Vector3[stride * totalRows];
            var uv = new Vector2[vertices.Length];
            var colors = new Color[vertices.Length];
            for (int row = 0; row < totalRows; row++)
            {
                int r = row - 2;
                float sourceY, worldY;
                if (r < 0 || r > rows)
                {
                    sourceY = r == -2 ? 0 : r == -1 ? top * .5f :
                        r == rows + 1 ? (bottom + frame.height) * .5f : frame.height;
                        worldY = r < 0 ? bounds.yMax - (sourceY - top) * verticalPixel :
                            bounds.yMin - (sourceY - bottom) * verticalPixel;
                }
                else
                {
                    float distance = rowHeight * r;
                    worldY = bounds.yMax - distance;
                        if (r <= 2) sourceY = top + distance / verticalPixel;
                        else if (r >= rows - 2) sourceY = bottom - (bounds.height - distance) / verticalPixel;
                        else sourceY = Mathf.Lerp(top + protectedHeight / verticalPixel, bottom - protectedHeight / verticalPixel,
                        (distance - protectedHeight) / (bounds.height - 2 * protectedHeight));
                }
                for (int column = 0; column < stride; column++)
                {
                    int c = column - 2;
                    float u = c == -2 ? 0 : c == -1 ? opening.xMin * .5f :
                        c == cols + 2 ? 1 : c == cols + 1 ? (opening.xMax + 1) * .5f :
                        Mathf.Lerp(opening.xMin, opening.xMax, c / (float)cols);
                    float worldX = bounds.xMin + (u - opening.xMin) * frame.width * pixel;
                    int i = row * stride + column;
                    vertices[i] = floorObject.transform.InverseTransformPoint(new Vector3(worldX, worldY, 0));
                    uv[i] = new Vector2(u, 1 - sourceY / frame.height);
                    colors[i] = Color.white;
                }
            }
            FinishRegisteredMesh(stride, totalRows, vertices, uv, colors);
        }


        void ShadowOutsideBoard(Rect rect, float alpha, int order)
        {
            Rect grid = TilePortraitBounds;
            if (!rect.Overlaps(grid)) { Draw("Nation contact shadow", solid, rect, new Color(0, 0, 0, alpha), order); return; }
            // Four non-overlapping strips retain a contact shadow without darkening any playable cell.
            ShadowPart(Rect.MinMaxRect(rect.xMin, rect.yMin, rect.xMax, Mathf.Min(rect.yMax, grid.yMin)), alpha, order);
            ShadowPart(Rect.MinMaxRect(rect.xMin, Mathf.Max(rect.yMin, grid.yMax), rect.xMax, rect.yMax), alpha, order);
            float top = Mathf.Max(rect.yMin, grid.yMin), bottom = Mathf.Min(rect.yMax, grid.yMax);
            ShadowPart(Rect.MinMaxRect(rect.xMin, top, Mathf.Min(rect.xMax, grid.xMin), bottom), alpha, order);
            ShadowPart(Rect.MinMaxRect(Mathf.Max(rect.xMin, grid.xMax), top, rect.xMax, bottom), alpha, order);
        }
        void ShadowPart(Rect rect, float alpha, int order) { if (rect.width > 0 && rect.height > 0) Draw("Nation contact shadow", solid, rect, new Color(0, 0, 0, alpha), order); }
        SpriteRenderer Draw(string name, Sprite sprite, Rect rect, Color tint, int order)
        {
            var item = new GameObject(name, typeof(SpriteRenderer)); item.transform.SetParent(drawingRoot.transform, false);
            item.transform.localScale = new Vector3(rect.width * Unit / sprite.bounds.size.x, rect.height * Unit / sprite.bounds.size.y, 1);
            item.transform.position = Point(rect.center) - item.transform.TransformVector(sprite.bounds.center);
            var renderer = item.GetComponent<SpriteRenderer>(); renderer.sprite = sprite; renderer.color = tint; renderer.sortingOrder = order;
            renderer.sharedMaterial = MaterialFor(sprite.texture); return renderer;
        }
        Material MaterialFor(Texture texture)
        {
            if (materials.TryGetValue(texture, out var existing)) return existing;
            var material = PixelScenery.CreateMaterial();
            if (material == null) throw new InvalidOperationException("The existing scenery shader is missing.");
            material.name = "Nation scenery " + texture.name; material.mainTexture = texture;
            material.SetVector("_CropRect", new Vector4(0, 0, 1, 1));
            // Painted cutouts already specify bilinear filtering in the importer.
            // Leave their UVs continuous when the projected board is magnified.
            material.SetFloat("_PixelSize", texture == artwork.RegisteredFrame ? 0 : 1);
            material.SetFloat("_Saturation", 1); material.SetFloat("_Brightness", 1); material.SetFloat("_Contrast", 1);
            materials.Add(texture, material); return material;
        }
        Material CellMaterial()
        {
            var grain = artwork.BoardCellGrain;
            if (grain == null) return MaterialFor(Texture2D.whiteTexture);
            // Keep the established tint shader and shared geometry. Linear monochrome
            // data multiplies both cached cold colours and the interpolated ember tint.
            grain.filterMode = FilterMode.Bilinear;
            var material = MaterialFor(grain);
            material.SetFloat("_PixelSize", 0);
            return material;
        }
        float Unit => view.orthographicSize * 2 / CardTableArena.PortraitHeight;
        static float DisplayAspect => Screen.width / (float)Mathf.Max(1, Screen.height);
        Vector3 Point(Vector2 portrait) => new Vector3(view.transform.position.x + (portrait.x - 270) * Unit, view.transform.position.y + (480 - portrait.y) * Unit, 0);
        static void Dispose(UnityEngine.Object item) { if (item == null) return; if (Application.isPlaying) Destroy(item); else DestroyImmediate(item); }
        void Clear()
        {
            if (drawingRoot != null) drawingRoot.SetActive(false);
            Dispose(drawingRoot); Dispose(floorMesh); Dispose(cellMesh); Dispose(solid);
            foreach (var sprite in pieceSprites) Dispose(sprite);
            foreach (var mesh in paintedCanvasMeshes) Dispose(mesh);
            paintedCanvasMeshes.Clear();
            pieceSprites.Clear(); Dispose(piecesMaterial); piecesMaterial = null;
            foreach (var material in materials.Values) Dispose(material);
            RegisteredFrameRenderer = null; EnvironmentRenderer = null;
            coolCellColors = hotCellColors = workingCellColors = null; lastCellHeat = 0;
            materials.Clear(); drawingRoot = floorObject = null; floorMesh = cellMesh = null; solid = null; TileCount = 0; ActiveCombatArtwork = null;
        }
        void OnDestroy() => Clear();
    }
}
