using System;
using System.Linq;
using System.Net;
using System.Threading;
using NUnit.Framework;
using PlanetX.Net;

namespace PlanetX.Tests
{
    // These tests stay on the loopback address, so they never touch the real network or trigger a firewall prompt.
    public class LanDiscoveryTests
    {
        [Test]
        public void BeaconSurvivesARoundTrip()
        {
            var sent = new ServerBeacon { Name = "Crater Base", GamePort = 7777, Players = 1, MaxPlayers = 4, Seed = -5 };
            Assert.IsTrue(ServerBeacon.TryDecode(sent.Encode(), out ServerBeacon got));
            Assert.AreEqual(sent.ServerId, got.ServerId);
            Assert.AreEqual("Crater Base", got.Name);
            Assert.AreEqual(-5, got.Seed);
            Assert.IsTrue(got.Joinable);
        }

        [Test]
        public void GarbageIsIgnored()
        {
            byte[] good = new ServerBeacon().Encode();
            var random = new Random(1);
            Assert.IsFalse(ServerBeacon.TryDecode(null, out _));
            Assert.IsFalse(ServerBeacon.TryDecode(new byte[0], out _));
            for (int cut = 0; cut < good.Length; cut++) Assert.IsFalse(ServerBeacon.TryDecode(good.Take(cut).ToArray(), out _));
            for (int i = 0; i < 2000; i++)
            {
                byte[] bad = (byte[])good.Clone();
                for (int j = 0; j < 4; j++) bad[4 + random.Next(bad.Length - 4)] = (byte)random.Next(256);
                ServerBeacon.TryDecode(bad, out _); // must not throw
            }
        }

        [Test]
        public void NamesFromTheNetworkAreCleaned()
        {
            var b = new ServerBeacon { Name = "<b>Bad\n</b>" + new string('x', 100) };
            Assert.IsTrue(ServerBeacon.TryDecode(b.Encode(), out ServerBeacon got));
            Assert.IsFalse(got.Name.Contains("<") || got.Name.Contains("\n"));
            Assert.LessOrEqual(got.Name.Length, ServerBeacon.MaxNameLength);
        }

        [Test]
        public void BrowserFindsAServerAndForgetsItWhenItStops()
        {
            using (var browser = new LanBrowser(IPAddress.Loopback, 0))
            using (var announcer = new LanAnnouncer(new ServerBeacon { Name = "Here" }, new IPEndPoint(IPAddress.Loopback, browser.Port)))
            {
                for (int i = 0; i < 100 && browser.Servers.Count == 0; i++)
                {
                    announcer.Update(i);
                    Thread.Sleep(5);
                    browser.Update(0);
                }
                Assert.AreEqual("Here", browser.Servers.Single().Beacon.Name);
                Thread.Sleep(20);
                browser.Update(1);
                browser.Update(1 + LanBrowser.ExpirySeconds + 1);
                Assert.AreEqual(0, browser.Servers.Count);
            }
        }
    }
}
