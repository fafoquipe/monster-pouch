using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Local
{
    // Cosmetic preference for AMIGOS only. Never an entitlement, wallet or ability grant.
    [Serializable] public sealed class FriendlyCharacterSkinChoice
    {
        public string characterId, skinId;
    }
    public sealed class FriendlyCharacterSkinSnapshot
    {
        public const int Schema = 1;
        public const int MaxChoices = 5;
        readonly Dictionary<string, CharacterSkin> choices;
        FriendlyCharacterSkinSnapshot(Dictionary<string, CharacterSkin> values) { choices = values; }
        public static FriendlyCharacterSkinSnapshot Freeze(int schema, FriendlyCharacterSkinChoice[] values,
            string monster, IEnumerable<string> whelps)
        {
            // Absent fields from older friends builds mean base, never local equipment.
            if (schema != 0 && schema != Schema || values != null && values.Length > MaxChoices ||
                schema == 0 && values != null && values.Length != 0)
                throw new ArgumentException("invalid-friendly-skin-schema");
            var roster = new HashSet<string>(whelps ?? Array.Empty<string>(), StringComparer.Ordinal);
            roster.Add(monster);
            var result = new Dictionary<string, CharacterSkin>(StringComparer.Ordinal);
            foreach (var value in values ?? Array.Empty<FriendlyCharacterSkinChoice>())
            {
                if (value == null || value.characterId == null || value.characterId.Length > 64 ||
                    value.skinId == null || value.skinId.Length > 64 || !roster.Contains(value.characterId) ||
                    result.ContainsKey(value.characterId)) throw new ArgumentException("invalid-friendly-skin-choice");
                var skin = CharacterSkinCatalog.Find(value.skinId);
                if (skin == null || skin.CharacterId != value.characterId || !CharacterSkinSelection.KnownCharacter(value.characterId))
                    throw new ArgumentException("invalid-friendly-skin-choice");
                result.Add(value.characterId, skin);
            }
            return new FriendlyCharacterSkinSnapshot(result);
        }
        public static FriendlyCharacterSkinSnapshot Capture(CharacterSkinSelection selection, string monster, IEnumerable<string> whelps)
        {
            var entries = new[] { monster }.Concat(whelps ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal)
                .Select(id => selection?.Selected(id)).Where(skin => skin != null)
                .Select(skin => new FriendlyCharacterSkinChoice { characterId = skin.CharacterId, skinId = skin.Id }).ToArray();
            return Freeze(Schema, entries, monster, whelps);
        }
        public CharacterSkin ForCharacter(string id) => id != null && choices.TryGetValue(id, out var skin) ? skin : null;
        public static CharacterSkin ForBoardSide(FriendlyCharacterSkinSnapshot local, FriendlyCharacterSkinSnapshot remote,
            bool host, BoardSide side, string id)
        {
            if (side != BoardSide.Blue && side != BoardSide.Red) return null;
            return (side == (host ? BoardSide.Blue : BoardSide.Red) ? local : remote)?.ForCharacter(id);
        }
        public FriendlyCharacterSkinChoice[] ToWire() => choices.OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => new FriendlyCharacterSkinChoice { characterId = pair.Key, skinId = pair.Value.Id }).ToArray();
        public bool SameAppearance(FriendlyCharacterSkinSnapshot other) => other != null && choices.Count == other.choices.Count &&
            choices.All(pair => other.ForCharacter(pair.Key)?.Id == pair.Value.Id);
    }
}
