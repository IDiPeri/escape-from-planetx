using System;
using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>Overhead map, north up. Left click looks somewhere, right click goes there.</summary>
    public sealed class MiniMap : IDisposable
    {
        private readonly Texture2D _texture;
        private readonly Color32[] _base = new Color32[WorldMap.Size * WorldMap.Size];
        private readonly Color32[] _pixels = new Color32[WorldMap.Size * WorldMap.Size];
        private readonly WorldMap _map;
        private int _version = -1;
        private float _nextRefresh;

        public MiniMap(WorldMap map)
        {
            _map = map;
            _texture = new Texture2D(WorldMap.Size, WorldMap.Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < _base.Length; i++)
                _base[i] = TerrainBuilder.CellColor(map, i % WorldMap.Size, i / WorldMap.Size, 0);
        }

        public void Draw(Rect r, GameRoot root)
        {
            Refresh();
            HudTheme.Fill(r, Palette.Sky);
            if (Event.current.type == EventType.Repaint) GUI.DrawTexture(r, _texture);

            Simulation sim = root.Session.Sim;
            foreach (Deposit d in sim.Deposits)
                if (d.Discovered && d.Amount > 0) Dot(r, d.Pos, 4, d.Ore == Ore.Iron ? Palette.Iron * 1.3f : Palette.Copper);
            foreach (Vent v in sim.Vents)
                if (v.Discovered && v.Active) Dot(r, v.Pos, 4 + v.Capacity, new Color(0.85f, 0.95f, 1f));
            foreach (Generator g in sim.Generators)
                if (g.Deployed || g.Holder == HolderKind.Ground) Dot(r, g.Pos, 6, HudTheme.Good);
            foreach (Battery b in sim.Batteries)
                if (b.Holder == HolderKind.Ground) Dot(r, b.Pos, 4, HudTheme.Good);
            Dot(r, sim.Ship.Pos, 9, Palette.Trim);
            foreach (Rover v in sim.Rovers) Dot(r, v.Pos, 7, HudTheme.Accent);
            foreach (Astronaut a in sim.Astronauts)
                if (!a.InRover) Dot(r, a.Pos, 5, Color.white);

            Vector2 focus = Point(r, root.Rig.Focus);
            float size = r.width * root.Rig.Distance * 0.75f / WorldMap.Extent;
            Rect view = Rect.MinMaxRect(Mathf.Max(r.x, focus.x - size / 2), Mathf.Max(r.y, focus.y - size / 2),
                Mathf.Min(r.xMax, focus.x + size / 2), Mathf.Min(r.yMax, focus.y + size / 2));
            HudTheme.Frame(view, new Color(1, 1, 1, 0.45f));
            HudTheme.Frame(r, HudTheme.LineColor);

            Event e = Event.current;
            if (!GUI.enabled || !r.Contains(e.mousePosition)) return;
            var p = new Vec2((e.mousePosition.x - r.x) / r.width * WorldMap.Extent, (r.yMax - e.mousePosition.y) / r.height * WorldMap.Extent);
            if (e.button == 0 && (e.type == EventType.MouseDown || e.type == EventType.MouseDrag))
            {
                root.Rig.LookAt(p);
                e.Use();
            }
            else if (e.button == 1 && e.type == EventType.MouseDown)
            {
                root.Controls.MoveTo(p, e.shift);
                e.Use();
            }
        }

        private void Refresh()
        {
            if (_version == _map.ExploredVersion || Time.unscaledTime < _nextRefresh) return;
            _version = _map.ExploredVersion;
            _nextRefresh = Time.unscaledTime + 0.2f;
            for (int i = 0; i < _pixels.Length; i++) _pixels[i] = _map.Explored[i] ? _base[i] : new Color32(13, 16, 23, 255);
            _texture.SetPixels32(_pixels);
            _texture.Apply(false);
        }

        private static Vector2 Point(Rect r, Vec2 p) => new Vector2(r.x + p.X / WorldMap.Extent * r.width, r.yMax - p.Z / WorldMap.Extent * r.height);

        private static void Dot(Rect r, Vec2 p, float size, Color c)
        {
            Vector2 at = Point(r, p);
            c.a = 1f;
            HudTheme.Fill(new Rect(at.x - size / 2 - 1, at.y - size / 2 - 1, size + 2, size + 2), new Color(0, 0, 0, 0.7f));
            HudTheme.Fill(new Rect(at.x - size / 2, at.y - size / 2, size, size), c);
        }

        public void Dispose() => UnityEngine.Object.Destroy(_texture);
    }
}
