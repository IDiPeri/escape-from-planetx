using System.Collections.Generic;
using PlanetX.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlanetX.Game
{
    /// <summary>
    /// Places the plants and rocks modelled in Blender: trees, shrubs, boulders, cliff faces and pebbles. They share a few meshes and materials, so
    /// the graphics card draws them in batches (GPU instancing). They are only for looks; <see cref="WorldMap"/> decides
    /// where anyone can go.
    /// </summary>
    public sealed class SurfaceScatter : MonoBehaviour
    {
        /// <summary>Pebbles are too small to see from further away.</summary>
        private const float PebbleDistance = 95f;
        private const int MaxPerCall = 1000;

        private sealed class Batch
        {
            public Mesh Mesh;
            public Matrix4x4[] Places;
            public Bounds Bounds;
        }

        private readonly List<Batch> _pebbles = new List<Batch>();
        private Material _rock, _cliff;
        private Transform _camera;

        public static void Create(WorldMap map, Transform parent, Transform cameraTransform, Material rock, Material cliff, Material plant)
        {
            var scatter = new GameObject("Plants and rocks").AddComponent<SurfaceScatter>();
            scatter.transform.SetParent(parent, false);
            scatter._rock = rock;
            scatter._cliff = cliff;
            scatter._camera = cameraTransform;
            scatter.PlacePlants(map, plant);
            scatter.PlaceBoulders(map);
            scatter.PlaceCliffs(map);
            scatter.PlacePebbles(map);
        }

        private void Put(Mesh mesh, Material material, Vector3 pos, Quaternion rotation, Vector3 scale)
        {
            var go = new GameObject(mesh.name);
            go.transform.SetParent(transform, false);
            go.transform.SetLocalPositionAndRotation(pos, rotation);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        private void PlacePlants(WorldMap map, Material material)
        {
            int n = 0;
            foreach (Decor d in map.Decor)
            {
                n++;
                if (d.Kind == DecorKind.Boulder) continue;
                int kind = (int)(MeshKit.Hash(n, 3, 9) * 97);
                Mesh mesh = d.Kind == DecorKind.Tree ? SurfaceArt.Tree(kind) : SurfaceArt.Shrub(kind);
                Put(mesh, material, new Vector3(d.Pos.X, map.HeightAt(d.Pos), d.Pos.Z), Quaternion.Euler(0, d.Heading, 0), Vector3.one * d.Scale);
            }
        }

        private void PlaceBoulders(WorldMap map)
        {
            int n = 0;
            foreach (Decor d in map.Decor)
            {
                n++;
                if (d.Kind != DecorKind.Boulder) continue;
                float tiltX = MeshKit.Hash(n, 1, 9) * 30f - 15f, tiltZ = MeshKit.Hash(n, 2, 9) * 30f - 15f;
                var pos = new Vector3(d.Pos.X, map.HeightAt(d.Pos) + 0.22f * d.Scale, d.Pos.Z);
                Put(SurfaceArt.Boulder(n), _rock, pos, Quaternion.Euler(tiltX, d.Heading, tiltZ), Vector3.one * (d.Scale * 0.95f));
            }
        }

        private void PlaceCliffs(WorldMap map)
        {
            for (int z = 1; z < WorldMap.Size - 1; z++)
                for (int x = 1; x < WorldMap.Size - 1; x++)
                {
                    if (map.Cells[WorldMap.Index(x, z)] != Core.Ground.Cliff) continue;
                    float a = Corner(x, z), b = Corner(x + 1, z), c = Corner(x, z + 1), d = Corner(x + 1, z + 1);
                    var downhill = new Vector3(a + c - b - d, 0, a + b - c - d);
                    float drop = Mathf.Max(a, b, Mathf.Max(c, d)) - Mathf.Min(a, b, Mathf.Min(c, d));
                    if (drop < 1.2f || downhill.sqrMagnitude < 0.1f) continue;

                    // The wall around the map is wide and only seen from inside: fewer, larger blocks will do.
                    bool wall = x < 5 || z < 5 || x >= WorldMap.Size - 5 || z >= WorldMap.Size - 5;
                    if (wall && (x + z) % 2 == 0) continue;
                    float large = wall ? 1.55f : 1f;

                    downhill.Normalize();
                    float slope = Mathf.Atan2(drop, WorldMap.CellSize) * Mathf.Rad2Deg;
                    float r0 = MeshKit.Hash(x, z, 21), r1 = MeshKit.Hash(x, z, 22), r2 = MeshKit.Hash(x, z, 23);
                    // Lean back along the slope, and turn a little so that neighbours do not line up.
                    Quaternion facing = Quaternion.LookRotation(downhill) * Quaternion.Euler(-(90f - slope) * 0.55f, r0 * 30f - 15f, r1 * 12f - 6f);
                    var scale = new Vector3(2.9f + r1 * 1.1f, drop * (1.05f + 0.25f * r2) + 0.5f, 1.5f + r0 * 0.5f) * large;
                    Vec2 centre = WorldMap.CellCentre(x, z);
                    var pos = new Vector3(centre.X, map.HeightAt(centre) - 0.25f, centre.Z) - downhill * (scale.z * 0.30f);
                    Put(SurfaceArt.Cliff((int)(r2 * 97)), _cliff, pos, facing, scale);
                }

            float Corner(int x, int z) => map.Heights[z * (WorldMap.Size + 1) + x];
        }

        private void PlacePebbles(WorldMap map)
        {
            const int cells = TerrainBuilder.ChunkCells / 2, chunks = WorldMap.Size / cells;
            var places = new List<Matrix4x4>[SurfaceArt.Pebbles];
            for (int i = 0; i < places.Length; i++) places[i] = new List<Matrix4x4>();
            for (int chunk = 0; chunk < chunks * chunks; chunk++)
            {
                int x0 = chunk % chunks * cells, z0 = chunk / chunks * cells;
                for (int z = z0; z < z0 + cells; z++)
                    for (int x = x0; x < x0 + cells; x++) PebblesIn(map, x, z, places);

                var bounds = new Bounds();
                bounds.SetMinMax(new Vector3(x0, 0, z0) * WorldMap.CellSize + Vector3.down * 8f,
                    new Vector3(x0 + cells, 0, z0 + cells) * WorldMap.CellSize + Vector3.up * 8f);
                for (int i = 0; i < places.Length; i++)
                {
                    for (int from = 0; from < places[i].Count; from += MaxPerCall)
                        _pebbles.Add(new Batch { Mesh = SurfaceArt.Pebble(i), Bounds = bounds, Places = places[i].GetRange(from, Mathf.Min(MaxPerCall, places[i].Count - from)).ToArray() });
                    places[i].Clear();
                }
            }
        }

        /// <summary>Most lie at the foot of cliffs, in rubble and on gravel. All are far smaller than the rocks that damage a rover.</summary>
        private static void PebblesIn(WorldMap map, int x, int z, List<Matrix4x4>[] places)
        {
            int i = WorldMap.Index(x, z);
            if (map.Cells[i] == Core.Ground.Cliff) return;
            bool nearCliff = Cliff(x + 1, z) || Cliff(x - 1, z) || Cliff(x, z + 1) || Cliff(x, z - 1);
            float wanted = nearCliff ? 5f : map.Cells[i] == Core.Ground.Rough ? 3.5f : map.Gravel[i] ? 2f : 0.5f;
            int count = (int)(wanted * 2f * MeshKit.Hash(x, z, 30) + MeshKit.Hash(x, z, 31));
            for (int n = 0; n < count; n++)
            {
                var p = new Vec2((x + MeshKit.Hash(x, z, 40 + n)) * WorldMap.CellSize, (z + MeshKit.Hash(x, z, 60 + n)) * WorldMap.CellSize);
                float r = MeshKit.Hash(x, z, 80 + n), size = Mathf.Lerp(0.06f, nearCliff ? 0.24f : 0.16f, r * r);
                var turn = Quaternion.Euler(r * 50f, MeshKit.Hash(x, z, 100 + n) * 360f, 0);
                places[n % places.Length].Add(Matrix4x4.TRS(new Vector3(p.X, map.HeightAt(p) + size * 0.25f, p.Z), turn, Vector3.one * size));
            }

            bool Cliff(int cx, int cz) => WorldMap.InBounds(cx, cz) && map.Cells[WorldMap.Index(cx, cz)] == Core.Ground.Cliff;
        }

        private void LateUpdate()
        {
            var options = new RenderParams(_rock) { receiveShadows = true, shadowCastingMode = ShadowCastingMode.Off };
            foreach (Batch b in _pebbles)
            {
                if (b.Bounds.SqrDistance(_camera.position) > PebbleDistance * PebbleDistance) continue;
                options.worldBounds = b.Bounds;
                Graphics.RenderMeshInstanced(options, b.Mesh, 0, b.Places);
            }
        }
    }
}
