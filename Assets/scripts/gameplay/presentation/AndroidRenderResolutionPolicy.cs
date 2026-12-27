using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // Presentation only: sustained missed frames reduce the pixel budget, never the
    // simulation clock, animation time, portrait composition or target frame rate.
    public sealed class AndroidRenderResolutionPolicy : MonoBehaviour
    {
        readonly RenderResolutionBudget budget = new RenderResolutionBudget();
        float resumeAfter;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var owner = new GameObject("Android render budget");
            DontDestroyOnLoad(owner);
            owner.AddComponent<AndroidRenderResolutionPolicy>();
#endif
        }

        void Awake() { resumeAfter = Time.realtimeSinceStartup + 12f; }
        void OnApplicationPause(bool paused) { ResetWindow(); }
        void OnApplicationFocus(bool focused) { ResetWindow(); }
        void ResetWindow()
        {
            budget.Reset();
            resumeAfter = Time.realtimeSinceStartup + 8f;
        }

        void Update()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Time.realtimeSinceStartup < resumeAfter || !Application.isFocused ||
                Application.targetFrameRate < 50 || Screen.width <= 0 || Screen.height <= 0)
                return;
            if (!budget.Observe(Time.unscaledDeltaTime, Screen.width, Screen.height, out var size)) return;
            Screen.SetResolution(size.x, size.y, Screen.fullScreenMode);
            // Resizing is deferred by Unity; ignore its transient frames and keep a
            // long cooldown. Resolution only decreases once sustained pressure returns.
            resumeAfter = Time.realtimeSinceStartup + 8f;
#if DEVELOPMENT_BUILD
            Debug.Log("[MoE.Performance] Render budget " + size.x + "x" + size.y);
#endif
#endif
        }
    }

    public sealed class RenderResolutionBudget
    {
        public const int MinimumShortEdge = 720;
        const float WindowSeconds = 3f;
        const float SlowFrameSeconds = 1f / 45f;
        float seconds;
        int frames, slowWindows;

        public void Reset() { seconds = 0; frames = 0; slowWindows = 0; }

        public bool Observe(float frameSeconds, int width, int height, out Vector2Int next)
        {
            next = new Vector2Int(width, height);
            // Loading, suspension, a debugger and isolated stalls are not a reason
            // to permanently reduce image detail for the remainder of the session.
            if (float.IsNaN(frameSeconds) || float.IsInfinity(frameSeconds) || frameSeconds <= 0 ||
                frameSeconds > .1f || width <= 0 || height <= 0)
            { Reset(); return false; }
            seconds += frameSeconds;
            frames++;
            if (seconds < WindowSeconds) return false;
            float average = seconds / frames;
            seconds = 0; frames = 0;
            slowWindows = average > SlowFrameSeconds ? slowWindows + 1 : 0;
            if (slowWindows < 2 || Mathf.Min(width, height) <= MinimumShortEdge) return false;
            float scale = Mathf.Max((float)MinimumShortEdge / Mathf.Min(width, height),
                Mathf.Min(.85f, Mathf.Sqrt((1f / 60f) / average)));
            next = new Vector2Int(Mathf.Max(1, Mathf.RoundToInt(width * scale)),
                Mathf.Max(1, Mathf.RoundToInt(height * scale)));
            Reset();
            return next.x < width && next.y < height;
        }
    }
}
