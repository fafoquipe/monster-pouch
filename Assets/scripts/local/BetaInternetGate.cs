#if ERONYA_BOT_BETA
using System;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Only inspect Android's default network. No requests, account or server dependency.
    internal sealed class BetaInternetPolicy
    {
        readonly Func<bool> probe;
        double nextCheck;
        public bool Blocking { get; private set; }

        public BetaInternetPolicy(Func<bool> probe) { this.probe = probe; }

        public static bool HasInternet(Func<int, bool> hasCapability)
        {
            const int Internet = 12, Validated = 16; // android.net.NetworkCapabilities
            return hasCapability != null && hasCapability(Internet) && hasCapability(Validated);
        }

        public bool Refresh(double now, bool canInterrupt, bool force)
        {
            if (!canInterrupt)
            {
                // Never keep or show a blocking surface over a running match.
                nextCheck = 0;
                Blocking = false;
                return false;
            }
            if (!force && now < nextCheck) return !Blocking;
            try { Blocking = probe == null || !probe(); }
            catch (Exception) { Blocking = true; } // Missing permission, network handoff or JNI failure.
            nextCheck = now + (Blocking ? 1.5 : 3);
            return !Blocking;
        }
    }

    [DefaultExecutionOrder(-30000)]
    [DisallowMultipleComponent]
    public sealed class BetaInternetGate : MonoBehaviour
    {
        static BetaInternetGate current;
        BetaInternetPolicy policy;
        Func<bool> canInterrupt;
        TaskCompletionSource<bool> startup;
        bool paused;
        GameObject surface;
        CanvasScaler scaler;
        RectTransform safe;
        Button retry;
        Text title, message, status, action;
        Vector2Int screen;
        Rect safeArea;

        public bool Blocking => policy != null && policy.Blocking;
#if UNITY_EDITOR
        // Editor tests opt in per instance. This hook does not exist in Android builds.
        public Func<bool> EditorProbe { private get; set; }
#endif

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession() => current = null;

        public Task WaitForStartupAsync(Func<bool> canInterrupt)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            policy ??= new BetaInternetPolicy(AndroidInternet);
#elif UNITY_EDITOR
            if (EditorProbe == null) return Task.CompletedTask;
            policy ??= new BetaInternetPolicy(EditorProbe);
#else
            return Task.CompletedTask;
#endif
#if UNITY_ANDROID || UNITY_EDITOR
            this.canInterrupt = canInterrupt;
            current = this;
            if (Refresh(true)) return Task.CompletedTask;
            startup ??= new TaskCompletionSource<bool>();
            return startup.Task;
#endif
        }

        public static bool VerifyEntry()
        {
            if (current != null) return current.isActiveAndEnabled && current.Refresh(true);
#if UNITY_ANDROID && !UNITY_EDITOR
            return false;
#else
            return true;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static bool AndroidInternet()
        {
            using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
            using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
            if (activity == null) return false;
            using var manager = activity.Call<AndroidJavaObject>("getSystemService", "connectivity");
            if (manager == null) return false;
            using var network = manager.Call<AndroidJavaObject>("getActiveNetwork");
            if (network == null) return false;
            using var caps = manager.Call<AndroidJavaObject>("getNetworkCapabilities", network);
            return caps != null && BetaInternetPolicy.HasInternet(id => caps.Call<bool>("hasCapability", id));
        }
#endif

        void Update()
        {
            if (policy == null || paused) return;
            Refresh(false);
            if (!Blocking) return;
            if (screen.x != Screen.width || screen.y != Screen.height || safeArea != Screen.safeArea) Layout();
            FocusRetry();
        }

        bool Refresh(bool force)
        {
            if (paused || !isActiveAndEnabled) return false;
            bool permitted = policy.Refresh(Time.realtimeSinceStartupAsDouble, canInterrupt == null || canInterrupt(), force);
            if (Blocking)
            {
                if (surface == null) Build();
                if (!surface.activeSelf) Show();
            }
            else if (surface != null && surface.activeSelf) Hide();
            if (permitted && startup != null)
            {
                var ready = startup;
                startup = null;
                ready.TrySetResult(true);
            }
            return permitted;
        }

        void OnApplicationPause(bool value)
        {
            paused = value;
            if (!paused && policy != null) Refresh(true);
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused && policy != null) Refresh(true);
        }

        void OnEnable() { if (policy != null) Refresh(true); }
        void OnDisable() { if (surface != null) Hide(); }
        void OnDestroy()
        {
            if (current == this) current = null;
            if (surface != null) Destroy(surface);
            startup?.TrySetResult(false); // Owner checks its lifetime after every await.
        }

        void Show()
        {
            bool es = GameText.Spanish;
            title.text = es ? "Sin conexión" : "You're offline";
            message.text = es ? "Conéctate a una red Wi-Fi o activa los datos móviles para continuar."
                              : "Connect to Wi-Fi or turn on mobile data to continue.";
            status.text = es ? "Volveremos a intentarlo automáticamente." : "We'll keep trying automatically.";
            action.text = es ? "REINTENTAR" : "RETRY";
            Layout();
            surface.SetActive(true);
            FocusRetry();
        }

        void FocusRetry()
        {
            var events = EventSystem.current;
            if (events != null && !events.alreadySelecting && events.currentSelectedGameObject != retry.gameObject)
                events.SetSelectedGameObject(retry.gameObject);
        }

        void Hide()
        {
            var events = EventSystem.current;
            if (events != null && !events.alreadySelecting && retry != null && events.currentSelectedGameObject == retry.gameObject)
                events.SetSelectedGameObject(null);
            surface.SetActive(false);
        }

        void Layout()
        {
            screen = new Vector2Int(Mathf.Max(1, Screen.width), Mathf.Max(1, Screen.height));
            safeArea = Screen.safeArea;
            var bounds = safeArea.width > 0 && safeArea.height > 0 ? safeArea : new Rect(0, 0, screen.x, screen.y);
            safe.anchorMin = new Vector2(bounds.xMin / screen.x, bounds.yMin / screen.y);
            safe.anchorMax = new Vector2(bounds.xMax / screen.x, bounds.yMax / screen.y);
            scaler.scaleFactor = Mathf.Min(bounds.width / 540f, bounds.height / 580f);
        }

        void Build()
        {
            // The age screen and lobby have not necessarily created their input system yet.
            var events = FindFirstObjectByType<EventSystem>();
            if (events == null)
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            else if (events.GetComponent<BaseInputModule>() == null)
                events.gameObject.AddComponent<InputSystemUIInputModule>();
            surface = new GameObject("Beta Internet gate", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            surface.SetActive(false);
            surface.transform.SetParent(transform, false);
            var canvas = surface.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32767;
            scaler = surface.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            Color ink = new Color32(12, 30, 44, 255), paper = new Color32(255, 248, 223, 255);
            Color gold = new Color32(255, 204, 99, 255), mint = new Color32(145, 236, 220, 255);
            var body = Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var heading = Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular") ?? body;
            var shield = Element(surface.transform, "Input shield");
            shield.gameObject.AddComponent<Image>().color = ink;
            safe = Element(shield, "Safe area");
            var card = Element(safe, "Connection card", -42, 470, 368);
            card.gameObject.AddComponent<Image>().color = new Color32(26, 59, 70, 255);
            FactionCardContour.Configure(card, new Color32(52, 105, 116, 255), false);
            var logo = Element(safe, "Eronya", 184, 326, 152).gameObject.AddComponent<Image>();
            logo.sprite = Resources.Load<Sprite>(LoadingArtworkScreen.LogoResourcePath);
            logo.preserveAspect = true;
            logo.enabled = logo.sprite != null;
            logo.raycastTarget = false;
            title = Caption(card, "Title", 108, 62, 46, heading, paper);
            message = Caption(card, "Message", 32, 90, 25, body, paper);
            status = Caption(card, "Automatic retry", -34, 48, 19, body, mint);
            var hit = Element(card, "Retry", -112, 342, 78);
            hit.gameObject.AddComponent<Image>().color = gold;
            retry = hit.gameObject.AddComponent<Button>();
            retry.navigation = new Navigation { mode = Navigation.Mode.None };
            retry.onClick.AddListener(() => Refresh(true));
            action = Caption(hit, "Label", 0, 60, 30, heading, ink);
            RetroButtonMotion.Attach(hit, retry, gold);
        }

        static RectTransform Element(Transform parent, string name, float y = 0, float width = 0, float height = 0)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
            rect.SetParent(parent, false);
            if (width > 0)
            {
                rect.anchoredPosition = new Vector2(0, y);
                rect.sizeDelta = new Vector2(width, height);
            }
            else
            {
                rect.anchorMin = Vector2.zero;
                rect.anchorMax = Vector2.one;
                rect.offsetMin = rect.offsetMax = Vector2.zero;
            }
            return rect;
        }

        static Text Caption(RectTransform parent, string name, float y, int height, int size, Font font, Color color)
        {
            var label = Element(parent, name, y, parent.sizeDelta.x - 44, height).gameObject.AddComponent<Text>();
            label.alignment = TextAnchor.MiddleCenter;
            label.font = font;
            label.fontSize = size;
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 16;
            label.resizeTextMaxSize = size;
            label.color = color;
            label.raycastTarget = false;
            return label;
        }
    }
}
#endif
