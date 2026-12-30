using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using PlanetX.Core;
using PlanetX.Net;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>
    /// Hosting, finding and joining games on the local network. Nothing touches the network until the player asks for it.
    /// </summary>
    public sealed class LanService : IDisposable
    {
        private const string TokenKey = "LanToken";

        private LanHost _host;
        private LanAnnouncer _announcer;
        private LanBrowser _browser;
        private LanClient _joined;

        public bool Hosting => _host != null;
        public string Error { get; private set; }
        /// <summary>An attempt to join that has not succeeded or failed yet, or null.</summary>
        public LanClient Joining { get; private set; }
        public IEnumerable<DiscoveredServer> Servers => _browser != null ? _browser.Servers : Array.Empty<DiscoveredServer>();
        /// <summary>What others can type in to join without seeing the game in their list.</summary>
        public string HostAddress { get; private set; }

        // ---- Hosting -------------------------------------------------------------------------------------

        public void Host(LocalSession session, string gameName)
        {
            StopHosting();
            Attempt(() =>
            {
                _host = new LanHost(session, gameName);
                _announcer = new LanAnnouncer(_host.Beacon);
            });
            if (Error != null) { StopHosting(); return; }
            string port = _host.Port == LanHost.DefaultPort ? "" : ":" + _host.Port;
            HostAddress = string.Join("  or  ", LanHost.LocalAddresses().Take(2).Select(a => a + port));
            // Other players depend on this PC, so the game goes on when its window is in the background.
            Application.runInBackground = true;
        }

        public void StopHosting()
        {
            _announcer?.Dispose();
            _host?.Dispose();
            _announcer = null;
            _host = null;
            Application.runInBackground = false;
        }

        // ---- Joining -------------------------------------------------------------------------------------

        public void StartBrowsing()
        {
            if (_browser == null) Attempt(() => _browser = new LanBrowser());
        }

        public void StopBrowsing()
        {
            _browser?.Dispose();
            _browser = null;
        }

        public void Join(IPAddress address, int port, string playerName)
        {
            CancelJoin();
            Attempt(() => Joining = new LanClient(address, port, playerName, Token()));
            if (Joining != null) Application.runInBackground = true;
        }

        /// <summary>Accepts "192.168.1.20" or "192.168.1.20:47811".</summary>
        public bool Join(string text, string playerName)
        {
            string[] parts = text.Trim().Split(':');
            int port = LanHost.DefaultPort;
            bool valid = parts.Length <= 2 && parts[0].Split('.').Length == 4 && IPAddress.TryParse(parts[0], out _)
                && (parts.Length == 1 || int.TryParse(parts[1], out port) && port > 0 && port < 65536);
            if (valid) Join(IPAddress.Parse(parts[0]), port, playerName);
            return valid;
        }

        public void CancelJoin()
        {
            if (Joining == null) return;
            Joining.Dispose();
            Joining = null;
            Application.runInBackground = false;
        }

        public void JoinFinished()
        {
            _joined = Joining;
            Joining = null;
            StopBrowsing();
        }

        /// <summary>Stops hosting, or leaves the game we joined.</summary>
        public void LeaveGame()
        {
            CancelJoin();
            _joined?.Dispose();
            _joined = null;
            StopHosting();
        }

        /// <summary>Remembered on this PC, so that a player who comes back gets their own ship again.</summary>
        private static Guid Token()
        {
            if (Guid.TryParse(PlayerPrefs.GetString(TokenKey, ""), out Guid token)) return token;
            token = Guid.NewGuid();
            PlayerPrefs.SetString(TokenKey, token.ToString());
            PlayerPrefs.Save();
            return token;
        }

        // ---- Every frame ---------------------------------------------------------------------------------

        public void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            _host?.Update(now);
            _announcer?.Update(now);
            _browser?.Update(now);
        }

        private void Attempt(Action start)
        {
            Error = null;
            try { start(); }
            catch (SocketException e) { Error = "The network is not available: " + e.Message; }
        }

        public void Dispose()
        {
            LeaveGame();
            StopBrowsing();
        }
    }
}
