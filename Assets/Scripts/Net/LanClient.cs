using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using PlanetX.Core;

namespace PlanetX.Net
{
    public enum ClientState { Connecting, Playing, Ended }

    /// <summary>A game that runs on another PC. Holds a copy of its state and sends it this player's commands.</summary>
    public sealed class LanClient : IGameSession, IDisposable
    {
        private const int MaxHostMessage = 256 * 1024;
        private const double ConnectSeconds = 8.0;

        private readonly Socket _socket;
        private readonly Task _connecting;
        private readonly string _name;
        private readonly Guid _token;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private Link _link;
        private float _sinceSnapshot;

        public ClientState State { get; private set; } = ClientState.Connecting;
        /// <summary>Why the game ended, in words for the player.</summary>
        public string EndReason { get; private set; }

        /// <summary>Null until the host has let us in.</summary>
        public Simulation Sim { get; private set; }
        public int LocalPlayerId { get; private set; }
        public float StepSeconds => Balance.TickSeconds * LanHost.TicksPerSnapshot;
        public float Interpolation => Math.Clamp(_sinceSnapshot / StepSeconds, 0f, 1f);
        public Queue<GameEvent> Events { get; } = new Queue<GameEvent>();

        /// <param name="token">Identifies this player to the host, so that rejoining gives them their own ship back.</param>
        public LanClient(IPAddress address, int port, string name, Guid token)
        {
            _name = name;
            _token = token;
            _socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            _connecting = _socket.ConnectAsync(new IPEndPoint(address, port));
            // Cancelling makes the attempt fail later on; nobody needs to hear about that.
            _connecting.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        }

        public void Submit(Command command) => _link?.Send(MessageKind.Command, command.Write);

        public void Advance(float seconds)
        {
            _sinceSnapshot += seconds;
            if (State == ClientState.Ended) return;
            if (_link == null && !FinishConnecting()) return;

            _link.Poll(_clock.Elapsed.TotalSeconds);
            try
            {
                while (State != ClientState.Ended && _link.TryRead(out MessageKind kind, out BinaryReader body)) Handle(kind, body);
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is ArgumentException)
            {
                End("The host sent something this version does not understand.");
            }
            if (_link.Closed && State != ClientState.Ended) End("The connection to the host was lost.");
        }

        private bool FinishConnecting()
        {
            if (!_connecting.IsCompleted)
            {
                if (_clock.Elapsed.TotalSeconds > ConnectSeconds) End("The host does not answer. A firewall may be blocking the game on that PC.");
                return false;
            }
            if (_connecting.IsFaulted || _connecting.IsCanceled)
            {
                End("Could not connect. Is the game still open on the other PC?");
                return false;
            }

            _link = new Link(_socket, MaxHostMessage);
            _link.Send(MessageKind.Hello, w =>
            {
                w.Write(ServerBeacon.ProtocolVersion);
                w.Write(_token.ToByteArray());
                w.Write(ServerBeacon.CleanName(_name, "Pilot"));
            });
            return true;
        }

        private void Handle(MessageKind kind, BinaryReader body)
        {
            switch (kind)
            {
                case MessageKind.Refused:
                    End(body.ReadString());
                    break;
                case MessageKind.Welcome when Sim == null:
                    LocalPlayerId = body.ReadInt32();
                    Sim = new Simulation(body.ReadInt32());
                    break;
                case MessageKind.Snapshot when Sim != null:
                    Sim.ReadState(body, LocalPlayerId, Interpolation);
                    if (Sim.PlayerAstronaut(LocalPlayerId) == null || Sim.PlayerRover(LocalPlayerId) == null) throw new InvalidDataException("We are missing.");
                    _sinceSnapshot = 0;
                    State = ClientState.Playing;
                    break;
                case MessageKind.Event:
                    var eventKind = (EventKind)body.ReadByte();
                    string text = body.ReadString();
                    Events.Enqueue(new GameEvent(eventKind, text, new Vec2(body.ReadSingle(), body.ReadSingle()), body.ReadInt32()));
                    break;
                case MessageKind.Goodbye:
                    End("The host has closed the game.");
                    break;
            }
        }

        private void End(string reason)
        {
            State = ClientState.Ended;
            EndReason = reason;
            Close();
        }

        private void Close()
        {
            if (_link != null) _link.Dispose();
            else _socket.Dispose();
        }

        /// <summary>Leaves the game. The host keeps our things in case we come back.</summary>
        public void Dispose()
        {
            if (State != ClientState.Ended) _link?.Send(MessageKind.Goodbye);
            State = ClientState.Ended;
            Close();
        }
    }
}
