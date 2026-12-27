using System;
using System.Threading.Tasks;
using MonsterPouch.Gameplay.Challenges;

namespace MonsterPouch.Local
{
    // Implement at the authenticated service boundary, not by reading match wins from UI.
    // A snapshot contains the authoritative clock and the same persisted wallet/progress revision.
    public interface IChallengeLobbyService
    {
        Task<ChallengeLobbySnapshot> ReadAsync();
        Task<ChallengeLobbySnapshot> EnterAsync(string challengeId, string requestId, ChallengeCurrency payment);
        Task<ChallengeLobbySnapshot> ClaimAsync(string challengeId, int wins);
        Task StartMatchAsync(string challengeId, string entryId);
    }
    public sealed class ChallengeLobbySnapshot
    {
        public string ProfileId;
        public DateTime ServerUtc;
        public ChallengeWindow Window;
        public ChallengeProgress Progress;
        public long Earthkens, Sunkens, Saturnkens;
        public long Balance(ChallengeCurrency currency) => currency == ChallengeCurrency.Earthkens ? Earthkens :
            currency == ChallengeCurrency.Sunkens ? Sunkens : Saturnkens;
        public ChallengeLobbySnapshot CopyFor(string expectedProfileId)
        {
            if (string.IsNullOrWhiteSpace(expectedProfileId) || ProfileId != expectedProfileId || ServerUtc.Kind != DateTimeKind.Utc ||
                Window == null || Earthkens < 0 || Sunkens < 0 || Saturnkens < 0)
                throw new ArgumentException("Invalid challenge snapshot identity or balances.");
            var expected = ScheduledChallenge.At(ServerUtc);
            if (Window.Id != expected.Id || Window.StartsUtc != expected.StartsUtc || Window.EndsUtc != expected.EndsUtc ||
                Window.NextStartsUtc != expected.NextStartsUtc || Window.Phase != expected.Phase)
                throw new ArgumentException("Challenge snapshot does not match the published calendar.");
            if (Progress != null && (Progress.ProfileId != ProfileId || Progress.ChallengeId != Window.Id || Progress.LastMutationUtcTicks > ServerUtc.Ticks))
                throw new ArgumentException("Challenge progress belongs to another identity, cycle or future clock.");
            return new ChallengeLobbySnapshot { ProfileId = ProfileId, ServerUtc = ServerUtc, Window = expected,
                Progress = Progress == null ? null : ChallengeEngine.CopyValidated(Progress, expected),
                Earthkens = Earthkens, Sunkens = Sunkens, Saturnkens = Saturnkens };
        }
    }
}
