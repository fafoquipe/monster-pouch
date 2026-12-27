using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Local
{
    // A cosmetic preference only. Never writes character ownership or unlock receipts.
    public static class LobbyAvatarSelection
    {
        public static string PreferenceKey(string profileId)=>"monster-pouch.avatar.v1."+(profileId??"unavailable");
        public const string DefaultId="profile-neutral";
        // Peers can supply only a catalogue key, never a path, a texture or local entitlements.
        internal static string PublicIcon(string value)=>
            value!=null && value.Length<=48 && EconomyCharacterCatalog.FactionOf(value)!=null ? value : DefaultId;
        public static bool IsUnlocked(LocalGuestProfile profile,UnitDefinition character)
        {
            if(profile==null||profile.CollectionMode!=GuestCollectionMode.StarterInventory||
                character==null||!profile.OwnsCharacter(character.Id)||character.Tricks==null||character.Tricks.Length!=3)return false;
            var ids=character.Tricks.Select(trick=>trick?.Id).ToArray();
            return ids.All(id=>!string.IsNullOrWhiteSpace(id))&&ids.Distinct(StringComparer.Ordinal).Count()==3&&
                ids.All(id=>profile.OwnsAbility(character.Id,id));
        }
        public static string[] Available(LocalGuestProfile profile,IEnumerable<UnitDefinition> catalogue)
        {
            return (catalogue??Array.Empty<UnitDefinition>()).Where(character=>IsUnlocked(profile,character))
                .Select(character=>character.Id).Distinct(StringComparer.Ordinal).ToArray();
        }
        public static string Resolve(string saved,string featured,IEnumerable<string> available)
        {
            var ids=(available??Array.Empty<string>()).ToArray();
            if(saved==DefaultId||ids.Contains(saved,StringComparer.Ordinal))return saved;
            // Never silently equip a character: the neutral icon is always free.
            return DefaultId;
        }
    }
}
