using System.Collections.Generic;
using PlanetX.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlanetX.Game
{
    /// <summary>Draws one simulation. It reads state and never changes it.</summary>
    public sealed class WorldView : MonoBehaviour
    {
        /// <summary>One visible object and what is needed to click it.</summary>
        public sealed class View
        {
            public Entity Entity;
            public Transform Root;
            public Vector3 PickCentre;
            public float PickRadius;
            public bool Pickable;
            public Renderer[] Bars;
            public Transform Extra;
            public ParticleSystem Particles;
            public Light Light;
            public Transform CrashSite;
            public PilotRig Pilot;
            /// <summary>How far the pilot is drawn from where the simulation has them, to get close to what they mine.</summary>
            public Vector2 Shift;
            public float Heading;
        }

        /// <summary>From the pilot to the middle of a deposit while the pickaxe is in use.</summary>
        private const float MiningDistance = 1.7f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int FogId = Shader.PropertyToID("_PXFog");
        private static readonly int SunShadeId = Shader.PropertyToID("_PXSunShade");
        private static readonly int ExtentId = Shader.PropertyToID("_PXExtent");

        private readonly Dictionary<int, View> _views = new Dictionary<int, View>();
        private readonly List<Object> _owned = new List<Object>(); // meshes, materials and textures to free
        private readonly List<Light> _lights = new List<Light>();
        private readonly List<int> _gone = new List<int>();
        private MaterialPropertyBlock _block;

        private IGameSession _session;
        private Simulation _sim;
        private Transform _camera;
        private Material _solid, _machine, _suit, _shipHull, _plant, _ground, _rock, _cliff, _ore, _steam, _glow, _ring;
        private readonly Dictionary<string, Mesh> _playerMeshes = new Dictionary<string, Mesh>();
        private Mesh _turbineMesh, _crashMesh, _ventMesh, _ironMesh, _copperMesh, _rockMesh, _quadMesh;
        private readonly Mesh[] _barMeshes = new Mesh[5];
        private Texture2D _fog;
        private Color32[] _fogPixels;
        private int _fogVersion = -1;
        private GroundRing _selection, _orderMark;
        private float _orderMarkTime = -10f;
        private Vec2 _orderMarkPos;
        private Color _orderMarkColor;

        /// <summary>Every lamp in the world, lit or not. Some may have been destroyed.</summary>
        public IReadOnlyList<Light> Lights => _lights;
        public IEnumerable<View> Views => _views.Values;
        private Player Me => _sim.FindPlayer(_session.LocalPlayerId);
        /// <summary>Entity id to outline, or 0.</summary>
        public int SelectedId { get; set; }

        public static WorldView Create(IGameSession session, Transform cameraTransform)
        {
            var view = new GameObject("World").AddComponent<WorldView>();
            view.Build(session, cameraTransform);
            return view;
        }

        private T Own<T>(T asset) where T : Object
        {
            _owned.Add(asset);
            return asset;
        }

        private void Build(IGameSession session, Transform cameraTransform)
        {
            _session = session;
            _sim = session.Sim;
            _camera = cameraTransform;
            _block = new MaterialPropertyBlock();

            var solidShader = Resources.Load<Shader>("Shaders/PlanetXSolid");
            var fxShader = Resources.Load<Shader>("Shaders/PlanetXFx");
            _solid = Own(new Material(solidShader) { name = "Solid" });
            _machine = Own(MachineArt.Material("Machine", 1.1f, 0f));
            _suit = Own(MachineArt.Material("Suit", 0.55f, 0f));
            _plant = Own(SurfaceArt.Plant());
            _shipHull = Own(MachineArt.Material("Ship", 2.4f, 4.2f));
            _ground = Own(SurfaceArt.Ground());
            _rock = Own(SurfaceArt.Rock("Rock", Palette.Rock));
            _cliff = Own(SurfaceArt.Rock("Cliff", Palette.CliffFace));
            _ore = Own(SurfaceArt.Rock("Ore", Color.white)); // vents, deposits and loose rocks bring their own colours
            _ore.SetFloat("_Dust", 0.15f);
            _ore.SetFloat("_Gloss", 0.2f);
            _glow = Own(new Material(fxShader) { name = "Glow" });
            _steam = Own(new Material(fxShader) { name = "Steam" });
            _steam.SetFloat("_Dst", 10f);
            _ring = Own(new Material(fxShader) { name = "Ring" });
            _ring.SetFloat("_Soft", 0f);
            _ring.SetFloat("_Dst", 10f);

            _turbineMesh = Own(MachineArt.Build("Turbine", Palette.Trim));
            _crashMesh = Own(Models.CrashSite());
            for (int i = 0; i < 5; i++) _barMeshes[i] = Own(Models.BatteryBar(i));
            _ventMesh = Own(Models.Vent());
            _ironMesh = Own(Models.Deposit(Ore.Iron));
            _copperMesh = Own(Models.Deposit(Ore.Copper));
            _rockMesh = Own(Models.Rock());
            _quadMesh = Own(Models.Quad());

            BuildFog();
            var grid = new SurfaceGrid(_sim.Map);
            Shader.SetGlobalTexture(SunShadeId, Own(grid.SunShade(SurfaceLighting.TowardsSun)));
            for (int z = 0; z < TerrainBuilder.ChunksPerSide; z++)
                for (int x = 0; x < TerrainBuilder.ChunksPerSide; x++)
                    Part("Ground", Own(TerrainBuilder.Ground(grid, x, z)), _ground, transform);
            SurfaceScatter.Create(_sim.Map, transform, _camera, _rock, _cliff, _plant);

            _selection = new GroundRing(Part("Selection", null, _ring, transform), Own(new Mesh { name = "Selection" }));
            _orderMark = new GroundRing(Part("Order", null, _ring, transform), Own(new Mesh { name = "Order" }));
            Refresh();
        }

        private void OnDestroy()
        {
            foreach (Object o in _owned) Destroy(o);
        }

        private Renderer Part(string partName, Mesh mesh, Material material, Transform parent)
        {
            var go = new GameObject(partName);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            if (material == _glow || material == _ring)
            {
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
            }
            return r;
        }

        // ---- Fog of the unknown --------------------------------------------------------------------------

        private void BuildFog()
        {
            _fog = Own(new Texture2D(WorldMap.Size, WorldMap.Size, TextureFormat.RGBA32, false, true) { name = "Explored", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear });
            _fogPixels = new Color32[WorldMap.Size * WorldMap.Size];
            Shader.SetGlobalTexture(FogId, _fog);
            Shader.SetGlobalFloat(ExtentId, WorldMap.Extent);
        }

        private void RefreshFog()
        {
            Exploration explored = Me.Explored;
            if (_fogVersion == explored.Version) return;
            _fogVersion = explored.Version;
            for (int i = 0; i < _fogPixels.Length; i++)
                _fogPixels[i] = explored.Cells[i] ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 255);
            _fog.SetPixels32(_fogPixels);
            _fog.Apply(false);
        }

        // ---- Building views ------------------------------------------------------------------------------

        /// <summary>A mesh in its owner's colour, made in Blender. Players with the same colour share it.</summary>
        private Mesh PlayerMesh(string meshName, Entity owned)
        {
            Color trim = Palette.OfPlayer(owned.OwnerId);
            string key = meshName + trim;
            if (!_playerMeshes.TryGetValue(key, out Mesh mesh)) _playerMeshes[key] = mesh = Own(MachineArt.Build(meshName, trim));
            return mesh;
        }

        private View BuildShip(Ship ship)
        {
            View view = Add(ship, "Ship", PlayerMesh("Ship", ship), 4.2f, _shipHull);
            view.CrashSite = Part("Crash site", _crashMesh, _ore, transform).transform;
            var flame = new GameObject("Engine");
            flame.transform.SetParent(view.Root, false);
            flame.transform.localPosition = new Vector3(0, 0.3f, 0);
            flame.transform.localRotation = Quaternion.Euler(90, 0, 0);
            view.Particles = MakeParticles(flame, _glow, new Color(1f, 0.62f, 0.25f, 0.5f), 0.9f, 14f, 2.4f, 0.9f, 10f);
            Light glow = new GameObject("Engine light").AddComponent<Light>();
            glow.transform.SetParent(view.Root, false);
            glow.transform.localPosition = new Vector3(0, -1f, 0);
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.6f, 0.3f);
            glow.range = 30f;
            glow.intensity = 0f;
            SurfaceLighting.CastSoftShadows(glow, 0.8f, LightShadowResolution.Medium);
            _lights.Add(glow);
            view.Light = glow;

            // The lamp above the door keeps burning and shows where home is.
            Light door = new GameObject("Door lamp").AddComponent<Light>();
            door.transform.SetParent(view.Root, false);
            door.transform.localPosition = new Vector3(0, 4.5f, 2.45f);
            door.transform.localRotation = Quaternion.Euler(68f, 0, 0);
            door.type = LightType.Spot;
            door.spotAngle = 82f;
            door.range = 12f;
            door.intensity = 1.9f;
            door.color = Palette.Lamp;
            SurfaceLighting.CastSoftShadows(door, 0.85f, LightShadowResolution.Medium);
            _lights.Add(door);
            return view;
        }

        private View Add(Entity entity, string viewName, Mesh mesh, float pickRadius, Material material = null)
        {
            Renderer r = Part(viewName, mesh, material ? material : _solid, transform);
            var view = new View { Entity = entity, Root = r.transform, PickRadius = pickRadius };
            _views[entity.Id] = view;
            return view;
        }

        private View Ensure(Entity e)
        {
            if (_views.TryGetValue(e.Id, out View view)) return view;
            switch (e)
            {
                case Ship ship:
                    return BuildShip(ship);
                case Astronaut _:
                    view = Add(e, "Astronaut", null, 1.3f);
                    view.Pilot = new PilotRig(view.Root, (part, parent) => Part(part, PlayerMesh(part, e), _suit, parent).transform);
                    var chips = new GameObject("Chips");
                    chips.transform.SetParent(view.Root, false);
                    chips.transform.localRotation = Quaternion.Euler(-90, 0, 0);
                    view.Particles = MakeParticles(chips, _glow, new Color(1f, 0.72f, 0.38f, 0.9f), 0.45f, 3.2f, 0.07f, 0.04f, 48f);
                    ParticleSystem.MainModule fall = view.Particles.main;
                    fall.gravityModifier = 0.9f;
                    return view;
                case Rover _:
                    view = Add(e, "Rover", PlayerMesh("Rover", e), 2.2f, _machine);
                    var lamp = new GameObject("Headlight").AddComponent<Light>();
                    lamp.transform.SetParent(view.Root, false);
                    lamp.transform.localPosition = new Vector3(0, 1.3f, 2.2f);
                    lamp.transform.localRotation = Quaternion.Euler(14, 0, 0);
                    lamp.type = LightType.Spot;
                    lamp.spotAngle = 75f;
                    lamp.range = 26f;
                    lamp.intensity = 2.2f;
                    lamp.color = Palette.Lamp;
                    SurfaceLighting.CastSoftShadows(lamp, 0.9f, LightShadowResolution.High);
                    _lights.Add(lamp);
                    view.Extra = lamp.transform;
                    return view;
                case Generator _:
                    view = Add(e, "Generator", PlayerMesh("Generator", e), 1.5f, _machine);
                    view.Extra = Part("Turbine", _turbineMesh, _machine, view.Root).transform;
                    return view;
                case Battery _:
                    view = Add(e, "Battery", PlayerMesh("Battery", e), 0.75f, _machine);
                    view.Bars = new Renderer[5];
                    for (int i = 0; i < 5; i++) view.Bars[i] = Part("Bar", _barMeshes[i], _solid, view.Root);
                    Renderer halo = Part("Halo", _quadMesh, _glow, view.Root);
                    halo.transform.localPosition = new Vector3(0, 0.55f, 0);
                    halo.transform.localScale = Vector3.one * 3.4f;
                    view.Extra = halo.transform;
                    // In front of the charge bars, so it lights the ground there and the machine casts a shadow.
                    Light charge = new GameObject("Charge light").AddComponent<Light>();
                    charge.transform.SetParent(view.Root, false);
                    charge.transform.localPosition = new Vector3(0, 0.75f, 0.7f);
                    charge.type = LightType.Point;
                    charge.range = 9f;
                    charge.enabled = false;
                    SurfaceLighting.CastSoftShadows(charge, 0.85f, LightShadowResolution.Low);
                    _lights.Add(charge);
                    view.Light = charge;
                    return view;
                case Vent v:
                    view = Add(e, "Vent", _ventMesh, 1.5f, _ore);
                    float size = 0.75f + 0.25f * v.Capacity;
                    view.Root.localScale = Vector3.one * size;
                    var steam = new GameObject("Steam");
                    steam.transform.SetParent(view.Root, false);
                    steam.transform.localRotation = Quaternion.Euler(-90, 0, 0);
                    view.Particles = MakeParticles(steam, _steam, Palette.Steam, 3.2f, 2.6f, 2.0f * size, 0.35f, 8f);
                    return view;
                case Deposit d:
                    return Add(e, "Deposit", d.Ore == Ore.Iron ? _ironMesh : _copperMesh, 1.4f, _ore);
                default:
                    view = Add(e, "Rock", _rockMesh, 0.6f, _ore);
                    view.Root.localScale = Vector3.one * ((Rock)e).Scale;
                    view.Root.localRotation = Quaternion.Euler(0, e.Id * 67f, 0);
                    return view;
            }
        }

        private static ParticleSystem MakeParticles(GameObject go, Material material, Color color, float lifetime, float speed, float size, float radius, float angle)
        {
            var ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.7f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.7f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 400;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = angle;
            shape.radius = radius;
            ParticleSystem.SizeOverLifetimeModule grow = ps.sizeOverLifetime;
            grow.enabled = true;
            grow.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.35f, 1f, 1.5f));
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        // ---- Every frame ---------------------------------------------------------------------------------

        /// <summary>Marks the spot an order was given for.</summary>
        public void ShowOrder(Vec2 pos, bool dangerous)
        {
            _orderMarkPos = pos;
            _orderMarkTime = Time.time;
            _orderMarkColor = dangerous ? Palette.DangerMark : Palette.OrderMark;
        }

        public Vector3 GroundPoint(Vec2 p) => new Vector3(p.X, _sim.Map.HeightAt(p), p.Z);

        /// <summary>Where a unit is being drawn right now, between two ticks.</summary>
        public Vec2 SmoothPosition(Unit u) => Vec2.Lerp(u.PrevPos, u.Pos, _session.Interpolation);

        public void Refresh()
        {
            RefreshFog();
            RemoveMissing();
            foreach (Ship s in _sim.Ships) RefreshShip(s);
            foreach (Rover r in _sim.Rovers) RefreshRover(r);
            foreach (Astronaut a in _sim.Astronauts) RefreshAstronaut(a);
            foreach (Vent v in _sim.Vents) RefreshVent(v);
            foreach (Deposit d in _sim.Deposits) RefreshDeposit(d);
            foreach (Rock r in _sim.Rocks)
            {
                View view = Ensure(r);
                SetVisible(view, Me.Explored.Knows(r.Pos), false);
                view.Root.position = GroundPoint(r.Pos);
            }
            foreach (Generator g in _sim.Generators) RefreshGenerator(g);
            foreach (Battery b in _sim.Batteries) RefreshBattery(b);
            RefreshRings();
        }

        private void RemoveMissing()
        {
            _gone.Clear();
            foreach (KeyValuePair<int, View> pair in _views)
                if (_sim.Find(pair.Key) == null) _gone.Add(pair.Key);
            foreach (int id in _gone)
            {
                Destroy(_views[id].Root.gameObject);
                if (_views[id].CrashSite != null) Destroy(_views[id].CrashSite.gameObject);
                _views.Remove(id);
            }
        }

        private static void SetVisible(View view, bool visible, bool pickable)
        {
            if (view.Root.gameObject.activeSelf != visible) view.Root.gameObject.SetActive(visible);
            view.Pickable = visible && pickable;
        }

        /// <summary>Our own things are always visible, other players' only on ground we have explored.</summary>
        private bool Seen(Entity e, Vec2 pos) => e.OwnerId == _session.LocalPlayerId || Me.Explored.Knows(pos);

        /// <summary>A timer from the simulation, smoothed between two known states.</summary>
        private float Smooth(float time) => Mathf.Max(0f, time - _session.StepSeconds * (1f - _session.Interpolation));

        private void RefreshShip(Ship ship)
        {
            View view = Ensure(ship);
            float t = Smooth(ship.PhaseTime);
            Vec2 pos = ship.Pos;
            float altitude = 0, thrust = 0;
            // The worse the hull, the more the ship leans.
            float lean = Mathf.Lerp(0f, 22f, 1f - ship.Hull / 100f);
            switch (ship.Phase)
            {
                case Phase.Launching:
                    altitude = 1.6f * Mathf.Pow(Mathf.Max(0, t - 1.5f), 2.4f);
                    thrust = 1;
                    break;
                case Phase.Won:
                    altitude = 1000;
                    break;
                case Phase.Hopping:
                    float f = Mathf.Clamp01(t / Balance.HopSeconds);
                    float across = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.2f, 0.85f, f));
                    pos = Vec2.Lerp(ship.HopFrom, ship.HopTo, across);
                    altitude = 38f * Mathf.Sin(Mathf.PI * f);
                    lean = Mathf.Lerp(lean, 0, f * 4f) + 14f * Mathf.Sin(f * 23f) * Mathf.Sin(Mathf.PI * f); // sputtering
                    thrust = f < 0.55f ? 1f : 0.35f;
                    break;
            }

            bool visible = ship.Phase != Phase.Won && Seen(ship, pos);
            SetVisible(view, visible, ship.Phase == Phase.Playing);
            view.CrashSite.gameObject.SetActive(Seen(ship, ship.Pos));
            view.Root.position = GroundPoint(pos) + new Vector3(0, altitude - lean * 0.02f, 0);
            view.Root.rotation = Quaternion.Euler(0, ship.Heading, 0) * Quaternion.Euler(lean, 0, 0);
            view.PickCentre = view.Root.position + Vector3.up * 4f;
            view.CrashSite.position = GroundPoint(ship.Pos);
            ParticleSystem.EmissionModule emission = view.Particles.emission;
            emission.rateOverTime = thrust * 160f;
            view.Light.intensity = thrust * 4f;
            view.Light.enabled = thrust > 0f;
        }

        private bool AboardShip(Unit u)
        {
            Ship ship = _sim.FindPlayer(u.OwnerId).Ship;
            return ship.Phase != Phase.Playing && (u is Astronaut || ship.RoverAboard);
        }

        private void RefreshAstronaut(Astronaut a)
        {
            View view = Ensure(a);
            bool visible = !a.InRover && !AboardShip(a) && Seen(a, a.Pos);
            SetVisible(view, visible, visible);
            Vector3 ground = GroundPoint(SmoothPosition(a));
            bool walking = Vec2.Distance(a.Pos, a.PrevPos) > 0.01f;
            bool working = !walking && a.Current != null && a.Current.Work > 0;
            bool mining = working && a.Current.Command.Kind == CommandKind.Mine;

            // Work is done from up to a few metres away. Show the pilot facing it, and at arm's length from ore.
            float heading = Mathf.LerpAngle(a.PrevHeading, a.Heading, _session.Interpolation);
            var shift = Vector2.zero;
            Entity target = working ? _sim.Find(a.Current.Command.TargetId) : null;
            if (target != null)
            {
                var to = new Vector2(target.Pos.X - a.Pos.X, target.Pos.Z - a.Pos.Z);
                if (to.sqrMagnitude > 0.01f) heading = Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg;
                if (mining) shift = to.normalized * Mathf.Max(0f, to.magnitude - MiningDistance);
            }
            bool stepping = (view.Shift - shift).sqrMagnitude > 0.001f;
            view.Shift = visible ? Vector2.MoveTowards(view.Shift, shift, Balance.WalkSpeed * 0.6f * Time.deltaTime) : shift;
            view.Heading = visible ? Mathf.MoveTowardsAngle(view.Heading, heading, 720f * Time.deltaTime) : heading;
            view.Root.position = GroundPoint(new Vec2(ground.x + view.Shift.x, ground.z + view.Shift.y));
            view.Root.rotation = Quaternion.Euler(0, view.Heading, 0);
            view.PickCentre = view.Root.position + Vector3.up;
            if (!visible) return;

            bool hit = view.Pilot.Pose(new PilotRig.State
            {
                Walking = walking || stepping,
                Working = working,
                Mining = mining && !stepping,
                Work = working ? Smooth(a.Current.Work) : 0f,
                CarryRight = Holds(a, _sim.Batteries),
                CarryLeft = Holds(a, _sim.Generators),
                Time = Time.time,
                DeltaTime = Time.deltaTime
            }, p => _sim.Map.HeightAt(new Vec2(p.x, p.z)));
            if (!hit) return;
            view.Particles.transform.position = view.Pilot.Point + Vector3.up * 0.12f;
            view.Particles.Emit(14);
        }

        private static bool Holds(Astronaut a, IEnumerable<Item> items)
        {
            foreach (Item item in items)
                if (item.HeldBy(HolderKind.Astronaut, a.Id)) return true;
            return false;
        }

        private void RefreshRover(Rover r)
        {
            View view = Ensure(r);
            SetVisible(view, !AboardShip(r) && Seen(r, r.Pos), true);
            Vec2 pos = SmoothPosition(r);
            float heading = Mathf.LerpAngle(r.PrevHeading, r.Heading, _session.Interpolation);
            Quaternion facing;
            Vector3 root = GroundPoint(pos);
            if (r.Falling)
            {
                float t = Mathf.Clamp01(Smooth(r.FallTime) / Balance.FallSeconds);
                float y = Mathf.Lerp(_sim.Map.HeightAt(r.FallFrom), _sim.Map.HeightAt(r.FallTo), t * t);
                root.y = Mathf.Max(root.y, y);
                facing = Quaternion.Euler(0, heading, 0) * Quaternion.Euler(Mathf.Sin(t * Mathf.PI) * 70f, 0, Mathf.Sin(t * Mathf.PI * 2f) * 35f);
            }
            else
            {
                // Lean with the ground, measured under the four corners.
                Vec2 forward = Vec2.FromHeading(heading), right = Vec2.FromHeading(heading + 90f);
                Vector3 front = GroundPoint(pos + forward * 1.6f), back = GroundPoint(pos - forward * 1.6f);
                Vector3 rightSide = GroundPoint(pos + right * 1.2f), leftSide = GroundPoint(pos - right * 1.2f);
                Vector3 up = Vector3.Cross(front - back, rightSide - leftSide);
                facing = Quaternion.LookRotation(front - back, up);
                root.y = Mathf.Max(root.y, (front.y + back.y) / 2f);
            }
            view.Root.position = root;
            view.Root.rotation = facing;
            view.PickCentre = root + Vector3.up;
            bool lit = r.DriverId != 0 && !r.Wrecked;
            if (view.Extra.gameObject.activeSelf != lit) view.Extra.gameObject.SetActive(lit);
        }

        private void RefreshVent(Vent v)
        {
            View view = Ensure(v);
            bool known = Me.Explored.Knows(v.Pos);
            SetVisible(view, known, known);
            view.Root.position = GroundPoint(v.Pos);
            view.PickCentre = view.Root.position + Vector3.up * 0.4f;
            ParticleSystem.EmissionModule emission = view.Particles.emission;
            // Steam thins out as the vent empties, and a generator catches nearly all of it.
            float strength = v.Active ? 0.35f + 0.65f * v.Steam / v.Capacity : 0f;
            emission.rateOverTime = strength * (_sim.GeneratorOn(v) != null ? 2.5f : 12f + 5f * v.Capacity);
        }

        private void RefreshDeposit(Deposit d)
        {
            View view = Ensure(d);
            bool visible = Me.Explored.Knows(d.Pos) && d.Amount > 0;
            SetVisible(view, visible, visible);
            view.Root.position = GroundPoint(d.Pos);
            view.Root.localScale = Vector3.one * (0.7f + 0.6f * d.Amount / Mathf.Max(1, d.InitialAmount));
            view.PickCentre = view.Root.position + Vector3.up * 0.4f;
        }

        private void RefreshGenerator(Generator g)
        {
            View view = Ensure(g);
            bool standing = g.Holder == HolderKind.Ground || g.Holder == HolderKind.Vent;
            SetVisible(view, standing ? Seen(g, g.Pos) : HolderVisible(g), standing);
            if (standing)
            {
                view.Root.position = GroundPoint(g.Pos);
                view.Root.rotation = Quaternion.identity;
                view.Root.localScale = Vector3.one;
            }
            else
            {
                Carry(view, g, SlotOf(g), Models.RoverGeneratorSlots, 0.28f);
            }
            view.PickCentre = view.Root.position + Vector3.up * 0.8f;

            Vent vent = g.Deployed ? _sim.Find<Vent>(g.VentId) : null;
            bool working = false;
            foreach (Battery b in _sim.BatteriesIn(HolderKind.Generator, g.Id)) working |= b.Charging;
            float speed = vent == null || !vent.Active ? 0f : working ? 420f : 50f;
            view.Extra.Rotate(0, speed * Time.deltaTime, 0, Space.Self);
        }

        private void RefreshBattery(Battery b)
        {
            View view = Ensure(b);
            bool plugged = b.Holder == HolderKind.Generator;
            bool standing = plugged || b.Holder == HolderKind.Ground;
            SetVisible(view, standing ? Seen(b, b.Pos) : HolderVisible(b), standing);
            if (!view.Root.gameObject.activeSelf) return;

            if (plugged)
            {
                Generator g = _sim.Find<Generator>(b.HolderId);
                Vector3 offset = Models.GeneratorSlot(SlotOf(b));
                Vector3 p = GroundPoint(g.Pos) + offset;
                p.y = Mathf.Max(p.y, _sim.Map.HeightAt(new Vec2(p.x, p.z)) + 0.05f);
                view.Root.position = p;
                view.Root.rotation = Quaternion.LookRotation(new Vector3(offset.x, 0, offset.z));
                view.Root.localScale = Vector3.one * 1.25f;
            }
            else if (standing)
            {
                view.Root.position = GroundPoint(b.Pos);
                view.Root.rotation = Quaternion.identity;
                view.Root.localScale = Vector3.one * 1.25f;
            }
            else
            {
                Carry(view, b, SlotOf(b), Models.RoverBatterySlots, 0.85f);
            }
            view.PickCentre = view.Root.position + Vector3.up * 0.5f;

            // Energy flowing in makes the whole battery pulse, and the fuller it is the brighter it gets.
            Color energy = b.Bars <= 1 && !b.Full ? Palette.EnergyLow : Palette.Energy;
            float beat = 0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f / (b.Full ? 3.2f : 1.4f) + b.Id);
            bool charging = plugged && b.Charging && !b.Full;
            for (int i = 0; i < 5; i++)
            {
                bool lit = i < b.Bars;
                bool filling = b.Charging && i == b.Bars && Mathf.Repeat(Time.time, 1f) < 0.5f; // the next bar blinks
                Color c = lit || filling ? energy : Palette.BarOff;
                float glow = !(lit || filling) ? 1f : charging || plugged && b.Full ? Mathf.Lerp(1.5f, 2.6f, beat) : 1.1f;
                SetTint(view.Bars[i], c, glow);
            }

            // Fully charged and still plugged in: a slow, faint throb.
            bool glowing = plugged && b.Full;
            if (view.Extra.gameObject.activeSelf != glowing) view.Extra.gameObject.SetActive(glowing);
            view.Light.enabled = charging || glowing;
            view.Light.color = energy;
            view.Light.intensity = glowing ? Mathf.Lerp(0.7f, 2.0f, beat) : Mathf.Lerp(0.7f, 1.3f, beat) * (0.8f + 0.7f * b.Charge);
            if (glowing)
            {
                Color c = Palette.Energy;
                c.a = Mathf.Lerp(0.04f, 0.22f, beat);
                view.Extra.rotation = _camera.rotation;
                SetTint(view.Extra.GetComponent<Renderer>(), c, 1f);
            }
        }

        private void SetTint(Renderer r, Color c, float glow)
        {
            _block.Clear();
            _block.SetColor(ColorId, c);
            _block.SetFloat(GlowId, glow);
            r.SetPropertyBlock(_block);
        }

        private bool HolderVisible(Item item) =>
            (item.Holder == HolderKind.Rover || item.Holder == HolderKind.Astronaut)
            && _views.TryGetValue(item.HolderId, out View holder) && holder.Root.gameObject.activeSelf;

        private void Carry(View view, Item item, int slot, Vector3[] roverSlots, float scale)
        {
            if (!_views.TryGetValue(item.HolderId, out View holder)) return;
            if (item.Holder == HolderKind.Rover)
            {
                view.Root.position = holder.Root.TransformPoint(roverSlots[Mathf.Min(slot, roverSlots.Length - 1)]);
            }
            else
            {
                // In front of the pilot, or put down beside them while they swing the pickaxe.
                float side = item is Battery ? 1f : -1f;
                Vector3 held = holder.Root.TransformPoint(new Vector3(0.35f * side, 0.75f, 0.65f));
                Vector3 down = holder.Root.TransformPoint(new Vector3(0.95f * side, 0, -0.35f));
                down.y = _sim.Map.HeightAt(new Vec2(down.x, down.z));
                view.Root.position = Vector3.Lerp(held, down, Mathf.SmoothStep(0f, 1f, holder.Pilot.MiningWeight));
            }
            view.Root.rotation = holder.Root.rotation;
            view.Root.localScale = Vector3.one * scale;
        }

        /// <summary>Position among the items of the same type in the same place.</summary>
        private int SlotOf(Item item)
        {
            int slot = 0;
            if (item is Battery)
            {
                foreach (Battery b in _sim.Batteries)
                {
                    if (b == item) return slot;
                    if (b.HeldBy(item.Holder, item.HolderId)) slot++;
                }
            }
            else
            {
                foreach (Generator g in _sim.Generators)
                {
                    if (g == item) return slot;
                    if (g.HeldBy(item.Holder, item.HolderId)) slot++;
                }
            }
            return slot;
        }

        private void RefreshRings()
        {
            if (SelectedId != 0 && _views.TryGetValue(SelectedId, out View view) && view.Root.gameObject.activeInHierarchy)
            {
                float radius = view.Entity is Ship ? 5.4f : view.Entity is Rover ? 2.9f : view.PickRadius + 0.5f;
                _selection.Show(_sim.Map, new Vec2(view.Root.position.x, view.Root.position.z), radius, Palette.Select);
            }
            else
            {
                _selection.Hide();
            }

            float age = Time.time - _orderMarkTime;
            if (age < 0.9f)
            {
                Color c = _orderMarkColor;
                c.a *= 1f - age / 0.9f;
                _orderMark.Show(_sim.Map, _orderMarkPos, Mathf.Lerp(1.5f, 0.5f, age / 0.9f), c);
            }
            else
            {
                _orderMark.Hide();
            }
        }

        // ---- Picking -------------------------------------------------------------------------------------

        /// <summary>The clickable entity closest to the pointer ray, or null.</summary>
        public Entity Pick(Ray ray)
        {
            Entity best = null;
            float bestScore = 1f;
            foreach (View v in _views.Values)
            {
                if (!v.Pickable) continue;
                Vector3 to = v.PickCentre - ray.origin;
                float distance = Vector3.Cross(ray.direction, to).magnitude;
                float score = distance / v.PickRadius;
                // A vent sits under its generator; the generator is what the player means.
                if (v.Entity is Vent vent && _sim.GeneratorOn(vent) != null) continue;
                if (score >= bestScore) continue;
                bestScore = score;
                best = v.Entity;
            }
            return best;
        }

        /// <summary>Where a pointer ray meets the ground.</summary>
        public bool RaycastGround(Ray ray, out Vec2 hit)
        {
            hit = default;
            const float step = 0.75f;
            for (float d = 0; d < 400f; d += step)
            {
                Vector3 p = ray.origin + ray.direction * d;
                if (p.y > _sim.Map.HeightAt(new Vec2(p.x, p.z))) continue;
                float lo = d - step, hi = d;
                for (int i = 0; i < 10; i++)
                {
                    float mid = (lo + hi) / 2f;
                    p = ray.origin + ray.direction * mid;
                    if (p.y > _sim.Map.HeightAt(new Vec2(p.x, p.z))) lo = mid; else hi = mid;
                }
                hit = new Vec2(p.x, p.z);
                return p.x >= 0 && p.z >= 0 && p.x <= WorldMap.Extent && p.z <= WorldMap.Extent;
            }
            return false;
        }
    }

    /// <summary>A flat ring that follows the shape of the ground.</summary>
    public sealed class GroundRing
    {
        private const int Segments = 40;
        private const float Width = 0.16f;
        private readonly Renderer _renderer;
        private readonly Mesh _mesh;
        private readonly Vector3[] _vertices = new Vector3[Segments * 2];
        private readonly Color[] _colors = new Color[Segments * 2];

        public GroundRing(Renderer renderer, Mesh mesh)
        {
            _renderer = renderer;
            _mesh = mesh;
            renderer.GetComponent<MeshFilter>().sharedMesh = mesh;
            _mesh.MarkDynamic();
            _mesh.vertices = _vertices;
            var triangles = new int[Segments * 6];
            for (int i = 0; i < Segments; i++)
            {
                int a = i * 2, b = (i + 1) % Segments * 2, t = i * 6;
                triangles[t] = a;
                triangles[t + 1] = a + 1;
                triangles[t + 2] = b;
                triangles[t + 3] = b;
                triangles[t + 4] = a + 1;
                triangles[t + 5] = b + 1;
            }
            _mesh.triangles = triangles;
        }

        public void Hide() => _renderer.enabled = false;

        public void Show(WorldMap map, Vec2 centre, float radius, Color color)
        {
            _renderer.enabled = true;
            for (int i = 0; i < Segments; i++)
            {
                Vec2 dir = Vec2.FromHeading(360f * i / Segments);
                _vertices[i * 2] = Point(centre + dir * radius);
                _vertices[i * 2 + 1] = Point(centre + dir * (radius + Width));
                _colors[i * 2] = _colors[i * 2 + 1] = color.linear; // mesh colours are not converted by Unity
            }
            _mesh.vertices = _vertices;
            _mesh.colors = _colors;
            _mesh.RecalculateBounds();

            Vector3 Point(Vec2 p) => new Vector3(p.X, map.HeightAt(p) + 0.14f, p.Z);
        }
    }
}
