using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PlanetX.Net
{
    /// <summary>Broadcasts a <see cref="ServerBeacon"/> on every local network. Call <see cref="Update"/> regularly.</summary>
    public sealed class LanAnnouncer : IDisposable
    {
        public const double IntervalSeconds = 1.0;

        public ServerBeacon Beacon { get; }
        private readonly UdpClient _socket;
        private readonly List<IPEndPoint> _targets;
        private double _next;

        /// <param name="targets">Where to send. Leave empty to broadcast to every connected IPv4 network.</param>
        public LanAnnouncer(ServerBeacon beacon, params IPEndPoint[] targets)
        {
            Beacon = beacon;
            _targets = targets.Length > 0 ? targets.ToList() : BroadcastTargets();
            _socket = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
        }

        /// <param name="now">Any steadily increasing clock, in seconds.</param>
        public void Update(double now)
        {
            if (now < _next) return;
            _next = now + IntervalSeconds;
            byte[] packet = Beacon.Encode();
            foreach (IPEndPoint target in _targets)
            {
                try { _socket.Send(packet, packet.Length, target); }
                catch (SocketException) { /* A network that just went away must not stop the others. */ }
            }
        }

        private static List<IPEndPoint> BroadcastTargets()
        {
            // 255.255.255.255 leaves through one adapter only, so each network's own broadcast address is used as well.
            var addresses = new HashSet<IPAddress> { IPAddress.Broadcast };
            try
            {
                foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    foreach (UnicastIPAddressInformation info in nic.GetIPProperties().UnicastAddresses)
                    {
                        if (info.Address.AddressFamily != AddressFamily.InterNetwork || info.IPv4Mask == null) continue;
                        byte[] ip = info.Address.GetAddressBytes(), mask = info.IPv4Mask.GetAddressBytes();
                        if (mask.All(m => m == 0)) continue;
                        for (int i = 0; i < 4; i++) ip[i] |= (byte)~mask[i];
                        addresses.Add(new IPAddress(ip));
                    }
                }
            }
            catch (NetworkInformationException) { /* The general broadcast address is still there. */ }
            return addresses.Select(a => new IPEndPoint(a, ServerBeacon.DiscoveryPort)).ToList();
        }

        public void Dispose() => _socket.Dispose();
    }

    /// <summary>A server heard on the network.</summary>
    public sealed class DiscoveredServer
    {
        public ServerBeacon Beacon;
        public IPAddress Address;
        public double LastSeen;
    }

    /// <summary>Listens for beacons and keeps an up-to-date list. Polled from the main thread; it uses no threads.</summary>
    public sealed class LanBrowser : IDisposable
    {
        public const double ExpirySeconds = 4.0;
        private const int MaxServers = 64;
        private const int MaxPacketsPerUpdate = 64;

        private readonly UdpClient _socket;
        private readonly Dictionary<Guid, DiscoveredServer> _servers = new Dictionary<Guid, DiscoveredServer>();

        public IReadOnlyCollection<DiscoveredServer> Servers => _servers.Values;
        public int Port => ((IPEndPoint)_socket.Client.LocalEndPoint).Port;

        public LanBrowser(int port = ServerBeacon.DiscoveryPort) : this(IPAddress.Any, port) { }

        public LanBrowser(IPAddress address, int port)
        {
            _socket = new UdpClient(AddressFamily.InterNetwork);
            try
            {
                // Lets two copies of the game listen on one PC.
                _socket.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                _socket.Client.Bind(new IPEndPoint(address, port));
            }
            catch
            {
                _socket.Dispose();
                throw;
            }
        }

        public void Update(double now)
        {
            for (int i = 0; i < MaxPacketsPerUpdate; i++)
            {
                try
                {
                    if (_socket.Available <= 0) break;
                    var from = new IPEndPoint(IPAddress.Any, 0);
                    byte[] data = _socket.Receive(ref from);
                    if (!ServerBeacon.TryDecode(data, out ServerBeacon beacon)) continue;
                    if (!_servers.ContainsKey(beacon.ServerId) && _servers.Count >= MaxServers) continue;
                    _servers[beacon.ServerId] = new DiscoveredServer { Beacon = beacon, Address = from.Address, LastSeen = now };
                }
                catch (SocketException) { break; }
            }
            foreach (Guid id in _servers.Where(s => now - s.Value.LastSeen > ExpirySeconds).Select(s => s.Key).ToList())
                _servers.Remove(id);
        }

        public void Dispose() => _socket.Dispose();
    }
}
