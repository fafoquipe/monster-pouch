using System;
using System.IO;
using MonsterPouch.Local.Updates;
using UnityEditor;
using UnityEngine;

// Editor bridge for the local QA host. Does not load a player account or use player saves.
public static class EronyaPilotUpdateProbe
{
    static bool running;
    [Serializable] class Output { public string mode, error, snapshot; }
    public static async void Run(string requestDirectory)
    {
        if (running) throw new InvalidOperationException("Previous content probe is active.");
        string mode = File.ReadAllText(Path.Combine(requestDirectory, "qa-mode.txt")).Trim();
        if (Array.IndexOf(new[]{"full","warm","update-01","offline","app"},mode) < 0)
            throw new ArgumentException("Unknown QA scenario.");
        var output = new Output { mode = mode };
        string path = Path.Combine(requestDirectory, "player-" + mode + ".json");
        running = true;
        var oldHttp = PlayerSettings.insecureHttpOption;
        try
        {
            // The loopback fixture is used only by the Editor under this explicit invocation.
            PlayerSettings.insecureHttpOption = InsecureHttpOption.DevelopmentOnly;
            var config = new ContentUpdateConfig { manifestUrl="http://127.0.0.1:8765/active.json",
                objectBaseUrl="http://127.0.0.1:8765/", channel="internal", appCode=2 };
            string qaRoot = Path.Combine(ContentUpdateClient.QaRootPrefix, new DirectoryInfo(requestDirectory).Name);
            output.snapshot = await ContentUpdateClient.InitializeForQaAsync(JsonUtility.ToJson(config), qaRoot);
        }
        catch(Exception error) { output.error = error.ToString(); }
        finally
        {
            try { ContentUpdateClient.ShutdownQa(); }
            finally
            {
                PlayerSettings.insecureHttpOption = oldHttp;
                running = false;
                File.WriteAllText(path,JsonUtility.ToJson(output,true));
            }
        }
    }
}
