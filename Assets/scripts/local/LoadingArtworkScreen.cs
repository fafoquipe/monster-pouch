using MonsterPouch.Gameplay.Presentation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    // Presentation only: the existing scene chooses lobby, starter selection or tutorial.
    public sealed class LoadingArtworkScreen : MonoBehaviour
    {
        public const string ResourcePath = "MonsterPouch/UI/Branding/Fafo/eronya-loading-immersive-v4";
        public const string LogoResourcePath = "MonsterPouch/UI/Branding/Fafo/eronya-logo-smooth-v1";
        public const float MinimumDisplaySeconds = FafoStudioIntro.Duration + StartupLoadingProgress.MinimumVisibleSeconds;
        public const float FadeSeconds = .65f;
        const float MaximumPresentationStep = .1f;
        const string MainScenePath = "Assets/Scenes/main-scene.unity";
        static LoadingArtworkScreen current;
        CanvasGroup group, loadingContent;
        RectTransform artwork;
        Image branding;
        Text loadingLabel;
        LoadingProgressGraphic progressGraphic;
        readonly StartupLoadingProgress progress=new StartupLoadingProgress();
        Material artworkReveal,logoReveal;
        bool connectionUnavailable;
        FafoStudioIntro studioIntro;
        StartupMusicPlayer startupMusic;
        Sprite suppliedArtwork;
        LocalGameUI owner;
        bool tracksOwner, completeRequested, presentedFirstFrame, applicationPaused;
        int sceneHandle, readyFrame;
        float visibleAge;
        EventSystem inputEvents;
        bool savedNavigation;
        CanvasGroup ownerInput;
        bool addedOwnerInput, savedInteractable, savedRaycasts;
        Vector2Int lastScreen;
        Rect lastSafeArea;

        public static LoadingArtworkScreen Current => current;
        public static bool IsBlocking => current != null && current.isActiveAndEnabled;
        public bool IsFading => completeRequested;
        public bool ConnectionUnavailable
        {
            get=>connectionUnavailable;
            set { if(!completeRequested)connectionUnavailable=value; }
        }
        public int DisplayedPercentage=>progress.Percentage;
        public float ExitBlurAmount=>progress.Fade;
        public float Opacity => group != null ? group.alpha : 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetSession()
        {
            // Also release a surviving object when Enter Play Mode skips domain/scene reload.
            if (current != null) current.Dismiss();
            current = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeFirstScene()
        {
            // An Editor session may start in a tooling/test scene, where no game startup is occurring.
            if (Application.isEditor && SceneManager.GetActiveScene().path != MainScenePath) return;
            Show();
        }

        public static LoadingArtworkScreen Show()
        {
            if (current != null && current.isActiveAndEnabled) return current;
            var sprite = Resources.Load<Sprite>(ResourcePath);
            if (sprite == null)
            {
                Debug.LogError("The supplied loading artwork is missing: " + ResourcePath);
                return null;
            }
            var root = new GameObject("Loading artwork overlay", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler),
                typeof(GraphicRaycaster), typeof(CanvasGroup));
            DontDestroyOnLoad(root);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            canvas.pixelPerfect = true;
            root.GetComponent<CanvasScaler>().uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            var screen = root.AddComponent<LoadingArtworkScreen>();
            current = screen;
            screen.group = root.GetComponent<CanvasGroup>();
            screen.group.alpha = 1;
            screen.group.blocksRaycasts = true;
            screen.group.interactable = true;
            screen.suppliedArtwork = sprite;
            var background = MakeImage(root.transform, "Loading artwork background");
            background.color = new Color32(11, 30, 29, 255);
            background.raycastTarget = true;
            background.rectTransform.anchorMin = Vector2.zero;
            background.rectTransform.anchorMax = Vector2.one;
            background.rectTransform.offsetMin = background.rectTransform.offsetMax = Vector2.zero;
            var content=new GameObject("Loading artwork content",typeof(RectTransform),typeof(CanvasGroup));
            content.transform.SetParent(root.transform,false);
            var contentRect=(RectTransform)content.transform;contentRect.anchorMin=Vector2.zero;contentRect.anchorMax=Vector2.one;
            contentRect.offsetMin=contentRect.offsetMax=Vector2.zero;
            screen.loadingContent=content.GetComponent<CanvasGroup>();screen.loadingContent.alpha=0;
            var image = MakeImage(content.transform, "Loading artwork image");
            image.sprite = sprite;
            image.preserveAspect = true;
            image.raycastTarget = false;
            screen.artwork = image.rectTransform;
            screen.artwork.anchorMin = screen.artwork.anchorMax = Vector2.zero;
            screen.artwork.pivot = Vector2.zero;
            screen.branding = MakeImage(content.transform, "Loading artwork logo");
            screen.branding.sprite = Resources.Load<Sprite>(LogoResourcePath);
            screen.branding.preserveAspect = true;
            screen.branding.raycastTarget = false;
            screen.branding.rectTransform.anchorMin = screen.branding.rectTransform.anchorMax = Vector2.zero;
            screen.branding.rectTransform.pivot = Vector2.zero;
            var progressObject=new GameObject("Startup progress bar",typeof(RectTransform),typeof(CanvasRenderer),typeof(LoadingProgressGraphic));
            progressObject.transform.SetParent(content.transform,false);
            screen.progressGraphic=progressObject.GetComponent<LoadingProgressGraphic>();
            screen.progressGraphic.raycastTarget=false;
            screen.progressGraphic.rectTransform.anchorMin=screen.progressGraphic.rectTransform.anchorMax=Vector2.zero;
            var revealShader=Resources.Load<Shader>("MonsterPouch/UI/Branding/Fafo/LoadingSoftReveal");
            if(revealShader!=null)
            {
                screen.artworkReveal=new Material(revealShader){name="Loading artwork reveal",hideFlags=HideFlags.DontSave};
                screen.logoReveal=new Material(revealShader){name="Loading logo reveal",hideFlags=HideFlags.DontSave};
                image.material=screen.artworkReveal;screen.branding.material=screen.logoReveal;
            }
            var labelObject = new GameObject("Loading status", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
            labelObject.transform.SetParent(content.transform, false);
            screen.loadingLabel = labelObject.GetComponent<Text>();
            screen.loadingLabel.font = Resources.Load<Font>("MonsterPouch/UI/Fonts/Lato-Bold") ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            screen.loadingLabel.fontStyle = FontStyle.Bold;
            screen.loadingLabel.alignment = TextAnchor.MiddleCenter;
            screen.loadingLabel.raycastTarget = false;
            screen.loadingLabel.color = new Color32(255, 249, 226, 255);
            screen.loadingLabel.text="0%";
            var labelOutline=labelObject.AddComponent<Outline>();labelOutline.effectColor=new Color32(8,23,38,255);labelOutline.effectDistance=new Vector2(1,-1);
            screen.loadingLabel.rectTransform.anchorMin = screen.loadingLabel.rectTransform.anchorMax = Vector2.zero;
            screen.studioIntro = FafoStudioIntro.Create(root.transform);
            screen.startupMusic=root.AddComponent<StartupMusicPlayer>();
            screen.startupMusic.Configure();
            screen.Layout();
            screen.BlockNavigation();
            SceneManager.sceneUnloaded += screen.SceneUnloaded;
            return screen;
        }

        public static void RevealReadyView(LocalGameUI readyOwner)
        {
            if (readyOwner == null) return;
            var screen = current;
            if (screen == null) return;
            screen.owner = readyOwner;
            screen.tracksOwner = true;
            screen.sceneHandle = readyOwner.gameObject.scene.handle;
            screen.BlockOwnerInput();
            screen.CompleteLoading();
        }

        public void CompleteLoading()
        {
            if (completeRequested) return;
            completeRequested = true;
            readyFrame = Time.frameCount;
            connectionUnavailable=false;
        }

        static Image MakeImage(Transform parent, string name)
        {
            var child = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            child.transform.SetParent(parent, false);
            return child.GetComponent<Image>();
        }

        // Backgrounds cover the physical screen, including notches. Only UI uses the safe area.
        public static Rect CoverArtwork(Vector2 screen, Vector2 source)
        {
            screen = new Vector2(Mathf.Max(1, screen.x), Mathf.Max(1, screen.y));
            source = new Vector2(Mathf.Max(1, source.x), Mathf.Max(1, source.y));
            // Fill portrait phones. In landscape retain the entire battle instead of cropping its actors.
            float scale = screen.x <= screen.y ? Mathf.Max(screen.x / source.x, screen.y / source.y)
                : Mathf.Min(screen.x / source.x, screen.y / source.y);
            return new Rect((screen - source * scale) * .5f, source * scale);
        }

        // UGUI rounds the rect before preserveAspect. Give it integer bounds that
        // still contain the ideal frame after uniform aspect fitting (pivot stays zero).
        static Rect AlignArtworkToPixels(Rect fit, Vector2 source)
        {
            var position = new Vector2(Mathf.Floor(fit.xMin), Mathf.Floor(fit.yMin));
            float aspect = source.x / source.y;
            float height = Mathf.Ceil(Mathf.Max(fit.yMax - position.y, (fit.xMax - position.x) / aspect));
            return new Rect(position, new Vector2(Mathf.Ceil(height * aspect), height));
        }

        void Layout()
        {
            lastScreen = new Vector2Int(Screen.width, Screen.height);
            lastSafeArea = Screen.safeArea;
            Rect fit = AlignArtworkToPixels(CoverArtwork(lastScreen, suppliedArtwork.rect.size), suppliedArtwork.rect.size);
            artwork.anchoredPosition = fit.position;
            artwork.sizeDelta = fit.size;
            if (branding != null)
            {
                Rect safe = PortraitViewport.NormalizeSafeArea(lastScreen, lastSafeArea);
                float shortSide = Mathf.Min(safe.width, safe.height);
                float width = shortSide * .69f;
                branding.rectTransform.sizeDelta = new Vector2(width, width * branding.sprite.rect.height / branding.sprite.rect.width);
                branding.rectTransform.anchoredPosition = new Vector2(safe.center.x - width * .5f, safe.yMax - shortSide * .025f - branding.rectTransform.sizeDelta.y);
            }
            Rect safeText = PortraitViewport.NormalizeSafeArea(lastScreen, lastSafeArea);
            float textScale = Mathf.Min(safeText.width, safeText.height);
            loadingLabel.fontSize = Mathf.Max(12, Mathf.RoundToInt(textScale * .043f));
            loadingLabel.rectTransform.sizeDelta = new Vector2(safeText.width * .86f, textScale * (36f/540));
            loadingLabel.rectTransform.anchoredPosition = new Vector2(safeText.center.x, safeText.yMin + textScale * .11f);
            progressGraphic.rectTransform.sizeDelta=loadingLabel.rectTransform.sizeDelta;
            progressGraphic.rectTransform.anchoredPosition=loadingLabel.rectTransform.anchoredPosition;
            studioIntro?.Layout(lastScreen, lastSafeArea);
        }

        void LateUpdate()
        {
            if (group == null || applicationPaused) return;
            if (tracksOwner && (owner == null || !owner.isActiveAndEnabled)) { Dismiss(); return; }
            BlockNavigation();
            if (lastScreen.x != Screen.width || lastScreen.y != Screen.height || lastSafeArea != Screen.safeArea) Layout();
            // The first delta can include scene loading before this Canvas was ever drawn.
            // Keep that first frame fully opaque, then count only presentation time.
            if (!presentedFirstFrame) { presentedFirstFrame = true; return; }
            // Loading stalls and resuming the app must not swallow the hold or the fade.
            float step = Mathf.Min(Time.unscaledDeltaTime, MaximumPresentationStep);
            visibleAge += step;
            if (studioIntro != null && studioIntro.gameObject.activeSelf) studioIntro.Present(visibleAge);
            if(visibleAge<FafoStudioIntro.Duration)return;
            // Present(Duration) has hidden the emblem and backdrop before showing the next view.
            loadingContent.alpha=1;
            float barStep=Mathf.Min(step,visibleAge-FafoStudioIntro.Duration);
            bool destinationReady=completeRequested && Time.frameCount>readyFrame+1;
            progress.Tick(barStep,destinationReady,connectionUnavailable);
            progressGraphic.Progress=progress.Progress;
            loadingLabel.text=progress.Percentage+"%";
            float reveal=Mathf.SmoothStep(0,1,progress.Fade);
            float blur=4.5f*reveal*Mathf.Min(lastScreen.x,lastScreen.y)/540f;
            SetBlur(artworkReveal,artwork,blur);
            SetBlur(logoReveal,branding.rectTransform,blur);
            group.alpha=1-reveal;
            startupMusic?.Present(visibleAge,group.alpha);
            if(progress.Finished)Dismiss();
        }

        void OnApplicationPause(bool paused)
        {
            applicationPaused=paused;
            // The first resume delta may include time spent in the background.
            if(!paused)presentedFirstFrame=false;
        }

        static void SetBlur(Material material,RectTransform rect,float radius)
        {
            if(material==null)return;
            material.SetVector("_BlurStep",new Vector4(radius/Mathf.Max(1,rect.rect.width),radius/Mathf.Max(1,rect.rect.height),0,0));
        }

        void BlockOwnerInput()
        {
            if (ownerInput != null || owner == null || owner.CanvasRoot == null) return;
            ownerInput = owner.CanvasRoot.GetComponent<CanvasGroup>();
            addedOwnerInput = ownerInput == null;
            if (addedOwnerInput) ownerInput = owner.CanvasRoot.gameObject.AddComponent<CanvasGroup>();
            savedInteractable = ownerInput.interactable;
            savedRaycasts = ownerInput.blocksRaycasts;
            ownerInput.interactable = false;
            ownerInput.blocksRaycasts = false;
        }

        void BlockNavigation()
        {
            if (inputEvents == EventSystem.current) return;
            if (inputEvents != null) inputEvents.sendNavigationEvents = savedNavigation;
            inputEvents = EventSystem.current;
            if (inputEvents == null) return;
            savedNavigation = inputEvents.sendNavigationEvents;
            inputEvents.sendNavigationEvents = false;
        }

        void ReleaseInput()
        {
            if (inputEvents != null) inputEvents.sendNavigationEvents = savedNavigation;
            inputEvents = null;
            if (ownerInput != null)
            {
                ownerInput.interactable = savedInteractable;
                ownerInput.blocksRaycasts = savedRaycasts;
                if (addedOwnerInput) Destroy(ownerInput);
            }
            ownerInput = null;
        }

        void SceneUnloaded(Scene scene) { if (tracksOwner && scene.handle == sceneHandle) Dismiss(); }

        public void Dismiss()
        {
            if (group != null) { group.alpha = 0; group.blocksRaycasts = false; group.interactable = false; }
            ReleaseInput();
            if (current == this) current = null;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDisable()
        {
            if (group != null) { group.alpha = 0; group.blocksRaycasts = false; group.interactable = false; }
            ReleaseInput();
            SceneManager.sceneUnloaded -= SceneUnloaded;
            if (current == this) current = null;
            // Disabling just this behaviour must not leave its still-enabled Canvas over the game.
            if (gameObject.activeSelf) gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDestroy() { if(artworkReveal!=null)Destroy(artworkReveal);if(logoReveal!=null)Destroy(logoReveal);ReleaseInput(); SceneManager.sceneUnloaded -= SceneUnloaded; if (current == this) current = null; }
    }
}
