using System;
using System.Collections.Generic;

namespace MonsterPouch.Gameplay.Board
{
    public static class BoardPathfinder
    {
        private static readonly int[] DirX = { 0, 1, 0, -1 };
        private static readonly int[] DirY = { 1, 0, -1, 0 };

        internal const int CellCount = BoardManager.Width * BoardManager.Height;
        internal static int Index(BoardCell cell) => cell.Y * BoardManager.Width + cell.X;
        internal static BoardCell Cell(BoardManager board, int index) =>
            board.GetCell(index % BoardManager.Width, index / BoardManager.Width);

        // A cell enters this queue once. The board bounds both stack buffers.
        internal static bool CalculateReachableDistances(BoardManager boardManager,
            IBoardUnit unit, Span<int> distances)
        {
            if (boardManager == null || unit == null || unit.CurrentCell == null ||
                !IsManagedCell(boardManager, unit.CurrentCell) ||
                !ReferenceEquals(unit.CurrentCell.OccupiedBy, unit) || distances.Length != CellCount)
                return false;

            distances.Fill(-1);
            Span<int> queue = stackalloc int[CellCount];
            int head = 0, tail = 0;
            int start = Index(unit.CurrentCell);
            queue[tail++] = start;
            distances[start] = 0;
            while (head < tail)
            {
                int current = queue[head++];
                int x = current % BoardManager.Width, y = current / BoardManager.Width;
                for (int direction = 0; direction < 4; direction++)
                {
                    BoardCell next = boardManager.GetCell(x + DirX[direction], y + DirY[direction]);
                    if (next == null) continue;
                    int index = Index(next);
                    if (distances[index] >= 0 || !IsTraversable(next, unit)) continue;
                    distances[index] = distances[current] + 1;
                    queue[tail++] = index;
                }
            }
            return true;
        }

        public static bool TryFindPath(BoardManager boardManager, IBoardUnit unit,
            BoardCell startCell, BoardCell targetCell, List<BoardCell> path)
        {
            if (path == null) return false;
            path.Clear();
            return Search(boardManager, unit, startCell, targetCell, path, out _);
        }

        internal static bool TryFindNextStep(BoardManager board, IBoardUnit unit,
            BoardCell start, BoardCell target, out BoardCell next) =>
            Search(board, unit, start, target, null, out next);

        // Reconstruct the full route only for callers that need more than its first step.
        private static bool Search(BoardManager board, IBoardUnit unit, BoardCell start,
            BoardCell target, List<BoardCell> path, out BoardCell next)
        {
            next = null;
            if (board == null || unit == null || start == null || target == null ||
                !IsManagedCell(board, start) || !IsManagedCell(board, target) ||
                !ReferenceEquals(unit.CurrentCell, start) || !ReferenceEquals(start.OccupiedBy, unit))
                return false;
            if (ReferenceEquals(start, target)) return true;
            if (!IsTraversable(target, unit)) return false;

            Span<int> open = stackalloc int[CellCount];
            Span<int> parent = stackalloc int[CellCount];
            Span<int> cost = stackalloc int[CellCount];
            const int unseen = -1, closed = -2;
            cost.Fill(unseen);
            int origin = Index(start);
            open[0] = origin;
            int count = 1;
            cost[origin] = 0;
            while (count > 0)
            {
                int best = BestOpenIndex(board, open.Slice(0, count), cost, target);
                int current = open[best];
                if (current == Index(target))
                {
                    while (current != origin)
                    {
                        if (path != null) path.Add(Cell(board, current));
                        if (parent[current] == origin) next = Cell(board, current);
                        current = parent[current];
                    }
                    path?.Reverse();
                    return true;
                }

                open[best] = open[--count];
                int newCost = cost[current] + 1;
                cost[current] = closed;
                int x = current % BoardManager.Width, y = current / BoardManager.Width;
                for (int i = 0; i < 4; i++)
                {
                    BoardCell neighbor = board.GetCell(x + DirX[i], y + DirY[i]);
                    if (neighbor == null) continue;
                    int index = Index(neighbor);
                    int previous = cost[index];
                    if (previous == closed || (previous != unseen && previous <= newCost) ||
                        !IsTraversable(neighbor, unit)) continue;
                    if (previous == unseen) open[count++] = index;
                    parent[index] = current;
                    cost[index] = newCost;
                }
            }
            return false;
        }

        private static bool IsManagedCell(BoardManager boardManager, BoardCell cell)
        {
            BoardCell managed = boardManager.GetCell(cell.X, cell.Y);
            return ReferenceEquals(managed, cell);
        }

        private static bool IsTraversable(BoardCell cell, IBoardUnit unit)
        {
            if (cell.IsBlocked)
                return false;

            if (cell.OccupiedBy != null && !ReferenceEquals(cell.OccupiedBy, unit))
                return false;

            if (cell.ReservedBy != null && !ReferenceEquals(cell.ReservedBy, unit))
                return false;

            return true;
        }

        private static int GetManhattanDistance(BoardCell a, BoardCell b)
        {
            int dx = a.X - b.X;
            int dy = a.Y - b.Y;
            return (dx < 0 ? -dx : dx) + (dy < 0 ? -dy : dy);
        }

        // Exact tie order: total cost, remaining distance, higher value, then row and column.
        private static int BestOpenIndex(BoardManager board, ReadOnlySpan<int> open,
            ReadOnlySpan<int> cost, BoardCell target)
        {
            int best = 0;
            BoardCell bestCell = Cell(board, open[0]);
            int bestH = GetManhattanDistance(bestCell, target);
            int bestF = cost[open[0]] + bestH;
            for (int i = 1; i < open.Length; i++)
            {
                BoardCell cell = Cell(board, open[i]);
                int h = GetManhattanDistance(cell, target);
                int f = cost[open[i]] + h;
                if (f > bestF || (f == bestF && h > bestH)) continue;
                if (f == bestF && h == bestH &&
                    (cell.Value < bestCell.Value ||
                    (cell.Value == bestCell.Value && open[i] >= open[best]))) continue;
                best = i;
                bestCell = cell;
                bestF = f;
                bestH = h;
            }
            return best;
        }
    }
}
