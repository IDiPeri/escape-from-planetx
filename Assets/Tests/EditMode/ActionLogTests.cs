using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using PlanetX.Core;

namespace PlanetX.Tests
{
    public class ActionLogTests
    {
        private Simulation _sim;
        private StringWriter _text;
        private ActionLog _log;

        [SetUp]
        public void SetUp()
        {
            _sim = new Simulation(3);
            _sim.AddPlayer("Robin");
            _sim.AddPlayer("Sam");
            _text = new StringWriter();
            _log = new ActionLog(_text, _sim, 1, () => _sim.PlayerAstronaut(1).Pos, "test, \"quoted\"");
        }

        private string[] Rows => _text.ToString().Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
        private string Last => Rows[Rows.Length - 1];
        // No test note contains a comma, so splitting is enough here.
        private string Column(string name) => Last.Split(',')[Array.IndexOf(ActionLog.Header.Split(','), name)];

        [Test]
        public void RowsDescribeTheActionAndTheSituation()
        {
            Assert.AreEqual(ActionLog.Header, Rows[0]);
            StringAssert.EndsWith("\"test, \"\"quoted\"\"\"", Rows[1]);

            Rover rover = _sim.PlayerRover(1);
            _log.Order(new Command { Kind = CommandKind.Board, TargetId = rover.Id, Queue = true }, "key");
            Assert.AreEqual("Board", Column("action"));
            Assert.AreEqual("key", Column("via"));
            Assert.AreEqual("Rover", Column("target"));
            Assert.AreEqual("yes", Column("queued"));
            Assert.AreEqual("foot", Column("pilot"));

            Battery b = _sim.Batteries.First(x => x.OwnerId == 1);
            b.Holder = HolderKind.Astronaut;
            b.HolderId = _sim.PlayerAstronaut(1).Id;
            b.Charge = 1f;
            _log.Action("Select", "left-click", b);
            Assert.AreEqual("Full battery (carried)", Column("target"));
            Assert.AreEqual("1", Column("full_batteries"));
            foreach (string row in Rows.Skip(2)) Assert.AreEqual(ActionLog.Header.Split(',').Length, row.Split(',').Length, row);
        }

        [Test]
        public void NamesOfPlayersAreLeftOut()
        {
            _log.Event(new GameEvent(EventKind.Warning, "This belongs to Sam.", default, 1));
            _log.Action("Select", "left-click", _sim.PlayerRover(2));
            _log.Dispose();
            StringAssert.Contains("belongs to player 2", _text.ToString());
            StringAssert.Contains("Other player's rover", _text.ToString());
            Assert.IsFalse(_text.ToString().Contains("Sam") || _text.ToString().Contains("Robin"));
        }

        [Test]
        public void NotesWhenThePilotRunsOutOfOrders()
        {
            _sim.Apply(new Command { Kind = CommandKind.Board, PlayerId = 1, TargetId = _sim.PlayerRover(1).Id });
            for (int i = 0; i < 400; i++) { _sim.Tick(); _log.Update(); }
            Assert.AreEqual(1, Rows.Count(r => r.Contains("OrdersDone")));
            Assert.AreEqual("rover", Column("pilot"));
        }

        [Test]
        public void AFullDiskDoesNotStopTheGame()
        {
            var log = new ActionLog(new BrokenWriter(), _sim, 1, () => default, "x");
            log.Action("Select", "left-click");
            log.Update();
            log.Dispose();
        }

        private sealed class BrokenWriter : StringWriter
        {
            public override void WriteLine(string value) => throw new IOException("disk full");
        }
    }
}
