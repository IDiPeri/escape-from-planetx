using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using PlanetX.Core;

namespace PlanetX.Net
{
    /// <summary>
    /// Opens a running <see cref="LocalSession"/> to other players. The host's simulation decides everything:
    /// clients send commands and receive the resulting state ten times a second.
    /// </summary>
    public sealed class LanHost : IDisposable
    {
        public const int DefaultPort = 47811;
        public const int TicksPerSnapshot = 2;
        private const int MaxClientMessage = 512;
        private const int MaxStrangers = 8;
        private const double HelloSeconds = 5.0;

        private sealed class Peer
        {
            public Link Link;
            public double Since;
            public int PlayerId; // 0 until the hello was accepted
            public int SentExploration = -1;
        }

        private readonly LocalSession _session;
        private readonly TcpListener _listener;
        private readonly List<Peer> _peers = new List<Peer>();
        /// <summary>Lets a player who dropped out take their place again. Never sent to other players.</summary>
        private readonly Dictionary<Guid, int> _tokens = new Dictionary<Guid, int>();
        private int _lastSnapshot = -1;

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public ServerBeacon Beacon { get; }

        public LanHost(LocalSession session, string gameName, int port = DefaultPort) : this(session, gameName, IPAddress.Any, port) { }

        public LanHost(LocalSession session, string gameName, IPAddress address, int port)
        {
            _session = session;
            _listener = Listen(address, port);
            _session.Emitted += Forward;
            Beacon = new ServerBeacon { Name = gameName, GamePort = Port, MaxPlayers = Balance.MaxPlayers, Seed = session.Sim.Map.Seed };
            RefreshBeacon();
        }

        private static TcpListener Listen(IPAddress address, int port)
        {
            try { return Start(port); }
            // Another copy of the game may be hosting on this PC. The beacon tells everyone which port was chosen instead.
            catch (SocketException) when (port != 0) { return Start(0); }

            TcpListener Start(int p)
            {
                var listener = new TcpListener(address, p) { ExclusiveAddressUse = true };
                listener.Start(MaxStrangers);
                return listener;
            }
        }

        /// <param name="now">Any steadily increasing clock, in seconds.</param>
        public void Update(double now)
        {
            Accept(now);
            foreach (Peer peer in _peers.ToList())
            {
                peer.Link.Poll(now);
                try { Listen(peer, now); }
                catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException)
                {
                    peer.Link.Dispose(); // it does not speak our language
                }
                if (peer.PlayerId == 0 && now - peer.Since > HelloSeconds) peer.Link.Dispose();
                if (peer.Link.Closed) Remove(peer);
            }

            int tick = _session.Sim.TickCount;
            if (tick - _lastSnapshot >= TicksPerSnapshot)
            {
                _lastSnapshot = tick;
                foreach (Peer peer in _peers) SendSnapshot(peer);
            }
            RefreshBeacon();
        }

        private void Accept(double now)
        {
            while (_listener.Pending())
            {
                Socket socket = _listener.AcceptSocket();
                if (_peers.Count(p => p.PlayerId == 0) >= MaxStrangers) { socket.Dispose(); continue; }
                _peers.Add(new Peer { Link = new Link(socket, MaxClientMessage), Since = now });
            }
        }

        private void Listen(Peer peer, double now)
        {
            while (peer.Link.TryRead(out MessageKind kind, out BinaryReader body))
            {
                switch (kind)
                {
                    case MessageKind.Hello when peer.PlayerId == 0:
                        Welcome(peer, body, now);
                        break;
                    case MessageKind.Command when peer.PlayerId != 0:
                        // Whoever the command claims to come from, it counts for the player on this connection.
                        _session.SubmitFor(peer.PlayerId, Command.Read(body));
                        break;
                    case MessageKind.Goodbye:
                        peer.Link.Dispose();
                        return;
                }
            }
        }

        private void Welcome(Peer peer, BinaryReader body, double now)
        {
            byte version = body.ReadByte();
            if (version != ServerBeacon.ProtocolVersion) { Refuse(peer, "Your versions of the game do not match."); return; }
            var token = new Guid(body.ReadBytes(16));
            string name = ServerBeacon.CleanName(body.ReadString(), "Pilot");

            Simulation sim = _session.Sim;
            int playerId = 0;
            if (_tokens.TryGetValue(token, out int known) && sim.FindPlayer(known) != null)
            {
                Peer old = _peers.Find(p => p.PlayerId == known);
                if (old == null) playerId = known;
                else if (now - old.Link.LastHeard > Link.PingSeconds * 3)
                {
                    // The same player is back before we noticed that they were gone.
                    old.Link.Dispose();
                    old.PlayerId = 0;
                    playerId = known;
                }
                else token = Guid.NewGuid(); // a second copy of the game on the same PC
            }

            if (playerId == 0)
            {
                if (sim.Players.Count >= Balance.MaxPlayers)
                {
                    Player away = sim.Players.Find(p => !p.Connected);
                    if (away == null) { Refuse(peer, "This game is full."); return; }
                    sim.RemovePlayer(away.Id);
                }
                playerId = sim.AddPlayer(UniqueName(name)).PlayerId;
                _tokens[token] = playerId;
            }
            else
            {
                sim.SetConnected(playerId, true);
            }

            peer.PlayerId = playerId;
            int seed = sim.Map.Seed;
            peer.Link.Send(MessageKind.Welcome, w =>
            {
                w.Write(playerId);
                w.Write(seed);
            });
            SendSnapshot(peer);
        }

        private string UniqueName(string name)
        {
            string result = name;
            for (int n = 2; _session.Sim.Players.Exists(p => p.Name == result); n++) result = $"{name} {n}";
            return result;
        }

        private static void Refuse(Peer peer, string reason)
        {
            peer.Link.Send(MessageKind.Refused, w => w.Write(reason));
            peer.Link.Dispose();
        }

        private void SendSnapshot(Peer peer)
        {
            // A slow connection skips states instead of falling further and further behind.
            Player player = _session.Sim.FindPlayer(peer.PlayerId);
            if (player == null || peer.Link.Busy || peer.Link.Closed) return;
            bool exploration = peer.SentExploration != player.Explored.Version;
            peer.SentExploration = player.Explored.Version;
            peer.Link.Send(MessageKind.Snapshot, w => _session.Sim.WriteState(w, player.Id, exploration));
            peer.Link.Flush();
        }

        private void Forward(GameEvent e)
        {
            foreach (Peer peer in _peers)
            {
                if (peer.PlayerId == 0 || e.PlayerId != 0 && e.PlayerId != peer.PlayerId) continue;
                peer.Link.Send(MessageKind.Event, w =>
                {
                    w.Write((byte)e.Kind);
                    w.Write(e.Text);
                    w.Write(e.Pos.X);
                    w.Write(e.Pos.Z);
                    w.Write(e.PlayerId);
                });
            }
        }

        private void Remove(Peer peer)
        {
            peer.Link.Dispose();
            _peers.Remove(peer);
            if (peer.PlayerId != 0) _session.Sim.SetConnected(peer.PlayerId, false);
        }

        private void RefreshBeacon() => Beacon.Players = _session.Sim.Players.Count(p => p.Connected);

        /// <summary>Addresses at which other PCs can probably reach this one.</summary>
        public static List<IPAddress> LocalAddresses()
        {
            var result = new List<IPAddress>();
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    IPInterfaceProperties properties = nic.GetIPProperties();
                    // Virtual adapters have no gateway; real networks do.
                    if (!properties.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork)) continue;
                    result.AddRange(properties.UnicastAddresses.Select(u => u.Address).Where(a => a.AddressFamily == AddressFamily.InterNetwork));
                }
            }
            catch (NetworkInformationException) { /* Showing the address is only a convenience. */ }
            return result;
        }

        public void Dispose()
        {
            _session.Emitted -= Forward;
            foreach (Peer peer in _peers.ToList())
            {
                peer.Link.Send(MessageKind.Goodbye);
                Remove(peer);
            }
            _listener.Stop();
        }
    }
}
