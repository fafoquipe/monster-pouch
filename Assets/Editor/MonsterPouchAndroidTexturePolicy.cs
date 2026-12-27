using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Opt-in Android storage policy. Enrol only textures confirmed in a build report;
/// importing this script does not enrol or recompress the art source archive.
/// </summary>
public static class MonsterPouchAndroidTexturePolicy
{
    public const string Marker = "MonsterPouch.AndroidTexturePolicy=Mixed.v2";
    public const string LegacyMarker = "MonsterPouch.AndroidTexturePolicy=ASTC4x4.v1";
    const string MarkerKey = "MonsterPouch.AndroidTexturePolicy=";
    const string MaximumMarker = "MonsterPouch.AndroidTexturePolicy.Maximum=";
    const string FormatMarker = "MonsterPouch.AndroidTexturePolicy.RequestedFormat=";
    const string QualityMarker = "MonsterPouch.AndroidTexturePolicy.Quality=";
    const string Android = "Android";
    const string Output = "Logs/local-validation/android-texture-policy";

    // These assets have an independent pixel/chroma contract and GPU-readback
    // audit. Keep that contract untouched until separately reviewed visually.
    static readonly HashSet<string> PixelGuardPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Assets/art/ui/brief/brief-closed.png",
        "Assets/art/units/generated/anuik-approved/anuik-animation-rgba-v2.png",
        "Assets/art/units/generated/anuik-approved/anuik-revive-rgba-v1.png",
        "Assets/art/units/generated/atori/atori-animation-rgba.png",
        "Assets/art/units/generated/bugui/bugui-animation-rgba-v2.png",
        "Assets/art/units/generated/kayon-approved/kayon-animation-rgba-v1.png",
        "Assets/art/units/generated/kayon-approved/kayon-portrait-rgba-v1.png",
        "Assets/art/units/generated/stein-approved/stein-animation-rgba-v1.png",
        "Assets/art/units/generated/stein-approved/stein-portrait-rgba-v1.png",
        "Assets/art/units/generated/tauris-approved/tauris-animation-rgba-v3.png",
        "Assets/art/units/local/dummy/dummy-animation-v1.png",
        "Assets/art/units/prototypes/bugaloo-hero-prototype.png",
        "Assets/art/units/prototypes/bugui-whelp-prototype.png",
        "Assets/art/units/prototypes/dummy-whelp-prototype.png",
        "Assets/art/units/prototypes/popow-hero-prototype.png",
        "Assets/resources/MonsterPouch/UI/home-background.png",
    };

    // Exactly the 18 active lobby/progression backgrounds and nine GroundPattern
    // textures reviewed in active-lobby/background-astc6-selected.json. Props,
    // frames, UI symbols, characters and all other paths are deliberately absent.
    static readonly HashSet<string> SelectedBackgrounds = MakeBackgrounds();
    static HashSet<string> MakeBackgrounds()
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in new[] { "aireola", "aquarion", "casino-night", "classic", "geothar", "lounge", "naturalis", "royal", "volkanar" })
        {
            paths.Add("Assets/resources/MonsterPouch/UI/ScenePanoramas/Lobbies/" + id + ".png");
            paths.Add("Assets/art/Lobbies/SeparatedNine20261029/" + id + "-clean-v1.png");
            paths.Add("Assets/resources/MonsterPouch/UI/ScenePanoramas/Boards/" + id + "-ground-pattern.png");
        }
        return paths;
    }
    public static bool IsSelectedBackground(string path) => path != null && SelectedBackgrounds.Contains(path.Replace('\\', '/'));
    public static bool IsPixelGuardPath(string path) => path != null && PixelGuardPaths.Contains(path.Replace('\\', '/'));
    public static int SelectedBackgroundCount => SelectedBackgrounds.Count;

    public readonly struct EncodingPlan
    {
        public readonly TextureImporterFormat Format;
        public readonly int Quality;
        public readonly bool Crunched;
        public EncodingPlan(TextureImporterFormat format, int quality, bool crunched)
        { Format = format; Quality = quality; Crunched = crunched; }
        public TextureFormat NativeFormat => Format == TextureImporterFormat.ETC_RGB4Crunched ? TextureFormat.ETC_RGB4Crunched :
            Format == TextureImporterFormat.ETC2_RGBA8Crunched ? TextureFormat.ETC2_RGBA8Crunched :
            Format == TextureImporterFormat.ASTC_6x6 ? TextureFormat.ASTC_6x6 : TextureFormat.ASTC_4x4;
    }

    public static EncodingPlan SelectPlan(string path, int width, int height, TextureImporterAlphaSource alphaSource, bool sourceHasAlpha, bool mipmaps = false)
    {
        if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException("width/height", "Imported dimensions must be positive.");
        // The imported casino ground with mipmaps fell back to RGBA32 despite
        // a valid Crunch override. Keep mipmaps intact and use verified ASTC
        // for mipmapped art, rather than accepting an uncompressed artifact.
        if (!mipmaps && width % 4 == 0 && height % 4 == 0)
        {
            // Unity can promote an opaque Sprite requested as ETC1 RGB Crunch
            // to ETC2 RGBA Crunch (observed on the 1672x940 casino panorama).
            // Request the supported RGBA format explicitly for a stable native
            // contract, including generated alpha; do not change source alpha.
            return new EncodingPlan(TextureImporterFormat.ETC2_RGBA8Crunched, 80, true);
        }
        return new EncodingPlan(IsSelectedBackground(path) ? TextureImporterFormat.ASTC_6x6 : TextureImporterFormat.ASTC_4x4, 50, false);
    }

    [Serializable] public sealed class AuditRow
    {
        public string path, result, beforeFormat, guid, pngSha256, dependencyHash, importedFormat;
        public string requestedFormat;
        public int maximumSize, beforeWidth, beforeHeight, afterWidth, afterHeight;
        public int requestedQuality;
        public bool requestedCrunch, actualCrunch;
    }
    [Serializable] public sealed class AuditReport
    {
        public string utc, format = "Mixed.v2: Crunch80 compatible dimensions; ASTC6 selected backgrounds; ASTC4 remaining NPOT", status;
        public int changed, skipped, processed, total;
        public AuditRow[] textures;
    }

    // Called by the final EXISTING texture postprocessor. Adding a new
    // AssetPostprocessor type would invalidate every texture's dependency hash.
    public static void ApplyToEnrolled(TextureImporter importer, string path)
    {
        if (importer == null || !HasMarker(importer.userData) || !IsSupportedPath(path) ||
            IsPixelGuardPath(path) || importer.isReadable || !IsColorTexture(importer) ||
            !IsOrdinaryColorFormat(EffectiveFormat(importer))) return;
        if(importer.mipmapEnabled && !(IsSelectedBackground(path) && TryReadPlan(importer.userData,out var mippedPlan) &&
            mippedPlan.Format==TextureImporterFormat.ASTC_4x4 && mippedPlan.Quality==100 && !mippedPlan.Crunched))return;
        Configure(importer);
    }

    public static bool HasMarker(string userData) =>
        Lines(userData).Any(line => line == Marker || line == LegacyMarker);

    static IEnumerable<string> Lines(string value) => (value ?? "").Split('\n').Select(line => line.TrimEnd('\r'));
    static string ReadValue(string value, string key) => Lines(value).FirstOrDefault(line => line.StartsWith(key, StringComparison.Ordinal))?.Substring(key.Length);

    // Preserve non-policy userData lines and their existing line endings.
    static string SetValue(string value, string key, string setting)
    {
        string text = value ?? "";
        var lines = text.Split('\n');
        for (int i = 0; i < lines.Length; i++)
            if (lines[i].TrimEnd('\r').StartsWith(key, StringComparison.Ordinal))
            {
                lines[i] = key + setting + (lines[i].EndsWith("\r", StringComparison.Ordinal) ? "\r" : "");
                return string.Join("\n", lines);
            }
        return text.Length == 0 ? key + setting : text + "\n" + key + setting;
    }
    public static string WithMarker(string userData) => SetValue(userData, MarkerKey, "Mixed.v2");
    static int EnrolledMaximum(string userData) => int.TryParse(ReadValue(userData, MaximumMarker), out int value) && value > 0 ? value : 0;
    public static string EnrollUserData(string userData, int maximum, EncodingPlan plan) =>
        SetValue(SetValue(SetValue(WithMarker(userData), MaximumMarker, maximum.ToString()), FormatMarker, plan.Format.ToString()), QualityMarker, plan.Quality.ToString());

    public static bool TryReadPlan(string userData, out EncodingPlan plan)
    {
        plan = default;
        if (Lines(userData).Contains(Marker))
        {
            if (!Enum.TryParse(ReadValue(userData, FormatMarker), out TextureImporterFormat format) ||
                !int.TryParse(ReadValue(userData, QualityMarker), out int quality)) return false;
            bool crunch = format == TextureImporterFormat.ETC_RGB4Crunched || format == TextureImporterFormat.ETC2_RGBA8Crunched;
            if (!(crunch && quality == 80) &&
                !((format == TextureImporterFormat.ASTC_4x4 || format == TextureImporterFormat.ASTC_6x6) && quality == 50) &&
                !(format == TextureImporterFormat.ASTC_4x4 && quality == 100)) return false;
            plan = new EncodingPlan(format, quality, crunch); return true;
        }
        if (Lines(userData).Contains(LegacyMarker))
        { plan = new EncodingPlan(TextureImporterFormat.ASTC_4x4, 50, false); return true; }
        return false;
    }

    public static bool IsSupportedPath(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        string path = value.Replace('\\', '/');
        if (!path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
            path.Split('/').Any(part => part == ".." || part.Equals("Editor", StringComparison.OrdinalIgnoreCase))) return false;
        string extension = Path.GetExtension(path).ToLowerInvariant();
        return extension == ".png" || extension == ".jpg" || extension == ".jpeg" ||
            extension == ".tga" || extension == ".psd" || extension == ".tif" ||
            extension == ".tiff" || extension == ".bmp";
    }

    public static bool IsColorType(TextureImporterType type, TextureImporterShape shape, bool sRGB) =>
        shape == TextureImporterShape.Texture2D && (type == TextureImporterType.Sprite || type == TextureImporterType.Default && sRGB);
    static bool IsColorTexture(TextureImporter importer) => IsColorType(importer.textureType, importer.textureShape, importer.sRGBTexture);

    public static bool IsOrdinaryColorFormat(TextureImporterFormat format)
    {
        switch (format)
        {
            case TextureImporterFormat.Automatic:
            case TextureImporterFormat.RGBA32: case TextureImporterFormat.ARGB32: case TextureImporterFormat.RGB24:
            case TextureImporterFormat.ARGB16: case TextureImporterFormat.RGB16: case TextureImporterFormat.RGBA16:
            case TextureImporterFormat.DXT1: case TextureImporterFormat.DXT5: case TextureImporterFormat.BC7:
            case TextureImporterFormat.DXT1Crunched: case TextureImporterFormat.DXT5Crunched:
            case TextureImporterFormat.ETC_RGB4: case TextureImporterFormat.ETC2_RGB4:
            case TextureImporterFormat.ETC2_RGB4_PUNCHTHROUGH_ALPHA: case TextureImporterFormat.ETC2_RGBA8:
            case TextureImporterFormat.ETC_RGB4Crunched: case TextureImporterFormat.ETC2_RGBA8Crunched:
            case TextureImporterFormat.ASTC_4x4: case TextureImporterFormat.ASTC_5x5: case TextureImporterFormat.ASTC_6x6:
            case TextureImporterFormat.ASTC_8x8: case TextureImporterFormat.ASTC_10x10: case TextureImporterFormat.ASTC_12x12:
                return true;
            default: return false;
        }
    }
    static TextureImporterFormat EffectiveFormat(TextureImporter importer)
    {
        var android = importer.GetPlatformTextureSettings(Android);
        return android.overridden ? android.format : importer.GetDefaultPlatformTextureSettings().format;
    }

    public static string SkipReason(string path, TextureImporter importer, bool allowMipmapped = false)
    {
        if (!IsSupportedPath(path)) return "Not a project LDR color-image path";
        if (importer == null) return "Not a TextureImporter";
        if (IsPixelGuardPath(path)) return "Existing pixel/chroma guard contract";
        if (importer.isReadable) return "CPU-readable: requires separate runtime pixel-access review";
        if (importer.mipmapEnabled && !allowMipmapped) return "Existing mipmapped import preserved after native-format fallback validation";
        if (!IsColorTexture(importer)) return "Not a 2D sprite/sRGB default color texture (data/normal/HDR preserved)";
        if (!IsOrdinaryColorFormat(EffectiveFormat(importer))) return "Special/HDR/single-channel/signed format preserved";
        return null;
    }

    public static int EffectiveMaximum(TextureImporter importer)
    {
        var settings = importer.GetPlatformTextureSettings(Android);
        return settings.overridden ? settings.maxTextureSize : importer.maxTextureSize;
    }

    public static void Configure(TextureImporter importer)
    {
        if (!TryReadPlan(importer.userData, out EncodingPlan plan))
            throw new InvalidDataException("Enrolled texture has no valid persisted Android encoding plan: " + importer.assetPath);
        // Capture the active limit BEFORE enabling the platform override. This
        // preserves current imported resolution; no size/filter/mip/sprite edits.
        int enrolled = EnrolledMaximum(importer.userData);
        int maximum = enrolled > 0 ? enrolled : EffectiveMaximum(importer);
        var settings = importer.GetPlatformTextureSettings(Android);
        settings.name = Android;
        settings.overridden = true;
        settings.maxTextureSize = maximum;
        settings.format = plan.Format;
        settings.textureCompression = TextureImporterCompression.Compressed;
        settings.compressionQuality = plan.Quality;
        settings.crunchedCompression = plan.Crunched;
        settings.allowsAlphaSplitting = false;
        importer.SetPlatformTextureSettings(settings);
    }

    /// <summary>Read-only preview. One project-relative asset path per line.</summary>
    public static string PreviewFromPathList(string pathList) => Run(pathList, false);
    /// <summary>Explicit integration step, only after the active build has ended.</summary>
    public static string ApplyFromPathList(string pathList) => Run(pathList, true);

    // Explicit opt-in only after reviewing same-resolution Best ASTC4 samples.
    // This does not change the existing mixed policy or enroll new assets on import.
    public static void ApplyBestReleaseBatch()
    {
        try
        {
            string list=Environment.GetEnvironmentVariable("ERONYA_TEXTURE_APPLY_PATHS");
            if(string.IsNullOrWhiteSpace(list)||!File.Exists(list))throw new InvalidDataException("Explicit texture list required");
            if(File.ReadAllLines(list).Select(x=>x.Trim()).Where(x=>x.Length>0&&!x.StartsWith("#",StringComparison.Ordinal)).Any(x=>!IsSelectedBackground(x)))
                throw new InvalidDataException("Best release batch is restricted to the established background whitelist");
            Debug.Log(Run(list,true,new EncodingPlan(TextureImporterFormat.ASTC_4x4,100,false)));
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }

    static string Run(string pathList, bool apply, EncodingPlan? explicitPlan = null)
    {
        if (apply && EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            throw new InvalidOperationException("Select Android while the Editor is idle before planning from imported dimensions.");
        if (apply && (BuildPipeline.isBuildingPlayer || EditorApplication.isCompiling ||
            EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode))
            throw new InvalidOperationException("Wait for builds, imports, compilation and Play Mode to finish.");
        var rows = new List<AuditRow>();
        var report = new AuditReport { utc = DateTime.UtcNow.ToString("o"), status = apply ? "applied" : "preview" };
        if(explicitPlan.HasValue)report.format="Explicit ASTC4x4 Best100; resolution/filter/mips/alpha/sprites preserved";
        var paths = File.ReadAllLines(pathList).Select(x => x.Trim().Replace('\\', '/'))
            .Where(x => x.Length > 0 && !x.StartsWith("#", StringComparison.Ordinal)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        report.total = paths.Length;
        Directory.CreateDirectory(Output);
        // Never overwrite the before-evidence from a prior/partially failed run.
        string output = Output + (apply ? "/apply-" : "/preview-") +
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".json";
        const int batchSize = 32;
        try
        {
            for (int start = 0; start < paths.Length; start += batchSize)
            {
                var queued = new List<AuditRow>();
                if (apply) AssetDatabase.StartAssetEditing();
                try
                {
                    foreach (string path in paths.Skip(start).Take(batchSize))
                    {
                        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                        string reason = SkipReason(path, importer, explicitPlan.HasValue && IsSelectedBackground(path) &&
                            explicitPlan.Value.Format==TextureImporterFormat.ASTC_4x4 && explicitPlan.Value.Quality==100);
                        var row = new AuditRow { path = path, result = reason ?? (apply ? "queued" : "Mixed candidate; real dimension plan is selected during Apply") };
                        rows.Add(row); report.processed++;
                        if (reason != null) { report.skipped++; continue; }
                        row.guid = AssetDatabase.AssetPathToGUID(path);
                        row.maximumSize = EffectiveMaximum(importer);
                        row.beforeFormat = importer.GetPlatformTextureSettings(Android).format.ToString();
                        if (!apply) { report.changed++; continue; }
                        var beforeTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                        if (beforeTexture == null)
                            throw new InvalidDataException("Cannot establish imported dimensions before changing settings: " + path);
                        row.beforeWidth = beforeTexture.width; row.beforeHeight = beforeTexture.height;
                        beforeTexture = null;
                        EncodingPlan plan = explicitPlan ?? SelectPlan(path, row.beforeWidth, row.beforeHeight,
                            importer.alphaSource, importer.DoesSourceTextureHaveAlpha(), importer.mipmapEnabled);
                        row.requestedFormat = plan.Format.ToString(); row.requestedQuality = plan.Quality; row.requestedCrunch = plan.Crunched;
                        var before = EditorJsonUtility.ToJson(importer);
                        // Explicit enrolment/migration is the only place that
                        // chooses a plan or replaces the legacy v1 marker. The
                        // callback reads this plan and never loads the asset.
                        importer.userData = EnrollUserData(importer.userData, row.maximumSize, plan);
                        Configure(importer);
                        if (EditorJsonUtility.ToJson(importer) == before)
                        {
                            row.pngSha256 = Hash(path);
                            var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                            row.importedFormat = imported == null ? "missing" : imported.format.ToString();
                            row.afterWidth = imported == null ? 0 : imported.width;
                            row.afterHeight = imported == null ? 0 : imported.height;
                            row.dependencyHash = AssetDatabase.GetAssetDependencyHash(path).ToString();
                            row.actualCrunch = importer.GetPlatformTextureSettings(Android).crunchedCompression;
                            // Metadata alone is not evidence that a prior queued
                            // import finished. Requeue unless the live Android
                            // artifact already has the requested native format.
                            if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android &&
                                MetadataMatches(importer, plan) && imported != null && imported.format == plan.NativeFormat &&
                                row.beforeWidth == row.afterWidth && row.beforeHeight == row.afterHeight)
                            { row.result = "Already configured; live Android " + row.requestedFormat + " artifact verified"; report.skipped++; continue; }
                            row.result = "Metadata already configured; artifact requires controlled reimport";
                        }
                        row.pngSha256 = Hash(path);
                        queued.Add(row);
                        EditorUtility.SetDirty(importer);
                        AssetDatabase.WriteImportSettingsIfDirty(path);
                        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                    }
                    // Persist the queue before StopAssetEditing starts the expensive
                    // imports. A subsequent explicit run retains this ledger and
                    // revalidates/requeues already-configured artifacts.
                    SaveReport(output, report, rows);
                }
                finally { if (apply) AssetDatabase.StopAssetEditing(); }
                foreach (var row in queued)
                {
                    var importer = (TextureImporter)AssetImporter.GetAtPath(row.path);
                    if (row.guid != AssetDatabase.AssetPathToGUID(row.path) || row.pngSha256 != Hash(row.path))
                        throw new InvalidDataException("Source image or GUID changed unexpectedly: " + row.path);
                    if (row.maximumSize != EffectiveMaximum(importer))
                        throw new InvalidDataException("Active Android size limit changed: " + row.path);
                    if (!TryReadPlan(importer.userData, out EncodingPlan plan))
                        throw new InvalidDataException("Persisted encoding plan missing after import: " + row.path);
                    row.actualCrunch = importer.GetPlatformTextureSettings(Android).crunchedCompression;
                    if (plan.Format.ToString() != row.requestedFormat || plan.Quality != row.requestedQuality || plan.Crunched != row.requestedCrunch || !MetadataMatches(importer, plan))
                        throw new InvalidDataException("Another importer replaced the Android texture policy: " + row.path);
                    var imported = AssetDatabase.LoadAssetAtPath<Texture2D>(row.path);
                    row.importedFormat = imported == null ? "missing" : imported.format.ToString();
                    row.afterWidth = imported == null ? 0 : imported.width;
                    row.afterHeight = imported == null ? 0 : imported.height;
                    row.dependencyHash = AssetDatabase.GetAssetDependencyHash(row.path).ToString();
                    if (row.beforeWidth != row.afterWidth || row.beforeHeight != row.afterHeight)
                        throw new InvalidDataException("Imported texture dimensions changed: " + row.path + " (" +
                            row.beforeWidth + "x" + row.beforeHeight + " -> " + row.afterWidth + "x" + row.afterHeight + ")");
                    if (EditorUserBuildSettings.activeBuildTarget == BuildTarget.Android &&
                        (imported == null || imported.format != plan.NativeFormat))
                        throw new InvalidDataException("Android artifact is not " + row.requestedFormat + " after import: " + row.path + " (" + row.importedFormat + ")");
                    row.result = row.requestedFormat + " applied; source SHA256/GUID/dimensions/maximum/quality/crunch verified";
                    report.changed++;
                }
                SaveReport(output, report, rows);
                // The default includes scene, component and script/static roots;
                // do not use the false overload, which could release live art.
                if (apply && queued.Count > 0) EditorUtility.UnloadUnusedAssetsImmediate();
                if (apply) Debug.Log("Android textures: " + report.processed + "/" + report.total + "; " + report.changed + " changed, " + report.skipped + " skipped. Checkpoint: " + output);
            }
        }
        catch { report.status = "failed; completed batches retained; inspect queued rows before resuming"; throw; }
        finally { SaveReport(output, report, rows); }
        return report.status + ": " + report.changed + " candidates/changed, " + report.skipped + " skipped; " + output;
    }

    static void SaveReport(string output, AuditReport report, List<AuditRow> rows)
    {
        report.textures = rows.ToArray();
        File.WriteAllText(output, JsonUtility.ToJson(report, true));
    }

    static bool MetadataMatches(TextureImporter importer, EncodingPlan plan)
    {
        var actual = importer.GetPlatformTextureSettings(Android);
        return actual.overridden && actual.format == plan.Format && actual.compressionQuality == plan.Quality &&
            actual.crunchedCompression == plan.Crunched && actual.textureCompression == TextureImporterCompression.Compressed;
    }

    static string Hash(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }
}
