using System.Collections.Generic;
using PlanetX.Core;
using PlanetX.Net;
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
        private const int MaxMessages = 8;
        private const string NameKey = "PlayerName";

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
        public int Seed => Session.Sim.Map.Seed;
        /// <summary>Other people can be in this game, so it never pauses.</summary>
        public bool Shared => Lan.Hosting || Session is LanClient;
        /// <summary>Why the last game ended or could not be joined. Shown in the main menu.</summary>
        public string Notice { get; set; }
        public string PlayerName
        {
            get => PlayerPrefs.GetString(NameKey, "Pilot");
            set => PlayerPrefs.SetString(NameKey, ServerBeacon.CleanName(value, "Pilot"));
        }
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

        private void OnDestroy()
        {
            Controls?.Log?.Dispose();
            Lan?.Dispose();
        }

        public void SetEdgeScroll(bool on)
        {
            Rig.EdgeScroll = on;
            PlayerPrefs.SetInt(EdgeScrollKey, on ? 1 : 0);
        }

        // ---- Screens -------------------------------------------------------------------------------------

        public void ShowMenu()
        {
            Lan.LeaveGame();
            State = GameScreen.Menu;
            Load(new LocalSession(MenuSeed));
            Controls.Me.Explored.Reveal(Controls.Me.Ship.Pos, WorldMap.Extent * 2f);
            World.SelectedId = 0;
        }

        public void NewGame(int seed, bool openToLan, string gameName)
        {
            Lan.StopBrowsing();
            Load(new LocalSession(seed, PlayerName));
            Controls.Log = ActionLogFiles.Start(Session, () => Rig.Focus, openToLan ? "LAN host" : "solo");
            State = GameScreen.Playing;
            Controls.Focus(Controls.Pilot);
            if (openToLan) OpenToLan(gameName);
            Say(EventKind.Warning, "You have crash-landed. Charge all six batteries and repair the hull to get home.");
            Say(EventKind.Info, "Tip: board the rover (B), take batteries from the ship, then find a steam vent.");
        }

        /// <summary>Lets other PCs on the network see and join the current game.</summary>
        public void OpenToLan(string gameName)
        {
            if (!(Session is LocalSession local)) return;
            Lan.Host(local, gameName);
            if (Lan.Hosting) Controls.Log?.Action("OpenToLan", "menu");
            Say(Lan.Hosting ? EventKind.Good : EventKind.Warning, Lan.Hosting ? $"Open on the LAN as \"{gameName}\". Others can join now." : Lan.Error);
        }

        public void CloseToLan()
        {
            Lan.StopHosting();
            Controls.Log?.Action("CloseToLan", "menu");
            Say(EventKind.Info, "Closed to the LAN. You are playing alone again.");
        }

        /// <summary>The host has let us in: show the shared planet.</summary>
        private void EnterJoinedGame(LanClient client)
        {
            Notice = null;
            _hud.CloseDialogs();
            Load(client);
            Controls.Log = ActionLogFiles.Start(Session, () => Rig.Focus, "LAN guest");
            State = GameScreen.Playing;
            Controls.Focus(Controls.Pilot);
            Say(EventKind.Warning, "You have crash-landed, and you are not alone on this planet.");
            Say(EventKind.Info, "Steam vents and ore belong to whoever gets there first.");
        }

        public void SetPaused(bool paused)
        {
            if (State == GameScreen.Menu) return;
            Controls.Log?.Action(paused ? "OpenMenu" : "CloseMenu", "");
            State = paused ? GameScreen.Paused : GameScreen.Playing;
        }

        public void Quit()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void Load(IGameSession session)
        {
            Controls?.Log?.Dispose();
            if (World != null) Destroy(World.gameObject);
            Messages.Clear();
            Session = session;
            World = WorldView.Create(Session, Rig.transform);
            Controls = new PlayerControls(Session, World, Rig);
            Rig.LookAt(Controls.Me.Ship.Pos, true);
            Rig.SetLift(0);
            Rig.ResetView();
        }

        private void Say(EventKind kind, string text) =>
            Messages.Add(new Message { Event = new GameEvent(kind, text, Controls.Me.Ship.Pos, 0), Time = Time.unscaledTime });

        // ---- Every frame ---------------------------------------------------------------------------------

        private void Update()
        {
            _hud.RunDeferred();
            UpdateJoining();
            if (Session is LanClient client && client.State == ClientState.Ended)
            {
                Notice = client.EndReason;
                _hud.CloseDialogs();
                ShowMenu();
            }
            KeepPointerInside();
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
                if (Shared || State == GameScreen.Playing && !_hud.DialogOpen) Session.Advance(Time.unscaledDeltaTime);
            }
            Lan.Update();

            CollectEvents();
            Controls.Log?.Update();
            World.Refresh();
            FollowFlight();
            Rig.Refresh(World, panel);
        }

        /// <summary>Follows an attempt to join from the menu until the host lets us in or it fails.</summary>
        private void UpdateJoining()
        {
            LanClient joining = Lan.Joining;
            if (joining == null) return;
            joining.Advance(Time.unscaledDeltaTime);
            if (joining.State == ClientState.Playing)
            {
                Lan.JoinFinished();
                EnterJoinedGame(joining);
            }
            else if (joining.State == ClientState.Ended)
            {
                Notice = joining.EndReason;
                Lan.CancelJoin();
            }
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
            Queue<GameEvent> events = Session.Events;
            while (events.Count > 0)
            {
                GameEvent e = events.Dequeue();
                if (State == GameScreen.Menu) continue;
                Controls.Log?.Event(e);
                Messages.Add(new Message { Event = e, Time = Time.unscaledTime });
                if (Messages.Count > MaxMessages) Messages.RemoveAt(0);
            }
        }

        private Phase _lastPhase;

        private void FollowFlight()
        {
            Ship ship = Controls.Me.Ship;
            if (ship.Phase == Phase.Hopping)
            {
                float f = Mathf.InverseLerp(0.2f, 0.85f, ship.PhaseTime / Balance.HopSeconds);
                Rig.LookAt(Vec2.Lerp(ship.HopFrom, ship.HopTo, Mathf.SmoothStep(0, 1, f)));
                Rig.SetLift(22f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(ship.PhaseTime / Balance.HopSeconds)));
            }
            else if (ship.Phase == Phase.Launching)
            {
                Rig.LookAt(ship.Pos);
                Rig.SetLift(Mathf.Min(45f, 1.2f * Mathf.Pow(Mathf.Max(0, ship.PhaseTime - 1.5f), 2.2f)));
            }
            else
            {
                Rig.SetLift(0);
                if (_lastPhase == Phase.Hopping) Controls.Focus(Controls.Pilot);
            }
            _lastPhase = ship.Phase;
        }
    }
}
