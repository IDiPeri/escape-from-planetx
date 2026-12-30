using System.IO;

namespace PlanetX.Core
{
    // Values go over the wire: append new ones, never renumber.
    public enum CommandKind : byte
    {
        Stop = 0,
        Move = 1,
        /// <summary>Drive in a straight line and ignore the planned route. This is how a rover goes over a cliff.</summary>
        MoveDirect = 2,
        Board = 3,
        Exit = 4,
        Mine = 5,
        PlaceGenerator = 6,
        PickUpGenerator = 7,
        AttachBattery = 8,
        DetachBattery = 9,
        PickUpBattery = 10,
        DropBattery = 11,
        DropGenerator = 12,
        StowBattery = 13,
        StowGenerator = 14,
        UnstowBattery = 15,
        UnstowGenerator = 16,
        TakeBattery = 17,
        InstallBattery = 18,
        RepairRover = 19,
        RepairShip = 20,
        CraftGenerator = 21,
        Launch = 22
    }

    /// <summary>
    /// The only way a player changes the world. Commands are small, plain and serialisable, so a LAN client can
    /// later send exactly what the local player submits today.
    /// </summary>
    public struct Command
    {
        public CommandKind Kind;
        public int PlayerId;
        /// <summary>Entity acted on, or 0.</summary>
        public int TargetId;
        /// <summary>A specific battery, or 0 to let the simulation choose the sensible one.</summary>
        public int ItemId;
        public Vec2 Point;
        /// <summary>Add to the end of the queue instead of replacing it.</summary>
        public bool Queue;
        /// <summary>The player has seen and accepted the warning (premature launch).</summary>
        public bool Confirmed;

        public void Write(BinaryWriter w)
        {
            w.Write((byte)Kind);
            w.Write(PlayerId);
            w.Write(TargetId);
            w.Write(ItemId);
            w.Write(Point.X);
            w.Write(Point.Z);
            w.Write((byte)((Queue ? 1 : 0) | (Confirmed ? 2 : 0)));
        }

        public static Command Read(BinaryReader r)
        {
            var c = new Command
            {
                Kind = (CommandKind)r.ReadByte(),
                PlayerId = r.ReadInt32(),
                TargetId = r.ReadInt32(),
                ItemId = r.ReadInt32(),
                Point = new Vec2(r.ReadSingle(), r.ReadSingle())
            };
            byte flags = r.ReadByte();
            c.Queue = (flags & 1) != 0;
            c.Confirmed = (flags & 2) != 0;
            return c;
        }
    }
}
