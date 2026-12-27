using System;
using UnityEditor;
using UnityEngine;

public sealed class CharacterMotionImporter : AssetPostprocessor
{
    const string Root = "Assets/resources/MonsterPouch/CharacterMotion";

    static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
        string[] movedAssets, string[] movedFromAssetPaths)
    {
        // Invalidate before any nested SaveAndReimport callback can observe the old caches.
        if(AffectsPresentationCaches(importedAssets)||AffectsPresentationCaches(deletedAssets)||
            AffectsPresentationCaches(movedAssets)||AffectsPresentationCaches(movedFromAssetPaths))InvalidateCaches();
        foreach (var asset in importedAssets ?? Array.Empty<string>()) ConfigureIfNeeded(asset);
        foreach (var asset in movedAssets ?? Array.Empty<string>()) ConfigureIfNeeded(asset);
    }

    // Include directory moves/deletes and both atlas destinations used by the artistic batches.
    public static bool AffectsPresentationCaches(string[] paths)
    {
        if(paths==null)return false;
        foreach(var value in paths)
        {
            if(string.IsNullOrEmpty(value))continue;
            string path=value.Replace('\\','/').TrimEnd('/');
            foreach(var root in new[]{Root,"Assets/art/units"})
                if(path.Equals(root,StringComparison.OrdinalIgnoreCase)||path.StartsWith(root+"/",StringComparison.OrdinalIgnoreCase))return true;
        }
        return false;
    }
    static void InvalidateCaches()
    {
        MonsterPouch.Gameplay.Presentation.CharacterMotionCatalog.Clear();
        MonsterPouch.Gameplay.Presentation.UnitVisibleGeometry.Clear();
    }

    [MenuItem("Monster Pouch/Art/Reimport illustrated character motions")]
    public static void ReimportAll()
    {
        InvalidateCaches();
        if (!AssetDatabase.IsValidFolder(Root)) return;
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root }))
            ConfigureIfNeeded(AssetDatabase.GUIDToAssetPath(guid));
    }

    static void ConfigureIfNeeded(string path)
    {
        if (!path.StartsWith(Root + "/", StringComparison.OrdinalIgnoreCase) ||
            !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return;
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        // Authored atlases carry their own sprite IDs, pivots, compression and clips.
        if (importer == null || importer.spriteImportMode == SpriteImportMode.Multiple) return;
        string pose = System.IO.Path.GetFileNameWithoutExtension(path);
        if (Array.IndexOf(MonsterPouch.Gameplay.Presentation.CharacterMotionCatalog.PoseNames, pose) < 0) return;
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        var pivot = new Vector2(.5f, .1f);
        if (importer.textureType == TextureImporterType.Sprite &&
            importer.spriteImportMode == SpriteImportMode.Single && importer.spritePixelsPerUnit == 100 &&
            importer.alphaIsTransparency && !importer.mipmapEnabled && importer.filterMode == FilterMode.Bilinear &&
            importer.textureCompression == TextureImporterCompression.Uncompressed &&
            settings.spriteAlignment == (int)SpriteAlignment.Custom &&
            settings.spritePivot == pivot && settings.spriteMeshType == SpriteMeshType.FullRect) return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.Custom;
        settings.spritePivot = pivot;
        settings.spriteMeshType = SpriteMeshType.FullRect;
        importer.SetTextureSettings(settings);
        importer.SaveAndReimport();
    }
}
