using System;
using System.Collections.Generic;
using System.Linq;

namespace PlanetX.Core
{
    public enum Phase : byte { Playing, Launching, Hopping, Won }

    /// <summary>
    /// The whole game state and its rules. No Unity types, no wall clock, no global randomness: the same seed and the
    /// same commands give the same result, which keeps it testable and ready for a LAN host to own.
    /// </summary>
    public sealed partial class Simulation
    {
        public readonly WorldMap Map;
        public readonly List<Astronaut> Astronauts = new List<Astronaut>();
        public readonly List<Rover> Rovers = new List<Rover>();
        public readonly List<Battery> Batteries = new List<Battery>();
        public readonly List<Generator> Generators = new List<Generator>();
        public readonly List<Vent> Vents = new List<Vent>();
        public readonly List<Deposit> Deposits = new List<Deposit>();
        public readonly List<Rock> Rocks = new List<Rock>();
        public readonly Ship Ship = new Ship();
        public readonly Queue<GameEvent> Events = new Queue<GameEvent>();

        /// <summary>Ore stockpile. Shared by the whole crew.</summary>
        public int Iron, Copper;

        public Phase Phase { get; private set; } = Phase.Playing;
        public float PhaseTime { get; private set; }
        public Vec2 HopFrom { get; private set; }
        public Vec2 HopTo { get; private set; }
        public int Hops { get; private set; }
        public int TickCount { get; private set; }
        public float Time => TickCount * Balance.TickSeconds;

        private readonly Rng _rng;
        private readonly PathFinder _paths;
        private readonly Dictionary<int, Entity> _byId = new Dictionary<int, Entity>();
        private readonly List<int> _hopPassengers = new List<int>();
        private readonly List<int> _hopRovers = new List<int>();
        private int _nextId = 1;
        private int _nextPlayerId = 1;
        private float _upkeep;

        public Simulation(int seed)
        {
            Map = new WorldMap(seed);
            _rng = new Rng(seed ^ 0x0BADF00D);
            _paths = new PathFinder(Map);
            Populate();
        }

        public Entity Find(int id) => _byId.TryGetValue(id, out Entity e) ? e : null;
        public T Find<T>(int id) where T : Entity => Find(id) as T;
        public Astronaut PlayerAstronaut(int playerId) => Astronauts.FirstOrDefault(a => a.PlayerId == playerId);
        public Rover RoverOf(Astronaut a) => a.InRover ? Find<Rover>(a.RoverId) : null;
        public Generator GeneratorOn(Vent vent) => Generators.FirstOrDefault(g => g.HeldBy(HolderKind.Vent, vent.Id));
        public IEnumerable<Battery> BatteriesIn(HolderKind kind, int id) => Batteries.Where(b => b.HeldBy(kind, id));
        public IEnumerable<Generator> GeneratorsIn(HolderKind kind, int id) => Generators.Where(g => g.HeldBy(kind, id));

        public Astronaut AddPlayer(string name)
        {
            Vec2 pos = OpenSpotNear(Ship.Pos, Ship.Radius + 3f, false);
            var a = Register(new Astronaut { PlayerId = _nextPlayerId++, Name = name, Pos = pos, PrevPos = pos });
            Astronauts.Add(a);
            return a;
        }

        // ---- Main loop -----------------------------------------------------------------------------------

        public void Tick()
        {
            const float dt = Balance.TickSeconds;
            TickCount++;
            foreach (Astronaut a in Astronauts) { a.PrevPos = a.Pos; a.PrevHeading = a.Heading; }
            foreach (Rover r in Rovers) { r.PrevPos = r.Pos; r.PrevHeading = r.Heading; }

            if (Phase == Phase.Won) { PhaseTime += dt; return; }

            TickVents(dt);
            if (Phase == Phase.Playing)
            {
                foreach (Astronaut a in Astronauts) TickAstronaut(a, dt);
                Explore();
            }
            else
            {
                TickFlight(dt);
            }

            _upkeep += dt;
            if (_upkeep >= Balance.UpkeepInterval)
            {
                _upkeep = 0;
                KeepWinnable();
            }
        }

        private void TickVents(float dt)
        {
            foreach (Battery b in Batteries) b.Charging = false;
            foreach (Vent vent in Vents)
            {
                if (!vent.Active) continue;
                Generator gen = GeneratorOn(vent);
                if (gen == null)
                {
                    vent.Steam -= vent.Capacity / vent.Lifetime * dt;
                }
                else
                {
                    List<Battery> hungry = BatteriesIn(HolderKind.Generator, gen.Id).Where(b => b.Charge < 1f).ToList();
                    if (hungry.Count == 0) continue; // the generator holds the steam back until there is work to do
                    float share = Math.Min(vent.Output * dt, vent.Steam) / hungry.Count;
                    foreach (Battery b in hungry)
                    {
                        float added = Math.Min(share, 1f - b.Charge);
                        bool wasFull = b.Full;
                        b.Charge += added;
                        b.Charging = true;
                        vent.Steam -= added;
                        if (b.Charge > 0.99999f) b.Charge = 1f;
                        if (!wasFull && b.Full) Emit(EventKind.Good, "Battery fully charged.", vent.Pos);
                    }
                }

                if (vent.Steam <= 1e-4f)
                {
                    vent.Steam = 0f;
                    if (vent.Discovered)
                        Emit(EventKind.Warning, gen != null ? "A vent ran dry. Its generator can be moved." : "A steam vent has died out.", vent.Pos);
                }
            }
        }

        private void Explore()
        {
            foreach (Astronaut a in Astronauts) Map.Reveal(a.Pos, a.InRover ? Balance.RoverSight : Balance.FootSight);
            foreach (Vent v in Vents)
            {
                if (v.Discovered || !v.Active || !Map.IsExplored(v.Pos)) continue;
                v.Discovered = true;
                Emit(EventKind.Discovery, $"{v.SizeName} steam vent found.", v.Pos);
            }
            foreach (Deposit d in Deposits)
            {
                if (d.Discovered || !Map.IsExplored(d.Pos)) continue;
                d.Discovered = true;
                Emit(EventKind.Discovery, $"{d.Ore} deposit found.", d.Pos);
            }
        }

        // ---- Launch --------------------------------------------------------------------------------------

        public int BatteriesReady => Batteries.Count(b => b.HeldBy(HolderKind.Ship, Ship.Id) && b.Full);
        public bool ShipReady => BatteriesReady == Batteries.Count && Ship.HullSound;

        private void BeginLaunch()
        {
            PhaseTime = 0;
            foreach (Astronaut a in Astronauts) a.Orders.Clear();
            if (ShipReady)
            {
                Phase = Phase.Launching;
                Emit(EventKind.Launch, "All systems ready. Blasting off for home!", Ship.Pos);
                return;
            }

            Phase = Phase.Hopping;
            Hops++;
            HopFrom = Ship.Pos;
            HopTo = FindShipSite(p => Vec2.Distance(p, HopFrom) >= Balance.HopMinDistance);
            _hopPassengers.Clear();
            _hopRovers.Clear();
            foreach (Rover r in Rovers)
                if (Vec2.Distance(r.Pos, Ship.Pos) <= Balance.RoverClampDistance) _hopRovers.Add(r.Id);
            foreach (Astronaut a in Astronauts)
                if (Vec2.Distance(a.Pos, Ship.Pos) <= Balance.RoverClampDistance) _hopPassengers.Add(a.Id);
            Emit(EventKind.Launch, "Not enough power to reach orbit. Hold on!", Ship.Pos);
        }

        private void TickFlight(float dt)
        {
            PhaseTime += dt;
            if (Phase == Phase.Launching)
            {
                if (PhaseTime < Balance.LaunchSeconds) return;
                Phase = Phase.Won;
                PhaseTime = 0;
                Emit(EventKind.Victory, "You escaped from Planet X!", Ship.Pos);
            }
            else if (PhaseTime >= Balance.HopSeconds)
            {
                LandAfterHop();
            }
        }

        private void LandAfterHop()
        {
            Phase = Phase.Playing;
            PhaseTime = 0;
            Ship.Pos = HopTo;
            Ship.Heading = _rng.Range(0f, 360f);
            Map.SetShipFootprint(Ship.Pos);

            foreach (Battery b in Batteries)
            {
                bool aboard = b.Holder == HolderKind.Ship
                    || b.Holder == HolderKind.Astronaut && _hopPassengers.Contains(b.HolderId)
                    || b.Holder == HolderKind.Rover && _hopRovers.Contains(b.HolderId);
                if (aboard) b.Charge = 0f;
            }
            foreach (int id in _hopRovers)
            {
                Rover r = Find<Rover>(id);
                r.Pos = r.PrevPos = OpenSpotNear(Ship.Pos, Ship.Radius + 5f, true);
            }
            foreach (int id in _hopPassengers)
            {
                Astronaut a = Find<Astronaut>(id);
                Rover r = RoverOf(a);
                a.Pos = a.PrevPos = r != null ? r.Pos : OpenSpotNear(Ship.Pos, Ship.Radius + 3f, false);
            }

            Map.Reveal(Ship.Pos, Balance.ShipSight);
            if (_rng.Chance(Balance.HopDamageChance))
            {
                float damage = MathF.Round(_rng.Range(Balance.HopDamageMin, Balance.HopDamageMax));
                Ship.Hull = Math.Max(0f, Ship.Hull - damage);
                Emit(EventKind.Crash, $"Hard landing: hull lost {damage:0}%. The ship's batteries are dead.", Ship.Pos);
            }
            else
            {
                Emit(EventKind.Warning, "Lucky landing: no hull damage. The ship's batteries are dead.", Ship.Pos);
            }
            KeepWinnable();
        }

        // ---- World setup and upkeep ----------------------------------------------------------------------

        private void Populate()
        {
            var middle = new Vec2(WorldMap.Extent / 2, WorldMap.Extent / 2);
            Register(Ship);
            Ship.Pos = FindShipSite(p => Vec2.Distance(p, middle) < 50f);
            Ship.Heading = _rng.Range(0f, 360f);
            Map.SetShipFootprint(Ship.Pos);
            Map.Reveal(Ship.Pos, Balance.ShipSight);

            for (int i = 0; i < Balance.BatteryCount; i++)
                Batteries.Add(Register(new Battery { Holder = HolderKind.Ship, HolderId = Ship.Id }));

            Vec2 roverPos = OpenSpotNear(Ship.Pos, Ship.Radius + 5f, true);
            var rover = Register(new Rover { Pos = roverPos, PrevPos = roverPos });
            Rovers.Add(rover);
            for (int i = 0; i < Balance.StartingGenerators; i++)
                Generators.Add(Register(new Generator { Holder = HolderKind.Rover, HolderId = rover.Id }));

            // Something to do within sight of the crash, then the rest wherever it falls.
            AddVent(1f, 14f, 32f);
            float[] capacities = { 0.25f, 0.25f, 0.25f, 0.25f, 0.5f, 0.5f, 0.75f, 0.75f, 1f, 1f, 1.5f, 2f, 3f };
            foreach (float c in capacities) AddVent(c, 30f, 999f);
            AddDeposit(Ore.Iron, 12f, 32f);
            AddDeposit(Ore.Copper, 12f, 32f);
            for (int i = 0; i < 8; i++) AddDeposit(Ore.Iron, 25f, 999f);
            for (int i = 0; i < 7; i++) AddDeposit(Ore.Copper, 25f, 999f);

            for (int i = 0; i < 150; i++)
            {
                Vec2 p = RandomPoint();
                if (!Map.InMainRegion(p, true) || Vec2.Distance(p, Ship.Pos) < 16f || !ClearOfThings(p, 3f)) continue;
                Rocks.Add(Register(new Rock { Pos = p, Scale = _rng.Range(0.7f, 1.25f) }));
            }
        }

        private Vent AddVent(float capacity, float minFromShip, float maxFromShip)
        {
            Vec2 pos = FindSite(minFromShip, maxFromShip, 10f);
            var v = Register(new Vent
            {
                Pos = pos,
                Capacity = capacity,
                Steam = capacity,
                Lifetime = _rng.Range(Balance.VentLifetimeMin, Balance.VentLifetimeMax)
            });
            Vents.Add(v);
            return v;
        }

        private Deposit AddDeposit(Ore ore, float minFromShip, float maxFromShip)
        {
            int amount = _rng.Range(5, 10);
            var d = Register(new Deposit { Pos = FindSite(minFromShip, maxFromShip, 6f), Ore = ore, Amount = amount, InitialAmount = amount });
            Deposits.Add(d);
            return d;
        }

        /// <summary>
        /// Vents die and ore runs out, so without help an unlucky or careless player could be stranded for good.
        /// The planet opens a new vent or exposes new ore whenever what is left would not be enough.
        /// </summary>
        private void KeepWinnable()
        {
            float needed = Batteries.Sum(b => 1f - b.Charge);
            float steam = Vents.Sum(v => v.Steam);
            if (needed > 0.001f && steam < needed * Balance.SteamSafetyFactor)
            {
                float[] sizes = { 0.5f, 1f, 1f, 1.5f, 2f };
                Vent v = AddVent(sizes[_rng.Range(0, sizes.Length)], 20f, 999f);
                v.Discovered = true;
                Map.Reveal(v.Pos, 6f);
                Emit(EventKind.Discovery, $"Tremor! A new {v.SizeName.ToLowerInvariant()} steam vent has opened.", v.Pos);
            }

            int repairs = (int)MathF.Ceiling((100f - Ship.Hull) / Balance.ShipRepairAmount);
            TopUp(Ore.Iron, Iron, repairs * Balance.ShipRepairIron + 10);
            TopUp(Ore.Copper, Copper, repairs * Balance.ShipRepairCopper + 8);

            void TopUp(Ore ore, int stock, int wanted)
            {
                if (stock + Deposits.Where(d => d.Ore == ore).Sum(d => d.Amount) >= wanted) return;
                Deposit d = AddDeposit(ore, 20f, 999f);
                d.Discovered = true;
                Map.Reveal(d.Pos, 6f);
                Emit(EventKind.Discovery, $"A meteorite has exposed new {ore.ToString().ToLowerInvariant()}.", d.Pos);
            }
        }

        private Vec2 RandomPoint() => new Vec2(_rng.Range(12f, WorldMap.Extent - 12f), _rng.Range(12f, WorldMap.Extent - 12f));

        private Vec2 FindSite(float minFromShip, float maxFromShip, float clearance)
        {
            // About one site in six may sit where only an astronaut on foot can go.
            bool rover = !_rng.Chance(0.17f);
            for (int attempt = 0; attempt < 3000; attempt++)
            {
                // Relax the wishes, never the need for the place to be reachable.
                float relax = attempt < 1500 ? 1f : 0.4f;
                Vec2 p = RandomPoint();
                float d = Vec2.Distance(p, Ship.Pos);
                if (d < Math.Max(minFromShip * relax, Balance.ShipRadius + 4f) || d > maxFromShip / relax) continue;
                if (!Map.InMainRegion(p, rover || attempt >= 1500)) continue;
                if (Map.HasTree[WorldMap.CellIndex(p)] || !ClearOfThings(p, clearance * relax)) continue;
                return p;
            }
            return OpenSpotNear(Ship.Pos, Balance.ShipRadius + 6f, false);
        }

        private Vec2 FindShipSite(Func<Vec2, bool> wish)
        {
            Vec2 fallback = Ship.Pos;
            for (int attempt = 0; attempt < 6000; attempt++)
            {
                Vec2 p = RandomPoint();
                if (!FlatAround(p, attempt < 4000 ? 7f : 5f) || !ClearOfThings(p, 10f)) continue;
                fallback = p;
                if (wish(p)) return p;
            }
            return fallback;
        }

        private bool FlatAround(Vec2 centre, float radius)
        {
            for (float dz = -radius; dz <= radius; dz += WorldMap.CellSize)
                for (float dx = -radius; dx <= radius; dx += WorldMap.CellSize)
                {
                    var p = WorldMap.Clamp(centre + new Vec2(dx, dz));
                    if (!Map.InMainRegion(p, true) || Map.HasTree[WorldMap.CellIndex(p)]) return false;
                }
            return true;
        }

        private bool ClearOfThings(Vec2 p, float distance)
        {
            foreach (Entity e in _byId.Values)
            {
                bool placed = e is Vent || e is Deposit || e is Unit || e is Item i && i.Holder == HolderKind.Ground;
                if (placed && Vec2.Distance(e.Pos, p) < distance) return false;
            }
            return true;
        }

        /// <summary>A free, reachable spot at least <paramref name="distance"/> from a point.</summary>
        private Vec2 OpenSpotNear(Vec2 centre, float distance, bool rover)
        {
            float start = _rng.Range(0f, 360f);
            for (float d = distance; d < distance + 30f; d += 1f)
                for (int i = 0; i < 16; i++)
                {
                    Vec2 p = centre + Vec2.FromHeading(start + i * 22.5f) * d;
                    if (Map.IsPassable(p, rover) && Map.InMainRegion(p, rover)) return p;
                }
            return centre;
        }

        // ---- Helpers -------------------------------------------------------------------------------------

        private T Register<T>(T entity) where T : Entity
        {
            entity.Id = _nextId++;
            _byId[entity.Id] = entity;
            return entity;
        }

        private void Remove(Rock rock)
        {
            Rocks.Remove(rock);
            _byId.Remove(rock.Id);
        }

        private void Emit(EventKind kind, string text, Vec2 pos, int playerId = 0) => Events.Enqueue(new GameEvent(kind, text, pos, playerId));

        /// <summary>Fingerprint of the state. LAN peers can compare it to detect that they have drifted apart.</summary>
        public uint StateHash()
        {
            uint h = 2166136261;
            void Add(float v) => h = (h ^ (uint)BitConverter.ToInt32(BitConverter.GetBytes(v), 0)) * 16777619;
            Add(TickCount);
            Add(Iron);
            Add(Copper);
            Add(Ship.Hull);
            Add(Ship.Pos.X);
            Add(Ship.Pos.Z);
            foreach (Astronaut a in Astronauts) { Add(a.Pos.X); Add(a.Pos.Z); Add(a.RoverId); }
            foreach (Rover r in Rovers) { Add(r.Pos.X); Add(r.Pos.Z); Add(r.Health); }
            foreach (Battery b in Batteries) { Add(b.Charge); Add((int)b.Holder); Add(b.HolderId); }
            foreach (Generator g in Generators) { Add((int)g.Holder); Add(g.HolderId); }
            foreach (Vent v in Vents) Add(v.Steam);
            foreach (Deposit d in Deposits) Add(d.Amount);
            return h;
        }
    }
}
