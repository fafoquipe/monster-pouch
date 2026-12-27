using System.Collections.Generic;
using System.Globalization;
using MonsterPouch.Gameplay.Board;
using MonsterPouch.Gameplay.Match;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        readonly List<RoundMedalGraphic> enemyRoundMedals = new List<RoundMedalGraphic>();
        readonly List<RoundMedalGraphic> playerRoundMedals = new List<RoundMedalGraphic>();
        RectTransform enemyRoundHud, playerRoundHud, roundLabelRect, roundClockRect, battleSafeHud;
        Text playerNameLabel; PlayerAvatarGraphic enemyHeroPortrait, playerHeroPortrait;
        string battleProfileAvatarId;
        string shownEnemyName, shownPlayerName;
        float identityTextScale=-1;
        const float BattleIdentityWidth=232, BattleIdentityHeight=76, BattleIdentityNameWidth=148;
        const int BattleIdentityNameSize=32, BattleIdentityNameMinimumSize=24;
        Image clockPlate;
        RectTransform clockIcon, minuteHand;
        Text roundLabel,enemyNameLabel,eronyaTokenLabel;
        Text cachedRoundLabel,cachedClockLabel;
        int cachedRoundNumber=int.MinValue,cachedClockSecond=int.MinValue;
        bool cachedRoundSpanish;
        OpponentReadyCheck opponentCheck;float opponentReadyProgress;int readyRound=-1;object readyPouch;
        string RivalDisplayName=>HasBetaRival?BetaRival.Name:Match.IsOnline?online?.OpponentName??"":"";
        string LocalDisplayName=>OnlineRoom.DisplayName(PlayerDisplayName(""),"");
        readonly RoundPresentationSettings roundHudDefaults = new RoundPresentationSettings();
        RoundPresentationSettings RoundHudSettings => Match.Config.RoundUI ?? roundHudDefaults;

        void RenderRoundHud()
        {
            battleProfileAvatarId=SelectedProfileAvatar;
            shownEnemyName=shownPlayerName=null;
            battlePauseRect=null;
            enemyRoundMedals.Clear();
            playerRoundMedals.Clear();
            battleSafeHud=Panel(page,"Battle safe HUD",new Rect(0,0,540,960),Color.clear,false);
            enemyRoundHud = CreateRoundHud("Enemy round HUD",RivalDisplayName,Vector2.zero,BattleIdentityWidth,enemyRoundMedals);
            if(HasBetaRival)BetaIdentityBadge(enemyRoundHud,Match.WinsToWin<=3?new Rect(185,6,47,26):new Rect(14,50,48,26),true);
            playerRoundHud = CreateRoundHud("Player round HUD",LocalDisplayName,Vector2.zero,BattleIdentityWidth,playerRoundMedals);
            enemyNameLabel=enemyRoundHud.Find("Player name").GetComponent<Text>();
            playerNameLabel=playerRoundHud.Find("Player name").GetComponent<Text>();
            enemyHeroPortrait=enemyRoundHud.Find("Hero portrait").Find("Profile artwork").GetComponent<PlayerAvatarGraphic>();
            playerHeroPortrait=playerRoundHud.Find("Hero portrait").Find("Profile artwork").GetComponent<PlayerAvatarGraphic>();
            if(Match.IsOnline)
            {
                var check=Panel(enemyRoundHud,"Opponent ready check",new Rect(202,2,24,24),Color.clear,false);
                opponentCheck=check.gameObject.AddComponent<OpponentReadyCheck>();
            }
            else opponentCheck=null;
            roundLabel = Label(battleSafeHud, "", new Rect(374, 13, 148, 28), 21, Color.white, FontStyle.Bold, TextAnchor.MiddleRight);
            roundLabelRect = roundLabel.rectTransform;
            roundLabelRect.name = "Round label";
            roundLabel.gameObject.AddComponent<Outline>().effectColor = ink;
            roundClockRect = Panel(battleSafeHud, "Clock", new Rect(399, 44, 123, 44), Color.clear, false);
            clockPlate = HudPlate(roundClockRect, "Timer plate", new Rect(34,0,89,44),
                new Color32(27,42,55,238)).GetComponent<Image>();
            clockText = Label(roundClockRect, "", new Rect(6, 1, 80, 42), 31, Color.white, FontStyle.Bold, TextAnchor.MiddleRight);
            BuildAlarmFace();
            eronyaTokenLabel=null;
            UpdateRoundHud();
        }

        void BuildAlarmFace()
        {
            const float size=27;
            clockIcon=AttachCountdownClock(clockText,size,4.8f,afterText:true);
            // The painted hands meet slightly below centre. Keep the live red sweep
            // on that spindle, inside the same transform as the alarm pulse.
            minuteHand=HudPlate(clockIcon,"Minute hand",new Rect(0,0,1.35f,7.1f),
                new Color32(212,40,35,255),.65f);
            minuteHand.pivot = new Vector2(.5f,0);
            minuteHand.anchoredPosition = new Vector2(size*.495f,-size*.587f);
        }

        void PaintAlarm(int second)
        {
            // Only the colour changes. The same digits, clock face and backing
            // stay in place across the ordinary countdown and frenzy.
            bool frenzy = Match.Phase==MatchPhase.Combat && Match.Simulation!=null && Match.Simulation.Frenzy.IsActive;
            bool urgent = second > 0 && second <= 10 &&
                (Match.Phase == MatchPhase.Preparation || Match.Phase == MatchPhase.Combat);
            clockText.color = frenzy ? new Color32(255,104,94,255) :
                urgent ? new Color32(255,160,151,255) : Color.white;
            clockPlate.color = frenzy ? new Color32(115,24,31,250) :
                urgent ? new Color32(79,35,49,250) : new Color32(27,42,55,238);
        }

        RectTransform CreateRoundHud(string name, string playerName, Vector2 position, float width,
            List<RoundMedalGraphic> flags)
        {
            var root = Panel(battleSafeHud,name,new Rect(position.x,position.y,width,BattleIdentityHeight),Color.clear,false);
            var portrait=Panel(root,"Hero portrait",new Rect(0,0,76,76),Color.clear,false);
            var frame=portrait.gameObject.AddComponent<LobbyControlFace>();frame.Fill=new Color32(62,87,102,255);frame.Edge=LobbyGold;frame.Shine=new Color32(255,226,135,255);frame.raycastTarget=false;
            Panel(portrait,"Profile artwork",new Rect(6,6,64,64),Color.clear,false).gameObject.AddComponent<PlayerAvatarGraphic>();
            var label=Label(root,playerName,new Rect(84,40,BattleIdentityNameWidth,36),BattleIdentityNameSize,Color.white,FontStyle.Bold,TextAnchor.MiddleLeft);
            label.name="Player name";label.text=playerName;
            // Use the shared face with explicit bold emphasis for both identities.
            label.font=font;label.fontStyle=FontStyle.Bold;label.lineSpacing=1;
            var outline=label.gameObject.AddComponent<Outline>();outline.effectColor=new Color(.06f,.13f,.15f,.8f);outline.effectDistance=new Vector2(1,-1);
            label.resizeTextForBestFit=false;
            label.supportRichText=false;label.horizontalOverflow=HorizontalWrapMode.Overflow;label.verticalOverflow=VerticalWrapMode.Overflow;
            for(int i = 0; i < Match.WinsToWin; i++)
            {
                var slot = Panel(root, "Round medal " + (i+1), new Rect(84+i*34,0,30,38), Color.clear, false);
                var medal = slot.gameObject.AddComponent<RoundMedalGraphic>();
                medal.Configure(font); flags.Add(medal);
            }
            LayoutRoundHudMedals(flags);
            return root;
        }

        void LayoutRoundHudMedals(List<RoundMedalGraphic> flags)
        {
            for(int i=0;i<flags.Count;i++)
                if(flags[i]!=null)SetRect(flags[i].rectTransform,new Rect(84+i*34,ReferenceEquals(flags,playerRoundMedals)?-2:0,30,38));
        }

        static void FitBattleIdentityName(Text label,string value,ref string shown)
        {
            if(label==null||shown==value)return;
            shown=value;
            label.text=value;label.supportRichText=false;label.rectTransform.localScale=Vector3.one;label.fontSize=BattleIdentityNameSize;
            float width=label.rectTransform.rect.width;
            while(label.fontSize>BattleIdentityNameMinimumSize&&label.preferredWidth>width)
                label.fontSize--;
            if(label.preferredWidth<=width)return;
            // Fit the complete literal name; a translation or ellipsis changes identity.
            label.rectTransform.localScale=new Vector3(width/Mathf.Max(width,label.preferredWidth),1,1);
        }

        void UpdateRoundHud()
        {
            UpdateFrenzyPresentation();
            UpdateBrolGroveClocks();
            if(Match.Phase == MatchPhase.Menu || roundLabel == null)return;
            float textScale=enemyNameLabel!=null?enemyNameLabel.pixelsPerUnit:1;
            if(!Mathf.Approximately(identityTextScale,textScale))
            {identityTextScale=textScale;shownEnemyName=shownPlayerName=null;}
            FitBattleIdentityName(enemyNameLabel,RivalDisplayName,ref shownEnemyName);
            FitBattleIdentityName(playerNameLabel,LocalDisplayName,ref shownPlayerName);
            RefreshBattleIdentityPortraits();
            LayoutBattleSafeHud();
            UpdateFrenzyAlarmSticker();
            if(readyRound!=Match.Round||!ReferenceEquals(readyPouch,Match.Player)){readyRound=Match.Round;readyPouch=Match.Player;opponentReadyProgress=0;}
            bool ready=Match.IsOnline&&Match.Phase==MatchPhase.Preparation&&Match.OpponentReady;
            opponentReadyProgress=Mathf.MoveTowards(opponentReadyProgress,ready?1:0,Time.unscaledDeltaTime/.32f);
            if(opponentCheck!=null)
            {
                opponentCheck.SetProgress(opponentReadyProgress);
                var rect=opponentCheck.rectTransform;
                SetRect(rect,new Rect(202,2,24,24));
                rect.localScale=Vector3.one*(1+.20f*Mathf.Sin(opponentReadyProgress*Mathf.PI));
            }
            if(eronyaTokenLabel!=null)
            {
                bool active=Match.Phase==MatchPhase.Combat&&Match.Simulation?.UsesEronyaCombat==true;
                if(Match.Phase==MatchPhase.Preparation)
                {
                    // Only local preparation and the publicly announced rival hero.
                    if(Match.Player!=null)foreach(var unit in Match.Player.AllOwned)
                        if(unit.Location==UnitLocation.Field&&unit.Definition.Ruleset==CombatRuleset.Eronya)active=true;
                    if(PublicRivalUsesEronya)active=true;
                }
                eronyaTokenLabel.gameObject.SetActive(active);
                eronyaTokenLabel.text=EronyaRoundPresentation.TokenLabel(Match.EronyaTiebreakSide,Match.LocalSide,GameText.Spanish);
            }
            bool spanish=GameText.Spanish;
            if(cachedRoundLabel!=roundLabel||cachedRoundNumber!=Match.Round||cachedRoundSpanish!=spanish)
            {
                cachedRoundLabel=roundLabel;cachedRoundNumber=Match.Round;cachedRoundSpanish=spanish;
                roundLabel.text=(spanish?"Ronda ":"Round ")+Match.Round;
            }
            if(clockText!=null)
            {
                int second=Mathf.CeilToInt(Mathf.Max(0,Match.PreparationCountdownRemaining));
                if(cachedClockLabel!=clockText||cachedClockSecond!=second)
                {
                    cachedClockLabel=clockText;cachedClockSecond=second;clockText.text=second.ToString();
                    minuteHand.localRotation=Quaternion.Euler(0,0,-6f*second);
                }
                PaintAlarm(second);
            }
            LayoutRoundHudMedals(enemyRoundMedals);
            LayoutRoundHudMedals(playerRoundMedals);
            UpdateRoundMedals(enemyRoundMedals,Match.RivalSide);
            UpdateRoundMedals(playerRoundMedals,Match.LocalSide);
        }

        void UpdateRoundMedals(List<RoundMedalGraphic> medals,BoardSide side)
        {
            // Keep the existing stamp-contact timing, while reading the actual
            // committed round number rather than inventing one from the score.
            int visibleWins=VisibleRoundWins(side);
            for(int i=0;i<medals.Count;i++)
            {
                if(medals[i]==null)continue;
                var won=i<visibleWins?Match.WonRoundAt(side,i):null;
                medals[i].SetMedal(won?.RoundNumber??0,won?.WonMatch??false);
            }
        }

    }
}
