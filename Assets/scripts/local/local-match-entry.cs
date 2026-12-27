using System.Collections;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        bool enteringOfflineMatch;
        MatchEntryLoadingScreen offlineEntryScreen;
        void DisposeMatchEntryPresentation()
        {
            roomView=null;
            if(offlineEntryScreen!=null)offlineEntryScreen.Dismiss();
            offlineEntryScreen=null;enteringOfflineMatch=false;
            DismissAutomaticDuelLoading();
        }
        IEnumerator EnterOfflineMatchWithLoading(System.Action onPrepared=null)
        {
            if(enteringOfflineMatch||Match==null||Match.IsOnline||Match.OnlineAdmissionPrepared||Match.Phase!=MatchPhase.Menu)yield break;
            if(online!=null&&(online.DuelPending||online.Active||online.Busy))yield break;
            enteringOfflineMatch=true;
            if(errorNotice!=null)errorNotice.gameObject.SetActive(false);
            var screen=MatchEntryLoadingScreen.Show(GameText.Spanish?"Cargando partida…":"Loading match…");
            offlineEntryScreen=screen;
            double shownAt=Time.realtimeSinceStartupAsDouble;
            try
            {
                // Submit artwork first, create the board, then submit the prepared view.
                yield return null;yield return new WaitForEndOfFrame();
                var availability=ServiceEntryGuard.VerifyAsync();
                while(!availability.IsCompleted)yield return null;
                if(!availability.IsCompletedSuccessfully||!availability.Result)yield break;
#if ERONYA_BOT_BETA
                if(!ChallengePracticeBattleActive)
                {
                    if(screen==null||screen!=MatchEntryLoadingScreen.Current)yield break;
                    yield return PresentBetaVersus(screen);
                    if(screen==null||screen!=MatchEntryLoadingScreen.Current)yield break;
                }
#endif
                // Keep fast local entries perceptible, before starting the preparation clock.
                float minimumRemaining=MatchEntryLoadingScreen.OfflineMinimumVisibleSeconds-(float)(Time.realtimeSinceStartupAsDouble-shownAt);
                if(minimumRemaining>0)yield return new WaitForSecondsRealtime(minimumRemaining);
                if(Match==null || Match.Phase!=MatchPhase.Menu || Match.IsOnline || Match.OnlineAdmissionPrepared)yield break;
                if(online!=null&&(online.DuelPending||online.Active||online.Busy))yield break;
                if(!ServiceEntryGuard.StillPermitted)yield break;
                bool loaded=false;
                try{loaded=Match.StartMatch(chosen,chosenWhelps,localMap:CardTableTheme.MapId(CardTableTheme.Current));}
                catch(System.Exception error){Debug.LogWarning("Offline view preparation failed: "+error.GetType().Name);}
                if(!loaded)
                {
                    if(Match.Phase!=MatchPhase.Menu)Match.Menu();
                    screen.Dismiss();screen=null;RenderPage();
                    var box=RoomModal("Match loading failed",GameText.Spanish?"NO SE PUDO INICIAR":"COULD NOT START",290,380,CloseModal);
                    Label(box,GameText.Spanish?"No se pudo preparar la partida. Revisa tu equipo y vuelve a intentarlo.":
                        "The match could not be prepared. Check your team and try again.",new Rect(24,90,444,120),23,Color.white);
                    GameButton(box,GameText.Spanish?"CONTINUAR":"CONTINUE",new Rect(84,232,324,68),CloseModal,true,25);
                    yield break;
                }
                onPrepared?.Invoke();
                yield return null;
                yield return screen.FadeToPreparedMatch();
            }
            finally{enteringOfflineMatch=false;if(screen!=null)screen.Dismiss();offlineEntryScreen=null;}
        }
        void ShowAuthoritativeMatchResult(OnlineServerResult result)
        {
            if(online==null||!TryDescribeAuthoritativeResult(result,online.LastServerLocalSeat,out string title,out string detail))return;
            string receiptKey=result.matchId+":"+result.epoch+":"+result.awards[0].userId;
            if(!shownServerRewardResults.Add(receiptKey))return;
            if(online.AwaitingResultDismissal && Match!=null && Match.Phase==MatchPhase.MatchResult && page!=null)
            {
                if(roundTransitionRoot==null||!roundTransitionRoot.gameObject.activeInHierarchy)RenderRoundTransition();
                if(roundResultTitle!=null)roundResultTitle.text=title;
                UpdateFinalMatchRewards();
                bool won=result.awards[0].outcome=="victory";
                finalResultConfettiAllowed=won;
                if(won)
                {
                    if(victoryConfettiGroup==null)CreateVictoryConfetti();
                    float age=Match.RoundResultElapsed-Match.RoundStampStartTime-RoundHudSettings.StampDuration;
                    if(age>=RoundHudSettings.ConfettiDuration-Mathf.Min(1.2f,RoundHudSettings.ConfettiDuration*.5f))
                        age=0;
                    // Transfer the existing burst to a visual clock even if the
                    // online presentation clock has already stopped at its threshold.
                    victoryConfettiRestartAt=Time.unscaledTime-age;
                }
                UpdateRoundTransition();
                return;
            }
            var box=RoomModal("Server match result",title,290,380,CloseModal);
            var close=box.GetComponentInChildren<UnityEngine.UI.Button>();
            if(close!=null)close.gameObject.SetActive(false);
            RenderMatchRewardIcons(box,new Rect(24,82,444,138),MatchRewardSummary.FromAuthoritative(result,online.LastServerLocalSeat));
            GameButton(box,GameText.Spanish?"VOLVER":"BACK",new Rect(84,232,324,68),()=>{
                CloseModal();if(online.AwaitingResultDismissal)online.DismissServerResult();
            },true,25);
        }
        public static bool TryDescribeAuthoritativeResult(OnlineServerResult result,int localSeat,out string title,out string detail)
        {
            title=detail=null;
            // The public receipt contains only THIS player's award. Its index is
            // always zero, including the red seat; opponent balances stay private.
            if(result?.users==null||result.users.Length!=2||localSeat<0||localSeat>1||
                result.awards==null||result.awards.Length!=1)return false;
            var award=result.awards[0];
            if(award==null||string.IsNullOrEmpty(award.userId)||award.userId!=result.users[localSeat]||
                (award.outcome!="victory"&&award.outcome!="defeat"&&award.outcome!="no_contest"))return false;
            title=award.outcome=="victory"?(GameText.Spanish?"VICTORIA":"VICTORY"):
                award.outcome=="defeat"?(GameText.Spanish?"DERROTA":"DEFEAT"):(GameText.Spanish?"PARTIDA FINALIZADA":"MATCH FINISHED");
            detail=(GameText.Spanish?"Copas: ":"Trophies: ")+MatchRewardSummary.Signed(award.delta);
            if(award.earthkensDelta>0)detail+="\nEarthkens: +"+award.earthkensDelta;
            if(award.sunkensDelta>0)detail+="\nSunkens: +"+award.sunkensDelta;
            return true;
        }
    }
}
