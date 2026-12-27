using UnityEngine;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Local
{
    // Render-only homography. Board cells, actors and simulation keep their original world coordinates.
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-40)]
    public sealed class BoardVisualProjection : MonoBehaviour
    {
        // This unused runtime layer separates the painted environment from the playable plane.
        // No serialized scene, sorting layer, collision setting or authored GUID is changed.
        public const int EnvironmentLayer = 30;
        public const int EnvironmentMask = 1 << EnvironmentLayer;
        Camera boardCamera, sceneryCamera;
        Rect boardBounds;
        int originalMask, sceneryMask;
        CameraClearFlags originalClear;
        bool captured, active, hasEnvironment;
        MatchController match;
        LocalGameUI matchUI;
        float combatBlend;
        Vector2 shakeOffset;
        bool sceneryFramed;
        SpriteRenderer environment;
        Material sourceEnvironmentMaterial, compensatedEnvironmentMaterial;
        MaterialPropertyBlock environmentProperties;
        static readonly int WorldUnwarp=Shader.PropertyToID("_BoardWorldUnwarp");
        static readonly int PaintingCoverage = Shader.PropertyToID("_BoardPaintingCoverage");
        public string MapId { get; private set; }
        public bool IsProjected => active;
        public bool CombatFramingComplete => combatBlend >= 1f;
        // Frame cutouts also query this factor. Keep their authored proportions
        // together with the playable plane at every screen aspect.
        internal static float GroundDepth(string id, float aspect) => 1f;
#if UNITY_EDITOR
        public float ArtworkReviewScale { private get; set; } = 1f;
        // Review the unmodified composition and the mobile zoom in one session.
        public float ArtworkReviewSceneZoom { get; set; } = SceneMagnification;
#endif
        public Matrix4x4 Warp { get; private set; } = Matrix4x4.identity;
        // One final screen affine, shared by every renderer and both cameras.
        public Matrix4x4 SceneFraming { get; private set; } = Matrix4x4.identity;
        // Independent cutouts use the board plane in the full-screen scenery camera.
        public Matrix4x4 SceneryGroundWarp { get; private set; } = Matrix4x4.identity;

        public readonly struct Profile
        {
            public readonly float Convergence, Lean;
            public Profile(float convergence, float lean = 0) { Convergence = convergence; Lean = lean; }
        }

        // For a half-height normalized to one, far width / near width = (1-k)/(1+k).
        public static Profile ForMap(string id)
        {
            return CardTableTheme.KnownMap(id) ? FromWidthRatio(.90f) : default;
        }

        static Profile FromWidthRatio(float ratio) => new Profile((1f - ratio) / (1f + ratio));

        public void BindMatch(MatchController owner, LocalGameUI ui = null)
        {
            match = owner;
            matchUI = ui;
            combatBlend = 0;
            Refresh();
        }

        public void SetShakeOffset(Vector2 worldOffset) => shakeOffset = worldOffset;

        public static void SetMap(Camera camera, string id, Rect bounds, bool separateEnvironment,
            SpriteRenderer paintedEnvironment = null, Renderer frame = null)
        {
            if (camera == null) return;
            var projection = camera.GetComponent<BoardVisualProjection>() ?? camera.gameObject.AddComponent<BoardVisualProjection>();
            projection.Capture(camera);
            projection.MapId = id;
            projection.boardBounds = bounds;
            projection.hasEnvironment = separateEnvironment;
            projection.SetEnvironment(paintedEnvironment);
            projection.Refresh();
        }

        public static void Connect(Camera camera, Camera scenery)
        {
            if (camera == null) return;
            var projection = camera.GetComponent<BoardVisualProjection>();
            if (projection == null) return;
            projection.Capture(camera);
            if (projection.sceneryCamera != scenery)
            {
                projection.sceneryCamera = scenery;
                if (scenery != null) projection.sceneryMask = projection.originalMask;
            }
            projection.Refresh();
        }

        void SetEnvironment(SpriteRenderer renderer)
        {
            if(environment==renderer)return;
            ReleaseEnvironmentMaterial();environment=renderer;
            sourceEnvironmentMaterial=renderer!=null?renderer.sharedMaterial:null;
        }

        bool EnsureCompensatedMaterial()
        {
            if(environment==null)return true; // Numeric camera-only callers.
            if(compensatedEnvironmentMaterial==null)
            {
                var shader=Resources.Load<Shader>("MonsterPouch/BoardEnvironmentUnlit");
                if(shader==null||!shader.isSupported)return false;
                compensatedEnvironmentMaterial=sourceEnvironmentMaterial!=null?new Material(sourceEnvironmentMaterial):new Material(shader);
                compensatedEnvironmentMaterial.name="Unlit painted environment (camera compensation)";
                compensatedEnvironmentMaterial.shader=shader;
                compensatedEnvironmentMaterial.hideFlags=HideFlags.DontSave;
                compensatedEnvironmentMaterial.SetColor("_Color",Color.white);
            }
            // Textures belong to the renderer's property block, which survives material
            // recreation/zoom. Select a shader variant; absent maps execute no extra sample.
            if (environmentProperties == null) environmentProperties = new MaterialPropertyBlock();
            environment.GetPropertyBlock(environmentProperties);
            if (environmentProperties.GetTexture("_BoardFissureTex") != null)
                compensatedEnvironmentMaterial.EnableKeyword("BOARD_GROUND_FISSURES");
            else compensatedEnvironmentMaterial.DisableKeyword("BOARD_GROUND_FISSURES");
            environment.sharedMaterial=compensatedEnvironmentMaterial;
            return true;
        }

        void ReleaseEnvironmentMaterial()
        {
            if(environment!=null&&sourceEnvironmentMaterial!=null)environment.sharedMaterial=sourceEnvironmentMaterial;
            if(compensatedEnvironmentMaterial!=null)
            {
                if(Application.isPlaying)Destroy(compensatedEnvironmentMaterial);else DestroyImmediate(compensatedEnvironmentMaterial);
                compensatedEnvironmentMaterial=null;
            }
        }

        void Capture(Camera camera)
        {
            boardCamera = camera;
            if (captured) return;
            originalMask = camera.cullingMask; originalClear = camera.clearFlags; captured = true;
        }

        // Composition about the logical board centre keeps that exact point stationary.
        // k is normalized to the half-height of the board, independently of camera zoom.
        public static Matrix4x4 BuildWarp(Vector2 centre, float halfHeight, Profile profile)
        {
            if (Mathf.Abs(halfHeight) < .0001f || profile.Convergence == 0 && profile.Lean == 0) return Matrix4x4.identity;
            var local = Matrix4x4.identity;
            local.m31 = profile.Convergence / halfHeight;
            local.m01 = profile.Lean;
            // Orthographic 2D content lies close to the near clip boundary. Reserve depth
            // headroom before changing homogeneous w so the lower corners cannot clip.
            local.m22 = .5f;
            return Matrix4x4.Translate(new Vector3(centre.x, centre.y, 0)) * local *
                Matrix4x4.Translate(new Vector3(-centre.x, -centre.y, 0));
        }

        // The board camera and controls share the same safe 540 x 960 viewport.
        // Preparation reserves the space beneath the board for the cases.
        // Insets also leave room for the combat impact displacement.
        static readonly Rect HudSpace = Rect.MinMaxRect(
            -1f + 28f / PortraitViewport.Width, 1f - 2f * (CardTableArena.BriefTop - 14f) / PortraitViewport.Height,
             1f - 28f / PortraitViewport.Width, 1f - 2f * 128f / PortraitViewport.Height);

        // Keep the pre-zoom composition immutable for every nation, calibrated
        // from Cas Hotel's native 1080x1920 preparation/combat capture. Units are
        // the board half-height. Its original envelope includes the full frame
        // meshes and ornaments; the final screen affine below magnifies that
        // exact composition without fitting or rearranging the active artwork.
        const float PreparationHalfHeight = .35507124f;
        const float PreparationCentreY = .07691165f;
        const float CombatCentreY = .01460444f;
        const float CombatZoom = 1.12f;
        const float FrameHalfWidth = 1.17f, FrameHalfHeight = 1.50f;
        const float SceneMagnification = 1.4f;
        // At the requested zoom the lowest visible frame decoration (Aquarion)
        // reaches the cases. Lift the entire prepared scene by 106.06 pixels at
        // 1080x1920, leaving eight design units before the brief. Keep the old
        // preparation pose untouched so portrait paintings share this same move.
        const float PreparationSceneLift = .110481f;
        // Protect all playable cells and the immediately adjoining rail. The
        // outer frame ornaments may leave the viewport; they must not shrink
        // the entire world back to the old distant composition.
        const float PlayableRailMargin = .08f;

        void CommonFraming(Matrix4x4 baseViewProjection, Vector3 centre, float halfBoard,
            Profile profile, float phase, out float startScale, out Vector2 startDestination,
            out float scale, out Vector2 destination, out Matrix4x4 sceneMotion)
        {
            var reference = new Bounds(boardBounds.center,
                new Vector3(boardBounds.height * FrameHalfWidth, boardBounds.height * FrameHalfHeight, 0));
            var rim = ProjectRim(reference, baseViewProjection, centre, halfBoard, profile);
            float header = matchUI != null ? matchUI.BoardHeaderBottom : 114f;
            var prepSpace = HudSpace;
            prepSpace.yMax = Mathf.Min(prepSpace.yMax, 1f - 2f * (header + 14f) / PortraitViewport.Height);
            var combatSpace = prepSpace;
            combatSpace.yMin = 1f - 2f * (LocalGameUI.CombatCurrencyTop - 14f) / PortraitViewport.Height;
            float fitPrep = Mathf.Min(prepSpace.width / rim.width, prepSpace.height / rim.height);
            float fitCombat = Mathf.Min(combatSpace.width / rim.width, combatSpace.height / rim.height);
            startScale = Mathf.Min(PreparationHalfHeight / halfBoard, fitPrep, fitCombat / CombatZoom);
#if UNITY_EDITOR
            startScale *= ArtworkReviewScale;
#endif
            float combatScale = startScale * CombatZoom;
            Vector2 Place(Rect space, float zoom, float preferredY) => new Vector2(
                Mathf.Clamp(0f, space.xMin - zoom * rim.xMin, space.xMax - zoom * rim.xMax),
                Mathf.Clamp(preferredY, space.yMin - zoom * rim.yMin, space.yMax - zoom * rim.yMax));
            startDestination = Place(prepSpace, startScale, PreparationCentreY);
            var combatDestination = Place(combatSpace, combatScale, CombatCentreY);
            scale = Mathf.Lerp(startScale, combatScale, phase);
            destination = Vector2.Lerp(startDestination, combatDestination, phase);

            // Retain the complete existing composition above, then magnify its
            // rendered result. Fitting the small playable guard is independent
            // of the active nation's painting, transparent padding or ornaments.
            var playableFrame = new Bounds(boardBounds.center, new Vector3(
                boardBounds.width + boardBounds.height * PlayableRailMargin,
                boardBounds.height * (1f + PlayableRailMargin), 0));
            var playableRim = ProjectRim(playableFrame, baseViewProjection, centre, halfBoard, profile);
            float prepLimit = Mathf.Min(prepSpace.width / playableRim.width, prepSpace.height / playableRim.height);
            float combatLimit = Mathf.Min(combatSpace.width / playableRim.width, combatSpace.height / playableRim.height);
            float requestedMagnification = SceneMagnification;
#if UNITY_EDITOR
            requestedMagnification = Mathf.Clamp(ArtworkReviewSceneZoom, .1f, 4f);
#endif
            float magnification = Mathf.Min(requestedMagnification, prepLimit / startScale, combatLimit / combatScale);
            Vector2 PlaceScene(Rect space, float zoom, Vector2 preferred) => new Vector2(
                Mathf.Clamp(preferred.x, space.xMin - zoom * playableRim.xMin, space.xMax - zoom * playableRim.xMax),
                Mathf.Clamp(preferred.y, space.yMin - zoom * playableRim.yMin, space.yMax - zoom * playableRim.yMax));
            float preparationLift = PreparationSceneLift * Mathf.Max(0f,
                (magnification - 1f) / (SceneMagnification - 1f));
            // The case may move the prepared board upwards, but cannot shrink it.
            // Retain the established zoom independently of the case allocation.
            var traySpace = prepSpace;
            float trayTop = matchUI != null ? matchUI.BattlePreparationBoardBottom : CardTableArena.BriefTop - 14f;
            traySpace.yMin = Mathf.Max(traySpace.yMin, 1f - 2f * trayTop / PortraitViewport.Height);
            float preparationMagnification = magnification;
            var enlargedStart = PlaceScene(traySpace, startScale * preparationMagnification,
                startDestination + Vector2.up * preparationLift);
            // Centre the visible board envelope, not its perspective-shifted world
            // origin. This is a translation: the existing combat zoom is unchanged.
            var boardRim = ProjectRim(new Bounds(boardBounds.center,
                new Vector3(boardBounds.width, boardBounds.height, 0)),
                baseViewProjection, centre, halfBoard, profile);
            var enlargedCombat = PlaceScene(combatSpace, combatScale * magnification,
                -boardRim.center * (combatScale * magnification));
            var enlargedDestination = Vector2.Lerp(enlargedStart, enlargedCombat, phase);
            float phaseMagnification = Mathf.Lerp(preparationMagnification, magnification, phase);
            sceneMotion = Matrix4x4.identity;
            sceneMotion.m00 = sceneMotion.m11 = phaseMagnification;
            sceneMotion.m03 = enlargedDestination.x - phaseMagnification * destination.x;
            sceneMotion.m13 = enlargedDestination.y - phaseMagnification * destination.y;
        }

        // Framing scales the offsets from the board centre uniformly. The denominator
        // of its perspective warp depends on position relative to the logical board,
        // so these four projected offsets remain valid for every candidate zoom.
        static Rect ProjectRim(Bounds frame, Matrix4x4 viewProjection, Vector3 centre, float halfBoard, Profile profile)
        {
            Vector2 Corner(float x, float y)
            {
                Vector3 point = viewProjection.MultiplyPoint(new Vector3(x, y, frame.center.z)) - centre;
                float w = 1f + profile.Convergence * point.y / halfBoard;
                return new Vector2((point.x + profile.Lean * point.y) / w, point.y / w);
            }
            Vector3 lo = frame.min, hi = frame.max;
            Vector2 farLeft = Corner(lo.x, hi.y), farRight = Corner(hi.x, hi.y);
            Vector2 nearLeft = Corner(lo.x, lo.y), nearRight = Corner(hi.x, lo.y);
            Vector2 min = Vector2.Min(Vector2.Min(farLeft, farRight), Vector2.Min(nearLeft, nearRight));
            Vector2 max = Vector2.Max(Vector2.Max(farLeft, farRight), Vector2.Max(nearLeft, nearRight));
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }


        public void Refresh()
        {
            SceneryGroundWarp = Matrix4x4.identity;
            SceneFraming = Matrix4x4.identity;
            if (!captured || boardCamera == null) return;
            var profile = ForMap(MapId);
            bool shouldProject = hasEnvironment && sceneryCamera != null && boardCamera.orthographic &&
                boardBounds.width > 0 && boardBounds.height > 0 &&
                (profile.Convergence != 0 || profile.Lean != 0);
            if (match != null && match.Mapper != null)
            {
                // Normalize the artist's width at the centre of the nearest row. The
                // homography supplies the continuous depth scale at every point between rows.
                float nearWidth = shouldProject && match.Phase != MatchPhase.Menu
                    ? 1f - profile.Convergence * (BoardManager.Height - 1f) / BoardManager.Height : 1f;
                match.Mapper.UprightArtScale = new Vector2(nearWidth, nearWidth);
            }
            if (!shouldProject)
            {
                if (active) boardCamera.ResetProjectionMatrix();
                ReleaseEnvironmentMaterial();
                boardCamera.cullingMask = originalMask; boardCamera.clearFlags = originalClear;
                RestoreScenery();
                Warp = Matrix4x4.identity; active = false; return;
            }
            if(!EnsureCompensatedMaterial())
            {
                if(active)boardCamera.ResetProjectionMatrix();
                boardCamera.cullingMask=originalMask;boardCamera.clearFlags=originalClear;
                RestoreScenery();
                Warp=Matrix4x4.identity;active=false;return;
            }
            // Orthographic CPU projection, before render-backend depth conversion.
            float h = boardCamera.orthographicSize, w = h * boardCamera.aspect;
            var basis = Matrix4x4.Ortho(-w, w, -h, h, boardCamera.nearClipPlane, boardCamera.farClipPlane);
            Vector3 cameraCentre = boardCamera.worldToCameraMatrix.MultiplyPoint3x4(boardBounds.center);
            Vector3 centre = basis.MultiplyPoint(cameraCentre);
            var baseViewProjection=basis*boardCamera.worldToCameraMatrix;
            float halfBoard = boardBounds.height / (2f * h);
            bool portraitPainting = environment != null && environment.sprite != null &&
                environment.sprite.rect.height > environment.sprite.rect.width;
            var framing = Matrix4x4.identity;
            var portraitMotion = Matrix4x4.identity;
            float scale = 1f;
            if (match != null && match.Phase != MatchPhase.Menu)
            {
                // Every map shares its prepared pose, zoom, centre and perspective.
                // Only the universal envelope and the HUD can constrain this camera.
                float phase = Mathf.SmoothStep(0, 1, combatBlend);
                CommonFraming(baseViewProjection, centre, halfBoard, profile, phase,
                    out float startScale, out Vector2 startDestination, out scale, out Vector2 destination,
                    out Matrix4x4 sceneMotion);
                SceneFraming = sceneMotion;
                framing.m00 = scale;
                // Fit the whole frame uniformly. Playground cells and upright art
                // share the proportions of every other board at every screen aspect.
                framing.m11 = scale;
                framing.m03 = destination.x - scale * centre.x;
                framing.m13 = destination.y - framing.m11 * centre.y;
                // The portrait is already painted in preparation screen coordinates.
                // Apply only the movement from that pose, about the same pivot.
                float magnification = scale / startScale;
                portraitMotion.m00 = portraitMotion.m11 = magnification;
                portraitMotion.m03 = destination.x - magnification * startDestination.x;
                portraitMotion.m13 = destination.y - magnification * startDestination.y;

            }
            var paintingFraming = portraitPainting ? portraitMotion : framing;
            framing.m03 += shakeOffset.x / w; framing.m13 += shakeOffset.y / h;
            paintingFraming.m03 += shakeOffset.x / w; paintingFraming.m13 += shakeOffset.y / h;
            var framedViewProjection = framing * baseViewProjection;
            var originalWarp = BuildWarp(framing.MultiplyPoint(centre), halfBoard * scale, profile);
            // Conjugate only to express the existing perspective in the final
            // screen coordinates. This is exactly A * oldProjection, never a
            // second perspective or a change of world/art proportions.
            Warp = SceneFraming * originalWarp * SceneFraming.inverse;
            var boardViewProjection = SceneFraming * originalWarp * framedViewProjection;
            boardCamera.projectionMatrix = SceneFraming * originalWarp * framing * basis;
            var paintingProjection = SceneFraming * paintingFraming * baseViewProjection;
            var worldFraming = baseViewProjection.inverse * paintingProjection;
            // sceneryVP = sceneryBasis * sceneryView * worldFraming. Retain w so
            // every cutout UV shares the same vanishing point as the actual board.
            SceneryGroundWarp = worldFraming.inverse * baseViewProjection.inverse * boardViewProjection;
            if(compensatedEnvironmentMaterial!=null)
            {
                compensatedEnvironmentMaterial.SetMatrix(WorldUnwarp,boardViewProjection.inverse*paintingProjection);
                Vector4 coverage = new Vector4(1,1,0,0);
                if (portraitPainting)
                {
                    // Cover wide or offset safe areas in the coordinates of the source art.
                    var bounds = environment.bounds;
                    var offset = worldFraming.inverse.MultiplyPoint3x4(sceneryCamera.transform.position) - bounds.center;
                    float halfHeight = sceneryCamera.orthographicSize / (SceneFraming.m11 * paintingFraming.m11);
                    float side = Mathf.Abs(offset.x) + halfHeight * sceneryCamera.aspect;
                    float top = Mathf.Abs(offset.y) + halfHeight;
                    coverage = new Vector4(Mathf.Max(1,side/Mathf.Max(.001f,bounds.extents.x)),
                        Mathf.Max(1,top/Mathf.Max(.001f,bounds.extents.y)),bounds.center.x,bounds.center.y);
                }
                compensatedEnvironmentMaterial.SetVector(PaintingCoverage,coverage);
            }
            // Share the same mapping across the playable view and its side margins.
            if (SceneFraming * paintingFraming != Matrix4x4.identity)
            {
                float sh = sceneryCamera.orthographicSize, sw = sh * sceneryCamera.aspect;
                var sceneryBasis = Matrix4x4.Ortho(-sw, sw, -sh, sh, sceneryCamera.nearClipPlane, sceneryCamera.farClipPlane);
                sceneryCamera.projectionMatrix = sceneryBasis * sceneryCamera.worldToCameraMatrix * worldFraming * sceneryCamera.cameraToWorldMatrix;
                sceneryFramed = true;
            }
            else if (sceneryFramed)
            {
                sceneryCamera.ResetProjectionMatrix();
                sceneryFramed = false;
            }
            // Both Built-in and URP Base cameras draw the painting themselves. The
            // painting's vertex shader cancels only this camera's warp. No overlay
            // stacking, transparent camera clear or inherited viewport is required.
            boardCamera.cullingMask = originalMask;
            boardCamera.clearFlags = originalClear;
            sceneryCamera.cullingMask = EnvironmentMask & sceneryMask;
            active = true;
        }

        // UI uses camera.WorldToScreenPoint. Input takes the inverse of precisely that
        // matrix and intersects the sprite/board's world plane, rather than guessing depth.
        public static Vector3 ScreenToWorldPlane(Camera camera, Vector2 screen, float planeZ = 0)
        {
            // Let Unity convert physical pixels using the same viewport rounding as
            // WorldToScreenPoint, including fractional/inset GameView camera rects.
            Vector3 uv = camera.ScreenToViewportPoint(screen);
            var vp = camera.projectionMatrix * camera.worldToCameraMatrix;
            Vector4 a = vp.GetRow(0) - (2f * uv.x - 1f) * vp.GetRow(3);
            Vector4 b = vp.GetRow(1) - (2f * uv.y - 1f) * vp.GetRow(3);
            float ax = -(a.z * planeZ + a.w), by = -(b.z * planeZ + b.w);
            float det = a.x * b.y - a.y * b.x;
            var world = new Vector3((ax * b.y - a.y * by) / det, (a.x * by - ax * b.x) / det, planeZ);
            // Native WorldToScreenPoint can differ by a fraction of a pixel from the
            // reported viewport at fractional camera edges. Invert that same forward
            // mapping at the hit. Otherwise an outermost in-bounds tap can cross the rim.
            Vector2 projected = camera.WorldToScreenPoint(world);
            Vector2 delta = screen - projected;
            if (delta.sqrMagnitude < .0000001f) return world;
            const float step = .05f;
            Vector2 right = (Vector2)camera.WorldToScreenPoint(world + Vector3.right * step) - projected;
            Vector2 above = (Vector2)camera.WorldToScreenPoint(world + Vector3.up * step) - projected;
            float area = right.x * above.y - right.y * above.x;
            if (Mathf.Abs(area) < 1e-10f) return world;
            world.x += step * (delta.x * above.y - delta.y * above.x) / area;
            world.y += step * (right.x * delta.y - right.y * delta.x) / area;
            return world;
        }

        void RestoreScenery()
        {
            if (sceneryCamera == null) return;
            sceneryCamera.cullingMask = sceneryMask;
            if (sceneryFramed) sceneryCamera.ResetProjectionMatrix();
            sceneryFramed = false;
        }

        void LateUpdate()
        {
            if (match == null || match.Phase == MatchPhase.Menu ||
                match.Phase == MatchPhase.Preparation) combatBlend = 0;
            else if (!match.Paused)
            {
                bool preparing = match.Phase == MatchPhase.Preparation;
                if (preparing || matchUI == null || !matchUI.BriefCasesExiting)
                {
                    // The cases finish in LateUpdate after this camera. The next
                    // rendered frame starts the zoom, even after a slow HUD rebuild.
                    float step = Mathf.Min(Time.unscaledDeltaTime / .45f, .25f);
                    combatBlend = Mathf.MoveTowards(combatBlend, preparing ? 0f : 1f, step);
                }
            }
            Refresh();
        }
        void OnDisable()
        {
            SceneryGroundWarp = Matrix4x4.identity;
            SceneFraming = Matrix4x4.identity;
            if (match != null && match.Mapper != null) match.Mapper.UprightArtScale = Vector2.one;
            if (!captured || boardCamera == null) return;
            boardCamera.ResetProjectionMatrix(); boardCamera.cullingMask = originalMask; boardCamera.clearFlags = originalClear;
            RestoreScenery();
            ReleaseEnvironmentMaterial();active = false;shakeOffset=Vector2.zero;
        }
    }
}
