using System;
using System.Buffers;
using System.Collections.Generic;
using MonsterPouch.Gameplay.Units;
using MonsterPouch.Gameplay.Match;

namespace MonsterPouch.Gameplay.Board
{
    public enum CombatTargetSelectionStatus
    {
        NoTarget,
        ReadyToAttack,
        MoveRequested,
        WaitingForArrival
    }

    public readonly struct CombatTargetSelection
    {
        public BattleUnit Actor { get; }
        public BattleUnit Target { get; }
        public BoardCell AttackCell { get; }
        public BoardCell NextCell { get; }
        public int PathLength { get; }
        public CombatTargetSelectionStatus Status { get; }

        internal CombatTargetSelection(
            BattleUnit actor,
            BattleUnit target,
            BoardCell attackCell,
            BoardCell nextCell,
            int pathLength,
            CombatTargetSelectionStatus status)
        {
            Actor = actor;
            Target = target;
            AttackCell = attackCell;
            NextCell = nextCell;
            PathLength = pathLength;
            Status = status;
        }

        internal static CombatTargetSelection NoTarget(BattleUnit actor)
        {
            return new CombatTargetSelection(
                actor,
                null,
                null,
                null,
                -1,
                CombatTargetSelectionStatus.NoTarget);
        }
    }

    public static class CombatTargetSelector
    {
        private readonly struct Candidate
        {
            public BattleUnit Target { get; }
            public BoardCell AttackCell { get; }
            public int PathLength { get; }
            public BoardCell SelectionCell { get; }
            public bool WaitingForArrival { get; }

            public Candidate(
                BattleUnit target,
                BoardCell attackCell,
                int pathLength,
                BoardCell selectionCell = null,
                bool waitingForArrival = false)
            {
                SelectionCell = selectionCell ?? target.CurrentCell;
                WaitingForArrival = waitingForArrival;
                Target = target;
                AttackCell = attackCell;
                PathLength = pathLength;
            }
        }

        public static CombatTargetSelection SelectTarget(
            BoardManager boardManager,
            BattleUnit actor,
            IReadOnlyList<BattleUnit> availableUnits,
            Func<BattleUnit, BoardCell> incomingDestination = null)
        {
            if (boardManager == null ||
                !IsValidBoardPlacement(boardManager, actor) ||
                availableUnits == null)
            {
                return CombatTargetSelection.NoTarget(actor);
            }

            int availableCount = availableUnits.Count;
            if (availableCount == 0) return CombatTargetSelection.NoTarget(actor);
            Span<int> distances = stackalloc int[BoardPathfinder.CellCount];
            if (!BoardPathfinder.CalculateReachableDistances(boardManager, actor, distances))
                return CombatTargetSelection.NoTarget(actor);

            // Keep ties in input order. Board priority may be unresolved for several cells.
            var buffer = ArrayPool<Candidate>.Shared.Rent(availableCount);
            Candidate selected;
            try
            {
                int count = 0;
                for (int i = 0; i < availableCount; i++)
                {
                    var target = availableUnits[i];
                    if (target == null || ReferenceEquals(target, actor) || target.Side == actor.Side ||
                        target.IsProtectedDuringJump || target.IsUnderground ||
                        ContainsReference(availableUnits, i, target) || !IsValidBoardPlacement(boardManager, target))
                        continue;

                    if (TryEvaluateEnemy(boardManager, actor, target, incomingDestination?.Invoke(target),
                            distances, out var candidate))
                        buffer[count++] = candidate;
                }

                if (count == 0) return CombatTargetSelection.NoTarget(actor);
                int tied = KeepBestCandidates(actor, buffer.AsSpan(0, count));
                selected = SelectTargetByPriority(buffer.AsSpan(0, tied));
            }
            finally
            {
                // The shared pool must not retain actors or cells from a finished match.
                ArrayPool<Candidate>.Shared.Return(buffer, clearArray: true);
            }

            CombatTargetSelectionStatus status =
                selected.WaitingForArrival ? CombatTargetSelectionStatus.WaitingForArrival :
                selected.PathLength == 0
                    ? CombatTargetSelectionStatus.ReadyToAttack
                    : CombatTargetSelectionStatus.MoveRequested;

            BoardCell nextCell = null;
            if (selected.PathLength > 0 &&
                (!BoardPathfinder.TryFindNextStep(boardManager, actor, actor.CurrentCell, selected.AttackCell, out nextCell) ||
                 nextCell == null))
                return CombatTargetSelection.NoTarget(actor);

            return new CombatTargetSelection(
                actor,
                selected.Target,
                selected.AttackCell,
                nextCell,
                selected.PathLength,
                status);
        }

        public static bool IsInBasicAttackRange(
            BoardCell actorCell,
            BoardCell targetCell)
        {
            return IsInAttackRange(actorCell, targetCell, 1);
        }

        public static int ManhattanDistance(BoardCell from, BoardCell to) =>
            from == null || to == null ? int.MaxValue : Abs(from.X-to.X) + Abs(from.Y-to.Y);

        // Integer squared distance preserves Euclidean ordering without floating-point
        // ties. Selection may project a validated arrival; attack range still uses occupancy.
        public static int DistanceSquared(BoardCell from, BoardCell to)
        {
            if (from == null || to == null) return int.MaxValue;
            int dx = from.X - to.X, dy = from.Y - to.Y;
            return dx * dx + dy * dy;
        }

        // Only a real, opposing rider/host pair can make melee contact at distance zero.
        internal static bool InContact(BattleUnit actor,BattleUnit target)
        {
            if(actor==null || target==null || actor.Side==target.Side || actor.CurrentCell==null)return false;
            if(actor.CurrentCell!=target.CurrentCell)return IsInAttackRange(actor.BaseStats,actor.CurrentCell,target.CurrentCell);
            return ReferenceEquals(actor.MikoHost,target)||ReferenceEquals(target.MikoHost,actor);
        }

        public static bool IsInAttackRange(UnitStats stats,BoardCell actorCell,BoardCell targetCell)
        {
            if(actorCell==null||targetCell==null||actorCell==targetCell)return false;
            if(stats.DefinitionId=="miko")return IsInBasicAttackRange(actorCell,targetCell);
            return stats.BasicRangeArea?.IsEdited==true?AbilityAreaResolver.Contains(stats.BasicRangeArea,targetCell.X-actorCell.X,targetCell.Y-actorCell.Y):IsInAttackRange(actorCell,targetCell,stats.AttackRange);
        }

        public static bool IsInAttackRange(BoardCell actorCell, BoardCell targetCell, int range)
        {
            if (actorCell == null || targetCell == null)
                return false;

            int deltaX = Abs(actorCell.X - targetCell.X);
            int deltaY = Abs(actorCell.Y - targetCell.Y);

            return (deltaX > 0 || deltaY > 0) &&
                   deltaX <= range &&
                   deltaY <= range;
        }

        internal static bool IsValidBoardPlacement(
            BoardManager boardManager,
            BattleUnit unit)
        {
            if (boardManager == null ||
                unit == null ||
                !unit.isActiveAndEnabled ||
                !unit.IsAlive ||
                unit.CurrentCell == null ||
                !boardManager.IsManagedCell(unit.CurrentCell))
            {
                return false;
            }

            return ReferenceEquals(unit.CurrentCell.OccupiedBy, unit) || unit.HasValidMikoAttachment(boardManager);
        }

        private static bool TryEvaluateEnemy(
            BoardManager boardManager,
            BattleUnit actor,
            BattleUnit target,
            BoardCell incomingDestination,
            ReadOnlySpan<int> reachableDistances,
            out Candidate candidate)
        {
            candidate = default;

            if (InContact(actor,target))
            {
                candidate = new Candidate(
                    target,
                    actor.CurrentCell,
                    0);
                return true;
            }

            // Only the simulation supplies destinations backed by a live step.
            // A projected cell permits waiting, never an early attack or occupancy.
            if (incomingDestination != null && boardManager.IsManagedCell(incomingDestination) &&
                ReferenceEquals(target.ReservedCell, incomingDestination) &&
                ReferenceEquals(incomingDestination.ReservedBy, target) &&
                IsInAttackRange(actor.BaseStats, actor.CurrentCell, incomingDestination))
            {
                candidate = new Candidate(target, actor.CurrentCell, 0, incomingDestination, true);
                return true;
            }

            // Row-major order also supplies the stable fallback when priorities cycle.
            Span<int> shortest = stackalloc int[BoardPathfinder.CellCount];
            int count = 0;
            int shortestLength = int.MaxValue;
            for (int i = 0; i < reachableDistances.Length; i++)
            {
                int length = reachableDistances[i];
                if (length < 0 || length > shortestLength) continue;
                BoardCell cell = BoardPathfinder.Cell(boardManager, i);
                if (!IsInAttackRange(actor.BaseStats, cell, target.CurrentCell)) continue;
                if (length < shortestLength)
                {
                    shortestLength = length;
                    count = 0;
                }
                shortest[count++] = i;
            }
            if (count == 0) return false;
            BoardCell selected = SelectAttackPositionByPriority(boardManager, shortest.Slice(0, count), actor.Side);
            candidate = new Candidate(target, selected, shortestLength);
            return true;
        }

        private static int KeepBestCandidates(BattleUnit actor, Span<Candidate> candidates)
        {
            // Baltrik ranks HP before distance. Other policies break distance ties by health.
            bool baltrik = actor.BaseStats.HasEffect("baltrik-stunning-headbutt");
            var policy = actor.BaseStats.TargetPolicy;
            decimal bestHealth = decimal.MaxValue;
            int nearest = int.MaxValue;
            int count = 0;
            for (int i = 0; i < candidates.Length; i++)
            {
                var candidate = candidates[i];
                var target = candidate.Target;
                int distance = DistanceSquared(actor.CurrentCell, candidate.SelectionCell);
                decimal health = baltrik || policy == TargetPolicy.LowestHealth ? target.PreciseHealth :
                    policy == TargetPolicy.MostMissingHealth ? -(target.BaseStats.MaxHealth - target.PreciseHealth) : 0m;
                int rank = baltrik ? health.CompareTo(bestHealth) : distance.CompareTo(nearest);
                if (rank == 0) rank = baltrik ? distance.CompareTo(nearest) : health.CompareTo(bestHealth);
                if (rank > 0) continue;
                if (rank < 0)
                {
                    bestHealth = health;
                    nearest = distance;
                    count = 0;
                }
                candidates[count++] = candidate;
            }
            return count;
        }

        private static Candidate SelectTargetByPriority(ReadOnlySpan<Candidate> candidates)
        {
            int dominant = -1;

            for (int i = 0; i < candidates.Length; i++)
            {
                Candidate possibleDominant = candidates[i];
                bool beatsEveryOther = true;

                for (int j = 0; j < candidates.Length; j++)
                {
                    if (i == j)
                        continue;

                    Candidate other = candidates[j];
                    BoardPriorityResult result =
                        CompareTargetPriority(possibleDominant, other);

                    if (result != BoardPriorityResult.First)
                    {
                        beatsEveryOther = false;
                        break;
                    }
                }

                if (!beatsEveryOther)
                    continue;

                if (dominant >= 0)
                {
                    dominant = -1;
                    break;
                }

                dominant = i;
            }

            if (dominant >= 0)
                return candidates[dominant];

            Candidate selected = candidates[0];

            for (int i = 1; i < candidates.Length; i++)
            {
                if (CompareStableCoordinates(
                        candidates[i].SelectionCell,
                        selected.SelectionCell) < 0)
                {
                    selected = candidates[i];
                }
            }

            return selected;
        }

        private static BoardPriorityResult CompareTargetPriority(Candidate first, Candidate second)
        {
            var value = BoardPriorityResolver.CompareCellValue(first.SelectionCell, second.SelectionCell);
            if (value != BoardPriorityResult.Unresolved) return value;
            if (first.Target.IQSpeed != second.Target.IQSpeed)
                return first.Target.IQSpeed > second.Target.IQSpeed ? BoardPriorityResult.First : BoardPriorityResult.Second;
            return BoardPriorityResolver.ComparePositionalPriority(first.SelectionCell, first.Target.Side,
                second.SelectionCell, second.Target.Side);
        }

        private static BoardCell SelectAttackPositionByPriority(BoardManager board,
            ReadOnlySpan<int> positions, BoardSide side)
        {
            BoardCell dominant = null;
            for (int i = 0; i < positions.Length; i++)
            {
                BoardCell cell = BoardPathfinder.Cell(board, positions[i]);
                bool wins = true;
                for (int j = 0; j < positions.Length; j++)
                {
                    if (i == j) continue;
                    if (BoardPriorityResolver.ComparePositionalPriority(cell, side,
                        BoardPathfinder.Cell(board, positions[j]), side) == BoardPriorityResult.First) continue;
                    wins = false;
                    break;
                }
                if (!wins) continue;
                if (dominant != null) return BoardPathfinder.Cell(board, positions[0]);
                dominant = cell;
            }
            return dominant ?? BoardPathfinder.Cell(board, positions[0]);
        }

        private static int CompareStableCoordinates(
            BoardCell first,
            BoardCell second)
        {
            if (first.Y != second.Y)
                return first.Y < second.Y ? -1 : 1;

            if (first.X != second.X)
                return first.X < second.X ? -1 : 1;

            return 0;
        }

        private static bool ContainsReference(
            IReadOnlyList<BattleUnit> units, int end,
            BattleUnit candidate)
        {
            for (int i = 0; i < end; i++)
            {
                if (ReferenceEquals(units[i], candidate))
                    return true;
            }

            return false;
        }

        private static int Abs(int value)
        {
            return value < 0 ? -value : value;
        }
    }
}
