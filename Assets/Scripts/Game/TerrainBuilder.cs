using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>Turns the simulation's height grid and scenery into meshes, one chunk at a time.</summary>
    public static class TerrainBuilder
    {
        public const int ChunkCells = 30;
        public const int ChunksPerSide = WorldMap.Size / ChunkCells;

        public static Mesh Ground(SurfaceGrid grid, int chunkX, int chunkZ)
        {
            const int steps = ChunkCells * SurfaceGrid.Detail, side = steps + 1;
            int x0 = chunkX * steps, z0 = chunkZ * steps;
            var vertices = new Vector3[side * side];
            var normals = new Vector3[side * side];
            var colors = new Color[side * side];
            var weights = new Vector4[side * side];
            for (int z = 0; z < side; z++)
                for (int x = 0; x < side; x++)
                {
                    int i = z * side + x;
                    Vector3 p = grid.Point(x0 + x, z0 + z);
                    vertices[i] = p;
                    normals[i] = grid.Normal(x0 + x, z0 + z);
                    colors[i] = Dust(p.y);
                    weights[i] = grid.Weights(x0 + x, z0 + z);
                }

            var triangles = new int[steps * steps * 6];
            int t = 0;
            for (int z = 0; z < steps; z++)
                for (int x = 0; x < steps; x++)
                {
                    int i = z * side + x;
                    triangles[t++] = i;
                    triangles[t++] = i + side;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + 1;
                    triangles[t++] = i + side;
                    triangles[t++] = i + side + 1;
                }

            var mesh = new Mesh { name = $"Ground {chunkX},{chunkZ}" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetColors(colors);
            mesh.SetUVs(0, weights);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Plants. <see cref="SurfaceScatter"/> places the rocks.</summary>
        public static Mesh Scenery(WorldMap map, int chunkX, int chunkZ)
        {
            var k = new MeshKit();
            const float size = ChunkCells * WorldMap.CellSize;
            int seed = 0;
            foreach (Decor d in map.Decor)
            {
                seed += 3;
                if (d.Kind == DecorKind.Boulder) continue;
                if ((int)(d.Pos.X / size) != chunkX || (int)(d.Pos.Z / size) != chunkZ) continue;
                k.Place(new Vector3(d.Pos.X, map.HeightAt(d.Pos), d.Pos.Z), Quaternion.Euler(0, d.Heading, 0), d.Scale);
                Models.AddDecor(k, d, seed);
            }
            return k.Build($"Scenery {chunkX},{chunkZ}");
        }

        private static Color Dust(float height) => Color.Lerp(Palette.GroundLow, Palette.GroundHigh, Mathf.InverseLerp(-4f, 5.5f, height));

        /// <summary>Colour of a cell on the mini map.</summary>
        public static Color CellColor(WorldMap map, int x, int z, int half)
        {
            int i = WorldMap.Index(x, z);
            float height = map.HeightAt(WorldMap.CellCentre(x, z));
            Color c;
            if (map.Cells[i] == Core.Ground.Cliff) c = Palette.Cliff;
            else
            {
                c = Dust(height);
                if (map.Gravel[i]) c = Color.Lerp(c, Palette.Gravel, 0.75f);
                else if (map.Cells[i] == Core.Ground.Rough) c = Color.Lerp(c, Palette.Rough, 0.7f);
            }
            c *= 0.94f + 0.12f * MeshKit.Hash(x, z, half);
            c.a = 1f;
            return c;
        }
    }
}
