using System;
using System.IO;
using System.Text;

namespace PlanetX.Net
{
    /// <summary>What a host tells the local network about its game, once a second.</summary>
    public sealed class ServerBeacon
    {
        /// <summary>UDP port that beacons are broadcast on.</summary>
        public const int DiscoveryPort = 47810;
        /// <summary>Raise this whenever the simulation or the wire format changes incompatibly.</summary>
        public const byte ProtocolVersion = 2;
        public const int MaxNameLength = 40;
        public const int MaxPacketSize = 256;

        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("EFPX");

        public Guid ServerId = Guid.NewGuid();
        public string Name = "Expedition";
        /// <summary>TCP port to join on. 0 means the host does not accept players.</summary>
        public int GamePort;
        public int Players = 1;
        public int MaxPlayers = 1;
        public int Seed;
        public byte Version = ProtocolVersion;

        public bool Joinable => GamePort > 0 && Version == ProtocolVersion && Players < MaxPlayers;

        public byte[] Encode()
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream, Encoding.UTF8))
            {
                w.Write(Magic);
                w.Write(Version);
                w.Write(ServerId.ToByteArray());
                w.Write(CleanName(Name));
                w.Write((ushort)GamePort);
                w.Write((byte)Players);
                w.Write((byte)MaxPlayers);
                w.Write(Seed);
                w.Flush();
                return stream.ToArray();
            }
        }

        /// <summary>Anything can arrive on a UDP port, so decoding never throws and never trusts the content.</summary>
        public static bool TryDecode(byte[] data, out ServerBeacon beacon)
        {
            beacon = null;
            if (data == null || data.Length < Magic.Length + 1 || data.Length > MaxPacketSize) return false;
            for (int i = 0; i < Magic.Length; i++)
                if (data[i] != Magic[i]) return false;
            try
            {
                using (var r = new BinaryReader(new MemoryStream(data, Magic.Length, data.Length - Magic.Length), Encoding.UTF8))
                {
                    var b = new ServerBeacon { Version = r.ReadByte() };
                    byte[] id = r.ReadBytes(16);
                    if (id.Length != 16) return false;
                    b.ServerId = new Guid(id);
                    b.Name = CleanName(r.ReadString());
                    b.GamePort = r.ReadUInt16();
                    b.Players = r.ReadByte();
                    b.MaxPlayers = r.ReadByte();
                    b.Seed = r.ReadInt32();
                    beacon = b;
                    return true;
                }
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException)
            {
                return false;
            }
        }

        // Names from the network end up on screen, so control characters and rich-text brackets are removed.
        public static string CleanName(string name, string fallback = "Expedition")
        {
            var sb = new StringBuilder();
            foreach (char c in name ?? "")
            {
                if (sb.Length >= MaxNameLength) break;
                if (!char.IsControl(c) && !char.IsSurrogate(c) && c != '<' && c != '>') sb.Append(c);
            }
            string s = sb.ToString().Trim();
            return s.Length == 0 ? fallback : s;
        }
    }
}
