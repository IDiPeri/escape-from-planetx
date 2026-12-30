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
        public void Order(CommandKind kind, Entity target = null, Vec2 point = default, bool queue = false, bool confirmed = false, int item = 0)
        {
            _session.Submit(new Command { Kind = kind, TargetId = target?.Id ?? 0, ItemId = item, Point = point, Queue = queue, Confirmed = confirmed });
        }

        /// <summary>
        /// Panel button: follows on from hands-on work already in progress, so pressing "Take battery" three times takes three.
        /// It interrupts plain walking or driving.
        /// </summary>
        public void OrderFromPanel(CommandKind kind, Entity target = null, int item = 0, bool confirmed = false)
        {
            Order last = Pilot.Orders.Last?.Value;
            bool busy = last != null && last.Command.Kind != CommandKind.Move && last.Command.Kind != CommandKind.MoveDirect;
            Order(kind, target, queue: busy, item: item, confirmed: confirmed);
        }

        public bool CanDo(CommandKind kind, Entity target, int item, out string reason) =>
            Sim.CanDo(Pilot, new Command { Kind = kind, PlayerId = _session.LocalPlayerId, TargetId = target?.Id ?? 0, ItemId = item, Confirmed = true }, out reason);

        private bool CanDo(CommandKind kind, Entity target) => CanDo(kind, target, 0, out _);

        public void ToggleRover()
        {
            if (Pilot.InRover) OrderFromPanel(CommandKind.Exit);
            else OrderFromPanel(CommandKind.Board, MyRover);
        }

        public void HandleInput(bool mouseOverWorld)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) Focus(Pilot);
            if (Input.GetKeyDown(KeyCode.Alpha2)) Focus(MyRover);
            if (Input.GetKeyDown(KeyCode.Alpha3)) Focus(Me.Ship);
            if (Input.GetKeyDown(KeyCode.B)) ToggleRover();
            if (Input.GetKeyDown(KeyCode.X)) Order(CommandKind.Stop);
            if (Input.GetKeyDown(KeyCode.G) && Pilot.InRover) DriveStraightArmed = !DriveStraightArmed;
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
                    Order(CommandKind.MoveDirect, point: straight, queue: shift);
                    _world.ShowOrder(straight, true);
                }
                return;
            }

            Entity hit = _world.Pick(ray);
            if (left)
            {
                Select(hit ?? Pilot);
                return;
            }

            if (hit != null && OrderFor(hit, shift))
            {
                _world.ShowOrder(hit.Pos, false);
                return;
            }
            if (_world.RaycastGround(ray, out Vec2 ground)) MoveTo(ground, shift);
        }

        public void MoveTo(Vec2 p, bool queue)
        {
            Order(CommandKind.Move, point: p, queue: queue);
            _world.ShowOrder(p, false);
        }

        public void Focus(Entity e)
        {
            if (e == null) return;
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
                        Order(CommandKind.DetachBattery, g, queue: queue, item: full.Id);
                        return true;
                    }
                    return !Sim.BatteriesIn(HolderKind.Generator, g.Id).Any() && !Sim.Find<Vent>(g.VentId).Active && Try(CommandKind.PickUpGenerator);
                case Generator _:
                    return Try(CommandKind.PickUpGenerator);
                case Battery b when b.Holder == HolderKind.Generator:
                    if (!CanDo(CommandKind.DetachBattery, Sim.Find(b.HolderId), b.Id, out _)) return false;
                    Order(CommandKind.DetachBattery, Sim.Find(b.HolderId), queue: queue, item: b.Id);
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
                Order(kind, target, queue: queue);
                return true;
            }
        }
    }
}
