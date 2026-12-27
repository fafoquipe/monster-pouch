using System;
using System.IO;
using System.Linq;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Decimal MB: the requested cap is 700,000,000 bytes, not 700 MiB.
public static class MonsterPouchAndroidBuildBudget
{
    public const long MaximumBytes = 700000000;

    public static void Validate(long bytes)
    {
        if (bytes <= 0) throw new InvalidDataException("Unity produjo un APK/AAB vacío.");
        if (bytes > MaximumBytes)
            throw new InvalidDataException("El APK/AAB ocupa " + (bytes / 1000000d).ToString("F1") +
                " MB y supera el límite de 700 MB. Se conserva para diagnóstico; consulta build-size-report.json.");
    }

    [Serializable] sealed class AssetRow { public string path; public long importedBytes; }
    [Serializable] sealed class SizeReport
    {
        public string utc, result, platform;
        public long artifactBytes, maximumBytes = MaximumBytes, importedAssetBytes;
        public bool withinBudget;
        public AssetRow[] largestAssets;
    }
    [Serializable] sealed class PackedAssetReport
    {
        public string utc, result;
        public long artifactBytes;
        public AssetRow[] assets;
    }

    public static void WriteReport(BuildReport build, string directory)
    {
        if (build == null) return;
        var assets = build.packedAssets.SelectMany(p => p.contents)
            .GroupBy(a => a.sourceAssetPath ?? "(built-in)")
            .Select(g => new AssetRow { path = g.Key,
                importedBytes = g.Sum(a => checked((long)a.packedSize)) })
            .OrderByDescending(a => a.importedBytes).ToArray();
        long bytes = File.Exists(build.summary.outputPath) ? new FileInfo(build.summary.outputPath).Length : 0;
        var report = new SizeReport { utc = DateTime.UtcNow.ToString("o"),
            result = build.summary.result.ToString(), platform = build.summary.platform.ToString(),
            artifactBytes = bytes, withinBudget = bytes > 0 && bytes <= MaximumBytes,
            importedAssetBytes = assets.Sum(a => a.importedBytes), largestAssets = assets.Take(100).ToArray() };
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "build-size-report.json"), JsonUtility.ToJson(report, true));
        // Keep the complete source list for the retired-content audit. The
        // largest-assets summary alone cannot prove small old images absent.
        var packed = new PackedAssetReport { utc = report.utc, result = report.result,
            artifactBytes = bytes, assets = assets };
        File.WriteAllText(Path.Combine(directory, "packed-assets-report.json"), JsonUtility.ToJson(packed));
    }
}
