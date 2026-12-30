using System;
using System.Collections.Generic;
using System.Linq;

namespace PlanetX.Core
{
    // How astronauts carry out commands: walk or drive into reach, work for a moment, then change the world.
    public sealed partial class Simulation
    {
        public void Apply(Command c)
        {
            Astronaut a = PlayerAstronaut(c.PlayerId);
            if (a == null || ShipOf(a).Phase != Phase.Playing) return;
            if (RoverOf(a)?.Falling == true) return;
            if (c.Kind == CommandKind.Stop) { a.Orders.Clear(); return; }
            // Coordinates may one day come from another machine.
            if (float.IsNaN(c.Point.X) || float.IsNaN(c.Point.Z)) return;
            c.Point = WorldMap.Clamp(c.Point);
            if (!c.Queue) a.Orders.Clear();
            if (a.Orders.Count < 32) a.Orders.AddLast(new Order { Command = c });
        }

        /// <summary>
        /// Whether a command makes sense right now, ignoring distance. The UI uses it to grey out buttons and the
        /// simulation uses it as the final word, so the two can never disagree.
        /// </summary>
        public bool CanDo(Astronaut a, Command c, out string reason)
        {
            reason = Check(a, c);
            return reason == null;
        }

        private string Check(Astronaut a, Command c)
        {
            Player me = Find(a);
            Ship ship = me.Ship;
            Rover rover = RoverOf(a);
            HolderKind actor = a.InRover ? HolderKind.Rover : HolderKind.Astronaut;
            int actorId = a.InRover ? a.RoverId : a.Id;
            bool batteryRoom = HasRoom<Battery>(actor, actorId);
            bool generatorRoom = HasRoom<Generator>(actor, actorId);
            string full = a.InRover ? "The rover is full." : "Your hands are full.";

            // Ships, rovers, batteries and generators are personal. Vents and ore are for whoever gets there first.
            Entity thing = c.TargetId != 0 ? Find(c.TargetId) : null;
            if (thing != null && thing.OwnerId != 0 && thing.OwnerId != a.OwnerId) return $"This belongs to {NameOf(thing.OwnerId)}.";

            switch (c.Kind)
            {
                case CommandKind.Move:
                case CommandKind.MoveDirect:
                    return rover != null && rover.Wrecked ? "The rover is wrecked. Repair it first." : null;

                case CommandKind.Board:
                {
                    var target = Find<Rover>(c.TargetId);
                    if (target == null) return "No rover there.";
                    if (a.InRover) return "You are already driving.";
                    return target.DriverId != 0 ? "Someone is already driving it." : null;
                }

                case CommandKind.Exit:
                    return a.InRover ? null : "You are on foot.";

                case CommandKind.Mine:
                {
                    var d = Find<Deposit>(c.TargetId);
                    return d == null || d.Amount <= 0 ? "This deposit is mined out." : null;
                }

                case CommandKind.PlaceGenerator:
                {
                    var v = Find<Vent>(c.TargetId);
                    if (v == null || !v.Active) return "This vent has no steam left.";
                    if (GeneratorOn(v) != null) return "This vent already has a generator.";
                    return GeneratorsIn(actor, actorId).Any() ? null : "You are not carrying a generator.";
                }

                case CommandKind.PickUpGenerator:
                {
                    var g = Find<Generator>(c.TargetId);
                    if (g == null || !g.Deployed && g.Holder != HolderKind.Ground) return "No generator there.";
                    if (BatteriesIn(HolderKind.Generator, g.Id).Any()) return "Disconnect its batteries first.";
                    return generatorRoom ? null : full;
                }

                case CommandKind.AttachBattery:
                {
                    var g = Find<Generator>(c.TargetId);
                    if (g == null || !g.Deployed) return "The generator must be on a vent.";
                    if (!Find<Vent>(g.VentId).Active) return "This vent has no steam left.";
                    if (BatteriesIn(HolderKind.Generator, g.Id).Count() >= Balance.GeneratorSlots) return "All sockets are in use.";
                    return Pick(actor, actorId, c.ItemId, true, b => !b.Full) != null ? null : "You carry no battery that needs charging.";
                }

                case CommandKind.DetachBattery:
                {
                    var g = Find<Generator>(c.TargetId);
                    if (g == null || Pick(HolderKind.Generator, g.Id, c.ItemId, true) == null) return "No battery connected.";
                    return batteryRoom ? null : full;
                }

                case CommandKind.PickUpBattery:
                {
                    var b = Find<Battery>(c.TargetId);
                    if (b == null || b.Holder != HolderKind.Ground) return "No battery there.";
                    return batteryRoom ? null : full;
                }

                case CommandKind.DropBattery:
                    return Pick(actor, actorId, c.ItemId, false) != null ? null : "You carry no battery.";

                case CommandKind.DropGenerator:
                    return GeneratorsIn(actor, actorId).Any() ? null : "You carry no generator.";

                case CommandKind.StowBattery:
                case CommandKind.StowGenerator:
                case CommandKind.UnstowBattery:
                case CommandKind.UnstowGenerator:
                    return CheckTransfer(a, c);

                case CommandKind.TakeBattery:
                    if (Pick(HolderKind.Ship, ship.Id, c.ItemId, false) == null) return c.ItemId != 0 ? "That battery is no longer there." : "The battery bay is empty.";
                    return batteryRoom ? null : full;

                case CommandKind.InstallBattery:
                    return Pick(actor, actorId, c.ItemId, true) != null ? null : "You carry no battery.";

                case CommandKind.RepairRover:
                {
                    var r = Find<Rover>(c.TargetId);
                    if (r == null) return "No rover there.";
                    if (r.Health >= 100f) return "The rover is in perfect shape.";
                    return Afford(me, Balance.RoverRepairIron, Balance.RoverRepairCopper);
                }

                case CommandKind.RepairShip:
                    return ship.HullSound ? "The hull is sound." : Afford(me, Balance.ShipRepairIron, Balance.ShipRepairCopper);

                case CommandKind.CraftGenerator:
                    return Afford(me, Balance.GeneratorIron, Balance.GeneratorCopper);

                case CommandKind.Launch:
                    return ShipReady(me) || c.Confirmed ? null : "The ship is not ready to leave the planet.";

                default:
                    return "Unknown order.";
            }
        }

        private string CheckTransfer(Astronaut a, Command c)
        {
            var r = Find<Rover>(c.TargetId);
            if (r == null) return "No rover there.";
            if (a.InRover) return "Get out of the rover first.";
            switch (c.Kind)
            {
                case CommandKind.StowBattery:
                    if (!BatteriesIn(HolderKind.Astronaut, a.Id).Any()) return "You carry no battery.";
                    return HasRoom<Battery>(HolderKind.Rover, r.Id) ? null : "The rover is full.";
                case CommandKind.StowGenerator:
                    if (!GeneratorsIn(HolderKind.Astronaut, a.Id).Any()) return "You carry no generator.";
                    return HasRoom<Generator>(HolderKind.Rover, r.Id) ? null : "The rover is full.";
                case CommandKind.UnstowBattery:
                    if (Pick(HolderKind.Rover, r.Id, c.ItemId, true) == null) return "The rover carries no battery.";
                    return HasRoom<Battery>(HolderKind.Astronaut, a.Id) ? null : "Your hands are full.";
                default:
                    if (!GeneratorsIn(HolderKind.Rover, r.Id).Any()) return "The rover carries no generator.";
                    return HasRoom<Generator>(HolderKind.Astronaut, a.Id) ? null : "Your hands are full.";
            }
        }

        private static string Afford(Player p, int iron, int copper) =>
            p.Iron >= iron && p.Copper >= copper ? null : $"Needs {iron} iron and {copper} copper.";

        private bool HasRoom<T>(HolderKind kind, int id) where T : Item
        {
            int count = typeof(T) == typeof(Battery) ? BatteriesIn(kind, id).Count() : GeneratorsIn(kind, id).Count();
            return count < (kind == HolderKind.Rover ? Balance.RoverCapacity : Balance.FootCapacity);
        }

        /// <summary>The battery asked for, or else the most (or least) charged one in that place.</summary>
        private Battery Pick(HolderKind kind, int holder, int itemId, bool mostCharged, Func<Battery, bool> filter = null)
        {
            IEnumerable<Battery> candidates = BatteriesIn(kind, holder);
            if (filter != null) candidates = candidates.Where(filter);
            if (itemId != 0) return candidates.FirstOrDefault(b => b.Id == itemId);
            return mostCharged ? candidates.OrderByDescending(b => b.Charge).FirstOrDefault() : candidates.OrderBy(b => b.Charge).FirstOrDefault();
        }

        // ---- Carrying out orders -------------------------------------------------------------------------

        private void TickAstronaut(Astronaut a, float dt)
        {
            Rover rover = RoverOf(a);
            if (rover != null && rover.Falling)
            {
                TickFall(a, rover, dt);
                return;
            }

            Order order = a.Current;
            if (order == null) return;
            if (!order.Started)
            {
                if (!CanDo(a, order.Command, out string reason)) { Fail(a, order, reason); return; }
                order.Started = true;
                order.Duration = WorkSeconds(order.Command.Kind);
            }

            switch (order.Command.Kind)
            {
                case CommandKind.Move:
                case CommandKind.MoveDirect when rover == null:
                    if (Travel(a, order, order.Command.Point, dt)) Finish(a, order);
                    return;
                case CommandKind.MoveDirect:
                    DriveStraight(a, rover, order, dt);
                    return;
            }

            Entity target = TargetOf(a, order.Command);
            if (target != null && !InReach(a, target))
            {
                if (order.Work > 0) { order.Work = 0; order.Path = null; }
                if (!Travel(a, order, target.Pos, dt) || a.Current != order) return;
                if (InReach(a, target)) return;
                if (a.InRover && order.Command.Kind == CommandKind.Mine) { LeaveRover(a); order.Path = null; return; }
                Fail(a, order, a.InRover ? "The rover can't get close enough. Try on foot." : "Can't get there.");
                return;
            }

            // A pickaxe is no use from the driver's seat.
            if (order.Command.Kind == CommandKind.Mine && a.InRover) { LeaveRover(a); order.Path = null; return; }

            if (target != null && !a.InRover && Vec2.Distance(target.Pos, a.Pos) > 0.1f)
                a.Heading = Turn(a.Heading, (target.Pos - a.Pos).ToHeading(), dt);

            order.Work += dt;
            if (order.Work < order.Duration) return;
            if (!CanDo(a, order.Command, out string problem)) { Fail(a, order, problem); return; }
            if (Execute(a, order.Command)) order.Work = 0; // keep going: more ore, more repairs
            else Finish(a, order);
        }

        private static float WorkSeconds(CommandKind kind)
        {
            switch (kind)
            {
                case CommandKind.Mine: return Balance.MineSeconds;
                case CommandKind.PlaceGenerator:
                case CommandKind.PickUpGenerator: return 1.5f;
                case CommandKind.RepairRover:
                case CommandKind.RepairShip: return 2f;
                case CommandKind.CraftGenerator: return 4f;
                case CommandKind.AttachBattery:
                case CommandKind.DetachBattery:
                case CommandKind.TakeBattery:
                case CommandKind.InstallBattery: return 0.7f;
                default: return 0.3f;
            }
        }

        private Entity TargetOf(Astronaut a, Command c)
        {
            switch (c.Kind)
            {
                case CommandKind.Exit:
                case CommandKind.DropBattery:
                case CommandKind.DropGenerator:
                case CommandKind.CraftGenerator:
                    return null;
                case CommandKind.TakeBattery:
                case CommandKind.InstallBattery:
                case CommandKind.RepairShip:
                case CommandKind.Launch:
                    return ShipOf(a);
                default:
                    return Find(c.TargetId);
            }
        }

        private static bool InReach(Astronaut a, Entity target)
        {
            if (a.RoverId == target.Id) return true;
            return Vec2.Distance(a.Pos, target.Pos) <= target.Radius + (a.InRover ? Balance.RoverReach : Balance.FootReach);
        }

        /// <summary>Performs the finished work. Returns true if the same order should carry on.</summary>
        private bool Execute(Astronaut a, Command c)
        {
            HolderKind actor = a.InRover ? HolderKind.Rover : HolderKind.Astronaut;
            int actorId = a.InRover ? a.RoverId : a.Id;
            Player me = Find(a);
            Ship ship = me.Ship;
            switch (c.Kind)
            {
                case CommandKind.Board:
                    EnterRover(a, Find<Rover>(c.TargetId));
                    return false;
                case CommandKind.Exit:
                    LeaveRover(a);
                    return false;
                case CommandKind.Mine:
                {
                    var d = Find<Deposit>(c.TargetId);
                    d.Amount--;
                    if (d.Ore == Ore.Iron) me.Iron++; else me.Copper++;
                    if (d.Amount > 0) return true;
                    Emit(EventKind.Info, $"{d.Ore} deposit mined out.", d.Pos, a.PlayerId);
                    return false;
                }
                case CommandKind.PlaceGenerator:
                {
                    Generator g = GeneratorsIn(actor, actorId).First();
                    var v = Find<Vent>(c.TargetId);
                    Put(g, HolderKind.Vent, v.Id, v.Pos);
                    Emit(EventKind.Good, "Generator running.", v.Pos, a.PlayerId);
                    return false;
                }
                case CommandKind.PickUpGenerator:
                    Put(Find<Generator>(c.TargetId), actor, actorId, a.Pos);
                    return false;
                case CommandKind.AttachBattery:
                {
                    var g = Find<Generator>(c.TargetId);
                    Put(Pick(actor, actorId, c.ItemId, true, b => !b.Full), HolderKind.Generator, g.Id, g.Pos);
                    return false;
                }
                case CommandKind.DetachBattery:
                    Put(Pick(HolderKind.Generator, c.TargetId, c.ItemId, true), actor, actorId, a.Pos);
                    return false;
                case CommandKind.PickUpBattery:
                    Put(Find<Battery>(c.TargetId), actor, actorId, a.Pos);
                    return false;
                case CommandKind.DropBattery:
                    Put(Pick(actor, actorId, c.ItemId, false), HolderKind.Ground, 0, DropSpot(a));
                    return false;
                case CommandKind.DropGenerator:
                    Put(GeneratorsIn(actor, actorId).First(), HolderKind.Ground, 0, DropSpot(a));
                    return false;
                case CommandKind.StowBattery:
                    Put(BatteriesIn(HolderKind.Astronaut, a.Id).First(), HolderKind.Rover, c.TargetId, a.Pos);
                    return false;
                case CommandKind.StowGenerator:
                    Put(GeneratorsIn(HolderKind.Astronaut, a.Id).First(), HolderKind.Rover, c.TargetId, a.Pos);
                    return false;
                case CommandKind.UnstowBattery:
                    Put(Pick(HolderKind.Rover, c.TargetId, c.ItemId, true), HolderKind.Astronaut, a.Id, a.Pos);
                    return false;
                case CommandKind.UnstowGenerator:
                    Put(GeneratorsIn(HolderKind.Rover, c.TargetId).First(), HolderKind.Astronaut, a.Id, a.Pos);
                    return false;
                case CommandKind.TakeBattery:
                    Put(Pick(HolderKind.Ship, ship.Id, c.ItemId, false), actor, actorId, a.Pos);
                    return false;
                case CommandKind.InstallBattery:
                    Put(Pick(actor, actorId, c.ItemId, true), HolderKind.Ship, ship.Id, ship.Pos);
                    if (ShipReady(me)) Emit(EventKind.Good, "The ship is ready to launch!", ship.Pos, me.Id);
                    return false;
                case CommandKind.RepairRover:
                {
                    var r = Find<Rover>(c.TargetId);
                    me.Iron -= Balance.RoverRepairIron;
                    me.Copper -= Balance.RoverRepairCopper;
                    r.Health = Math.Min(100f, r.Health + Balance.RoverRepairAmount);
                    if (r.Health >= 100f) Emit(EventKind.Good, "Rover repaired.", r.Pos, a.PlayerId);
                    return CanDo(a, c, out _);
                }
                case CommandKind.RepairShip:
                    me.Iron -= Balance.ShipRepairIron;
                    me.Copper -= Balance.ShipRepairCopper;
                    ship.Hull = Math.Min(100f, ship.Hull + Balance.ShipRepairAmount);
                    if (ship.HullSound) Emit(EventKind.Good, ShipReady(me) ? "The ship is ready to launch!" : "The hull is sound again.", ship.Pos, me.Id);
                    return CanDo(a, c, out _);
                case CommandKind.CraftGenerator:
                {
                    me.Iron -= Balance.GeneratorIron;
                    me.Copper -= Balance.GeneratorCopper;
                    var g = Register(new Generator { OwnerId = me.Id });
                    Generators.Add(g);
                    if (HasRoom<Generator>(actor, actorId)) Put(g, actor, actorId, a.Pos);
                    else Put(g, HolderKind.Ground, 0, DropSpot(a));
                    Emit(EventKind.Good, g.Holder == HolderKind.Ground ? "Generator built and set down beside you." : "Generator built.", a.Pos, a.PlayerId);
                    return false;
                }
                case CommandKind.Launch:
                    BeginLaunch(a, me);
                    return false;
                default:
                    return false;
            }
        }

        private static void Put(Item item, HolderKind kind, int id, Vec2 pos)
        {
            item.Holder = kind;
            item.HolderId = id;
            item.Pos = pos;
        }

        private Vec2 DropSpot(Astronaut a) => OpenSpotNear(a.Pos, a.InRover ? 2.6f : 1.4f, false);

        private void EnterRover(Astronaut a, Rover r)
        {
            // Load whatever is in hand, as far as it fits.
            foreach (Battery b in BatteriesIn(HolderKind.Astronaut, a.Id).ToList())
                if (HasRoom<Battery>(HolderKind.Rover, r.Id)) Put(b, HolderKind.Rover, r.Id, r.Pos);
            foreach (Generator g in GeneratorsIn(HolderKind.Astronaut, a.Id).ToList())
                if (HasRoom<Generator>(HolderKind.Rover, r.Id)) Put(g, HolderKind.Rover, r.Id, r.Pos);
            a.RoverId = r.Id;
            r.DriverId = a.Id;
            a.Pos = a.PrevPos = r.Pos;
            if (r.Wrecked) Emit(EventKind.Warning, "The rover is wrecked. Repair it before driving.", r.Pos, a.PlayerId);
        }

        private void LeaveRover(Astronaut a)
        {
            Rover r = RoverOf(a);
            if (r == null) return;
            r.DriverId = 0;
            a.RoverId = 0;
            a.Pos = a.PrevPos = OpenSpotNear(r.Pos, 2.4f, false);
        }

        private static void Finish(Astronaut a, Order order) => a.Orders.Remove(order);

        private void Fail(Astronaut a, Order order, string reason)
        {
            // The rest of the queue assumed this step would work.
            a.Orders.Clear();
            Emit(EventKind.Warning, reason, a.Pos, a.PlayerId);
        }

        // ---- Movement ------------------------------------------------------------------------------------

        /// <summary>Moves along the order's path. Returns true at the end of the path.</summary>
        private bool Travel(Astronaut a, Order order, Vec2 goal, float dt)
        {
            Rover rover = RoverOf(a);
            if (rover != null && rover.Wrecked) { Fail(a, order, "The rover is wrecked. Repair it first."); return false; }
            if (order.Path == null)
            {
                order.Path = _paths.Find(a.Pos, goal, rover != null, out _);
                order.PathIndex = 0;
            }

            float budget = (rover != null ? rover.Speed : Balance.WalkSpeed) * dt;
            Vec2 pos = a.Pos;
            while (budget > 0 && order.PathIndex < order.Path.Count)
            {
                Vec2 delta = order.Path[order.PathIndex] - pos;
                float distance = delta.Length;
                if (distance > 1e-3f) Face(a, rover, delta.ToHeading(), dt);
                if (distance <= budget)
                {
                    pos = order.Path[order.PathIndex++];
                    budget -= distance;
                }
                else
                {
                    pos += delta * (budget / distance);
                    budget = 0;
                }
            }
            Place(a, rover, pos);
            return order.PathIndex >= order.Path.Count;
        }

        private void DriveStraight(Astronaut a, Rover rover, Order order, float dt)
        {
            Vec2 delta = order.Command.Point - a.Pos;
            float distance = delta.Length, step = rover.Speed * dt;
            if (distance <= step) { Finish(a, order); return; }
            Vec2 direction = delta * (1f / distance);
            Face(a, rover, direction.ToHeading(), dt);
            Vec2 next = a.Pos + direction * step;
            if (Map.IsPassable(next, true)) { Place(a, rover, next); return; }
            if (!TryFall(rover, direction)) { Fail(a, order, "The rover can't drive over that."); return; }
            a.Orders.Clear();
            Emit(EventKind.Fall, "The rover is going over the edge!", rover.Pos, a.PlayerId);
        }

        private bool TryFall(Rover rover, Vec2 direction)
        {
            bool cliff = false;
            for (float d = 0.5f; d <= 18f; d += 0.5f)
            {
                Vec2 p = rover.Pos + direction * d;
                if (!Map.IsPassable(p, true))
                {
                    cliff |= Map.Cells[WorldMap.CellIndex(p)] == Ground.Cliff;
                    continue;
                }
                if (d < 1f) continue; // still on the ledge
                float drop = Map.HeightAt(rover.Pos) - Map.HeightAt(p);
                // Never let the rover drop into a pocket it could not drive out of.
                if (!cliff || drop < Balance.FallMinDrop || !Map.InMainRegion(p, true)) return false;
                rover.Falling = true;
                rover.FallTime = 0;
                rover.FallFrom = rover.Pos;
                rover.FallTo = p;
                return true;
            }
            return false;
        }

        private void TickFall(Astronaut a, Rover rover, float dt)
        {
            rover.FallTime += dt;
            float t = Math.Min(1f, rover.FallTime / Balance.FallSeconds);
            rover.Pos = a.Pos = Vec2.Lerp(rover.FallFrom, rover.FallTo, t);
            if (t < 1f) return;
            rover.Falling = false;
            float drop = Map.HeightAt(rover.FallFrom) - Map.HeightAt(rover.FallTo);
            Damage(a, rover, Balance.FallBaseDamage + Balance.FallDamagePerMetre * drop, "The rover fell down a cliff");
        }

        private void Damage(Astronaut a, Rover rover, float amount, string cause)
        {
            rover.Health = Math.Max(0f, rover.Health - amount);
            Emit(EventKind.Crash, $"{cause}: {amount:0}% damage.", rover.Pos, a.PlayerId);
            if (!rover.Wrecked) return;
            a.Orders.Clear();
            Emit(EventKind.Warning, "The rover is wrecked. Repair it with iron and copper.", rover.Pos, a.PlayerId);
        }

        private void Place(Astronaut a, Rover rover, Vec2 pos)
        {
            a.Pos = pos;
            if (rover == null) return;
            rover.Pos = pos;
            for (int i = Rocks.Count - 1; i >= 0; i--)
            {
                Rock rock = Rocks[i];
                if (Vec2.Distance(rock.Pos, pos) > Balance.RockHitRadius) continue;
                Remove(rock);
                Damage(a, rover, Balance.RockDamage, "The rover hit a rock");
                if (rover.Wrecked) return;
            }
        }

        private static void Face(Astronaut a, Rover rover, float heading, float dt)
        {
            a.Heading = Turn(a.Heading, heading, dt);
            if (rover != null) rover.Heading = Turn(rover.Heading, heading, dt);
        }

        private static float Turn(float from, float to, float dt)
        {
            float delta = ((to - from) % 360f + 540f) % 360f - 180f;
            float step = 420f * dt;
            return from + Math.Clamp(delta, -step, step);
        }
    }
}
