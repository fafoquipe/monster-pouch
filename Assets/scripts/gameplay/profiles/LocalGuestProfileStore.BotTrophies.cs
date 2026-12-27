using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Progression;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
#if ERONYA_BOT_BETA
        // The match receipt identifies both wins and losses, including a zero-point loss.
        // A reused match ID with a different mode or score must never trigger a new payment.
        static GuestVendingStatus BetaResultStatus(LocalGuestProfile profile,GuestMatchVictoryRequest request,GuestWalletEvent wallet)
        {
            string id=Guid.ParseExact(request.MatchId,"N").ToString("N");
            var recorded=profile.TrophyLadder.Matches.FirstOrDefault(m=>m.Receipt.MatchId==id)?.Receipt;
            var pouch=profile.PouchVictories.FirstOrDefault(p=>string.Equals(p.MatchId,id,StringComparison.OrdinalIgnoreCase));
            if(wallet!=null&&wallet.SourceId!=GuestMatchVictoryReward.ApprovalId)return GuestVendingStatus.Conflict;
            if(recorded==null)
            {
                if(pouch!=null)return GuestVendingStatus.Conflict;
                if(wallet==null)return GuestVendingStatus.Ready;
                return request.SourceModeId=="challenge-practice"?GuestVendingStatus.AlreadyApplied:GuestVendingStatus.Conflict;
            }
            bool won=request.PlayerWins==3;
            return request.SourceModeId==GuestTrophyRules.BotMode&&
                recorded.EligibilityEvidenceId==GuestTrophyRules.BotEvidence(id,request.PlayerWins,request.OpponentWins)&&
                (wallet!=null)==won&&(pouch!=null)==won?GuestVendingStatus.AlreadyApplied:GuestVendingStatus.Conflict;
        }
        static void ApplyBetaBotResult(LocalGuestProfile profile,GuestMatchVictoryRequest request)
#else
        // Called ONLY while processing a new wallet victory under the existing profile lock.
        // A wallet receipt from before this policy must never become a new trophy award.
        static void ApplyNewBotVictoryTrophies(LocalGuestProfile profile,GuestMatchVictoryRequest request)
#endif
        {
            if(request.SourceModeId!=GuestTrophyRules.BotMode||request.TrophyPolicyId!=GuestTrophyLadder.BotPolicyId)return;
            string matchId=Guid.ParseExact(request.MatchId,"N").ToString("N");
            if(profile.TrophyLadder.Matches.Any(m=>string.Equals(m.Receipt.MatchId,matchId,StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("This victory already belongs to a trophy receipt.");
#if !ERONYA_BOT_BETA
            // Preserve the older cosmetic entitlement too (Aireola used the old 600 gate).
            // Lowering current cups can never reopen farming after any earned Aireola access.
            if(GuestTrophyLadder.ReachedBoardIds(profile.TrophyLadder).Contains("aireola"))return;
#endif
            var receipt=new TrophyMatchReceipt {
                PlayerId=profile.ProfileId,OpponentPlayerId=GuestTrophyRules.BotOpponent,MatchId=matchId,
#if ERONYA_BOT_BETA
                SourceModeId=GuestTrophyRules.BotMode,EligibilityEvidenceId=GuestTrophyRules.BotEvidence(matchId,request.PlayerWins,request.OpponentWins),
                PlayerTrophiesBefore=profile.Trophies,OpponentTrophiesBefore=0,
                Outcome=request.PlayerWins==3?TrophyMatchOutcome.Victory:TrophyMatchOutcome.Defeat,Eligibility=TrophyMatchEligibility.ApprovedLocalBot};
#else
                SourceModeId=GuestTrophyRules.BotMode,EligibilityEvidenceId=GuestTrophyRules.BotEvidence(matchId,request.OpponentWins),
                PlayerTrophiesBefore=profile.Trophies,OpponentTrophiesBefore=0,
                Outcome=TrophyMatchOutcome.Victory,Eligibility=TrophyMatchEligibility.ApprovedLocalBot};
#endif
            var result=GuestTrophyLadder.CreateEngine().Record(profile.TrophyLadder,receipt,profile.TrophyLadder.Revision);
            if(result.Status!=TrophyLadderStatus.Applied)throw new InvalidDataException("Bot trophy receipt could not be committed: "+result.Reason);
            profile.TrophyLadder=result.State;
        }
    }
}
