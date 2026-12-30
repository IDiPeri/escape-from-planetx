using System;
using System.Collections.Generic;
using System.Linq;
using PlanetX.Core;
using PlanetX.Net;
using UnityEngine;

namespace PlanetX.Game
{
    public sealed partial class Hud
    {
        private enum Dialog { None, LaunchWarning, Help }
        private enum MenuPage { Main, NewGame, Lan, Help }

        private Dialog _dialog;
        private MenuPage _page;
        private string _seedText = "";
        private string _gameName = "Crash site";
        private bool _visibleOnLan;

        private const string HelpText =
            "GOAL\n" +
            "Charge all six batteries, install them in the ship, repair the hull to 100% and blast off.\n\n" +
            "POWER\n" +
            "Find steam vents, place a generator on one and connect up to three batteries. Small vents give a quarter of a charge, huge ones about three full batteries. Vents run dry, so keep exploring.\n\n" +
            "GETTING AROUND\n" +
            "On foot you carry one battery and one generator. The rover is much faster and carries three of each, but cannot cross rough ground or cliffs. Rocks and falls damage it.\n\n" +
            "MATERIALS\n" +
            "Mine iron and copper on foot. Use them to build generators and to repair the rover and the ship.\n\n" +
            "CONTROLS\n" +
            "Left click: select        Right click: move or act        Shift + right click: queue\n" +
            "Ctrl + right click, or G then click: drive straight, even over a cliff\n" +
            "W A S D, arrows, screen edge or middle drag: move the camera        Wheel: zoom\n" +
            "Q / E: turn        R / F: tilt        Home: reset the angle\n" +
            "1 / 2 / 3: go to pilot, rover, ship        B: board or leave the rover\n" +
            "X: stop        Space: pause        Esc: menu";

        /// <summary>Esc closes whatever is open, or else opens the pause menu.</summary>
        public void Escape()
        {
            if (DialogOpen) _dialog = Dialog.None;
            else if (Root.Controls.DriveStraightArmed) Root.Controls.DriveStraightArmed = false;
            else Root.SetPaused(Root.State == GameScreen.Playing);
        }

        // ---- Main menu -------------------------------------------------------------------------------------

        private void DrawMenu()
        {
            HudTheme.Fill(new Rect(0, 0, Width, Height), new Color(0.02f, 0.03f, 0.05f, 0.45f));
            GUI.Label(new Rect(0, Height * 0.12f, Width, 60), "ESCAPE FROM PLANET X", _theme.BigTitle);
            GUI.Label(new Rect(0, Height * 0.12f + 58, Width, 24), "Your ship is down. Your batteries are dead. The planet is full of steam.", _theme.Centered);

            switch (_page)
            {
                case MenuPage.NewGame: Window(420, 270, NewGamePage); break;
                case MenuPage.Lan: Window(560, 380, LanPage); break;
                case MenuPage.Help: Window(700, 560, HelpPage); break;
                default: Window(320, 220, MainPage); break;
            }
        }

        private void MainPage()
        {
            if (GUILayout.Button("New expedition", _theme.Button)) Defer(() => _page = MenuPage.NewGame);
            if (GUILayout.Button("LAN games", _theme.Button)) Defer(() => { _page = MenuPage.Lan; Root.Lan.StartBrowsing(); });
            if (GUILayout.Button("How to play", _theme.Button)) Defer(() => _page = MenuPage.Help);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Quit", _theme.Button)) Defer(Root.Quit);
        }

        private void NewGamePage()
        {
            GUILayout.Label("New expedition", _theme.Title);
            GUILayout.Label("Planet number (leave empty for a random planet)", _theme.Small);
            _seedText = GUILayout.TextField(_seedText, 9, _theme.Field);
            _visibleOnLan = GUILayout.Toggle(_visibleOnLan, " Announce this game on the local network", _theme.Toggle);
            if (_visibleOnLan)
            {
                GUILayout.Label("Others will see this name, but cannot join yet. Windows may ask about network access.", _theme.Small);
                _gameName = GUILayout.TextField(_gameName, ServerBeacon.MaxNameLength, _theme.Field);
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Start", _theme.Button)) Defer(StartGame);
            BackButton();
        }

        private void StartGame()
        {
            if (!int.TryParse(_seedText, out int seed)) seed = Math.Abs(Environment.TickCount % 1000000);
            _page = MenuPage.Main;
            _dialog = Dialog.None;
            Root.NewGame(seed, _visibleOnLan, _gameName);
        }

        private void LanPage()
        {
            GUILayout.Label("Games on the local network", _theme.Title);
            GUILayout.Label("Discovery works in this version. Joining will come with multiplayer.", _theme.Small);
            GUILayout.Space(6);
            if (Root.Lan.Error != null) GUILayout.Label(Root.Lan.Error, _theme.Label);
            List<DiscoveredServer> servers = Root.Lan.Servers.OrderBy(s => s.Beacon.Name).Take(7).ToList();
            if (servers.Count == 0 && Root.Lan.Error == null) GUILayout.Label("Searching...", _theme.Label);
            foreach (DiscoveredServer s in servers)
            {
                Rect r = GUILayoutUtility.GetRect(10, 28, GUILayout.ExpandWidth(true));
                HudTheme.Fill(r, HudTheme.BoxColor);
                GUI.Label(new Rect(r.x + 8, r.y + 4, 250, 20), s.Beacon.Name, _theme.Label);
                GUI.Label(new Rect(r.x + 260, r.y + 4, 180, 20), $"{s.Address}   {s.Beacon.Players}/{s.Beacon.MaxPlayers}", _theme.Small);
                GUI.enabled = false;
                GUI.Button(new Rect(r.xMax - 74, r.y + 3, 70, 22), "Join", _theme.SmallButton);
                GUI.enabled = true;
            }
            GUILayout.FlexibleSpace();
            BackButton();
        }

        private void HelpPage()
        {
            GUILayout.Label("How to play", _theme.Title);
            GUILayout.Label(HelpText, _theme.Label);
            GUILayout.FlexibleSpace();
            BackButton();
        }

        private void BackButton()
        {
            if (GUILayout.Button("Back", _theme.Button)) Defer(() => { _page = MenuPage.Main; Root.Lan.StopBrowsing(); });
        }

        // ---- During a game ---------------------------------------------------------------------------------

        private void DrawOverlays()
        {
            if (Sim.Phase == Phase.Won)
            {
                Window(460, 230, VictoryPage);
                return;
            }
            switch (_dialog)
            {
                case Dialog.LaunchWarning: Window(460, 290, LaunchWarningPage); return;
                case Dialog.Help: Window(700, 560, InGameHelpPage); return;
            }
            if (Root.State == GameScreen.Paused) Window(320, 300, PausePage);
        }

        private void PausePage()
        {
            GUILayout.Label("Paused", _theme.Title);
            GUILayout.Label($"Planet number {Root.Seed}", _theme.Small);
            if (GUILayout.Button("Continue", _theme.Button)) Defer(() => Root.SetPaused(false));
            if (GUILayout.Button("How to play", _theme.Button)) Defer(() => _dialog = Dialog.Help);
            bool edge = GUILayout.Toggle(Root.Rig.EdgeScroll, " Move camera at screen edges", _theme.Toggle);
            if (edge != Root.Rig.EdgeScroll) Defer(() => Root.SetEdgeScroll(edge));
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Abandon expedition", _theme.DangerButton)) Defer(Root.ShowMenu);
        }

        private void InGameHelpPage()
        {
            GUILayout.Label("How to play", _theme.Title);
            GUILayout.Label(HelpText, _theme.Label);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Close", _theme.Button)) Defer(() => _dialog = Dialog.None);
        }

        private void LaunchWarningPage()
        {
            GUILayout.Label("The ship is not ready", _theme.Title);
            GUILayout.Label($"Batteries installed and full: {Sim.BatteriesReady} of {Sim.Batteries.Count}\nHull: {Sim.Ship.Hull:0}%", _theme.Label);
            GUILayout.Space(6);
            GUILayout.Label("You cannot reach orbit like this. The ship will lift off and come down somewhere you do not choose, probably with more hull damage. " +
                            "Every battery on board will be drained. Generators in the field stay where they are, and so does the rover unless it is parked next to the ship.", _theme.Label);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Blast off anyway", _theme.DangerButton))
                Defer(() => { _dialog = Dialog.None; Root.Controls.OrderFromPanel(CommandKind.Launch, Sim.Ship, confirmed: true); });
            if (GUILayout.Button("Stay on the ground", _theme.Button)) Defer(() => _dialog = Dialog.None);
        }

        private void VictoryPage()
        {
            int minutes = (int)(Sim.Time / 60f), seconds = (int)(Sim.Time % 60f);
            GUILayout.Label("You escaped from Planet X!", _theme.Title);
            GUILayout.Label($"Time on the planet: {minutes} min {seconds:00} s\nFailed launches: {Sim.Hops}\nPlanet number: {Root.Seed}", _theme.Label);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Back to main menu", _theme.Button)) Defer(Root.ShowMenu);
        }

        /// <summary>A centred box with laid-out content.</summary>
        private void Window(float width, float height, Action content)
        {
            float centre = Root.State == GameScreen.Menu ? Width / 2 : (Width - PanelWidth) / 2;
            float top = Root.State == GameScreen.Menu ? Mathf.Min(Height * 0.33f, Height - height - 20) : (Height - height) / 2;
            var r = new Rect(centre - width / 2, top, width, height);
            HudTheme.Fill(r, HudTheme.PanelColor);
            HudTheme.Frame(r, HudTheme.LineColor);
            GUILayout.BeginArea(new Rect(r.x + 18, r.y + 16, r.width - 36, r.height - 32));
            content();
            GUILayout.EndArea();
        }
    }
}
