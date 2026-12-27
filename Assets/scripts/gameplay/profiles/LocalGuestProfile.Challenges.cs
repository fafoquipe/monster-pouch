using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Machines;
using Newtonsoft.Json.Linq;

namespace MonsterPouch.Gameplay.Profiles
{
    // Device-local progress only. Neither the local clock, match callback nor ad DTO
    // constitutes server authority. Never connect these APIs to competitive online results.
    public static class GuestChallengePolicy
    {
        public const int RestartSaturnCost = 10, MaximumAdRestarts = 3;
        public const string ApprovalId = "local-challenge-v1";
        public const string Prefix = "local-challenge:";
        public static bool Reserved(string id) => id != null && id.StartsWith(Prefix, StringComparison.Ordinal);
        public static string EntryReceiptId(string cycle, string entry) => Prefix + "entry:" + cycle + ":" + entry;
        public static string ClaimReceiptId(string cycle, int wins) => Prefix + "claim:" + cycle + ":" + wins.ToString(CultureInfo.InvariantCulture);
        public static string EconomyRewardId(string cycle,int wins)=>"challenge-reward-v2:"+cycle+":"+wins.ToString(CultureInfo.InvariantCulture);
        public static int AdRestartsUsed(LocalGuestProfile profile, string cycle) =>
            profile?.Challenges?.FirstOrDefault(c => c.Progress.ChallengeId == cycle)?.Admissions.Count(a => a.Kind == GuestChallengeAdmissionKind.Ad) ?? 0;
        internal static bool Id(string id, int max = 48) => !string.IsNullOrWhiteSpace(id) && id.Length <= max && !id.Any(char.IsControl);
        internal static PermanentCurrency Currency(ChallengeCurrency currency) => currency == ChallengeCurrency.Earthkens ?
            PermanentCurrency.Earthcoins : currency == ChallengeCurrency.Sunkens ? PermanentCurrency.Suncoins : PermanentCurrency.Saturncoins;
        internal static PlayerMachineAmount[] Amounts(ChallengeReward reward) => new[] {
            new PlayerMachineAmount { Currency=PermanentCurrency.Earthcoins,Amount=reward.Earthkens },
            new PlayerMachineAmount { Currency=PermanentCurrency.Suncoins,Amount=reward.Sunkens },
            new PlayerMachineAmount { Currency=PermanentCurrency.Saturncoins,Amount=reward.Saturnkens }
        }.Where(a => a.Amount > 0).ToArray();
    }
    public enum GuestChallengeAdmissionKind { InitialFree, Saturn, Ad }
    public enum GuestChallengeStatus { Ready, Applied, AlreadyApplied, Closed, InsufficientFunds, Conflict, Ineligible,
        MissingProfile, RecoveryRequired, InvalidRequest, PersistenceFailed, AdPrepared, AdUnavailable, AdNotRewarded, AdLimitReached, ClockRollback }
    [Serializable] public sealed class GuestChallengeAdPreparation
    {
        public string RequestId, ChallengeId, FailedEntryId;
        public long PreparedUtcTicks;
    }
    [Serializable] public sealed class GuestChallengeAdmission
    {
        public string EntryId, FailedEntryId, ProviderId, RewardReceiptId;
        public GuestChallengeAdmissionKind Kind;
    }
    [Serializable] public sealed class GuestChallengeCycle
    {
        public long StartsUtcTicks;
        public ChallengeProgress Progress;
        public List<GuestChallengeAdmission> Admissions = new List<GuestChallengeAdmission>();
        public List<GuestChallengeAdPreparation> AdPreparations = new List<GuestChallengeAdPreparation>();
    }
    public sealed class GuestChallengeResult
    {
        public GuestChallengeStatus Status;
        public LocalGuestProfile Profile;
        public ChallengeWindow Window;
        public ChallengeProgress Progress;
        public GuestChallengeAdPreparation AdPreparation;
        public string EconomyRewardId;
        // GeneralPouches is an independent closed inventory item, separate from fixed coins.
        public ChallengeReward Reward;
        public int AdRestartsUsed;
        public string Reason;
    }
    public sealed partial class LocalGuestProfile
    {
        public List<GuestChallengeCycle> Challenges = new List<GuestChallengeCycle>();

        void ValidateChallengeWallet(GuestWalletEvent entry, Dictionary<PermanentCurrency,long> balances)
        {
            bool reserved = GuestChallengePolicy.Reserved(entry.Id) || entry.SourceId == GuestChallengePolicy.ApprovalId;
            if (!reserved && entry.Kind != GuestWalletEventKind.ChallengeRestart) return;
            if (!GuestChallengePolicy.Reserved(entry.Id) || entry.SourceId != GuestChallengePolicy.ApprovalId ||
                entry.PermanentPolicyVersion != 0 || HasMachinePayload(entry) || HasShopPayload(entry) ||
                !string.IsNullOrEmpty(entry.MapId) || !string.IsNullOrEmpty(entry.CharacterId) || !string.IsNullOrEmpty(entry.AbilityId))
                throw new InvalidDataException("Invalid local challenge wallet metadata.");
            if (entry.Kind == GuestWalletEventKind.ChallengeRestart)
            {
                balances.TryGetValue(PermanentCurrency.Saturncoins, out long available);
                if (entry.Amounts.Length != 1 || entry.Amounts[0].Currency != PermanentCurrency.Saturncoins ||
                    entry.Amounts[0].Amount != -GuestChallengePolicy.RestartSaturnCost || available < GuestChallengePolicy.RestartSaturnCost)
                    throw new InvalidDataException("Local challenge restarts require exactly ten earned Saturnkens.");
            }
            else if (entry.Kind != GuestWalletEventKind.FreeCredit)
                throw new InvalidDataException("Invalid local challenge wallet event kind.");
        }

        void ValidateChallenges()
        {
            if (Challenges == null) throw new InvalidDataException("Missing local challenge history.");
            long previous = 0;
            var expectedWallet = new HashSet<string>(StringComparer.Ordinal);
            var adReceipts = new HashSet<string>(StringComparer.Ordinal);
            var cycleIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var cycle in Challenges)
            {
                if (cycle == null || cycle.StartsUtcTicks < previous || cycle.StartsUtcTicks > DateTime.MaxValue.AddDays(-4).Ticks ||
                    cycle.Progress == null || cycle.Admissions == null || cycle.AdPreparations == null || cycle.AdPreparations.Any(p => p == null))
                    throw new InvalidDataException("Invalid local challenge cycle.");
                previous = cycle.StartsUtcTicks;
                ChallengeWindow window;
                try { window=ScheduledChallenge.ForCycle(cycle.Progress.ChallengeId); }
                catch(ArgumentException error) { throw new InvalidDataException("Invalid persisted challenge calendar.",error); }
                if(!cycleIds.Add(window.Id))throw new InvalidDataException("Duplicate challenge cycle.");
                if (window.StartsUtc.Ticks != cycle.StartsUtcTicks || cycle.Progress.ProfileId != ProfileId)
                    throw new InvalidDataException("Local challenge belongs to another identity or calendar.");
                try { ChallengeEngine.Validate(cycle.Progress, window); }
                catch (ArgumentException error) { throw new InvalidDataException("Invalid local challenge progress.", error); }
                if (cycle.Progress.Attempts.Count == 0 || cycle.Admissions.Count != cycle.Progress.Attempts.Count ||
                    cycle.Admissions.Any(a => a == null) || cycle.Admissions.Select(a => a.EntryId).Distinct().Count() != cycle.Admissions.Count ||
                    cycle.Admissions.Count(a => a.Kind == GuestChallengeAdmissionKind.Ad) > GuestChallengePolicy.MaximumAdRestarts)
                    throw new InvalidDataException("Every local challenge attempt requires one admission.");
                for (int i = 0; i < cycle.Progress.Attempts.Count; i++)
                {
                    var attempt = cycle.Progress.Attempts[i];
                    var admission = cycle.Admissions[i];
                    if (!GuestChallengePolicy.Id(admission.EntryId) || admission.EntryId != attempt.EntryId ||
                        !Enum.IsDefined(typeof(GuestChallengeAdmissionKind), admission.Kind) ||
                        (i == 0 ? admission.Kind != GuestChallengeAdmissionKind.InitialFree || !string.IsNullOrEmpty(admission.FailedEntryId) :
                            admission.Kind == GuestChallengeAdmissionKind.InitialFree || admission.FailedEntryId != cycle.Progress.Attempts[i-1].EntryId) ||
                        attempt.Payment != (admission.Kind == GuestChallengeAdmissionKind.Saturn ? ChallengeCurrency.Saturnkens : ChallengeCurrency.Earthkens))
                        throw new InvalidDataException("Invalid local challenge admission linkage.");
                    if (admission.Kind == GuestChallengeAdmissionKind.Saturn)
                    {
                        string id = GuestChallengePolicy.EntryReceiptId(window.Id, attempt.EntryId);
                        var wallet = WalletEvents.SingleOrDefault(e => e.Id == id);
                        if (wallet == null || wallet.Kind != GuestWalletEventKind.ChallengeRestart || wallet.TimestampUtc != new DateTime(attempt.EnteredUtcTicks, DateTimeKind.Utc).ToString("O", CultureInfo.InvariantCulture))
                            throw new InvalidDataException("Challenge reset and debit must commit together.");
                        expectedWallet.Add(id);
                    }
                    if (admission.Kind == GuestChallengeAdmissionKind.Ad)
                    {
                        var prepared = cycle.AdPreparations.SingleOrDefault(p => p.RequestId == attempt.EntryId);
                        if (!GuestChallengePolicy.Id(admission.ProviderId,64) || !GuestChallengePolicy.Id(admission.RewardReceiptId,160) ||
                            admission.ProviderId == GuestPouchRoomPolicy.ProvisionalResetReceiptSource || prepared == null ||
                            prepared.FailedEntryId != admission.FailedEntryId || prepared.PreparedUtcTicks > attempt.EnteredUtcTicks ||
                            !adReceipts.Add(admission.ProviderId + "\n" + admission.RewardReceiptId) ||
                            PouchRoomResets.Any(r => r.ProviderId == admission.ProviderId && r.RewardReceiptId == admission.RewardReceiptId))
                            throw new InvalidDataException("Challenge ad admission requires one distinct earned receipt and preparation.");
                    }
                    else if (!string.IsNullOrEmpty(admission.ProviderId) || !string.IsNullOrEmpty(admission.RewardReceiptId))
                        throw new InvalidDataException("A non-ad admission cannot contain an ad receipt.");
                }
                var requests = new HashSet<string>(StringComparer.Ordinal);
                foreach (var prepared in cycle.AdPreparations)
                {
                    var failed = cycle.Progress.Attempts.FirstOrDefault(a => a.EntryId == prepared?.FailedEntryId);
                    if (prepared == null || !GuestChallengePolicy.Id(prepared.RequestId) || !requests.Add(prepared.RequestId) ||
                        prepared.ChallengeId != window.Id || failed == null || failed.Losses != ScheduledChallenge.MaximumLosses ||
                        prepared.PreparedUtcTicks < failed.Matches.Last().CompletedUtcTicks || prepared.PreparedUtcTicks >= window.EndsUtc.Ticks ||
                        prepared.PreparedUtcTicks > cycle.Progress.LastMutationUtcTicks)
                        throw new InvalidDataException("Invalid local challenge ad preparation.");
                }
                foreach (int wins in cycle.Progress.ClaimedWins)
                {
                    string source=GuestChallengePolicy.EconomyRewardId(window.Id,wins);
                    var economic=EconomyRewardReceipts.SingleOrDefault(r=>r.SourceId==source);
                    if(economic!=null) {
                        var reward=ScheduledChallenge.Reward(wins);
                        RequireSourceReward(source,economic.TimestampUtc,GuestChallengePolicy.Amounts(reward),reward.GeneralPouches==1?"general":null,null);
                        if(!GuestPouchRules.Timestamp(economic.TimestampUtc,out var received)||received<window.StartsUtc||
                            received.Ticks>cycle.Progress.LastMutationUtcTicks||WalletEvents.Any(e=>e.Id==GuestChallengePolicy.ClaimReceiptId(window.Id,wins)))
                            throw new InvalidDataException("Invalid challenge reward source timing.");
                        continue;
                    }
                    string id = GuestChallengePolicy.ClaimReceiptId(window.Id,wins);
                    var wallet = WalletEvents.SingleOrDefault(e => e.Id == id);
                    if (wallet == null || wallet.Kind != GuestWalletEventKind.FreeCredit ||
                        !SameAmounts(wallet.Amounts,GuestChallengePolicy.Amounts(ScheduledChallenge.LegacyReward(wins))) ||
                        !DateTime.TryParse(wallet.TimestampUtc,CultureInfo.InvariantCulture,DateTimeStyles.RoundtripKind,out var claimed) ||
                        claimed.Kind != DateTimeKind.Utc || claimed < window.StartsUtc ||
                        claimed.Ticks > cycle.Progress.LastMutationUtcTicks)
                        throw new InvalidDataException("Challenge claim and complete deterministic bundle must commit together.");
                    expectedWallet.Add(id);
                }
            }
            if (WalletEvents.Any(e => (GuestChallengePolicy.Reserved(e.Id) || e.SourceId == GuestChallengePolicy.ApprovalId ||
                e.Kind == GuestWalletEventKind.ChallengeRestart) && !expectedWallet.Contains(e.Id)))
                throw new InvalidDataException("Orphaned local challenge wallet receipt.");
        }
    }
    public sealed partial class LocalGuestProfileStore
    {
        static void ValidateChallengePayload(JObject root, int version)
        {
            if (version < 14)
            {
                if (root["Challenges"] != null && root["Challenges"].Type != JTokenType.Null &&
                    (!(root["Challenges"] is JArray old) || old.Count != 0))
                    throw new InvalidDataException("An older guest cannot contain local challenges.");
                return;
            }
            RequireArray(root,"Challenges");
            foreach (var item in (JArray)root["Challenges"])
            {
                if (!(item is JObject cycle) || !(cycle["Progress"] is JObject progress))
                    throw new InvalidDataException("Missing local challenge progress.");
                RequireArray(cycle,"Admissions"); RequireArray(cycle,"AdPreparations");
                RequireArray(progress,"Attempts"); RequireArray(progress,"ClaimedWins");
                foreach (var itemAttempt in (JArray)progress["Attempts"])
                {
                    if (!(itemAttempt is JObject attempt)) throw new InvalidDataException("Invalid challenge attempt JSON.");
                    RequireArray(attempt,"Matches");
                }
            }
        }
    }
}
