using System;
using System.IO;
using System.Linq;
using GooglePlayGames;
using GooglePlayGames.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

// Public identifiers only. The OAuth client secret is held by Unity Authentication.
public static class EronyaPlayGamesConfiguration
{
    const string AppId = "511702990235";
    const string WebClientId = "511702990235-mdhlocqmiku5v0nq3t0dtn8hdjgloas3.apps.googleusercontent.com";
    const string Define = "ERONYA_GOOGLE_PLAY_GAMES";
    const string Manifest = "Assets/Plugins/Android/GooglePlayGamesManifest.androidlib/AndroidManifest.xml";

    public static string Configure()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            throw new InvalidOperationException("Configure Play Games only while the editor is idle.");
        if (!GPGSUtil.HasAndroidSdk()) throw new InvalidOperationException("Android SDK is unavailable.");
        var existing = PlayGamesSettings.LoadInstance();
        if (existing != null && ((!string.IsNullOrEmpty(existing.AppId) && existing.AppId != AppId) ||
            (!string.IsNullOrEmpty(existing.WebClientId) && existing.WebClientId != WebClientId) ||
            !string.IsNullOrEmpty(existing.NearbyServiceId)))
            throw new InvalidOperationException("Existing Play Games settings differ; review before replacing.");
        var backup = Path.Combine("Logs", "play-games-setup", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss"));
        foreach (var relative in new[] { "ProjectSettings/ProjectSettings.asset", "ProjectSettings/GooglePlayGameSettings.txt",
            "Assets/GooglePlayGames/Resources/PlayGamesSettings.asset", "Assets/GooglePlayGames/Resources/PlayGamesSettings.asset.meta", Manifest, Manifest + ".meta" })
        {
            if (!File.Exists(relative)) continue;
            var saved = Path.Combine(backup, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(saved));
            File.Copy(relative, saved, false);
        }
        // The SDK upgrader runs only while Android is the active target. Configure
        // the version explicitly here as setup can also run from the desktop target.
        GPGSProjectSettings.Instance.Set(GPGSUtil.PLUGINVERSIONKEY, PluginVersion.VersionString);
        if (!GPGSAndroidSetupUI.PerformSetup(WebClientId, AppId, null))
            throw new InvalidOperationException("The official Play Games setup did not finish.");
        var symbols = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android)
            .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        if (!symbols.Contains(Define))
        {
            symbols.Add(Define);
            PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Android, string.Join(";", symbols));
        }
        AssetDatabase.SaveAssets();
        return Verify();
    }

    public static string Verify()
    {
        var settings = PlayGamesSettings.LoadInstance();
        if (settings == null || settings.AppId != AppId || settings.WebClientId != WebClientId ||
            !string.IsNullOrEmpty(settings.NearbyServiceId)) throw new InvalidOperationException("Invalid Play Games resource settings.");
        var xml = File.ReadAllText(Manifest);
        if (!xml.Contains(AppId) || !xml.Contains("\\u003" + PluginVersion.VersionString) ||
            xml.Contains("__APP_ID__") || xml.Contains("uses-permission") ||
            xml.Contains("GOCSPX-")) throw new InvalidOperationException("Unexpected Play Games manifest.");
        if (!PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Split(';').Contains(Define))
            throw new InvalidOperationException("Android Play Games symbol is missing.");
        if (!File.ReadAllText("Assets/Scenes/main-scene.unity").Contains("  googlePlayConfigured: 1"))
            throw new InvalidOperationException("The player scene does not enable the configured provider.");
        return "appId=511702990235; webClient=verified; androidDefine=true; playerScene=true; nearby=false; secretInGame=false; deviceTested=false";
    }
}
