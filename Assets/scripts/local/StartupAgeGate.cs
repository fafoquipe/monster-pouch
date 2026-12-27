using System;
using System.Collections;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Only these groups are persisted; the exact slider value never leaves this screen.
    public static class StartupAgePolicy
    {
        public static int NormalizeGroup(int value) => value >= 1 && value <= 3 ? value : 0;
        public static bool IsEligibleGroup(int value) => value == 1 || value == 2;
        public static int GroupForSelectedAge(int age) => age < 0 || age > 99 ? 0 : age < 13 ? 3 : age < 16 ? 1 : 2;
        public static int PreserveRestrictions(int saved, int selected)
        {
            saved = NormalizeGroup(saved); selected = NormalizeGroup(selected);
            if (saved == 3 || selected == 3) return 3;
            if (saved == 1 || selected == 1) return 1;
            return selected;
        }
    }

    // A separate overlay is deliberately outside the lobby's swipe/board hierarchy.
    public sealed class StartupAgeGate : MonoBehaviour
    {
        readonly TaskCompletionSource<bool> decision = new TaskCompletionSource<bool>();
        Action<int> persistGroup;
        Action resumePresentation;
        RectTransform safe, viewport, content, card;
        Slider age;
        Button confirm, younger, older;
        Text number, status;
        Font bodyFont, titleFont;
        bool spanish, confirming, resolved;
        int sceneHandle;
        Vector2Int screen;
        Rect safeArea;
        static readonly Color Paper = new Color32(255, 248, 225, 255);
        static readonly Color Ink = new Color32(18, 37, 47, 255);
        static readonly Color Accent = new Color32(255, 204, 104, 255);

        public static Task<bool> WaitForEligibilityAsync(Transform owner)
        {
            if (owner == null) return Task.FromResult(false);
            if (AdMobRewardedProvider.HasEligibleAgeChoice) return Task.FromResult(true);
            var root = new GameObject("Startup age gate", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            root.transform.SetParent(owner, false);
            var gate = root.AddComponent<StartupAgeGate>();
            gate.Initialize(AdMobRewardedProvider.SavedAgeGroup, AdMobRewardedProvider.ConfirmAgeGroup, GameText.Spanish, () => {
                LoadingArtworkScreen.Show();
            });
            return gate.decision.Task;
        }

        void Initialize(int savedGroup, Action<int> saveGroup, bool useSpanish, Action resumeLoading)
        {
            persistGroup = saveGroup; resumePresentation = resumeLoading;
            spanish = useSpanish; sceneHandle = SceneManager.GetActiveScene().handle;
            SceneManager.activeSceneChanged += SceneChanged;
            LoadingArtworkScreen.Current?.Dismiss();
            var canvas = GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32001;
            var scaler = GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(540, 960); scaler.matchWidthOrHeight = .5f;
            bodyFont = Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            titleFont = Resources.Load<Font>("MonsterPouch/UI/Fonts/LilitaOne-Regular") ?? bodyFont;
            var background = Rect(transform, "Background", Vector2.zero, Vector2.one);
            background.gameObject.AddComponent<Image>().color = Ink;
            safe = Rect(background, "Safe area", Vector2.zero, Vector2.one);
            var scroll = safe.gameObject.AddComponent<ScrollRect>(); scroll.horizontal = false; scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 32;
            viewport = Rect(safe, "Viewport", Vector2.zero, Vector2.one);
            viewport.offsetMin = new Vector2(16, 16); viewport.offsetMax = new Vector2(-16, -16);
            viewport.gameObject.AddComponent<RectMask2D>();
            viewport.gameObject.AddComponent<Image>().color = Color.clear;
            content = Rect(viewport, "Content", new Vector2(.5f, 1), new Vector2(.5f, 1)); content.pivot = new Vector2(.5f, 1);
            scroll.viewport = viewport; scroll.content = content;
            card = Rect(content, "Age card", new Vector2(.5f, .5f), new Vector2(.5f, .5f)); card.sizeDelta = new Vector2(480, 680);
            card.gameObject.AddComponent<Image>().color = new Color32(29, 57, 65, 255);
            if (savedGroup == 3) ShowBlocked(); else BuildChoice();
            Layout();
            var events = FindFirstObjectByType<EventSystem>();
            if (events == null) events = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule)).GetComponent<EventSystem>();
            else if (events.GetComponent<InputSystemUIInputModule>() == null)
            {
                var old = events.GetComponent<BaseInputModule>(); if (old != null) Destroy(old);
                events.gameObject.AddComponent<InputSystemUIInputModule>();
            }
            events.SetSelectedGameObject(null);
        }

        void BuildChoice()
        {
            Caption("Brand", "Monsters of Eronya", .04f, .91f, .96f, .98f, 23, Accent);
            Caption("Question", spanish ? "¿Cuántos años tienes?" : "How old are you?", .05f, .77f, .95f, .89f, 35, Paper, true);
            Caption("Explanation", spanish ? "Usaremos sólo tu grupo de edad para configurar tu experiencia." : "We only use your age group to configure your experience.", .07f, .65f, .93f, .77f, 22, Paper);
            number = Caption("Selected age", "—", .24f, .48f, .76f, .65f, 58, Accent, true);
            younger = ActionButton("Decrease age", "−", .06f, .51f, .23f, .62f, () => Adjust(-1));
            older = ActionButton("Increase age", "+", .77f, .51f, .94f, .62f, () => Adjust(1));
            var control = Rect(card, "Age slider", new Vector2(.1f, .36f), new Vector2(.9f, .47f));
            age = control.gameObject.AddComponent<Slider>();
            age.minValue = -1; age.maxValue = 99; age.wholeNumbers = true;
            age.SetValueWithoutNotify(-1); // Sentinel: no age, including 13 or an adult age, is preselected.
            age.direction = Slider.Direction.LeftToRight;
            age.navigation = new Navigation { mode = Navigation.Mode.Horizontal };
            control.gameObject.AddComponent<Image>().color = Color.clear; // Full-height touch target.
            var track = Rect(control, "Track", new Vector2(0, .43f), new Vector2(1, .57f));
            track.gameObject.AddComponent<Image>().color = new Color32(76, 108, 113, 255);
            var handleArea = Rect(control, "Handle area", Vector2.zero, Vector2.one);
            handleArea.offsetMin = new Vector2(22, 0); handleArea.offsetMax = new Vector2(-22, 0);
            // Slider stretches its handle vertically. Keep that rectangle as the
            // generous touch target and give the visible thumb a fixed-size child.
            var handle = Rect(handleArea, "Handle", new Vector2(0, .5f), new Vector2(0, .5f)); handle.sizeDelta = new Vector2(44, 0);
            handle.gameObject.AddComponent<Image>().color = Color.clear;
            var thumb = Rect(handle, "Thumb", new Vector2(.5f, .5f), new Vector2(.5f, .5f)); thumb.sizeDelta = new Vector2(24, 32);
            var handleImage = thumb.gameObject.AddComponent<Image>(); handleImage.color = Accent; handleImage.raycastTarget = false;
            age.handleRect = handle; age.targetGraphic = handleImage;
            age.onValueChanged.AddListener(_ => RefreshSelection());
            Caption("Range start", "—", .06f, .31f, .18f, .36f, 19, Paper);
            Caption("Range end", "99+", .82f, .31f, .94f, .36f, 19, Paper);
            Caption("Slider hint", spanish ? "Desliza o usa − y + para ajustar." : "Slide or use − and + to adjust.", .08f, .23f, .92f, .31f, 21, Paper);
            confirm = ActionButton("Confirm age", spanish ? "CONFIRMAR" : "CONFIRM", .08f, .09f, .92f, .21f, Confirm);
            status = Caption("Age status", "", .07f, .01f, .93f, .085f, 19, Paper);
            RefreshSelection();
        }

        void Adjust(int step)
        {
            if (confirming || resolved || age == null) return;
            age.value = age.value < 0 ? 0 : Mathf.Clamp(age.value + step, -1, 99);
        }
        void RefreshSelection()
        {
            if (number == null || confirm == null) return;
            int selected = Mathf.RoundToInt(age.value);
            number.text = selected < 0 ? "—" : selected == 99 ? "99+" : selected.ToString();
            confirm.interactable = !confirming && StartupAgePolicy.GroupForSelectedAge(selected) != 0;
            status.text = selected < 0 ? (spanish ? "Selecciona tu edad para continuar." : "Select your age to continue.") : "";
        }
        void Confirm()
        {
            if (resolved || confirming || age == null || SceneManager.GetActiveScene().handle != sceneHandle) return;
            int selected = Mathf.RoundToInt(age.value), group = StartupAgePolicy.GroupForSelectedAge(selected);
            if (group == 0) return;
            try { persistGroup(group); }
            catch (Exception)
            {
                status.text = spanish ? "No se pudo guardar. Inténtalo de nuevo." : "Couldn't save. Please try again.";
                return;
            }
            confirming = true; confirm.interactable = younger.interactable = older.interactable = age.interactable = false;
            if (group == 3) { ShowBlocked(); return; }
            StartCoroutine(CompleteAfterRelease());
        }
        IEnumerator CompleteAfterRelease()
        {
            // Let the confirming pointer-up and its click finish while the overlay still owns input.
            yield return null;
            yield return null;
            if (resolved || SceneManager.GetActiveScene().handle != sceneHandle) yield break;
            resolved = true;
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
            gameObject.SetActive(false);
            try { resumePresentation?.Invoke(); }
            finally { decision.TrySetResult(true); Destroy(gameObject); }
        }
        void ShowBlocked()
        {
            foreach (Transform child in card) { child.gameObject.SetActive(false); Destroy(child.gameObject); }
            // No retry, threshold, account action or services on this screen.
            Caption("Unavailable title", spanish ? "No puedes continuar" : "You can't continue", .08f, .58f, .92f, .76f, 35, Paper, true);
            Caption("Unavailable message", spanish ? "Monsters of Eronya no está disponible para tu grupo de edad." : "Monsters of Eronya isn't available for your age group.", .08f, .34f, .92f, .58f, 25, Paper);
            ActionButton("Close age gate", spanish ? "CERRAR" : "CLOSE", .08f, .13f, .92f, .25f, () => Application.Quit());
        }
        void Update()
        {
            if (screen.x != Screen.width || screen.y != Screen.height || safeArea != Screen.safeArea) Layout();
        }
        void Layout()
        {
            if (safe == null) return;
            screen = new Vector2Int(Screen.width, Screen.height); safeArea = Screen.safeArea;
            if (screen.x > 0 && screen.y > 0 && safeArea.width > 0 && safeArea.height > 0)
            {
                safe.anchorMin = new Vector2(safeArea.xMin / screen.x, safeArea.yMin / screen.y);
                safe.anchorMax = new Vector2(safeArea.xMax / screen.x, safeArea.yMax / screen.y);
            }
            Canvas.ForceUpdateCanvases();
            float width = Mathf.Max(1, Mathf.Min(480, viewport.rect.width));
            content.sizeDelta = new Vector2(width, Mathf.Max(680, viewport.rect.height));
            card.sizeDelta = new Vector2(width, 680);
        }
        void SceneChanged(Scene previous, Scene next)
        {
            if (next.handle == sceneHandle) return;
            Cancel(); if (this != null) Destroy(gameObject);
        }
        void Cancel() { if (resolved) return; resolved = true; decision.TrySetResult(false); }
        void OnDisable() => Cancel();
        void OnDestroy() { SceneManager.activeSceneChanged -= SceneChanged; Cancel(); }
        static RectTransform Rect(Transform parent, string name, Vector2 min, Vector2 max)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rect.SetParent(parent, false);
            rect.anchorMin = min; rect.anchorMax = max; rect.offsetMin = rect.offsetMax = Vector2.zero; return rect;
        }
        Text Caption(string name, string text, float left, float bottom, float right, float top, int size, Color color, bool heading = false)
        {
            var label = Rect(card, name, new Vector2(left, bottom), new Vector2(right, top)).gameObject.AddComponent<Text>();
            label.font = heading ? titleFont : bodyFont; label.text = text; label.fontSize = size; label.color = color;
            label.alignment = TextAnchor.MiddleCenter; label.raycastTarget = false;
            label.resizeTextForBestFit = true; label.resizeTextMinSize = 14; label.resizeTextMaxSize = size; return label;
        }
        Button ActionButton(string name, string caption, float left, float bottom, float right, float top, Action action)
        {
            var rect = Rect(card, name, new Vector2(left, bottom), new Vector2(right, top));
            var image = rect.gameObject.AddComponent<Image>(); image.color = Accent;
            var button = rect.gameObject.AddComponent<Button>(); button.targetGraphic = image;
            button.navigation = new Navigation { mode = Navigation.Mode.None }; button.onClick.AddListener(() => { if (!resolved) action(); });
            var colors = button.colors; colors.disabledColor = new Color32(99, 113, 111, 255); button.colors = colors;
            var text = Rect(rect, "Label", Vector2.zero, Vector2.one).gameObject.AddComponent<Text>();
            text.font = titleFont; text.text = caption; text.fontSize = 28; text.color = Ink;
            text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false; return button;
        }
    }
}
