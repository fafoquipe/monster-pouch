using System;
using System.Linq;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        GuestChallengeResult localChallengeState;
        bool localChallengeReady;
        string localChallengeCycle,localChallengeEntry;
        string challengeBattleCycle,challengeBattleEntry;
        DateTime challengeBattleStartedUtc;
        LocalGuestProfileStore challengeBattleStore;
        string challengeRecordedSession;
        PendingChallengeOutcome pendingChallengeOutcome;

        sealed class PendingChallengeOutcome
        {
            public LocalGuestProfileStore Store;
            public string Profile,Cycle,Entry,Match;
            public DateTime Started,Completed;
            public bool Won;
        }

        void ApplyLocalChallengeState(GuestChallengeResult result)
        {
            if(result==null||result.Profile==null||result.Profile.ProfileId!=guestProfile?.ProfileId)return;
            guestProfile=result.Profile;
            localChallengeState=result;
            string cycle=result.Window?.Id,entry=result.Progress?.Current?.EntryId;
            if(challengePractice==null||challengePractice.ProfileId!=guestProfile.ProfileId||
                // The first free admission belongs to the already displayed empty run.
                // Keep its identity so returning with the first loss animates that life.
                localChallengeCycle!=cycle||localChallengeEntry!=null&&localChallengeEntry!=entry)
                challengePractice=new ChallengePracticeRun(guestProfile.ProfileId);
            localChallengeCycle=cycle;localChallengeEntry=entry;
            if(result.Progress?.Current!=null)
                foreach(var match in result.Progress.Current.Matches)
                    challengePractice.Record(guestProfile.ProfileId,match.Id,match.Won);
        }

        bool ReloadLocalChallengeState()
        {
            localChallengeReady=false;
            if(ChallengeService!=null||guestProfileStore==null||guestProfile==null)return false;
            try
            {
                var result=guestProfileStore.ReadChallenge(guestProfile.ProfileId,DateTime.UtcNow);
                ApplyLocalChallengeState(result);
                localChallengeReady=result.Status==GuestChallengeStatus.Ready;
                if(!localChallengeReady)challengeNotice=LocalChallengeStatusText(result.Status);
            }
            catch(Exception error) when(VendingStorageError(error))
            {challengeNotice=GameText.Spanish?"No se pudo leer el desafío. Inténtalo de nuevo.":"Couldn't read the challenge. Please retry.";}
            return localChallengeReady;
        }

        bool CommitLocalChallenge(Func<GuestChallengeResult> operation,out GuestChallengeResult result)
        {
            result=null;
            try
            {
                result=operation();ApplyLocalChallengeState(result);
                if(result.Status==GuestChallengeStatus.Applied||result.Status==GuestChallengeStatus.AlreadyApplied||result.Status==GuestChallengeStatus.AdPrepared)
                {challengeNotice=null;return true;}
                challengeNotice=LocalChallengeStatusText(result.Status);
            }
            catch(Exception error) when(VendingStorageError(error))
            {challengeNotice=GameText.Spanish?"No se pudo guardar. Inténtalo de nuevo.":"Couldn't save. Please retry.";}
            return false;
        }

        string LocalChallengeStatusText(GuestChallengeStatus status)
        {
            switch(status)
            {
                case GuestChallengeStatus.InsufficientFunds:return GameText.Spanish?"No tienes suficientes Saturnkens.":"Not enough Saturnkens.";
                case GuestChallengeStatus.AdLimitReached:return GameText.Spanish?"Ya usaste los 3 anuncios de este desafío.":"All 3 ads for this challenge have been used.";
                case GuestChallengeStatus.AdUnavailable:return GameText.Spanish?"No hay anuncios disponibles.":"No ads available.";
                case GuestChallengeStatus.AdNotRewarded:return GameText.Spanish?"Completa el anuncio para reiniciar.":"Complete the ad to restart.";
                case GuestChallengeStatus.Closed:return GameText.Spanish?"Este desafío ha terminado.":"This challenge has ended.";
                case GuestChallengeStatus.Conflict:return GameText.Spanish?"El desafío cambió. Vuelve a intentarlo.":"The challenge changed. Please retry.";
                default:return GameText.Spanish?"No se pudo confirmar. Inténtalo de nuevo.":"Couldn't confirm. Please retry.";
            }
        }

        bool PrepareLocalChallengeBattle()
        {
            RetryPendingChallengeOutcome();
            if(pendingChallengeOutcome!=null||!ReloadLocalChallengeState()){RenderPage();return false;}
            var state=localChallengeState;
            if(state.Progress?.Current?.Losses>=ScheduledChallenge.MaximumLosses){ShowChallengeRestart();return false;}
            if(state.Progress?.BestWins>=ScheduledChallenge.RequiredWins)
            {ShowLobbyNotice(GameText.Spanish?"DESAFÍO COMPLETADO":"CHALLENGE COMPLETED",GameText.Spanish?"Ya ganaste las 12 batallas.":"You already won all 12 battles.");return false;}
            if(state.Window.Phase!=ChallengePhase.Active)
            {challengeNotice=LocalChallengeStatusText(GuestChallengeStatus.Closed);RenderPage();return false;}
            if(state.Progress?.Current==null&&!CommitLocalChallenge(()=>guestProfileStore.EnsureInitialChallengeEntry(
                guestProfile.ProfileId,state.Window.Id,"initial:"+state.Window.Id,DateTime.UtcNow),out _))
            {RenderPage();return false;}
            challengeBattleStore=guestProfileStore;challengeBattleCycle=localChallengeState.Window.Id;
            challengeBattleEntry=localChallengeState.Progress.Current.EntryId;
            challengeRecordedSession=null;
            return true;
        }

        void QueueLocalChallengeOutcome(bool won)
        {
            if(challengePracticeSession==null||challengeRecordedSession==challengePracticeSession||challengeBattleStore==null||challengeBattleEntry==null)return;
            challengeRecordedSession=challengePracticeSession;
            if(pendingChallengeOutcome==null)pendingChallengeOutcome=new PendingChallengeOutcome{
                Store=challengeBattleStore,Profile=challengePracticeProfile,Cycle=challengeBattleCycle,Entry=challengeBattleEntry,
                Match=challengePracticeSession,Started=challengeBattleStartedUtc,Completed=DateTime.UtcNow,Won=won};
            RetryPendingChallengeOutcome();
        }
        void RetryPendingChallengeOutcome()
        {
            var pending=pendingChallengeOutcome;if(pending==null)return;
            try
            {
                var result=pending.Store.RecordLocalChallengeResult(pending.Profile,pending.Cycle,pending.Entry,pending.Match,
                    pending.Started,pending.Completed,pending.Won,DateTime.UtcNow);
                if(result.Status==GuestChallengeStatus.Applied||result.Status==GuestChallengeStatus.AlreadyApplied)
                {
                    pendingChallengeOutcome=null;
                    if(guestProfileStore==pending.Store&&guestProfile?.ProfileId==pending.Profile)ApplyLocalChallengeState(result);
                    return;
                }
                if(result.Status==GuestChallengeStatus.Closed||result.Status==GuestChallengeStatus.Ineligible||result.Status==GuestChallengeStatus.Conflict)
                {pendingChallengeOutcome=null;challengeNotice=LocalChallengeStatusText(result.Status);return;}
            }
            catch(Exception error) when(VendingStorageError(error)){}
            challengeNotice=GameText.Spanish?"Guardando el resultado…":"Saving the result…";
            if(!IsInvoking(nameof(RetryPendingChallengeOutcome)))
                Invoke(nameof(RetryPendingChallengeOutcome),3);
        }
    }
}
