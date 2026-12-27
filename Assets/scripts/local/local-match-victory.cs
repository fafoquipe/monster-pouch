using System;
using System.Collections;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Match;
using MonsterPouch.Gameplay.Profiles;
using UnityEngine;

namespace MonsterPouch.Local
{
    public sealed partial class LocalGameUI
    {
        sealed class PendingMatchVictory
        {
            public LocalGuestProfileStore Store;
            public GuestMatchVictoryRequest Request;
        }
        readonly List<PendingMatchVictory> pendingMatchVictoryAwards=new List<PendingMatchVictory>();
        readonly HashSet<string> observedMatchVictoryAwards=new HashSet<string>(StringComparer.Ordinal);
        string matchVictorySession,matchVictoryProfile,matchVictoryMode;
        LocalGuestProfileStore matchVictoryStore;
        LocalGuestProfileStore matchVictoryCheckedStore;
        bool matchVictoryJournalRetry;
        bool matchVictoryRetryScheduled;

        void UpdateMatchVictoryRewards()
        {
            if(Match==null)return;
            // Bind identity/store at the start, before any result. A restored history or
            // a foreign account cannot become a new earned victory by opening a screen.
            if(Match.Phase==MatchPhase.Preparation&&!Match.IsOnline&&!Match.IsTraining&&Match.WinsToWin==3&&
                guestProfileStore!=null&&guestProfileError==null&&guestProfile!=null&&matchVictorySession!=Match.SessionId)
            {
                matchVictorySession=Match.SessionId;matchVictoryProfile=guestProfile.ProfileId;
                matchVictoryMode=ChallengePracticeBattleActive?"challenge-practice":"bot";
                matchVictoryStore=guestProfileStore;
#if !ERONYA_BOT_BETA
                mikoLockedAtEntry=matchVictoryMode=="bot"&&!guestProfile.CanPlayMiko();
#endif
            }
            if(Match.Phase==MatchPhase.MatchResult&&!Match.IsOnline&&!Match.IsTraining&&Match.WinsToWin==3&&
#if ERONYA_BOT_BETA
                ((Match.PlayerWins==3&&Match.BotWins>=0&&Match.BotWins<3)||
                 (matchVictoryMode=="bot"&&Match.BotWins==3&&Match.PlayerWins>=0&&Match.PlayerWins<3))&&
                Match.SessionId==matchVictorySession&&guestProfileStore==matchVictoryStore&&
#else
                Match.PlayerWins==3&&Match.BotWins>=0&&Match.BotWins<3&&Match.SessionId==matchVictorySession&&
#endif
                matchVictoryStore!=null&&guestProfile?.ProfileId==matchVictoryProfile&&observedMatchVictoryAwards.Add(Match.SessionId))
                pendingMatchVictoryAwards.Add(new PendingMatchVictory{Store=matchVictoryStore,Request=new GuestMatchVictoryRequest{
                    ProfileId=matchVictoryProfile,MatchId=Match.SessionId,SourceModeId=matchVictoryMode,TrophyPolicyId=GuestTrophyLadder.BotPolicyId,
#if ERONYA_BOT_BETA
                    CompletedUtcTicks=DateTime.UtcNow.Ticks,
#endif
                    PlayerWins=Match.PlayerWins,OpponentWins=Match.BotWins}});
            if(Match.Phase==MatchPhase.Menu)
            {matchVictorySession=matchVictoryProfile=matchVictoryMode=null;matchVictoryStore=null;}
            RetryMatchVictoryRewards();
        }
        void RetryMatchVictoryRewards()
        {
            TryMatchVictoryRewardsOnce();
            if(!matchVictoryRetryScheduled&&(pendingMatchVictoryAwards.Count>0||matchVictoryJournalRetry))
            {
                matchVictoryRetryScheduled=true;
                StartCoroutine(RetryMatchVictoryAfterStorageFailure());
            }
        }
        IEnumerator RetryMatchVictoryAfterStorageFailure()
        {
            yield return new WaitForSecondsRealtime(3);
            matchVictoryRetryScheduled=false;
            RetryMatchVictoryRewards();
        }
        void TryMatchVictoryRewardsOnce()
        {
            if(matchVictoryCheckedStore!=guestProfileStore)
            {matchVictoryCheckedStore=guestProfileStore;matchVictoryJournalRetry=true;}
            // Persist the completion before applying the wallet receipt. Once journaled,
            // a fresh scene/store can retry without live Match state or old XP history.
#if ERONYA_BOT_BETA
            // Ordered retry matters when a defeat crosses a stage boundary.
            while(pendingMatchVictoryAwards.Count>0)
#else
            for(int i=pendingMatchVictoryAwards.Count-1;i>=0;i--)
#endif
            {
#if ERONYA_BOT_BETA
                const int i=0;
                var pending=pendingMatchVictoryAwards[i];
#else
                var pending=pendingMatchVictoryAwards[i];
#endif
                try
                {
                    var queued=pending.Store.QueueMatchVictory(pending.Request);
#if ERONYA_BOT_BETA
                    if(queued.Status!=GuestVendingStatus.Ready&&queued.Status!=GuestVendingStatus.AlreadyApplied)return;
                    var applied=pending.Store.RetryMatchVictoryRewards(pending.Request.ProfileId,Match.Config);
                    if(applied.Status!=GuestVendingStatus.Committed&&applied.Status!=GuestVendingStatus.AlreadyApplied)return;
#else
                    if(queued.Status!=GuestVendingStatus.Ready&&queued.Status!=GuestVendingStatus.AlreadyApplied)continue;
                    var applied=pending.Store.RetryMatchVictoryRewards(pending.Request.ProfileId,Match?.Config);
                    if(applied.Status!=GuestVendingStatus.Committed&&applied.Status!=GuestVendingStatus.AlreadyApplied)continue;
#endif
                    ApplyMatchVictoryProfile(applied);pendingMatchVictoryAwards.RemoveAt(i);
                    if(pending.Store==guestProfileStore)matchVictoryJournalRetry=false;
                }
#if ERONYA_BOT_BETA
                catch(Exception error) when(VendingStorageError(error)){return;}
#else
                catch(Exception error) when(VendingStorageError(error)){ }
#endif
            }
            if(!matchVictoryJournalRetry||guestProfileStore==null||guestProfile==null||guestProfileError!=null)return;
            try
            {
#if ERONYA_BOT_BETA
                var applied=guestProfileStore.RetryMatchVictoryRewards(guestProfile.ProfileId,Match.Config);
#else
                var applied=guestProfileStore.RetryMatchVictoryRewards(guestProfile.ProfileId,Match?.Config);
#endif
                ApplyMatchVictoryProfile(applied);
                if(applied.Status==GuestVendingStatus.Committed||applied.Status==GuestVendingStatus.AlreadyApplied)matchVictoryJournalRetry=false;
            }
            catch(Exception error) when(VendingStorageError(error)){ }
        }
        void ApplyMatchVictoryProfile(GuestVendingResult result)
        {
            if(result.Profile!=null&&result.Profile.ProfileId==guestProfile?.ProfileId&&result.Profile.Revision!=guestProfile.Revision)
            {guestProfile=result.Profile;RefreshTrophyBoardAccess();if(Match!=null&&Match.Phase==MatchPhase.Menu)rebuild=true;}
        }
    }
}
