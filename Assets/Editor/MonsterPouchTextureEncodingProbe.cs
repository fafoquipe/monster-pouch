using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using UnityEditor;
using UnityEngine;

// Editor-only experiment. Never changes sources, importers, or game settings.
public static class MonsterPouchTextureEncodingProbe
{
    [Serializable] public sealed class Sample
    {
        public string path, sourceSha256, format, actualFormat, reference, encoded, decoded, decodeError, error;
        public int width, height, quality, rawBytes, deflateBytes;
        public double seconds;
    }
    [Serializable] public sealed class Report { public Sample[] samples; }

    public static string CaptureImported(string listPath)
    {
        var paths = File.ReadAllLines(listPath).Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        if (paths.Length > 4) throw new ArgumentException("Maximum four imported snapshots.");
        string output = "Logs/local-validation/texture-encoding-probe/imported-" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        Directory.CreateDirectory(output);
        var rows = new List<Sample>();
        foreach (string path in paths)
        {
            var original = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (original == null) throw new FileNotFoundException(path);
            var snapshot = Readback(original);
            try
            {
                string file = output + "/" + rows.Count + "-imported.png";
                File.WriteAllBytes(file, snapshot.EncodeToPNG());
                rows.Add(new Sample { path = path, width = original.width, height = original.height,
                    actualFormat = original.format.ToString(), decoded = file });
            }
            finally { UnityEngine.Object.DestroyImmediate(snapshot); }
        }
        File.WriteAllText(output + "/report.json", JsonUtility.ToJson(new Report { samples = rows.ToArray() }, true));
        EditorUtility.UnloadUnusedAssetsImmediate();
        return "Actual imported textures captured: " + output + "/report.json";
    }

    public static string Run(string listPath)
    {
        var paths = File.ReadAllLines(listPath).Select(x => x.Trim()).Where(x => x.Length > 0).ToArray();
        if (paths.Length > 4) throw new ArgumentException("Maximum four samples.");
        string output = "Logs/local-validation/texture-encoding-probe/" + DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
        Directory.CreateDirectory(output);
        var rows = new List<Sample>();
        foreach (string path in paths)
        {
            var original = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (original == null) throw new FileNotFoundException(path);
            Texture2D reference = Readback(original);
            Color32[] referencePixels = reference.GetPixels32();
            var format = referencePixels.Any(pixel => pixel.a < 255)
                ? TextureFormat.ETC2_RGBA8Crunched : TextureFormat.ETC_RGB4Crunched;
            string referencePath = output + "/" + rows.Count + "-reference.png";
            File.WriteAllBytes(referencePath, reference.EncodeToPNG());
            try
            {
                foreach (int quality in new[] { 50, 80 })
                {
                    var row = new Sample { path = path, width = reference.width, height = reference.height,
                        quality = quality, format = format.ToString(), reference = referencePath };
                    using (var sha = SHA256.Create()) using (var stream = File.OpenRead(path))
                        row.sourceSha256 = BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "");
                    Texture2D candidate = null;
                    var watch = System.Diagnostics.Stopwatch.StartNew();
                    try
                    {
                        candidate = new Texture2D(reference.width, reference.height, TextureFormat.RGBA32, false);
                        candidate.SetPixels32(referencePixels); candidate.Apply(false, false);
                        EditorUtility.CompressTexture(candidate, format, quality);
                        row.actualFormat = candidate.format.ToString();
                        if (candidate.format != format)
                            throw new InvalidOperationException("Requested Crunch format was not produced: " + candidate.format);
                        byte[] bytes = candidate.GetRawTextureData();
                        row.rawBytes = bytes.Length;
                        row.encoded = output + "/" + rows.Count + "-etc2-q" + quality + ".crn";
                        File.WriteAllBytes(row.encoded, bytes);
                        using (var compressed = new MemoryStream())
                        {
                            using (var zip = new DeflateStream(compressed, System.IO.Compression.CompressionLevel.Optimal, true))
                                zip.Write(bytes, 0, bytes.Length);
                            row.deflateBytes = checked((int)compressed.Length);
                        }
                        Texture2D decoded = null;
                        try
                        {
                            decoded = new Texture2D(candidate.width, candidate.height, TextureFormat.RGBA32, false);
                            decoded.SetPixels32(candidate.GetPixels32()); decoded.Apply(false, false);
                            row.decoded = output + "/" + rows.Count + "-etc2-q" + quality + ".png";
                            File.WriteAllBytes(row.decoded, decoded.EncodeToPNG());
                        }
                        catch (Exception exception) { row.decodeError = exception.Message; }
                        finally { if (decoded != null) UnityEngine.Object.DestroyImmediate(decoded); }
                    }
                    catch (Exception exception) { row.error = exception.Message; }
                    finally
                    {
                        row.seconds = watch.Elapsed.TotalSeconds;
                        if (candidate != null) UnityEngine.Object.DestroyImmediate(candidate);
                        rows.Add(row);
                        File.WriteAllText(output + "/report.json", JsonUtility.ToJson(new Report { samples = rows.ToArray() }, true));
                    }
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(reference); }
        }
        EditorUtility.UnloadUnusedAssetsImmediate();
        return "Encoding experiment complete; quality review pending: " + output + "/report.json";
    }

    static Texture2D Readback(Texture texture)
    {
        var previous = RenderTexture.active;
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
}
