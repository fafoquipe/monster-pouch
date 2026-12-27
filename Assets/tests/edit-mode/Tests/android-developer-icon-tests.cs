using System;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

public sealed class AndroidDeveloperIconTests
{
    static Type Adapter => AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("MonsterPouchDeveloperBuildIcon")).First(t => t != null);
    static object Call(string method, params object[] args) => Adapter.GetMethod(method).Invoke(null, args);
#pragma warning disable 0618
    static readonly PlatformIconKind[] Kinds = { AndroidPlatformIconKind.Legacy, AndroidPlatformIconKind.Round, AndroidPlatformIconKind.Adaptive };
#pragma warning restore 0618
    static string Signature() => string.Join("|", PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any).Select(AssetDatabase.GetAssetPath)) + "#" +
        string.Join("#", Kinds.Select(k => string.Join("|", PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, k)
            .Select(icon => string.Join(",", icon.GetTextures().Select(AssetDatabase.GetAssetPath))))));

    [TestCase(false, "player")]
    [TestCase(true, "dev")]
    public void BothVariantsUseSeparateLayersAndRestoreAfterFailure(bool developer, string variant)
    {
        const string folder = "Assets/Editor/Branding/MoE/";
        string before = Signature(); IDisposable scope = null;
        try
        {
            scope = (IDisposable)Call("UseForBuild", developer);
            var legacy = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + variant + "-legacy.png");
            var background = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + variant + "-adaptive-background.png");
            var foreground = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + variant + "-adaptive-foreground.png");
            Assert.IsNotNull(legacy); Assert.AreEqual(1024, legacy.width); Assert.AreEqual(1024, legacy.height);
            Assert.IsNotNull(background); Assert.IsNotNull(foreground); Assert.AreEqual(432, foreground.width);
            foreach (var texture in new[] { legacy, background, foreground })
            {
                var importer = (TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(texture));
                Assert.AreEqual(TextureImporterCompression.Uncompressed, importer.textureCompression);
                Assert.AreEqual(TextureImporterNPOTScale.None, importer.npotScale);
                Assert.IsFalse(importer.mipmapEnabled); Assert.IsFalse(importer.isReadable);
            }
            CollectionAssert.AreEqual(new[] { legacy }, PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any));
            foreach (var kind in Kinds)
            {
                var slots = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind); Assert.IsNotEmpty(slots);
                foreach (var icon in slots)
                {
                    if (kind == AndroidPlatformIconKind.Adaptive)
                        CollectionAssert.AreEqual(new[] { background, foreground }, icon.GetTextures());
                    else Assert.AreSame(legacy, icon.GetTexture(0));
                }
            }
            throw new IOException("Synthetic build failure");
        }
        catch (IOException error) { Assert.AreEqual("Synthetic build failure", error.Message); }
        finally { scope?.Dispose(); }
        Assert.AreEqual(before, Signature()); scope.Dispose(); Assert.AreEqual(before, Signature());
    }
}
