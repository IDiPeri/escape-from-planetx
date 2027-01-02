using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>The look of the planet: blue-grey ground, maroon plants, muted metal, a few cold lights.</summary>
    public static class Palette
    {
        public static readonly Color Sky = new Color(0.035f, 0.045f, 0.07f);
        public static readonly Color GroundLow = new Color(0.25f, 0.31f, 0.39f);
        public static readonly Color GroundHigh = new Color(0.38f, 0.45f, 0.54f);
        public static readonly Color Cliff = new Color(0.19f, 0.22f, 0.29f);
        /// <summary>Lit rock on a cliff. The darker <see cref="Cliff"/> is for the mini map, where cliffs must stand out.</summary>
        public static readonly Color CliffFace = new Color(0.30f, 0.34f, 0.42f);
        public static readonly Color Ice = new Color(0.11f, 0.18f, 0.25f);
        public static readonly Color Rough = new Color(0.27f, 0.30f, 0.36f);
        public static readonly Color Gravel = new Color(0.58f, 0.60f, 0.62f);
        public static readonly Color Rock = new Color(0.36f, 0.38f, 0.43f);
        public static readonly Color Leaf = new Color(0.36f, 0.09f, 0.15f);
        public static readonly Color LeafDark = new Color(0.25f, 0.06f, 0.11f);
        public static readonly Color Bark = new Color(0.17f, 0.10f, 0.12f);

        public static readonly Color Hull = new Color(0.62f, 0.66f, 0.70f);
        public static readonly Color HullDark = new Color(0.24f, 0.27f, 0.32f);
        public static readonly Color Trim = new Color(0.78f, 0.42f, 0.16f);
        public static readonly Color Tyre = new Color(0.09f, 0.10f, 0.12f);
        public static readonly Color Suit = new Color(0.80f, 0.82f, 0.84f);
        public static readonly Color Scorch = new Color(0.08f, 0.08f, 0.10f);
        public static readonly Color Window = new Color(0.35f, 0.75f, 0.95f);
        public static readonly Color Lamp = new Color(1f, 0.93f, 0.72f);

        public static readonly Color Energy = new Color(0.30f, 0.92f, 0.78f);
        public static readonly Color EnergyLow = new Color(0.95f, 0.55f, 0.20f);
        public static readonly Color BarOff = new Color(0.10f, 0.13f, 0.16f);
        public static readonly Color Steam = new Color(0.80f, 0.88f, 0.95f, 0.30f);
        public static readonly Color Iron = new Color(0.60f, 0.36f, 0.30f);
        public static readonly Color Copper = new Color(0.90f, 0.52f, 0.24f);
        /// <summary>One colour per player, used for the trim of everything they own.</summary>
        private static readonly Color[] Players =
        {
            new Color(0.78f, 0.42f, 0.16f), // orange
            new Color(0.20f, 0.62f, 0.60f), // teal
            new Color(0.72f, 0.64f, 0.20f), // yellow
            new Color(0.56f, 0.36f, 0.76f)  // violet
        };

        public static Color OfPlayer(int playerId) => Players[Mathf.Abs(playerId - 1) % Players.Length];

        public static readonly Color Select = new Color(0.45f, 0.85f, 1f, 0.85f);
        public static readonly Color OrderMark = new Color(0.55f, 1f, 0.70f, 0.9f);
        public static readonly Color DangerMark = new Color(1f, 0.45f, 0.30f, 0.9f);
    }
}
