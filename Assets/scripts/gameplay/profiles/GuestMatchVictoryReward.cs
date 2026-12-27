using System;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Machines;

namespace MonsterPouch.Gameplay.Profiles
{
    [Serializable] public sealed class GuestMatchVictoryRequest
    {
        public string ProfileId,MatchId,SourceModeId;
        // Absent in historical journals: those still receive their original coins only.
        public string TrophyPolicyId;
        public int PlayerWins,OpponentWins;
#if ERONYA_BOT_BETA
        // UTC of the observed match end keeps the original case day across retries.
        public long CompletedUtcTicks;
#endif
    }
    public static class GuestMatchVictoryReward
    {
        public const string ApprovalId="match-victory.20-20.v1";
        const string Prefix="match-victory:";
        public static bool Reserved(string id)=>id!=null&&id.StartsWith(Prefix,StringComparison.Ordinal);
        public static bool Eligible(GuestMatchVictoryRequest r)=>r!=null&&
            Guid.TryParseExact(r.ProfileId,"N",out _)&&Guid.TryParseExact(r.MatchId,"N",out _)&&
            (string.IsNullOrEmpty(r.TrophyPolicyId)||r.TrophyPolicyId==GuestTrophyLadder.BotPolicyId)&&
            (r.SourceModeId=="bot"||r.SourceModeId=="challenge-practice")&&r.PlayerWins==3&&r.OpponentWins>=0&&r.OpponentWins<3;
#if ERONYA_BOT_BETA
        // A defeat enters only the beta journal. Eligible remains the wallet victory rule.
        internal static bool EligibleForJournal(GuestMatchVictoryRequest r)=>r!=null&&
            r.TrophyPolicyId==GuestTrophyLadder.BotPolicyId&&r.CompletedUtcTicks>=0&&r.CompletedUtcTicks<=DateTime.MaxValue.Ticks&&
            (Eligible(r)||r.SourceModeId==GuestTrophyRules.BotMode&&r.OpponentWins==3&&
                GuestTrophyRules.CompleteScore(r.PlayerWins,r.OpponentWins)&&
                Guid.TryParseExact(r.ProfileId,"N",out _)&&GuestTrophyRules.ValidMatchId(r.MatchId));
#endif
        // Mode is deliberately absent: one session cannot earn twice by changing its label.
        public static string ReceiptId(string matchId)=>Prefix+Guid.ParseExact(matchId,"N").ToString("N");
        internal static PlayerMachineAmount[] Amounts()=>new[]{
            new PlayerMachineAmount{Currency=PermanentCurrency.Earthcoins,Amount=20},
            new PlayerMachineAmount{Currency=PermanentCurrency.Suncoins,Amount=20}};
        internal static void ValidateReceipt(GuestWalletEvent entry)
        {
            if(!Reserved(entry.Id)&&entry.SourceId!=ApprovalId)return;
            if(!Reserved(entry.Id)||!Guid.TryParseExact(entry.Id.Substring(Prefix.Length),"N",out var matchId)||
                entry.Id!=ReceiptId(matchId.ToString("N"))||entry.SourceId!=ApprovalId||
                entry.Kind!=GuestWalletEventKind.FreeCredit||!LocalGuestProfile.SameAmounts(Amounts(),entry.Amounts)||
                entry.Amounts.Length!=2||entry.PermanentPolicyVersion!=0)
                throw new InvalidDataException("Invalid match-victory currency receipt.");
        }
    }
}
