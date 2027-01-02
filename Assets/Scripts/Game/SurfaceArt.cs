using System.Collections.Generic;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>The meshes and materials of the planet surface. The scripts in Tools/Blender make the art.</summary>
    public static class SurfaceArt
    {
        public const int Boulders = 4, Pebbles = 2, Cliffs = 4, PlantKinds = 3;
        private static Dictionary<string, Mesh> _meshes;

        public static Mesh Boulder(int n) => Get("Boulder" + n % Boulders);
        public static Mesh Pebble(int n) => Get("Pebble" + n % Pebbles);
        public static Mesh Cliff(int n) => Get("Cliff" + n % Cliffs);

        public static Mesh Tree(int n) => Get("Tree" + n % PlantKinds);
        public static Mesh Shrub(int n) => Get("Shrub" + n % PlantKinds);

        /// <summary>The ground, in the palette's colours.</summary>
        public static Material Ground()
        {
            Material m = Copy("Ground");
            m.SetColor("_CliffColor", Palette.CliffFace);
            m.SetColor("_RoughColor", Palette.Rough);
            m.SetColor("_GravelColor", Palette.Gravel * 0.74f); // sunlit stones are lighter than the patch as a whole
            m.SetColor("_IceColor", Palette.Ice);
            return m;
        }

        /// <summary>Anything made of rock. The tint multiplies with the vertex colours.</summary>
        public static Material Rock(string materialName, Color tint)
        {
            Material m = Copy("Rock");
            m.name = materialName;
            m.SetColor("_Color", tint);
            m.SetColor("_DustColor", Palette.GroundHigh);
            return m;
        }

        public static Material Plant()
        {
            Material m = Copy("Plant");
            m.SetColor("_LeafColor", Palette.Leaf);
            m.SetColor("_LeafDark", Palette.LeafDark);
            m.SetColor("_BarkColor", Palette.Bark);
            return m;
        }

        private static Material Copy(string asset) => new Material(Resources.Load<Material>("Surface/" + asset)) { name = asset };

        private static Mesh Get(string meshName)
        {
            if (_meshes == null || _meshes.Count == 0 || _meshes[meshName] == null)
            {
                _meshes = new Dictionary<string, Mesh>();
                foreach (string file in new[] { "Surface/Rocks", "Surface/Plants" })
                    foreach (Mesh m in Resources.LoadAll<Mesh>(file)) _meshes[m.name] = m;
            }
            return _meshes[meshName];
        }
    }
}
