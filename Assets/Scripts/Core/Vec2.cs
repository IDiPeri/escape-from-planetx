using System;

namespace PlanetX.Core
{
    /// <summary>A point on the ground plane, in metres. Height always comes from <see cref="WorldMap"/>.</summary>
    public readonly struct Vec2 : IEquatable<Vec2>
    {
        public readonly float X;
        public readonly float Z;

        public Vec2(float x, float z) { X = x; Z = z; }

        public float Length => MathF.Sqrt(X * X + Z * Z);
        public float SqrLength => X * X + Z * Z;

        public Vec2 Normalized
        {
            get
            {
                float l = Length;
                return l < 1e-6f ? new Vec2(0, 0) : new Vec2(X / l, Z / l);
            }
        }

        public static float Distance(Vec2 a, Vec2 b) => (a - b).Length;
        public static Vec2 Lerp(Vec2 a, Vec2 b, float t) => new Vec2(a.X + (b.X - a.X) * t, a.Z + (b.Z - a.Z) * t);

        /// <summary>Unit vector for a heading in degrees, where 0 is +Z and 90 is +X (Unity's yaw convention).</summary>
        public static Vec2 FromHeading(float degrees)
        {
            float r = degrees * MathF.PI / 180f;
            return new Vec2(MathF.Sin(r), MathF.Cos(r));
        }

        public float ToHeading() => MathF.Atan2(X, Z) * 180f / MathF.PI;

        public static Vec2 operator +(Vec2 a, Vec2 b) => new Vec2(a.X + b.X, a.Z + b.Z);
        public static Vec2 operator -(Vec2 a, Vec2 b) => new Vec2(a.X - b.X, a.Z - b.Z);
        public static Vec2 operator *(Vec2 a, float s) => new Vec2(a.X * s, a.Z * s);

        public bool Equals(Vec2 other) => X == other.X && Z == other.Z;
        public override bool Equals(object obj) => obj is Vec2 v && Equals(v);
        public override int GetHashCode() => X.GetHashCode() * 397 ^ Z.GetHashCode();
        public override string ToString() => $"({X:0.0}, {Z:0.0})";
    }
}
