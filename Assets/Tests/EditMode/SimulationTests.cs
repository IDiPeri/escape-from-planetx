using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PlanetX.Core;

namespace PlanetX.Tests
{
    public class SimulationTests
    {
        private Simulation _sim;
        private Astronaut _pilot;
        private Rover _rover;
        private Player _me;

        [SetUp]
        public void SetUp() => Start(1234);

        private void Start(int seed)
        {
            _sim = new Simulation(seed);
            _pilot = _sim.AddPlayer("Test");
            _me = _sim.Players[0];
            _rover = _sim.Rovers[0];
        }

        private void Do(CommandKind kind, int target = 0, int item = 0, bool queue = false, bool confirmed = false, Vec2 point = default) =>
            _sim.Apply(new Command { Kind = kind, PlayerId = _pilot.PlayerId, TargetId = target, ItemId = item, Queue = queue, Confirmed = confirmed, Point = point });

        private void Run(float seconds)
        {
            for (int i = 0; i < seconds / Balance.TickSeconds; i++) _sim.Tick();
        }

        /// <summary>Runs until the pilot has nothing left to do.</summary>
        private void Finish(float limit = 400f)
        {
            float end = _sim.Time + limit;
            while ((_pilot.Current != null || _rover.Falling) && _sim.Time < end) _sim.Tick();
            Assert.IsNull(_pilot.Current, "orders did not finish in time: " + _pilot.Current?.Command.Kind);
        }

        private int Count<T>(HolderKind kind, int id) where T : Item =>
            typeof(T) == typeof(Battery) ? _sim.BatteriesIn(kind, id).Count() : _sim.GeneratorsIn(kind, id).Count();

        private Vent RoverVent(float capacity) =>
            _sim.Vents.Where(v => v.Capacity >= capacity && _sim.Map.InMainRegion(v.Pos, true)).OrderBy(v => Vec2.Distance(v.Pos, _me.Ship.Pos)).First();

        // ---- World ----------------------------------------------------------------------------------------

        [Test]
        public void EveryPlanetIsPlayable()
        {
            for (int seed = 0; seed < 60; seed++)
            {
                Start(seed);
                int open = 0, cliffs = 0;
                for (int i = 0; i < _sim.Map.Cells.Length; i++)
                {
                    if (_sim.Map.InMainRegion(WorldMap.CellCentre(i), true)) open++;
                    int x = i % WorldMap.Size, z = i / WorldMap.Size;
                    bool inside = x > 6 && z > 6 && x < WorldMap.Size - 7 && z < WorldMap.Size - 7;
                    if (inside && _sim.Map.Cells[i] == Ground.Cliff) cliffs++;
                }
                Assert.Greater(open, WorldMap.Size * WorldMap.Size * 0.5f, "open ground, seed " + seed);
                Assert.Greater(cliffs, 40, "cliffs, seed " + seed);
                foreach (Entity e in _sim.Vents.Cast<Entity>().Concat(_sim.Deposits))
                    Assert.IsTrue(_sim.Map.InMainRegion(e.Pos, false), $"unreachable {e.GetType().Name}, seed {seed}");
                Assert.IsTrue(_sim.Map.InMainRegion(_rover.Pos, true), "rover, seed " + seed);
                Assert.IsTrue(_sim.Map.IsPassable(_pilot.Pos, false), "pilot, seed " + seed);
                Assert.Greater(Vec2.Distance(_rover.Pos, _me.Ship.Pos), Balance.ShipRadius, "rover inside ship, seed " + seed);
            }
        }

        [Test]
        public void StartsWithOneGeneratorAndDeadBatteries()
        {
            Assert.AreEqual(1, _sim.Generators.Count);
            Assert.AreEqual(Balance.BatteryCount, Count<Battery>(HolderKind.Ship, _me.Ship.Id));
            Assert.IsTrue(_sim.Batteries.All(b => b.Charge == 0f && b.Bars == 0));
            Assert.AreEqual(0.25f, _sim.Vents.Min(v => v.Capacity));
            Assert.AreEqual(3f, _sim.Vents.Max(v => v.Capacity));
        }

        [Test]
        public void SameSeedAndCommandsGiveTheSameState()
        {
            uint Play()
            {
                Start(77);
                Do(CommandKind.Board, _rover.Id);
                Do(CommandKind.Move, point: new Vec2(60, 170), queue: true);
                Do(CommandKind.Launch, confirmed: true, queue: true);
                Run(90);
                return _sim.StateHash();
            }
            Assert.AreEqual(Play(), Play());
        }

        [Test]
        public void HeightMatchesMeshCorners()
        {
            for (int i = 20; i < 40; i++)
                Assert.AreEqual(_sim.Map.Heights[i * (WorldMap.Size + 1) + i], _sim.Map.HeightAt(new Vec2(i * 2f, i * 2f)), 0.001f);
        }

        // ---- Movement and carrying ------------------------------------------------------------------------

        [Test]
        public void RoverIsMuchFasterThanWalking()
        {
            Assert.Greater(_rover.Speed, Balance.WalkSpeed * 2);
        }

        [Test]
        public void OnFootYouCarryOneAndTheRoverCarriesThree()
        {
            for (int i = 0; i < 2; i++) { Do(CommandKind.TakeBattery); Finish(); }
            Assert.AreEqual(1, Count<Battery>(HolderKind.Astronaut, _pilot.Id));

            Do(CommandKind.Board, _rover.Id);
            Finish();
            Assert.IsTrue(_pilot.InRover);
            Assert.AreEqual(1, Count<Battery>(HolderKind.Rover, _rover.Id), "battery in hand is loaded on boarding");
            for (int i = 0; i < 4; i++) { Do(CommandKind.TakeBattery); Finish(); }
            Assert.AreEqual(3, Count<Battery>(HolderKind.Rover, _rover.Id));
            Assert.AreEqual(3, Count<Battery>(HolderKind.Ship, _me.Ship.Id));
        }

        [Test]
        public void ItemsMoveBetweenHandsAndRover()
        {
            Do(CommandKind.UnstowGenerator, _rover.Id);
            Finish();
            Assert.AreEqual(1, Count<Generator>(HolderKind.Astronaut, _pilot.Id));
            Do(CommandKind.DropGenerator);
            Finish();
            Generator g = _sim.Generators[0];
            Assert.AreEqual(HolderKind.Ground, g.Holder);
            Do(CommandKind.PickUpGenerator, g.Id);
            Do(CommandKind.StowGenerator, _rover.Id, queue: true);
            Finish();
            Assert.IsTrue(g.HeldBy(HolderKind.Rover, _rover.Id));
        }

        [Test]
        public void RoverNeverEntersImpassableGroundOnPlannedRoutes()
        {
            Do(CommandKind.Board, _rover.Id);
            Finish();
            var rng = new Rng(5);
            for (int i = 0; i < 25; i++)
            {
                _rover.Health = 100;
                Do(CommandKind.Move, point: new Vec2(rng.Range(5f, 235f), rng.Range(5f, 235f)));
                while (_pilot.Current != null)
                {
                    _sim.Tick();
                    Assert.IsTrue(_sim.Map.IsPassable(_rover.Pos, true), "rover off road at " + _rover.Pos);
                }
            }
        }

        [Test]
        public void HittingARockCostsHealthOnce()
        {
            Do(CommandKind.Board, _rover.Id);
            Finish();
            Rock rock = _sim.Rocks.OrderBy(r => Vec2.Distance(r.Pos, _rover.Pos)).First();
            int before = _sim.Rocks.Count;
            Do(CommandKind.Move, point: rock.Pos);
            Finish();
            Assert.IsNull(_sim.Find(rock.Id));
            Assert.AreEqual(100f - (before - _sim.Rocks.Count) * Balance.RockDamage, _rover.Health, 0.01f);
        }

        [Test]
        public void DrivingStraightOverACliffHurtsTheRover()
        {
            // Look for a ledge on a few planets, then drive off it.
            for (int seed = 0; seed < 20; seed++)
            {
                Start(seed);
                _sim.Rocks.Clear();
                WorldMap map = _sim.Map;
                for (int i = 0; i < map.Cells.Length; i++)
                {
                    Vec2 top = WorldMap.CellCentre(i), bottom = top + new Vec2(12, 0);
                    if (!map.InMainRegion(top, true) || bottom.X > 225 || !map.InMainRegion(bottom, true)) continue;
                    if (map.Cells[i + 1] != Ground.Cliff || map.HeightAt(top) - map.HeightAt(bottom) < 3f) continue;
                    _pilot.RoverId = _rover.Id;
                    _rover.DriverId = _pilot.Id;
                    _pilot.Pos = _rover.Pos = top;
                    Do(CommandKind.MoveDirect, point: bottom);
                    Run(0.5f);
                    if (!_rover.Falling) continue;
                    Finish();
                    Run(1f);
                    Assert.Less(_rover.Health, 85f);
                    Assert.Less(map.HeightAt(_rover.Pos), map.HeightAt(top) - 1f);
                    Assert.IsTrue(map.InMainRegion(_rover.Pos, true));
                    return;
                }
            }
            Assert.Fail("found no ledge to drive off");
        }

        [Test]
        public void WreckedRoverMustBeRepaired()
        {
            Do(CommandKind.Board, _rover.Id);
            Finish();
            _rover.Health = 0;
            Vec2 pos = _rover.Pos;
            Do(CommandKind.Move, point: new Vec2(120, 120));
            Run(1);
            Assert.AreEqual(pos, _rover.Pos);
            _me.Iron = _me.Copper = 2;
            Do(CommandKind.RepairRover, _rover.Id);
            Finish();
            Assert.AreEqual(2 * Balance.RoverRepairAmount, _rover.Health, 0.01f);
            Assert.AreEqual(0, _me.Iron);
        }

        // ---- Steam and charging ---------------------------------------------------------------------------

        [Test]
        public void SmallVentGivesAQuarterChargeThenDies()
        {
            Vent v = RoverVent(0.25f);
            v.Capacity = v.Steam = 0.25f;
            Do(CommandKind.Board, _rover.Id);
            Do(CommandKind.TakeBattery, queue: true);
            Do(CommandKind.PlaceGenerator, v.Id, queue: true);
            Finish();
            Generator g = _sim.GeneratorOn(v);
            Assert.IsNotNull(g);
            float steam = v.Steam;
            Run(30);
            Assert.AreEqual(steam, v.Steam, 1e-5f, "a capped vent keeps its steam");

            Do(CommandKind.AttachBattery, g.Id);
            Finish();
            Run(60);
            Battery b = _sim.BatteriesIn(HolderKind.Generator, g.Id).Single();
            Assert.AreEqual(steam, b.Charge, 0.01f);
            Assert.AreEqual(1, b.Bars);
            Assert.IsFalse(v.Active);
            Assert.IsFalse(b.Charging);
        }

        [Test]
        public void OneGeneratorChargesSeveralBatteries()
        {
            Vent v = RoverVent(0.25f);
            v.Capacity = v.Steam = 3f;
            Do(CommandKind.Board, _rover.Id);
            for (int i = 0; i < 3; i++) Do(CommandKind.TakeBattery, queue: true);
            Do(CommandKind.PlaceGenerator, v.Id, queue: true);
            Finish();
            Generator g = _sim.GeneratorOn(v);
            for (int i = 0; i < 3; i++) Do(CommandKind.AttachBattery, g.Id, queue: true);
            Finish();
            Assert.AreEqual(3, Count<Battery>(HolderKind.Generator, g.Id));
            Do(CommandKind.PickUpGenerator, g.Id);
            Run(3);
            Assert.IsTrue(g.Deployed, "a generator with batteries attached stays put");
            Run(150);
            Assert.Greater(_sim.BatteriesIn(HolderKind.Generator, g.Id).Min(b => b.Charge), 0.9f);
        }

        [Test]
        public void UncappedVentsDieOutAndNewOnesOpen()
        {
            Run(Balance.VentLifetimeMax + 60);
            Assert.IsTrue(_sim.Vents.Take(14).All(v => !v.Active));
            Assert.GreaterOrEqual(_sim.Vents.Sum(v => v.Steam), Balance.BatteryCount * 0.9f);
        }

        // ---- Mining and crafting --------------------------------------------------------------------------

        [Test]
        public void MiningEmptiesTheDepositAndLeavesTheRover()
        {
            Do(CommandKind.Board, _rover.Id);
            Finish();
            Deposit d = _sim.Deposits.First(x => x.Ore == Ore.Iron);
            int amount = d.Amount;
            Do(CommandKind.Mine, d.Id);
            Finish();
            Assert.IsFalse(_pilot.InRover);
            Assert.AreEqual(amount, _me.Iron);
            Assert.AreEqual(0, d.Amount);
        }

        [Test]
        public void GeneratorsCostIronAndCopper()
        {
            Do(CommandKind.CraftGenerator);
            Finish();
            Assert.AreEqual(1, _sim.Generators.Count);
            _me.Iron = Balance.GeneratorIron;
            _me.Copper = Balance.GeneratorCopper;
            Do(CommandKind.CraftGenerator);
            Finish();
            Assert.AreEqual(2, _sim.Generators.Count);
            Assert.AreEqual(0, _me.Iron + _me.Copper);
        }

        // ---- Launch ---------------------------------------------------------------------------------------

        [Test]
        public void EarlyLaunchNeedsConfirmationThenMovesTheShip()
        {
            Do(CommandKind.Launch);
            Finish();
            Assert.AreEqual(Phase.Playing, _me.Ship.Phase);

            foreach (Battery b in _sim.Batteries) b.Charge = 0.8f;
            Vec2 from = _me.Ship.Pos;
            Do(CommandKind.Launch, confirmed: true);
            Finish();
            Assert.AreEqual(Phase.Hopping, _me.Ship.Phase);
            Run(Balance.HopSeconds + 1);
            Assert.AreEqual(Phase.Playing, _me.Ship.Phase);
            Assert.Greater(Vec2.Distance(from, _me.Ship.Pos), Balance.HopMinDistance - 1);
            Assert.IsTrue(_sim.Batteries.All(b => b.Charge == 0f));
            Assert.Less(Vec2.Distance(_pilot.Pos, _me.Ship.Pos), 20f);
            Assert.LessOrEqual(_me.Ship.Hull, Balance.StartingHull);
        }

        [Test]
        public void ReadyShipEscapes()
        {
            foreach (Battery b in _sim.Batteries) b.Charge = 1f;
            Assert.IsFalse(_sim.ShipReady(_me), "the hull still needs work");
            _me.Iron = 8;
            _me.Copper = 4;
            Do(CommandKind.RepairShip);
            Finish();
            Assert.IsTrue(_sim.ShipReady(_me));
            Do(CommandKind.Launch);
            Finish();
            Run(Balance.LaunchSeconds + 1);
            Assert.AreEqual(Phase.Won, _me.Ship.Phase);
        }

        [Test]
        public void AWholeGameCanBeWonWithOrdinaryCommands()
        {
            for (int seed = 100; seed < 112; seed++)
            {
                Start(seed);
                PlayToWin(seed);
            }
        }

        /// <summary>A simple bot that only uses commands a player has.</summary>
        private void PlayToWin(int seed)
        {
            int guard = 0;
            while (_me.Ship.Phase == Phase.Playing && guard++ < 400)
            {
                bool Try(CommandKind kind, int target = 0, bool confirmed = false)
                {
                    var c = new Command { Kind = kind, PlayerId = _pilot.PlayerId, TargetId = target, Confirmed = confirmed };
                    if (!_sim.CanDo(_pilot, c, out _)) return false;
                    _sim.Apply(c);
                    Finish(1000);
                    return true;
                }

                if (_rover.Health < 40 && _me.Iron > 0 && _me.Copper > 0) { Try(CommandKind.RepairRover, _rover.Id); continue; }
                Deposit Next(Ore ore) => _sim.Deposits.Where(d => d.Ore == ore && d.Amount > 0).OrderBy(d => Vec2.Distance(d.Pos, _pilot.Pos)).First();
                if (!_me.Ship.HullSound || _rover.Health < 40)
                {
                    if (_me.Iron >= 12 && _me.Copper >= 7) { Try(CommandKind.RepairShip); continue; }
                    if (!_pilot.InRover && !_rover.Wrecked) Try(CommandKind.Board, _rover.Id);
                    Try(CommandKind.Mine, Next(_me.Iron < 12 ? Ore.Iron : Ore.Copper).Id);
                    continue;
                }

                if (_sim.ShipReady(_me)) { Try(CommandKind.Launch); break; }
                if (!_pilot.InRover) { Try(CommandKind.Board, _rover.Id); continue; }
                int carried = Count<Battery>(HolderKind.Rover, _rover.Id);
                if (_sim.BatteriesIn(HolderKind.Rover, _rover.Id).Any(b => b.Full)) { Try(CommandKind.InstallBattery); continue; }
                Generator g = _sim.Generators[0];
                if (g.Deployed)
                {
                    List<Battery> plugged = _sim.BatteriesIn(HolderKind.Generator, g.Id).ToList();
                    if (plugged.Count > 0 && _sim.Find<Vent>(g.VentId).Active && plugged.Any(b => !b.Full)) { Run(10); continue; }
                    if (plugged.Count > 0) { Try(CommandKind.DetachBattery, g.Id); continue; }
                    if (carried > 0 && Try(CommandKind.AttachBattery, g.Id)) continue;
                    if (carried > 0) { Try(CommandKind.PickUpGenerator, g.Id); continue; }
                }
                if (carried == 0)
                {
                    for (int i = 0; i < 1 && _sim.BatteriesIn(HolderKind.Ship, _me.Ship.Id).Any(b => !b.Full); i++) Try(CommandKind.TakeBattery);
                    continue;
                }
                Vent v = _sim.Vents.Where(x => x.Active && _sim.Map.InMainRegion(x.Pos, true)).OrderBy(x => Vec2.Distance(x.Pos, _pilot.Pos)).FirstOrDefault();
                if (v == null) { Run(30); continue; }
                Try(CommandKind.PlaceGenerator, v.Id);
            }
            Run(Balance.LaunchSeconds + 1);
            Assert.AreEqual(Phase.Won, _me.Ship.Phase, $"seed {seed}: {_sim.BatteriesReady(_me)} batteries, hull {_me.Ship.Hull}, after {_sim.Time:0}s");
        }

        // ---- Wire format ----------------------------------------------------------------------------------

        [Test]
        public void CommandsSurviveARoundTrip()
        {
            var c = new Command { Kind = CommandKind.AttachBattery, PlayerId = 3, TargetId = 44, ItemId = 9, Point = new Vec2(1.5f, -2f), Queue = true, Confirmed = true };
            var stream = new MemoryStream();
            c.Write(new BinaryWriter(stream));
            stream.Position = 0;
            Command r = Command.Read(new BinaryReader(stream));
            Assert.AreEqual(c, r);
        }
    }
}
