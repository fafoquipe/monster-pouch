using System.Collections.Generic;

namespace MonsterPouch.Gameplay.Board
{
    public static class BoardMovementResolver
    {
        public static List<BoardMovementResult> ResolveMovement(
            BoardManager boardManager,
            IReadOnlyList<BoardMovementIntent> movementIntents)
        {
            return ResolveMovement(boardManager, movementIntents, true);
        }

        // Combat starts travel after arbitration and commits occupancy only on arrival.
        // Immediate callers (including the board prototype) retain their existing API.
        public static List<BoardMovementResult> ReserveMovement(
            BoardManager boardManager,
            IReadOnlyList<BoardMovementIntent> movementIntents)
        {
            return ResolveMovement(boardManager, movementIntents, false);
        }

        private static List<BoardMovementResult> ResolveMovement(
            BoardManager boardManager,
            IReadOnlyList<BoardMovementIntent> movementIntents,
            bool confirmImmediately)
        {
            if (movementIntents == null || boardManager == null || movementIntents.Count == 0)
                return new List<BoardMovementResult>();

            int count = movementIntents.Count;
            var results = new List<BoardMovementResult>(count);
            var reservationIntents = new List<BoardReservationIntent>(count);
            var originalIndices = new List<int>(count);
            var seenUnits = new HashSet<IBoardUnit>();
            var duplicateUnits = new HashSet<IBoardUnit>();
            for (int i = 0; i < count; i++)
            {
                results.Add(default);
                IBoardUnit unit = movementIntents[i].Unit;
                if (unit != null && !seenUnits.Add(unit)) duplicateUnits.Add(unit);
            }

            for (int i = 0; i < count; i++)
            {
                BoardMovementIntent intent = movementIntents[i];
                IBoardUnit unit = intent.Unit;
                BoardCell targetCell = intent.TargetCell;

                if (!IsValidIntent(boardManager, unit, targetCell))
                {
                    results[i] = new BoardMovementResult(unit, targetCell, null, BoardMovementStatus.Invalid);
                    continue;
                }

                if (duplicateUnits.Contains(unit))
                {
                    results[i] = new BoardMovementResult(unit, targetCell, null, BoardMovementStatus.Invalid);
                    continue;
                }

                if (ReferenceEquals(unit.CurrentCell, targetCell))
                {
                    results[i] = new BoardMovementResult(unit, targetCell, null, BoardMovementStatus.AlreadyAtTarget);
                    continue;
                }

                if (!BoardPathfinder.TryFindNextStep(boardManager, unit, unit.CurrentCell, targetCell, out BoardCell nextCell))
                {
                    results[i] = new BoardMovementResult(unit, targetCell, null, BoardMovementStatus.NoPath);
                    continue;
                }

                var reservationIntent = new BoardReservationIntent(unit, nextCell);
                originalIndices.Add(i);
                reservationIntents.Add(reservationIntent);
            }

            if (reservationIntents.Count > 0)
            {
                List<BoardReservationResult> reservationResults =
                    BoardReservationResolver.Resolve(boardManager, reservationIntents);

                // Resolve returns one result per input in input order, including rejections.
                for (int i = 0; i < reservationResults.Count; i++)
                {
                    int originalIndex = originalIndices[i];
                    BoardMovementIntent originalIntent = movementIntents[originalIndex];
                    IBoardUnit unit = originalIntent.Unit;
                    BoardCell targetCell = originalIntent.TargetCell;
                    BoardCell nextCell = reservationIntents[i].DestinationCell;
                    BoardReservationOutcome outcome = reservationResults[i].Outcome;

                    if (outcome == BoardReservationOutcome.Reserved)
                    {
                        if (!confirmImmediately)
                        {
                            results[originalIndex] = new BoardMovementResult(
                                unit, targetCell, nextCell, BoardMovementStatus.Reserved);
                            continue;
                        }
                        bool moveConfirmed = boardManager.ConfirmMove(unit);

                        if (moveConfirmed)
                        {
                            results[originalIndex] = new BoardMovementResult(
                                unit, targetCell, nextCell, BoardMovementStatus.Moved);
                        }
                        else
                        {
                            boardManager.CancelReservation(unit);
                            results[originalIndex] = new BoardMovementResult(
                                unit, targetCell, nextCell, BoardMovementStatus.MoveFailed);
                        }
                    }
                    else
                    {
                        results[originalIndex] = new BoardMovementResult(
                            unit, targetCell, nextCell, BoardMovementStatus.ReservationRejected);
                    }
                }
            }

            return results;
        }

        private static bool IsValidIntent(BoardManager boardManager, IBoardUnit unit, BoardCell targetCell)
        {
            if (unit == null)
                return false;

            if (targetCell == null)
                return false;

            if (unit.CurrentCell == null)
                return false;

            if (!boardManager.IsManagedCell(unit.CurrentCell))
                return false;

            if (!boardManager.IsManagedCell(targetCell))
                return false;

            if (!ReferenceEquals(unit.CurrentCell.OccupiedBy, unit))
                return false;

            return true;
        }
    }
}
