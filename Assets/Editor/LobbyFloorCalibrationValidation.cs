using System;
using System.IO;
using System.Text;
using MonsterPouch.Gameplay.Presentation;
using UnityEditor;
using UnityEngine;

// Explicit diagnostics only; never runs at startup or changes an artwork.
public static class LobbyFloorCalibrationValidation
{
    static readonly string[] Ids={"classic","lounge","casino-night","naturalis","aquarion","geothar","volkanar","aireola","royal"};
    public static string Inspect()
    {
        var report=new StringBuilder();
        foreach(var id in Ids)
        {
            string path="Assets/resources/MonsterPouch/Styles/Lobbies/"+id+".asset";
            var asset=AssetDatabase.LoadAssetAtPath<LobbyArtwork>(path);
            var resource=LobbyArtwork.Find(id);
            var property=asset!=null?new SerializedObject(asset).FindProperty("BackgroundFloorStart"):null;
            report.Append(id).Append("; asset=").Append(asset!=null?asset.BackgroundFloorStart.ToString("R",System.Globalization.CultureInfo.InvariantCulture):"null")
                .Append("; resource=").Append(resource!=null?resource.BackgroundFloorStart.ToString("R",System.Globalization.CultureInfo.InvariantCulture):"null")
                .Append("; serialized=").Append(property!=null?property.floatValue.ToString("R",System.Globalization.CultureInfo.InvariantCulture):"missing")
                .Append("; same=").Append(asset==resource).Append("; path=").Append(AssetDatabase.GetAssetPath(resource)).AppendLine();
        }
        Directory.CreateDirectory("Logs/local-validation");
        File.WriteAllText("Logs/local-validation/lobby-floor-calibration.txt",report.ToString());
        return report.ToString();
    }
    public static string Reimport()
    {
        if(EditorApplication.isPlaying||EditorApplication.isCompiling||EditorApplication.isUpdating)
            throw new InvalidOperationException("Wait for an idle editor before reimporting lobby calibration.");
        foreach(var id in Ids)AssetDatabase.ImportAsset("Assets/resources/MonsterPouch/Styles/Lobbies/"+id+".asset",ImportAssetOptions.ForceUpdate);
        return Inspect();
    }
}
