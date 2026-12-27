using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // The order also determines the pair of rows in challenge-life-motion.png.
    public enum ChallengeWoodenDeath { Burn, Drown, Break, Explode, Crush, Electric, Freeze, Acid, Cut, Wind }

    /// <summary>Renders an already recorded loss. This view never changes the attempt.</summary>
    [DisallowMultipleComponent, RequireComponent(typeof(RectTransform))]
    public sealed class ChallengeWoodenLife : MonoBehaviour
    {
        const string MotionPath = "MonsterPouch/WoodenDummy/challenge-life-motion";
        const int Columns = 22, RowsPerDeath = 2, CauseCount = 10;
        const int TileWidth = 92, TileHeight = 100, PadX = 4, PadY = 2;
        const int SheetWidth = Columns * TileWidth, SheetHeight = CauseCount * RowsPerDeath * TileHeight;
        const int MotionFrames = Columns * RowsPerDeath;
        const float FramesPerSecond = 50f, ClipSeconds = 1.06f;

        [SerializeField, Range(.8f, 1.8f)] float duration = ClipSeconds;
        RawImage body, effects;
        Text cross;
        bool lost, animating;
        double startedAt;
        float normalized;
        float Duration => Mathf.Clamp(duration, .8f, 1.8f);
        public bool IsFinished => !lost || normalized >= 1f;
        public ChallengeWoodenDeath Variant { get; private set; }

        public void Configure(Font font, bool lost, bool animate, ChallengeWoodenDeath variant, float elapsedSeconds = 0f)
        {
            EnsureVisuals(font);
            this.lost = lost;
            Variant = variant;
            if (float.IsNaN(elapsedSeconds) || float.IsInfinity(elapsedSeconds)) elapsedSeconds = 0;
            elapsedSeconds = Mathf.Max(0, elapsedSeconds);
            startedAt = Time.unscaledTimeAsDouble - elapsedSeconds;
            animating = lost && animate && isActiveAndEnabled && elapsedSeconds < Duration;
            float progress = animating ? elapsedSeconds / Duration : 1f;
            if (animating && !PrepareMotion(progress)) animating = false;
            Present(!lost ? 0f : animating ? progress : 1f);
        }

        /// <summary>Stops the clock and samples only this cell, without firing game events.</summary>
        public void SampleForPreview(float normalized)
        {
            animating = false;
            float progress = lost ? Mathf.Clamp01(normalized) : 0f;
            Present(!lost || PrepareMotion(progress) ? progress : 1f);
        }

        // Keep the sheet out of intact rows and completed attempts. All slots share one resource.
        bool PrepareMotion(float progress)
        {
            if (Frame(progress) > MotionFrames) return true;
            if ((uint)Variant >= CauseCount) return false;
            if (effects.texture != null) return true;
            var sheet = Resources.Load<Texture2D>(MotionPath);
            if (sheet == null || sheet.width != SheetWidth || sheet.height != SheetHeight)
            {
                Debug.LogError("Missing or resized challenge-life-motion atlas. Showing the recorded loss.", this);
                return false;
            }
            effects.texture = sheet;
            return true;
        }

        void Update()
        {
            if (!animating) return;
            float t = Mathf.Clamp01((float)((Time.unscaledTimeAsDouble - startedAt) / Duration));
            if (t >= 1f) animating = false;
            Present(t);
        }

        void OnDisable()
        {
            animating = false;
            if (body != null) Present(lost ? 1f : 0f);
        }

        void EnsureVisuals(Font font)
        {
            if (body == null)
            {
                if (GetComponent<RectMask2D>() == null) gameObject.AddComponent<RectMask2D>();
                body = Child<RawImage>("Wooden body");
                // Same 46 x 60 portrait as the lobby, one unit below the 62 x 72 cell centre.
                body.rectTransform.anchorMin = new Vector2(8f / 62f, 5f / 72f);
                body.rectTransform.anchorMax = new Vector2(54f / 62f, 65f / 72f);
                effects = Child<RawImage>("Wooden death effects");
                cross = Child<Text>("Empty slot X");
                cross.text = "X";
                cross.fontSize = 47;
                cross.fontStyle = FontStyle.Bold;
                cross.alignment = TextAnchor.MiddleCenter;
                cross.color = new Color32(255, 48, 48, 255);
                cross.horizontalOverflow = HorizontalWrapMode.Overflow;
                cross.verticalOverflow = VerticalWrapMode.Overflow;
            }
            cross.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var portrait = WoodenDummyArt.LobbySprite;
            if (portrait == null) return;
            Texture texture = portrait.texture;
            Rect r = portrait.rect;
            body.texture = texture;
            body.uvRect = new Rect(r.x / texture.width, r.y / texture.height, r.width / texture.width, r.height / texture.height);
        }

        T Child<T>(string childName) where T : Graphic
        {
            var go = new GameObject(childName, typeof(RectTransform), typeof(CanvasRenderer));
            go.layer = gameObject.layer;
            var rect = (RectTransform)go.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var graphic = go.AddComponent<T>();
            graphic.raycastTarget = false;
            return graphic;
        }

        // Pose zero uses the real portrait. Samples 1..44 contain the moving body and FX together.
        static int Frame(float progress) => Mathf.FloorToInt(progress * ClipSeconds * FramesPerSecond + .0001f);

        static Rect FrameUV(ChallengeWoodenDeath death, int index)
        {
            int column = index % Columns;
            int row = (int)death * RowsPerDeath + index / Columns;
            // PNG rows run downwards; Unity UVs start at the lower left. Skip the filter gutters.
            return new Rect((column * TileWidth + PadX) / (float)SheetWidth,
                (SheetHeight - (row + 1) * TileHeight + PadY) / (float)SheetHeight,
                (TileWidth - 2 * PadX) / (float)SheetWidth,
                (TileHeight - 2 * PadY) / (float)SheetHeight);
        }

        static float CrossScale(float seconds)
        {
            // Hermite rise, then settle the native glyph at exactly its original size.
            if (seconds >= .994f) return Mathf.SmoothStep(1.105f, 1f, Mathf.InverseLerp(.994f, 1.056f, seconds));
            float t = Mathf.InverseLerp(.895f, .994f, seconds);
            return Mathf.SmoothStep(0f, 1.105f, t) + 7.9f * .099f * t * (1f - t) * (1f - t);
        }

        void Present(float progress)
        {
            normalized = progress;
            int frame = Frame(progress);
            bool moving = frame >= 1 && frame <= MotionFrames;
            bool showCross = frame > MotionFrames;
            body.enabled = frame == 0 && body.texture != null;
            if (moving) effects.uvRect = FrameUV(Variant, frame - 1);
            effects.enabled = moving;
            if (showCross || !lost) effects.texture = null;
            cross.rectTransform.localScale = showCross ? Vector3.one * CrossScale(progress * ClipSeconds) : Vector3.one;
            cross.gameObject.SetActive(showCross);
        }
    }
}
