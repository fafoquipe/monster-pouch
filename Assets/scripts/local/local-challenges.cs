using System;
using System.Collections;
using System.Linq;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;
using UnityEngine.UI;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        // No production adapter is configured by this presentation package.
        // Bind only after the authoritative challenge mode and atomic ledger are available.
        public IChallengeLobbyService ChallengeService { get; set; }
        ChallengeLobbySnapshot challengeSnapshot;
        IChallengeLobbyService challengeSnapshotOwner;
        double challengeSnapshotReceived;
        bool challengeRequestPending;
        string challengeEntryRequestId, challengeEntryRequestCycle, challengeEntryRequestProfile;
        ChallengeCurrency challengeEntryRequestPayment;
        string challengeNotice;
        string challengeAutoRefreshBoundary;

        DateTime ChallengeNow => challengeSnapshot != null ? challengeSnapshot.ServerUtc.AddSeconds(
            Math.Max(0, Time.realtimeSinceStartupAsDouble - challengeSnapshotReceived)) : DateTime.UtcNow;

        void RenderChallengeRoom()
        {
            Backdrop(homeBackground);
            ShadeBriefScenery();
            var scenery=page.Cast<Transform>().LastOrDefault(t=>t.name=="Menu background"&&t.gameObject.activeSelf);
            var sceneryShade=scenery!=null?scenery.Find("Brief scenery shade"):null;
            if(sceneryShade!=null)
            {sceneryShade.name="Challenge scenery shade";sceneryShade.GetComponent<Image>().color=new Color32(9,18,28,202);}
            if (challengeSnapshotOwner != ChallengeService || challengeSnapshot != null && challengeSnapshot.ProfileId != guestProfile?.ProfileId)
                challengeSnapshot = null;
            bool connected = ChallengeService != null && challengeSnapshot != null;
            if(ChallengeService==null)ReloadLocalChallengeState();
            var window = connected?challengeSnapshot.Window:localChallengeState?.Window??ScheduledChallenge.At(ChallengeNow);
            var progress = connected?challengeSnapshot.Progress:localChallengeState?.Progress;
            bool available=connected||ChallengeService==null&&localChallengeReady;
            var practice = CurrentChallengePractice;
            bool archivedRewards=ChallengeService==null&&HasArchivedChallengeRewards(window.Id);
            float top=LobbyTop;
            var heading=Panel(page,"Challenge heading",new Rect(24,top,492,144),Color.clear,false);
            DrawChallengeTitle(heading,archivedRewards||ChallengeService!=null);
            var actionBounds=new Rect(384,51,108,48);
            if(archivedRewards)
            {
                var archived=LobbyButton(heading,"Archived challenge rewards",actionBounds,ShowArchivedChallengeRewards);
                LobbyNumber(archived,GameText.Spanish?"PREMIOS\nANTERIORES":"PAST\nREWARDS",new Rect(6,2,96,44),12,LobbyPaper);
            }
            var countdownBounds=new Rect(24,top+heading.rect.height,492,34);
            var time=EconomyCountdownLabel(page,"Challenge countdown",countdownBounds);
            time.text=ChallengeTimeText(window,connected);
            float summaryTop=countdownBounds.yMax+10;
            var run=ChallengeRewardPlate(page,"Challenge attempt summary",new Rect(24,summaryTop,492,94));
            Label(run,(connected?progress?.Current?.Wins??0:practice?.Wins??0)+" / 12 "+(GameText.Spanish?"VICTORIAS":"WINS"),new Rect(16,25,264,44),23,LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
            object attempt=connected?(object)("server:"+guestProfile?.ProfileId+":"+window.Id+":"+(progress?.Current?.EntryId??"none")):practice;
            RenderChallengeLives(run,attempt,connected?progress?.Current?.Losses??0:practice?.Losses??0);
            if (ChallengeService != null)
            {
                var refresh = LobbyButton(heading, "Refresh challenge", actionBounds,
                    () => RunChallengeRequest(() => ChallengeService.ReadAsync()));
                refresh.GetComponent<Button>().interactable = !challengeRequestPending;
                LobbyNumber(refresh, GameText.Spanish ? "ACTUALIZAR" : "REFRESH", new Rect(6, 4, 96, 40), 12, LobbyPaper);
            }
            float controlsTop = LobbyFooterTop - 152;
            float viewportTop = summaryTop + 106;
            VendingScroll(page, "Challenge rewards", new Rect(24, viewportTop, 492, Mathf.Max(110, controlsTop - viewportTop - 12)),
                out var content, 12 * 98);
            for (int wins = 1; wins <= 12; wins++)
            {
                int milestone = wins;
                var reward = !connected&&guestProfile?.CollectionMode==GuestCollectionMode.Legacy
                    ? ScheduledChallenge.LegacyReward(wins) : ScheduledChallenge.Reward(wins);
                bool claimed = progress?.ClaimedWins.Contains(wins) == true;
                if(claimed&&!connected&&!guestProfile.EconomyRewardReceipts.Any(r=>r.SourceId==GuestChallengePolicy.EconomyRewardId(window.Id,wins)))
                    reward=ScheduledChallenge.LegacyReward(wins);
                bool eligible = progress != null && progress.BestWins >= wins;
                var card=ChallengeRewardPlate(content,"Challenge reward "+wins,new Rect(0,(wins-1)*98,492,88),claimed);
                var index=HudPlate(card,"Challenge milestone",new Rect(10,23,40,40),new Color32(18,34,45,255),12);
                Label(index,wins.ToString(),new Rect(0,0,40,38),22,LobbyGold,FontStyle.Bold);
                RenderChallengeRewardIcons(card,reward);
                var claim = LobbyButton(card, "Claim challenge reward " + wins, new Rect(368, 18, 112, 52),
                    () => {if(connected)RunChallengeRequest(() => ChallengeService.ClaimAsync(window.Id, milestone));else ClaimLocalChallengeMilestone(milestone);}, eligible && !claimed);
                claim.GetComponent<Button>().interactable = available && eligible && !claimed && !challengeRequestPending && !challengeRestartBusy && ChallengeNow < window.NextStartsUtc;
                LobbyNumber(claim, !available ? (GameText.Spanish ? "PREVIA" : "PREVIEW") : claimed ? "✓" : GameText.Spanish ? "COBRAR" : "CLAIM", new Rect(4, 4, 104, 44), 16, LobbyInk);
            }
            bool active = ChallengeNow >= window.StartsUtc && ChallengeNow < window.EndsUtc;
            bool running = progress?.Current != null && !progress.Current.Finished;
            bool completed = progress?.BestWins == ScheduledChallenge.RequiredWins;
            if (!connected)
            {
                bool exhausted=practice?.Losses>=ScheduledChallenge.MaximumLosses;
                var play = LobbyButton(page, "Play free challenge practice", new Rect(46, controlsTop, 448, 84), StartChallengePractice, !exhausted);
                if(exhausted)StyleExhaustedChallengeButton(play);
                play.GetComponent<Button>().interactable = available && practice != null && !challengePracticeBattle && !enteringOfflineMatch && !challengeRestartBusy && pendingChallengeOutcome==null && active && !completed;
                Label(play, GameText.Battle, new Rect(8, 0, 432, 84), 28, exhausted?LobbyPaper:LobbyInk, FontStyle.Bold);
            }
            else if (running||progress?.Current?.Losses>=ScheduledChallenge.MaximumLosses)
            {
                bool exhausted=progress.Current.Losses>=ScheduledChallenge.MaximumLosses;
                var play = LobbyButton(page, "Play challenge", new Rect(80, controlsTop, 380, 84),
                    () => {if(exhausted)ShowChallengeRestart();else StartChallengeBattle(window.Id, progress.Current.EntryId);}, !exhausted);
                if(exhausted)StyleExhaustedChallengeButton(play);
                play.GetComponent<Button>().interactable = connected && active && !challengeRequestPending;
                Label(play, GameText.Battle, new Rect(8, 0, 364, 84), 28, exhausted?LobbyPaper:LobbyInk, FontStyle.Bold);
            }
            else
            {
                LobbyNumber(page, completed ? (GameText.Spanish ? "¡DESAFÍO COMPLETADO!" : "CHALLENGE COMPLETED!") :
                    GameText.Spanish ? "ENTRAR CON UNA DE ESTAS OPCIONES" : "ENTER WITH ONE OF THESE OPTIONS", new Rect(24, controlsTop - 4, 492, 28), 17, LobbyPaper);
                var currencies = new[] { ChallengeCurrency.Earthkens, ChallengeCurrency.Sunkens, ChallengeCurrency.Saturnkens };
                for (int i = 0; i < currencies.Length; i++)
                {
                    var currency = currencies[i]; int cost = ScheduledChallenge.EntryCost(currency);
                    var button = LobbyButton(page, "Challenge entry " + currency, new Rect(24 + 166 * i, controlsTop + 30, 160, 58),
                        () => ConfirmChallengeEntry(window.Id, currency), true);
                    button.GetComponent<Button>().interactable = connected && active && !completed && !challengeRequestPending &&
                        challengeSnapshot.Balance(currency) >= cost;
                    HeaderImage(button, currency == ChallengeCurrency.Earthkens ? "earthken" : currency == ChallengeCurrency.Sunkens ? "sunken" : "saturnken", new Rect(10, 10, 36, 36));
                    LobbyNumber(button, cost.ToString("N0"), new Rect(50, 6, 104, 46), 23, LobbyInk);
                }
            }
            string notice=challengeNotice??(connected?(GameText.Spanish?"Cada premio se obtiene una vez por desafío.":"Each reward can be earned once per challenge."):null);
            if(!string.IsNullOrEmpty(notice))LobbyNumber(page,notice,new Rect(24,controlsTop+94,492,44),16,LobbyPaper);
            var owner = page;
            StartCoroutine(UpdateChallengeCountdown(owner, time, window, connected));
            // Rendering swipe previews never starts network work or charges an entry.
        }
        void DrawChallengeTitle(RectTransform heading,bool hasAction)
        {
            // The 3:1 artwork includes transparent padding. Its enamel face sits just below center.
            float width=hasAction?372:432;
            float height=width/3;
            var sign=new Rect(hasAction?0:(heading.rect.width-width)/2,(heading.rect.height-height)/2,width,height);
            Image(heading,Resources.Load<Sprite>("MonsterPouch/UI/Lobby/challenges-tournament-sign"),sign);
            var face=new Rect(sign.x+width/6,sign.y+height*.35f,width*2/3,height*.35f);
            var title=Label(heading,GameText.Spanish?"DESAFÍOS":"CHALLENGES",face,36,LobbyPaper,FontStyle.Bold);
            title.name="Challenge title";
            FitLobbyAmount(title,36,24);
            var shadow=title.gameObject.AddComponent<Shadow>();
            shadow.effectColor=new Color32(5,22,76,220);
            shadow.effectDistance=new Vector2(0,-2);
        }
        RectTransform ChallengeRewardPlate(Transform parent,string name,Rect rect,bool claimed=false)
        {
            var plate=Panel(parent,name,rect,Color.clear,false);
            var face=plate.gameObject.AddComponent<LobbyControlFace>();face.raycastTarget=false;
            face.Fill=claimed?new Color32(46,79,65,255):new Color32(40,58,72,255);
            face.Edge=new Color32(12,25,36,255);face.Shine=new Color32(106,145,151,255);
            return plate;
        }
        void RenderChallengeRewardIcons(RectTransform card,ChallengeReward reward)
        {
            int count=(reward.GeneralPouches>0?1:0)+(reward.Earthkens>0?1:0)+(reward.Sunkens>0?1:0)+(reward.Saturnkens>0?1:0);
            if(count==0)return;
            float width=292f/count;int column=0;
            if(reward.GeneralPouches>0)
            {
                Image(card,CaseArtwork(GuestPouchKind.Blue,null,null),new Rect(62+width*.5f-24,4,48,48));
                Label(card,"×"+reward.GeneralPouches,new Rect(62,53,width,28),21,LobbyPaper,FontStyle.Bold);
                column++;
            }
            foreach(var item in new[]{new{Icon="earthken",Amount=reward.Earthkens},new{Icon="sunken",Amount=reward.Sunkens},new{Icon="saturnken",Amount=reward.Saturnkens}})
            {
                if(item.Amount<=0)continue;
                float center=62+width*(column++ + .5f);
                HeaderImage(card,item.Icon,new Rect(center-22,7,44,44));
                Label(card,item.Amount.ToString(),new Rect(center-width*.5f,53,width,28),21,LobbyPaper,FontStyle.Bold);
            }
        }
        string ChallengeTimeText(ChallengeWindow window, bool connected)
        {
            DateTime now = ChallengeNow;
            DateTime boundary = now < window.StartsUtc ? window.StartsUtc : now < window.EndsUtc ? window.EndsUtc : window.NextStartsUtc;
            TimeSpan left = boundary - now;
            string title = now < window.StartsUtc || now >= window.EndsUtc ? (GameText.Spanish ? "Próximo desafío: " : "Next challenge: ") :
                (GameText.Spanish ? "Termina en " : "Ends in ");
            return title + EconomyCountdownFormat.DaysHours(left);
        }
        IEnumerator UpdateChallengeCountdown(RectTransform owner, Text label, ChallengeWindow window, bool connected)
        {
            while (owner != null && label != null && owner.gameObject.activeInHierarchy)
            {
                label.text = ChallengeTimeText(window, connected);
                if (owner == page && menuPage == "challenges" && !navigatingMenu && !menuDragging && !menuSwipeSettling)
                {
                    DateTime now = ChallengeNow;
                    string boundary = now >= window.NextStartsUtc ? "next:" + window.Id :
                        now >= window.EndsUtc && window.Phase == ChallengePhase.Active ? "rest:" + window.Id : null;
                    if (boundary != null && boundary != challengeAutoRefreshBoundary && (!connected || !challengeRequestPending))
                    {
                        challengeAutoRefreshBoundary = boundary;
                        if (connected && !challengeRequestPending) RunChallengeRequest(() => ChallengeService.ReadAsync());
                        else if (!connected) RenderPage();
                    }
                }
                yield return new WaitForSecondsRealtime(1);
            }
        }
        void ConfirmChallengeEntry(string cycleId, ChallengeCurrency payment)
        {
            if (challengeRequestPending || ChallengeService == null || challengeSnapshot == null) return;
            int cost = ScheduledChallenge.EntryCost(payment);
            var box = LobbyModal("Challenge entry confirmation", GameText.Spanish ? "ENTRAR AL DESAFÍO" : "ENTER CHALLENGE", 260, 390, CloseModal);
            HeaderImage(box,payment==ChallengeCurrency.Earthkens?"earthken":payment==ChallengeCurrency.Sunkens?"sunken":"saturnken",new Rect(150,88,44,44));
            Label(box,cost.ToString("N0"),new Rect(202,86,140,48),26,LobbyPaper,FontStyle.Bold,TextAnchor.MiddleLeft);
            LobbyNumber(box,GameText.Spanish?"12 victorias · 3 derrotas\nLos premios cobrados no se repiten.":"12 wins · 3 losses\nClaimed rewards cannot be earned again.",new Rect(24,146,444,82),20,LobbyPaper);
            var confirm = LobbyButton(box, "Confirm challenge entry", new Rect(84, 260, 324, 72), async () => {
                if(!await ServiceEntryGuard.VerifyAsync())return;
                if(this==null||box==null||!box.gameObject.activeInHierarchy)return;
                if (challengeEntryRequestId == null || challengeEntryRequestCycle != cycleId || challengeEntryRequestPayment != payment ||
                    challengeEntryRequestProfile != challengeSnapshot.ProfileId)
                {
                    challengeEntryRequestId = Guid.NewGuid().ToString("N"); challengeEntryRequestCycle = cycleId;
                    challengeEntryRequestPayment = payment; challengeEntryRequestProfile = challengeSnapshot.ProfileId;
                }
                CloseModal(); RunChallengeRequest(() => ChallengeService.EnterAsync(cycleId, challengeEntryRequestId, payment));
            }, true);
            LobbyNumber(confirm, GameText.Spanish ? "CONFIRMAR" : "CONFIRM", new Rect(8, 8, 308, 56), 24, LobbyInk);
        }
        async void RunChallengeRequest(Func<Task<ChallengeLobbySnapshot>> request)
        {
            if (challengeRequestPending || ChallengeService == null) return;
            var service = ChallengeService; var profileId = guestProfile?.ProfileId;
            challengeRequestPending = true; challengeNotice = null;
            try
            {
                var snapshot = await request();
                if (service != ChallengeService || profileId != guestProfile?.ProfileId) return;
                if (snapshot == null) throw new InvalidOperationException("Missing challenge snapshot.");
                challengeSnapshot = snapshot.CopyFor(profileId); challengeSnapshotOwner = service; challengeSnapshotReceived = Time.realtimeSinceStartupAsDouble;
                challengeEntryRequestId = null;
            }
            catch (Exception)
            {
                if (service == ChallengeService && profileId == guestProfile?.ProfileId)
                    challengeNotice = GameText.Spanish ? "No se pudo confirmar. Reintenta para recuperar tu progreso." : "Could not confirm. Retry to recover your progress.";
            }
            finally
            {
                challengeRequestPending = false;
                if (this != null && Match.Phase == MonsterPouch.Gameplay.Match.MatchPhase.Menu && menuPage == "challenges") RenderPage();
            }
        }
        async void StartChallengeBattle(string challengeId, string entryId)
        {
            if (challengeRequestPending || ChallengeService == null) return;
            challengeRequestPending = true;
            try { if(!await ServiceEntryGuard.VerifyAsync())return; if(this==null)return; await ChallengeService.StartMatchAsync(challengeId, entryId); }
            catch (Exception) { challengeNotice = GameText.Spanish ? "No se pudo iniciar la partida. Inténtalo de nuevo." : "Could not start the match. Try again."; }
            finally
            {
                challengeRequestPending = false;
                if (this != null && Match.Phase == MonsterPouch.Gameplay.Match.MatchPhase.Menu && menuPage == "challenges") RenderPage();
            }
        }
    }
}
