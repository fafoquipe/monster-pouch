using System;
using System.Globalization;
using System.IO;
using System.Linq;
using MonsterPouch.Gameplay.Challenges;
using MonsterPouch.Gameplay.Machines;

namespace MonsterPouch.Gameplay.Profiles
{
    public sealed partial class LocalGuestProfileStore
    {
        /// <summary>Pure read. A missing current cycle has Ready status and null Progress.</summary>
        public GuestChallengeResult ReadChallenge(string expectedProfileId, DateTime utc)
        {
            using (Lock())
            {
                var gate = ChallengeGate(expectedProfileId,null,utc,out var profile,out var window,out var cycle);
                return ChallengeResult(gate,profile,window,cycle);
            }
        }

        /// <summary>Call only on an explicit first Battle action, never from rendering.</summary>
        public GuestChallengeResult EnsureInitialChallengeEntry(string expectedProfileId, string challengeId, string requestId, DateTime utc)
        {
            if (!GuestChallengePolicy.Id(challengeId,120) || !GuestChallengePolicy.Id(requestId)) return ChallengeResult(GuestChallengeStatus.InvalidRequest);
            using (Lock())
            {
                var gate = ChallengeGate(expectedProfileId,challengeId,utc,out var profile,out var window,out var cycle);
                if (gate != GuestChallengeStatus.Ready) return ChallengeResult(gate,profile,window,cycle);
                if (cycle != null)
                    return ChallengeResult(cycle.Admissions[0].EntryId == requestId ? GuestChallengeStatus.AlreadyApplied : GuestChallengeStatus.Ineligible,profile,window,cycle);
                return AdmitChallenge(profile,window,null,requestId,null,GuestChallengeAdmissionKind.InitialFree,utc);
            }
        }

        public GuestChallengeResult RestartChallengeWithSaturn(string expectedProfileId, string challengeId,
            string failedEntryId, string requestId, DateTime utc)
        {
            if (!GuestChallengePolicy.Id(challengeId,120) || !GuestChallengePolicy.Id(requestId) || !GuestChallengePolicy.Id(failedEntryId))
                return ChallengeResult(GuestChallengeStatus.InvalidRequest);
            using (Lock())
            {
                var gate = ChallengeGate(expectedProfileId,challengeId,utc,out var profile,out var window,out var cycle);
                if (gate != GuestChallengeStatus.Ready) return ChallengeResult(gate,profile,window,cycle);
                var previous = cycle?.Admissions.FirstOrDefault(a => a.EntryId == requestId);
                if (previous != null) return ChallengeResult(previous.Kind == GuestChallengeAdmissionKind.Saturn && previous.FailedEntryId == failedEntryId ?
                    GuestChallengeStatus.AlreadyApplied : GuestChallengeStatus.Conflict,profile,window,cycle);
                // An ad request cannot be converted into a payment with the same id.
                if (cycle?.AdPreparations.Any(p => p.RequestId == requestId) == true)
                    return ChallengeResult(GuestChallengeStatus.Conflict,profile,window,cycle);
                gate = CanRestartChallenge(cycle,failedEntryId,window,utc);
                if (gate != GuestChallengeStatus.Ready) return ChallengeResult(gate,profile,window,cycle);
                if (profile.FreeBalance(PermanentCurrency.Saturncoins) < GuestChallengePolicy.RestartSaturnCost)
                    return ChallengeResult(GuestChallengeStatus.InsufficientFunds,profile,window,cycle);
                return AdmitChallenge(profile,window,cycle,requestId,failedEntryId,GuestChallengeAdmissionKind.Saturn,utc);
            }
        }

        /// <summary>Save the target failed attempt before opening a real rewarded video.</summary>
        public GuestChallengeResult PrepareChallengeRestartAd(string expectedProfileId, string challengeId,
            string failedEntryId, string requestId, DateTime utc)
        {
            if (!GuestChallengePolicy.Id(challengeId,120) || !GuestChallengePolicy.Id(requestId) || !GuestChallengePolicy.Id(failedEntryId))
                return ChallengeResult(GuestChallengeStatus.InvalidRequest);
            using (Lock())
            {
                var gate = ChallengeGate(expectedProfileId,challengeId,utc,out var profile,out var window,out var cycle);
                if (gate != GuestChallengeStatus.Ready) return ChallengeResult(gate,profile,window,cycle);
                var admitted = cycle?.Admissions.FirstOrDefault(a => a.EntryId == requestId);
                if (admitted != null) return ChallengeResult(admitted.Kind == GuestChallengeAdmissionKind.Ad && admitted.FailedEntryId == failedEntryId ?
                    GuestChallengeStatus.AlreadyApplied : GuestChallengeStatus.Conflict,profile,window,cycle);
                gate = CanRestartChallenge(cycle,failedEntryId,window,utc);
                if (gate != GuestChallengeStatus.Ready) return ChallengeResult(gate,profile,window,cycle);
                if (GuestChallengePolicy.AdRestartsUsed(profile,challengeId) >= GuestChallengePolicy.MaximumAdRestarts)
                    return ChallengeResult(GuestChallengeStatus.AdLimitReached,profile,window,cycle);
                var prepared = cycle.AdPreparations.FirstOrDefault(p => p.RequestId == requestId);
                if (prepared != null) return ChallengeResult(prepared.FailedEntryId == failedEntryId ? GuestChallengeStatus.AdPrepared :
                    GuestChallengeStatus.Conflict,profile,window,cycle,prepared);
                var next = CloneVending(profile);
                var target = FindChallengeCycle(next,challengeId);
                prepared = new GuestChallengeAdPreparation { RequestId=requestId,ChallengeId=challengeId,
                    FailedEntryId=failedEntryId,PreparedUtcTicks=utc.Ticks };
                target.AdPreparations.Add(prepared); target.Progress.LastMutationUtcTicks=utc.Ticks;
                return CommitChallenge(profile,next,window,GuestChallengeStatus.AdPrepared,prepared);
            }
        }

        /// <summary>Only the SDK earned-reward callback may supply RewardEarned.
        /// This local receipt is not server-side ad verification.</summary>
        public GuestChallengeResult CompleteChallengeRestartAd(string expectedProfileId, string challengeId,
            GuestPouchResetAdResult adResult, DateTime utc)
        {
            if (!GuestChallengePolicy.Id(challengeId,120) || adResult == null || !GuestChallengePolicy.Id(adResult.RequestId) ||
                !Enum.IsDefined(typeof(GuestPouchResetAdOutcome),adResult.Outcome) ||
                adResult.Outcome == GuestPouchResetAdOutcome.RewardEarned &&
                (!GuestChallengePolicy.Id(adResult.ProviderId,64) || !GuestChallengePolicy.Id(adResult.RewardReceiptId,160) ||
                 adResult.ProviderId == GuestPouchRoomPolicy.ProvisionalResetReceiptSource))
                return ChallengeResult(GuestChallengeStatus.InvalidRequest);
            using (Lock())
            {
                var gate = ChallengeGate(expectedProfileId,challengeId,utc,out var profile,out var window,out var cycle);
                if (gate != GuestChallengeStatus.Ready) return ChallengeResult(gate,profile,window,cycle);
                var previous = cycle?.Admissions.FirstOrDefault(a => a.EntryId == adResult.RequestId);
                if (previous != null) return ChallengeResult(previous.Kind == GuestChallengeAdmissionKind.Ad &&
                    previous.ProviderId == adResult.ProviderId && previous.RewardReceiptId == adResult.RewardReceiptId &&
                    adResult.Outcome == GuestPouchResetAdOutcome.RewardEarned ? GuestChallengeStatus.AlreadyApplied : GuestChallengeStatus.Conflict,
                    profile,window,cycle);
                var prepared = cycle?.AdPreparations.FirstOrDefault(p => p.RequestId == adResult.RequestId);
                if (prepared == null) return ChallengeResult(GuestChallengeStatus.InvalidRequest,profile,window,cycle);
                gate = CanRestartChallenge(cycle,prepared.FailedEntryId,window,utc);
                if (gate != GuestChallengeStatus.Ready) return ChallengeResult(gate,profile,window,cycle,prepared);
                if (adResult.Outcome != GuestPouchResetAdOutcome.RewardEarned)
                    return ChallengeResult(adResult.Outcome == GuestPouchResetAdOutcome.Unavailable ? GuestChallengeStatus.AdUnavailable :
                        GuestChallengeStatus.AdNotRewarded,profile,window,cycle,prepared);
                if (GuestChallengePolicy.AdRestartsUsed(profile,challengeId) >= GuestChallengePolicy.MaximumAdRestarts)
                    return ChallengeResult(GuestChallengeStatus.AdLimitReached,profile,window,cycle,prepared);
                if (profile.Challenges.SelectMany(c => c.Admissions).Any(a => a.Kind == GuestChallengeAdmissionKind.Ad &&
                    a.ProviderId == adResult.ProviderId && a.RewardReceiptId == adResult.RewardReceiptId) ||
                    profile.PouchRoomResets.Any(r => r.ProviderId == adResult.ProviderId && r.RewardReceiptId == adResult.RewardReceiptId))
                    return ChallengeResult(GuestChallengeStatus.Conflict,profile,window,cycle,prepared);
                return AdmitChallenge(profile,window,cycle,adResult.RequestId,prepared.FailedEntryId,GuestChallengeAdmissionKind.Ad,utc,
                    adResult.ProviderId,adResult.RewardReceiptId);
            }
        }

        /// <summary>Observed offline result only; call once for a captured full duel/abandonment.
        /// The same id and original timestamps must be retained for retries.</summary>
        public GuestChallengeResult RecordLocalChallengeResult(string expectedProfileId, string challengeId, string entryId,
            string matchId, DateTime startedUtc, DateTime completedUtc, bool won, DateTime utc)
        {
            if (!GuestChallengePolicy.Id(challengeId,120) || !GuestChallengePolicy.Id(entryId) || !GuestChallengePolicy.Id(matchId,120))
                return ChallengeResult(GuestChallengeStatus.InvalidRequest);
            using (Lock())
            {
                var gate = ChallengeGate(expectedProfileId,challengeId,utc,out var profile,out var window,out var cycle);
                if (gate != GuestChallengeStatus.Ready) return ChallengeResult(gate,profile,window,cycle);
                var transition = ChallengeEngine.RecordVerifiedResult(cycle?.Progress,expectedProfileId,window,utc,entryId,matchId,startedUtc,completedUtc,won);
                if (transition.Status != ChallengeActionStatus.Applied)
                    return ChallengeResult(ChallengeStatus(transition.Status),profile,window,cycle);
                var next = CloneVending(profile);
                FindChallengeCycle(next,challengeId).Progress=transition.Progress;
                return CommitChallenge(profile,next,window,GuestChallengeStatus.Applied);
            }
        }

        GuestChallengeStatus ChallengeGate(string expectedProfileId, string challengeId, DateTime utc,
            out LocalGuestProfile profile, out ChallengeWindow window, out GuestChallengeCycle cycle)
        {
            profile=null; window=null; cycle=null;
            if (!Guid.TryParseExact(expectedProfileId,"N",out _) || utc.Kind != DateTimeKind.Utc || utc > DateTime.MaxValue.AddDays(-4))
                return GuestChallengeStatus.InvalidRequest;
            window=ScheduledChallenge.At(utc);
            profile=LoadExisting();
            if (NeedsRecovery) return GuestChallengeStatus.RecoveryRequired;
            if (profile == null) return GuestChallengeStatus.MissingProfile;
            if (profile.ProfileId != expectedProfileId) return GuestChallengeStatus.Conflict;
            cycle=FindChallengeCycle(profile,window.Id);
            if (challengeId != null && challengeId != window.Id) {
                cycle=FindChallengeCycle(profile,challengeId);
                if(cycle==null)return GuestChallengeStatus.Closed;
                window=ScheduledChallenge.ForCycle(challengeId);
            }
            if (profile.Challenges.Any(c => c.Progress.LastMutationUtcTicks > utc.Ticks)) return GuestChallengeStatus.ClockRollback;
            return GuestChallengeStatus.Ready;
        }
        static GuestChallengeCycle FindChallengeCycle(LocalGuestProfile profile, string id) => profile.Challenges.FirstOrDefault(c => c.Progress.ChallengeId == id);
        static GuestChallengeStatus CanRestartChallenge(GuestChallengeCycle cycle,string failedEntryId,ChallengeWindow window,DateTime utc)
        {
            if (utc < window.StartsUtc || utc >= window.EndsUtc) return GuestChallengeStatus.Closed;
            if (cycle?.Progress.Current == null || cycle.Progress.Current.EntryId != failedEntryId) return GuestChallengeStatus.Conflict;
            if (cycle.Progress.Current.Losses != ScheduledChallenge.MaximumLosses || cycle.Progress.BestWins == ScheduledChallenge.RequiredWins)
                return GuestChallengeStatus.Ineligible;
            return GuestChallengeStatus.Ready;
        }
        GuestChallengeResult AdmitChallenge(LocalGuestProfile profile,ChallengeWindow window,GuestChallengeCycle cycle,
            string requestId,string failedEntryId,GuestChallengeAdmissionKind kind,DateTime utc,string provider=null,string receipt=null)
        {
            // Existing Enter validates attempt lifecycle/calendar; its historical price table
            // is intentionally not the local restart price. Funding is validated above and in
            // the admission+wallet invariant, then committed as free/ten Saturn/an earned ad.
            var payment=kind == GuestChallengeAdmissionKind.Saturn ? ChallengeCurrency.Saturnkens : ChallengeCurrency.Earthkens;
            var transition=ChallengeEngine.Enter(cycle?.Progress,profile.ProfileId,window,utc,requestId,payment,ScheduledChallenge.EntryCost(payment));
            if (transition.Status != ChallengeActionStatus.Applied)
                return ChallengeResult(ChallengeStatus(transition.Status),profile,window,cycle);
            var next=CloneVending(profile);
            var target=FindChallengeCycle(next,window.Id);
            if (target == null) { target=new GuestChallengeCycle { StartsUtcTicks=window.StartsUtc.Ticks }; next.Challenges.Add(target); }
            target.Progress=transition.Progress;
            next.Challenges=next.Challenges.OrderBy(c=>c.StartsUtcTicks).ThenBy(c=>c.Progress.ChallengeId,StringComparer.Ordinal).ToList();
            target.Admissions.Add(new GuestChallengeAdmission { EntryId=requestId,FailedEntryId=failedEntryId,Kind=kind,
                ProviderId=provider,RewardReceiptId=receipt });
            if (kind == GuestChallengeAdmissionKind.Saturn)
                next.WalletEvents.Add(new GuestWalletEvent { Id=GuestChallengePolicy.EntryReceiptId(window.Id,requestId),
                    SourceId=GuestChallengePolicy.ApprovalId,TimestampUtc=utc.ToString("O",CultureInfo.InvariantCulture),
                    Kind=GuestWalletEventKind.ChallengeRestart,Amounts=new[] { new PlayerMachineAmount {
                        Currency=PermanentCurrency.Saturncoins,Amount=-GuestChallengePolicy.RestartSaturnCost } } });
            return CommitChallenge(profile,next,window,GuestChallengeStatus.Applied);
        }
        GuestChallengeResult CommitChallenge(LocalGuestProfile old,LocalGuestProfile next,ChallengeWindow window,
            GuestChallengeStatus status,GuestChallengeAdPreparation preparation=null)
        {
            next.Revision=checked(next.Revision+1);
            try { Save(next); }
            catch (Exception error) when (error is IOException && !(error is InvalidDataException) || error is UnauthorizedAccessException)
            { return ChallengeResult(GuestChallengeStatus.PersistenceFailed,old,window,FindChallengeCycle(old,window.Id),reason:"The transaction was not saved; retry the same request."); }
            return ChallengeResult(status,next,window,FindChallengeCycle(next,window.Id),preparation);
        }
        static GuestChallengeResult ChallengeResult(GuestChallengeStatus status,LocalGuestProfile profile=null,ChallengeWindow window=null,
            GuestChallengeCycle cycle=null,GuestChallengeAdPreparation preparation=null,string reason=null) => new GuestChallengeResult {
                Status=status,Profile=profile,Window=window,Progress=cycle?.Progress,
                AdPreparation=preparation ?? cycle?.AdPreparations.LastOrDefault(p => p.FailedEntryId == cycle.Progress.Current?.EntryId &&
                    !cycle.Admissions.Any(a => a.EntryId == p.RequestId)),
                AdRestartsUsed=GuestChallengePolicy.AdRestartsUsed(profile,window?.Id),Reason=reason
            };
        static GuestChallengeStatus ChallengeStatus(ChallengeActionStatus status)
        {
            switch (status)
            {
                case ChallengeActionStatus.Applied: return GuestChallengeStatus.Applied;
                case ChallengeActionStatus.AlreadyApplied: return GuestChallengeStatus.AlreadyApplied;
                case ChallengeActionStatus.Closed: return GuestChallengeStatus.Closed;
                case ChallengeActionStatus.InsufficientFunds: return GuestChallengeStatus.InsufficientFunds;
                case ChallengeActionStatus.Ineligible: return GuestChallengeStatus.Ineligible;
                default: return GuestChallengeStatus.Conflict;
            }
        }
    }
}
