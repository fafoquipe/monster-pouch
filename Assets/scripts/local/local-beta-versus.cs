using System;
using System.Collections;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // Display identities only. The profile icon is independent of the actual team.
        readonly struct BetaIdentity
        {
            public readonly string Name, Avatar;
            public BetaIdentity(string name, string avatar) { Name = name; Avatar = avatar; }
        }

        static readonly BetaIdentity[] BetaIdentities =
        {
            new BetaIdentity("Nivra", "suki"),     new BetaIdentity("Torven", "arboreo"),
            new BetaIdentity("Ariun", "aky"),      new BetaIdentity("Orvik", "bugaloo"),
            new BetaIdentity("Kelvi", "tsu"),      new BetaIdentity("Yldra", "titanica"),
            new BetaIdentity("Seyri", "flo"),      new BetaIdentity("Dazun", "popow"),
            new BetaIdentity("Lumai", "alveyr"),   new BetaIdentity("Bryko", "jazar"),
            new BetaIdentity("Tevra", "antidota"), new BetaIdentity("Rulko", "kazuru"),
            new BetaIdentity("Veska", "palista"),  new BetaIdentity("Yenor", "bugui"),
            new BetaIdentity("Oryli", "rosie"),    new BetaIdentity("Teyro", "dagata"),
            new BetaIdentity("Nayel", "atori"),    new BetaIdentity("Zorim", "blotan"),
            new BetaIdentity("Ivria", "serya"),    new BetaIdentity("Rovek", "hymay"),
            new BetaIdentity("Feylu", "sepora"),   new BetaIdentity("Kaivo", "kayon"),
            new BetaIdentity("Olyra", "trimol"),   new BetaIdentity("Mezun", "tokoro")
        };
        int betaIdentityIndex = -1;
        string betaIdentitySession;
        bool HasBetaRival => Match != null && !Match.IsOnline && !Match.IsTraining &&
            !Match.OnlineAdmissionPrepared && !ChallengePracticeBattleActive && Match.Phase != MatchPhase.Menu;

        BetaIdentity NextBetaRival()
        {
            // Rotate once per entry without drawing from any gameplay or Unity RNG.
            int index = betaIdentityIndex < 0 ? (Environment.TickCount & int.MaxValue) % BetaIdentities.Length :
                (betaIdentityIndex + 1) % BetaIdentities.Length;
            string name = LocalDisplayName, avatar = SelectedProfileAvatar;
            for (int i = 0; i < BetaIdentities.Length; i++)
            {
                var identity = BetaIdentities[index];
                if (!string.Equals(identity.Name, name, StringComparison.OrdinalIgnoreCase) && identity.Avatar != avatar) break;
                index = (index + 1) % BetaIdentities.Length;
            }
            betaIdentityIndex = index;
            betaIdentitySession = null;
            return BetaIdentities[index];
        }

        BetaIdentity BetaRival
        {
            get
            {
                // Bind the preview on the first synchronous Changed from StartMatch.
                // A direct rematch can skip the loader but always gets a new SessionId.
                if (betaIdentityIndex < 0 || betaIdentitySession != null && betaIdentitySession != Match.SessionId)
                    NextBetaRival();
                betaIdentitySession = Match.SessionId;
                return BetaIdentities[betaIdentityIndex];
            }
        }

        void BetaIdentityBadge(Transform parent, Rect bounds, bool bot)
        {
            var badge = HudPlate(parent, bot ? "Bot badge" : "Local badge", bounds,
                bot ? LobbyGold : LobbyPaper, bounds.height * .5f);
            var label = Label(badge, bot ? "BOT" : (GameText.Spanish ? "TÚ" : "YOU"),
                new Rect(0, 0, bounds.width, bounds.height), 17, LobbyInk, FontStyle.Bold);
            label.font = font;
            label.fontStyle = FontStyle.Bold;
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
        }

        RectTransform BetaVersusCard(Transform parent, string displayName, string avatarId, bool bot)
        {
            var card = HudPlate(parent, bot ? "Versus rival" : "Versus local", new Rect(0, 0, 202, 218),
                bot ? new Color32(247, 145, 118, 255) : new Color32(117, 207, 236, 255), 22);
            HudPlate(card, "Card face", new Rect(3, 3, 196, 212),
                bot ? new Color32(97, 40, 53, 252) : new Color32(31, 64, 99, 252), 20);
            var frame = HudPlate(card, "Portrait", new Rect(45, 18, 112, 112), LobbyGold, 18);
            HudPlate(frame, "Backing", new Rect(3, 3, 106, 106), LobbyInk, 16);
            var avatar = Panel(frame, "Profile artwork", new Rect(6, 6, 100, 100), Color.clear, false)
                .gameObject.AddComponent<PlayerAvatarGraphic>();
            SetBattleHeroPortrait(avatar, avatarId, bot ? Match.RivalSide : Match.LocalSide);
            var name = Label(card, "", new Rect(9, 134, 184, 40), BattleIdentityNameSize, Color.white);
            name.name = "Versus name";
            name.fontStyle = FontStyle.Bold;
            name.supportRichText = false;
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            name.verticalOverflow = VerticalWrapMode.Overflow;
            string shown = null;
            FitBattleIdentityName(name, displayName, ref shown);
            BetaIdentityBadge(card, new Rect(70, 177, 62, 28), bot);
            return card;
        }

        IEnumerator PresentBetaVersus(MatchEntryLoadingScreen screen)
        {
            var rival = NextBetaRival();
            var stage = Panel(screen.transform, "Bot versus", new Rect(0, 0, 540, 218), Color.clear, false);
            stage.anchorMin = stage.anchorMax = Vector2.zero;
            stage.pivot = new Vector2(.5f, .5f);
            var group = stage.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;
            var left = BetaVersusCard(stage, LocalDisplayName, SelectedProfileAvatar, false);
            var right = BetaVersusCard(stage, rival.Name, rival.Avatar, true);
            var seal = HudPlate(stage, "Versus seal", new Rect(0, 0, 90, 90), LobbyGold, 45);
            seal.pivot = new Vector2(.5f, .5f);
            seal.anchoredPosition = new Vector2(270, -109);
            HudPlate(seal, "Inset", new Rect(4, 4, 82, 82), LobbyInk, 41);
            var vs = Label(seal, "VS", new Rect(0, 0, 90, 90), 39, LobbyGold, FontStyle.Bold);
            vs.horizontalOverflow = HorizontalWrapMode.Overflow;
            PlaySound("UI_rival_encontrado");

            // The existing loading canvas uses physical pixels. Keep both profiles
            // inside its safe area, above its status plate even on a wide display.
            double start = Time.realtimeSinceStartupAsDouble;
            while (screen != null && screen == MatchEntryLoadingScreen.Current && stage != null)
            {
                float age = (float)(Time.realtimeSinceStartupAsDouble - start);
                var safe = Screen.safeArea;
                if (safe.width <= 0 || safe.height <= 0) safe = new Rect(0, 0, Screen.width, Screen.height);
                float unit = Mathf.Min(safe.width, safe.height);
                stage.anchoredPosition = new Vector2(safe.center.x, safe.center.y + unit * .22f);
                stage.localScale = Vector3.one * (unit / 540f);
                float enter = Mathf.SmoothStep(0, 1, age / .22f);
                group.alpha = enter;
                left.anchoredPosition = new Vector2(Mathf.Lerp(0, 12, enter), 0);
                right.anchoredPosition = new Vector2(Mathf.Lerp(338, 326, enter), 0);
                seal.localScale = Vector3.one * Mathf.SmoothStep(0, 1, (age - .12f) / .16f);
                if (age >= 1.4f) yield break;
                yield return null;
            }
        }
    }
}
