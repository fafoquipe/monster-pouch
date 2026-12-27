using System;
using System.Collections.Generic;
using UnityEngine;

namespace MonsterPouch.Local
{
    [Serializable] public sealed class UiSpriteReference { public string Key; public Sprite Sprite; [HideInInspector] public Sprite ImportedDefault; }
    // Explicit asset references also support faction artwork outside Resources.
    public sealed class UiSpriteReferences : ScriptableObject
    {
        public UiSpriteReference[] Entries;
        static UiSpriteReferences instance;
        static readonly Dictionary<string,Sprite> Cache = new Dictionary<string,Sprite>(StringComparer.Ordinal);
        static readonly Dictionary<string,Sprite> ImportedDefaults = new Dictionary<string,Sprite>(StringComparer.Ordinal);
        static bool loaded;
        static void Load()
        {
            if (!loaded)
            {
                loaded = true; instance = Resources.Load<UiSpriteReferences>("MonsterPouch/UI/sprite-references");
                if (instance != null && instance.Entries != null) foreach (var entry in instance.Entries)
                    if (entry != null && !string.IsNullOrEmpty(entry.Key))
                    {
                        if(entry.Sprite!=null)Cache[entry.Key]=entry.Sprite;
                        if(entry.ImportedDefault!=null)ImportedDefaults[entry.Key]=entry.ImportedDefault;
                    }
            }
        }
        public static Sprite Get(string key)=>GetExplicitOverride(key)??SkillArtworkSlots.Get(key)??GetLegacy(key);
        public static Sprite GetExplicitOverride(string key)
        {
            var sprite=GetLegacy(key);if(sprite==null)return null;
            if(!SkillArtworkSlots.TryBinding(key,out var binding))return sprite;
            var original=GetImportedDefault(key)??GetImportedDefault(binding.AbilityId)??GetImportedDefault(binding.EffectId)??AbilityArtwork.GetCatalog(key)??AbilityArtwork.GetCatalog(binding.EffectId);
            return SkillArtworkSlots.SameArtwork(sprite,original)?null:sprite;
        }
        internal static Sprite GetImportedDefault(string key)
        {Load();return key!=null&&ImportedDefaults.TryGetValue(key,out var sprite)?sprite:null;}
        internal static Sprite GetLegacy(string key)
        {
            Load();return key != null && Cache.TryGetValue(key,out var sprite) ? sprite : null;
        }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetCache() { loaded = false; instance = null; Cache.Clear(); ImportedDefaults.Clear(); }
    }
}
