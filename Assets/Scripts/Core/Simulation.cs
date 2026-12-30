using System;
using System.Collections.Generic;
using System.Linq;

namespace PlanetX.Core
{
    /// <summary>
    /// The whole game state and its rules. No Unity types, no wall clock, no global randomness: the same seed and the
    /// same commands give the same result. A LAN host runs one of these; LAN clients hold a copy that only mirrors it.
    /// </summary>
    public sealed partial class Simulation
    {
        public readonly WorldMap Map;
        public readonly List<Player> Players = new List<Player>();
        public readonly List<Ship> Ships = new List<Ship>();
        public readonly List<Astronaut> Astronauts = new List<Astronaut>();
        public readonly List<Rover> Rovers = new List<Rover>();
        public readonly List<Battery> Batteries = new List<Battery>();
        public readonly List<Generator> Generators = new List<Generator>();
        public readonly List<Vent> Vents = new List<Vent>();
        public readonly List<Deposit> Deposits = new List<Deposit>();
        public readonly List<Rock> Rocks = new List<Rock>();
        public readonly Queue<GameEvent> Events = new Queue<GameEvent>();

        public int TickCount { get; private set; }
        public float Time => TickCount * Balance.TickSeconds;

        private readonly Rng _rng;
        private readonly PathFinder _paths;
        private readonly Dictionary<int, Entity> _byId = new Dictionary<int, Entity>();
        private int _nextId = 1;
        private int _nextPlayerId = 1;
        private float _upkeep;

        /// <summary>An empty planet. The first <see cref="AddPlayer"/> also fills it with vents, ore and rocks.</summary>
        public Simulation(int seed)
        {
            Map = new WorldMap(seed);
            _rng = new Rng(seed ^ 0x0BADF00D);
            _paths = new PathFinder(Map);
        }

        // ---- Looking things up ---------------------------------------------------------------------------

        public Entity Find(int id) => _byId.TryGetValue(id, out Entity e) ? e : null;
        public T Find<T>(int id) where T : Entity => Find(id) as T;
        public Player FindPlayer(int playerId) => Players.FirstOrDefault(p => p.Id == playerId);
        public Player Find(Astronaut a) => FindPlayer(a.PlayerId);
        public string NameOf(int playerId) => FindPlayer(playerId)?.Name ?? "someone else";
        public Ship ShipOf(Astronaut a) => Find(a).Ship;
        public Astronaut PlayerAstronaut(int playerId) => Astronauts.FirstOrDefault(a => a.PlayerId == playerId);
        public Rover PlayerRover(int playerId) => Rovers.FirstOrDefault(r => r.OwnerId == playerId);
        public Rover RoverOf(Astronaut a) => a.InRover ? Find<Rover>(a.RoverId) : null;
        public Generator GeneratorOn(Vent vent) => Generators.FirstOrDefault(g => g.HeldBy(HolderKind.Vent, vent.Id));
        public IEnumerable<Battery> BatteriesIn(HolderKind kind, int id) => Batteries.Where(b => b.HeldBy(kind, id));
        public IEnumerable<Generator> GeneratorsIn(HolderKind kind, int id) => Generators.Where(g => g.HeldBy(kind, id));

        public int BatteriesReady(Player p) => Batteries.Count(b => b.HeldBy(HolderKind.Ship, p.Ship.Id) && b.Full);
        public bool ShipReady(Player p) => BatteriesReady(p) == Balance.BatteryCount && p.Ship.HullSound;

        // ---- Players -------------------------------------------------------------------------------------

        /// <summary>
        /// Brings a new player down in a ship of their own. The first one lands near the middle of the map; later ones
        /// land at a random place well away from every other ship.
        /// </summary>
        public Astronaut AddPlayer(string name)
        {
            bool first = Players.Count == 0;
            var middle = new Vec2(WorldMap.Extent / 2, WorldMap.Extent / 2);
            Vec2 site = FindShipSite(p => first ? 50f - Vec2.Distance(p, middle) : DistanceToShips(p) - Balance.JoinMinDistance);

            var player = new Player { Id = _nextPlayerId++, Name = name };
            var ship = Register(new Ship { OwnerId = player.Id, Pos = site, Heading = _rng.Range(0f, 360f) });
            player.Ship = ship;
            Players.Add(player);
            Ships.Add(ship);
            Map.SetShipFootprints(Ships);
            player.Explored.Reveal(site, Balance.ShipSight);

            for (int i = 0; i < Balance.BatteryCount; i++)
                Batteries.Add(Register(new Battery { OwnerId = player.Id, Holder = HolderKind.Ship, HolderId = ship.Id }));
            Vec2 roverPos = OpenSpotNear(site, ship.Radius + 5f, true);
            var rover = Register(new Rover { OwnerId = player.Id, Pos = roverPos, PrevPos = roverPos });
            Rovers.Add(rover);
            for (int i = 0; i < Balance.StartingGenerators; i++)
                Generators.Add(Register(new Generator { OwnerId = player.Id, Holder = HolderKind.Rover, HolderId = rover.Id }));
            Vec2 pos = OpenSpotNear(site, ship.Radius + 3f, false);
            var astronaut = Register(new Astronaut { OwnerId = player.Id, Pos = pos, PrevPos = pos });
            Astronauts.Add(astronaut);

            // Something to do within sight of every crash.
            AddVent(1f, site, 14f, 32f);
            AddDeposit(Ore.Iron, site, 12f, 32f);
            AddDeposit(Ore.Copper, site, 12f, 32f);
            if (first) Populate(site);
            else
            {
                for (int i = 0; i < 4; i++) KeepWinnable(true);
                foreach (Player other in Players)
                    if (other != player) Emit(EventKind.Launch, $"{name} has crash-landed on the planet.", site, other.Id);
            }
            return astronaut;
        }

        /// <summary>Marks a LAN player as away or back. Their belongings stay on the planet either way.</summary>
        public void SetConnected(int playerId, bool connected)
        {
            Player p = FindPlayer(playerId);
            if (p == null || p.Connected == connected) return;
            p.Connected = connected;
            Emit(EventKind.Info, connected ? $"{p.Name} is back." : $"{p.Name} has left the game.", p.Ship.Pos);
        }

        /// <summary>Takes a player and everything they own off the planet, to make room for somebody else.</summary>
        public void RemovePlayer(int playerId)
        {
            Player p = FindPlayer(playerId);
            if (p == null) return;
            Players.Remove(p);
            Drop(Ships);
            Drop(Astronauts);
            Drop(Rovers);
            Drop(Batteries);
            Drop(Generators);
            Map.SetShipFootprints(Ships);

            void Drop<T>(List<T> list) where T : Entity
            {
                foreach (T e in list)
                    if (e.OwnerId == playerId) _byId.Remove(e.Id);
                list.RemoveAll(e => e.OwnerId == playerId);
            }
        }

        // ---- Main loop -----------------------------------------------------------------------------------

        public void Tick()
        {
            const float dt = Balance.TickSeconds;
            TickCount++;
            foreach (Astronaut a in Astronauts) { a.PrevPos = a.Pos; a.PrevHeading = a.Heading; }
            foreach (Rover r in Rovers) { r.PrevPos = r.Pos; r.PrevHeading = r.Heading; }

            TickVents(dt);
            foreach (Astronaut a in Astronauts)
            {
                Player p = Find(a);
                if (p.Ship.Phase == Phase.Playing)
                {
                    TickAstronaut(a, dt);
                    Explore(p, a);
                }
                else
                {
                    TickFlight(p, a, dt);
                }
            }

            _upkeep += dt;
            if (_upkeep >= Balance.UpkeepInterval)
            {
                _upkeep = 0;
                KeepWinnable(false);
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
                        if (!wasFull && b.Full) Emit(EventKind.Good, "Battery fully charged.", vent.Pos, b.OwnerId);
                    }
                }

                if (vent.Steam > 1e-4f) continue;
                vent.Steam = 0f;
                foreach (Player p in Players)
                {
                    if (gen != null && gen.OwnerId == p.Id) Emit(EventKind.Warning, "A vent ran dry. Its generator can be moved.", vent.Pos, p.Id);
                    else if (p.Explored.Knows(vent.Pos)) Emit(EventKind.Warning, "A steam vent has died out.", vent.Pos, p.Id);
                }
            }
        }

        private void Explore(Player p, Astronaut a)
        {
            p.Explored.Reveal(a.Pos, a.InRover ? Balance.RoverSight : Balance.FootSight);
            foreach (Vent v in Vents)
                if (v.Active && p.Explored.Knows(v.Pos) && p.Reported.Add(v.Id))
                    Emit(EventKind.Discovery, $"{v.SizeName} steam vent found.", v.Pos, p.Id);
            foreach (Deposit d in Deposits)
                if (d.Amount > 0 && p.Explored.Knows(d.Pos) && p.Reported.Add(d.Id))
                    Emit(EventKind.Discovery, $"{d.Ore} deposit found.", d.Pos, p.Id);
        }

        // ---- Launch --------------------------------------------------------------------------------------

        private void BeginLaunch(Astronaut a, Player p)
        {
            Ship ship = p.Ship;
            ship.PhaseTime = 0;
            a.Orders.Clear();
            Rover rover = PlayerRover(p.Id);
            ship.RoverAboard = rover != null && Vec2.Distance(rover.Pos, ship.Pos) <= Balance.RoverClampDistance;
            if (ShipReady(p))
            {
                ship.Phase = Phase.Launching;
                Emit(EventKind.Launch, "All systems ready. Blasting off for home!", ship.Pos, p.Id);
                return;
            }

            ship.Phase = Phase.Hopping;
            ship.Hops++;
            ship.HopFrom = ship.Pos;
            ship.HopTo = FindShipSite(site => Math.Min(Vec2.Distance(site, ship.HopFrom) - Balance.HopMinDistance, DistanceToShips(site, ship) - 30f));
            Emit(EventKind.Launch, "Not enough power to reach orbit. Hold on!", ship.Pos, p.Id);
        }

        private void TickFlight(Player p, Astronaut a, float dt)
        {
            Ship ship = p.Ship;
            ship.PhaseTime += dt;
            if (ship.Phase == Phase.Launching && ship.PhaseTime >= Balance.LaunchSeconds)
            {
                ship.Phase = Phase.Won;
                ship.PhaseTime = 0;
                ship.EscapeTime = Time;
                Map.SetShipFootprints(Ships);
                foreach (Player other in Players)
                    Emit(EventKind.Victory, other == p ? "You escaped from Planet X!" : $"{p.Name} has escaped from Planet X!", ship.Pos, other.Id);
            }
            else if (ship.Phase == Phase.Hopping && ship.PhaseTime >= Balance.HopSeconds)
            {
                LandAfterHop(p, a);
            }
        }

        private void LandAfterHop(Player p, Astronaut a)
        {
            Ship ship = p.Ship;
            ship.Phase = Phase.Playing;
            ship.PhaseTime = 0;
            ship.Pos = ship.HopTo;
            ship.Heading = _rng.Range(0f, 360f);
            Map.SetShipFootprints(Ships);

            foreach (Battery b in Batteries)
            {
                bool aboard = b.HeldBy(HolderKind.Ship, ship.Id) || b.HeldBy(HolderKind.Astronaut, a.Id)
                    || ship.RoverAboard && b.Holder == HolderKind.Rover && b.OwnerId == p.Id;
                if (aboard) b.Charge = 0f;
            }

            Rover rover = PlayerRover(p.Id);
            if (ship.RoverAboard) rover.Pos = rover.PrevPos = OpenSpotNear(ship.Pos, ship.Radius + 5f, true);
            a.Pos = a.PrevPos = a.InRover ? rover.Pos : OpenSpotNear(ship.Pos, ship.Radius + 3f, false);

            p.Explored.Reveal(ship.Pos, Balance.ShipSight);
            if (_rng.Chance(Balance.HopDamageChance))
            {
                float damage = MathF.Round(_rng.Range(Balance.HopDamageMin, Balance.HopDamageMax));
                ship.Hull = Math.Max(0f, ship.Hull - damage);
                Emit(EventKind.Crash, $"Hard landing: hull lost {damage:0}%. The ship's batteries are dead.", ship.Pos, p.Id);
            }
            else
            {
                Emit(EventKind.Warning, "Lucky landing: no hull damage. The ship's batteries are dead.", ship.Pos, p.Id);
            }
            KeepWinnable(false);
        }

        // ---- World setup and upkeep ----------------------------------------------------------------------

        private void Populate(Vec2 crash)
        {
            float[] capacities = { 0.25f, 0.25f, 0.25f, 0.25f, 0.5f, 0.5f, 0.75f, 0.75f, 1f, 1f, 1.5f, 2f, 3f };
            foreach (float c in capacities) AddVent(c, crash, 30f, 999f);
            for (int i = 0; i < 8; i++) AddDeposit(Ore.Iron, crash, 25f, 999f);
            for (int i = 0; i < 7; i++) AddDeposit(Ore.Copper, crash, 25f, 999f);

            for (int i = 0; i < 150; i++)
            {
                Vec2 p = RandomPoint();
                if (!Map.InMainRegion(p, true) || Vec2.Distance(p, crash) < 16f || !ClearOfThings(p, 3f)) continue;
                Rocks.Add(Register(new Rock { Pos = p, Scale = _rng.Range(0.7f, 1.25f) }));
            }
        }

        private Vent AddVent(float capacity, Vec2 near, float min, float max)
        {
            Vec2 pos = FindSite(near, min, max, 10f);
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

        private Deposit AddDeposit(Ore ore, Vec2 near, float min, float max)
        {
            int amount = _rng.Range(5, 10);
            var d = Register(new Deposit { Pos = FindSite(near, min, max, 6f), Ore = ore, Amount = amount, InitialAmount = amount });
            Deposits.Add(d);
            return d;
        }

        /// <summary>
        /// Vents die and ore runs out, so without help an unlucky or careless player could be stranded for good.
        /// The planet opens a new vent or exposes new ore whenever what is left would not be enough for everyone.
        /// </summary>
        /// <param name="quietly">Add what is missing without telling anybody where.</param>
        private void KeepWinnable(bool quietly)
        {
            List<Player> active = Players.Where(p => p.Connected && p.Ship.Phase != Phase.Won).ToList();
            if (active.Count == 0) return;
            Vec2 near = active[_rng.Range(0, active.Count)].Ship.Pos;

            float needed = Batteries.Where(b => active.Any(p => p.Id == b.OwnerId)).Sum(b => 1f - b.Charge);
            if (needed > 0.001f && Vents.Sum(v => v.Steam) < needed * Balance.SteamSafetyFactor)
            {
                float[] sizes = { 0.5f, 1f, 1f, 1.5f, 2f };
                Vent v = AddVent(sizes[_rng.Range(0, sizes.Length)], near, 20f, 999f);
                Announce(v, $"Tremor! A new {v.SizeName.ToLowerInvariant()} steam vent has opened.");
            }

            TopUp(Ore.Iron, p => Repairs(p) * Balance.ShipRepairIron + 10 - p.Iron);
            TopUp(Ore.Copper, p => Repairs(p) * Balance.ShipRepairCopper + 8 - p.Copper);

            static int Repairs(Player p) => (int)MathF.Ceiling((100f - p.Ship.Hull) / Balance.ShipRepairAmount);

            void TopUp(Ore ore, Func<Player, int> missing)
            {
                if (Deposits.Where(d => d.Ore == ore).Sum(d => d.Amount) >= active.Sum(p => Math.Max(0, missing(p)))) return;
                Announce(AddDeposit(ore, near, 20f, 999f), $"A meteorite has exposed new {ore.ToString().ToLowerInvariant()}.");
            }

            void Announce(Entity e, string text)
            {
                if (quietly) return;
                foreach (Player p in Players)
                {
                    p.Reported.Add(e.Id);
                    p.Explored.Reveal(e.Pos, 6f);
                }
                Emit(EventKind.Discovery, text, e.Pos);
            }
        }

        private Vec2 RandomPoint() => new Vec2(_rng.Range(12f, WorldMap.Extent - 12f), _rng.Range(12f, WorldMap.Extent - 12f));

        private float DistanceToShips(Vec2 p, Ship except = null)
        {
            float best = float.MaxValue;
            foreach (Ship s in Ships)
            {
                if (s == except || s.Phase == Phase.Won) continue;
                best = Math.Min(best, Vec2.Distance(p, s.Pos));
                if (s.Phase == Phase.Hopping) best = Math.Min(best, Vec2.Distance(p, s.HopTo));
            }
            return best;
        }

        private Vec2 FindSite(Vec2 near, float min, float max, float clearance)
        {
            // About one site in six may sit where only an astronaut on foot can go.
            bool rover = !_rng.Chance(0.17f);
            for (int attempt = 0; attempt < 3000; attempt++)
            {
                // Relax the wishes, never the need for the place to be reachable.
                float relax = attempt < 1500 ? 1f : 0.4f;
                Vec2 p = RandomPoint();
                float d = Vec2.Distance(p, near);
                if (d < min * relax || d > max / relax || DistanceToShips(p) < Balance.ShipRadius + 4f) continue;
                if (!Map.InMainRegion(p, rover || attempt >= 1500)) continue;
                if (Map.HasTree[WorldMap.CellIndex(p)] || !ClearOfThings(p, clearance * relax)) continue;
                return p;
            }
            return OpenSpotNear(near, Balance.ShipRadius + 6f, false);
        }

        /// <summary>
        /// A random place where a ship fits. <paramref name="wish"/> is met when it returns 0 or more; if no place
        /// satisfies it, the one that comes closest wins.
        /// </summary>
        private Vec2 FindShipSite(Func<Vec2, float> wish)
        {
            var best = new Vec2(WorldMap.Extent / 2, WorldMap.Extent / 2);
            float bestScore = float.MinValue;
            for (int attempt = 0; attempt < 6000; attempt++)
            {
                Vec2 p = RandomPoint();
                if (!FlatAround(p, attempt < 4000 ? 7f : 5f) || !ClearOfThings(p, 10f) || DistanceToShips(p) < Balance.ShipRadius * 4f) continue;
                float score = wish(p);
                if (score >= 0) return p;
                if (score <= bestScore) continue;
                bestScore = score;
                best = p;
            }
            return best;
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

        /// <summary>Fingerprint of the state, used to check that two copies of a game agree.</summary>
        public uint StateHash()
        {
            uint h = 2166136261;
            void Add(float v) => h = (h ^ (uint)BitConverter.ToInt32(BitConverter.GetBytes(v), 0)) * 16777619;
            Add(TickCount);
            foreach (Player p in Players) { Add(p.Id); Add(p.Iron); Add(p.Copper); }
            foreach (Ship s in Ships) { Add(s.Hull); Add(s.Pos.X); Add(s.Pos.Z); Add((int)s.Phase); }
            foreach (Astronaut a in Astronauts) { Add(a.Pos.X); Add(a.Pos.Z); Add(a.RoverId); Add(a.Orders.Count); }
            foreach (Rover r in Rovers) { Add(r.Pos.X); Add(r.Pos.Z); Add(r.Health); }
            foreach (Battery b in Batteries) { Add(b.Charge); Add((int)b.Holder); Add(b.HolderId); }
            foreach (Generator g in Generators) { Add((int)g.Holder); Add(g.HolderId); }
            foreach (Vent v in Vents) Add(v.Steam);
            foreach (Deposit d in Deposits) Add(d.Amount);
            foreach (Rock r in Rocks) Add(r.Id);
            return h;
        }
    }
}
