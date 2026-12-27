using System;
using System.Collections.Generic;

namespace MonsterPouch.Local
{
    // Presentation metadata only. GuestCharacterSkins owns purchase eligibility and the ledger.
    public sealed class CharacterSkin
    {
        public string Id { get; }
        public string CharacterId { get; }
        public string NameEs { get; }
        public string NameEn { get; }
        public string Entitlement => "skin:" + Id;
        public string ResourceRoot => "MonsterPouch/CharacterSkins/" + Id + "/";
        public bool RequiresFinalTrophyMilestone { get; }
        public long DisplaySaturnkensPrice => MonsterPouch.Gameplay.Profiles.GuestCharacterSkins.TryGet(Entitlement,out var definition)?definition.Price:0;
        internal CharacterSkin(string id, string character, string es, string en, bool finalTrophy = false)
        { Id=id; CharacterId=character; NameEs=es; NameEn=en; RequiresFinalTrophyMilestone=finalTrophy; }
        public string Name(bool spanish) => spanish ? NameEs : NameEn;
    }

    public static class CharacterSkinCatalog
    {
        static readonly CharacterSkin[] entries = {
            new CharacterSkin("pombu-dragon", "popow", "Pombu Dragón", "Pombu Dragon", true),
            new CharacterSkin("bugrum-santa-claus", "bugaloo", "Bugrum Santa Claus", "Bugrum Santa Claus"),
            new CharacterSkin("floru-christmas-tree", "flo", "Floru Árbol de Navidad", "Floru Christmas Tree"),
            new CharacterSkin("brol-decorated", "arboreo", "Brol decorado", "Decorated Brol"),
            new CharacterSkin("wudo-nutcracker", "kayon", "Wudo Cascanueces", "Wudo Nutcracker")
        };
        public static IReadOnlyList<CharacterSkin> All { get; } = Array.AsReadOnly(entries);
        public static CharacterSkin Find(string id)
        {
            foreach(var entry in entries) if(string.Equals(entry.Id,id,StringComparison.Ordinal)) return entry;
            return null;
        }
        public static CharacterSkin ForCharacter(string id)
        {
            foreach(var entry in entries) if(string.Equals(entry.CharacterId,id,StringComparison.Ordinal)) return entry;
            return null;
        }
    }
}
