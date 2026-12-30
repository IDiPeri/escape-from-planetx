using System;

namespace PlanetX.Core
{
    /// <summary>
    /// Small seeded generator (xorshift32). The simulation never uses System.Random or UnityEngine.Random,
    /// so the same seed gives the same planet on every machine.
    /// </summary>
    public sealed class Rng
    {
        private uint _state;

        public Rng(int seed)
        {
            // Scramble so that neighbouring seeds do not produce similar sequences.
            uint s = (uint)seed * 2654435769u + 0x9E3779B9u;
            s ^= s >> 16;
            _state = s == 0 ? 1u : s;
            for (int i = 0; i < 4; i++) NextUInt();
        }

        public uint NextUInt()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return _state;
        }

        /// <summary>Uniform in [0, 1).</summary>
        public float Value() => (NextUInt() >> 8) / 16777216f;
        public float Range(float min, float max) => min + (max - min) * Value();
        /// <summary>Uniform integer in [min, maxExclusive).</summary>
        public int Range(int min, int maxExclusive) => min + (int)(NextUInt() % (uint)Math.Max(1, maxExclusive - min));
        public bool Chance(float probability) => Value() < probability;
    }

    /// <summary>Seeded value noise in [0, 1].</summary>
    public sealed class Noise
    {
        private readonly uint _seed;
        
        public Noise(int seed)
        {
            // Spread the seed over all bits; otherwise planets 1 and 2 would look nearly the same.
            uint s = (uint)seed * 2654435769u;
            s = (s ^ (s >> 15)) * 2246822519u;
            _seed = s ^ (s >> 13);
        }

        private float Hash(int x, int z)
        {
            uint h = _seed ^ ((uint)x * 374761393u) ^ ((uint)z * 668265263u);
            h = (h ^ (h >> 13)) * 1274126177u;
            h ^= h >> 16;
            return (h & 0xFFFFFF) / 16777215f;
        }

        public float Sample(float x, float z)
        {
            int xi = (int)MathF.Floor(x), zi = (int)MathF.Floor(z);
            float fx = x - xi, fz = z - zi;
            fx = fx * fx * (3 - 2 * fx);
            fz = fz * fz * (3 - 2 * fz);
            float a = Hash(xi, zi), b = Hash(xi + 1, zi), c = Hash(xi, zi + 1), d = Hash(xi + 1, zi + 1);
            float ab = a + (b - a) * fx, cd = c + (d - c) * fx;
            return ab + (cd - ab) * fz;
        }

        public float Fbm(float x, float z, int octaves)
        {
            float sum = 0, amp = 1, norm = 0;
            for (int i = 0; i < octaves; i++)
            {
                sum += Sample(x + i * 31.7f, z - i * 17.3f) * amp;
                norm += amp;
                amp *= 0.5f;
                x *= 2f;
                z *= 2f;
            }
            return sum / norm;
        }
    }
}
