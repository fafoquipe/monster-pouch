using System;
using System.IO;
using System.Linq;
using MonsterPouch.Local;
using UnityEditor;
using UnityEngine;
public static class MonsterPouchSkillArtworkPreview
{
    [Serializable] public sealed class Row
    {public string character,slot,effect,ability,resource,sprite,asset;public bool illustrated;}
    [Serializable] public sealed class Report{public int characters,slots,illustrated;public Row[] entries;}
    public static Report Capture()
    {
        var entries=SkillArtworkSlots.EnumerateRoster().Select(binding=>{
            var sprite=SkillArtworkSlots.LoadIllustration(binding);
            return new Row{character=binding.CharacterId,slot=binding.Slot,effect=binding.EffectId,ability=binding.AbilityId,resource=binding.ResourcePath,
                illustrated=sprite!=null,sprite=sprite?.name,asset=sprite==null?null:AssetDatabase.GetAssetPath(sprite)};
        }).ToArray();
        return new Report{characters=entries.Select(e=>e.character).Distinct().Count(),slots=entries.Length,illustrated=entries.Count(e=>e.illustrated),entries=entries};
    }
    public static void ExportTo(string absolutePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(absolutePath)));
        File.WriteAllText(absolutePath,JsonUtility.ToJson(Capture(),true));
    }
    public static void Draw(string key)
    {
        var sprite=AbilityArtwork.Get(key);if(sprite==null)return;
        var rect=GUILayoutUtility.GetRect(76,76,GUILayout.ExpandWidth(false));
        var texture=sprite.texture;var uv=new Rect(sprite.rect.x/texture.width,sprite.rect.y/texture.height,sprite.rect.width/texture.width,sprite.rect.height/texture.height);
        GUI.DrawTextureWithTexCoords(rect,texture,uv,true);
    }
}
