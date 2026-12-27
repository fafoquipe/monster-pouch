using UnityEngine;

namespace MonsterPouch.Local
{
    // Native geometry arrives on Android's UI thread. Only a scalar crosses
    // threads; Unity controls and canvas layout stay on the Unity thread.
    internal static class AndroidGameWindow
    {
#if UNITY_ANDROID && !UNITY_EDITOR && !ERONYA_BOT_BETA
        static volatile int overlap = -1;
        sealed class Insets : AndroidJavaProxy
        {
            public Insets() : base("java.util.function.IntConsumer") { }

            [UnityEngine.Scripting.Preserve]
            public void accept(int value) { overlap = value; }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var window = new AndroidJavaClass("com.eronya.ui.EronyaWindow"))
                    window.CallStatic("install", activity, new Insets());
            }
            catch (AndroidJavaException)
            {
                overlap = -1;
                Debug.LogWarning("[Eronya] Using Unity keyboard area.");
            }
        }
#endif

        internal static float KeyboardPixels(int renderHeight)
        {
#if UNITY_ANDROID && !UNITY_EDITOR && !ERONYA_BOT_BETA
            int measured = overlap;
            if (measured >= 0) return Mathf.Round(renderHeight * (measured / 100000f));
#endif
            Rect area = TouchScreenKeyboard.area;
            return TouchScreenKeyboard.visible && area.height > 0 ? Mathf.Clamp(area.yMax, 0, renderHeight) : 0;
        }
    }
}
