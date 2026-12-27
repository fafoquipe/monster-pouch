using MonsterPouch.Gameplay.Board;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        void RoomPlayerFigure(Transform parent, string id, Rect rect, bool local)
        {
            var source = CharacterUiArtwork.GetCharacter(id)?.Visuals ?? art?.Get(id);
            if (source == null) return;
            var frozen = CharacterSkinArtwork.ResolveMenu(source, online?.FriendlyLobbySkin(local, id));
            Figure(parent, id, rect, false, frozen: frozen);
        }
        CharacterSkin BattleCharacterSkin(BoardSide side, string id) => Match != null && (Match.IsOnline || Match.OnlineAdmissionPrepared)
            ? online?.PresentationCharacterSkin(side, id)
            : Match != null && side == Match.LocalSide ? CharacterSkinRuntime.Selection?.Selected(id) : null;
        void BattleSideFigure(Transform parent, BoardSide side, string id, Rect rect)
        {
            var source = CharacterUiArtwork.GetCharacter(id)?.Visuals ?? art?.Get(id);
            if (source == null) return;
            Figure(parent, id, rect, false, frozen: CharacterSkinArtwork.ResolveMenu(source, BattleCharacterSkin(side, id)));
        }
    }
}
