using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEngine;

// Editor-only launcher assets, independent of the CPU-readable runtime logo.
// No AssetPostprocessor: adding one would invalidate every texture import.
public static class MoELauncherIcons
{
    public const string Folder = "Assets/Editor/Branding/MoE/";
    public const string PlayerLegacy = Folder + "player-legacy.png";
    public const string DevLegacy = Folder + "dev-legacy.png";
    public const string PlayerForeground = Folder + "player-adaptive-foreground.png";
    public const string DevForeground = Folder + "dev-adaptive-foreground.png";
    public const string PlayerBackground = Folder + "player-adaptive-background.png";
    public const string DevBackground = Folder + "dev-adaptive-background.png";

#pragma warning disable 0618
    static readonly PlatformIconKind[] Kinds = {
        AndroidPlatformIconKind.Legacy, AndroidPlatformIconKind.Round, AndroidPlatformIconKind.Adaptive
    };
#pragma warning restore 0618

    public static string Prepare()
    {
        foreach (string path in new[] { PlayerLegacy, DevLegacy, PlayerForeground, DevForeground, PlayerBackground, DevBackground })
        {
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            int size = path.EndsWith("-legacy.png", StringComparison.Ordinal) ? 1024 : 432;
            if (texture == null || texture.width != size || texture.height != size)
                throw new InvalidOperationException("Falta el icono MoE o sus medidas son incorrectas: " + path);
            var importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null || importer.mipmapEnabled || importer.npotScale != TextureImporterNPOTScale.None ||
                importer.textureCompression != TextureImporterCompression.Uncompressed || importer.isReadable)
                throw new InvalidOperationException("Importación de icono MoE incorrecta: " + path);
        }
        return "Iconos MoE jugador/desarrollo preparados con capas Android separadas.";
    }

    // Every build receives explicit player or dev art, even if the saved project
    // settings still contain the historical developer icon. Always use finally.
    public static IDisposable UseForBuild(bool developer)
    {
        Prepare();
        var scope = new IconScope();
        try { scope.Apply(developer); return scope; }
        catch { scope.Dispose(); throw; }
    }

    sealed class IconScope : IDisposable
    {
        readonly Texture2D[] general = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
        readonly PlatformIcon[][] slots = Kinds.Select(k => PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, k)).ToArray();
        readonly Texture2D[][][] originals;
        bool disposed;

        internal IconScope()
        {
            originals = slots.Select(group => group.Select(slot => slot.GetTextures().ToArray()).ToArray()).ToArray();
        }

        internal void Apply(bool developer)
        {
            var legacy = AssetDatabase.LoadAssetAtPath<Texture2D>(developer ? DevLegacy : PlayerLegacy);
            var background = AssetDatabase.LoadAssetAtPath<Texture2D>(developer ? DevBackground : PlayerBackground);
            var foreground = AssetDatabase.LoadAssetAtPath<Texture2D>(developer ? DevForeground : PlayerForeground);
            PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { legacy }, IconKind.Any);
            for (int group = 0; group < Kinds.Length; group++)
            {
                foreach (var slot in slots[group])
                {
                    if (Kinds[group] == AndroidPlatformIconKind.Adaptive) slot.SetTextures(new[] { background, foreground });
                    else slot.SetTexture(legacy);
                }
                PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, Kinds[group], slots[group]);
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            var errors = new List<Exception>();
            for (int group = 0; group < Kinds.Length; group++)
            {
                try
                {
                    for (int slot = 0; slot < slots[group].Length; slot++) slots[group][slot].SetTextures(originals[group][slot]);
                    PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, Kinds[group], slots[group]);
                }
                catch (Exception error) { errors.Add(error); }
            }
            try { PlayerSettings.SetIcons(NamedBuildTarget.Unknown, general, IconKind.Any); }
            catch (Exception error) { errors.Add(error); }
            if (errors.Count != 0) throw new AggregateException("No se pudieron restaurar todos los iconos tras la build.", errors);
        }
    }
}
