using System;
using System.Collections.Generic;
using System.Net.Sockets;
using PlanetX.Net;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>
    /// Connects LAN discovery to the game. Announcing and browsing both work today; joining a game does not exist yet,
    /// so hosts advertise GamePort 0 ("not joinable"). Nothing touches the network until the player asks for it.
    /// </summary>
    public sealed class LanService : IDisposable
    {
        private LanAnnouncer _announcer;
        private LanBrowser _browser;

        public bool Announcing => _announcer != null;
        public bool Browsing => _browser != null;
        public string Error { get; private set; }
        public IEnumerable<DiscoveredServer> Servers => _browser != null ? _browser.Servers : Array.Empty<DiscoveredServer>();

        public void StartAnnouncing(string gameName, int seed)
        {
            StopAnnouncing();
            Attempt(() => _announcer = new LanAnnouncer(new ServerBeacon { Name = gameName, Seed = seed }));
            // Otherwise the game would vanish from other players' lists as soon as its window loses focus.
            Application.runInBackground = Announcing;
        }

        public void StopAnnouncing()
        {
            _announcer?.Dispose();
            _announcer = null;
            Application.runInBackground = false;
        }

        public void StartBrowsing()
        {
            if (!Browsing) Attempt(() => _browser = new LanBrowser());
        }

        public void StopBrowsing()
        {
            _browser?.Dispose();
            _browser = null;
        }

        public void Update()
        {
            double now = Time.realtimeSinceStartupAsDouble;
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
            StopAnnouncing();
            StopBrowsing();
        }
    }
}
