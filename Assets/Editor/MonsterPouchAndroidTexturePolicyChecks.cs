using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

/// <summary>Read-only contract checks and explicit compression previews; imports no project assets.</summary>
public static class MonsterPouchAndroidTexturePolicyChecks
{
    public static string RunChecks()
    {
        string planChecks = RunPlanChecks();
        Require(MonsterPouchAndroidTexturePolicy.IsSupportedPath("Assets/resources/MonsterPouch/UI/a.png"), "Runtime PNG accepted");
        Require(!MonsterPouchAndroidTexturePolicy.IsSupportedPath("Assets/Editor/a.png"), "Editor art excluded");
        Require(!MonsterPouchAndroidTexturePolicy.IsSupportedPath("Assets/../outside.png"), "Traversal excluded");
        Require(!MonsterPouchAndroidTexturePolicy.IsSupportedPath("Assets/art/light.exr"), "HDR excluded");
        string original = "Existing editor metadata\nkey=value";
        string marked = MonsterPouchAndroidTexturePolicy.WithMarker(original);
        Require(marked.StartsWith(original + "\n", StringComparison.Ordinal), "User metadata preserved");
        Require(MonsterPouchAndroidTexturePolicy.WithMarker(marked) == marked, "Marker idempotent");
        Require(!MonsterPouchAndroidTexturePolicy.HasMarker("prefix" + MonsterPouchAndroidTexturePolicy.Marker), "Marker is a complete line");
        // An AssetImporter cannot be constructed as an independent ScriptableObject.
        // Check actual importers read-only; Configure is exercised on representative
        // assets during the explicit apply/visual comparison integration step.
        int inspected = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/resources" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null) continue;
            int maximum = MonsterPouchAndroidTexturePolicy.EffectiveMaximum(importer);
            var android = importer.GetPlatformTextureSettings("Android");
            Require(maximum == (android.overridden ? android.maxTextureSize : importer.maxTextureSize), "Active maximum preserved: " + path);
            if (importer.isReadable)
                Require(MonsterPouchAndroidTexturePolicy.SkipReason(path, importer) != null, "CPU-read access excluded: " + path);
            inspected++;
        }
        Require(inspected > 0, "Live Resources importers inspected");
        return "Android texture policy: 7 path/marker checks and " + inspected + " read-only importer checks passed. " + planChecks + " Compression and rendered quality still require Unity visual validation.";
    }

    /// <summary>Pure planning/metadata checks. Does not call AssetDatabase or import assets.</summary>
    public static string RunPlanChecks()
    {
        const string unit = "Assets/resources/MonsterPouch/CharacterMotion/antidota/basic-hit.png";
        const string sky = "Assets/resources/MonsterPouch/UI/ScenePanoramas/Boards/aireola-ground-pattern.png";
        var rgba = MonsterPouchAndroidTexturePolicy.SelectPlan(unit, 512, 512, TextureImporterAlphaSource.FromInput, true);
        Require(rgba.Format == TextureImporterFormat.ETC2_RGBA8Crunched && rgba.Crunched && rgba.Quality == 80, "Compatible transparent color uses Crunch80 RGBA");
        var noAlpha = MonsterPouchAndroidTexturePolicy.SelectPlan(unit, 512, 512, TextureImporterAlphaSource.None, true);
        Require(noAlpha.Format == TextureImporterFormat.ETC2_RGBA8Crunched, "Opaque imports request stable native RGBA Crunch without changing alpha settings");
        var opaqueInput = MonsterPouchAndroidTexturePolicy.SelectPlan(unit, 512, 512, TextureImporterAlphaSource.FromInput, false);
        Require(opaqueInput.Format == TextureImporterFormat.ETC2_RGBA8Crunched, "Opaque source uses explicit RGBA Crunch rather than relying on Unity RGB promotion");
        var gray = MonsterPouchAndroidTexturePolicy.SelectPlan(unit, 512, 512, TextureImporterAlphaSource.FromGrayScale, false);
        Require(gray.Format == TextureImporterFormat.ETC2_RGBA8Crunched, "Generated grayscale alpha must not be discarded");
        var oddWidth = MonsterPouchAndroidTexturePolicy.SelectPlan(unit, 514, 512, TextureImporterAlphaSource.FromInput, true);
        var oddHeight = MonsterPouchAndroidTexturePolicy.SelectPlan(unit, 512, 514, TextureImporterAlphaSource.FromInput, true);
        Require(oddWidth.Format == TextureImporterFormat.ASTC_4x4 && oddHeight.Format == TextureImporterFormat.ASTC_4x4 && !oddWidth.Crunched, "Both imported dimensions must be divisible by four");
        var background = MonsterPouchAndroidTexturePolicy.SelectPlan(sky, 1400, 2035, TextureImporterAlphaSource.FromInput, false);
        Require(background.Format == TextureImporterFormat.ASTC_6x6 && background.Quality == 50 && !background.Crunched, "Selected incompatible background uses ASTC6");
        var compatibleBackground = MonsterPouchAndroidTexturePolicy.SelectPlan(sky, 1400, 2036, TextureImporterAlphaSource.FromInput, false);
        Require(compatibleBackground.Format == TextureImporterFormat.ETC2_RGBA8Crunched, "Crunch has priority for compatible background dimensions");
        var mippedBackground = MonsterPouchAndroidTexturePolicy.SelectPlan(sky, 1152, 1920, TextureImporterAlphaSource.FromInput, false, true);
        Require(mippedBackground.Format == TextureImporterFormat.ASTC_6x6 && !mippedBackground.Crunched, "Mipmapped selected ground uses ASTC6 without disabling mipmaps");
        var mippedOther = MonsterPouchAndroidTexturePolicy.SelectPlan(unit, 512, 512, TextureImporterAlphaSource.FromInput, true, true);
        Require(mippedOther.Format == TextureImporterFormat.ASTC_4x4 && !mippedOther.Crunched, "Mipmapped non-background preserves higher quality ASTC4");
        Require(MonsterPouchAndroidTexturePolicy.SelectedBackgroundCount == 27 &&
            !MonsterPouchAndroidTexturePolicy.IsSelectedBackground("Assets/resources/MonsterPouch/UI/ScenePanoramas/Boards/royal-rim.png"), "ASTC6 whitelist has only the 27 approved backgrounds, not frames");
        Require(MonsterPouchAndroidTexturePolicy.IsPixelGuardPath("ASSETS/ART/UI/BRIEF/BRIEF-CLOSED.PNG"), "Chroma guard remains case-insensitive and excluded");
        Require(!MonsterPouchAndroidTexturePolicy.IsOrdinaryColorFormat(TextureImporterFormat.RGBAHalf) &&
            !MonsterPouchAndroidTexturePolicy.IsOrdinaryColorFormat(TextureImporterFormat.ASTC_HDR_4x4) &&
            !MonsterPouchAndroidTexturePolicy.IsOrdinaryColorFormat(TextureImporterFormat.BC5) &&
            !MonsterPouchAndroidTexturePolicy.IsOrdinaryColorFormat(TextureImporterFormat.EAC_R) &&
            !MonsterPouchAndroidTexturePolicy.IsOrdinaryColorFormat(TextureImporterFormat.Alpha8), "HDR, channel data, normal and alpha-only formats remain excluded");
        Require(MonsterPouchAndroidTexturePolicy.IsOrdinaryColorFormat(TextureImporterFormat.ASTC_4x4) &&
            MonsterPouchAndroidTexturePolicy.IsOrdinaryColorFormat(TextureImporterFormat.ETC2_RGBA8), "Already compressed ordinary color can be enrolled");
        Require(!MonsterPouchAndroidTexturePolicy.IsColorType(TextureImporterType.Default, TextureImporterShape.Texture2D, false) &&
            !MonsterPouchAndroidTexturePolicy.IsColorType(TextureImporterType.NormalMap, TextureImporterShape.Texture2D, true) &&
            !MonsterPouchAndroidTexturePolicy.IsColorType(TextureImporterType.Sprite, TextureImporterShape.TextureCube, true), "Linear data, normal maps and cubemaps are not ordinary 2D color");
        string legacy = "Existing custom metadata\r\n" + MonsterPouchAndroidTexturePolicy.LegacyMarker + "\r\nMonsterPouch.AndroidTexturePolicy.Maximum=2048";
        Require(MonsterPouchAndroidTexturePolicy.TryReadPlan(legacy, out var old) && old.Format == TextureImporterFormat.ASTC_4x4 && old.Quality == 50 && !old.Crunched, "Four existing legacy samples retain their legacy plan until explicit migration");
        string migrated = MonsterPouchAndroidTexturePolicy.EnrollUserData(legacy, 2048, rgba);
        Require(migrated.StartsWith("Existing custom metadata\r\n", StringComparison.Ordinal) &&
            !migrated.Contains(MonsterPouchAndroidTexturePolicy.LegacyMarker) &&
            MonsterPouchAndroidTexturePolicy.HasMarker(migrated) &&
            MonsterPouchAndroidTexturePolicy.TryReadPlan(migrated, out var restored) && restored.Format == rgba.Format && restored.Quality == 80 && restored.Crunched,
            "Explicit migration preserves custom metadata/maximum and round-trips the persisted mixed plan");
        Require(MonsterPouchAndroidTexturePolicy.EnrollUserData(migrated, 2048, rgba) == migrated, "Mixed enrollment is idempotent");
        Require(!MonsterPouchAndroidTexturePolicy.TryReadPlan(MonsterPouchAndroidTexturePolicy.Marker, out _), "Incomplete v2 plan cannot silently select a format");
        bool rejected = false;
        try { MonsterPouchAndroidTexturePolicy.SelectPlan(unit, 0, 512, TextureImporterAlphaSource.None, false); }
        catch (ArgumentOutOfRangeException) { rejected = true; }
        Require(rejected, "Missing imported dimensions cannot create a plan");
        return "Mixed policy planning checks passed (Crunch compatibility/alpha, NPOT threshold, 27-background whitelist, special formats, legacy migration, persisted plan, idempotence and invalid input).";
    }

    static void Require(bool condition, string message)
    { if (!condition) throw new InvalidOperationException("Android texture policy check failed: " + message); }

    [Serializable] public sealed class Comparison
    {
        public string path, image, referenceFormat;
        public int width, height, cropX, cropY, changedAlphaPixels;
        public long referenceBytes, compressedBytes;
        public double visibleRgbRms, alphaRms;
        public int maximumAlphaError;
    }
    [Serializable] public sealed class Comparisons
    {
        public string layout = "Columns: reference dark, ASTC4x4 dark, reference light, ASTC4x4 light. Top: 1:1; bottom: 4x nearest-neighbour detail from same crop centre. Reference is the CURRENT imported texture, including existing chroma cleanup.";
        public Comparison[] samples;
    }
    [Serializable] public sealed class NativeCandidate
    {
        public string path, guid, sourceSha256, astc, rawSha256, referenceFormat, status, referencePng;
        public int width, height, blockX = 4, blockY = 4, blockZ = 1, rawBytes;
        public string format = "ASTC_4x4", preset = "Unity TextureCompressionQuality.Normal";
        public bool isActualImportedArtifact = false;
    }
    [Serializable] public sealed class NativeCandidates { public NativeCandidate[] samples; }

    /// <summary>
    /// Compare up to eight currently imported textures with ASTC4x4 at normal quality.
    /// No metadata, source PNG or imported asset is changed. Outputs are under Logs.
    /// Run before enrolling these samples; already-compressed inputs are rejected.
    /// </summary>
    public static void BuildReleaseSampleBundleBatch()
    {
        try
        {
            string list=Environment.GetEnvironmentVariable("ERONYA_TEXTURE_SAMPLE_PATHS");
            string output=Environment.GetEnvironmentVariable("ERONYA_TEXTURE_SAMPLE_OUTPUT");
            Require(!string.IsNullOrWhiteSpace(list)&&File.Exists(list),"Explicit source list required");
            Require(!string.IsNullOrWhiteSpace(output)&&!Directory.Exists(output),"Fresh bundle evidence directory required");
            Require(EditorUserBuildSettings.activeBuildTarget==BuildTarget.Android,"Android target required");
            var paths=File.ReadAllLines(list).Where(x=>!string.IsNullOrWhiteSpace(x)).ToArray();
            Require(paths.Length==3&&paths.All(MonsterPouchAndroidTexturePolicy.IsSelectedBackground),"Only reviewed background samples");
            Directory.CreateDirectory(output);
            var rows=new List<object>();
            foreach(string path in paths)
            {
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceUpdate|ImportAssetOptions.ForceSynchronousImport);
                var importer=(TextureImporter)AssetImporter.GetAtPath(path);
                var setting=importer.GetPlatformTextureSettings("Android");
                var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                rows.Add(new {path,guid=AssetDatabase.AssetPathToGUID(path),requestedFormat=setting.format.ToString(),quality=setting.compressionQuality,
                    editorFormat=texture.format.ToString(),graphicsFormat=texture.graphicsFormat.ToString(),width=texture.width,height=texture.height,
                    mipmapCount=texture.mipmapCount,mipmapEnabled=importer.mipmapEnabled,filter=importer.filterMode.ToString(),readable=importer.isReadable});
            }
            File.WriteAllText(Path.Combine(output,"editor-observation.json"),Newtonsoft.Json.JsonConvert.SerializeObject(new {
                target=EditorUserBuildSettings.activeBuildTarget.ToString(),astcGpuSupported=SystemInfo.SupportsTextureFormat(TextureFormat.ASTC_4x4),textures=rows},Newtonsoft.Json.Formatting.Indented));
            var manifest=BuildPipeline.BuildAssetBundles(output,new[]{new AssetBundleBuild{assetBundleName="opaque-backgrounds",assetNames=paths}},
                BuildAssetBundleOptions.UncompressedAssetBundle|BuildAssetBundleOptions.ForceRebuildAssetBundle,BuildTarget.Android);
            Require(manifest!=null&&File.Exists(Path.Combine(output,"opaque-backgrounds")),"Android bundle built for binary inspection");
            Debug.Log("Android sample bundle exported; serialized texture format inspection remains required.");
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }

    public static void ExportReleaseSamplesBatch()
    {
        try
        {
            string list=Environment.GetEnvironmentVariable("ERONYA_TEXTURE_SAMPLE_PATHS");
            string output=Environment.GetEnvironmentVariable("ERONYA_TEXTURE_SAMPLE_OUTPUT");
            Require(!string.IsNullOrWhiteSpace(list)&&File.Exists(list),"Explicit sample list required");
            Require(!string.IsNullOrWhiteSpace(output)&&!Directory.Exists(output),"Use a fresh output directory");
            Debug.Log(CompareSamplesFromPathList(list,output,TextureCompressionQuality.Best));
            EditorApplication.Exit(0);
        }
        catch(Exception error){Debug.LogException(error);EditorApplication.Exit(1);}
    }

    public static string CompareSamplesFromPathList(string pathList)
        => CompareSamplesFromPathList(pathList,"Logs/local-validation/android-texture-policy/comparison",TextureCompressionQuality.Normal);

    public static string CompareSamplesFromPathList(string pathList,string output,TextureCompressionQuality quality)
    {
        if (BuildPipeline.isBuildingPlayer || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Wait for builds, imports, compilation and Play Mode to finish.");
        var paths = File.ReadAllLines(pathList).Select(x => x.Trim().Replace('\\', '/'))
            .Where(x => x.Length > 0 && !x.StartsWith("#", StringComparison.Ordinal)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        Require(paths.Length > 0 && paths.Length <= 8, "Choose one to eight representative samples");

        Directory.CreateDirectory(output);
        var results = new List<Comparison>();
        var nativeCandidates = new List<NativeCandidate>();
        foreach (string path in paths)
        {
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            Require(MonsterPouchAndroidTexturePolicy.SkipReason(path, importer, true) == null, "Uncompressed eligible sample required: " + path);
            var original = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            Require(original != null, "Sample texture exists: " + path);
            Require(original.format == TextureFormat.RGBA32 || original.format == TextureFormat.ARGB32 || original.format == TextureFormat.RGB24,
                "Preview requires an uncompressed current target; switch target only when editor is idle: " + path);
            var reference = Readback(original);
            Texture2D candidate = null, decoded = null, sheet = null;
            try
            {
                var before = reference.GetPixels32();
                candidate = new Texture2D(original.width, original.height, TextureFormat.RGBA32, false);
                candidate.SetPixels32(before); candidate.Apply(false, false);
                EditorUtility.CompressTexture(candidate, TextureFormat.ASTC_4x4, quality);
                Require(candidate.format == TextureFormat.ASTC_4x4, "ASTC compression succeeded: " + path);
                // This temporary candidate is readable; the source importer is
                // untouched. Save native blocks before any unsupported GPU/CPU
                // conversion can fail, so an external decoder can inspect them.
                Require(candidate.isReadable, "Temporary ASTC candidate must retain CPU data: " + path);
                byte[] raw = candidate.GetRawTextureData();
                int expected = checked(((original.width + 3) / 4) * ((original.height + 3) / 4) * 16);
                Require(raw.Length == expected, "Native ASTC mip0 byte count: " + path);
                var native = new NativeCandidate { path = path, guid = AssetDatabase.AssetPathToGUID(path),
                    width = original.width, height = original.height, rawBytes = raw.Length,
                    referenceFormat = original.format.ToString(), status = "Native candidate exported; decode pending",
                    astc = output + "/" + nativeCandidates.Count.ToString("00") + "-" + Path.GetFileNameWithoutExtension(path) + ".astc" };
                using (var sha = SHA256.Create())
                using (var stream = File.OpenRead(path))
                    native.sourceSha256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
                using (var sha = SHA256.Create())
                    native.rawSha256 = BitConverter.ToString(sha.ComputeHash(raw)).Replace("-", "").ToLowerInvariant();
                using (var stream = File.Create(native.astc))
                using (var writer = new BinaryWriter(stream))
                {
                    writer.Write(new byte[] { 0x13, 0xAB, 0xA1, 0x5C, 4, 4, 1 });
                    foreach (int dimension in new[] { original.width, original.height, 1 })
                    { writer.Write((byte)dimension); writer.Write((byte)(dimension >> 8)); writer.Write((byte)(dimension >> 16)); }
                    writer.Write(raw);
                }
                native.preset="Unity TextureCompressionQuality."+quality;
                native.referencePng=output+"/"+nativeCandidates.Count.ToString("00")+"-reference.png";
                File.WriteAllBytes(native.referencePng,reference.EncodeToPNG());
                nativeCandidates.Add(native);
                string nativeManifest = output + "/native-candidates.json";
                File.WriteAllText(nativeManifest, JsonUtility.ToJson(new NativeCandidates { samples = nativeCandidates.ToArray() }, true));
                // DX11 does not natively sample ASTC on many Windows GPUs. Never
                // turn an unsupported GPU sample into a black/magenta "preview".
                // Unity's native converter is attempted first for a CPU RGBA
                // texture; require success before any GPU readback is used.
                try
                {
                    if (!SystemInfo.SupportsTextureFormat(TextureFormat.ASTC_4x4))
                    {
                        EditorUtility.CompressTexture(candidate, TextureFormat.RGBA32, TextureCompressionQuality.Normal);
                        Require(candidate.format == TextureFormat.RGBA32,
                            "This Unity Editor cannot CPU-decode ASTC; use an external astcenc decoder before visual approval: " + path);
                    }
                    decoded = Readback(candidate);
                    native.status = "Native candidate exported; Unity comparison decoded";
                }
                catch (Exception exception)
                {
                    native.status = "Native candidate exported; external CPU decode required: " + exception.Message;
                    Debug.LogWarning(native.status + " (" + native.astc + ")");
                    continue;
                }
                finally { File.WriteAllText(nativeManifest, JsonUtility.ToJson(new NativeCandidates { samples = nativeCandidates.ToArray() }, true)); }
                var after = decoded.GetPixels32();
                int cropX, cropY;
                EdgeCrop(before, original.width, original.height, out cropX, out cropY);
                var result = Measure(path, original, before, after);
                result.cropX = cropX; result.cropY = cropY;
                sheet = Sheet(before, after, original.width, original.height, cropX, cropY);
                result.image = output + "/" + results.Count.ToString("00") + "-" + Path.GetFileNameWithoutExtension(path) + ".png";
                File.WriteAllBytes(result.image, sheet.EncodeToPNG());
                results.Add(result);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(reference);
                if (candidate != null) UnityEngine.Object.DestroyImmediate(candidate);
                if (decoded != null) UnityEngine.Object.DestroyImmediate(decoded);
                if (sheet != null) UnityEngine.Object.DestroyImmediate(sheet);
            }
        }
        File.WriteAllText(output + "/comparison.json", JsonUtility.ToJson(new Comparisons { samples = results.ToArray() }, true));
        return nativeCandidates.Count + " native Unity ASTC4x4 candidates exported; " + results.Count + " Unity comparisons generated under " + output + "; visual approval remains pending.";
    }

    static Texture2D Readback(Texture texture)
    {
        RenderTexture previous = RenderTexture.active;
        var target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        try
        {
            Graphics.Blit(texture, target); RenderTexture.active = target;
            var result = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false);
            result.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0, false);
            result.Apply(false, false); return result;
        }
        finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target); }
    }

    static Comparison Measure(string path, Texture2D reference, Color32[] before, Color32[] after)
    {
        var result = new Comparison { path = path, referenceFormat = reference.format.ToString(), width = reference.width, height = reference.height,
            referenceBytes = (long)reference.width * reference.height * (reference.format == TextureFormat.RGB24 ? 3 : 4),
            compressedBytes = (long)((reference.width + 3) / 4) * ((reference.height + 3) / 4) * 16 };
        double rgb = 0, alpha = 0, samples = 0;
        for (int i = 0; i < before.Length; i++)
        {
            int da = Math.Abs(before[i].a - after[i].a);
            alpha += da * da;
            if (da != 0) result.changedAlphaPixels++;
            result.maximumAlphaError = Math.Max(result.maximumAlphaError, da);
            if (before[i].a == 0) continue;
            double weight = before[i].a / 255.0;
            int dr = before[i].r - after[i].r, dg = before[i].g - after[i].g, db = before[i].b - after[i].b;
            rgb += (dr * dr + dg * dg + db * db) * weight; samples += 3 * weight;
        }
        result.visibleRgbRms = Math.Sqrt(rgb / Math.Max(1, samples));
        result.alphaRms = Math.Sqrt(alpha / before.Length);
        return result;
    }

    static void EdgeCrop(Color32[] pixels, int width, int height, out int cropX, out int cropY)
    {
        int selectedX = width / 2, selectedY = height / 2, best = -1;
        // Find a populated tile with the most alpha transitions, then show its
        // centre at actual pixels and 4x. Flat transparent margins do not win.
        for (int y = 0; y < height; y += 64)
        for (int x = 0; x < width; x += 64)
        {
            int score = 0;
            for (int yy = y; yy < Math.Min(y + 64, height); yy += 2)
            for (int xx = x; xx < Math.Min(x + 64, width); xx += 2)
            {
                int a = pixels[yy * width + xx].a;
                if (xx > 0) score += Math.Abs(a - pixels[yy * width + xx - 1].a);
                if (yy > 0) score += Math.Abs(a - pixels[(yy - 1) * width + xx].a);
            }
            if (score <= best) continue;
            best = score; selectedX = x + 32; selectedY = y + 32;
        }
        cropX = Math.Max(0, Math.Min(Math.Max(0, width - 256), selectedX - 128));
        cropY = Math.Max(0, Math.Min(Math.Max(0, height - 256), selectedY - 128));
    }

    static Texture2D Sheet(Color32[] before, Color32[] after, int width, int height, int cropX, int cropY)
    {
        var pixels = new Color32[1024 * 512];
        for (int y = 0; y < 512; y++)
        for (int x = 0; x < 1024; x++)
        {
            int column = x / 256, localX = x % 256;
            bool enlarged = y < 256;
            int sx = cropX + (enlarged ? 96 + localX / 4 : localX);
            int sy = cropY + (enlarged ? 96 + y / 4 : y - 256);
            var source = sx < width && sy < height ? (column % 2 == 0 ? before : after)[sy * width + sx] : new Color32(0, 0, 0, 0);
            byte background = (byte)(column < 2 ? ((x / 16 + y / 16) % 2 == 0 ? 24 : 48) : ((x / 16 + y / 16) % 2 == 0 ? 220 : 245));
            float a = source.a / 255f;
            pixels[y * 1024 + x] = new Color32((byte)Mathf.RoundToInt(source.r * a + background * (1 - a)),
                (byte)Mathf.RoundToInt(source.g * a + background * (1 - a)), (byte)Mathf.RoundToInt(source.b * a + background * (1 - a)), 255);
        }
        var sheet = new Texture2D(1024, 512, TextureFormat.RGBA32, false);
        sheet.SetPixels32(pixels); sheet.Apply(false, false); return sheet;
    }
}
