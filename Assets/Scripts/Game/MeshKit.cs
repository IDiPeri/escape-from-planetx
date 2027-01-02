using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlanetX.Game
{
    /// <summary>
    /// Builds flat-shaded, vertex-coloured meshes from simple shapes, so most things need no imported models.
    /// Shapes are placed relative to <see cref="Origin"/>, <see cref="Rotation"/> and <see cref="Scale"/>.
    /// </summary>
    public sealed class MeshKit
    {
        public Vector3 Origin = Vector3.zero;
        public Quaternion Rotation = Quaternion.identity;
        public float Scale = 1f;

        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>(); // zero where the face decides
        private readonly List<Color> _colors = new List<Color>();
        private readonly List<int> _triangles = new List<int>();

        public void Place(Vector3 origin, Quaternion rotation, float scale)
        {
            Origin = origin;
            Rotation = rotation;
            Scale = scale;
        }

        /// <summary>A colour that gives off its own light.</summary>
        public static Color Lit(Color c) => new Color(c.r, c.g, c.b, 0f);

        /// <summary>Adds a triangle exactly as given: its front is the side from which a, b, c run clockwise.</summary>
        public void Triangle(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            int i = _vertices.Count;
            _vertices.Add(Origin + Rotation * (a * Scale));
            _vertices.Add(Origin + Rotation * (b * Scale));
            _vertices.Add(Origin + Rotation * (c * Scale));
            for (int k = 0; k < 3; k++)
            {
                _normals.Add(Vector3.zero);
                _colors.Add(color);
                _triangles.Add(i + k);
            }
        }

        /// <summary>Adds an imported mesh with its own smooth normals. Its vertex alpha is kept, its colour is multiplied.</summary>
        public void Add(Mesh mesh, Vector3 centre, Vector3 scale, Quaternion turn, Color color)
        {
            int first = _vertices.Count;
            Vector3[] vertices = mesh.vertices, normals = mesh.normals;
            Color[] colors = mesh.colors;
            var flatten = new Vector3(1f / scale.x, 1f / scale.y, 1f / scale.z);
            for (int i = 0; i < vertices.Length; i++)
            {
                _vertices.Add(Origin + Rotation * ((centre + turn * Vector3.Scale(vertices[i], scale)) * Scale));
                _normals.Add((Rotation * (turn * Vector3.Scale(normals[i], flatten))).normalized);
                _colors.Add(colors.Length > 0 ? colors[i] * color : color);
            }
            foreach (int t in mesh.triangles) _triangles.Add(first + t);
        }

        /// <summary>Adds a triangle facing away from a point inside the shape.</summary>
        private void Outward(Vector3 a, Vector3 b, Vector3 c, Vector3 inside, Color color)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), (a + b + c) / 3f - inside) >= 0) Triangle(a, b, c, color);
            else Triangle(a, c, b, color);
        }

        private void OutwardQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 inside, Color color)
        {
            Outward(a, b, c, inside, color);
            Outward(a, c, d, inside, color);
        }

        public void Box(Vector3 centre, Vector3 size, Color color) => Wedge(centre, size, 1f, 1f, color);

        /// <summary>A box whose top is scaled on X and Z.</summary>
        public void Wedge(Vector3 centre, Vector3 size, float topX, float topZ, Color color)
        {
            float x = size.x / 2, y = size.y / 2, z = size.z / 2;
            var p = new Vector3[8];
            for (int i = 0; i < 4; i++)
            {
                float sx = i == 0 || i == 3 ? -1 : 1, sz = i < 2 ? -1 : 1;
                p[i] = centre + new Vector3(sx * x, -y, sz * z);
                p[i + 4] = centre + new Vector3(sx * x * topX, y, sz * z * topZ);
            }
            OutwardQuad(p[0], p[1], p[2], p[3], centre, color);
            OutwardQuad(p[4], p[5], p[6], p[7], centre, color);
            for (int i = 0; i < 4; i++)
            {
                int j = (i + 1) % 4;
                OutwardQuad(p[i], p[j], p[j + 4], p[i + 4], centre, color);
            }
        }

        /// <summary>A tube, disc or cone between two points.</summary>
        public void Cone(Vector3 from, Vector3 to, float radiusFrom, float radiusTo, int sides, Color color)
        {
            Vector3 axis = (to - from).normalized;
            Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 v = Vector3.Cross(axis, u);
            Vector3 middle = (from + to) / 2f;
            for (int i = 0; i < sides; i++)
            {
                float a0 = Mathf.PI * 2 * i / sides, a1 = Mathf.PI * 2 * (i + 1) / sides;
                Vector3 d0 = u * Mathf.Cos(a0) + v * Mathf.Sin(a0), d1 = u * Mathf.Cos(a1) + v * Mathf.Sin(a1);
                Vector3 f0 = from + d0 * radiusFrom, f1 = from + d1 * radiusFrom, t0 = to + d0 * radiusTo, t1 = to + d1 * radiusTo;
                if (radiusFrom > 0.001f)
                {
                    Outward(f0, f1, t1, middle, color);
                    Outward(from, f0, f1, middle, color);
                }
                if (radiusTo > 0.001f)
                {
                    Outward(f0, t1, t0, middle, color);
                    Outward(to, t0, t1, middle, color);
                }
            }
        }

        /// <summary>A rounded lump. Higher roughness makes it look like rock or foliage.</summary>
        public void Blob(Vector3 centre, Vector3 radii, Color color, float roughness = 0f, int seed = 0, int sides = 7, int rings = 4)
        {
            var points = new Vector3[rings + 1, sides];
            for (int r = 0; r <= rings; r++)
            {
                float polar = Mathf.PI * r / rings;
                for (int s = 0; s < sides; s++)
                {
                    float around = Mathf.PI * 2 * (s + (r % 2) * 0.5f) / sides;
                    bool pole = r == 0 || r == rings;
                    float bump = 1f + roughness * (Hash(seed, r, pole ? 0 : s) * 2f - 1f);
                    var direction = new Vector3(Mathf.Sin(polar) * Mathf.Cos(around), Mathf.Cos(polar), Mathf.Sin(polar) * Mathf.Sin(around));
                    points[r, s] = centre + Vector3.Scale(direction, radii) * bump;
                }
            }
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int n = (s + 1) % sides;
                    // Odd rings are shifted by half a step, so the diagonal alternates.
                    Vector3 a = points[r, s], b = points[r, n], c = points[r + 1, s], d = points[r + 1, n];
                    Color shade = color * (1f + roughness * 0.35f * (Hash(seed + 7, r, s) - 0.5f));
                    shade.a = color.a;
                    if (r % 2 == 0)
                    {
                        if (r > 0) Outward(a, b, c, centre, shade);
                        if (r < rings - 1) Outward(b, c, d, centre, shade);
                    }
                    else
                    {
                        if (r > 0) Outward(a, b, d, centre, shade);
                        if (r < rings - 1) Outward(a, c, d, centre, shade);
                    }
                }
            }
        }

        public Mesh Build(string name)
        {
            var mesh = new Mesh { name = name };
            if (_vertices.Count > 65000) mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_vertices);
            mesh.SetColors(_colors);
            mesh.SetTriangles(_triangles, 0);
            mesh.RecalculateNormals();
            if (_normals.Exists(n => n != Vector3.zero))
            {
                Vector3[] faces = mesh.normals;
                for (int i = 0; i < faces.Length; i++)
                    if (_normals[i] != Vector3.zero) faces[i] = _normals[i];
                mesh.SetNormals(faces);
            }
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A repeatable pseudo-random number in [0, 1).</summary>
        public static float Hash(int a, int b, int c)
        {
            unchecked
            {
                uint h = (uint)a * 374761393u + (uint)b * 668265263u + (uint)c * 2147483647u + 97u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFF) / 65536f;
            }
        }
    }
}
