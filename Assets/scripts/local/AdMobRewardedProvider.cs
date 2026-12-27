using System;
using System.Collections;
using GoogleMobileAds.Api;
using GoogleMobileAds.Ump.Api;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace MonsterPouch.Local
{
    public sealed class AdMobRewardedProvider : MonoBehaviour, IPouchRewardedAdProvider
    {
        const string AgeKey = "moe.ads.age-group.v1";
        enum Stage { Idle, ConsentInfo, ConsentForm, Initialization, Loading, Showing }
        public static AdMobRewardedProvider Instance { get; private set; }
        // Test IDs change the ad source, never the player's age or the UMP path.
#if UNITY_EDITOR
        // Editor fixtures replace this single storage boundary, never live PlayerPrefs.
        internal static Func<int> AgeGroupReadOverride { get; set; }
        internal static Action<int> AgeGroupWriteOverride { get; set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetEditorAgeStorage()
        {
            AgeGroupReadOverride = null; AgeGroupWriteOverride = null;
        }
#endif
        public static int SavedAgeGroup
        {
            get
            {
#if UNITY_EDITOR
                if (AgeGroupReadOverride != null || AgeGroupWriteOverride != null)
                    return AgeGroupReadOverride != null && AgeGroupWriteOverride != null
                        ? StartupAgePolicy.NormalizeGroup(AgeGroupReadOverride()) : 0;
#endif
                return StartupAgePolicy.NormalizeGroup(PlayerPrefs.GetInt(AgeKey, 0));
            }
        }
        public static bool NeedsAgeChoice => SavedAgeGroup == 0;
        public static bool HasEligibleAgeChoice => StartupAgePolicy.IsEligibleGroup(SavedAgeGroup);
        public static bool AdsBlockedForAge => SavedAgeGroup == 3;
        public static void SetAgeGroup(bool under16) { SaveAgeGroup(under16 ? 1 : 2); }
        public static void SetUnder13() { SaveAgeGroup(3); }
        internal static void ConfirmAgeGroup(int group)
        {
            if (group == 0 || StartupAgePolicy.NormalizeGroup(group) != group) throw new ArgumentOutOfRangeException(nameof(group));
            SaveAgeGroup(group);
        }
        static void SaveAgeGroup(int value)
        {
            int group = StartupAgePolicy.PreserveRestrictions(SavedAgeGroup, value);
#if UNITY_EDITOR
            if (AgeGroupReadOverride != null || AgeGroupWriteOverride != null)
            {
                // A partially installed fixture fails closed and cannot reach the real key.
                if (AgeGroupReadOverride == null || AgeGroupWriteOverride == null)
                    throw new InvalidOperationException("Incomplete editor age storage.");
                int previousGroup = SavedAgeGroup;
                AgeGroupWriteOverride(group);
                if (group != previousGroup && Instance != null)
                { Instance.startupConsentRequested = false; Instance.Fail(); }
                return;
            }
#endif
            bool existed = PlayerPrefs.HasKey(AgeKey); int previous = PlayerPrefs.GetInt(AgeKey, 0);
            try { PlayerPrefs.SetInt(AgeKey, group); PlayerPrefs.Save(); }
            catch
            {
                if (existed) PlayerPrefs.SetInt(AgeKey, previous); else PlayerPrefs.DeleteKey(AgeKey);
                throw;
            }
            // Changing treatment invalidates callbacks prepared with the previous flags.
            if (group != StartupAgePolicy.NormalizeGroup(previous) && Instance != null)
            { Instance.startupConsentRequested = false; Instance.Fail(); }
        }
        public static void RefreshConsentForKnownAge()
        {
            if (Instance == null || Instance.startupConsentRequested || !Instance.IsAvailable) return;
            Instance.startupConsentRequested = true;
            Instance.BeginConsent(null);
        }
        public static bool PrivacyOptionsRequired => HasEligibleAgeChoice &&
            ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;
        public static void ShowPrivacyOptions(Action done)
        {
            if (!HasEligibleAgeChoice || Instance == null || !Instance.isActiveAndEnabled || Instance.busy) { done?.Invoke(); return; }
            Instance.OpenPrivacyOptions(done);
        }
        MonetizationConfiguration config;
        RewardedAd ad;
        RewardedResultLatch completion;
        bool busy, initialized, previousPause, audioHeld, startupConsentRequested;
        int attempt;
        Stage stage;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Instance != null) return;
            var host = new GameObject("MoE monetization");
            DontDestroyOnLoad(host);
            host.AddComponent<AdMobRewardedProvider>();
#endif
        }
        void Awake()
        {
            Instance = this; config = MonetizationConfiguration.Load();
            MobileAds.RaiseAdEventsOnUnityMainThread = true;
            PouchRewardedAdService.Register(this);
            SceneManager.activeSceneChanged += SceneChanged;
        }
        void Start()
        {
#if ERONYA_BOT_BETA
            // The age and connection gates must both finish before UMP can open.
            if (!BetaInternetGate.VerifyEntry()) return;
#endif
            // Refresh regional privacy requirements each launch once age is known.
            // New players finish the startup gate before any UMP or ad request.
            RefreshConsentForKnownAge();
        }
        public bool IsAvailable => isActiveAndEnabled && HasEligibleAgeChoice && config != null && config.RewardedAdsEnabled && !busy &&
            !string.IsNullOrWhiteSpace(config.RewardedUnit) && Application.internetReachability != NetworkReachability.NotReachable;
        public void Show(string requestId, Action<GuestPouchResetAdResult> completed)
        {
            int scene = SceneManager.GetActiveScene().handle;
            var result = new RewardedResultLatch(requestId, outcome => {
                if (this != null && isActiveAndEnabled && SceneManager.GetActiveScene().handle == scene) completed?.Invoke(outcome);
            });
            if (!IsAvailable || NeedsAgeChoice || string.IsNullOrWhiteSpace(requestId))
            { result.Complete(GuestPouchResetAdOutcome.Unavailable); return; }
            BeginConsent(result);
        }
        void BeginConsent(RewardedResultLatch result)
        {
            if (!HasEligibleAgeChoice || !isActiveAndEnabled || busy)
            { result?.Complete(GuestPouchResetAdOutcome.Unavailable); return; }
            busy = true; completion = result; stage = Stage.ConsentInfo; int generation = ++attempt;
            StartCoroutine(PreparationTimeout(generation, Stage.ConsentInfo));
            // Never use a cached local consent flag as permission to load an ad.
            bool under16 = SavedAgeGroup == 1;
            Guard(generation, () => {
                MobileAds.SetRequestConfiguration(new RequestConfiguration {
                    TagForUnderAgeOfConsent = under16 ? TagForUnderAgeOfConsent.True : TagForUnderAgeOfConsent.False,
                    MaxAdContentRating = MaxAdContentRating.T
                });
                ConsentInformation.Update(new ConsentRequestParameters { TagForUnderAgeOfConsent = under16 },
                    error => OnConsentInfo(generation, error));
            });
        }
        void OnConsentInfo(int generation, FormError error)
        {
            if (!At(generation, Stage.ConsentInfo)) return;
            stage = Stage.ConsentForm;
            Guard(generation, () => {
                if (error != null && !ConsentInformation.CanRequestAds()) { Fail(); return; }
                ConsentForm.LoadAndShowConsentFormIfRequired(formError => OnConsentForm(generation, formError));
            });
        }
        void OnConsentForm(int generation, FormError error)
        {
            if (!At(generation, Stage.ConsentForm)) return;
            stage = Stage.Initialization;
            StartCoroutine(PreparationTimeout(generation, Stage.Initialization));
            Guard(generation, () => {
                if (!ConsentInformation.CanRequestAds()) { Fail(); return; }
                // Startup only refreshes consent. Ads are loaded solely on a voluntary request.
                if (completion == null) { Release(); return; }
                if (initialized) Load(generation);
                else MobileAds.Initialize(_ => {
                    if (!At(generation, Stage.Initialization)) return;
                    initialized = true; Guard(generation, () => Load(generation));
                });
            });
        }
        bool Current(int generation) => this != null && isActiveAndEnabled && HasEligibleAgeChoice && busy && attempt == generation;
        bool At(int generation, Stage expected) => Current(generation) && stage == expected;
        void Guard(int generation, Action action)
        {
            try { action(); }
            catch (Exception) { if (Current(generation)) Fail(); }
        }
        void Load(int generation)
        {
            if (!At(generation, Stage.Initialization) || !ConsentInformation.CanRequestAds()) { Fail(); return; }
            stage = Stage.Loading;
            StartCoroutine(LoadTimeout(generation));
            RewardedAd.Load(config.RewardedUnit, new AdRequest(), (loaded, error) => {
                if (!At(generation, Stage.Loading)) {
                    // A duplicate callback for the displayed object must not destroy that object.
                    if (!ReferenceEquals(loaded, ad)) DestroyAd(loaded);
                    return;
                }
                stage = Stage.Showing;
                Guard(generation, () => {
                    ad = loaded;
                    if (error != null || loaded == null || !loaded.CanShowAd()) { Fail(); return; }
                    ad.OnAdFullScreenContentOpened += () => {
                        if (!At(generation, Stage.Showing) || audioHeld) return;
                        previousPause = AudioListener.pause; audioHeld = true; AudioListener.pause = true;
                    };
                    ad.OnAdFullScreenContentFailed += _ => { if (At(generation, Stage.Showing)) Fail(); };
                    ad.OnAdFullScreenContentClosed += () => {
                        if (!At(generation, Stage.Showing)) return;
                        try { completion.Complete(GuestPouchResetAdOutcome.Dismissed); } finally { Release(); }
                    };
                    // Only this SDK callback may earn a reset. No click or impression handler.
                    ad.Show(_ => { if (At(generation, Stage.Showing)) completion.Complete(GuestPouchResetAdOutcome.RewardEarned); });
                });
            });
        }
        void OpenPrivacyOptions(Action done)
        {
            if (!HasEligibleAgeChoice || !isActiveAndEnabled || busy) return;
            busy = true; int generation = ++attempt;
            bool finished = false;
            Action finish = () => {
                if (finished || !Current(generation)) return;
                finished = true; Release(); done?.Invoke();
            };
            try { ConsentForm.ShowPrivacyOptionsForm(_ => finish()); }
            catch (Exception) { finish(); }
        }
        IEnumerator LoadTimeout(int generation)
        {
            yield return new WaitForSecondsRealtime(35);
            if (At(generation, Stage.Loading)) Fail();
        }
        IEnumerator PreparationTimeout(int generation, Stage expected)
        {
            yield return new WaitForSecondsRealtime(120);
            // Technical requests time out independently. A visible consent form
            // remains owned by UMP until the player finishes reading and closes it.
            if (At(generation, expected)) Fail();
        }
        void Fail()
        {
            var failed = completion;
            Release();
            failed?.Complete(GuestPouchResetAdOutcome.Unavailable);
        }
        static void DestroyAd(RewardedAd value)
        {
            try { value?.Destroy(); }
            catch (Exception) { Debug.LogWarning("AdMob could not dispose an ad object."); }
        }
        void Release()
        {
            // Destroy may raise events: invalidate the operation before entering the SDK.
            ++attempt; busy = false; stage = Stage.Idle;
            var released = ad; ad = null; completion = null;
            if (audioHeld) AudioListener.pause = previousPause;
            audioHeld = false;
            DestroyAd(released);
        }
        void SceneChanged(Scene previous, Scene next) { if (previous.handle != next.handle) CancelPending(); }
        void OnDisable() => CancelPending();
        void CancelPending()
        {
            var cancelled = completion;
            Release();
            cancelled?.Complete(GuestPouchResetAdOutcome.Cancelled);
        }
        void OnDestroy()
        {
            SceneManager.activeSceneChanged -= SceneChanged;
            if (Instance != this) return;
            try { completion?.Complete(GuestPouchResetAdOutcome.Cancelled); }
            finally { Release(); PouchRewardedAdService.Register(null); Instance = null; }
        }
    }
}
