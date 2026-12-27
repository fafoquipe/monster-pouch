using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace MonsterPouch.Gameplay.Challenges
{
    public enum ChallengeCurrency { Earthkens, Sunkens, Saturnkens }
    public enum ChallengePhase { Upcoming, Active, Rest }
    public enum ChallengeActionStatus { Applied, AlreadyApplied, Closed, InsufficientFunds, Conflict, Ineligible }

    public sealed class ChallengeWindow
    {
        public string Id;
        public DateTime StartsUtc, EndsUtc, NextStartsUtc;
        public ChallengePhase Phase;
    }
    [Serializable] public sealed class ChallengeReward
    {
        public int Wins, Earthkens, Sunkens, Saturnkens;
        // Resource cases have deterministic, displayed contents; no new character odds.
        public bool ResourceCase;
        public int GeneralPouches;
    }
    public static class ScheduledChallenge
    {
        public const int RequiredWins = 12, MaximumLosses = 3;
        public const int SoftEntryCost = 1000, SaturnEntryCost = 6;
        public const string RulesId = "challenge-bolivia-v2", LegacyRulesId = "challenge-bolivia-v1";
        // A single global anchor, never calculated from account creation or installation.
        // Release configuration must publish this same anchor to every client and server.
        public const string FirstDay = "2026-11-26";
        public static ChallengeWindow At(DateTime utc, string firstDay = FirstDay) => Window(utc,firstDay,false);
        public static ChallengeWindow LegacyAt(DateTime utc, string firstDay = FirstDay) => Window(utc,firstDay,true);
        static ChallengeWindow Window(DateTime utc, string firstDay, bool legacy)
        {
            BoliviaCalendar.Local(utc);
            var epoch = BoliviaCalendar.MidnightUtc(firstDay);
            int active=legacy?2:3, length=legacy?3:4; string rules=legacy?LegacyRulesId:RulesId;
            if (utc < epoch) return new ChallengeWindow { Id = rules + ":" + firstDay, StartsUtc = epoch,
                EndsUtc = epoch.AddDays(active), NextStartsUtc = epoch.AddDays(length), Phase = ChallengePhase.Upcoming };
            long cycle = (utc.Ticks - epoch.Ticks) / TimeSpan.TicksPerDay / length;
            var start = epoch.AddDays(cycle * length);
            return new ChallengeWindow { Id = rules + ":" + BoliviaCalendar.Day(start), StartsUtc = start,
                EndsUtc = start.AddDays(active), NextStartsUtc = start.AddDays(length),
                Phase = utc < start.AddDays(active) ? ChallengePhase.Active : ChallengePhase.Rest };
        }
        public static ChallengeWindow ForCycle(string id)
        {
            if(id==null)throw new ArgumentException("Missing challenge id.");
            bool legacy=id.StartsWith(LegacyRulesId+":",StringComparison.Ordinal);
            string prefix=(legacy?LegacyRulesId:RulesId)+":";
            if(!id.StartsWith(prefix,StringComparison.Ordinal))throw new ArgumentException("Unknown challenge calendar.");
            var start=BoliviaCalendar.MidnightUtc(id.Substring(prefix.Length));
            var window=legacy?LegacyAt(start):At(start);
            if(window.Id!=id)throw new ArgumentException("Unaligned challenge cycle.");
            return window;
        }
        public static int EntryCost(ChallengeCurrency currency)
        {
            if (!Enum.IsDefined(typeof(ChallengeCurrency), currency)) throw new ArgumentOutOfRangeException(nameof(currency));
            return currency == ChallengeCurrency.Saturnkens ? SaturnEntryCost : SoftEntryCost;
        }
        public static ChallengeReward Reward(int wins) => Reward(wins,false);
        public static ChallengeReward LegacyReward(int wins) => Reward(wins,true);
        static ChallengeReward Reward(int wins,bool legacy)
        {
            if (wins < 1 || wins > RequiredWins) throw new ArgumentOutOfRangeException(nameof(wins));
            var reward = new ChallengeReward { Wins = wins };
            int[] amounts = { 100, 150, 200 };
            if (wins <= 9)
            {
                int amount = amounts[(wins - 1) / 3];
                int position = (wins - 1) % 3;
                reward.Earthkens = position != 1 ? amount : 0;
                reward.Sunkens = position != 0 ? amount : 0;
                reward.ResourceCase = legacy && position == 2;
                reward.GeneralPouches = !legacy && position == 2 ? 1 : 0;
            }
            else if (wins == 10) reward.Earthkens = 300;
            else if (wins == 11) reward.Sunkens = 300;
            else reward.Saturnkens = 5;
            return reward;
        }
    }
    [Serializable] public sealed class ChallengeMatchReceipt
    {
        public string Id;
        public bool Won;
        public long StartedUtcTicks, CompletedUtcTicks;
    }
    [Serializable] public sealed class ChallengeAttempt
    {
        public string EntryId;
        public ChallengeCurrency Payment;
        public long EnteredUtcTicks;
        public List<ChallengeMatchReceipt> Matches = new List<ChallengeMatchReceipt>();
        public int Wins => Matches.Count(m => m.Won);
        public int Losses => Matches.Count(m => !m.Won);
        public bool Finished => Wins == ScheduledChallenge.RequiredWins || Losses == ScheduledChallenge.MaximumLosses;
    }
    [Serializable] public sealed class ChallengeProgress
    {
        public string ChallengeId, ProfileId;
        public long LastMutationUtcTicks;
        public List<ChallengeAttempt> Attempts = new List<ChallengeAttempt>();
        public List<int> ClaimedWins = new List<int>();
        public ChallengeAttempt Current => Attempts.LastOrDefault();
        public int BestWins => Attempts.Count == 0 ? 0 : Attempts.Max(a => a.Wins);
        internal ChallengeProgress Copy() => new ChallengeProgress {
            ChallengeId = ChallengeId, ProfileId = ProfileId, LastMutationUtcTicks = LastMutationUtcTicks,
            ClaimedWins = new List<int>(ClaimedWins), Attempts = Attempts.Select(a => new ChallengeAttempt {
                EntryId = a.EntryId, Payment = a.Payment, EnteredUtcTicks = a.EnteredUtcTicks,
                Matches = a.Matches.Select(m => new ChallengeMatchReceipt { Id = m.Id, Won = m.Won,
                    StartedUtcTicks = m.StartedUtcTicks, CompletedUtcTicks = m.CompletedUtcTicks }).ToList()
            }).ToList()
        };
    }
    // The persistence adapter MUST commit Progress and all deltas in one transaction,
    // using the authenticated profile and an expected revision. Never credit on rendering.
    // Match results accepted here must first be validated by the match authority.
    public sealed class ChallengeTransition
    {
        public ChallengeActionStatus Status;
        public ChallengeProgress Progress;
        public int EarthDelta, SunDelta, SaturnDelta;
        public ChallengeReward Reward;
    }
    public static class ChallengeEngine
    {
        public static ChallengeProgress CopyValidated(ChallengeProgress state, ChallengeWindow window)
        { Validate(state, window); return state.Copy(); }
        static bool Id(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 120;
        static ChallengeTransition Result(ChallengeActionStatus status, ChallengeProgress state) =>
            new ChallengeTransition { Status = status, Progress = state };
        static bool WindowMatches(ChallengeWindow window, DateTime utc)
        {
            if(window==null||utc.Kind!=DateTimeKind.Utc||window.StartsUtc.Kind!=DateTimeKind.Utc||
                window.EndsUtc.Kind!=DateTimeKind.Utc||window.NextStartsUtc.Kind!=DateTimeKind.Utc)return false;
            try { var canonical=ScheduledChallenge.ForCycle(window.Id);
                return canonical.StartsUtc==window.StartsUtc&&canonical.EndsUtc==window.EndsUtc&&canonical.NextStartsUtc==window.NextStartsUtc;
            } catch(ArgumentException) { return false; } catch(FormatException) { return false; }
        }        static bool StateMatches(ChallengeProgress state, string profileId, ChallengeWindow window, DateTime utc) =>
            Id(profileId) && state != null && state.ProfileId == profileId && state.ChallengeId == window.Id &&
            state.LastMutationUtcTicks <= utc.Ticks;
        public static ChallengeTransition Enter(ChallengeProgress state, string profileId, ChallengeWindow window,
            DateTime utc, string entryId, ChallengeCurrency payment, long available)
        {
            if (!WindowMatches(window, utc) || !Id(profileId) || !Id(entryId) ||
                !Enum.IsDefined(typeof(ChallengeCurrency), payment)) return Result(ChallengeActionStatus.Conflict, state);
            if (state != null)
            {
                Validate(state, window);
                if (!StateMatches(state, profileId, window, utc)) return Result(ChallengeActionStatus.Conflict, state);
                var previous = state.Attempts.FirstOrDefault(a => a.EntryId == entryId);
                if (previous != null) return Result(previous.Payment == payment ? ChallengeActionStatus.AlreadyApplied : ChallengeActionStatus.Conflict, state);
            }
            if (utc < window.StartsUtc || utc >= window.EndsUtc) return Result(ChallengeActionStatus.Closed, state);
            if (state?.Current != null && (!state.Current.Finished || state.BestWins == ScheduledChallenge.RequiredWins))
                return Result(ChallengeActionStatus.Ineligible, state);
            int cost = ScheduledChallenge.EntryCost(payment);
            if (available < cost) return Result(ChallengeActionStatus.InsufficientFunds, state);
            var next = state?.Copy() ?? new ChallengeProgress { ProfileId = profileId, ChallengeId = window.Id };
            next.Attempts.Add(new ChallengeAttempt { EntryId = entryId, Payment = payment, EnteredUtcTicks = utc.Ticks });
            next.LastMutationUtcTicks = utc.Ticks;
            var result = Result(ChallengeActionStatus.Applied, next);
            if (payment == ChallengeCurrency.Earthkens) result.EarthDelta = -cost;
            else if (payment == ChallengeCurrency.Sunkens) result.SunDelta = -cost;
            else result.SaturnDelta = -cost;
            return result;
        }
        public static ChallengeTransition RecordVerifiedResult(ChallengeProgress state, string profileId, ChallengeWindow window,
            DateTime receivedUtc, string entryId, string matchId, DateTime startedUtc, DateTime completedUtc, bool won)
        {
            if (!WindowMatches(window, receivedUtc) || state == null) return Result(ChallengeActionStatus.Conflict, state);
            Validate(state, window);
            if (!StateMatches(state, profileId, window, receivedUtc) || !Id(matchId) ||
                startedUtc.Kind != DateTimeKind.Utc || completedUtc.Kind != DateTimeKind.Utc ||
                startedUtc > completedUtc || completedUtc > receivedUtc) return Result(ChallengeActionStatus.Conflict, state);
            var previous = state.Attempts.SelectMany(a => a.Matches.Select(m => new { Attempt = a, Match = m })).FirstOrDefault(x => x.Match.Id == matchId);
            if (previous != null) return Result(previous.Attempt.EntryId == entryId && previous.Match.Won == won &&
                previous.Match.StartedUtcTicks == startedUtc.Ticks && previous.Match.CompletedUtcTicks == completedUtc.Ticks ?
                ChallengeActionStatus.AlreadyApplied : ChallengeActionStatus.Conflict, state);
            var attempt = state.Current;
            if (attempt == null || attempt.EntryId != entryId || attempt.Finished || startedUtc.Ticks < attempt.EnteredUtcTicks ||
                (attempt.Matches.Count > 0 && startedUtc.Ticks < attempt.Matches.Last().CompletedUtcTicks))
                return Result(ChallengeActionStatus.Ineligible, state);
            // No new result after rest begins. The server may settle an already persisted
            // result idempotently later; an unrecorded late result never extends the event.
            if (startedUtc < window.StartsUtc || completedUtc >= window.EndsUtc || receivedUtc >= window.EndsUtc)
                return Result(ChallengeActionStatus.Closed, state);
            var next = state.Copy();
            next.Current.Matches.Add(new ChallengeMatchReceipt { Id = matchId, Won = won,
                StartedUtcTicks = startedUtc.Ticks, CompletedUtcTicks = completedUtc.Ticks });
            next.LastMutationUtcTicks = receivedUtc.Ticks;
            return Result(ChallengeActionStatus.Applied, next);
        }
        public static ChallengeTransition Claim(ChallengeProgress state, string profileId, ChallengeWindow window, DateTime utc, int wins)
        {
            if (!WindowMatches(window, utc) || state == null) return Result(ChallengeActionStatus.Conflict, state);
            Validate(state, window);
            if (!StateMatches(state, profileId, window, utc) || wins < 1 || wins > ScheduledChallenge.RequiredWins)
                return Result(ChallengeActionStatus.Conflict, state);
            if (state.ClaimedWins.Contains(wins)) return Result(ChallengeActionStatus.AlreadyApplied, state);
            // The rest day also gives players time to collect earned rewards.
            if (utc < window.StartsUtc) return Result(ChallengeActionStatus.Closed, state);
            if (state.BestWins < wins) return Result(ChallengeActionStatus.Ineligible, state);
            var next = state.Copy(); next.ClaimedWins.Add(wins); next.LastMutationUtcTicks = utc.Ticks;
            var reward = window.Id.StartsWith(ScheduledChallenge.LegacyRulesId+":",StringComparison.Ordinal)?ScheduledChallenge.LegacyReward(wins):ScheduledChallenge.Reward(wins);
            return new ChallengeTransition { Status = ChallengeActionStatus.Applied, Progress = next, Reward = reward,
                EarthDelta = reward.Earthkens, SunDelta = reward.Sunkens, SaturnDelta = reward.Saturnkens };
        }
        public static void Validate(ChallengeProgress state, ChallengeWindow window)
        {
            if (window == null || !WindowMatches(window, window.StartsUtc)) throw new ArgumentException("Invalid challenge window.");
            if (state == null || !Id(state.ProfileId) || state.ChallengeId != window.Id || state.Attempts == null ||
                state.ClaimedWins == null || state.LastMutationUtcTicks < window.StartsUtc.Ticks)
                throw new ArgumentException("Invalid challenge identity or clock.");
            var entries = new HashSet<string>(StringComparer.Ordinal); var matches = new HashSet<string>(StringComparer.Ordinal);
            long last = window.StartsUtc.Ticks;
            for (int i = 0; i < state.Attempts.Count; i++)
            {
                var attempt = state.Attempts[i];
                if (attempt == null || !Id(attempt.EntryId) || !entries.Add(attempt.EntryId) || attempt.Matches == null ||
                    !Enum.IsDefined(typeof(ChallengeCurrency), attempt.Payment) || attempt.EnteredUtcTicks < last ||
                    attempt.EnteredUtcTicks >= window.EndsUtc.Ticks || i > 0 && state.Attempts[i - 1].Losses != ScheduledChallenge.MaximumLosses)
                    throw new ArgumentException("Invalid challenge entry.");
                last = attempt.EnteredUtcTicks; int wins = 0, losses = 0;
                foreach (var match in attempt.Matches)
                {
                    if (match == null || !Id(match.Id) || !matches.Add(match.Id) || match.StartedUtcTicks < last ||
                        match.CompletedUtcTicks < match.StartedUtcTicks || match.CompletedUtcTicks >= window.EndsUtc.Ticks ||
                        wins == ScheduledChallenge.RequiredWins || losses == ScheduledChallenge.MaximumLosses)
                        throw new ArgumentException("Invalid challenge result order.");
                    last = match.CompletedUtcTicks; if (match.Won) wins++; else losses++;
                }
            }
            if (last > state.LastMutationUtcTicks || state.ClaimedWins.Distinct().Count() != state.ClaimedWins.Count ||
                state.ClaimedWins.Any(w => w < 1 || w > state.BestWins)) throw new ArgumentException("Invalid challenge rewards.");
        }
    }
}
