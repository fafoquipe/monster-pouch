using System.Collections.Generic;
using MonsterPouch.Gameplay.Board;

namespace MonsterPouch.Gameplay.Match
{
    // Read-only presentation of an already committed result. Never used by
    // scoring, rewards, persistence or the online digest.
    public sealed class WonRoundPresentation
    {
        public int RoundNumber { get; }
        public BoardSide Winner { get; }
        public bool WonMatch { get; }

        internal WonRoundPresentation(int roundNumber, BoardSide winner, bool wonMatch)
        { RoundNumber = roundNumber; Winner = winner; WonMatch = wonMatch; }
    }

    public sealed partial class MatchController
    {
        readonly List<WonRoundPresentation> wonRoundPresentation = new List<WonRoundPresentation>();
        int lastPresentedResultRound;

        public WonRoundPresentation WonRoundAt(BoardSide side, int winIndex)
        {
            if (winIndex < 0) return null;
            foreach (var won in wonRoundPresentation)
                if (won.Winner == side && winIndex-- == 0) return won;
            return null;
        }

        void ResetWonRoundPresentation()
        {
            wonRoundPresentation.Clear();
            lastPresentedResultRound = 0;
        }

        void RecordWonRoundPresentation()
        {
            if (Round <= lastPresentedResultRound) return;
            lastPresentedResultRound = Round;
            if (LastRoundWinner.HasValue)
                wonRoundPresentation.Add(new WonRoundPresentation(Round, LastRoundWinner.Value,
                    Phase == MatchPhase.MatchResult));
        }
    }
}
