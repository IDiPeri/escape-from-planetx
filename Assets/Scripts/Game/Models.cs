using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>Shapes of everything in the world. Units face +Z and stand on Y = 0.</summary>
    public static class Models
    {
        public const float ShipHeight = 10f;

        public static readonly Vector3[] RoverBatterySlots =
            { new Vector3(-0.62f, 1.25f, -0.55f), new Vector3(0f, 1.25f, -0.55f), new Vector3(0.62f, 1.25f, -0.55f) };
        public static readonly Vector3[] RoverGeneratorSlots =
            { new Vector3(-0.62f, 1.25f, -1.5f), new Vector3(0f, 1.25f, -1.5f), new Vector3(0.62f, 1.25f, -1.5f) };

        /// <summary>Where the n-th battery stands at a generator.</summary>
        public static Vector3 GeneratorSlot(int n)
        {
            float a = Mathf.PI * 2 * n / Balance.GeneratorSlots - Mathf.PI / 2;
            return new Vector3(Mathf.Cos(a) * 1.75f, 0.05f, Mathf.Sin(a) * 1.75f);
        }

        public static Mesh Astronaut(Color trim)
        {
            var k = new MeshKit { Scale = 1.25f };
            foreach (float side in new[] { -1f, 1f })
            {
                k.Box(new Vector3(0.15f * side, 0.36f, 0), new Vector3(0.2f, 0.6f, 0.24f), Palette.Suit);
                k.Box(new Vector3(0.15f * side, 0.08f, 0.05f), new Vector3(0.24f, 0.16f, 0.38f), Palette.HullDark);
                k.Box(new Vector3(0.38f * side, 0.9f, 0.08f), new Vector3(0.16f, 0.55f, 0.2f), Palette.Suit);
            }
            k.Wedge(new Vector3(0, 0.98f, 0), new Vector3(0.56f, 0.66f, 0.36f), 0.85f, 0.9f, Palette.Suit);
            k.Box(new Vector3(0, 1.0f, -0.28f), new Vector3(0.44f, 0.56f, 0.24f), trim);
            k.Blob(new Vector3(0, 1.52f, 0), new Vector3(0.27f, 0.28f, 0.27f), Palette.Suit, 0, 0, 8, 6);
            k.Blob(new Vector3(0, 1.53f, 0.12f), new Vector3(0.2f, 0.17f, 0.2f), MeshKit.Lit(Palette.Window * 0.8f), 0, 0, 8, 6);
            // Pickaxe across the back.
            k.Cone(new Vector3(-0.3f, 0.6f, -0.44f), new Vector3(0.3f, 1.4f, -0.44f), 0.03f, 0.03f, 5, Palette.Bark);
            k.Cone(new Vector3(0.05f, 1.55f, -0.44f), new Vector3(0.3f, 1.4f, -0.44f), 0.01f, 0.07f, 5, Palette.HullDark);
            k.Cone(new Vector3(0.3f, 1.4f, -0.44f), new Vector3(0.5f, 1.15f, -0.44f), 0.07f, 0.01f, 5, Palette.HullDark);
            return k.Build("Astronaut");
        }

        public static Mesh Rover(Color trim)
        {
            var k = new MeshKit();
            foreach (float side in new[] { -1f, 1f })
                foreach (float z in new[] { -1.55f, 0f, 1.55f })
                {
                    k.Cone(new Vector3(1.05f * side, 0.5f, z), new Vector3(1.5f * side, 0.5f, z), 0.5f, 0.5f, 10, Palette.Tyre);
                    k.Cone(new Vector3(1.5f * side, 0.5f, z), new Vector3(1.54f * side, 0.5f, z), 0.25f, 0.2f, 8, Palette.Hull);
                }
            k.Box(new Vector3(0, 0.75f, 0), new Vector3(2.0f, 0.4f, 4.2f), Palette.HullDark);
            // Open cargo bed at the back.
            k.Box(new Vector3(-1.0f, 1.12f, -1.0f), new Vector3(0.1f, 0.4f, 2.1f), Palette.Hull);
            k.Box(new Vector3(1.0f, 1.12f, -1.0f), new Vector3(0.1f, 0.4f, 2.1f), Palette.Hull);
            k.Box(new Vector3(0, 1.12f, -2.05f), new Vector3(2.1f, 0.4f, 0.1f), trim);
            // Cab.
            k.Wedge(new Vector3(0, 1.4f, 1.0f), new Vector3(1.9f, 0.95f, 1.6f), 0.8f, 0.7f, Palette.Hull);
            k.Wedge(new Vector3(0, 1.45f, 1.08f), new Vector3(1.6f, 0.75f, 1.62f), 0.78f, 0.66f, MeshKit.Lit(Palette.Window * 0.45f));
            k.Box(new Vector3(0, 1.9f, 0.95f), new Vector3(1.1f, 0.08f, 0.8f), trim);
            foreach (float side in new[] { -1f, 1f })
                k.Box(new Vector3(0.7f * side, 0.85f, 2.12f), new Vector3(0.35f, 0.2f, 0.08f), MeshKit.Lit(Palette.Lamp));
            k.Cone(new Vector3(-0.7f, 1.8f, 0.4f), new Vector3(-0.7f, 3.0f, 0.3f), 0.03f, 0.02f, 4, Palette.Hull);
            k.Blob(new Vector3(-0.7f, 3.0f, 0.3f), Vector3.one * 0.08f, MeshKit.Lit(Palette.DangerMark), 0, 0, 5, 4);
            return k.Build("Rover");
        }

        public static Mesh Ship(Color trim)
        {
            var k = new MeshKit();
            k.Cone(new Vector3(0, 0.3f, 0), new Vector3(0, 1.3f, 0), 1.5f, 0.9f, 12, Palette.Tyre);
            k.Cone(new Vector3(0, 1.3f, 0), new Vector3(0, 2.6f, 0), 1.7f, 2.2f, 12, Palette.HullDark);
            k.Cone(new Vector3(0, 2.6f, 0), new Vector3(0, 5.9f, 0), 2.2f, 2.0f, 12, Palette.Hull);
            k.Cone(new Vector3(0, 5.9f, 0), new Vector3(0, 6.2f, 0), 2.05f, 1.95f, 12, trim);
            k.Cone(new Vector3(0, 6.2f, 0), new Vector3(0, 8.5f, 0), 1.9f, 1.0f, 12, Palette.Hull);
            k.Cone(new Vector3(0, 8.5f, 0), new Vector3(0, ShipHeight, 0), 1.0f, 0f, 12, trim);
            for (int i = 0; i < 4; i++)
            {
                k.Rotation = Quaternion.Euler(0, 45 + i * 90, 0);
                k.Wedge(new Vector3(0, 1.9f, 2.7f), new Vector3(0.3f, 3.2f, 1.9f), 1f, 0.35f, trim);
                k.Cone(new Vector3(0, 0f, 3.5f), new Vector3(0, 0.5f, 3.5f), 0.55f, 0.3f, 8, Palette.HullDark);
                k.Rotation = Quaternion.Euler(0, i * 90, 0);
                k.Blob(new Vector3(0, 7.1f, 1.45f), new Vector3(0.42f, 0.42f, 0.25f), MeshKit.Lit(Palette.Window * 0.8f), 0, 0, 8, 4);
            }
            k.Rotation = Quaternion.identity;
            k.Box(new Vector3(0, 3.6f, 2.1f), new Vector3(1.2f, 1.8f, 0.3f), Palette.HullDark);
            k.Box(new Vector3(0, 4.6f, 2.2f), new Vector3(0.9f, 0.1f, 0.2f), MeshKit.Lit(Palette.Lamp));
            return k.Build("Ship");
        }

        /// <summary>Scorched ground and debris where the ship came down.</summary>
        public static Mesh CrashSite()
        {
            var k = new MeshKit();
            for (int i = 0; i < 22; i++)
            {
                float a = i / 22f * Mathf.PI * 2, d = 4.6f + MeshKit.Hash(i, 1, 1) * 2f;
                var pos = new Vector3(Mathf.Cos(a) * d, 0.05f, Mathf.Sin(a) * d);
                float s = 0.25f + MeshKit.Hash(i, 2, 1) * 0.55f;
                if (i % 5 == 0)
                {
                    k.Place(pos, Quaternion.Euler(MeshKit.Hash(i, 3, 1) * 50, i * 47, MeshKit.Hash(i, 4, 1) * 40), 1);
                    k.Box(Vector3.zero, new Vector3(1.1f, 0.12f, 0.7f), Palette.Hull);
                    k.Place(Vector3.zero, Quaternion.identity, 1);
                }
                else
                {
                    k.Blob(pos, new Vector3(s, s * 0.7f, s), Palette.Scorch, 0.35f, i);
                }
            }
            return k.Build("Crash site");
        }

        public static Mesh Generator(Color trim)
        {
            var k = new MeshKit();
            k.Cone(new Vector3(0, 0.05f, 0), new Vector3(0, 0.45f, 0), 1.3f, 1.1f, 10, Palette.HullDark);
            k.Cone(new Vector3(0, 0.45f, 0), new Vector3(0, 1.15f, 0), 0.85f, 0.7f, 10, Palette.Hull);
            k.Cone(new Vector3(0, 1.15f, 0), new Vector3(0, 1.3f, 0), 0.75f, 0.75f, 10, trim);
            for (int i = 0; i < Balance.GeneratorSlots; i++)
            {
                Vector3 s = GeneratorSlot(i);
                k.Cone(new Vector3(s.x * 0.45f, 0.5f, s.z * 0.45f), new Vector3(s.x, 0.12f, s.z), 0.12f, 0.12f, 6, Palette.Tyre);
                k.Cone(new Vector3(s.x, 0.0f, s.z), new Vector3(s.x, 0.1f, s.z), 0.6f, 0.55f, 8, Palette.HullDark);
            }
            return k.Build("Generator");
        }

        public static Mesh Turbine()
        {
            var k = new MeshKit();
            k.Cone(new Vector3(0, 1.3f, 0), new Vector3(0, 1.85f, 0), 0.12f, 0.12f, 6, Palette.HullDark);
            for (int i = 0; i < 4; i++)
            {
                k.Rotation = Quaternion.Euler(0, i * 90, 0);
                k.Box(new Vector3(0.38f, 1.65f, 0), new Vector3(0.62f, 0.3f, 0.07f), Palette.Hull);
            }
            return k.Build("Turbine");
        }

        public static Mesh Battery(Color trim)
        {
            var k = new MeshKit();
            k.Box(new Vector3(0, 0.42f, 0), new Vector3(0.56f, 0.76f, 0.5f), Palette.HullDark);
            k.Box(new Vector3(0, 0.84f, 0), new Vector3(0.6f, 0.08f, 0.54f), trim);
            k.Cone(new Vector3(-0.16f, 0.88f, -0.14f), new Vector3(-0.16f, 0.98f, -0.14f), 0.06f, 0.06f, 6, Palette.Hull);
            k.Cone(new Vector3(0.16f, 0.88f, -0.14f), new Vector3(0.16f, 0.98f, -0.14f), 0.06f, 0.06f, 6, Palette.Hull);
            return k.Build("Battery");
        }

        /// <summary>One of the five charge bars, visible from the front and from above.</summary>
        public static Mesh BatteryBar(int index)
        {
            var k = new MeshKit();
            Color white = MeshKit.Lit(Color.white);
            k.Box(new Vector3(0, 0.16f + index * 0.13f, 0.26f), new Vector3(0.4f, 0.08f, 0.04f), white);
            k.Box(new Vector3(-0.22f + index * 0.11f, 0.9f, 0.12f), new Vector3(0.075f, 0.05f, 0.22f), white);
            return k.Build("Battery bar");
        }

        public static Mesh Vent()
        {
            var k = new MeshKit();
            k.Cone(new Vector3(0, -0.3f, 0), new Vector3(0, 0.12f, 0), 1.5f, 0.75f, 11, Palette.Cliff);
            k.Cone(new Vector3(0, 0.1f, 0), new Vector3(0, 0.14f, 0), 0.62f, 0.62f, 11, Palette.Scorch);
            for (int i = 0; i < 9; i++)
            {
                float a = i / 9f * Mathf.PI * 2, s = 0.24f + MeshKit.Hash(i, 5, 2) * 0.2f;
                k.Add(SurfaceArt.Boulder(i), new Vector3(Mathf.Cos(a) * 1.05f, 0.12f, Mathf.Sin(a) * 1.05f), Vector3.one * s, Quaternion.Euler(i * 40, i * 77, 0), Palette.Rock);
            }
            return k.Build("Vent");
        }

        public static Mesh Deposit(Ore ore)
        {
            Color metal = ore == Ore.Iron ? Palette.Iron : Palette.Copper;
            var k = new MeshKit();
            for (int i = 0; i < 7; i++)
            {
                float a = i * 2.4f, d = i * 0.17f, s = 0.55f - i * 0.04f;
                var pos = new Vector3(Mathf.Cos(a) * d, 0.18f, Mathf.Sin(a) * d);
                k.Add(SurfaceArt.Boulder(i + (int)ore), pos, new Vector3(s, s * 0.9f, s), Quaternion.Euler(0, i * 77, 0), Palette.Rock);
                k.Add(SurfaceArt.Boulder(i + 1), pos + new Vector3(0.12f, s * 0.6f, 0.1f), Vector3.one * (s * 0.55f), Quaternion.Euler(i * 31, i * 53, 0), metal);
            }
            return k.Build(ore + " deposit");
        }

        public static Mesh Rock()
        {
            var k = new MeshKit();
            k.Add(SurfaceArt.Boulder(0), new Vector3(0, 0.2f, 0), new Vector3(0.6f, 0.5f, 0.56f), Quaternion.identity, Palette.Rock);
            k.Add(SurfaceArt.Boulder(1), new Vector3(0.5f, 0.1f, 0.3f), new Vector3(0.28f, 0.28f, 0.27f), Quaternion.Euler(0, 60, 0), Palette.Rock);
            return k.Build("Rock");
        }

        public static void AddDecor(MeshKit k, Decor d, int seed)
        {
            switch (d.Kind)
            {
                case DecorKind.Tree:
                    k.Cone(new Vector3(0, -0.2f, 0), new Vector3(0.15f, 1.7f, 0.05f), 0.2f, 0.1f, 5, Palette.Bark);
                    k.Blob(new Vector3(0.15f, 2.1f, 0.05f), new Vector3(1.1f, 0.8f, 1.1f), Palette.Leaf, 0.3f, seed);
                    k.Blob(new Vector3(0.05f, 2.9f, 0.1f), new Vector3(0.7f, 0.65f, 0.7f), Palette.LeafDark, 0.3f, seed + 1);
                    break;
                case DecorKind.Shrub:
                    k.Blob(new Vector3(0, 0.3f, 0), new Vector3(0.6f, 0.5f, 0.6f), Palette.LeafDark, 0.35f, seed);
                    k.Blob(new Vector3(0.4f, 0.2f, 0.2f), new Vector3(0.4f, 0.35f, 0.4f), Palette.Leaf, 0.35f, seed + 1);
                    break;
            }
        }

        /// <summary>A unit quad in the XY plane with texture coordinates, for glows.</summary>
        public static Mesh Quad()
        {
            var mesh = new Mesh { name = "Quad" };
            mesh.SetVertices(new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(0.5f, -0.5f, 0) });
            mesh.SetUVs(0, new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
            mesh.SetColors(new[] { Color.white, Color.white, Color.white, Color.white });
            mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
