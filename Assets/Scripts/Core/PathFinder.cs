using System;
using System.Collections.Generic;

namespace PlanetX.Core
{
    /// <summary>A* over the map grid, followed by line-of-sight smoothing.</summary>
    public sealed class PathFinder
    {
        private const float TreePenalty = 4f;
        private const float Diagonal = 1.41421356f;

        private readonly WorldMap _map;
        private readonly float[] _cost = new float[WorldMap.Size * WorldMap.Size];
        private readonly int[] _from = new int[WorldMap.Size * WorldMap.Size];
        private readonly int[] _visit = new int[WorldMap.Size * WorldMap.Size]; // generation stamps, so arrays need no clearing
        private readonly bool[] _closed = new bool[WorldMap.Size * WorldMap.Size];
        private int _generation;

        private readonly List<(float priority, int cell)> _heap = new List<(float, int)>();

        public PathFinder(WorldMap map) { _map = map; }

        /// <summary>
        /// Returns waypoints from <paramref name="start"/> towards <paramref name="goal"/>. If the goal cannot be reached,
        /// the path leads to the closest reachable cell. <paramref name="reached"/> tells the two cases apart.
        /// </summary>
        public List<Vec2> Find(Vec2 start, Vec2 goal, bool rover, out bool reached)
        {
            start = WorldMap.Clamp(start);
            goal = WorldMap.Clamp(goal);
            int startCell = WorldMap.CellIndex(start), goalCell = WorldMap.CellIndex(goal);
            int gx = goalCell % WorldMap.Size, gz = goalCell / WorldMap.Size;

            _generation++;
            _heap.Clear();
            Open(startCell, 0, -1);
            Push(Heuristic(startCell, gx, gz), startCell);

            int best = startCell;
            float bestH = Heuristic(startCell, gx, gz);
            while (_heap.Count > 0)
            {
                int cell = Pop();
                if (_closed[cell]) continue;
                _closed[cell] = true;
                float h = Heuristic(cell, gx, gz);
                if (h < bestH) { bestH = h; best = cell; }
                if (cell == goalCell) break;

                int cx = cell % WorldMap.Size, cz = cell / WorldMap.Size;
                for (int dz = -1; dz <= 1; dz++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int nx = cx + dx, nz = cz + dz;
                        if (!_map.IsPassable(nx, nz, rover)) continue;
                        bool diagonal = dx != 0 && dz != 0;
                        // Never cut across the corner of something solid.
                        if (diagonal && (!_map.IsPassable(cx + dx, cz, rover) || !_map.IsPassable(cx, cz + dz, rover))) continue;
                        int next = WorldMap.Index(nx, nz);
                        float cost = _cost[cell] + (diagonal ? Diagonal : 1f) + (_map.HasTree[next] ? TreePenalty : 0f);
                        if (_visit[next] == _generation && cost >= _cost[next]) continue;
                        Open(next, cost, cell);
                        Push(cost + Heuristic(next, gx, gz), next);
                    }
                }
            }

            reached = best == goalCell;
            var cells = new List<Vec2>();
            for (int c = best; c != -1; c = _from[c]) cells.Add(WorldMap.CellCentre(c));
            cells.Reverse();
            cells[0] = start;
            if (reached)
            {
                if (cells.Count == 1) cells.Add(goal);
                else cells[cells.Count - 1] = goal;
            }
            return Smooth(cells, rover);
        }

        private List<Vec2> Smooth(List<Vec2> points, bool rover)
        {
            var result = new List<Vec2>();
            int anchor = 0;
            while (anchor < points.Count - 1)
            {
                int next = anchor + 1;
                while (next + 1 < points.Count && ClearLine(points[anchor], points[next + 1], rover)) next++;
                result.Add(points[next]);
                anchor = next;
            }
            return result;
        }

        private bool ClearLine(Vec2 a, Vec2 b, bool rover)
        {
            Vec2 delta = b - a;
            float length = delta.Length;
            if (length < 1e-4f) return true;
            Vec2 side = new Vec2(-delta.Z, delta.X) * (0.45f / length);
            int steps = (int)MathF.Ceiling(length / 0.4f);
            for (int i = 1; i <= steps; i++)
            {
                Vec2 p = a + delta * (i / (float)steps);
                if (!Clear(p, rover) || !Clear(p + side, rover) || !Clear(p - side, rover)) return false;
            }
            return true;
        }

        private bool Clear(Vec2 p, bool rover) => _map.IsPassable(p, rover) && !_map.HasTree[WorldMap.CellIndex(p)];

        private void Open(int cell, float cost, int from)
        {
            _visit[cell] = _generation;
            _cost[cell] = cost;
            _from[cell] = from;
            _closed[cell] = false;
        }

        private static float Heuristic(int cell, int gx, int gz)
        {
            int dx = Math.Abs(cell % WorldMap.Size - gx), dz = Math.Abs(cell / WorldMap.Size - gz);
            return Math.Max(dx, dz) + (Diagonal - 1f) * Math.Min(dx, dz);
        }

        private void Push(float priority, int cell)
        {
            _heap.Add((priority, cell));
            int i = _heap.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (_heap[parent].priority <= _heap[i].priority) break;
                (_heap[parent], _heap[i]) = (_heap[i], _heap[parent]);
                i = parent;
            }
        }

        private int Pop()
        {
            int top = _heap[0].cell;
            int last = _heap.Count - 1;
            _heap[0] = _heap[last];
            _heap.RemoveAt(last);
            int i = 0;
            while (true)
            {
                int l = i * 2 + 1, r = l + 1, s = i;
                if (l < last && _heap[l].priority < _heap[s].priority) s = l;
                if (r < last && _heap[r].priority < _heap[s].priority) s = r;
                if (s == i) return top;
                (_heap[s], _heap[i]) = (_heap[i], _heap[s]);
                i = s;
            }
        }
    }
}
