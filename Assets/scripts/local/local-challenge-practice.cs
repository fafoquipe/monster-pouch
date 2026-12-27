using System.Collections;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Match;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        ChallengePracticeRun challengePractice;
        bool challengePracticeBattle;
        string challengePracticeProfile;
        string challengePracticeSession;
        // Stays true throughout MatchResult, including repeated Changed events.
        public bool ChallengePracticeBattleActive => challengePracticeBattle;
        ChallengePracticeRun CurrentChallengePractice
        {
            get
            {
                var profile = guestProfile?.ProfileId;
                if (string.IsNullOrWhiteSpace(profile)) return null;
                if (challengePractice == null || challengePractice.ProfileId != profile)
                    challengePractice = new ChallengePracticeRun(profile);
                return challengePractice;
            }
        }
        async void StartChallengePractice()
        {
            if (challengePracticeBattle || enteringOfflineMatch || challengeRequestPending || Match == null ||
                Match.Phase != MatchPhase.Menu || Match.IsOnline || Match.OnlineAdmissionPrepared ||
                online != null && (online.Active || online.Busy || online.DuelPending)) return;
            if(!await ServiceEntryGuard.VerifyAsync())return;
            if(this==null||Match==null||Match.Phase!=MatchPhase.Menu)return;
            if (challengeRestartBusy||!PrepareLocalChallengeBattle())return;
            if (!PrepareCurrentDeckForMatch()) { RenderPage(); return; }
            var run = CurrentChallengePractice;
            if (run == null) return;
            challengePracticeProfile = run.ProfileId;
            challengePracticeSession = null;
            // Close reward capture BEFORE StartMatch emits Changed.
            challengePracticeBattle = true;
            SelectedId = null; CloseModal();
            StartCoroutine(EnterChallengePractice());
        }
        IEnumerator EnterChallengePractice()
        {
            yield return EnterOfflineMatchWithLoading();
            if (Match == null || Match.Phase == MatchPhase.Menu)
            { challengePracticeBattle = false; challengePracticeProfile = null; challengePracticeSession = null; }
        }
        // Called FIRST by UpdateProgression, ahead of all reward capture.
        void ObserveChallengePractice()
        {
            if (!challengePracticeBattle || Match == null) return;
            if (Match.Phase == MatchPhase.Menu)
            {
                // Leaving a started duel counts as a loss; a settled result is deduplicated.
                if (guestProfile?.ProfileId == challengePracticeProfile && challengePracticeSession != null)
                    QueueLocalChallengeOutcome(false);
                challengePracticeBattle = false; challengePracticeProfile = null; challengePracticeSession = null;
                menuPage = "challenges";
                return;
            }
            if (Match.Phase == MatchPhase.Preparation && challengePracticeSession == null && !Match.IsOnline && !Match.IsTraining)
            {challengePracticeSession = Match.SessionId;challengeBattleStartedUtc=System.DateTime.UtcNow;}
            if (Match.Phase != MatchPhase.MatchResult || Match.IsOnline || Match.IsTraining ||
                Match.WinsToWin != 3 || guestProfile?.ProfileId != challengePracticeProfile) return;
            bool won = Match.PlayerWins == 3 && Match.BotWins >= 0 && Match.BotWins < 3;
            bool lost = Match.BotWins == 3 && Match.PlayerWins >= 0 && Match.PlayerWins < 3;
            if ((won || lost) && Match.SessionId == challengePracticeSession)
                QueueLocalChallengeOutcome(won);
        }
    }
}
