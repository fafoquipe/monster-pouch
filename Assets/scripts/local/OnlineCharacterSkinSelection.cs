using System;
using System.Collections.Generic;
using System.Linq;
using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Local
{
    // A request is only a public preference. The server checks the owner's ledger.
    public sealed class OnlineCharacterSkinChoice
    {
        public string CharacterId { get; }
        public string SkinId { get; }
        public OnlineCharacterSkinChoice(string characterId, string skinId)
        {
            if (CharacterSkinCatalog.Find(skinId)?.CharacterId != characterId || characterId == null)
                throw new ArgumentException("invalid-character-skin-choice");
            CharacterId = characterId; SkinId = skinId;
        }
    }

    internal static class OnlineCharacterSkinChoices
    {
        internal static OnlineCharacterSkinChoice[] Freeze(IEnumerable<OnlineCharacterSkinChoice> values, IEnumerable<string> characters)
        {
            if (values == null) throw new ArgumentException("character-skin-choices-required");
            var list = values.Take(6).ToArray(); var allowed = new HashSet<string>(characters, StringComparer.Ordinal);
            if (list.Length > 5 || list.Any(e => e == null || !allowed.Contains(e.CharacterId) || CharacterSkinCatalog.Find(e.SkinId)?.CharacterId != e.CharacterId))
                throw new ArgumentException("invalid-character-skin-choices");
            for (int i = 1; i < list.Length; i++) if (string.CompareOrdinal(list[i - 1].CharacterId, list[i].CharacterId) >= 0)
                throw new ArgumentException("ordered-character-skin-choices-required");
            return list;
        }
        internal static OnlineCharacterSkinChoice[] Capture(string user, string monster, string[] whelps)
        {
            var selection = CharacterSkinRuntime.Selection;
            if (selection == null) return Array.Empty<OnlineCharacterSkinChoice>();
            bool sameOwner = selection.ProfileId == user;
#if UNITY_EDITOR || (DEVELOPMENT_BUILD && MONSTER_POUCH_ANDROID_DEVBUILD)
            // The isolated preview has a local preference namespace. Only send
            // skin IDs. The server still requires its own matching entitlements.
            sameOwner |= selection.IsCurrentDeveloperPreview;
#endif
            if (!sameOwner) return Array.Empty<OnlineCharacterSkinChoice>();
            return new[] { monster }.Concat(whelps ?? Array.Empty<string>()).Distinct(StringComparer.Ordinal).OrderBy(id => id, StringComparer.Ordinal)
                .Select(id => selection.Selected(id)).Where(s => s != null).Select(s => new OnlineCharacterSkinChoice(s.CharacterId, s.Id)).ToArray();
        }
        internal static bool Equal(IEnumerable<OnlineCharacterSkinChoice> a, IEnumerable<OnlineCharacterSkinChoice> b) =>
            a.Select(e => e.CharacterId + "/" + e.SkinId).SequenceEqual(b.Select(e => e.CharacterId + "/" + e.SkinId));
        internal static string Json(IEnumerable<OnlineCharacterSkinChoice> choices) => "[" + string.Join(",", choices.Select(e =>
            "{\"characterId\":" + OnlineAuthorityJson.Quote(e.CharacterId) + ",\"skinId\":" + OnlineAuthorityJson.Quote(e.SkinId) + "}")) + "]";
        internal static OnlineCharacterSkinChoice[] Parse(OnlineAuthorityJson n, IEnumerable<string> characters)
        {
            var list = n.Array(); OnlineCanonicalProfileWire.Require(list.Count <= 5);
            return Freeze(list.Select(e => { e.Keys("characterId,skinId"); return new OnlineCharacterSkinChoice(e.Get("characterId").String(), e.Get("skinId").String()); }), characters);
        }
    }

    // Constructed only from authenticated bootstrap material. No local preference,
    // account inventory, receipt or wallet participates in an opponent lookup.
    public sealed class OnlineVerifiedCharacterSkins
    {
        readonly IReadOnlyList<OnlineCharacterSkinChoice>[] seats;
        public string MatchId { get; }
        public string Epoch { get; }
        internal OnlineVerifiedCharacterSkins(string match, string epoch, OnlineCharacterSkinChoice[] blue, OnlineCharacterSkinChoice[] red)
        {
            MatchId = match; Epoch = epoch;
            seats = new[] { Array.AsReadOnly((OnlineCharacterSkinChoice[])blue.Clone()), Array.AsReadOnly((OnlineCharacterSkinChoice[])red.Clone()) };
        }
        public CharacterSkin ForSide(int side, string ownerCharacterId)
        {
            if (side < 0 || side > 1 || ownerCharacterId == null) return null;
            var choice = seats[side].FirstOrDefault(e => e.CharacterId == ownerCharacterId);
            return choice == null ? null : CharacterSkinCatalog.Find(choice.SkinId);
        }
        // Wire seat 0 is Blue, seat 1 is Red. BoardSide has Red=0, Blue=1.
        public CharacterSkin ForBoardSide(BoardSide side, string ownerCharacterId) =>
            ForSide(side == BoardSide.Blue ? 0 : side == BoardSide.Red ? 1 : -1, ownerCharacterId);
        internal static OnlineVerifiedCharacterSkins Parse(OnlineAuthorityJson root, string match, string epoch)
        {
            if (!root.Has("cosmetics")) return new OnlineVerifiedCharacterSkins(match, epoch, Array.Empty<OnlineCharacterSkinChoice>(), Array.Empty<OnlineCharacterSkinChoice>());
            var value = root.Get("cosmetics"); value.Keys("schema,seats"); OnlineCanonicalProfileWire.Require(value.Get("schema").Integer() == 1);
            var seats = value.Get("seats").Array(); OnlineCanonicalProfileWire.Require(seats.Count == 2);
            var loadouts = root.Get("preparation").Get("loadouts").Array();
            OnlineCharacterSkinChoice[] Load(int side)
            {
                seats[side].Keys("skins"); var l = loadouts[side];
                return OnlineCharacterSkinChoices.Parse(seats[side].Get("skins"), new[] { l.Get("monsterId").String() }.Concat(l.Get("whelpIds").Array().Select(e => e.String())));
            }
            return new OnlineVerifiedCharacterSkins(match, epoch, Load(0), Load(1));
        }
    }
}
