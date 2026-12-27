using System;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    // Implement from a validated canonical snapshot or an approved local purchase receipt.
    // PlayerPrefs never confers ownership. A missing provider leaves all paid skins locked.
    public interface ICharacterSkinOwnership
    {
        string ProfileId { get; }
        bool OwnsCharacter(string characterId);
        bool OwnsEntitlement(string entitlement);
    }
    public interface ICharacterSkinPreferences
    {
        string Read(string key);
        void Write(string key,string value);
    }
    public sealed class CharacterSkinPlayerPreferences : ICharacterSkinPreferences
    {
        public string Read(string key)=>PlayerPrefs.GetString(key, "");
        public void Write(string key,string value){PlayerPrefs.SetString(key,value);PlayerPrefs.Save();}
    }
    public sealed class CharacterSkinSelection
    {
        readonly ICharacterSkinOwnership ownership;
        readonly ICharacterSkinPreferences preferences;
        public string ProfileId=>ownership?.ProfileId;
#if UNITY_EDITOR || (DEVELOPMENT_BUILD && MONSTER_POUCH_ANDROID_DEVBUILD)
        internal bool IsCurrentDeveloperPreview=>ownership is DevelopmentCharacterSkinOwnership preview&&preview.IsCurrent;
#endif
        public CharacterSkinSelection(ICharacterSkinOwnership owner,ICharacterSkinPreferences preferences=null)
        {ownership=owner;this.preferences=preferences??new CharacterSkinPlayerPreferences();}
        public static bool KnownCharacter(string id)=>EconomyCharacterCatalog.FactionOf(id)!=null;
        static bool ValidProfile(string id)=>!string.IsNullOrWhiteSpace(id)&&id.Length<=160;
        public static string PreferenceKey(string profileId,string characterId)
        {
            if(!ValidProfile(profileId)||!KnownCharacter(characterId))
                throw new ArgumentException("Known character and profile are required.");
            using(var hash=SHA256.Create())
            {
                var bytes=hash.ComputeHash(Encoding.UTF8.GetBytes(profileId));var encoded=new StringBuilder(64);
                foreach(byte b in bytes)encoded.Append(b.ToString("x2"));
                return "monster-pouch.character-skin.v1."+encoded+"."+characterId;
            }
        }
        public bool CanUse(CharacterSkin skin)=>skin!=null&&ValidProfile(ProfileId)&&
            ownership.OwnsCharacter(skin.CharacterId)&&ownership.OwnsEntitlement(skin.Entitlement);
        public CharacterSkin Selected(string characterId)
        {
            if(!ValidProfile(ProfileId)||CharacterSkinCatalog.ForCharacter(characterId)==null)return null;
            var entry=CharacterSkinCatalog.Find(preferences.Read(PreferenceKey(ProfileId,characterId)));
            return entry?.CharacterId==characterId&&CanUse(entry)?entry:null;
        }
        // Empty skinId restores the base appearance. Selecting never buys or awards anything.
        public bool TrySelect(string characterId,string skinId)
        {
            if(!ValidProfile(ProfileId)||!KnownCharacter(characterId)||!ownership.OwnsCharacter(characterId))return false;
            // A roster character without variants already uses its base; do not create an empty preference.
            if(CharacterSkinCatalog.ForCharacter(characterId)==null)return string.IsNullOrEmpty(skinId);
            if(!string.IsNullOrEmpty(skinId))
            {
                var entry=CharacterSkinCatalog.Find(skinId);
                if(entry?.CharacterId!=characterId||!CanUse(entry))return false;
            }
            string key=PreferenceKey(ProfileId,characterId),value=skinId??"";
            if((preferences.Read(key)??"")!=value)preferences.Write(key,value);return true;
        }
    }
    // Bound by the account/profile owner, cleared on sign-out and before switching accounts.
    public static class CharacterSkinRuntime
    {
        public static CharacterSkinSelection Selection { get; private set; }
        public static event Action Changed;
        public static void Bind(ICharacterSkinOwnership owner,ICharacterSkinPreferences preferences=null)
        {Selection=owner==null?null:new CharacterSkinSelection(owner,preferences);Changed?.Invoke();}
        public static void Clear(){Selection=null;Changed?.Invoke();}
        public static bool Select(string characterId,string skinId)
        {if(Selection?.TrySelect(characterId,skinId)!=true)return false;Changed?.Invoke();return true;}
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset(){Selection=null;Changed=null;}
    }
}
