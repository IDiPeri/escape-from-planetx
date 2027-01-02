using System;
using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>
    /// A finer copy of the simulation's height grid, just for looks. Where anyone can stand it matches
    /// <see cref="WorldMap.HeightAt"/> exactly, so nothing floats or sinks. Only cliffs get extra relief.
    /// </summary>
    public sealed class SurfaceGrid
    {
        /// <summary>Steps per map cell.</summary>
        public const int Detail = 3;
        public const int Side = WorldMap.Size * Detail + 1;
        public const float Step = WorldMap.CellSize / Detail;

        private readonly WorldMap _map;
        private readonly float[] _heights = new float[Side * Side];
        private readonly Vector4[] _weights = new Vector4[Side * Side];

        public SurfaceGrid(WorldMap map)
        {
            _map = map;
            for (int z = 0; z < Side; z++)
                for (int x = 0; x < Side; x++)
                {
                    Vector4 w = Weigh(x, z);
                    float h = CoarseHeight(x, z);
                    if (InsideCliff(x, z))
                    {
                        // Starts at zero on the rim, so the cliff joins the ground without a gap.
                        float amount = Mathf.Clamp01((w.x - 0.5f) * 2f);
                        float ledges = Mathf.PerlinNoise(x * 0.31f + 7f, z * 0.31f + 3f) + 0.5f * Mathf.PerlinNoise(x * 0.83f, z * 0.83f) - 0.75f;
                        h += amount * ledges * 1.1f;
                    }
                    _weights[z * Side + x] = w;
                    _heights[z * Side + x] = h;
                }
        }

        public Vector3 Point(int x, int z) => new Vector3(x * Step, Height(x, z), z * Step);

        public float Height(int x, int z) => _heights[Mathf.Clamp(z, 0, Side - 1) * Side + Mathf.Clamp(x, 0, Side - 1)];

        /// <summary>Share of cliff, rough ground, gravel and ice at a point.</summary>
        public Vector4 Weights(int x, int z) => _weights[z * Side + x];

        /// <summary>Measured over more than one step, which rounds off the edges between the large triangles.</summary>
        public Vector3 Normal(int x, int z)
        {
            const int reach = 2;
            return new Vector3(Height(x - reach, z) - Height(x + reach, z), 2f * reach * Step, Height(x, z - reach) - Height(x, z + reach)).normalized;
        }

        /// <summary>
        /// For every map cell, the height below which the terrain blocks the sun (red) and the ground itself (green).
        /// Volumetric light reads this instead of the shadow map.
        /// </summary>
        public Texture2D SunShade(Vector3 towardsSun)
        {
            const int size = WorldMap.Size * 2;
            var pixels = new Color[size * size];
            float run = new Vector2(towardsSun.x, towardsSun.z).magnitude, rise = towardsSun.y / run;
            float dirX = towardsSun.x / run, dirZ = towardsSun.z / run;
            const float cell = WorldMap.Extent / size;
            for (int z = 0; z < size; z++)
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) * cell, pz = (z + 0.5f) * cell;
                    float ground = At(px, pz), shade = ground - 2f;
                    for (float d = cell; d < 18f; d += cell)
                        shade = Mathf.Max(shade, At(px + dirX * d, pz + dirZ * d) - d * rise);
                    pixels[z * size + x] = new Color(shade, ground, 0, 0);
                }
            var texture = new Texture2D(size, size, TextureFormat.RGHalf, false, true) { name = "Sun shade", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;

            float At(float mx, float mz) => Height(Mathf.RoundToInt(mx / Step), Mathf.RoundToInt(mz / Step));
        }

        private float CoarseHeight(int x, int z)
        {
            int cx = Math.Min(x / Detail, WorldMap.Size - 1), cz = Math.Min(z / Detail, WorldMap.Size - 1);
            float fx = (float)(x - cx * Detail) / Detail, fz = (float)(z - cz * Detail) / Detail;
            float h00 = Corner(cx, cz), h10 = Corner(cx + 1, cz), h01 = Corner(cx, cz + 1), h11 = Corner(cx + 1, cz + 1);
            // The same diagonal as in WorldMap.HeightAt.
            return fx + fz <= 1f ? h00 + (h10 - h00) * fx + (h01 - h00) * fz : h11 + (h01 - h11) * (1 - fx) + (h10 - h11) * (1 - fz);
        }

        private float Corner(int x, int z) => _map.Heights[z * (WorldMap.Size + 1) + x];

        /// <summary>True if every cell that touches this point is a cliff.</summary>
        private bool InsideCliff(int x, int z)
        {
            int x0 = Math.Max(0, (x - 1) / Detail), x1 = Math.Min(WorldMap.Size - 1, x / Detail);
            int z0 = Math.Max(0, (z - 1) / Detail), z1 = Math.Min(WorldMap.Size - 1, z / Detail);
            for (int cz = z0; cz <= z1; cz++)
                for (int cx = x0; cx <= x1; cx++)
                    if (_map.Cells[WorldMap.Index(cx, cz)] != Core.Ground.Cliff) return false;
            return true;
        }

        private Vector4 Weigh(int x, int z)
        {
            Vector4 w = WeighAt((float)x / Detail, (float)z / Detail);
            // Cells are square; patches of gravel and rubble are not. Cliffs stay where they are, they block the way.
            float cliff = w.x;
            w = WeighAt((float)x / Detail + Wander(x, z, 11f), (float)z / Detail + Wander(x, z, 57f));
            w.x = cliff;
            // Ice lies in scattered patches, so low ground does not look like a lake.
            float low = Mathf.InverseLerp(-1.9f, -3.1f, CoarseHeight(x, z)) * Mathf.Clamp01(1f - 2f * (w.x + w.y));
            w.w = low * Mathf.InverseLerp(0.50f, 0.72f, Mathf.PerlinNoise(x * 0.075f + 31f, z * 0.075f + 17f));
            return w;

            static float Wander(int x, int z, float offset) =>
                (Mathf.PerlinNoise(x * 0.16f + offset, z * 0.16f) - 0.5f) * 1.5f + (Mathf.PerlinNoise(x * 0.5f, z * 0.5f + offset) - 0.5f) * 0.6f;
        }

        /// <summary>Blends between the centres of the four nearest cells. Takes map cells.</summary>
        private Vector4 WeighAt(float fx, float fz)
        {
            fx -= 0.5f;
            fz -= 0.5f;
            int cx = Mathf.FloorToInt(fx), cz = Mathf.FloorToInt(fz);
            fx -= cx;
            fz -= cz;
            return Vector4.Lerp(
                Vector4.Lerp(Cell(cx, cz), Cell(cx + 1, cz), fx),
                Vector4.Lerp(Cell(cx, cz + 1), Cell(cx + 1, cz + 1), fx), fz);
        }

        private Vector4 Cell(int x, int z)
        {
            int i = WorldMap.Index(Mathf.Clamp(x, 0, WorldMap.Size - 1), Mathf.Clamp(z, 0, WorldMap.Size - 1));
            Core.Ground kind = _map.Cells[i];
            return new Vector4(kind == Core.Ground.Cliff ? 1 : 0, kind == Core.Ground.Rough ? 1 : 0, _map.Gravel[i] ? 1 : 0, 0);
        }
    }
}
