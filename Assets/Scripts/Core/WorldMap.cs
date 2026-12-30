using System;
using System.Collections.Generic;

namespace PlanetX.Core
{
    public enum Ground : byte
    {
        Flat = 0,  // rover and astronaut
        Rough = 1, // astronaut only
        Cliff = 2  // nobody
    }

    public enum DecorKind : byte { Tree, Shrub, Boulder }

    /// <summary>Scenery. It has no gameplay use yet; boulders sit on ground that is already impassable to the rover.</summary>
    public readonly struct Decor
    {
        public readonly DecorKind Kind;
        public readonly Vec2 Pos;
        public readonly float Scale;
        public readonly float Heading;
        public Decor(DecorKind kind, Vec2 pos, float scale, float heading) { Kind = kind; Pos = pos; Scale = scale; Heading = heading; }
    }

    /// <summary>The planet surface: heights, passability, scenery and exploration. Fully determined by its seed.</summary>
    public sealed class WorldMap
    {
        public const int Size = 120;          // cells per side
        public const float CellSize = 2f;     // metres
        public const float Extent = Size * CellSize;

        public const float RoverMaxSlope = 0.42f;
        public const float WalkMaxSlope = 0.85f;

        public readonly int Seed;
        public readonly float[] Heights = new float[(Size + 1) * (Size + 1)];
        public readonly Ground[] Cells = new Ground[Size * Size];
        public readonly bool[] Gravel = new bool[Size * Size];
        public readonly bool[] HasTree = new bool[Size * Size];
        /// <summary>Cells covered by the ship. Changes whenever the ship relocates.</summary>
        public readonly bool[] Blocked = new bool[Size * Size];
        public readonly bool[] Explored = new bool[Size * Size];
        public readonly List<Decor> Decor = new List<Decor>();

        /// <summary>Goes up whenever <see cref="Explored"/> changes, so views know when to redraw.</summary>
        public int ExploredVersion { get; private set; }

        private readonly bool[] _roverRegion = new bool[Size * Size];
        private readonly bool[] _walkRegion = new bool[Size * Size];

        public WorldMap(int seed)
        {
            Seed = seed;
            // A few noise fields split the map badly. Retry until one connected area covers most of it.
            for (int attempt = 0; attempt < 24; attempt++)
            {
                BuildHeights(unchecked(seed + attempt * 7919));
                Classify();
                int roverCells = LargestRegion(false, _roverRegion);
                if (roverCells > Size * Size * 0.55f) break;
            }
            KeepWalkRegionAroundRoverRegion();
            BuildScenery(new Rng(seed ^ 0x5F3759));
        }

        // ---- Coordinates ---------------------------------------------------------------------------------

        public static int Index(int x, int z) => z * Size + x;
        public static bool InBounds(int x, int z) => x >= 0 && z >= 0 && x < Size && z < Size;
        public static int CellCoord(float metres) => Math.Clamp((int)MathF.Floor(metres / CellSize), 0, Size - 1);
        public static int CellIndex(Vec2 p) => Index(CellCoord(p.X), CellCoord(p.Z));
        public static Vec2 CellCentre(int x, int z) => new Vec2((x + 0.5f) * CellSize, (z + 0.5f) * CellSize);
        public static Vec2 CellCentre(int index) => CellCentre(index % Size, index / Size);
        public static Vec2 Clamp(Vec2 p) => new Vec2(Math.Clamp(p.X, 0.01f, Extent - 0.01f), Math.Clamp(p.Z, 0.01f, Extent - 0.01f));

        private float VertexHeight(int x, int z) => Heights[z * (Size + 1) + x];

        /// <summary>Ground height. Matches the rendered mesh exactly: each cell is split along its (1,0)-(0,1) diagonal.</summary>
        public float HeightAt(Vec2 p)
        {
            p = Clamp(p);
            int x = CellCoord(p.X), z = CellCoord(p.Z);
            float fx = p.X / CellSize - x, fz = p.Z / CellSize - z;
            float h10 = VertexHeight(x + 1, z), h01 = VertexHeight(x, z + 1);
            if (fx + fz <= 1f)
            {
                float h00 = VertexHeight(x, z);
                return h00 + (h10 - h00) * fx + (h01 - h00) * fz;
            }
            float h11 = VertexHeight(x + 1, z + 1);
            return h11 + (h01 - h11) * (1 - fx) + (h10 - h11) * (1 - fz);
        }

        // ---- Passability ---------------------------------------------------------------------------------

        public bool IsPassable(int x, int z, bool rover)
        {
            if (!InBounds(x, z)) return false;
            int i = Index(x, z);
            if (Blocked[i]) return false;
            return rover ? Cells[i] == Ground.Flat : Cells[i] != Ground.Cliff;
        }

        public bool IsPassable(Vec2 p, bool rover) =>
            p.X >= 0 && p.Z >= 0 && p.X < Extent && p.Z < Extent && IsPassable(CellCoord(p.X), CellCoord(p.Z), rover);

        /// <summary>True if the point belongs to the main area that everything important is placed in.</summary>
        public bool InMainRegion(Vec2 p, bool rover) => (rover ? _roverRegion : _walkRegion)[CellIndex(p)];

        public void SetShipFootprint(Vec2 centre)
        {
            Array.Clear(Blocked, 0, Blocked.Length);
            ForCellsWithin(centre, Balance.ShipRadius, i => Blocked[i] = true);
        }

        // ---- Exploration ---------------------------------------------------------------------------------

        public bool IsExplored(Vec2 p) => Explored[CellIndex(p)];

        public void Reveal(Vec2 centre, float radius)
        {
            bool changed = false;
            ForCellsWithin(centre, radius, i =>
            {
                if (Explored[i]) return;
                Explored[i] = true;
                changed = true;
            });
            if (changed) ExploredVersion++;
        }

        private static void ForCellsWithin(Vec2 centre, float radius, Action<int> visit)
        {
            int x0 = CellCoord(centre.X - radius), x1 = CellCoord(centre.X + radius);
            int z0 = CellCoord(centre.Z - radius), z1 = CellCoord(centre.Z + radius);
            float r2 = radius * radius;
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                    if ((CellCentre(x, z) - centre).SqrLength <= r2) visit(Index(x, z));
        }

        // ---- Generation ----------------------------------------------------------------------------------

        private void BuildHeights(int seed)
        {
            var plateau = new Noise(seed);
            var ramps = new Noise(seed ^ 0x1234567);
            var bumps = new Noise(seed ^ 0x7654321);
            for (int z = 0; z <= Size; z++)
            {
                for (int x = 0; x <= Size; x++)
                {
                    float n = plateau.Fbm(x * 0.042f, z * 0.042f, 2);
                    // The ramp field decides whether a plateau edge is a sheer cliff or a drivable slope.
                    float ramp = SmoothStep(0.42f, 0.62f, ramps.Sample(x * 0.07f, z * 0.07f));
                    float w = 0.012f + ramp * 0.26f;
                    float h = 4.5f * SmoothStep(0.60f - w, 0.60f + w, n)
                            - 4.0f * (1 - SmoothStep(0.33f - w, 0.33f + w, n));
                    h += bumps.Fbm(x * 0.12f, z * 0.12f, 2) * 0.9f;

                    // A crater wall all the way round keeps everyone on the map.
                    int edge = Math.Min(Math.Min(x, z), Math.Min(Size - x, Size - z));
                    if (edge < 5) h += (5 - edge) * 2.6f;
                    Heights[z * (Size + 1) + x] = h;
                }
            }
        }

        private void Classify()
        {
            var gravel = new Noise(Seed ^ 0x2468ACE);
            var rubble = new Noise(Seed ^ 0x13579BD);
            for (int z = 0; z < Size; z++)
            {
                for (int x = 0; x < Size; x++)
                {
                    float a = VertexHeight(x, z), b = VertexHeight(x + 1, z), c = VertexHeight(x, z + 1), d = VertexHeight(x + 1, z + 1);
                    float slope = (MathF.Max(MathF.Max(a, b), MathF.Max(c, d)) - MathF.Min(MathF.Min(a, b), MathF.Min(c, d))) / CellSize;
                    int i = Index(x, z);
                    bool border = x < 5 || z < 5 || x >= Size - 5 || z >= Size - 5;
                    Cells[i] = border || slope > WalkMaxSlope ? Ground.Cliff : slope > RoverMaxSlope ? Ground.Rough : Ground.Flat;
                    // Boulder fields: level, but only passable on foot.
                    if (Cells[i] == Ground.Flat && rubble.Fbm(x * 0.13f, z * 0.13f, 2) > 0.76f) Cells[i] = Ground.Rough;
                    Gravel[i] = Cells[i] == Ground.Flat && gravel.Fbm(x * 0.1f, z * 0.1f, 2) > 0.68f;
                }
            }
        }

        private int LargestRegion(bool walk, bool[] result)
        {
            var seen = new bool[Size * Size];
            var best = new List<int>();
            for (int i = 0; i < seen.Length; i++)
            {
                if (seen[i] || !Open(i, walk)) continue;
                List<int> region = Flood(i, walk, seen);
                if (region.Count > best.Count) best = region;
            }
            Array.Clear(result, 0, result.Length);
            foreach (int i in best) result[i] = true;
            return best.Count;
        }

        private void KeepWalkRegionAroundRoverRegion()
        {
            int start = Array.IndexOf(_roverRegion, true);
            Array.Clear(_walkRegion, 0, _walkRegion.Length);
            if (start < 0) return;
            foreach (int i in Flood(start, true, new bool[Size * Size])) _walkRegion[i] = true;
        }

        private bool Open(int i, bool walk) => walk ? Cells[i] != Ground.Cliff : Cells[i] == Ground.Flat;

        private List<int> Flood(int start, bool walk, bool[] seen)
        {
            var region = new List<int> { start };
            seen[start] = true;
            for (int head = 0; head < region.Count; head++)
            {
                int x = region[head] % Size, z = region[head] / Size;
                Visit(x + 1, z);
                Visit(x - 1, z);
                Visit(x, z + 1);
                Visit(x, z - 1);
            }
            return region;

            void Visit(int x, int z)
            {
                if (!InBounds(x, z)) return;
                int i = Index(x, z);
                if (seen[i] || !Open(i, walk)) return;
                seen[i] = true;
                region.Add(i);
            }
        }

        private void BuildScenery(Rng rng)
        {
            var growth = new Noise(Seed ^ 0x55AA55);
            for (int z = 5; z < Size - 5; z++)
            {
                for (int x = 5; x < Size - 5; x++)
                {
                    int i = Index(x, z);
                    var pos = CellCentre(x, z) + new Vec2(rng.Range(-0.7f, 0.7f), rng.Range(-0.7f, 0.7f));
                    float density = growth.Fbm(x * 0.09f, z * 0.09f, 2);
                    if (Cells[i] == Ground.Rough)
                    {
                        if (rng.Chance(0.5f)) Decor.Add(new Decor(DecorKind.Boulder, pos, rng.Range(0.7f, 1.5f), rng.Range(0f, 360f)));
                    }
                    else if (Cells[i] == Ground.Flat && !Gravel[i] && density > 0.56f)
                    {
                        if (rng.Chance(0.05f))
                        {
                            Decor.Add(new Decor(DecorKind.Tree, pos, rng.Range(0.8f, 1.35f), rng.Range(0f, 360f)));
                            HasTree[i] = true;
                        }
                        else if (rng.Chance(0.12f))
                        {
                            Decor.Add(new Decor(DecorKind.Shrub, pos, rng.Range(0.6f, 1.2f), rng.Range(0f, 360f)));
                        }
                    }
                }
            }
        }

        private static float SmoothStep(float lo, float hi, float v)
        {
            float t = Math.Clamp((v - lo) / (hi - lo), 0f, 1f);
            return t * t * (3 - 2 * t);
        }
    }
}
