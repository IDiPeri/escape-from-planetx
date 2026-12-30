using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using NUnit.Framework;
using PlanetX.Core;
using PlanetX.Net;

namespace PlanetX.Tests
{
    // A host and its clients in one process, connected over the loopback address.
    public class LanGameTests
    {
        private const float Frame = 0.05f;

        private sealed class Lan : IDisposable
        {
            public readonly LocalSession Session;
            public readonly LanHost Host;
            private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();
            // Game time runs faster than real time in these tests, but connections live in real time.
            private double Now => _clock.Elapsed.TotalSeconds;

            public Lan(int seed = 5)
            {
                Session = new LocalSession(seed, "Host");
                Host = new LanHost(Session, "Test", IPAddress.Loopback, 0);
            }

            public LanClient Connect(string name = "Guest", Guid? token = null) =>
                new LanClient(IPAddress.Loopback, Host.Port, name, token ?? Guid.NewGuid());

            public LanClient Join(string name = "Guest", Guid? token = null)
            {
                LanClient c = Connect(name, token);
                Until(() => c.State != ClientState.Connecting, c);
                Assert.AreEqual(ClientState.Playing, c.State, c.EndReason);
                return c;
            }

            public void Step(params LanClient[] clients)
            {
                Session.Advance(Frame);
                Host.Update(Now);
                foreach (LanClient c in clients) c.Advance(Frame);
            }

            public void Until(Func<bool> done, params LanClient[] clients)
            {
                for (int i = 0; i < 4000 && !done(); i++)
                {
                    Step(clients);
                    if (i % 10 == 9) Thread.Sleep(1);
                }
                Assert.IsTrue(done(), "did not happen in time");
            }

            /// <summary>Stops the game clock and lets everything in transit arrive.</summary>
            public void Settle(params LanClient[] clients)
            {
                Step(clients);
                Step(clients);
                for (int i = 0; i < 20; i++)
                {
                    Host.Update(Now);
                    foreach (LanClient c in clients) c.Advance(0f);
                    Thread.Sleep(1);
                }
            }

            public void Dispose() => Host.Dispose();
        }

        private static Astronaut Pilot(LanClient c) => c.Sim.PlayerAstronaut(c.LocalPlayerId);

        [Test]
        public void EveryoneLandsFarFromEveryOtherShip()
        {
            for (int seed = 0; seed < 40; seed++)
            {
                var sim = new Simulation(seed);
                for (int n = 1; n <= Balance.MaxPlayers; n++)
                {
                    Astronaut a = sim.AddPlayer("P" + n);
                    Ship mine = sim.ShipOf(a);
                    foreach (Ship other in sim.Ships.Where(s => s != mine))
                        Assert.GreaterOrEqual(Vec2.Distance(mine.Pos, other.Pos), n <= 3 ? Balance.JoinMinDistance : 45f, $"seed {seed}, player {n}");
                    Assert.IsTrue(sim.Map.InMainRegion(mine.Pos, true));
                    Assert.IsTrue(sim.Map.IsPassable(sim.PlayerRover(n).Pos, true), $"rover, seed {seed}, player {n}");
                    Assert.AreEqual(Balance.BatteryCount, sim.BatteriesIn(HolderKind.Ship, mine.Id).Count());
                    Assert.AreEqual(1, sim.Generators.Count(g => g.OwnerId == n));
                }
                Assert.GreaterOrEqual(sim.Vents.Sum(v => v.Steam), 4 * Balance.BatteryCount * 0.8f, "steam, seed " + seed);
            }
        }

        [Test]
        public void LandingPlacesAreRandom()
        {
            var places = Enumerable.Range(0, 5).Select(ticks =>
            {
                var sim = new Simulation(3);
                sim.AddPlayer("A");
                sim.Apply(new Command { Kind = CommandKind.Launch, Confirmed = true, PlayerId = 1 });
                for (int i = 0; i < ticks * 200; i++) sim.Tick();
                return sim.ShipOf(sim.AddPlayer("B")).Pos;
            }).ToList();
            Assert.Greater(places.Distinct().Count(), 1);
        }

        [Test]
        public void ClientMirrorsTheHost()
        {
            using (var lan = new Lan())
            using (LanClient c = lan.Join("Ana"))
            {
                Assert.AreEqual(2, lan.Host.Beacon.Players);
                Assert.AreEqual("Ana", lan.Session.Sim.FindPlayer(c.LocalPlayerId).Name);
                c.Submit(new Command { Kind = CommandKind.Board, TargetId = c.Sim.PlayerRover(c.LocalPlayerId).Id });
                lan.Until(() => Pilot(c).InRover, c);
                Vec2 start = Pilot(c).Pos;
                c.Submit(new Command { Kind = CommandKind.Move, Point = new Vec2(120, 120) });
                lan.Until(() => Vec2.Distance(Pilot(c).Pos, start) > 30f, c);
                lan.Settle(c);
                Assert.AreEqual(lan.Session.Sim.StateHash(), c.Sim.StateHash());
                Player here = c.Sim.FindPlayer(c.LocalPlayerId), there = lan.Session.Sim.FindPlayer(c.LocalPlayerId);
                Assert.IsTrue(here.Explored.Cells.SequenceEqual(there.Explored.Cells), "exploration");
                Assert.IsFalse(c.Sim.FindPlayer(1).Explored.Cells.Any(x => x), "other players' exploration stays private");
            }
        }

        [Test]
        public void UnitsMoveSmoothlyOnTheClient()
        {
            using (var lan = new Lan())
            using (LanClient c = lan.Join())
            {
                Rover rover = c.Sim.PlayerRover(c.LocalPlayerId);
                c.Submit(new Command { Kind = CommandKind.Board, TargetId = rover.Id });
                lan.Until(() => Pilot(c).InRover, c);
                c.Submit(new Command { Kind = CommandKind.Move, Point = new Vec2(120, 120) });
                Vec2 Shown() => Vec2.Lerp(rover.PrevPos, rover.Pos, c.Interpolation);
                Vec2 last = Shown();
                for (int i = 0; i < 100; i++)
                {
                    lan.Step(c);
                    Assert.Less(Vec2.Distance(last, Shown()), Balance.RoverSpeed * 0.25f, "jump in frame " + i);
                    last = Shown();
                    Thread.Sleep(1);
                }
            }
        }

        [Test]
        public void PlayersCannotTouchEachOthersThings()
        {
            using (var lan = new Lan())
            using (LanClient c = lan.Join())
            {
                Simulation sim = lan.Session.Sim;
                Astronaut guest = sim.PlayerAstronaut(c.LocalPlayerId);
                guest.Pos = sim.PlayerRover(1).Pos;
                Generator g = sim.Generators.First(x => x.OwnerId == 1);
                g.Holder = HolderKind.Ground;
                Battery b = sim.Batteries.First(x => x.OwnerId == 1);
                b.Holder = HolderKind.Ground;
                foreach (var (kind, target) in new[] { (CommandKind.Board, sim.PlayerRover(1).Id), (CommandKind.PickUpGenerator, g.Id), (CommandKind.PickUpBattery, b.Id),
                    (CommandKind.UnstowGenerator, sim.PlayerRover(1).Id), (CommandKind.RepairRover, sim.PlayerRover(1).Id), (CommandKind.Launch, sim.Ships[0].Id) })
                {
                    // Claiming to be somebody else must not help either.
                    c.Submit(new Command { Kind = kind, TargetId = target, PlayerId = 1, Confirmed = true });
                    for (int i = 0; i < 40; i++) lan.Step(c);
                    Assert.AreEqual(Phase.Playing, sim.Ships[0].Phase);
                    Assert.IsFalse(guest.InRover);
                    Assert.IsTrue(g.Holder == HolderKind.Ground && b.Holder == HolderKind.Ground, kind.ToString());
                }
                Assert.IsTrue(c.Events.Any(e => e.Text.Contains("belongs to Host")));
            }
        }

        [Test]
        public void EachShipFliesOnItsOwn()
        {
            using (var lan = new Lan())
            using (LanClient c = lan.Join("Ana"))
            {
                Simulation sim = lan.Session.Sim;
                Player ana = sim.FindPlayer(c.LocalPlayerId);
                foreach (Battery b in sim.Batteries.Where(b => b.OwnerId == ana.Id)) b.Charge = 1f;
                ana.Ship.Hull = 100f;
                c.Submit(new Command { Kind = CommandKind.Launch });
                lan.Until(() => c.Sim.FindPlayer(ana.Id).Ship.Phase == Phase.Won, c);
                Assert.AreEqual(Phase.Playing, sim.Ships[0].Phase);
                Assert.IsTrue(lan.Session.Events.Any(e => e.Text == "Ana has escaped from Planet X!"));
                lan.Until(() => c.Events.Any(e => e.Kind == EventKind.Victory && e.Text.StartsWith("You escaped")), c);

                // The host is still playing.
                lan.Session.Submit(new Command { Kind = CommandKind.Launch, Confirmed = true });
                lan.Until(() => c.Sim.Ships[0].Phase == Phase.Hopping, c);
                lan.Until(() => c.Sim.Ships[0].Phase == Phase.Playing, c);
            }
        }

        [Test]
        public void LeavingAndComingBackKeepsYourShip()
        {
            using (var lan = new Lan())
            {
                Guid token = Guid.NewGuid();
                LanClient c = lan.Join("Ana", token);
                int id = c.LocalPlayerId;
                Vec2 ship = c.Sim.FindPlayer(id).Ship.Pos;
                lan.Session.Sim.FindPlayer(id).Iron = 7;
                c.Dispose();
                lan.Until(() => !lan.Session.Sim.FindPlayer(id).Connected);
                Assert.AreEqual(1, lan.Host.Beacon.Players);

                using (LanClient again = lan.Join("Ana", token))
                {
                    Assert.AreEqual(id, again.LocalPlayerId);
                    Player me = again.Sim.FindPlayer(id);
                    Assert.AreEqual(ship, me.Ship.Pos);
                    Assert.AreEqual(7, me.Iron);
                    Assert.IsTrue(me.Explored.Knows(ship), "exploration comes back too");
                    Assert.AreEqual(2, lan.Session.Sim.Players.Count);
                }
            }
        }

        [Test]
        public void TwoCopiesOnOnePcAreTwoPlayers()
        {
            using (var lan = new Lan())
            {
                Guid token = Guid.NewGuid();
                using (LanClient a = lan.Join("Pilot", token))
                using (LanClient b = lan.Join("Pilot", token))
                {
                    Assert.AreNotEqual(a.LocalPlayerId, b.LocalPlayerId);
                    Assert.AreEqual("Pilot 2", lan.Session.Sim.FindPlayer(b.LocalPlayerId).Name);
                }
            }
        }

        [Test]
        public void FullGameRefusesUntilSomeoneLeaves()
        {
            using (var lan = new Lan())
            {
                LanClient[] guests = { lan.Join("A"), lan.Join("B"), lan.Join("C") };
                Assert.IsFalse(lan.Host.Beacon.Joinable);
                LanClient late = lan.Connect("D");
                lan.Until(() => late.State == ClientState.Ended, late);
                Assert.AreEqual("This game is full.", late.EndReason);

                int left = guests[1].LocalPlayerId;
                guests[1].Dispose();
                lan.Until(() => !lan.Session.Sim.FindPlayer(left).Connected);
                using (LanClient d = lan.Join("D"))
                {
                    Assert.AreEqual(Balance.MaxPlayers, lan.Session.Sim.Players.Count);
                    Assert.IsNull(lan.Session.Sim.FindPlayer(left));
                    Assert.IsFalse(lan.Session.Sim.Batteries.Any(b => b.OwnerId == left));
                }
                guests[0].Dispose();
                guests[2].Dispose();
            }
        }

        [Test]
        public void ClosingTheHostTellsThePlayers()
        {
            var lan = new Lan();
            LanClient c = lan.Join();
            // Something is still on its way to the host when it closes, and the player keeps sending.
            c.Submit(new Command { Kind = CommandKind.Stop });
            Thread.Sleep(20);
            lan.Dispose();
            Thread.Sleep(20);
            c.Submit(new Command { Kind = CommandKind.Stop });
            for (int i = 0; i < 200 && c.State != ClientState.Ended; i++) { c.Advance(Frame); Thread.Sleep(1); }
            Assert.AreEqual("The host has closed the game.", c.EndReason);

            var nobody = new LanClient(IPAddress.Loopback, lan.Host.Beacon.GamePort, "X", Guid.NewGuid());
            for (int i = 0; i < 1000 && nobody.State != ClientState.Ended; i++) { nobody.Advance(Frame); Thread.Sleep(5); }
            Assert.AreEqual(ClientState.Ended, nobody.State);
        }

        [Test]
        public void StrangersCannotUpsetTheHost()
        {
            using (var lan = new Lan())
            using (LanClient c = lan.Join())
            {
                var random = new Random(4);
                for (int n = 0; n < 40; n++)
                {
                    using (var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                    {
                        s.Connect(IPAddress.Loopback, lan.Host.Port);
                        var junk = new byte[random.Next(1, 300)];
                        random.NextBytes(junk);
                        // Half of them look like a proper message with nonsense inside.
                        if (n % 2 == 0 && junk.Length > 5)
                        {
                            BitConverter.GetBytes(junk.Length - 4).CopyTo(junk, 0);
                            junk[4] = (byte)(1 + n % 8);
                        }
                        s.Send(junk);
                        for (int i = 0; i < 3; i++) lan.Step(c);
                    }
                }
                // Nonsense from a player who did join.
                for (int n = 0; n < 200; n++)
                    c.Submit(new Command { Kind = (CommandKind)random.Next(256), TargetId = random.Next(-5, 400), ItemId = random.Next(-5, 400), Point = new Vec2(float.PositiveInfinity, float.NaN), Queue = n % 2 == 0 });
                for (int i = 0; i < 200; i++) lan.Step(c);
                Assert.AreEqual(ClientState.Playing, c.State);
                Assert.AreEqual(2, lan.Session.Sim.Players.Count(p => p.Connected));
            }
        }

        [Test]
        public void DamagedSnapshotsAreRejectedCleanly()
        {
            var sim = new Simulation(9);
            sim.AddPlayer("A");
            var stream = new MemoryStream();
            sim.WriteState(new BinaryWriter(stream), 1, true);
            byte[] good = stream.ToArray();
            Assert.Less(good.Length, 32 * 1024);
            var copy = new Simulation(9);
            copy.ReadState(new BinaryReader(new MemoryStream(good)), 1, 0f);
            Assert.AreEqual(sim.StateHash(), copy.StateHash());
            for (int cut = 0; cut < good.Length; cut += 97)
            {
                try { new Simulation(9).ReadState(new BinaryReader(new MemoryStream(good, 0, cut)), 1, 0f); }
                catch (Exception e) when (e is IOException || e is ArgumentException || e is FormatException) { continue; }
                Assert.Fail("accepted a snapshot cut at " + cut);
            }
        }
    }
}
