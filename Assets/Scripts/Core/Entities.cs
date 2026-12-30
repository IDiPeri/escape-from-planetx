using System;
using System.Collections.Generic;

namespace PlanetX.Core
{
    /// <summary>Where a battery or generator currently is.</summary>
    public enum HolderKind : byte { Ground, Astronaut, Rover, Ship, Generator, Vent }

    public abstract class Entity
    {
        public int Id;
        /// <summary>The player this belongs to, or 0 for things that belong to nobody.</summary>
        public int OwnerId;
        public Vec2 Pos;
        public virtual float Radius => 0.6f;
    }

    public abstract class Unit : Entity
    {
        /// <summary>Position at the start of the current tick; views blend from here to <see cref="Entity.Pos"/>.</summary>
        public Vec2 PrevPos;
        public float Heading, PrevHeading;
    }

    public sealed class Astronaut : Unit
    {
        public int PlayerId => OwnerId;
        /// <summary>Id of the rover being driven, or 0 when on foot.</summary>
        public int RoverId;
        public readonly LinkedList<Order> Orders = new LinkedList<Order>();

        public bool InRover => RoverId != 0;
        public Order Current => Orders.First?.Value;
    }

    public sealed class Rover : Unit
    {
        public float Health = 100f;
        public int DriverId;
        public bool Falling;
        public Vec2 FallFrom, FallTo;
        public float FallTime;

        public override float Radius => 1.6f;
        public bool Wrecked => Health <= 0f;
        public float Speed => Balance.RoverSpeed *
            (Balance.RoverMinSpeedFactor + (1 - Balance.RoverMinSpeedFactor) * Math.Clamp(Health / 60f, 0f, 1f));
    }

    public sealed class Ship : Entity
    {
        public float Hull = Balance.StartingHull;
        public float Heading;
        public Phase Phase = Phase.Playing;
        /// <summary>Seconds since <see cref="Phase"/> began.</summary>
        public float PhaseTime;
        public Vec2 HopFrom, HopTo;
        /// <summary>Failed launches so far.</summary>
        public int Hops;
        /// <summary>Seconds the player spent on the planet, set on escape.</summary>
        public float EscapeTime;
        /// <summary>The rover was close enough to be clamped on before take-off.</summary>
        public bool RoverAboard;
        public override float Radius => Balance.ShipRadius;
        public bool HullSound => Hull >= 99.9f;
    }

    /// <summary>What a ship is doing.</summary>
    public enum Phase : byte { Playing, Launching, Hopping, Won }

    /// <summary>One person's game: their ship, their materials and what they have seen.</summary>
    public sealed class Player
    {
        public int Id;
        public string Name;
        /// <summary>False while a LAN player is away. Their things stay where they are.</summary>
        public bool Connected = true;
        public int Iron, Copper;
        public Ship Ship;
        public readonly Exploration Explored = new Exploration();
        /// <summary>Vents and deposits already reported to this player.</summary>
        internal readonly HashSet<int> Reported = new HashSet<int>();
    }

    /// <summary>Something that can be carried, stored or left on the ground.</summary>
    public abstract class Item : Entity
    {
        public HolderKind Holder;
        public int HolderId;
        public bool HeldBy(HolderKind kind, int id) => Holder == kind && HolderId == id;
    }

    public sealed class Battery : Item
    {
        /// <summary>0 is dead, 1 is full.</summary>
        public float Charge;
        /// <summary>True while a generator pushed energy into it during the last tick.</summary>
        public bool Charging;
        public bool Full => Charge >= Balance.FullCharge;
        /// <summary>Lit segments on the 5-bar indicator. The fifth bar only lights when the battery is really full.</summary>
        public int Bars => Full ? 5 : Math.Clamp((int)(Charge * 5f), 0, 4);
    }

    public sealed class Generator : Item
    {
        public override float Radius => 1.2f;
        public bool Deployed => Holder == HolderKind.Vent;
        public int VentId => Deployed ? HolderId : 0;
    }

    public sealed class Vent : Entity
    {
        /// <summary>How many batteries this vent could fill when it opened (0.25 up to 3).</summary>
        public float Capacity;
        public float Steam;
        /// <summary>Seconds an uncapped vent takes to blow itself out.</summary>
        public float Lifetime;
        public override float Radius => 1.2f;
        public bool Active => Steam > 0f;
        /// <summary>Batteries per second. Bigger vents push harder.</summary>
        public float Output => Capacity >= 1.5f ? 1f / 45f : Capacity >= 0.5f ? 1f / 65f : 1f / 90f;
        public string SizeName => Capacity >= 2.5f ? "Huge" : Capacity >= 1.5f ? "Large" : Capacity >= 0.5f ? "Medium" : "Small";
    }

    public enum Ore : byte { Iron, Copper }

    public sealed class Deposit : Entity
    {
        public Ore Ore;
        public int Amount;
        public int InitialAmount;
        public override float Radius => 1f;
    }

    /// <summary>A small rock. The rover crushes it, and pays for it.</summary>
    public sealed class Rock : Entity
    {
        public float Scale = 1f;
    }

    /// <summary>One instruction in an astronaut's queue, plus its progress.</summary>
    public sealed class Order
    {
        public Command Command;
        public bool Started;
        public List<Vec2> Path;
        public int PathIndex;
        public float Work;
        public float Duration;
        public float Progress => Duration <= 0 ? 0 : Math.Clamp(Work / Duration, 0f, 1f);
    }

    public enum EventKind : byte { Info, Good, Warning, Discovery, Crash, Fall, Launch, Victory }

    /// <summary>Something worth telling the player. Views drain these each frame.</summary>
    public readonly struct GameEvent
    {
        public readonly EventKind Kind;
        public readonly string Text;
        public readonly Vec2 Pos;
        /// <summary>The player concerned, or 0 for everyone.</summary>
        public readonly int PlayerId;
        public GameEvent(EventKind kind, string text, Vec2 pos, int playerId) { Kind = kind; Text = text; Pos = pos; PlayerId = playerId; }
    }
}
