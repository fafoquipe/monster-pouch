using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        public const float RoundStampContactProgress = .42f;
        RectTransform roundTransitionRoot, roundTransitionPanel, roundEnemyCard, roundLocalCard;
        CanvasGroup roundCardsGroup, roundActionsGroup, roundSparkGroup;
        RectTransform roundTimeoutBanner;
        CanvasGroup roundTimeoutGroup;
        Image roundDimImage;
        RoundFlagIcon roundStampFlag;
        RectTransform roundSparkOrigin;
        readonly List<RectTransform> roundSparks = new List<RectTransform>();
        readonly List<RectTransform> victoryConfetti = new List<RectTransform>();
        CanvasGroup victoryConfettiGroup;
        Text roundResultTitle;
        float victoryConfettiRestartAt = -1;
        bool finalResultConfettiAllowed;
        float roundStampProgress;
        string soundedFlagSession;
        int soundedFlagRound;

        public float RoundTransitionAlpha => roundCardsGroup != null ? roundCardsGroup.alpha : 0;
        public float RoundStampProgress => roundStampProgress;
        public bool RoundFinalActionsVisible => roundActionsGroup != null && roundActionsGroup.interactable;

        int VisibleRoundWins(BoardSide side)
        {
            int wins = side == Match.LocalSide ? Match.PlayerWins : Match.BotWins;
            bool result = Match.Phase == MatchPhase.RoundResult || Match.Phase == MatchPhase.MatchResult;
            RoundPresentationSettings settings = RoundHudSettings;
            float contact = Match.RoundStampStartTime + settings.StampDuration * RoundStampContactProgress;
            if (result && Match.LastRoundWinner == side && Match.RoundResultElapsed < contact) wins--;
            return Mathf.Max(0, wins);
        }

        // RenderPage calls this when it clears the old page. No local timer or coroutine
        // survives a rebuild: the entire pose is derived from the controller's clock.
        void ResetRoundTransitionReferences()
        {
            roundTransitionRoot = roundTransitionPanel = roundEnemyCard = roundLocalCard = null;
            finalMatchRewardRoot = null; finalMatchRewardGroup = null;
            roundResultTitle = null; victoryConfettiRestartAt = -1; finalResultConfettiAllowed = false;
            roundCardsGroup = roundActionsGroup = roundSparkGroup = null;
            roundDimImage = null;
            SetRoundMarginShade(Color.clear);
            roundStampFlag = null;
            roundSparkOrigin = null;
            roundSparks.Clear();
            victoryConfetti.Clear();
            victoryConfettiGroup = null;
            roundStampProgress = 0;
            roundTimeoutBanner = null; roundTimeoutGroup = null;
            ResetRoundHealth();
        }

        void RenderRoundTransition()
        {
            if (roundTransitionRoot != null)
            {
                roundTransitionRoot.gameObject.SetActive(false);
                Destroy(roundTransitionRoot.gameObject);
            }
            ResetRoundTransitionReferences();
            if (!Match.Paused && !BattleMenuOpen) CloseModal();
            CancelBoardPointer();
            EndDragPreview();

            // The clear hit surface blocks the battle even during the opening delay.
            roundTransitionRoot = HitArea(page, "Round transition", new Rect(0, 0, 540, 960));
            // Keep cards in portrait coordinates while the dimmer and touch
            // shield cover the complete physical screen, including tall phones.
            roundDimImage = HitArea(roundTransitionRoot, "Full screen round shade", new Rect(0,0,540,960)).GetComponent<Image>();
            RenderRoundTimeout();
            RenderRoundHealth();
            roundTransitionPanel = Panel(roundTransitionRoot, "Round cards", new Rect(28, 305, 484, 310), Color.clear, false);
            roundCardsGroup = roundTransitionPanel.gameObject.AddComponent<CanvasGroup>();
            roundCardsGroup.interactable = false;
            roundCardsGroup.blocksRaycasts = false;

            bool final = Match.Phase == MatchPhase.MatchResult;
            bool playerWon = final ? Match.PlayerWins >= Match.WinsToWin : Match.LastRoundWinner == Match.LocalSide;
            // Completed rounds are already represented by the two result cards.
            // Keep headings only for the final outcome or an annulled round.
            if (final || !Match.LastRoundWinner.HasValue)
            {
                string title = final
                    ? (playerWon ? (GameText.Spanish ? "VICTORIA" : "VICTORY") : (GameText.Spanish ? "DERROTA" : "DEFEAT"))
                    : (GameText.Spanish ? "RONDA ANULADA" : "ROUND DRAW");
                if(final && online!=null && online.AwaitingResultDismissal &&
                    TryDescribeAuthoritativeResult(online.LastServerResult,online.LastServerLocalSeat,out var confirmedTitle,out _))
                    title=confirmedTitle;
                var ribbon=Resources.Load<Sprite>("MonsterPouch/UI/Lobby/RoundBoard");
                Image(roundTransitionPanel,ribbon,new Rect(74,-72,336,112));
                roundResultTitle=Label(roundTransitionPanel,title,new Rect(128,-40,228,58),38,
                    final && playerWon ? LobbyGold : LobbyPaper,FontStyle.Bold);
                FitLobbyAmount(roundResultTitle,38,19);
            }

            roundEnemyCard=RenderRoundCard(roundTransitionPanel,Match.RivalSide,RivalDisplayName,Match.BotWins,48);
            roundLocalCard=RenderRoundCard(roundTransitionPanel,Match.LocalSide,LocalDisplayName,Match.PlayerWins,176);

            if (final)
            {
                if(online!=null&&online.AwaitingResultDismissal&&
                    MatchRewardSummary.FromAuthoritative(online.LastServerResult,online.LastServerLocalSeat)!=null)
                    playerWon=online.LastServerResult.awards[0].outcome=="victory";
                finalResultConfettiAllowed=playerWon;
                if (playerWon) CreateVictoryConfetti();
                RenderFinalMatchRewards();
                var actions = Panel(roundTransitionRoot, "Match actions", new Rect(52, 814, 436, 76), Color.clear, false);
                roundActionsGroup = actions.gameObject.AddComponent<CanvasGroup>();
                var back = LobbyButton(actions, "Match return", new Rect(64, 0, 308, 76), () =>
                {
                    if(WaitingForAuthoritativeResult)return;
                    if(online!=null&&online.AwaitingResultDismissal)
                    {SelectedId=null;CloseModal();online.DismissServerResult();return;}
                    SelectedId = null; CloseModal(); Match.Menu();
                }, true);
                Label(back, GameText.Spanish ? "VOLVER" : "BACK", new Rect(12, 10, 284, 52), 27, LobbyInk, FontStyle.Bold);
            }
            UpdateRoundTransition();
        }

        void FitRoundScreenShade()
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(roundTransitionRoot,Vector2.zero,null,out var bottom);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(roundTransitionRoot,new Vector2(Screen.width,Screen.height),null,out var top);
            var shade=roundDimImage.rectTransform;
            shade.anchorMin=shade.anchorMax=shade.pivot=Vector2.zero;
            shade.anchoredPosition=bottom-roundTransitionRoot.rect.min;
            shade.sizeDelta=top-bottom;
        }
        void SetRoundMarginShade(Color tint)
        {
            // Tablet margins render above the map iris; tint their existing blue
            // instead of raising the result over transitions or loading screens.
            Color composite=Color.Lerp((Color)ArenaMarginBlue,new Color(tint.r,tint.g,tint.b,1),tint.a);
            if(leftMargin!=null)leftMargin.GetComponent<Image>().color=composite;
            if(rightMargin!=null)rightMargin.GetComponent<Image>().color=composite;
        }

        // Use the profile chosen for this match. A player with no portrait keeps
        // the neutral lobby icon even when a hero or an equipped skin is available.
        string RoundCardProfile(BoardSide side)
        {
            if(side==Match.LocalSide) return battleProfileAvatarId ?? SelectedProfileAvatar;
            if(HasBetaRival)return BetaRival.Avatar;
            if(Match.IsOnline || Match.OnlineAdmissionPrepared)
                return online?.OpponentProfileAvatar ?? LobbyAvatarSelection.DefaultId;
            // The bot's profile is the same portrait that identified it in the battle HUD.
            return PublicRivalHeroId ?? LobbyAvatarSelection.DefaultId;
        }

        LobbyControlFace ResultPlate(Transform parent,string name,Rect rect,Color fill,Color edge,Color shine)
        {
            var face=Panel(parent,name,rect,Color.clear,false).gameObject.AddComponent<LobbyControlFace>();
            face.Fill=fill;face.Edge=edge;face.Shine=shine;face.raycastTarget=false;
            return face;
        }

        RectTransform RenderRoundCard(Transform parent, BoardSide side, string displayName, int wins, float y)
        {
            bool winner=Match.LastRoundWinner==side, local=side==Match.LocalSide;
            var card=Panel(parent,local?"Local round card":"Enemy round card",new Rect(0,y,484,112),Color.clear,false);
            Color fill=local?new Color32(31,93,134,255):new Color32(144,57,78,255);
            Color rim=local?new Color32(112,211,243,255):new Color32(255,150,136,255);
            Color ink=local?new Color32(15,42,64,255):new Color32(70,26,48,255);
            if(winner)
                HudPlate(card,"Winning trim",new Rect(0,0,484,112),LobbyGold,18);
            ResultPlate(card,"Team enamel",winner?new Rect(3,3,478,106):new Rect(0,0,484,112),fill,ink,rim);
            var portrait=ResultPlate(card,"Profile portrait",new Rect(12,12,86,86),
                new Color32(144,173,153,255),winner?LobbyGold:ink,winner?LobbyGold:LobbyPaper);
            var face=Panel(portrait.transform,"Profile artwork",new Rect(7,6,72,72),Color.clear,false)
                .gameObject.AddComponent<PlayerAvatarGraphic>();
            if(!face.Configure(RoundCardProfile(side)))face.Configure(LobbyAvatarSelection.DefaultId);

            string role=GameText.Resolve(winner?"WINNER":local?"YOU":"OPPONENT");
            bool showRole=!string.Equals(displayName?.Trim(),role,System.StringComparison.OrdinalIgnoreCase);
            var name=LobbyNumber(card,displayName,new Rect(110,showRole?16:32,148,42),25,LobbyPaper,TextAnchor.MiddleLeft);
            name.text=displayName;name.name="Result player name";name.supportRichText=false;
            FitLobbyAmount(name,25,12);
            if(showRole)
            {
                HudPlate(card,"Round role",new Rect(110,60,108,29),winner?LobbyGold:ink,11);
                var caption=Label(card,role,new Rect(115,59,98,30),16,winner?LobbyInk:LobbyPaper,FontStyle.Bold);
                FitLobbyAmount(caption,16,11);
            }

            // A recessed strip holds the same number of pennants even in a
            // one-win tiebreak. Keep the stamp and its sparkle on the same centre.
            int count=Mathf.Max(1,Match.WinsToWin);
            const float stripCenter=368, usable=192;
            float gap=RoundHudSettings.spacingBetweenFlags;
            if(float.IsNaN(gap)||float.IsInfinity(gap))gap=7;
            gap=Mathf.Clamp(gap,5,usable/(count*2));
            float flagWidth=Mathf.Min(60,(usable-gap*(count-1))/count);
            float flagHeight=flagWidth*RoundFlagIcon.PixelHeight/RoundFlagIcon.PixelWidth;
            float occupied=count*flagWidth+(count-1)*gap;
            float start=stripCenter-occupied*.5f;
            HudPlate(card,"Flag well",new Rect(start-9,15,occupied+18,80),ink,14);
            int previouslyWon = winner ? Mathf.Max(0, wins - 1) : wins;
            for (int i = 0; i < count; i++)
            {
                var slot = Panel(card, "Round flag " + (i + 1),
                    new Rect(start + i * (flagWidth + gap), (112 - flagHeight) * .5f, flagWidth, flagHeight), Color.clear, false);
                // Stamp around the center without moving its resting layout.
                Vector2 position = slot.anchoredPosition;
                slot.pivot = new Vector2(.5f, .5f);
                slot.anchoredPosition = position + new Vector2(flagWidth * .5f, -flagHeight * .5f);
                var flag = slot.gameObject.AddComponent<RoundFlagIcon>();
                flag.Won = i < previouslyWon;
                if (winner && i == wins - 1)
                {
                    roundStampFlag = flag;
                    roundSparkOrigin = Panel(card, "Flag sparkle origin",
                        new Rect(start + i * (flagWidth + gap) + flagWidth * .5f, 56, 0, 0), Color.clear, false);
                    roundSparkGroup = roundSparkOrigin.gameObject.AddComponent<CanvasGroup>();
                    roundSparkGroup.blocksRaycasts = false;
                    for (int s = 0; s < 8; s++)
                    {
                        var spark = Panel(roundSparkOrigin, "Pixel sparkle", new Rect(0, 0, 4, 4), gold, false);
                        Panel(spark, "Shine", new Rect(1, -2, 2, 8), new Color(1, .94f, .65f), false);
                        Panel(spark, "Shine", new Rect(-2, 1, 8, 2), new Color(1, .94f, .65f), false);
                        roundSparks.Add(spark);
                    }
                }
            }
            // Draw the winner's sparkles above all flags, even when it is flag one.
            if (winner && roundSparkOrigin != null) roundSparkOrigin.SetAsLastSibling();
            return card;
        }

        void UpdateRoundTransition()
        {
            if (roundTransitionRoot == null || !roundTransitionRoot.gameObject.activeInHierarchy) return;
            if (Match.Phase != MatchPhase.RoundResult && Match.Phase != MatchPhase.MatchResult) return;
            UpdateFinalMatchRewards();
            RoundPresentationSettings settings = RoundHudSettings;
            float elapsed = Match.RoundResultElapsed;
            UpdateRoundTimeout();
            UpdateRoundHealth();
            float entrance = SegmentProgress(elapsed - Match.RoundCardsStartTime, settings.PanelDuration);
            float eased = Mathf.SmoothStep(0, 1, entrance);
            float exitStart = Match.RoundStampStartTime + settings.StampDuration + settings.AfterStampDelay;
            float exit = Match.Phase == MatchPhase.RoundResult
                ? Mathf.SmoothStep(0, 1, SegmentProgress(elapsed - exitStart, settings.NextRoundDelay)) : 0;
            roundCardsGroup.alpha = eased * (1-exit);
            bool lostMatch = Match.Phase == MatchPhase.MatchResult && Match.BotWins >= Match.WinsToWin;
            roundDimImage.color = lostMatch
                ? new Color(.20f, .055f, .075f, .70f * eased)
                : new Color(.025f, .035f, .06f, .65f * eased * (1-exit));
            FitRoundScreenShade();
            SetRoundMarginShade(roundDimImage.color);
            roundTransitionPanel.anchoredPosition = new Vector2(28, -305 - (1 - eased) * 24 + exit * 18);
            roundTransitionPanel.localScale = Vector3.one * (1 - (1-eased)*.045f - exit*.025f);
            roundEnemyCard.anchoredPosition = new Vector2(Mathf.Round((1 - eased) * 36), -48);
            roundLocalCard.anchoredPosition = new Vector2(-Mathf.Round((1 - eased) * 36), -176);

            bool stampStarted = elapsed >= Match.RoundStampStartTime;
            roundStampProgress = SegmentProgress(elapsed - Match.RoundStampStartTime, settings.StampDuration);
            if (roundStampFlag != null)
            {
                roundStampFlag.Won = stampStarted && roundStampProgress >= RoundStampContactProgress;
                if (roundStampFlag.Won && (soundedFlagSession != Match.SessionId || soundedFlagRound != Match.Round))
                {
                    soundedFlagSession = Match.SessionId;
                    soundedFlagRound = Match.Round;
                    PlaySound("round-flag");
                }
                roundStampFlag.rectTransform.localScale = stampStarted ? RoundStampScale(roundStampProgress) : Vector3.one;
            }
            UpdateRoundSparkles(stampStarted ? roundStampProgress : 0);
            UpdateVictoryConfetti(finalResultConfettiAllowed?
                (victoryConfettiRestartAt>=0?Time.unscaledTime-victoryConfettiRestartAt:elapsed-Match.RoundStampStartTime-settings.StampDuration):-1,
                settings.ConfettiDuration);

            if (roundActionsGroup != null)
            {
                float actionStart = Match.RoundStampStartTime + settings.StampDuration + settings.AfterStampDelay;
                bool ready = elapsed >= actionStart;
                roundActionsGroup.alpha = Mathf.SmoothStep(0,1,(elapsed-actionStart)/.22f);
                if(finalMatchRewardGroup!=null)finalMatchRewardGroup.alpha=roundActionsGroup.alpha;
                roundActionsGroup.interactable = ready && !Match.Paused && !WaitingForAuthoritativeResult;
                roundActionsGroup.blocksRaycasts = ready && !Match.Paused && !WaitingForAuthoritativeResult;
            }
        }

        void RenderRoundTimeout()
        {
            if (!Match.UsesHealthTiebreaker) return;
            roundTimeoutBanner = Panel(roundTransitionRoot, "Timeout banner",
                new Rect(62, 350, 416, 140), Color.clear, false);
            roundTimeoutBanner.pivot = new Vector2(.5f, .5f);
            roundTimeoutBanner.anchoredPosition = new Vector2(270, -420);
            var caption = Label(roundTimeoutBanner, GameText.Tiebreaker, new Rect(0, 0, 416, 140), 40, gold, FontStyle.Bold);
            roundTimeoutBanner.gameObject.AddComponent<TiebreakBannerArtwork>().Configure(caption);
            roundTimeoutGroup = roundTimeoutBanner.gameObject.AddComponent<CanvasGroup>();
            roundTimeoutGroup.interactable = roundTimeoutGroup.blocksRaycasts = false;
        }

        void UpdateRoundTimeout()
        {
            if (roundTimeoutBanner == null) return;
            float age = Match.RoundResultElapsed, duration = Match.RoundHealthStartTime;
            bool visible = age < duration;
            roundTimeoutBanner.gameObject.SetActive(visible);
            if (!visible) return;
            roundTimeoutGroup.alpha = Mathf.Clamp01((duration - age) / .15f);
            roundTimeoutBanner.localScale = Vector3.one * Mathf.Lerp(.94f, 1, Mathf.SmoothStep(0, 1, age / .16f));
        }

        void CreateVictoryConfetti()
        {
            var layer = Panel(roundTransitionRoot, "Victory confetti", new Rect(0,0,540,960), Color.clear, false);
            victoryConfettiGroup = layer.gameObject.AddComponent<CanvasGroup>();
            victoryConfettiGroup.interactable = victoryConfettiGroup.blocksRaycasts = false;
            victoryConfettiGroup.alpha = 0;
            Color[] colors = { gold, Color.white, new Color32(86,156,206,255), new Color32(102,182,133,255) };
            for (int i=0;i<32;i++)
                victoryConfetti.Add(Panel(layer, "Confetti pixel", new Rect(0,0,4+i%3,7+i%4), colors[i%colors.Length], false));
        }
        void UpdateVictoryConfetti(float age, float duration)
        {
            if (victoryConfettiGroup == null) return;
            bool active = duration > 0 && age >= 0 && age < duration;
            victoryConfettiGroup.alpha = active ? Mathf.Min(1,(duration-age)/.5f) : 0;
            if (!active) return;
            for (int i=0;i<victoryConfetti.Count;i++)
            {
                float progress = Mathf.Clamp01((age/duration-i%5*.025f)/.9f);
                float x = 18+(i*137)%504 + Mathf.Sin(progress*9+i)*14;
                float y = -30+progress*(990+i%4*18);
                victoryConfetti[i].anchoredPosition = new Vector2(Mathf.Round(x),-Mathf.Round(y));
                victoryConfetti[i].localRotation = Quaternion.Euler(0,0,i*29+progress*240);
            }
        }

        void UpdateRoundSparkles(float progress)
        {
            if (roundSparkGroup == null) return;
            float burst = Mathf.Clamp01((progress - RoundStampContactProgress) / .55f);
            roundSparkGroup.alpha = progress >= RoundStampContactProgress && progress < .97f ? 1 - burst : 0;
            for (int i = 0; i < roundSparks.Count; i++)
            {
                float angle = i * Mathf.PI * .25f + Mathf.PI * .125f;
                float radius = Mathf.Lerp(18, 45, burst);
                roundSparks[i].anchoredPosition = new Vector2(Mathf.Round(Mathf.Cos(angle) * radius), Mathf.Round(Mathf.Sin(angle) * radius));
                roundSparks[i].localScale = Vector3.one * (burst < .55f ? 1 : .5f);
            }
        }

        static float SegmentProgress(float elapsed, float duration)
        {
            return duration <= 0 ? (elapsed >= 0 ? 1 : 0) : Mathf.Clamp01(elapsed / duration);
        }

        static Vector3 RoundStampScale(float progress)
        {
            // Oversize approach, a brief squash on impact, rebound, then settle.
            if (progress < RoundStampContactProgress)
                return Vector3.Lerp(new Vector3(1.6f, 1.6f, 1), new Vector3(.98f, .82f, 1),
                    Mathf.SmoothStep(0, 1, progress / RoundStampContactProgress));
            if (progress < .72f)
                return Vector3.Lerp(new Vector3(.98f, .82f, 1), new Vector3(1.04f, 1.12f, 1),
                    Mathf.SmoothStep(0, 1, (progress - RoundStampContactProgress) / .3f));
            return Vector3.Lerp(new Vector3(1.04f, 1.12f, 1), Vector3.one,
                Mathf.SmoothStep(0, 1, (progress - .72f) / .28f));
        }
    }
}
