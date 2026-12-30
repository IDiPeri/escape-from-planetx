using System;
using System.IO;
using System.Net.Sockets;
using System.Text;

namespace PlanetX.Net
{
    // Values go over the wire: append new ones, never renumber.
    public enum MessageKind : byte
    {
        Hello = 1,    // client: who I am
        Command = 2,  // client: what I want to do
        Ping = 3,     // both: still here
        Welcome = 4,  // host: your player number and the planet
        Refused = 5,  // host: why you cannot join
        Snapshot = 6, // host: the state of the game
        Event = 7,    // host: news for this player
        Goodbye = 8   // both: leaving on purpose
    }

    /// <summary>
    /// One TCP connection carrying length-prefixed messages. It never blocks and uses no threads:
    /// call <see cref="Poll"/> regularly from the main thread.
    /// </summary>
    public sealed class Link : IDisposable
    {
        public const double PingSeconds = 1.0;
        /// <summary>Silence after which the other side counts as gone. Generous, because dragging a window stalls a game.</summary>
        public const double TimeoutSeconds = 15.0;
        private const int MaxPendingBytes = 1 << 20;

        private readonly Socket _socket;
        private readonly int _maxMessage;
        private byte[] _in = new byte[8192];
        private int _inCount;
        private byte[] _out = new byte[8192];
        private int _outCount;
        private bool _disposed;
        private double _lastHeard = double.NaN, _nextPing;

        public bool Closed { get; private set; }
        /// <summary>Earlier messages are still waiting to leave.</summary>
        public bool Busy => _outCount > 0;
        public double LastHeard => _lastHeard;

        /// <param name="maxMessage">Longest message to accept. Anything bigger closes the connection.</param>
        public Link(Socket connected, int maxMessage)
        {
            _socket = connected;
            _socket.Blocking = false;
            _socket.NoDelay = true;
            _maxMessage = maxMessage;
        }

        /// <summary>Queues a message. It leaves with the next <see cref="Poll"/>, <see cref="Flush"/> or <see cref="Dispose"/>.</summary>
        public void Send(MessageKind kind, Action<BinaryWriter> body = null)
        {
            if (Closed) return;
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream, Encoding.UTF8))
            {
                w.Write(0); // room for the length
                w.Write((byte)kind);
                body?.Invoke(w);
                w.Flush();
                int length = (int)stream.Length - 4;
                stream.Position = 0;
                w.Write(length);
                w.Flush();
                Reserve(ref _out, _outCount, (int)stream.Length);
                Buffer.BlockCopy(stream.GetBuffer(), 0, _out, _outCount, (int)stream.Length);
                _outCount += (int)stream.Length;
            }
            if (_outCount > MaxPendingBytes) Closed = true; // the other side stopped reading
        }

        /// <param name="now">Any steadily increasing clock, in seconds.</param>
        public void Poll(double now)
        {
            if (Closed) return;
            if (double.IsNaN(_lastHeard)) _lastHeard = now;
            // Read before writing: writing to a side that has just left fails, and would hide its goodbye.
            Receive(now);
            if (Closed) return;
            if (now >= _nextPing)
            {
                _nextPing = now + PingSeconds;
                Send(MessageKind.Ping);
            }
            Flush();
            if (now - _lastHeard > TimeoutSeconds) Closed = true;
        }

        /// <summary>Takes the next complete message, if there is one. Messages that arrived before a close still count.</summary>
        public bool TryRead(out MessageKind kind, out BinaryReader body)
        {
            kind = 0;
            body = null;
            if (_inCount < 4) return false;
            int length = BitConverter.ToInt32(_in, 0);
            if (length < 1 || length > _maxMessage)
            {
                Closed = true;
                _inCount = 0;
                return false;
            }
            if (_inCount < 4 + length) return false;
            kind = (MessageKind)_in[4];
            var copy = new byte[length - 1];
            Buffer.BlockCopy(_in, 5, copy, 0, copy.Length);
            _inCount -= 4 + length;
            Buffer.BlockCopy(_in, 4 + length, _in, 0, _inCount);
            body = new BinaryReader(new MemoryStream(copy), Encoding.UTF8);
            return true;
        }

        private void Receive(double now)
        {
            // Leave the rest for the next poll once a few full messages are waiting.
            while (!Closed && _inCount < _maxMessage * 4)
            {
                Reserve(ref _in, _inCount, 4096);
                int n = _socket.Receive(_in, _inCount, _in.Length - _inCount, SocketFlags.None, out SocketError error);
                if (error == SocketError.WouldBlock) return;
                if (error != SocketError.Success || n == 0) { Closed = true; return; }
                _inCount += n;
                _lastHeard = now;
            }
        }

        public void Flush()
        {
            int sent = 0;
            while (!Closed && sent < _outCount)
            {
                int n = _socket.Send(_out, sent, _outCount - sent, SocketFlags.None, out SocketError error);
                if (error == SocketError.WouldBlock) break;
                if (error != SocketError.Success) { Closed = true; break; }
                sent += n;
            }
            _outCount -= sent;
            if (sent > 0) Buffer.BlockCopy(_out, sent, _out, 0, _outCount);
        }

        private static void Reserve(ref byte[] buffer, int used, int extra)
        {
            if (used + extra > buffer.Length) Array.Resize(ref buffer, Math.Max(buffer.Length * 2, used + extra));
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Flush();
            Closed = true;
            try
            {
                // Closing with unread data resets the connection, and the other side may lose our last message.
                while (_socket.Available > 0 && _socket.Receive(_in) > 0) { }
                _socket.Shutdown(SocketShutdown.Send);
            }
            catch (SocketException) { /* It was already gone. */ }
            _socket.Dispose();
        }
    }
}
