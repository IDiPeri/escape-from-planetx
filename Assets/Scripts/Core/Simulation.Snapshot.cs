using System;
using System.Collections.Generic;
using System.IO;

namespace PlanetX.Core
{
    // Copies the whole state from a LAN host to its clients. The map is not included: it follows from the seed.
    public sealed partial class Simulation
    {
        private const int MaxListLength = 4096;
        /// <summary>A unit that moved further than this between two snapshots was relocated, not driven.</summary>
        private const float TeleportDistance = 6f;

        /// <param name="playerId">Whose exploration to include when <paramref name="withExploration"/> is set.</param>
        public void WriteState(BinaryWriter w, int playerId, bool withExploration)
        {
            w.Write(TickCount);
            w.Write(Players.Count);
            foreach (Player p in Players)
            {
                w.Write(p.Id);
                w.Write(p.Name);
                w.Write(p.Connected);
                w.Write(p.Iron);
                w.Write(p.Copper);
            }

            WriteList(w, Ships, s =>
            {
                w.Write(s.Hull);
                w.Write(s.Heading);
                w.Write((byte)s.Phase);
                w.Write(s.PhaseTime);
                Write(w, s.HopFrom);
                Write(w, s.HopTo);
                w.Write(s.Hops);
                w.Write(s.EscapeTime);
                w.Write(s.RoverAboard);
            });
            WriteList(w, Astronauts, a =>
            {
                w.Write(a.Heading);
                w.Write(a.RoverId);
                w.Write(a.Orders.Count);
                foreach (Order o in a.Orders)
                {
                    o.Command.Write(w);
                    w.Write(o.Work);
                    w.Write(o.Duration);
                }
            });
            WriteList(w, Rovers, r =>
            {
                w.Write(r.Heading);
                w.Write(r.Health);
                w.Write(r.DriverId);
                w.Write(r.Falling);
                Write(w, r.FallFrom);
                Write(w, r.FallTo);
                w.Write(r.FallTime);
            });
            WriteList(w, Batteries, b =>
            {
                WriteHolder(w, b);
                w.Write(b.Charge);
                w.Write(b.Charging);
            });
            WriteList(w, Generators, g => WriteHolder(w, g));
            WriteList(w, Vents, v =>
            {
                w.Write(v.Capacity);
                w.Write(v.Steam);
                w.Write(v.Lifetime);
            });
            WriteList(w, Deposits, d =>
            {
                w.Write((byte)d.Ore);
                w.Write(d.Amount);
                w.Write(d.InitialAmount);
            });
            WriteList(w, Rocks, r => w.Write(r.Scale));

            Player viewer = withExploration ? FindPlayer(playerId) : null;
            w.Write(viewer != null);
            if (viewer != null) w.Write(viewer.Explored.Pack());
        }

        /// <summary>
        /// Replaces this copy's state. Entities that still exist keep their objects, so views can hold on to them.
        /// Throws on malformed data.
        /// </summary>
        /// <param name="shown">How far units had been drawn towards their last known position, 0-1. They continue from there.</param>
        public void ReadState(BinaryReader r, int playerId, float shown)
        {
            TickCount = r.ReadInt32();
            int count = ReadCount(r);
            var players = new List<Player>();
            for (int i = 0; i < count; i++)
            {
                int id = r.ReadInt32();
                Player p = FindPlayer(id) ?? new Player { Id = id };
                p.Name = r.ReadString();
                p.Connected = r.ReadBoolean();
                p.Iron = r.ReadInt32();
                p.Copper = r.ReadInt32();
                players.Add(p);
            }
            Players.Clear();
            Players.AddRange(players);

            ReadList(r, Ships, s =>
            {
                s.Hull = r.ReadSingle();
                s.Heading = r.ReadSingle();
                s.Phase = (Phase)r.ReadByte();
                s.PhaseTime = r.ReadSingle();
                s.HopFrom = ReadVec(r);
                s.HopTo = ReadVec(r);
                s.Hops = r.ReadInt32();
                s.EscapeTime = r.ReadSingle();
                s.RoverAboard = r.ReadBoolean();
            });
            foreach (Player p in Players)
                p.Ship = Ships.Find(s => s.OwnerId == p.Id) ?? throw new InvalidDataException("Player without a ship.");
            Map.SetShipFootprints(Ships);

            ReadList(r, Astronauts, a =>
            {
                MoveUnit(a, r.ReadSingle(), shown);
                a.RoverId = r.ReadInt32();
                a.Orders.Clear();
                int orders = ReadCount(r);
                for (int i = 0; i < orders; i++)
                    a.Orders.AddLast(new Order { Command = Command.Read(r), Started = true, Work = r.ReadSingle(), Duration = r.ReadSingle() });
            });
            ReadList(r, Rovers, v =>
            {
                MoveUnit(v, r.ReadSingle(), shown);
                v.Health = r.ReadSingle();
                v.DriverId = r.ReadInt32();
                v.Falling = r.ReadBoolean();
                v.FallFrom = ReadVec(r);
                v.FallTo = ReadVec(r);
                v.FallTime = r.ReadSingle();
            });
            ReadList(r, Batteries, b =>
            {
                ReadHolder(r, b);
                b.Charge = r.ReadSingle();
                b.Charging = r.ReadBoolean();
            });
            ReadList(r, Generators, g => ReadHolder(r, g));
            ReadList(r, Vents, v =>
            {
                v.Capacity = r.ReadSingle();
                v.Steam = r.ReadSingle();
                v.Lifetime = r.ReadSingle();
            });
            ReadList(r, Deposits, d =>
            {
                d.Ore = (Ore)r.ReadByte();
                d.Amount = r.ReadInt32();
                d.InitialAmount = r.ReadInt32();
            });
            ReadList(r, Rocks, k => k.Scale = r.ReadSingle());

            if (r.ReadBoolean()) FindPlayer(playerId)?.Explored.Unpack(r.ReadBytes(Exploration.PackedSize));
        }

        private Vec2 _previousPos; // where the entity being read was before this snapshot
        private bool _isNew;

        private static void WriteList<T>(BinaryWriter w, List<T> list, Action<T> writeRest) where T : Entity
        {
            w.Write(list.Count);
            foreach (T e in list)
            {
                w.Write(e.Id);
                w.Write(e.OwnerId);
                Write(w, e.Pos);
                writeRest(e);
            }
        }

        private void ReadList<T>(BinaryReader r, List<T> list, Action<T> readRest) where T : Entity, new()
        {
            int count = ReadCount(r);
            var next = new List<T>(count);
            var ids = new HashSet<int>();
            for (int i = 0; i < count; i++)
            {
                int id = r.ReadInt32();
                if (!ids.Add(id)) throw new InvalidDataException("Duplicate id.");
                var e = Find(id) as T;
                _isNew = e == null;
                if (_isNew)
                {
                    e = new T { Id = id };
                    _byId[id] = e;
                }
                e.OwnerId = r.ReadInt32();
                _previousPos = e.Pos;
                e.Pos = ReadVec(r);
                readRest(e);
                next.Add(e);
            }
            foreach (T old in list)
                if (!ids.Contains(old.Id)) _byId.Remove(old.Id);
            list.Clear();
            list.AddRange(next);
        }

        private void MoveUnit(Unit u, float heading, float shown)
        {
            bool jump = _isNew || Vec2.Distance(_previousPos, u.Pos) > TeleportDistance;
            u.PrevPos = jump ? u.Pos : Vec2.Lerp(u.PrevPos, _previousPos, shown);
            u.PrevHeading = jump ? heading : u.PrevHeading + (u.Heading - u.PrevHeading) * shown;
            u.Heading = heading;
        }

        private static void WriteHolder(BinaryWriter w, Item i)
        {
            w.Write((byte)i.Holder);
            w.Write(i.HolderId);
        }

        private static void ReadHolder(BinaryReader r, Item i)
        {
            i.Holder = (HolderKind)r.ReadByte();
            i.HolderId = r.ReadInt32();
        }

        private static int ReadCount(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > MaxListLength) throw new InvalidDataException("Bad list length.");
            return n;
        }

        private static void Write(BinaryWriter w, Vec2 v)
        {
            w.Write(v.X);
            w.Write(v.Z);
        }

        private static Vec2 ReadVec(BinaryReader r) => new Vec2(r.ReadSingle(), r.ReadSingle());
    }
}
