using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace PlanetX.Core
{
    /// <summary>
    /// Writes down what one player does during a game, one CSV row per action, together with the situation at that moment.
    /// The purpose is to find steps that people keep repeating, so that the interface can do them in one go.
    /// It never contains player names. A failing disk silently ends the log, never the game.
    /// </summary>
    public sealed class ActionLog : IDisposable
    {
        public const string Header = "seconds,game_seconds,action,via,target,target_id,item_id,queued,pilot,batteries,full_batteries," +
            "generators,iron,copper,orders_waiting,distance,camera_distance,note";

        private readonly Simulation _sim;
        private readonly int _playerId;
        private readonly Func<Vec2> _cameraFocus;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private TextWriter _out;
        private bool _wasBusy;

        /// <param name="cameraFocus">Where the player is looking.</param>
        /// <param name="about">Goes into the first row: anything that helps to tell games apart.</param>
        public ActionLog(TextWriter output, Simulation sim, int playerId, Func<Vec2> cameraFocus, string about)
        {
            _out = output;
            _sim = sim;
            _playerId = playerId;
            _cameraFocus = cameraFocus;
            WriteLine(Header);
            Add("Start", "", note: about);
        }

        /// <summary>An order to the pilot.</summary>
        /// <param name="aimedAt">What was clicked, if the order itself has no target.</param>
        public void Order(Command c, string via, Entity aimedAt = null)
        {
            Entity target = _sim.Find(c.TargetId) ?? aimedAt;
            bool hasPoint = c.Kind == CommandKind.Move || c.Kind == CommandKind.MoveDirect;
            // Someone wanted to do something with this thing, but there was nothing to do.
            string note = aimedAt != null ? "nothing to do there, just moving" : c.Confirmed ? "confirmed" : "";
            Add(c.Kind.ToString(), via, target, c.ItemId, c.Queue, hasPoint ? c.Point : target?.Pos, note);
        }

        /// <summary>Anything else the player does: selecting, moving the camera, opening a menu.</summary>
        public void Action(string name, string via, Entity target = null, string note = "") => Add(name, via, target, at: target?.Pos, note: note);

        /// <summary>What the game told the player, including why it refused an order.</summary>
        public void Event(GameEvent e)
        {
            string text = e.Text;
            foreach (Player p in _sim.Players)
                if (p.Id != _playerId) text = text.Replace(p.Name, "player " + p.Id);
            Add("Event" + e.Kind, "game", at: e.Pos, note: text);
        }

        /// <summary>Call every frame. Notes the moment the pilot runs out of things to do, which shows how long people hesitate.</summary>
        public void Update()
        {
            bool busy = _sim.PlayerAstronaut(_playerId).Orders.Count > 0;
            if (_wasBusy && !busy) Add("OrdersDone", "game");
            _wasBusy = busy;
        }

        private void Add(string action, string via, Entity target = null, int itemId = 0, bool queued = false, Vec2? at = null, string note = "")
        {
            if (_out == null) return;
            Astronaut a = _sim.PlayerAstronaut(_playerId);
            Player me = _sim.FindPlayer(_playerId);
            HolderKind hands = a.InRover ? HolderKind.Rover : HolderKind.Astronaut;
            int holder = a.InRover ? a.RoverId : a.Id;
            WriteLine(string.Join(",",
                Number((float)_clock.Elapsed.TotalSeconds), Number(_sim.Time), action, via, Describe(target),
                target != null ? target.Id.ToString() : "", itemId != 0 ? itemId.ToString() : "", queued ? "yes" : "",
                a.InRover ? "rover" : "foot",
                _sim.BatteriesIn(hands, holder).Count().ToString(), _sim.BatteriesIn(hands, holder).Count(b => b.Full).ToString(),
                _sim.GeneratorsIn(hands, holder).Count().ToString(), me.Iron.ToString(), me.Copper.ToString(), a.Orders.Count.ToString(),
                at.HasValue ? Number(Vec2.Distance(a.Pos, at.Value)) : "", Number(Vec2.Distance(a.Pos, _cameraFocus())), Quote(note)));
        }

        private string Describe(Entity e)
        {
            if (e == null) return "";
            string name = e is Deposit d ? d.Ore + " deposit"
                : e is Battery b ? $"{(b.Full ? "Full" : b.Charge > 0 ? "Partly charged" : "Dead")} battery ({Place(b)})"
                : e is Generator g ? $"Generator ({Place(g)})"
                : e.GetType().Name;
            return e.OwnerId != 0 && e.OwnerId != _playerId ? "Other player's " + name.ToLowerInvariant() : name;
        }

        private static string Place(Item i)
        {
            switch (i.Holder)
            {
                case HolderKind.Astronaut: return "carried";
                case HolderKind.Ground: return "on the ground";
                default: return "in " + i.Holder.ToString().ToLowerInvariant();
            }
        }

        private static string Number(float value) => value.ToString("0.0", CultureInfo.InvariantCulture);

        private static string Quote(string s) => string.IsNullOrEmpty(s) ? "" : "\"" + s.Replace("\"", "\"\"").Replace('\n', ' ').Replace('\r', ' ') + "\"";

        private void WriteLine(string line)
        {
            if (_out == null) return;
            try
            {
                // People act a few times a second at most, so every row can go to disk at once and survive a crash.
                _out.WriteLine(line);
                _out.Flush();
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { Close(); }
        }

        private void Close()
        {
            TextWriter output = _out;
            _out = null;
            try { output?.Dispose(); }
            catch (IOException) { /* The disk is full or gone. Nothing left to save. */ }
        }

        public void Dispose()
        {
            if (_out == null) return;
            Player me = _sim.FindPlayer(_playerId);
            Add("End", "", note: $"{(me.Ship.Phase == Phase.Won ? "escaped" : "not escaped")}, {_sim.BatteriesReady(me)} of {Balance.BatteryCount} batteries ready, hull {me.Ship.Hull:0}%");
            Close();
        }
    }
}
