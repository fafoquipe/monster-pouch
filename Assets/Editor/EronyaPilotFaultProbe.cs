#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using MonsterPouch.Local.Updates;
using UnityEditor;
using UnityEngine;

// Proposed Editor bridge. Import explicitly for QA; do not ship in the player.
public static class EronyaPilotFaultProbe
{
    static bool running;
    [Serializable] sealed class Output
    {
        public string scenario, error, initialSnapshot, retrySnapshot, cachePath, cacheNamespace;
        public bool cacheWritingRestored, qaCacheRemoved;
        public long injectedAvailableBytes = -1, maxObservedDownloadedBytes;
        public List<string> samples = new List<string>();
    }

    public static async void Run(string requestDirectory)
    {
        if (running) throw new InvalidOperationException("Previous fault probe is still running.");
        string scenario = File.ReadAllText(Path.Combine(requestDirectory, "qa-case.txt")).Trim();
        if (scenario != "space" && scenario != "partial") throw new ArgumentException("qa-case.txt must be space or partial.");
        running = true;
        var output = new Output { scenario = scenario, cacheNamespace = Guid.NewGuid().ToString("N") };
        string root = Path.Combine(ContentUpdateClient.QaRootPrefix, "fault-" + output.cacheNamespace);
        output.cachePath = Path.Combine(root, "unity-cache");
        var priorCache = Caching.currentCacheForWriting;
        Cache qaCache = default;
        var oldHttp = PlayerSettings.insecureHttpOption;
        Action sample = () =>
        {
            output.maxObservedDownloadedBytes = Math.Max(output.maxObservedDownloadedBytes, ContentUpdateClient.DownloadedBytes);
            if (output.samples.Count < 3000) output.samples.Add(ContentUpdateClient.QaSnapshotJson());
        };
        try
        {
            Directory.CreateDirectory(output.cachePath);
            qaCache = Caching.AddCache(output.cachePath);
            if (!qaCache.valid) throw new InvalidOperationException("QA cache could not be registered.");
            Caching.currentCacheForWriting = qaCache;
            PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
            File.WriteAllText(Path.Combine(requestDirectory, "qa-mode.txt"), scenario);
            var config = new ContentUpdateConfig { manifestUrl = "http://127.0.0.1:8765/active.json",
                objectBaseUrl = "http://127.0.0.1:8765/", channel = "internal", appCode = 2 };
            output.injectedAvailableBytes = scenario == "space" ? 0 : -1;
            var attempt = ContentUpdateClient.InitializeForQaAsync(JsonUtility.ToJson(config), Path.Combine(root, "records"),
                scenario == "space" ? (long?)0 : null, output.cacheNamespace);
            // Initialize resets its subscriptions synchronously before its first network await.
            ContentUpdateClient.Changed += sample;
            output.initialSnapshot = await attempt; sample();
            if (ContentUpdateClient.State != ContentUpdateState.Retry || ContentUpdateClient.RequiredBytes <= 0 || ContentUpdateClient.Naturalis != null)
                throw new InvalidOperationException("Expected a cold failed attempt with measured required bytes and no published Sprite.");
            File.WriteAllText(Path.Combine(requestDirectory, "qa-mode.txt"), "retry");
            ContentUpdateClient.QaSetAvailableStorageBytes(null);
            await ContentUpdateClient.RetryAsync();
            output.retrySnapshot = ContentUpdateClient.QaSnapshotJson(); sample();
            if (ContentUpdateClient.State != ContentUpdateState.Ready || ContentUpdateClient.Naturalis == null)
                throw new InvalidOperationException("Healthy retry did not activate the real Sprite.");
        }
        catch (Exception error) { output.error = error.ToString(); }
        finally
        {
            ContentUpdateClient.Changed -= sample;
            try { ContentUpdateClient.ShutdownQa(); }
            catch (Exception error) { output.error = (output.error ?? "") + "\nQA shutdown: " + error; }
            try
            {
                Caching.currentCacheForWriting = priorCache;
                output.cacheWritingRestored = Caching.currentCacheForWriting.path == priorCache.path;
                if (qaCache.valid) output.qaCacheRemoved = Caching.RemoveCache(qaCache);
            }
            catch (Exception error) { output.error = (output.error ?? "") + "\nQA cache restore: " + error; }
            finally
            {
                PlayerSettings.insecureHttpOption = oldHttp; running = false;
                File.WriteAllText(Path.Combine(requestDirectory, "fault-" + scenario + ".json"), JsonUtility.ToJson(output, true));
            }
        }
    }
}
#endif
