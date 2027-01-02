using System.Collections.Generic;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>
    /// The ship, rover, generator, battery and the parts of the pilot. Tools/Blender/machine_assets.py makes the shapes and says which part is made
    /// of what; the table here says what that looks like.
    /// </summary>
    public static class MachineArt
    {
        private const float Painted = 0, Metal = 1, Rubber = 2, Fabric = 3, Plain = -1; // layers of the textures

        private readonly struct Look
        {
            public readonly Color Color;
            public readonly Vector4 Surface; // metallic, smoothness, layer, light given off
            public Look(Color color, float metallic, float smoothness, float layer, float light = 0f)
            {
                Color = color;
                Surface = new Vector4(metallic, smoothness, layer, light);
            }
        }

        private const int TrimPart = 2;

        // The order of the material numbers in machine_assets.py.
        private static readonly Look[] Looks =
        {
            new Look(Palette.Hull, 0f, 0.58f, Painted),
            new Look(Palette.HullDark, 0.75f, 0.50f, Metal),
            new Look(Palette.Trim, 0f, 0.66f, Painted), // replaced by the owner's colour
            new Look(Palette.Tyre, 0f, 0.20f, Rubber),
            new Look(new Color(0.72f, 0.74f, 0.77f), 1f, 0.66f, Metal),
            new Look(new Color(0.86f, 0.55f, 0.36f), 1f, 0.70f, Metal),
            new Look(Palette.Window * 0.3f, 0f, 0.96f, Plain, 0.15f),
            new Look(Palette.Lamp, 0f, 0.9f, Plain, 0.9f),
            new Look(Palette.DangerMark, 0f, 0.9f, Plain, 0.7f),
            new Look(new Color(0.42f, 0.37f, 0.34f), 1f, 0.52f, Metal),
            new Look(Palette.Suit, 0f, 0.26f, Fabric),
            new Look(new Color(0.62f, 0.42f, 0.16f), 1f, 0.94f, Plain), // gold-coated visor
            new Look(new Color(0.42f, 0.27f, 0.17f), 0f, 0.38f, Rubber)
        };

        /// <summary>Parts of the pilot hang from joints. This is how high those are, so that dust only gathers near the ground.</summary>
        private static float JointHeight(string model)
        {
            switch (model)
            {
                case "PilotBoot": return 0.14f;
                case "PilotShin": return 0.54f;
                case "PilotThigh":
                case "PilotHips":
                case "PilotTorso": return 0.97f;
                case "PilotUpperArm": return 1.55f;
                case "PilotForearm": return 1.2f;
                case "PilotHead": return 1.7f;
                case "Pickaxe": return 1f;
                default: return 0f;
            }
        }

        /// <summary>A new mesh with the trim in the given colour. The caller frees it.</summary>
        public static Mesh Build(string model, Color trim)
        {
            Mesh source = null;
            foreach (Mesh m in Resources.LoadAll<Mesh>("Surface/Machines"))
                if (m.name == model) source = m;
            Mesh mesh = Object.Instantiate(source);
            mesh.name = model;
            float joint = JointHeight(model);
            Color[] colors = source.colors;
            var surface = new List<Vector4>(colors.Length);
            var edge = new List<Vector2>(colors.Length);
            for (int i = 0; i < colors.Length; i++)
            {
                int part = Mathf.RoundToInt(colors[i].r * 15f);
                Color c = part == TrimPart ? trim : Looks[part].Color;
                edge.Add(new Vector2(colors[i].g, joint));
                surface.Add(Looks[part].Surface);
                colors[i] = new Color(c.r, c.g, c.b, colors[i].a);
            }
            mesh.SetColors(colors);
            mesh.SetUVs(0, surface);
            mesh.SetUVs(1, edge);
            return mesh;
        }

        /// <param name="dustHeight">How far up dust clings, in metres.</param>
        /// <param name="sootHeight">How far up the engine has blackened it, or 0.</param>
        public static Material Material(string materialName, float dustHeight, float sootHeight)
        {
            var m = new Material(Resources.Load<Material>("Surface/Machine")) { name = materialName };
            m.SetColor("_DustColor", Palette.GroundHigh);
            m.SetFloat("_DustHeight", dustHeight);
            m.SetFloat("_SootHeight", sootHeight);
            return m;
        }
    }
}
