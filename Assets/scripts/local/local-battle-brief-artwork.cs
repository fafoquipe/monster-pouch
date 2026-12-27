using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        Sprite battleBankArtwork, battleClosedArtwork;
        float BattleBriefBodyAspect => briefBodySprite != null ? briefBodySprite.rect.height / briefBodySprite.rect.width : .177f;
        float BattleBriefLidAspect => briefLidSprite != null ? briefLidSprite.rect.height / briefLidSprite.rect.width : .148f;
        Sprite BattleBankSprite => battleBankArtwork;
        Sprite BattleClosedBriefArt => battleClosedArtwork != null ? battleClosedArtwork : ClosedBriefArt;
        float BattleClosedBriefAspect => BattleClosedBriefArt != null ? BattleClosedBriefArt.rect.height / BattleClosedBriefArt.rect.width : .247f;

        void InitializeBattleBriefArtwork()
        {
            const string root = "MonsterPouch/UI/BattleBrief/";
            var open = Resources.Load<Texture2D>(root + "brief-toy-dark-open-v1");
            if (open != null)
            {
                // Non-destructive slices of the authored open case. Pixel coordinates
                // are from the 2172x724 source; normalized sampling also supports the
                // smaller Android import. Both parts share the same physical hinge.
                if (briefDisplay != null) Destroy(briefDisplay);
                if (briefBodySprite != null) Destroy(briefBodySprite);
                if (briefLidSprite != null) Destroy(briefLidSprite);
                briefDisplay = BattleArtworkSlice(open, 2172, 724, new Rect(36, 23, 2100, 681), "Toy brief complete");
                briefLidSprite = BattleArtworkSlice(open, 2172, 724, new Rect(36, 23, 2100, 310), "Toy brief lid");
                briefBodySprite = BattleArtworkSlice(open, 2172, 724, new Rect(36, 333, 2100, 371), "Toy brief body");
            }
            var bank = Resources.Load<Texture2D>(root + "brief-toy-dark-bank-v1");
            if (bank != null)
                battleBankArtwork = BattleArtworkSlice(bank, 2079, 756, new Rect(17, 230, 2045, 288), "Toy bank insert");
            var closed = Resources.Load<Texture2D>(root + "brief-toy-dark-closed-v1");
            if (closed != null)
                battleClosedArtwork = BattleArtworkSlice(closed, 2172, 724, new Rect(32, 156, 2108, 520), "Toy brief closed");
        }

        static Sprite BattleArtworkSlice(Texture2D texture, float sourceWidth, float sourceHeight, Rect topLeft, string name)
        {
            var rect = new Rect(topLeft.x * texture.width / sourceWidth,
                (sourceHeight - topLeft.yMax) * texture.height / sourceHeight,
                topLeft.width * texture.width / sourceWidth, topLeft.height * texture.height / sourceHeight);
            var sprite = Sprite.Create(texture, rect, Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
            sprite.name = name;
            return sprite;
        }

        void ReleaseBattleBriefArtwork()
        {
            if (battleBankArtwork != null) Destroy(battleBankArtwork);
            if (battleClosedArtwork != null) Destroy(battleClosedArtwork);
        }
    }
}
