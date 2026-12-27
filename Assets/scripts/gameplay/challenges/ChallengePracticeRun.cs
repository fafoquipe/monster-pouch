using System;
using System.Collections.Generic;

namespace MonsterPouch.Gameplay.Challenges
{
    // Ephemeral practice. Never contains wallet balances or competitive receipts.
    public sealed class ChallengePracticeRun
    {
        readonly HashSet<string> completed = new HashSet<string>(StringComparer.Ordinal);
        public string ProfileId { get; }
        public int Wins { get; private set; }
        public int Losses { get; private set; }
        public bool Finished => Wins >= ScheduledChallenge.RequiredWins || Losses >= ScheduledChallenge.MaximumLosses;
        public ChallengePracticeRun(string profileId)
        {
            if (string.IsNullOrWhiteSpace(profileId)) throw new ArgumentException("Profile required.");
            ProfileId = profileId;
        }
        public bool Record(string profileId, string sessionId, bool won)
        {
            if (profileId != ProfileId || string.IsNullOrWhiteSpace(sessionId) || Finished || !completed.Add(sessionId)) return false;
            if (won) Wins++; else Losses++;
            return true;
        }
    }
}
