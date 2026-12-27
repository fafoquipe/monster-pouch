using System;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Only the owner can release preparation, after the illustrated board has left the screen.
    public sealed class RoundAnnouncement : MonoBehaviour
    {
        public const float EnterSeconds = .18f, HoldSeconds = 1.20f, ExitSeconds = .22f;
        public const float Duration = EnterSeconds + HoldSeconds + ExitSeconds;
        [Min(0)] public float EnterDuration = EnterSeconds, HoldDuration = HoldSeconds, ExitDuration = ExitSeconds;
        [Range(0, 1)] public float RiseFraction = .22f, EntryScale = .84f;
        RectTransform ribbon;
        CanvasGroup group;
        Text title;
        Outline outline;
        Rect viewport = new Rect(0, 0, 1, 1), lastSafe;
        Vector2Int lastSize;
        Vector2 resting;
        float aspect, travel, hold = HoldSeconds;
        double shownAt;
        Action completed;
        public bool Visible => gameObject.activeSelf;
        public string Title => title != null ? title.text : "";
        public int PresentationCount { get; private set; }
        public float PresentationDuration => Mathf.Max(0, EnterDuration) + hold + Mathf.Max(0, ExitDuration);

        public static RoundAnnouncement Create(Transform parent)
        {
            var root = new GameObject("Round announcement", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(parent, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 29950;
            root.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            var view = root.AddComponent<RoundAnnouncement>();
            var plate = new GameObject("Round announcement ribbon", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
            plate.transform.SetParent(root.transform, false);
            var artwork = plate.GetComponent<Image>();
            artwork.sprite = Resources.Load<Sprite>("MonsterPouch/UI/Lobby/RoundBoard");
            artwork.preserveAspect = true;
            artwork.raycastTarget = false;
            artwork.enabled = artwork.sprite != null;
            view.aspect = artwork.sprite != null ? artwork.sprite.rect.width / artwork.sprite.rect.height : 3f;
            view.ribbon = artwork.rectTransform;
            view.ribbon.anchorMin = view.ribbon.anchorMax = Vector2.zero;
            view.group = plate.GetComponent<CanvasGroup>();
            view.group.blocksRaycasts = view.group.interactable = false;

            var label = new GameObject("Round announcement title", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(plate.transform, false);
            view.title = label.GetComponent<Text>();
            view.title.font = Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular")
                ?? Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            view.title.color = new Color32(255, 241, 195, 255);
            view.title.alignment = TextAnchor.MiddleCenter;
            view.title.alignByGeometry = true;
            view.title.resizeTextForBestFit = true;
            view.title.supportRichText = false;
            view.title.raycastTarget = false;
            // The horns sit above the frame. Center the type on the inset between the rivets.
            var rect = view.title.rectTransform;
            rect.anchorMin = new Vector2(.16f, .13f);
            rect.anchorMax = new Vector2(.84f, .77f);
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            view.outline = label.AddComponent<Outline>();
            view.outline.effectColor = new Color32(6, 29, 37, 230);
            root.SetActive(false);
            return view;
        }

        public void SetViewport(Rect normalized)
        {
            if (viewport == normalized) return;
            viewport = normalized;
            if (Visible) Layout();
        }

        public void Show(int round, Action onCompleted = null, float? holdOverride = null)
        {
            if (round < 2) return;
            completed = onCompleted;
            title.text = "ROUND " + round;
            PresentationCount++;
            hold = Mathf.Max(0, holdOverride ?? HoldDuration);
            gameObject.SetActive(true);
            Layout();
            shownAt = Time.realtimeSinceStartupAsDouble;
            Paint(0);
        }

        void Layout()
        {
            lastSize = new Vector2Int(Screen.width, Screen.height);
            lastSafe = Screen.safeArea;
            var safe = lastSafe.width > 0 && lastSafe.height > 0 ? lastSafe : new Rect(0, 0, Screen.width, Screen.height);
            float left = Mathf.Max(safe.xMin, viewport.xMin * Screen.width);
            float right = Mathf.Min(safe.xMax, viewport.xMax * Screen.width);
            float bottom = Mathf.Max(safe.yMin, viewport.yMin * Screen.height);
            float top = Mathf.Min(safe.yMax, viewport.yMax * Screen.height);
            float width = Mathf.Max(1, right - left), height = Mathf.Max(1, top - bottom);
            // Leave room for the entire pop and upward exit below the battle HUD.
            float h = Mathf.Min(width * .74f / aspect, height * .30f);
            travel = h * Mathf.Clamp01(RiseFraction);
            resting = new Vector2((left + right) * .5f, top - h * .57f - travel);
            ribbon.sizeDelta = new Vector2(h * aspect, h);
            ribbon.anchoredPosition = resting;
            int fontSize = Mathf.Max(1, Mathf.RoundToInt(h * .47f));
            title.fontSize = title.resizeTextMaxSize = fontSize;
            title.resizeTextMinSize = Mathf.Min(12, fontSize);
            float stroke = Mathf.Max(1, h * .022f);
            outline.effectDistance = new Vector2(stroke, -stroke);
        }

        void Update()
        {
            if (lastSize.x != Screen.width || lastSize.y != Screen.height || lastSafe != Screen.safeArea) Layout();
            float age = (float)(Time.realtimeSinceStartupAsDouble - shownAt);
            if (age >= PresentationDuration)
            {
                var callback = completed;
                Hide();
                callback?.Invoke();
                return;
            }
            Paint(age);
        }

        void Paint(float age)
        {
            float enter = Mathf.SmoothStep(0, 1, age / Mathf.Max(.001f, EnterDuration));
            float exit = Mathf.SmoothStep(0, 1, (age - Mathf.Max(0, EnterDuration) - hold) / Mathf.Max(.001f, ExitDuration));
            group.alpha = enter * (1 - exit);
            ribbon.anchoredPosition = resting + Vector2.up * ((1 - enter + exit) * travel);
            float scale = enter < .7f
                ? Mathf.Lerp(Mathf.Clamp01(EntryScale), 1.04f, enter / .7f)
                : Mathf.Lerp(1.04f, 1f, (enter - .7f) / .3f);
            ribbon.localScale = Vector3.one * Mathf.Lerp(scale, .94f, exit);
        }

        public void Hide() { completed = null; gameObject.SetActive(false); }
        void OnDisable() { completed = null; }
    }
}
