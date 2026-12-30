using System.Collections.Generic;
using PlanetX.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PlanetX.Game
{
    public enum GameScreen { Menu, Playing, Paused }

    /// <summary>
    /// Starts the game and owns its parts. Everything is created from code, so the scene file stays empty and
    /// pressing Play works from any scene.
    /// </summary>
    public sealed class GameRoot : MonoBehaviour
    {
        private const string EdgeScrollKey = "EdgeScroll";
        private const int MenuSeed = 41;
        private const int MaxMessages = 6;

        public struct Message
        {
            public GameEvent Event;
            public float Time;
        }

        public IGameSession Session { get; private set; }
        public WorldView World { get; private set; }
        public CameraRig Rig { get; private set; }
        public PlayerControls Controls { get; private set; }
        public LanService Lan { get; private set; }
        public GameScreen State { get; private set; } = GameScreen.Menu;
        public int Seed { get; private set; }
        public readonly List<Message> Messages = new List<Message>();
        private Hud _hud;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Boot()
        {
            // A new, untitled scene comes with its own camera and light. Ours replace them.
            foreach (GameObject go in SceneManager.GetActiveScene().GetRootGameObjects())
                if (go.GetComponent<Camera>() != null || go.GetComponent<Light>() != null) go.SetActive(false);
            new GameObject("Escape from Planet X").AddComponent<GameRoot>();
        }

        private void Awake()
        {
            QualitySettings.vSyncCount = 1;
            QualitySettings.antiAliasing = 4;
            QualitySettings.shadowDistance = 170f;
            QualitySettings.pixelLightCount = 4;

            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.27f, 0.29f, 0.34f);
            RenderSettings.skybox = null;
            var sun = new GameObject("Distant sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(0.88f, 0.92f, 1f);
            sun.intensity = 0.85f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.75f;
            sun.transform.rotation = Quaternion.Euler(46f, -20f, 0f);

            Lan = new LanService();
            Rig = CameraRig.Create();
            Rig.EdgeScroll = PlayerPrefs.GetInt(EdgeScrollKey, 1) != 0;
            _hud = gameObject.AddComponent<Hud>();
            _hud.Root = this;
            ShowMenu();
        }

        private void OnDestroy() => Lan?.Dispose();

        public void SetEdgeScroll(bool on)
        {
            Rig.EdgeScroll = on;
            PlayerPrefs.SetInt(EdgeScrollKey, on ? 1 : 0);
        }

        // ---- Screens -------------------------------------------------------------------------------------

        public void ShowMenu()
        {
            Lan.StopAnnouncing();
            Load(MenuSeed);
            Session.Sim.Map.Reveal(Session.Sim.Ship.Pos, WorldMap.Extent * 2f);
            World.SelectedId = 0;
            State = GameScreen.Menu;
        }

        public void NewGame(int seed, bool visibleOnLan, string gameName)
        {
            Lan.StopBrowsing();
            Load(seed);
            State = GameScreen.Playing;
            Controls.Focus(Controls.Pilot);
            if (visibleOnLan) Lan.StartAnnouncing(gameName, seed);
            Say(EventKind.Warning, "You have crash-landed. Charge all six batteries and repair the hull to get home.");
            Say(EventKind.Info, "Tip: board the rover (B), take batteries from the ship, then find a steam vent.");
        }

        public void SetPaused(bool paused)
        {
            if (State != GameScreen.Menu) State = paused ? GameScreen.Paused : GameScreen.Playing;
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Load(int seed)
        {
            if (World != null) Destroy(World.gameObject);
            Seed = seed;
            Messages.Clear();
            Session = new LocalSession(seed);
            World = WorldView.Create(Session, Rig.transform);
            Controls = new PlayerControls(Session, World, Rig);
            Rig.LookAt(Session.Sim.Ship.Pos, true);
            Rig.SetLift(0);
            Rig.ResetView();
        }

        private void Say(EventKind kind, string text) =>
            Messages.Add(new Message { Event = new GameEvent(kind, text, Session.Sim.Ship.Pos, 0), Time = Time.unscaledTime });

        // ---- Every frame ---------------------------------------------------------------------------------

        private void Update()
        {
            Lan.Update();
            KeepPointerInside();
            _hud.RunDeferred();
            float panel = State == GameScreen.Menu ? 0f : _hud.PanelPixels;

            if (State == GameScreen.Menu)
            {
                Session.Advance(Time.deltaTime);
                Rig.Orbit(Time.deltaTime * 2.5f);
            }
            else
            {
                if (Input.GetKeyDown(KeyCode.Escape)) _hud.Escape();
                if (Input.GetKeyDown(KeyCode.Space) && !_hud.DialogOpen) SetPaused(State == GameScreen.Playing);
                if (State == GameScreen.Playing && !_hud.DialogOpen)
                {
                    bool overWorld = _hud.MouseOverWorld;
                    Rig.HandleInput(panel, overWorld);
                    Controls.HandleInput(overWorld);
                }
                else
                {
                    Rig.StopEdgeScroll();
                }
                // A solo game stops while a dialog is open. A LAN game never may.
                if (State == GameScreen.Playing && !_hud.DialogOpen) Session.Advance(Time.deltaTime);
            }

            CollectEvents();
            World.Refresh();
            FollowFlight();
            Rig.Refresh(World, panel);
        }

        /// <summary>In full screen, stops the pointer from slipping onto a second monitor while scrolling at the edge.</summary>
        private void KeepPointerInside()
        {
            bool keep = State == GameScreen.Playing && Rig.EdgeScroll && Screen.fullScreen && !Application.isEditor;
            CursorLockMode wanted = keep ? CursorLockMode.Confined : CursorLockMode.None;
            if (Cursor.lockState != wanted) Cursor.lockState = wanted;
        }

        private void CollectEvents()
        {
            Queue<GameEvent> events = Session.Sim.Events;
            while (events.Count > 0)
            {
                GameEvent e = events.Dequeue();
                if (State == GameScreen.Menu || e.PlayerId != 0 && e.PlayerId != Session.LocalPlayerId) continue;
                Messages.Add(new Message { Event = e, Time = Time.unscaledTime });
                if (Messages.Count > MaxMessages) Messages.RemoveAt(0);
            }
        }

        private Phase _lastPhase;

        private void FollowFlight()
        {
            Simulation sim = Session.Sim;
            if (sim.Phase == Phase.Hopping)
            {
                float f = Mathf.InverseLerp(0.2f, 0.85f, sim.PhaseTime / Balance.HopSeconds);
                Rig.LookAt(Vec2.Lerp(sim.HopFrom, sim.HopTo, Mathf.SmoothStep(0, 1, f)));
                Rig.SetLift(22f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(sim.PhaseTime / Balance.HopSeconds)));
            }
            else if (sim.Phase == Phase.Launching)
            {
                Rig.LookAt(sim.Ship.Pos);
                Rig.SetLift(Mathf.Min(45f, 1.2f * Mathf.Pow(Mathf.Max(0, sim.PhaseTime - 1.5f), 2.2f)));
            }
            else
            {
                Rig.SetLift(0);
                if (_lastPhase == Phase.Hopping) Controls.Focus(Controls.Pilot);
            }
            _lastPhase = sim.Phase;
        }
    }
}
