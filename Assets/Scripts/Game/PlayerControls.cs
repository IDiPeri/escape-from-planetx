using System.Linq;
using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>Turns clicks and keys into selections and commands.</summary>
    public sealed class PlayerControls
    {
        private readonly IGameSession _session;
        private readonly WorldView _world;
        private readonly CameraRig _camera;

        /// <summary>Records what the player does. Null in the main menu.</summary>
        public ActionLog Log { get; set; }

        /// <summary>The next click on the ground is a "drive straight" order.</summary>
        public bool DriveStraightArmed { get; set; }

        public PlayerControls(IGameSession session, WorldView world, CameraRig rig)
        {
            _session = session;
            _world = world;
            _camera = rig;
            Select(Pilot);
        }

        private Simulation Sim => _session.Sim;
        public Astronaut Pilot => Sim.PlayerAstronaut(_session.LocalPlayerId);
        public Entity Selected => Sim.Find(_world.SelectedId);
        public Player Me => Sim.FindPlayer(_session.LocalPlayerId);
        public Rover MyRover => Sim.PlayerRover(_session.LocalPlayerId);

        public void Select(Entity e)
        {
            // While driving, the pilot is inside the rover and has no figure of their own to outline.
            if (e is Astronaut a && a.InRover) e = Sim.RoverOf(a);
            _world.SelectedId = e?.Id ?? 0;
        }

        /// <summary>Right-click style order: replaces whatever is going on unless <paramref name="queue"/> is set.</summary>
        /// <param name="via">How the player gave the order, for the log.</param>
        /// <param name="aimedAt">What they clicked, if the order does nothing with it.</param>
        private void Order(CommandKind kind, string via, Entity target = null, Vec2 point = default, bool queue = false, bool confirmed = false, int item = 0, Entity aimedAt = null)
        {
            var command = new Command { Kind = kind, TargetId = target?.Id ?? 0, ItemId = item, Point = point, Queue = queue, Confirmed = confirmed };
            Log?.Order(command, via, aimedAt);
            _session.Submit(command);
        }

        /// <summary>
        /// Panel button: follows on from hands-on work already in progress, so pressing "Take battery" three times takes three.
        /// It interrupts plain walking or driving.
        /// </summary>
        public void OrderFromPanel(CommandKind kind, Entity target = null, int item = 0, bool confirmed = false, string via = "panel")
        {
            Order last = Pilot.Orders.Last?.Value;
            bool busy = last != null && last.Command.Kind != CommandKind.Move && last.Command.Kind != CommandKind.MoveDirect;
            Order(kind, via, target, queue: busy, item: item, confirmed: confirmed);
        }

        public bool CanDo(CommandKind kind, Entity target, int item, out string reason) =>
            Sim.CanDo(Pilot, new Command { Kind = kind, PlayerId = _session.LocalPlayerId, TargetId = target?.Id ?? 0, ItemId = item, Confirmed = true }, out reason);

        private bool CanDo(CommandKind kind, Entity target) => CanDo(kind, target, 0, out _);

        private void ToggleRover()
        {
            if (Pilot.InRover) OrderFromPanel(CommandKind.Exit, via: "key");
            else OrderFromPanel(CommandKind.Board, MyRover, via: "key");
        }

        public void HandleInput(bool mouseOverWorld)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) Focus(Pilot, "key");
            if (Input.GetKeyDown(KeyCode.Alpha2)) Focus(MyRover, "key");
            if (Input.GetKeyDown(KeyCode.Alpha3)) Focus(Me.Ship, "key");
            if (Input.GetKeyDown(KeyCode.Home)) Log?.Action("ResetCamera", "key"); // the camera handles the key itself
            if (Input.GetKeyDown(KeyCode.B)) ToggleRover();
            if (Input.GetKeyDown(KeyCode.X)) Order(CommandKind.Stop, "key");
            if (Input.GetKeyDown(KeyCode.G) && Pilot.InRover)
            {
                DriveStraightArmed = !DriveStraightArmed;
                Log?.Action(DriveStraightArmed ? "ArmDriveStraight" : "DisarmDriveStraight", "key");
            }
            if (!Pilot.InRover) DriveStraightArmed = false;

            // Keep the selection on whatever the player now controls.
            if (Selected == Pilot && Pilot.InRover) Select(Pilot);
            if (!mouseOverWorld || Me.Ship.Phase != Phase.Playing) return;

            bool left = Input.GetMouseButtonDown(0), right = Input.GetMouseButtonDown(1);
            if (!left && !right) return;
            Ray ray = _camera.Camera.ScreenPointToRay(Input.mousePosition);
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            bool ctrl = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);

            if (DriveStraightArmed || right && ctrl)
            {
                bool cancel = DriveStraightArmed && right && !ctrl;
                DriveStraightArmed = false;
                if (!cancel && _world.RaycastGround(ray, out Vec2 straight))
                {
                    Order(CommandKind.MoveDirect, ctrl ? "ctrl-click" : "armed click", point: straight, queue: shift);
                    _world.ShowOrder(straight, true);
                }
                return;
            }

            Entity hit = _world.Pick(ray);
            if (left)
            {
                Select(hit ?? Pilot);
                Log?.Action("Select", "left-click", hit ?? Pilot, hit == null ? "clicked empty ground" : "");
                return;
            }

            if (hit != null && OrderFor(hit, shift))
            {
                _world.ShowOrder(hit.Pos, false);
                return;
            }
            if (_world.RaycastGround(ray, out Vec2 ground)) MoveTo(ground, shift, "right-click", hit);
        }

        public void MoveTo(Vec2 p, bool queue, string via, Entity aimedAt = null)
        {
            Order(CommandKind.Move, via, point: p, queue: queue, aimedAt: aimedAt);
            _world.ShowOrder(p, false);
        }

        /// <param name="via">How the player asked for it, or null if the game does this on its own.</param>
        public void Focus(Entity e, string via = null)
        {
            if (e == null) return;
            if (via != null) Log?.Action("Focus", via, e);
            Select(e);
            _camera.LookAt(e.Pos);
            Unit unit = e is Astronaut a && a.InRover ? Sim.RoverOf(a) : e as Unit;
            _camera.Following = unit;
        }

        /// <summary>The obvious thing to do with whatever was right-clicked. False means: just go there.</summary>
        private bool OrderFor(Entity target, bool queue)
        {
            switch (target)
            {
                case Vent _:
                    return Try(CommandKind.PlaceGenerator);
                case Generator g when g.Deployed:
                    if (Try(CommandKind.AttachBattery)) return true;
                    Battery full = Sim.BatteriesIn(HolderKind.Generator, g.Id).FirstOrDefault(b => b.Full);
                    if (full != null && CanDo(CommandKind.DetachBattery, g, full.Id, out _))
                    {
                        Order(CommandKind.DetachBattery, "right-click", g, queue: queue, item: full.Id);
                        return true;
                    }
                    return !Sim.BatteriesIn(HolderKind.Generator, g.Id).Any() && !Sim.Find<Vent>(g.VentId).Active && Try(CommandKind.PickUpGenerator);
                case Generator _:
                    return Try(CommandKind.PickUpGenerator);
                case Battery b when b.Holder == HolderKind.Generator:
                    if (!CanDo(CommandKind.DetachBattery, Sim.Find(b.HolderId), b.Id, out _)) return false;
                    Order(CommandKind.DetachBattery, "right-click", Sim.Find(b.HolderId), queue: queue, item: b.Id);
                    return true;
                case Battery _:
                    return Try(CommandKind.PickUpBattery);
                case Deposit _:
                    return Try(CommandKind.Mine);
                case Rover _:
                    return Try(CommandKind.Board);
                case Ship other when other.OwnerId != Pilot.PlayerId:
                    return false;
                case Ship _:
                    HolderKind holder = Pilot.InRover ? HolderKind.Rover : HolderKind.Astronaut;
                    int id = Pilot.InRover ? Pilot.RoverId : Pilot.Id;
                    return Sim.BatteriesIn(holder, id).Any(b => b.Full) && Try(CommandKind.InstallBattery);
                default:
                    return false;
            }

            bool Try(CommandKind kind)
            {
                if (!CanDo(kind, target)) return false;
                Order(kind, "right-click", target, queue: queue);
                return true;
            }
        }
    }
}
