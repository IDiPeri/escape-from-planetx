using PlanetX.Core;
using UnityEngine;

namespace PlanetX.Game
{
    /// <summary>Perspective camera that looks down at an angle. Pan, zoom, turn and tilt; Home restores the default view.</summary>
    public sealed class CameraRig : MonoBehaviour
    {
        private const float DefaultYaw = 45f, DefaultPitch = 52f, DefaultDistance = 52f;
        private const float MinPitch = 28f, MaxPitch = 85f, MinDistance = 18f, MaxDistance = 120f;
        private const float EdgePixels = 5f;

        public Camera Camera { get; private set; }
        public bool EdgeScroll { get; set; } = true;
        /// <summary>Unit the camera stays on, or null.</summary>
        public Unit Following { get; set; }
        public Vec2 Focus => new Vec2(_focus.x, _focus.z);
        public float Distance => _distance;

        private Vector3 _focus, _targetFocus;
        private float _yaw = DefaultYaw, _pitch = DefaultPitch, _distance = DefaultDistance;
        private float _targetYaw = DefaultYaw, _targetPitch = DefaultPitch, _targetDistance = DefaultDistance;
        private float _lift;
        private Vector3 _dragMouse;

        public static CameraRig Create()
        {
            var go = new GameObject("Camera rig");
            go.tag = "MainCamera";
            var rig = go.AddComponent<CameraRig>();
            rig.Camera = go.AddComponent<Camera>();
            rig.Camera.fieldOfView = 34f;
            rig.Camera.nearClipPlane = 1f;
            rig.Camera.farClipPlane = 420f;
            rig.Camera.clearFlags = CameraClearFlags.SolidColor;
            rig.Camera.backgroundColor = Palette.Sky;
            go.AddComponent<AudioListener>();
            return rig;
        }

        public void ResetView()
        {
            _targetYaw = _yaw + Mathf.DeltaAngle(_yaw, DefaultYaw);
            _targetPitch = DefaultPitch;
            _targetDistance = DefaultDistance;
        }

        public void LookAt(Vec2 p, bool instantly = false)
        {
            Following = null;
            _targetFocus = new Vector3(p.X, 0, p.Z);
            if (instantly) _focus = _targetFocus;
        }

        /// <summary>Slow turn used behind the main menu.</summary>
        public void Orbit(float degrees) => _targetYaw += degrees;

        /// <summary>Raises the point looked at, to keep a flying ship in view.</summary>
        public void SetLift(float metres) => _lift = Mathf.Lerp(_lift, metres, 1f - Mathf.Exp(-4f * Time.deltaTime));

        /// <param name="panelPixels">Width of the side panel, which the world must not hide behind.</param>
        public void HandleInput(float panelPixels, bool mouseOverWorld)
        {
            float dt = Time.unscaledDeltaTime;
            Vector2 pan = Vector2.zero;
            if (Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.UpArrow)) pan.y += 1;
            if (Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.DownArrow)) pan.y -= 1;
            if (Input.GetKey(KeyCode.D) || Input.GetKey(KeyCode.RightArrow)) pan.x += 1;
            if (Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.LeftArrow)) pan.x -= 1;

            Vector3 mouse = Input.mousePosition;
            bool inside = mouse.x >= 0 && mouse.y >= 0 && mouse.x <= Screen.width && mouse.y <= Screen.height;
            if (EdgeScroll && Application.isFocused && inside && pan == Vector2.zero)
            {
                if (mouse.x < EdgePixels) pan.x = -1;
                if (mouse.x > Screen.width - EdgePixels) pan.x = 1;
                if (mouse.y < EdgePixels) pan.y = -1;
                if (mouse.y > Screen.height - EdgePixels) pan.y = 1;
            }
            Vector2 move = pan * (_distance * 0.9f * dt);

            // Middle-drag grabs the ground.
            if (Input.GetMouseButton(2) && !Input.GetMouseButtonDown(2))
            {
                Vector3 delta = mouse - _dragMouse;
                float metresPerPixel = 2f * _distance * Mathf.Tan(Camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, Screen.height);
                move -= new Vector2(delta.x, delta.y / Mathf.Sin(_pitch * Mathf.Deg2Rad)) * metresPerPixel;
            }
            _dragMouse = mouse;

            if (move != Vector2.zero)
            {
                Following = null;
                _targetFocus += Quaternion.Euler(0, _yaw, 0) * new Vector3(move.x, 0, move.y);
            }

            if (Input.GetKey(KeyCode.Q)) _targetYaw += 100f * dt;
            if (Input.GetKey(KeyCode.E)) _targetYaw -= 100f * dt;
            if (Input.GetKey(KeyCode.R)) _targetPitch += 45f * dt;
            if (Input.GetKey(KeyCode.F)) _targetPitch -= 45f * dt;
            if (Input.GetKeyDown(KeyCode.Home)) ResetView();
            if (mouseOverWorld) _targetDistance *= Mathf.Pow(0.88f, Input.mouseScrollDelta.y);
        }

        public void Refresh(WorldView world, float panelPixels)
        {
            if (Following != null)
            {
                Vec2 p = world.SmoothPosition(Following);
                _targetFocus = new Vector3(p.X, 0, p.Z);
            }
            _targetFocus.x = Mathf.Clamp(_targetFocus.x, 6f, WorldMap.Extent - 6f);
            _targetFocus.z = Mathf.Clamp(_targetFocus.z, 6f, WorldMap.Extent - 6f);
            _targetPitch = Mathf.Clamp(_targetPitch, MinPitch, MaxPitch);
            _targetDistance = Mathf.Clamp(_targetDistance, MinDistance, MaxDistance);

            float ease = 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime);
            float ground = world.GroundPoint(new Vec2(_targetFocus.x, _targetFocus.z)).y;
            _focus = Vector3.Lerp(_focus, new Vector3(_targetFocus.x, ground, _targetFocus.z), ease);
            _yaw = Mathf.Lerp(_yaw, _targetYaw, ease);
            _pitch = Mathf.Lerp(_pitch, _targetPitch, ease);
            _distance = Mathf.Lerp(_distance, _targetDistance, ease);

            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0);
            transform.position = _focus + Vector3.up * _lift - transform.rotation * Vector3.forward * _distance;
            Camera.rect = new Rect(0, 0, Mathf.Clamp01(1f - panelPixels / Mathf.Max(1f, Screen.width)), 1);
        }
    }
}
