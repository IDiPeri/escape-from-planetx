using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>Turns the simulation's height grid and scenery into meshes, one chunk at a time.</summary>
    public static class TerrainBuilder
    {
        public const int ChunkCells = 30;
        public const int ChunksPerSide = WorldMap.Size / ChunkCells;

        public static Mesh Ground(WorldMap map, int chunkX, int chunkZ)
        {
            var k = new MeshKit();
            for (int z = chunkZ * ChunkCells; z < (chunkZ + 1) * ChunkCells; z++)
            {
                for (int x = chunkX * ChunkCells; x < (chunkX + 1) * ChunkCells; x++)
                {
                    Vector3 p00 = Vertex(map, x, z), p10 = Vertex(map, x + 1, z), p01 = Vertex(map, x, z + 1), p11 = Vertex(map, x + 1, z + 1);
                    k.Triangle(p00, p01, p10, CellColor(map, x, z, 0));
                    k.Triangle(p10, p01, p11, CellColor(map, x, z, 1));
                }
            }
            return k.Build($"Ground {chunkX},{chunkZ}");
        }

        public static Mesh Scenery(WorldMap map, int chunkX, int chunkZ)
        {
            var k = new MeshKit();
            const float size = ChunkCells * WorldMap.CellSize;
            int seed = 0;
            foreach (Decor d in map.Decor)
            {
                seed += 3;
                if ((int)(d.Pos.X / size) != chunkX || (int)(d.Pos.Z / size) != chunkZ) continue;
                k.Place(new Vector3(d.Pos.X, map.HeightAt(d.Pos), d.Pos.Z), Quaternion.Euler(0, d.Heading, 0), d.Scale);
                Models.AddDecor(k, d, seed);
            }
            return k.Build($"Scenery {chunkX},{chunkZ}");
        }

        /// <summary>Also used by the mini map, so both always agree.</summary>
        public static Color CellColor(WorldMap map, int x, int z, int half)
        {
            int i = WorldMap.Index(x, z);
            float height = map.HeightAt(WorldMap.CellCentre(x, z));
            Color c;
            if (map.Cells[i] == Core.Ground.Cliff) c = Palette.Cliff;
            else
            {
                c = Color.Lerp(Palette.GroundLow, Palette.GroundHigh, Mathf.InverseLerp(-4f, 5.5f, height));
                if (map.Gravel[i]) c = Color.Lerp(c, Palette.Gravel, 0.75f);
                else if (map.Cells[i] == Core.Ground.Rough) c = Color.Lerp(c, Palette.Rough, 0.7f);
            }
            c *= 0.94f + 0.12f * MeshKit.Hash(x, z, half);
            c.a = 1f;
            return c;
        }

        private static Vector3 Vertex(WorldMap map, int x, int z) =>
            new Vector3(x * WorldMap.CellSize, map.Heights[z * (WorldMap.Size + 1) + x], z * WorldMap.CellSize);
    }
}
