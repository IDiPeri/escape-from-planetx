using System;
using System.Collections.Generic;

namespace PlanetX.Core
{
    /// <summary>What the presentation layer talks to: a game on this PC, or a copy of one hosted on the LAN.</summary>
    public interface IGameSession
    {
        Simulation Sim { get; }
        int LocalPlayerId { get; }
        /// <summary>How far we are between the last two known states, 0-1, for smooth rendering.</summary>
        float Interpolation { get; }
        /// <summary>Game time between two known states, in seconds.</summary>
        float StepSeconds { get; }
        /// <summary>News for the local player. The view empties this.</summary>
        Queue<GameEvent> Events { get; }
        void Submit(Command command);
        void Advance(float seconds);
    }

    /// <summary>Runs the simulation here. A LAN host attaches to it to let others take part.</summary>
    public sealed class LocalSession : IGameSession
    {
        private const int MaxTicksPerFrame = 8;
        private readonly List<Command> _pending = new List<Command>();
        private float _accumulator;

        public Simulation Sim { get; }
        public int LocalPlayerId { get; }
        public float Interpolation => Math.Clamp(_accumulator / Balance.TickSeconds, 0f, 1f);
        public float StepSeconds => Balance.TickSeconds;
        public Queue<GameEvent> Events { get; } = new Queue<GameEvent>();
        /// <summary>Raised for every event of every player.</summary>
        public event Action<GameEvent> Emitted;

        public LocalSession(int seed, string playerName = "Pilot")
        {
            Sim = new Simulation(seed);
            LocalPlayerId = Sim.AddPlayer(playerName).PlayerId;
        }

        public void Submit(Command command) => SubmitFor(LocalPlayerId, command);

        /// <summary>Queues a command for the next tick. The caller vouches for the player, never the command itself.</summary>
        public void SubmitFor(int playerId, Command command)
        {
            command.PlayerId = playerId;
            _pending.Add(command);
        }

        public void Advance(float seconds)
        {
            _accumulator = Math.Min(_accumulator + seconds, Balance.TickSeconds * MaxTicksPerFrame);
            while (_accumulator >= Balance.TickSeconds)
            {
                _accumulator -= Balance.TickSeconds;
                foreach (Command c in _pending) Sim.Apply(c);
                _pending.Clear();
                Sim.Tick();
            }
            while (Sim.Events.Count > 0)
            {
                GameEvent e = Sim.Events.Dequeue();
                if (e.PlayerId == 0 || e.PlayerId == LocalPlayerId) Events.Enqueue(e);
                Emitted?.Invoke(e);
            }
        }
    }
}
