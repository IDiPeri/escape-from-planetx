using System;
using System.Collections.Generic;
using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>
    /// The interface: side panel, messages and menus. It is laid out for a 900-unit-high screen and scaled to fit.
    /// Actions run in <see cref="RunDeferred"/> rather than during OnGUI, because the layout must not change mid-draw.
    /// </summary>
    public sealed partial class Hud : MonoBehaviour
    {
        private const float PanelWidth = 304f;
        private const float Pad = 12f;

        public GameRoot Root { get; set; }

        private readonly List<Action> _deferred = new List<Action>();
        private HudTheme _theme;
        private MiniMap _miniMap;
        private IGameSession _miniMapSession;
        private Vector2 _scroll;
        private string _hint;

        private float Scale => Mathf.Max(0.6f, Screen.height / 900f);
        private float Width => Screen.width / Scale;
        private float Height => Screen.height / Scale;
        public float PanelPixels => PanelWidth * Scale;
        public bool DialogOpen => _dialog != Dialog.None;
        public bool MouseOverWorld
        {
            get
            {
                Vector3 m = Input.mousePosition;
                return m.x >= 0 && m.y >= 0 && m.y <= Screen.height && m.x < Screen.width - PanelPixels;
            }
        }

        private Simulation Sim => Root.Session.Sim;
        private Astronaut Pilot => Root.Controls.Pilot;
        private Player Me => Root.Controls.Me;

        private void Log(string action, string via = "panel", string note = "") => Root.Controls.Log?.Action(action, via, note: note);

        public void RunDeferred()
        {
            if (_deferred.Count == 0) return;
            Action[] actions = _deferred.ToArray();
            _deferred.Clear();
            foreach (Action a in actions) a();
        }

        private void Defer(Action action) => _deferred.Add(action);

        private void OnDestroy() => _miniMap?.Dispose();

        private void OnGUI()
        {
            if (Root == null || Root.Session == null) return;
            if (_theme == null) _theme = new HudTheme();
            GUI.matrix = Matrix4x4.Scale(new Vector3(Scale, Scale, 1f));

            if (Root.State == GameScreen.Menu)
            {
                DrawMenu();
                return;
            }

            bool blocked = Root.State == GameScreen.Paused || DialogOpen;
            GUI.enabled = !blocked;
            DrawBatteryLabels();
            DrawPlayerNames();
            if (!blocked) DrawScrollMargins();
            DrawMessages();
            DrawPanel();
            GUI.enabled = true;
            DrawOverlays();
        }

        // ---- Side panel ----------------------------------------------------------------------------------

        private void DrawPanel()
        {
            var panel = new Rect(Width - PanelWidth, 0, PanelWidth, Height);
            HudTheme.Fill(panel, HudTheme.PanelColor);
            HudTheme.Fill(new Rect(panel.x, 0, 1, Height), HudTheme.LineColor);
            float x = panel.x + Pad, w = PanelWidth - Pad * 2, y = 10;

            GUI.Label(new Rect(x, y, w, 24), "ESCAPE FROM PLANET X", _theme.Heading);
            if (GUI.Button(new Rect(x + w - 58, y - 3, 58, 22), "Menu", _theme.SmallButton)) Defer(() => Root.SetPaused(true));
            y += 26;

            y = DrawStatus(x, y, w);

            if (_miniMapSession != Root.Session)
            {
                _miniMap?.Dispose();
                _miniMap = new MiniMap(Sim.Map, Me.Explored);
                _miniMapSession = Root.Session;
            }
            float mapSize = Mathf.Min(w, 232f);
            _miniMap.Draw(new Rect(x + (w - mapSize) / 2, y, mapSize, mapSize), Root);
            y += mapSize + 6;

            float third = (w - 8) / 3;
            if (GUI.Button(new Rect(x, y, third, 22), "Pilot (1)", _theme.SmallButton)) Defer(() => Root.Controls.Focus(Pilot, "panel"));
            if (GUI.Button(new Rect(x + third + 4, y, third, 22), "Rover (2)", _theme.SmallButton)) Defer(() => Root.Controls.Focus(Root.Controls.MyRover, "panel"));
            if (GUI.Button(new Rect(x + (third + 4) * 2, y, third, 22), "Ship (3)", _theme.SmallButton)) Defer(() => Root.Controls.Focus(Me.Ship, "panel"));
            y += 26;
            if (GUI.Button(new Rect(x, y, w, 22), "Reset camera angle (Home)", _theme.SmallButton)) Defer(() => { Log("ResetCamera"); Root.Rig.ResetView(); });
            y += 30;

            const float hintHeight = 38f;
            var area = new Rect(x, y, w, Height - y - hintHeight - 8);
            HudTheme.Fill(new Rect(area.x - 6, area.y - 4, area.width + 12, area.height + 8), HudTheme.BoxColor);
            if (Event.current.type == EventType.Repaint) _hint = null;
            GUILayout.BeginArea(area);
            _scroll = GUILayout.BeginScrollView(_scroll, false, false);
            DrawContext();
            GUILayout.EndScrollView();
            GUILayout.EndArea();
            GUI.Label(new Rect(x, Height - hintHeight, w, hintHeight), _hint ?? DefaultHint(), _theme.Small);
        }

        private string DefaultHint()
        {
            if (Root.Controls.DriveStraightArmed) return "Click the ground to drive straight there. Cliffs will not stop you.";
            if (!Root.Shared) return "Right-click: move or act.  Shift: queue.  Space: pause.";
            int others = Count(Sim.Players) - 1;
            return others == 0 ? "Open on the LAN. Waiting for players." : $"LAN game with {others} other player{(others == 1 ? "" : "s")}.";
        }

        private float DrawStatus(float x, float y, float w)
        {
            Rover rover = Root.Controls.MyRover;
            Bar("Ship hull", Me.Ship.Hull / 100f, $"{Me.Ship.Hull:0}%", HudTheme.HealthColor(Me.Ship.Hull));
            Bar("Rover", rover.Health / 100f, rover.Wrecked ? "Wrecked" : $"{rover.Health:0}%", HudTheme.HealthColor(rover.Health));

            GUI.Label(new Rect(x, y, w, 20), "Batteries ready", _theme.Label);
            GUI.Label(new Rect(x, y, w, 20), $"{Sim.BatteriesReady(Me)} of {Balance.BatteryCount}", _theme.Value);
            y += 20;
            GUI.Label(new Rect(x, y, w, 20), $"Iron {Me.Iron}     Copper {Me.Copper}", _theme.Label);
            HolderKind kind = Pilot.InRover ? HolderKind.Rover : HolderKind.Astronaut;
            int id = Pilot.InRover ? Pilot.RoverId : Pilot.Id;
            int capacity = Pilot.InRover ? Balance.RoverCapacity : Balance.FootCapacity;
            y += 20;
            GUI.Label(new Rect(x, y, w, 20), $"{(Pilot.InRover ? "In rover" : "On foot")}: {Count(Sim.BatteriesIn(kind, id))}/{capacity} batteries, {Count(Sim.GeneratorsIn(kind, id))}/{capacity} generators", _theme.Small);
            y += 19;

            Order order = Pilot.Current;
            GUI.Label(new Rect(x, y, w, 20), order == null ? "Waiting for orders" : Describe(order.Command.Kind) + (Pilot.Orders.Count > 1 ? $"  (+{Pilot.Orders.Count - 1})" : ""), _theme.Small);
            if (order != null && order.Work > 0) HudTheme.Meter(new Rect(x + w - 90, y + 5, 90, 8), order.Progress, HudTheme.Accent);
            return y + 24;

            void Bar(string label, float value, string text, Color c)
            {
                GUI.Label(new Rect(x, y, 80, 20), label, _theme.Label);
                HudTheme.Meter(new Rect(x + 82, y + 5, w - 82 - 62, 10), value, c);
                GUI.Label(new Rect(x + w - 60, y, 60, 20), text, _theme.Value);
                y += 20;
            }
        }

        private static int Count<T>(IEnumerable<T> items)
        {
            int n = 0;
            foreach (T _ in items) n++;
            return n;
        }

        private static string Describe(CommandKind kind)
        {
            switch (kind)
            {
                case CommandKind.Move: return "Moving";
                case CommandKind.MoveDirect: return "Driving straight";
                case CommandKind.Board: return "Boarding the rover";
                case CommandKind.Exit: return "Getting out";
                case CommandKind.Mine: return "Mining";
                case CommandKind.PlaceGenerator: return "Placing a generator";
                case CommandKind.PickUpGenerator: return "Collecting a generator";
                case CommandKind.AttachBattery: return "Connecting a battery";
                case CommandKind.DetachBattery: return "Disconnecting a battery";
                case CommandKind.RepairRover: return "Repairing the rover";
                case CommandKind.RepairShip: return "Repairing the hull";
                case CommandKind.CraftGenerator: return "Building a generator";
                case CommandKind.TakeBattery: return "Taking a battery";
                case CommandKind.InstallBattery: return "Installing a battery";
                case CommandKind.Launch: return "Boarding the ship";
                default: return "Handling cargo";
            }
        }

        // ---- Context: whatever is selected -----------------------------------------------------------------

        private void DrawContext()
        {
            Entity selected = Root.Controls.Selected;
            if (selected != null && selected.OwnerId != 0 && selected.OwnerId != Me.Id)
            {
                OtherPlayerContext(selected);
                return;
            }
            switch (selected)
            {
                case Ship ship: ShipContext(ship); break;
                case Rover rover: RoverContext(rover); break;
                case Vent vent: VentContext(vent); break;
                case Generator generator: GeneratorContext(generator); break;
                case Battery battery: BatteryContext(battery); break;
                case Deposit deposit: DepositContext(deposit); break;
                default: PilotContext(); break;
            }
        }

        private void OtherPlayerContext(Entity e)
        {
            string owner = Sim.NameOf(e.OwnerId);
            GUILayout.Label(e is Astronaut ? owner : $"{owner}'s {e.GetType().Name.ToLowerInvariant()}", _theme.Title);
            if (!Sim.FindPlayer(e.OwnerId).Connected) Text("This player is away.");
            switch (e)
            {
                case Ship s:
                    Text($"Hull {s.Hull:0}%.");
                    break;
                case Rover v:
                    Text(v.Wrecked ? "Wrecked." : $"Condition {v.Health:0}%.");
                    break;
                case Battery b:
                    Rect r = GUILayoutUtility.GetRect(10, 26, GUILayout.ExpandWidth(true));
                    HudTheme.BatteryBars(new Rect(r.x + 4, r.y + 4, 130, 18), b.Bars, b.Charging, b.Full && b.Holder == HolderKind.Generator);
                    break;
            }
            if (!(e is Astronaut)) Text("Only its owner can use it.");
        }

        private void PilotContext()
        {
            GUILayout.Label("Pilot", _theme.Title);
            Text(Pilot.InRover ? "Driving the rover." : "On foot. Carries one battery and one generator.");
            if (Pilot.InRover) Action("Get out (B)", CommandKind.Exit);
            else Action("Board rover (B)", CommandKind.Board, Root.Controls.MyRover);
            CarriedActions();
            CraftAction();
        }

        private void CraftAction() =>
            Action($"Build generator ({Balance.GeneratorIron} iron, {Balance.GeneratorCopper} copper)", CommandKind.CraftGenerator);

        private void CarriedActions()
        {
            Action("Put down a battery", CommandKind.DropBattery);
            Action("Put down a generator", CommandKind.DropGenerator);
        }

        private void RoverContext(Rover rover)
        {
            GUILayout.Label("Rover", _theme.Title);
            bool driving = Pilot.RoverId == rover.Id;
            Text(rover.Wrecked ? "Wrecked. It needs repairs before it can move." : rover.Health < 60 ? "Damaged and running slowly." : "In working order.");
            if (driving)
            {
                Action("Get out (B)", CommandKind.Exit);
                bool armed = Root.Controls.DriveStraightArmed;
                if (GUILayout.Button(armed ? "Cancel drive straight (G)" : "Drive straight... (G)", _theme.Button))
                    Defer(() => { Log(armed ? "DisarmDriveStraight" : "ArmDriveStraight"); Root.Controls.DriveStraightArmed = !armed; });
                Hint("Ignores the safe route. You can go over a cliff this way, but the fall damages the rover.");
            }
            else
            {
                Action("Board (B)", CommandKind.Board, rover);
            }
            Action($"Repair ({Balance.RoverRepairIron} iron, {Balance.RoverRepairCopper} copper per {Balance.RoverRepairAmount:0}%)", CommandKind.RepairRover, rover);

            GUILayout.Space(4);
            GUILayout.Label("CARGO", _theme.Heading);
            foreach (Battery b in Sim.BatteriesIn(HolderKind.Rover, rover.Id))
                BatteryRow(b, driving ? "Drop" : "Take", driving ? CommandKind.DropBattery : CommandKind.UnstowBattery, rover);
            Text($"Generators: {Count(Sim.GeneratorsIn(HolderKind.Rover, rover.Id))}");
            if (driving)
            {
                Action("Put down a generator", CommandKind.DropGenerator);
                CraftAction();
            }
            else
            {
                Action("Take a generator", CommandKind.UnstowGenerator, rover);
                Action("Load carried battery", CommandKind.StowBattery, rover);
                Action("Load carried generator", CommandKind.StowGenerator, rover);
            }
        }

        private void ShipContext(Ship ship)
        {
            GUILayout.Label("Spaceship", _theme.Title);
            Text(Sim.ShipReady(Me) ? "Ready to leave the planet!" : "Needs every battery full and a sound hull.");
            if (GUILayout.Button(Sim.ShipReady(Me) ? "BLAST OFF" : "Blast off anyway...", Sim.ShipReady(Me) ? _theme.Button : _theme.DangerButton))
                Defer(() => { if (Sim.ShipReady(Me)) Root.Controls.OrderFromPanel(CommandKind.Launch, ship); else { Log("LaunchWarning"); _dialog = Dialog.LaunchWarning; } });
            Action($"Repair hull ({Balance.ShipRepairIron} iron, {Balance.ShipRepairCopper} copper per {Balance.ShipRepairAmount:0}%)", CommandKind.RepairShip, ship);
            Action("Install a battery", CommandKind.InstallBattery, ship);

            GUILayout.Space(4);
            GUILayout.Label("BATTERY BAY", _theme.Heading);
            bool any = false;
            foreach (Battery b in Sim.BatteriesIn(HolderKind.Ship, ship.Id))
            {
                any = true;
                BatteryRow(b, "Take", CommandKind.TakeBattery, ship);
            }
            if (!any) Text("Empty.");
        }

        private void VentContext(Vent vent)
        {
            GUILayout.Label($"{vent.SizeName} steam vent", _theme.Title);
            if (!vent.Active)
            {
                Text("This vent has died out.");
                return;
            }
            Text($"Steam left: enough for {vent.Steam:0.00} batteries.");
            Rect r = GUILayoutUtility.GetRect(10, 12, GUILayout.ExpandWidth(true));
            HudTheme.Meter(r, vent.Steam / vent.Capacity, HudTheme.Accent);
            GUILayout.Space(4);
            Text("Open vents slowly blow themselves out. A generator holds the steam in.");
            Action("Place generator here", CommandKind.PlaceGenerator, vent);
        }

        private void GeneratorContext(Generator g)
        {
            GUILayout.Label("Generator", _theme.Title);
            if (!g.Deployed)
            {
                Text("Place it on a steam vent to produce power.");
                Action("Pick up", CommandKind.PickUpGenerator, g);
                return;
            }

            Vent vent = Sim.Find<Vent>(g.VentId);
            Text(vent.Active ? $"{vent.SizeName} vent, enough steam for {vent.Steam:0.00} batteries." : "The vent under it has run dry.");
            Rect r = GUILayoutUtility.GetRect(10, 12, GUILayout.ExpandWidth(true));
            HudTheme.Meter(r, vent.Steam / vent.Capacity, HudTheme.Accent);
            GUILayout.Space(4);
            Action("Connect a battery", CommandKind.AttachBattery, g);
            foreach (Battery b in Sim.BatteriesIn(HolderKind.Generator, g.Id))
                BatteryRow(b, "Disconnect", CommandKind.DetachBattery, g);
            Action("Pick up generator", CommandKind.PickUpGenerator, g);
        }

        private void BatteryContext(Battery b)
        {
            GUILayout.Label("Battery", _theme.Title);
            Rect r = GUILayoutUtility.GetRect(10, 26, GUILayout.ExpandWidth(true));
            HudTheme.BatteryBars(new Rect(r.x + 4, r.y + 4, 130, 18), b.Bars, b.Charging, b.Full && b.Holder == HolderKind.Generator);
            GUI.Label(new Rect(r.x + 146, r.y + 3, 100, 20), $"{Mathf.Floor(b.Charge * 100f):0}%", _theme.Label);
            switch (b.Holder)
            {
                case HolderKind.Generator:
                    Text(b.Full ? "Fully charged." : b.Charging ? "Charging..." : "Not charging: no steam left here.");
                    Action("Disconnect and take", CommandKind.DetachBattery, Sim.Find(b.HolderId), b.Id);
                    break;
                case HolderKind.Ground:
                    Text("Lying on the ground.");
                    Action("Pick up", CommandKind.PickUpBattery, b);
                    break;
                case HolderKind.Ship:
                    Text("Installed in the ship.");
                    Action("Take out", CommandKind.TakeBattery, Me.Ship, b.Id);
                    break;
                default:
                    Text(b.Holder == HolderKind.Rover ? "In the rover." : "In your hands.");
                    Action("Install in ship", CommandKind.InstallBattery, Me.Ship, b.Id);
                    Action("Put down", CommandKind.DropBattery, null, b.Id);
                    break;
            }
        }

        private void DepositContext(Deposit d)
        {
            GUILayout.Label($"{d.Ore} deposit", _theme.Title);
            Text(d.Amount > 0 ? $"{d.Amount} {d.Ore.ToString().ToLowerInvariant()} left. Mined on foot with the pickaxe." : "Mined out.");
            Action("Mine", CommandKind.Mine, d);
        }

        // ---- Context building blocks -----------------------------------------------------------------------

        private void Text(string text) => GUILayout.Label(text, _theme.Small);

        /// <summary>A command button that greys itself out, and explains why when pointed at.</summary>
        private void Action(string label, CommandKind kind, Entity target = null, int item = 0)
        {
            bool can = Root.Controls.CanDo(kind, target, item, out string reason);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && can;
            if (GUILayout.Button(label, _theme.Button)) Defer(() => Root.Controls.OrderFromPanel(kind, target, item));
            GUI.enabled = enabled;
            if (!can) Hint(reason);
        }

        /// <summary>Shows a hint at the bottom of the panel while the pointer is over the last control.</summary>
        private void Hint(string text)
        {
            if (Event.current.type == EventType.Repaint && GUILayoutUtility.GetLastRect().Contains(Event.current.mousePosition)) _hint = text;
        }

        private void BatteryRow(Battery b, string label, CommandKind kind, Entity target)
        {
            Rect r = GUILayoutUtility.GetRect(10, 26, GUILayout.ExpandWidth(true));
            HudTheme.BatteryBars(new Rect(r.x + 4, r.y + 5, 86, 15), b.Bars, b.Charging, b.Full && b.Holder == HolderKind.Generator);
            GUI.Label(new Rect(r.x + 98, r.y + 3, 50, 20), $"{Mathf.Floor(b.Charge * 100f):0}%", _theme.Label);
            var button = new Rect(r.xMax - 92, r.y + 2, 90, 22);
            bool can = Root.Controls.CanDo(kind, target, b.Id, out string reason);
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && can;
            int id = b.Id;
            if (GUI.Button(button, label, _theme.SmallButton)) Defer(() => Root.Controls.OrderFromPanel(kind, target, id));
            GUI.enabled = enabled;
            if (!can && Event.current.type == EventType.Repaint && button.Contains(Event.current.mousePosition)) _hint = reason;
        }

        // ---- Over the world --------------------------------------------------------------------------------

        /// <summary>Five-bar indicators above connected and dropped batteries, readable at any zoom.</summary>
        private void DrawBatteryLabels()
        {
            if (Event.current.type != EventType.Repaint) return;
            Camera cam = Root.Rig.Camera;
            foreach (WorldView.View view in Root.World.Views)
            {
                if (!(view.Entity is Battery b) || !view.Pickable) continue;
                Vector3 p = cam.WorldToScreenPoint(view.PickCentre + Vector3.up * 1.1f);
                if (p.z <= 0 || p.x > Screen.width - PanelPixels - 30 * Scale) continue;
                var r = new Rect(p.x / Scale - 21, (Screen.height - p.y) / Scale - 6, 42, 11);
                HudTheme.BatteryBars(r, b.Bars, b.Charging, b.Full && b.Holder == HolderKind.Generator);
            }
        }

        /// <summary>Names above other players and their vehicles.</summary>
        private void DrawPlayerNames()
        {
            if (Event.current.type != EventType.Repaint || Sim.Players.Count < 2) return;
            Camera cam = Root.Rig.Camera;
            foreach (WorldView.View view in Root.World.Views)
            {
                Entity e = view.Entity;
                if (!view.Pickable || e.OwnerId == Me.Id || !(e is Unit || e is Ship)) continue;
                Vector3 p = cam.WorldToScreenPoint(view.PickCentre + Vector3.up * (e is Ship ? 7f : 2.2f));
                if (p.z <= 0 || p.x > Screen.width - PanelPixels - 60 * Scale) continue;
                var r = new Rect(p.x / Scale - 70, (Screen.height - p.y) / Scale - 10, 140, 20);
                HudTheme.Fill(new Rect(r.x + 10, r.y, r.width - 20, r.height), new Color(0.03f, 0.04f, 0.06f, 0.6f));
                HudTheme.Fill(new Rect(r.x + 10, r.yMax - 2, r.width - 20, 2), Palette.OfPlayer(e.OwnerId));
                GUI.Label(r, Sim.NameOf(e.OwnerId), _theme.NameTag);
            }
        }

        /// <summary>Semi-transparent bands that show where the pointer scrolls the map. They fade in as it gets close.</summary>
        private void DrawScrollMargins()
        {
            if (Event.current.type != EventType.Repaint || !Root.Rig.EdgeScroll) return;
            float depth = Root.Rig.EdgeMargin / Scale, mapWidth = Width - PanelWidth;
            Vector2 mouse = Event.current.mousePosition, pan = Root.Rig.EdgePan;
            bool overMap = mouse.x <= mapWidth;
            Band(new Rect(0, 0, depth, Height), new Vector2(-1, 0), mouse.x, -pan.x);
            Band(new Rect(mapWidth - depth, 0, depth, Height), new Vector2(1, 0), mapWidth - mouse.x, pan.x);
            Band(new Rect(0, 0, mapWidth, depth), new Vector2(0, -1), mouse.y, pan.y);
            Band(new Rect(0, Height - depth, mapWidth, depth), new Vector2(0, 1), Height - mouse.y, -pan.y);

            void Band(Rect r, Vector2 outward, float distance, float strength)
            {
                bool active = strength > 0f;
                float near = overMap ? Mathf.Clamp01(1f - (distance - depth) / (depth * 3f)) : 0f;
                float alpha = active ? 0.16f + 0.16f * strength : 0.10f * near;
                if (alpha < 0.005f) return;

                // Strongest at the rim, fading towards the map.
                const int steps = 6;
                for (int i = 0; i < steps; i++)
                {
                    float a = alpha * (i + 1) / steps, t = depth / steps;
                    Rect strip = outward.x < 0 ? new Rect(r.xMax - (i + 1) * t, r.y, t, r.height)
                        : outward.x > 0 ? new Rect(r.x + i * t, r.y, t, r.height)
                        : outward.y < 0 ? new Rect(r.x, r.yMax - (i + 1) * t, r.width, t)
                        : new Rect(r.x, r.y + i * t, r.width, t);
                    HudTheme.Fill(strip, Fade(HudTheme.Accent, a));
                }

                // An arrowhead in the middle of the band.
                float size = depth * 0.42f, cx = r.x + r.width / 2, cy = r.y + r.height / 2;
                Color arrow = Fade(Color.white, active ? 0.9f : 0.45f * near);
                for (float d = 0; d < size; d += 1f)
                {
                    float half = size - d, along = d - size / 2;
                    HudTheme.Fill(outward.x != 0
                        ? new Rect(cx + along * outward.x, cy - half, 1, half * 2)
                        : new Rect(cx - half, cy + along * outward.y, half * 2, 1), arrow);
                }
            }
        }

        private void DrawMessages()
        {
            float y = Height - 16;
            for (int i = Root.Messages.Count - 1; i >= 0; i--)
            {
                GameRoot.Message m = Root.Messages[i];
                float age = Time.unscaledTime - m.Time;
                float alpha = Mathf.Clamp01((14f - age) / 2f);
                if (alpha <= 0) continue;
                y -= 27;
                var r = new Rect(14, y, Mathf.Min(560, Width - PanelWidth - 28), 24);
                HudTheme.Fill(r, new Color(0.04f, 0.05f, 0.08f, 0.8f * alpha));
                HudTheme.Fill(new Rect(r.x, r.y, 3, r.height), Fade(ColorOf(m.Event.Kind), alpha));
                Color old = GUI.color;
                GUI.color = new Color(1, 1, 1, alpha);
                GUI.Label(new Rect(r.x + 10, r.y + 2, r.width - 14, 22), m.Event.Text, _theme.Label);
                GUI.color = old;
                Event e = Event.current;
                if (GUI.enabled && e.type == EventType.MouseDown && r.Contains(e.mousePosition))
                {
                    Vec2 pos = m.Event.Pos;
                    Defer(() => { Log("LookAt", "message"); Root.Rig.LookAt(pos); });
                }
            }
        }

        private static Color Fade(Color c, float a) => new Color(c.r, c.g, c.b, a);

        private static Color ColorOf(EventKind kind)
        {
            switch (kind)
            {
                case EventKind.Good:
                case EventKind.Victory: return HudTheme.Good;
                case EventKind.Warning:
                case EventKind.Fall: return HudTheme.Warn;
                case EventKind.Crash: return HudTheme.Bad;
                default: return HudTheme.Accent;
            }
        }
    }
}
