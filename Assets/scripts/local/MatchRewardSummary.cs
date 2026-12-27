using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using MonsterPouch.Gameplay.Profiles;

namespace MonsterPouch.Local
{
    // Read-only projection of committed receipts for ONE profile and ONE match.
    // Rendering/reopening this summary never calls a grant, a roll, or a save.
    public sealed class MatchRewardSummary
    {
        public long TrophyDelta { get; private set; }
        public long Earthkens { get; private set; }
        public long Sunkens { get; private set; }
        public long Saturnkens { get; private set; }
        public int Cases { get; private set; }
        public bool Pending { get; private set; }

        public static MatchRewardSummary FromAuthoritative(OnlineServerResult result, int localSeat)
        {
            if (result?.users == null || result.users.Length != 2 || localSeat < 0 || localSeat > 1 ||
                result.awards == null || result.awards.Length != 1) return null;
            var award = result.awards[0];
            if (award == null || string.IsNullOrEmpty(award.userId) || award.userId != result.users[localSeat] ||
                (award.outcome != "victory" && award.outcome != "defeat" && award.outcome != "no_contest")) return null;
            return new MatchRewardSummary { TrophyDelta = award.delta,
                Earthkens = Math.Max(0, award.earthkensDelta), Sunkens = Math.Max(0, award.sunkensDelta) };
        }

        public static MatchRewardSummary FromGuest(LocalGuestProfile profile, string profileId, string matchId, bool pending = false)
        {
            var summary = new MatchRewardSummary { Pending = pending };
            if (profile == null || profile.ProfileId != profileId || !Guid.TryParseExact(matchId, "N", out var parsed)) return summary;
            string normalized = parsed.ToString("N"), receiptId = GuestMatchVictoryReward.ReceiptId(normalized);
            var currency = profile.WalletEvents?.FirstOrDefault(e => e != null && e.Id == receiptId &&
                e.SourceId == GuestMatchVictoryReward.ApprovalId && e.Kind == GuestWalletEventKind.FreeCredit);
            if (currency?.Amounts != null)
                foreach (var amount in currency.Amounts.Where(a => a != null && a.Amount > 0).GroupBy(a => a.Currency))
                {
                    long total = amount.Sum(a => a.Amount);
                    switch (amount.Key)
                    {
                        case PermanentCurrency.Earthcoins: summary.Earthkens = total; break;
                        case PermanentCurrency.Suncoins: summary.Sunkens = total; break;
                        case PermanentCurrency.Saturncoins: summary.Saturnkens = total; break;
                    }
                }
            var trophy = profile.TrophyLadder?.Matches?.FirstOrDefault(m => m?.Receipt != null &&
                m.Receipt.PlayerId == profileId && string.Equals(m.Receipt.MatchId, normalized, StringComparison.OrdinalIgnoreCase));
            summary.TrophyDelta = trophy?.AppliedDelta ?? 0;
            summary.Cases = profile.PouchVictories?.Where(r => r != null &&
                string.Equals(r.MatchId, normalized, StringComparison.OrdinalIgnoreCase) && r.Status == GuestPouchRoomStatus.Granted &&
                !string.IsNullOrEmpty(r.PouchId) && profile.Pouches?.Any(p => p.Id == r.PouchId) == true)
                .Select(r => r.PouchId).Distinct(StringComparer.Ordinal).Count() ?? 0;
            return summary;
        }
        public string Describe(bool spanish)
        {
            var rows = new List<string> { (spanish ? "Copas: " : "Trophies: ") + (Pending ? "…" : Signed(TrophyDelta)) };
            if (Earthkens > 0) rows.Add("Earthkens: +" + Earthkens.ToString(CultureInfo.InvariantCulture));
            if (Sunkens > 0) rows.Add("Sunkens: +" + Sunkens.ToString(CultureInfo.InvariantCulture));
            if (Saturnkens > 0) rows.Add("Saturnkens: +" + Saturnkens.ToString(CultureInfo.InvariantCulture));
            if (Cases > 0) rows.Add((spanish ? "Estuches: +" : "Cases: +") + Cases.ToString(CultureInfo.InvariantCulture));
            if (Pending) rows.Add(spanish ? "Guardando premios…" : "Saving rewards…");
            return string.Join("\n", rows);
        }
        public static string Signed(long amount) => (amount > 0 ? "+" : "") + amount.ToString(CultureInfo.InvariantCulture);
    }
}
