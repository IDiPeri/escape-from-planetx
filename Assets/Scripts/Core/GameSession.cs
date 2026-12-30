using System;
using System.Collections.Generic;

namespace PlanetX.Core
{
    /// <summary>
    /// What the presentation layer talks to. Today the only implementation runs the simulation in-process. A LAN host
    /// would wrap the same simulation and also accept remote commands; a LAN client would send commands to that host.
    /// </summary>
    public interface IGameSession
    {
        Simulation Sim { get; }
        int LocalPlayerId { get; }
        /// <summary>How far we are between the last two ticks, 0-1, for smooth rendering.</summary>
        float Interpolation { get; }
        void Submit(Command command);
        void Advance(float seconds);
    }

    public sealed class LocalSession : IGameSession
    {
        private const int MaxTicksPerFrame = 8;
        private readonly List<Command> _pending = new List<Command>();
        private float _accumulator;

        public Simulation Sim { get; }
        public int LocalPlayerId { get; }
        public float Interpolation => Math.Clamp(_accumulator / Balance.TickSeconds, 0f, 1f);

        public LocalSession(int seed)
        {
            Sim = new Simulation(seed);
            LocalPlayerId = Sim.AddPlayer("Pilot").PlayerId;
        }

        public void Submit(Command command)
        {
            command.PlayerId = LocalPlayerId;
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
        }
    }
}
