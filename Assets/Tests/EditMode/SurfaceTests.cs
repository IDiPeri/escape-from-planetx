using NUnit.Framework;
using PlanetX.Core;
using PlanetX.Game;
using UnityEngine;

namespace PlanetX.Tests
{
    public class SurfaceTests
    {
        /// <summary>Units stand at the simulation's height. If the drawn ground differs, they float or sink.</summary>
        [Test]
        public void DrawnGroundMatchesTheSimulationWhereAnyoneCanStand()
        {
            for (int seed = 0; seed < 6; seed++)
            {
                var map = new WorldMap(seed);
                var grid = new SurfaceGrid(map);
                for (int z = 0; z < SurfaceGrid.Side; z++)
                    for (int x = 0; x < SurfaceGrid.Side; x++)
                    {
                        if (!TouchesOpenGround(map, x, z)) continue;
                        float expected = map.HeightAt(new Vec2(x * SurfaceGrid.Step, z * SurfaceGrid.Step));
                        if (Mathf.Abs(expected - grid.Height(x, z)) > 0.02f)
                            Assert.Fail($"seed {seed}, point {x},{z}: drawn at {grid.Height(x, z)}, simulated at {expected}");
                    }
            }
        }

        [Test]
        public void CliffsGetExtraRelief()
        {
            var map = new WorldMap(1234);
            var grid = new SurfaceGrid(map);
            int raised = 0;
            for (int z = 0; z < SurfaceGrid.Side; z++)
                for (int x = 0; x < SurfaceGrid.Side; x++)
                    if (Mathf.Abs(map.HeightAt(new Vec2(x * SurfaceGrid.Step, z * SurfaceGrid.Step)) - grid.Height(x, z)) > 0.05f) raised++;
            Assert.Greater(raised, 1000);
        }

        [Test]
        public void NeighbouringGroundChunksShareTheirEdge()
        {
            var grid = new SurfaceGrid(new WorldMap(7));
            Mesh left = TerrainBuilder.Ground(grid, 0, 1), right = TerrainBuilder.Ground(grid, 1, 1);
            const int side = TerrainBuilder.ChunkCells * SurfaceGrid.Detail + 1;
            Vector3[] a = left.vertices, b = right.vertices, na = left.normals, nb = right.normals;
            for (int z = 0; z < side; z++)
            {
                Assert.AreEqual(a[z * side + side - 1], b[z * side]);
                Assert.AreEqual(na[z * side + side - 1], nb[z * side]);
            }
            Object.DestroyImmediate(left);
            Object.DestroyImmediate(right);
        }

        [Test]
        public void BlenderArtIsComplete()
        {
            for (int i = 0; i < SurfaceArt.Boulders; i++) Check(SurfaceArt.Boulder(i), 1f);
            for (int i = 0; i < SurfaceArt.Pebbles; i++) Check(SurfaceArt.Pebble(i), 1f);
            for (int i = 0; i < SurfaceArt.Cliffs; i++) Check(SurfaceArt.Cliff(i), 0.5f);

            void Check(Mesh mesh, float radius)
            {
                Assert.IsTrue(mesh.isReadable, mesh.name + " must be readable");
                Assert.AreEqual(radius, mesh.bounds.extents.x, radius * 0.35f, mesh.name + " has the wrong size");
                Assert.AreEqual(mesh.vertexCount, mesh.colors.Length, mesh.name + " has no baked occlusion");
            }
        }

        [Test]
        public void MaterialsAndShadersWork()
        {
            foreach (Material m in new[] { SurfaceArt.Ground(), SurfaceArt.Rock("Rock", Color.white), MachineArt.Material("Machine", 1f, 0f) })
            {
                Assert.IsTrue(m.shader.isSupported, m.name);
                foreach (string texture in new[] { "_SurfaceAlbedo", "_SurfaceDetail" })
                    Assert.AreEqual(3, ((Texture2DArray)m.GetTexture(texture)).depth, m.name + texture);
                Object.DestroyImmediate(m);
            }
            Assert.IsTrue(Resources.Load<Material>("Surface/Rock").enableInstancing);
            foreach (string shader in new[] { "PlanetXSolid", "PlanetXFx", "PlanetXPost", "PlanetXSky", "PlanetXSoftShadows" })
                Assert.IsTrue(Resources.Load<Shader>("Shaders/" + shader).isSupported, shader);
        }

        /// <summary>The simulation and the slots in Models.cs expect machines of these sizes.</summary>
        [TestCase("Ship", 10f, 7f, true)]
        [TestCase("Rover", 3f, 3.1f, true)]
        [TestCase("Generator", 1.4f, 3.7f, true)]
        [TestCase("Turbine", 0.6f, 1.4f, false)]
        [TestCase("Battery", 1f, 0.6f, true)]
        public void MachinesFromBlenderAreCompleteAndOwned(string model, float height, float width, bool hasTrim)
        {
            Mesh mesh = MachineArt.Build(model, Color.magenta);
            Assert.AreEqual(height, mesh.bounds.size.y, height * 0.15f, "height");
            Assert.AreEqual(width, mesh.bounds.size.x, width * 0.15f, "width");
            var surface = new System.Collections.Generic.List<Vector4>();
            mesh.GetUVs(0, surface);
            Assert.AreEqual(mesh.vertexCount, surface.Count);
            Assert.AreEqual(hasTrim, System.Array.Exists(mesh.colors, c => c.r > 0.9f && c.g < 0.1f && c.b > 0.9f), "owner's colour");
            Object.DestroyImmediate(mesh);
        }

        private static bool TouchesOpenGround(WorldMap map, int x, int z)
        {
            for (int dz = -1; dz <= 0; dz++)
                for (int dx = -1; dx <= 0; dx++)
                {
                    int cx = Mathf.FloorToInt((x + dx * 0.5f) / SurfaceGrid.Detail), cz = Mathf.FloorToInt((z + dz * 0.5f) / SurfaceGrid.Detail);
                    if (WorldMap.InBounds(cx, cz) && map.Cells[WorldMap.Index(cx, cz)] != Ground.Cliff) return true;
                }
            return false;
        }
    }
}
