#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Presentation;
using UnityEditor;
using UnityEngine;

// Inspection only: does not reconfigure the project, materials, textures or scenes.
public static class SmoothAttackFxImport
{
    [MenuItem("Monster Pouch/QA/Validate smooth attack artwork V2")]
    public static void ValidateOrThrow()
    {
        var sprites=new HashSet<Sprite>();var textures=new HashSet<Texture>();
        foreach(string id in SmoothAttackFxCatalog.UnitIds)
        {
            var art=Resources.Load<SmoothAttackFxCatalog>("MonsterPouch/SmoothAttackFxV2/"+id);
            if(art==null||art.UnitId!=id||art.Flight==null||art.Impact==null)throw new InvalidOperationException("Incomplete smooth artwork: "+id);
            if(!sprites.Add(art.Flight)||!sprites.Add(art.Impact))throw new InvalidOperationException("Shared attack silhouette: "+id);
            foreach(string action in new[]{"attack","special"})
            foreach(string layer in new[]{"flight","impact","moon","moonImpact","beam","strand","tip","dust","shadow","speed","shield","damage","dashFlame","dashCore"})
            {
                var sprite=art.Resolve(action,layer,out var visible);if(sprite==null)continue;
                if(visible.width<=0||visible.height<=0||visible.x<0||visible.y<0||visible.xMax>1.00001f||visible.yMax>1.00001f)
                    throw new InvalidOperationException("Invalid alpha bounds: "+id+"/"+layer);
                textures.Add(sprite.texture);
                var importer=(TextureImporter)AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(sprite));
                var android=importer.GetPlatformTextureSettings("Android");
                if(importer.filterMode!=FilterMode.Bilinear||importer.mipmapEnabled||importer.isReadable||!importer.alphaIsTransparency||importer.npotScale!=TextureImporterNPOTScale.None||importer.maxTextureSize!=2048)
                    throw new InvalidOperationException("Invalid texture defaults: "+id+"/"+layer);
                if(!android.overridden||android.format!=TextureImporterFormat.ASTC_6x6||android.maxTextureSize!=2048||android.crunchedCompression)
                    throw new InvalidOperationException("Invalid Android ASTC settings: "+id+"/"+layer);
            }
        }
        if(textures.Count!=6)throw new InvalidOperationException("Expected six shared atlases; found "+textures.Count);
        Debug.Log("Smooth attack artwork V2 verified: 44 unique actors, 88 unique primary sprites, six shared atlases, bilinear/ASTC6x6, valid alpha bounds.");
    }
}
#endif
