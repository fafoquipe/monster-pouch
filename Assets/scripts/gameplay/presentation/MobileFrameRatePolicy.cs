using UnityEngine;

namespace MonsterPouch.Gameplay.Presentation
{
    // One runtime writer. Active play retains the requested target. A suspended
    // or unfocused player that continues running need not render at gameplay rate.
    // This policy never changes simulation timing or visual quality.
    public static class MobileFrameRatePolicy
    {
        public const int DefaultTarget = 60;
        static bool initialized;
        static MobileFrameRateBudget budget = new MobileFrameRateBudget();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession() { initialized = false; budget = new MobileFrameRateBudget(); }
        public static void Initialize() { if (!initialized) SetTarget(DefaultTarget); }
        public static void SetTarget(int target)
        { initialized = true; budget.SetTarget(target); Apply(); }

        internal static void SetFocused(bool focused) { budget.SetFocused(focused); Apply(); }
        internal static void SetPaused(bool paused) { budget.SetPaused(paused); Apply(); }
        public static void MenuFrame(bool quiet,float delta)
        {
            if (budget.MenuFrame(quiet,delta)) Apply();
        }
        static void Apply()
        {
            if (initialized && Application.targetFrameRate != budget.EffectiveTarget)
                Application.targetFrameRate = budget.EffectiveTarget;
        }
    }

    public sealed class MobileFrameRateBudget
    {
        public const int BackgroundTarget = 15;
        int requested = MobileFrameRatePolicy.DefaultTarget;
        bool focused = true, paused;
        float quietSeconds;
        int Limit(int cap)=>requested>0 && requested<cap ? requested : cap;
        public int EffectiveTarget => !focused || paused ? Limit(BackgroundTarget) :
            quietSeconds>=8f ? Limit(30) : requested;
        public bool MenuFrame(bool quiet,float delta)
        {
            int before=EffectiveTarget;
            if (!quiet || !focused || paused) quietSeconds=0;
            else if (delta>0 && quietSeconds<8f) quietSeconds+=Mathf.Min(.25f,delta);
            return before!=EffectiveTarget;
        }
        public void SetTarget(int target) { requested = target; }
        public void SetFocused(bool value) { focused = value; if(!focused)quietSeconds=0; }
        public void SetPaused(bool value) { paused = value; if(paused)quietSeconds=0; }
    }

    public sealed class MobileFrameRateLifecycle : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            var owner = new GameObject("Android frame budget");
            DontDestroyOnLoad(owner);
            owner.AddComponent<MobileFrameRateLifecycle>();
            MobileFrameRatePolicy.SetFocused(Application.isFocused);
#endif
        }
        void OnApplicationFocus(bool focused) { MobileFrameRatePolicy.SetFocused(focused); }
        void OnApplicationPause(bool paused) { MobileFrameRatePolicy.SetPaused(paused); }
    }
}
