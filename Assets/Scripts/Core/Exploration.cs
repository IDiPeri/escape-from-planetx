using System;

namespace PlanetX.Core
{
    /// <summary>What one player has seen of the planet.</summary>
    public sealed class Exploration
    {
        public const int PackedSize = WorldMap.Size * WorldMap.Size / 8;

        public readonly bool[] Cells = new bool[WorldMap.Size * WorldMap.Size];

        /// <summary>Goes up whenever <see cref="Cells"/> changes, so views and the network know when to update.</summary>
        public int Version { get; private set; }

        public bool Knows(Vec2 p) => Cells[WorldMap.CellIndex(p)];

        public void Reveal(Vec2 centre, float radius)
        {
            bool changed = false;
            WorldMap.ForCellsWithin(centre, radius, i =>
            {
                if (Cells[i]) return;
                Cells[i] = true;
                changed = true;
            });
            if (changed) Version++;
        }

        public byte[] Pack()
        {
            var bytes = new byte[PackedSize];
            for (int i = 0; i < Cells.Length; i++)
                if (Cells[i]) bytes[i >> 3] |= (byte)(1 << (i & 7));
            return bytes;
        }

        public void Unpack(byte[] bytes)
        {
            if (bytes.Length != PackedSize) throw new ArgumentException("Wrong exploration size.");
            for (int i = 0; i < Cells.Length; i++) Cells[i] = (bytes[i >> 3] & (1 << (i & 7))) != 0;
            Version++;
        }
    }
}
