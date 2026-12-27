using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.Networking;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace MonsterPouch.Local.Updates
{
    public enum ContentUpdateState { Local, Checking, Downloading, Ready, Recovered, Retry, AppRequired }

    [Serializable]
    public sealed class ContentUpdateConfig
    {
        // Packaged build configuration; never accepted from a server response or PlayerPrefs.
        public string manifestUrl, objectBaseUrl, channel, appInstallUrl;
        public int appCode; // Editor/desktop test value only. Android reads PackageInfo.
    }

    public static class ContentUpdateClient
    {
        public const string ConfigResource = "MonsterPouch/Updates/update-client";
        public static ContentUpdateState State { get; private set; } = ContentUpdateState.Local;
        public static long RequiredBytes { get; private set; }
        public static long DownloadedBytes { get; private set; }
        public static long TotalBytes { get; private set; }
        public static string Message { get; private set; } = "Contenido local";
        public static string SessionIdentity { get; private set; } = "embedded-v1";
        public static string CompatibilitySuffix => config == null ? "" : "|" + SessionIdentity;
        public static Sprite Naturalis { get; private set; }
        public static bool Busy => State == ContentUpdateState.Checking || State == ContentUpdateState.Downloading;
        public static bool OnlineAvailable => !Busy && (!hasConfig || State == ContentUpdateState.Ready);
        public static bool CanRetry => configurationValid && !Busy && !sessionCommitted && !(GameplayActive?.Invoke() ?? false);
        public static bool CanOpenInstaller => config != null && ContentReleasePolicy.IsHttps(config.appInstallUrl);
        public static Func<bool> GameplayActive;
        public static event Action Changed;
        static ContentUpdateConfig config;
        static Task startup;
        static bool sessionCommitted;
        static bool hasConfig;
        static bool configurationValid;
        static AsyncOperationHandle<Sprite> spriteHandle;
        static readonly List<AsyncOperationHandle<Sprite>> retainedSprites = new List<AsyncOperationHandle<Sprite>>();
        static IResourceLocator activeLocator;
        static Func<IResourceLocation, string> priorTransform;
        static Action<UnityWebRequest> priorWebOverride;
        static bool hooksInstalled;
        static string qaCacheRoot;
        static bool qaSuppressOverlay;
        static bool offlineRecovery;
#if UNITY_EDITOR
        static long? qaAvailableStorageBytes;
        static string qaBundleCacheNamespace;
        static readonly Dictionary<UnityEngine.ResourceManagement.ResourceProviders.AssetBundleRequestOptions, string> qaOriginalBundleNames =
            new Dictionary<UnityEngine.ResourceManagement.ResourceProviders.AssetBundleRequestOptions, string>();
#endif
        static string CacheRoot => qaCacheRoot ?? Path.Combine(Application.persistentDataPath, "content-releases-v1");
        static string ActiveRecord => Path.Combine(CacheRoot, "active.json");

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            if (hooksInstalled) { Addressables.InternalIdTransformFunc = priorTransform; Addressables.WebRequestOverride = priorWebOverride; }
            if (spriteHandle.IsValid()) Addressables.Release(spriteHandle);
            foreach (var retained in retainedSprites) if (retained.IsValid()) Addressables.Release(retained);
            retainedSprites.Clear();
            if (activeLocator != null) Addressables.RemoveResourceLocator(activeLocator);
#if UNITY_EDITOR
            foreach (var pair in qaOriginalBundleNames) pair.Key.BundleName = pair.Value;
            qaOriginalBundleNames.Clear(); qaAvailableStorageBytes = null; qaBundleCacheNamespace = null;
#endif
            config = null; startup = null; sessionCommitted = false; hasConfig = false; configurationValid = false; activeLocator = null;
            spriteHandle = default; qaCacheRoot = null; qaSuppressOverlay = false; offlineRecovery = false;
            Naturalis = null; GameplayActive = null; Changed = null; hooksInstalled = false;
            State = ContentUpdateState.Local; Message = "Contenido local"; SessionIdentity = "embedded-v1";
            RequiredBytes = DownloadedBytes = TotalBytes = 0;
        }

        public static Task InitializeAsync() => startup ?? (startup = InitializeCoreAsync());

        static async Task InitializeCoreAsync()
        {
            var text = Resources.Load<TextAsset>(ConfigResource);
            if (text == null) return; // Development/offline project retains its existing behavior.
            await ConfigureAndRunAsync(text.text);
        }

        static async Task ConfigureAndRunAsync(string json)
        {
            hasConfig = true;
            try
            {
                config = JsonUtility.FromJson<ContentUpdateConfig>(json);
                if (config == null || !ContentReleasePolicy.IsConfiguredEndpoint(config.manifestUrl) ||
                    !ContentReleasePolicy.IsConfiguredEndpoint(config.objectBaseUrl) || !config.objectBaseUrl.EndsWith("/", StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(config.channel) ||
                    !string.IsNullOrEmpty(config.appInstallUrl) && !ContentReleasePolicy.IsHttps(config.appInstallUrl))
                    throw new FormatException("Invalid packaged content configuration.");
                configurationValid = true;
                if (!qaSuppressOverlay) ContentUpdateOverlay.Show();
                await AttemptAsync();
            }
            catch (Exception)
            {
                Set(ContentUpdateState.Retry, GameText.Spanish ? "No se pudo preparar la actualización. Cierra y vuelve a abrir el juego." : "Could not prepare the update. Close and reopen the game.");
                if (!qaSuppressOverlay) ContentUpdateOverlay.Show();
            }
        }

#if UNITY_EDITOR
        public static string QaRootPrefix => Path.Combine(Application.temporaryCachePath, "content-update-qa");

        // Main-thread Editor bridge entry. Injected config is never compiled into an Android player.
        // Caller chooses a fresh subdirectory for cold runs, the same one for durable warm recovery.
        public static async Task<string> InitializeForQaAsync(string configJson, string isolatedPersistentRoot,
            long? availableStorageBytes = null, string bundleCacheNamespace = null)
        {
            var root = Path.GetFullPath(isolatedPersistentRoot);
            var prefix = Path.GetFullPath(QaRootPrefix).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!root.StartsWith(prefix + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("QA record directory must be a child of QaRootPrefix.");
            if (Busy || (GameplayActive?.Invoke() ?? false)) throw new InvalidOperationException("Cannot reset an active content session.");
            Reset(); qaCacheRoot = root; qaSuppressOverlay = true;
            if (bundleCacheNamespace != null && (bundleCacheNamespace.Length == 0 || bundleCacheNamespace.Length > 80 ||
                bundleCacheNamespace.Any(c => !char.IsLetterOrDigit(c) && c != '-')))
                throw new ArgumentException("QA cache namespace must contain 1-80 letters, digits or hyphens.");
            qaAvailableStorageBytes = availableStorageBytes; qaBundleCacheNamespace = bundleCacheNamespace;
            startup = ConfigureAndRunAsync(configJson);
            await startup;
            return QaSnapshotJson();
        }

        [Serializable] sealed class QaSnapshot
        {
            public string state, identity, message, spriteName;
            public long requiredBytes, downloadedBytes, totalBytes;
            public bool spriteLoaded, onlineAvailable;
            public int spriteWidth, spriteHeight;
        }

        public static string QaSnapshotJson() => JsonUtility.ToJson(new QaSnapshot {
            state = State.ToString(), identity = SessionIdentity, message = Message,
            requiredBytes = RequiredBytes, downloadedBytes = DownloadedBytes, totalBytes = TotalBytes,
            spriteLoaded = Naturalis != null, spriteName = Naturalis != null ? Naturalis.name : null,
            spriteWidth = Naturalis != null ? (int)Naturalis.rect.width : 0,
            spriteHeight = Naturalis != null ? (int)Naturalis.rect.height : 0,
            onlineAvailable = OnlineAvailable });

        public static void ShutdownQa()
        {
            if (qaCacheRoot == null) return;
            if (Busy) throw new InvalidOperationException("Wait for the QA request to finish before releasing its handles.");
            Reset();
        }

        public static void QaSetAvailableStorageBytes(long? bytes)
        {
            if (qaCacheRoot == null || Busy) throw new InvalidOperationException("Storage injection requires an idle QA session.");
            qaAvailableStorageBytes = bytes;
        }
#endif

        public static async Task RetryAsync()
        {
            if (CanRetry) await AttemptAsync();
        }

        static int AppCode()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            using (var packageManager = activity.Call<AndroidJavaObject>("getPackageManager"))
            using (var package = packageManager.Call<AndroidJavaObject>("getPackageInfo", Application.identifier, 0))
                return package.Get<int>("versionCode");
#else
            return config.appCode;
#endif
        }

        static string Platform()
        {
#if UNITY_ANDROID
            return "Android";
#else
            return Application.isEditor ? "Android" : Application.platform.ToString();
#endif
        }

        static async Task AttemptAsync()
        {
            RequiredBytes = DownloadedBytes = TotalBytes = 0;
            Set(ContentUpdateState.Checking, GameText.Spanish ? "Buscando actualizaciones…" : "Checking for updates…");
            bool requiresApp = false;
            try
            {
                var bytes = await FetchAsync(config.manifestUrl, 64 * 1024);
                var json = System.Text.Encoding.UTF8.GetString(bytes);
                var release = JsonUtility.FromJson<ContentRelease>(json);
                // A foreign platform/channel cannot send this build to another application channel.
                if (release != null && release.schema == 1 && release.platform == Platform() && release.channel == config.channel &&
                    release.minAppCode > 0 && release.maxAppCode >= release.minAppCode)
                    requiresApp = ContentReleasePolicy.RequiresApp(release, AppCode());
                ContentReleasePolicy.Validate(release, Platform(), config.channel, AppCode(), config.objectBaseUrl);
                string path = CatalogPath(release);
                if (!VerifiedCatalogStore.HasVerifiedFile(path, release.catalogSha256))
                {
                    var catalog = await FetchAsync(ContentReleasePolicy.CatalogUrl(release, config.objectBaseUrl), 16 * 1024 * 1024);
                    VerifiedCatalogStore.Install(path, catalog, release.catalogSha256);
                }
                await ActivateAsync(release, path, false);
                // Persist only after bundles and the real Sprite resolve. Old active record survives failures.
                try
                {
                    File.WriteAllText(ActiveRecord + ".part", json);
                    if (File.Exists(ActiveRecord)) File.Replace(ActiveRecord + ".part", ActiveRecord, ActiveRecord + ".previous");
                    else File.Move(ActiveRecord + ".part", ActiveRecord);
                }
                catch (Exception) { /* Current session remains usable; previous durable record is retained. */ }
                sessionCommitted = true;
                Set(ContentUpdateState.Ready, GameText.Spanish ? "Todo listo" : "Ready to play");
            }
            catch (Exception error)
            {
                // No cache/progress clear, no PlayerPrefs writes. Recover only our verified last activation.
                bool recovered = false;
                foreach (var record in new[] { ActiveRecord, ActiveRecord + ".previous" })
                {
                    if (!File.Exists(record)) continue;
                    try
                    {
                        var saved = JsonUtility.FromJson<ContentRelease>(File.ReadAllText(record));
                        ContentReleasePolicy.Validate(saved, Platform(), config.channel, AppCode(), config.objectBaseUrl);
                        var path = CatalogPath(saved);
                        if (!ContentReleasePolicy.Matches(File.ReadAllBytes(path), saved.catalogSha256)) throw new FormatException();
                        offlineRecovery = true;
                        try { await ActivateAsync(saved, path, true); }
                        finally { offlineRecovery = false; }
                        recovered = true;
                        break;
                    }
                    catch (Exception) { /* Base content remains available if cached bundles are incomplete. */ }
                }
                Set(requiresApp ? ContentUpdateState.AppRequired : recovered ? ContentUpdateState.Recovered : ContentUpdateState.Retry,
                    requiresApp ? (GameText.Spanish ? "Actualiza el juego para entrar en nuevos duelos." : "Update the game to enter new duels.") :
                    recovered ? (GameText.Spanish ? "No se pudo completar la actualización. Comprueba tu conexión y reintenta antes de entrar en un duelo." : "Could not finish the update. Check your connection and retry before entering a duel.") :
                    error is IOException ? (GameText.Spanish ? "No se pudo guardar la descarga. Comprueba el espacio libre y vuelve a intentarlo." : "Could not save the download. Check your free space and try again.") :
                    (GameText.Spanish ? "No se pudo completar la descarga. Comprueba tu conexión y vuelve a intentarlo." : "Could not finish the download. Check your connection and try again."));
            }
        }

        static string CatalogPath(ContentRelease release) => Path.Combine(CacheRoot, release.catalogSha256 + Path.GetExtension(release.catalog));

        static async Task<byte[]> FetchAsync(string url, int maximumBytes)
        {
            using (var request = UnityWebRequest.Get(url))
            {
                request.redirectLimit = 0; request.timeout = 30;
                var operation = request.SendWebRequest();
                while (!operation.isDone)
                {
                    if (request.downloadedBytes > (ulong)maximumBytes) { request.Abort(); throw new IOException("Response too large."); }
                    await Task.Yield();
                }
                if (request.result != UnityWebRequest.Result.Success) throw new InvalidOperationException("Content network request failed.");
                var data = request.downloadHandler.data;
                if (data.Length > maximumBytes) throw new IOException("Response too large.");
                return data;
            }
        }

        static void InstallOriginGuard()
        {
            if (hooksInstalled) return;
            priorTransform = Addressables.InternalIdTransformFunc;
            priorWebOverride = Addressables.WebRequestOverride;
            Addressables.InternalIdTransformFunc = location =>
            {
                var id = priorTransform != null ? priorTransform(location) : location.InternalId;
                CheckOrigin(id);
                return id;
            };
            Addressables.WebRequestOverride = request =>
            {
                priorWebOverride?.Invoke(request);
                CheckOrigin(request.url);
                request.redirectLimit = 0;
                if (offlineRecovery && Uri.TryCreate(request.url, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == "http" || uri.Scheme == "https"))
                {
                    // Unity's cached AssetBundle request keeps its explicit bundle-name/hash cache key.
                    // A miss, eviction or corrupt-cache retry may only hit this local sentinel, never the network.
                    request.url = new Uri(Path.GetFullPath(Path.Combine(CacheRoot, "__offline_only_no_network__.bundle"))).AbsoluteUri;
                    request.timeout = 1;
                }
            };
            hooksInstalled = true;
        }

        static void CheckOrigin(string id)
        {
            // Local resources/bundles remain local. Every HTTP(S) remote location is confined to the packaged root.
            if (Uri.TryCreate(id, UriKind.Absolute, out var uri) &&
                (uri.Scheme == "http" || uri.Scheme == "https") && !ContentReleasePolicy.IsUnderRoot(id, config.objectBaseUrl))
                throw new FormatException("Remote location outside packaged object origin.");
            if (Uri.TryCreate(id, UriKind.Absolute, out uri) && uri.Scheme != "file" && uri.Scheme != "jar" &&
                uri.Scheme != "http" && uri.Scheme != "https" && !Path.IsPathRooted(id))
                throw new FormatException("Unsupported content transport.");
        }

        static void ValidateLocations(IList<IResourceLocation> locations, HashSet<IResourceLocation> seen)
        {
            foreach (var location in locations)
            {
                if (!seen.Add(location)) continue;
                CheckOrigin(location.InternalId);
                if (location.HasDependencies) ValidateLocations(location.Dependencies, seen);
            }
        }

        static async Task ActivateAsync(ContentRelease release, string path, bool cachedOnly)
        {
            InstallOriginGuard();
            var catalog = Addressables.LoadContentCatalogAsync(path, false, "_" + release.catalogSha256);
            IResourceLocator locator = null;
            AsyncOperationHandle<Sprite> nextSprite = default;
            try
            {
                await catalog.Task;
                if (catalog.Status != AsyncOperationStatus.Succeeded) throw catalog.OperationException ?? new IOException();
                locator = catalog.Result;
#if UNITY_EDITOR
                if (qaCacheRoot != null && qaBundleCacheNamespace != null)
                {
                    // Native QA cache keys are isolated even when the same fixture bytes exist in the user's cache.
                    foreach (var key in locator.Keys)
                        if (locator.Locate(key, null, out var entries))
                            NamespaceQaBundles(entries, new HashSet<IResourceLocation>());
                }
#endif
                // Validate entire catalog, including dependencies, before requesting bundles.
                var seen = new HashSet<IResourceLocation>();
                foreach (var key in locator.Keys)
                    if (locator.Locate(key, null, out var found)) ValidateLocations(found, seen);
                if (!locator.Locate(ContentReleasePolicy.PilotLabel, null, out var pilot) || pilot.Count == 0 ||
                    !locator.Locate(ContentReleasePolicy.PilotAddress, typeof(Sprite), out var thumbnail) || thumbnail.Count != 1)
                    throw new FormatException("Pilot label or Sprite address missing.");
                var size = Addressables.GetDownloadSizeAsync(pilot.Cast<object>());
                try
                {
                    await size.Task;
                    if (size.Status != AsyncOperationStatus.Succeeded) throw size.OperationException ?? new IOException();
                    RequiredBytes = size.Result;
                }
                finally { Addressables.Release(size); }
                if (cachedOnly && RequiredBytes > 0) throw new IOException("Recovery bundles are not cached.");
                EnsureSpace(RequiredBytes);
                Set(ContentUpdateState.Downloading, cachedOnly ? (GameText.Spanish ? "Preparando el juego…" : "Preparing the game…") : (GameText.Spanish ? "Descargando actualización…" : "Downloading update…"));
                // The list overload takes IResourceLocation keys. Keep exact byte counts from DownloadStatus.
                var download = Addressables.DownloadDependenciesAsync(pilot, false);
                try
                {
                    while (!download.IsDone)
                    {
                        var status = download.GetDownloadStatus();
                        DownloadedBytes = status.DownloadedBytes; TotalBytes = status.TotalBytes; Changed?.Invoke();
                        await Task.Yield();
                    }
                    var final = download.GetDownloadStatus(); DownloadedBytes = final.DownloadedBytes; TotalBytes = final.TotalBytes;
                    if (download.Status != AsyncOperationStatus.Succeeded) throw download.OperationException ?? new IOException();
                }
                finally { Addressables.Release(download); }
                nextSprite = Addressables.LoadAssetAsync<Sprite>(thumbnail[0]);
                await nextSprite.Task;
                if (nextSprite.Status != AsyncOperationStatus.Succeeded || nextSprite.Result == null) throw new IOException("Pilot Sprite unavailable.");
                if (GameplayActive?.Invoke() ?? false) throw new InvalidOperationException("Content cannot change during a duel.");
                // Existing UI images may still reference a recovered Sprite after a menu retry.
                // Retain its handle for this application session, without deleting its disk cache.
                if (spriteHandle.IsValid()) retainedSprites.Add(spriteHandle);
                if (activeLocator != null && !ReferenceEquals(activeLocator, locator)) Addressables.RemoveResourceLocator(activeLocator);
                spriteHandle = nextSprite; nextSprite = default;
                activeLocator = locator; locator = null;
                Naturalis = spriteHandle.Result; SessionIdentity = release.Identity;
            }
            finally
            {
                if (nextSprite.IsValid()) Addressables.Release(nextSprite);
                if (locator != null && !ReferenceEquals(locator, activeLocator)) Addressables.RemoveResourceLocator(locator);
                Addressables.Release(catalog);
            }
        }

        public static void OpenInstaller()
        {
            if (config != null && ContentReleasePolicy.IsHttps(config.appInstallUrl)) Application.OpenURL(config.appInstallUrl);
        }

        static void EnsureSpace(long required)
        {
            if (required <= 0) return;
#if UNITY_EDITOR
            if (qaAvailableStorageBytes.HasValue && qaAvailableStorageBytes.Value < required + 8L * 1024 * 1024)
                throw new IOException("Injected QA storage preflight: insufficient available bytes.");
#endif
#if UNITY_ANDROID && !UNITY_EDITOR
            using (var stats = new AndroidJavaObject("android.os.StatFs", Application.persistentDataPath))
                if (stats.Call<long>("getAvailableBytes") < required + 8L * 1024 * 1024)
                    throw new IOException("Not enough storage for content download.");
#endif
        }

#if UNITY_EDITOR
        static void NamespaceQaBundles(IList<IResourceLocation> locations, HashSet<IResourceLocation> seen)
        {
            foreach (var location in locations)
            {
                if (!seen.Add(location)) continue;
                var options = location.Data as UnityEngine.ResourceManagement.ResourceProviders.AssetBundleRequestOptions;
                if (options != null && !qaOriginalBundleNames.ContainsKey(options))
                {
                    qaOriginalBundleNames.Add(options, options.BundleName);
                    options.BundleName = "qa-" + qaBundleCacheNamespace + "-" + options.BundleName;
                }
                if (location.HasDependencies) NamespaceQaBundles(location.Dependencies, seen);
            }
        }
#endif

        static void Set(ContentUpdateState state, string message) { State = state; Message = message; Changed?.Invoke(); }
    }
}
