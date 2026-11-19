using System;
using System.Collections.Generic;

namespace MaidInLAN.Core;

/// <summary>
/// The café floor as a grid of walkable / blocked cells, used for pathfinding.
/// The Godot client builds it from the level (floor tiles minus furniture footprints);
/// later the server can build the same grid from the café layout data.
/// </summary>
public class NavGrid
{
    public int Width { get; }
    public int Height { get; }
    public float CellSize { get; }
    private readonly bool[] _blocked;

    public NavGrid(int width, int height, float cellSize)
    {
        Width = width;
        Height = height;
        CellSize = cellSize;
        _blocked = new bool[width * height];
    }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
    public bool IsWalkable(int x, int y) => InBounds(x, y) && !_blocked[y * Width + x];
    public void SetBlocked(int x, int y, bool blocked) => _blocked[y * Width + x] = blocked;

    public (int X, int Y) CellOf(Point2 p) => ((int)MathF.Floor(p.X / CellSize), (int)MathF.Floor(p.Y / CellSize));
    public Point2 CenterOf(int x, int y) => new((x + 0.5f) * CellSize, (y + 0.5f) * CellSize);

    /// <summary>True if a straight walk from a to b only crosses walkable cells.</summary>
    public bool HasLineOfSight(Point2 a, Point2 b)
    {
        float distance = a.DistanceTo(b);
        int steps = Math.Max(1, (int)(distance / (CellSize / 4)));
        for (int i = 0; i <= steps; i++)
        {
            float t = (float)i / steps;
            var (x, y) = CellOf(new Point2(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
            if (!IsWalkable(x, y)) return false;
        }
        return true;
    }

    /// <summary>The walkable cell nearest to <paramref name="p"/> (searching outwards ring by ring).</summary>
    public (int X, int Y)? NearestWalkable(Point2 p)
    {
        var (cx, cy) = CellOf(p);
        for (int radius = 0; radius < Math.Max(Width, Height); radius++)
            for (int dy = -radius; dy <= radius; dy++)
                for (int dx = -radius; dx <= radius; dx++)
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == radius && IsWalkable(cx + dx, cy + dy))
                        return (cx + dx, cy + dy);
        return null;
    }
}

/// <summary>
/// A* pathfinding on a NavGrid (8 directions, no cutting through blocked corners), followed by
/// "string pulling": waypoints that can be skipped because there is a clear straight line are
/// removed, so characters walk diagonally across open floor instead of in zig-zags.
/// </summary>
public static class Pathfinder
{
    private static readonly (int dx, int dy, float cost)[] Directions =
    {
        (1, 0, 1f), (-1, 0, 1f), (0, 1, 1f), (0, -1, 1f),
        (1, 1, 1.414f), (1, -1, 1.414f), (-1, 1, 1.414f), (-1, -1, 1.414f),
    };

    /// <summary>Returns the waypoints from <paramref name="from"/> to <paramref name="to"/> (excluding
    /// the start, including the exact end point), or null when there is no way.</summary>
    public static List<Point2> FindPath(NavGrid grid, Point2 from, Point2 to)
    {
        var start = grid.NearestWalkable(from);
        var goal = grid.NearestWalkable(to);
        if (start == null || goal == null) return null;

        var cells = AStar(grid, start.Value, goal.Value);
        if (cells == null) return null;

        var points = new List<Point2>();
        foreach (var (x, y) in cells) points.Add(grid.CenterOf(x, y));
        points[^1] = to; // finish exactly on the requested spot

        return Smooth(grid, from, points);
    }

    private static List<(int X, int Y)> AStar(NavGrid grid, (int X, int Y) start, (int X, int Y) goal)
    {
        var open = new PriorityQueue<(int X, int Y), float>();
        var cameFrom = new Dictionary<(int, int), (int, int)>();
        var cost = new Dictionary<(int, int), float> { [start] = 0 };
        open.Enqueue(start, 0);

        while (open.Count > 0)
        {
            var current = open.Dequeue();
            if (current == goal) return Reconstruct(cameFrom, current);

            foreach (var (dx, dy, stepCost) in Directions)
            {
                int nx = current.X + dx, ny = current.Y + dy;
                if (!grid.IsWalkable(nx, ny)) continue;
                // Diagonal moves may not squeeze between two blocked cells.
                if (dx != 0 && dy != 0 && (!grid.IsWalkable(current.X + dx, current.Y) || !grid.IsWalkable(current.X, current.Y + dy)))
                    continue;

                float newCost = cost[current] + stepCost;
                var next = (nx, ny);
                if (cost.TryGetValue(next, out float old) && old <= newCost) continue;
                cost[next] = newCost;
                cameFrom[next] = current;
                float heuristic = MathF.Sqrt((nx - goal.X) * (nx - goal.X) + (ny - goal.Y) * (ny - goal.Y));
                open.Enqueue(next, newCost + heuristic);
            }
        }
        return null;
    }

    private static List<(int X, int Y)> Reconstruct(Dictionary<(int, int), (int, int)> cameFrom, (int X, int Y) current)
    {
        var path = new List<(int X, int Y)> { current };
        while (cameFrom.TryGetValue(current, out var previous))
        {
            current = previous;
            path.Add(current);
        }
        path.Reverse();
        return path;
    }

    private static List<Point2> Smooth(NavGrid grid, Point2 from, List<Point2> points)
    {
        var result = new List<Point2>();
        Point2 anchor = from;
        int i = 0;
        while (i < points.Count)
        {
            // Jump to the furthest waypoint we can still see in a straight line.
            int furthest = i;
            for (int j = points.Count - 1; j > i; j--)
            {
                if (grid.HasLineOfSight(anchor, points[j]))
                {
                    furthest = j;
                    break;
                }
            }
            result.Add(points[furthest]);
            anchor = points[furthest];
            i = furthest + 1;
        }
        return result;
    }
}
