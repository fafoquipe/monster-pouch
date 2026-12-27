using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Local
{
    public sealed partial class OnlineRoom
    {
        FriendlyCharacterSkinSnapshot friendlyLocalSkins, friendlyOpponentSkins;
        bool UsesFriendlySkins => Mode == OnlineRoomMode.CasualBeta && !AutomaticDuel && authority == null;
        void CaptureFriendlySkins()
        {
            friendlyOpponentSkins = null;
            friendlyLocalSkins = UsesFriendlySkins ? FriendlyCharacterSkinSnapshot.Capture(CharacterSkinRuntime.Selection, monster, whelps) : null;
        }
        FriendlyCharacterSkinChoice[] FriendlySkinWire() => UsesFriendlySkins ? friendlyLocalSkins?.ToWire() : null;
        int FriendlySkinSchema => UsesFriendlySkins ? FriendlyCharacterSkinSnapshot.Schema : 0;
        void ValidateFriendlySkins(Packet packet)
        {
            if (UsesFriendlySkins) FriendlyCharacterSkinSnapshot.Freeze(packet.skinSchema, packet.characterSkins, packet.monster, packet.whelps);
        }
        void AcceptFriendlySkins(Packet packet)
        {
            friendlyOpponentSkins = UsesFriendlySkins ? FriendlyCharacterSkinSnapshot.Freeze(packet.skinSchema, packet.characterSkins, packet.monster, packet.whelps) : null;
        }
        bool SameFriendlySkins(Packet first, Packet second) => !UsesFriendlySkins ||
            FriendlyCharacterSkinSnapshot.Freeze(first.skinSchema, first.characterSkins, first.monster, first.whelps)
                .SameAppearance(FriendlyCharacterSkinSnapshot.Freeze(second.skinSchema, second.characterSkins, second.monster, second.whelps));
        void ClearFriendlySkins() { friendlyLocalSkins = friendlyOpponentSkins = null; }
        // Canonical Duelo always uses only the existing validated server snapshot.
        // Missing preference is deliberate base, with no local fallback.
        public CharacterSkin PresentationCharacterSkin(BoardSide side, string characterId)
        {
            if (!UsesFriendlySkins) return VerifiedCharacterSkin(side, characterId);
            return FriendlyCharacterSkinSnapshot.ForBoardSide(friendlyLocalSkins, friendlyOpponentSkins, IsHost, side, characterId);
        }
        public CharacterSkin FriendlyLobbySkin(bool local, string characterId) => UsesFriendlySkins ?
            (local ? friendlyLocalSkins : friendlyOpponentSkins)?.ForCharacter(characterId) : null;
    }
}
