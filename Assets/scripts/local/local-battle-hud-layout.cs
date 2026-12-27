using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        RectTransform battlePauseRect;

        void LayoutBattlePause(Rect safe)
        {
            // Keep the original Page sibling order above round-result hit surfaces.
            // Follow the actual safe top rather than the centred 960-unit portrait.
            if(battlePauseRect!=null)
                SetRect(battlePauseRect,new Rect(safe.center.x-17,safe.y+3,68,68));
        }

        string PublicRivalHeroId=>Match.IsOnline?online?.OpponentMonster:Match.Bot?.Monster?.Definition?.Id;
        string cachedPublicRivalHero;
        bool publicRivalUsesEronya;
        bool PublicRivalUsesEronya
        {
            get
            {
                string id=PublicRivalHeroId;
                if(cachedPublicRivalHero!=id)
                {
                    cachedPublicRivalHero=id;
                    publicRivalUsesEronya=CharacterUiArtwork.GetCharacter(id)?.CreateRuntimeDefinition().Ruleset==MonsterPouch.Gameplay.Match.CombatRuleset.Eronya;
                }
                return publicRivalUsesEronya;
            }
        }
        // All corners are measured in physical safe-area pixels then converted into the
        // page's logical coordinates. Neither the camera nor the fixed board is changed.
        void LayoutBattleSafeHud()
        {
            if(battleSafeHud==null||page==null)return;
            Rect safe=BattleSafePageRect();
            float left=safe.x,top=safe.y,width=safe.width,height=safe.height;
            LayoutBattleTray(safe);
            const float inset=12;
            SetRect(battleSafeHud,new Rect(left+inset,top+inset,Mathf.Max(1,width-2*inset),Mathf.Max(1,height-2*inset)));
            float w=battleSafeHud.rect.width,h=battleSafeHud.rect.height;
            bool prep=Match.Phase==MonsterPouch.Gameplay.Match.MatchPhase.Preparation;
            // Compact screens have only 58 units above the existing corner ornaments.
            // Adapt the HUD alone; tall phones retain the .8/1 preparation/combat scale.
            bool compact=height<1080;
            float identityScale=compact?.72f:(prep?.8f:1f);
            float headerOffset=compact?2-inset:0;
            enemyRoundHud.localScale=playerRoundHud.localScale=Vector3.one*identityScale;
            SetRect(enemyRoundHud,new Rect(0,headerOffset,BattleIdentityWidth,BattleIdentityHeight));
            SetRect(playerRoundHud,new Rect(0,Mathf.Max(80,h-BattleIdentityHeight*identityScale),BattleIdentityWidth,BattleIdentityHeight));
            playerRoundHud.gameObject.SetActive(true);
            // Stack the round directly over the clock, within the existing header.
            // The compact frame and board retain their current position and scale.
            roundClockRect.localScale=Vector3.one*(compact?.8f:1f);
            roundLabel.fontSize=compact?18:21;roundLabel.verticalOverflow=UnityEngine.VerticalWrapMode.Overflow;
            SetRect(roundLabelRect,compact?new Rect(w-98.4f,headerOffset,98.4f,19):new Rect(w-123,0,123,28));
            SetRect(roundClockRect,compact?new Rect(w-98.4f,headerOffset+19,123,44):new Rect(w-123,30,123,44));
            if(eronyaTokenLabel!=null)SetRect(eronyaTokenLabel.rectTransform,
                compact?new Rect(w-202.4f,headerOffset+28,100,20):new Rect(w-178,78,178,20));
            LayoutBattlePause(safe);
        }

        void RefreshBattleIdentityPortraits()
        {
            string local=battleProfileAvatarId;
            // The handshake publishes the rival's chosen hero. Never inspect their
            // live preparation pouch or deployed units to populate the identity HUD.
            // No remote avatar preference is published: use the publicly announced hero.
            string rival=PublicRivalHeroId;
            if(HasBetaRival)rival=BetaRival.Avatar;
            SetBattleHeroPortrait(playerHeroPortrait,local,Match.LocalSide);
            SetBattleHeroPortrait(enemyHeroPortrait,rival,Match.RivalSide);
        }

        void SetBattleHeroPortrait(PlayerAvatarGraphic image,string id,MonsterPouch.Gameplay.Board.BoardSide side)
        {
            if(image==null)return;
            string display=string.IsNullOrEmpty(id)?LobbyAvatarSelection.DefaultId:id;
            var skin=BattleCharacterSkin(side,display);
            if((image.CharacterId!=display||image.AppearanceSkinId!=skin?.Id)&&!image.ConfigureCharacterAppearance(display,skin))
                image.Configure(LobbyAvatarSelection.DefaultId);
        }
    }
}
