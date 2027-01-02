using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>
    /// Simple shapes, and where things are attached. Units face +Z and stand on Y = 0. <see cref="MachineArt"/> has the machines and the pilot;
    /// the slots here must fit them.
    /// </summary>
    public static class Models
    {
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
                    k.Add(SurfaceArt.Boulder(i), pos, new Vector3(s, s * 0.8f, s), Quaternion.Euler(i * 31, i * 77, 0), Palette.Scorch);
                }
            }
            return k.Build("Crash site");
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
